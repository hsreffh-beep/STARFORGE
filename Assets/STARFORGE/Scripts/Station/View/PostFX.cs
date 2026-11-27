using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Screen post-processing on the station camera (Shaders/PostFX): bloom from a quarter-size bright pass blurred twice,
    /// then colour grading, edge chromatic fringe, vignette and grain in one pass. Strength follows the lighting quality
    /// setting; off at "flat" lighting or when the shader is unsupported.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PostFX : MonoBehaviour
    {
        public int Quality = 2;     // GameSettings.LightQuality: 0 off, 1 grading only, 2 + bloom, 3 + fringe and grain
        public bool Bloom = true;
        public float Pulse;         // 0..1 red flash on damage, set by the HUD
        /// <summary>The moody look: darker, colder, blue night in the shadows (PlayerPrefs sf.mood, on by default).</summary>
        public static bool Mood = PlayerPrefs.GetInt("sf.mood", 1) == 1;
        public int PixelStep = 2;   // screen pixels per art pixel (the camera's pixel scale): the bevel works on art pixels

        Material mat;

        void Awake()
        {
            Shader s = Resources.Load<Shader>("Shaders/PostFX");
            if (s != null && s.isSupported) mat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }

#if UNITY_2019_1_OR_NEWER
        // A scriptable render pipeline (Unity 7 has no built-in one) never calls OnRenderImage: the camera draws into a
        // texture of the screen's size and, once every camera is done, the same passes put it on the screen (the HUD's
        // IMGUI is drawn after that, on top).
        Camera cam;
        RenderTexture target;

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            UnityEngine.Rendering.RenderPipelineManager.endContextRendering += OnEndContext;
        }

        void OnDisable()
        {
            UnityEngine.Rendering.RenderPipelineManager.endContextRendering -= OnEndContext;
            if (cam != null) cam.targetTexture = null;
            if (target != null) { target.Release(); Destroy(target); target = null; }
        }

        void LateUpdate()
        {
            HangWatch.Stage = "PostFX.LateUpdate";
            if (cam == null) return;
            bool on = mat != null && Quality > 0 && UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null;
            if (!on) { cam.targetTexture = null; return; }
            if (target == null || target.width != Screen.width || target.height != Screen.height)
            {
                cam.targetTexture = null;
                if (target != null) { target.Release(); Destroy(target); }
                target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32) { name = "STARFORGE PostFX" };
                target.filterMode = FilterMode.Point;
            }
            cam.targetTexture = target;
        }

        void OnEndContext(UnityEngine.Rendering.ScriptableRenderContext ctx, System.Collections.Generic.List<Camera> cams)
        {
            if (cam == null || cam.targetTexture != target || target == null || !cams.Contains(cam)) return;
            Process(target, null);
        }
#else
        void OnRenderImage(RenderTexture src, RenderTexture dst) { Process(src, dst); }
#endif

        void Process(RenderTexture src, RenderTexture dst)
        {
            if (mat == null || Quality <= 0) { Graphics.Blit(src, dst); return; }
            bool bloom = Bloom && Quality >= 2;
            RenderTexture b1 = null;
            if (bloom)
            {
                int w = Mathf.Max(1, src.width / 4), h = Mathf.Max(1, src.height / 4);
                b1 = RenderTexture.GetTemporary(w, h, 0, src.format);
                RenderTexture b2 = RenderTexture.GetTemporary(w, h, 0, src.format);
                b1.filterMode = FilterMode.Bilinear; b2.filterMode = FilterMode.Bilinear;
                mat.SetFloat("_Threshold", Quality >= 3 ? 0.74f : 0.7f);
                Graphics.Blit(src, b1, mat, 0);
                for (int i = 0; i < 2; i++)
                {
                    mat.SetVector("_BlurDir", new Vector4(1.5f + i, 0f, 0f, 0f));
                    Graphics.Blit(b1, b2, mat, 1);
                    mat.SetVector("_BlurDir", new Vector4(0f, 1.5f + i, 0f, 0f));
                    Graphics.Blit(b2, b1, mat, 1);
                }
                RenderTexture.ReleaseTemporary(b2);
                mat.SetTexture("_BloomTex", b1);
            }
            else mat.SetTexture("_BloomTex", Texture2D.blackTexture);
            mat.SetFloat("_BloomAmount", bloom ? (Quality >= 3 ? 0.64f : 0.50f) : 0f);
            mat.SetFloat("_Relief", Quality >= 3 ? 0.95f : Quality >= 2 ? 0.62f : 0f);
            mat.SetFloat("_Cavity", Quality >= 2 ? 1.15f : 0f);
            mat.SetFloat("_Step", Mathf.Max(1, PixelStep));
            // a darker, colder station: exposure down, deep blue shadows, warm lamps, a heavy blue-black vignette
            mat.SetFloat("_Exposure", 1.035f);
            mat.SetFloat("_Contrast", Mood ? 1.055f : 1.045f);
            mat.SetFloat("_Saturation", Mood ? 1.04f : 1.08f);
            mat.SetFloat("_NightAmount", Mood ? 0.44f : 0f);
            mat.SetVector("_NightTint", new Vector4(0.5f, 0.64f, 1.0f, 0f));
            mat.SetVector("_NightLift", new Vector4(0.0f, 0.008f, 0.03f, 0f));
            mat.SetVector("_Shadows", new Vector4(-0.015f, 0.0f, 0.035f, 0f));
            mat.SetVector("_Highlights", new Vector4(0.035f + Pulse * 0.25f, 0.015f - Pulse * 0.05f, -0.02f - Pulse * 0.05f, 0f));
            mat.SetFloat("_Vignette", (Mood ? 0.22f : 0.18f) + Pulse * 0.28f);
            mat.SetVector("_VigColor", new Vector4(0.08f, 0.11f, 0.2f, 1f));
            mat.SetFloat("_Fringe", Quality >= 3 ? 0.0012f : 0f);
            mat.SetFloat("_Grain", Quality >= 3 ? 0.005f : Quality >= 2 ? 0.0025f : 0f);
            mat.SetFloat("_Time2", Mathf.Floor(Mathf.Repeat(Time.unscaledTime * 6f, 99f)));
            Graphics.Blit(src, dst, mat, 2);
            if (b1 != null) RenderTexture.ReleaseTemporary(b1);
        }
    }
}
