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

        void OnRenderImage(RenderTexture src, RenderTexture dst)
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
                mat.SetFloat("_Threshold", Quality >= 3 ? 0.6f : 0.56f);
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
            mat.SetFloat("_BloomAmount", bloom ? (Quality >= 3 ? 0.75f : 0.8f) : 0f);
            mat.SetFloat("_Relief", Quality >= 3 ? 1.1f : Quality >= 2 ? 0.75f : 0f);
            mat.SetFloat("_Cavity", Quality >= 2 ? 1.6f : 0f);
            mat.SetFloat("_Step", Mathf.Max(1, PixelStep));
            // a darker, colder station: exposure down, deep blue shadows, warm lamps, a heavy blue-black vignette
            mat.SetFloat("_Exposure", Mood ? 0.86f : 1f);
            mat.SetFloat("_Contrast", Mood ? 1.16f : 1.08f);
            mat.SetFloat("_Saturation", Mood ? 0.94f : 1.12f);
            mat.SetFloat("_NightAmount", Mood ? 1.15f : 0f);
            mat.SetVector("_NightTint", new Vector4(0.5f, 0.64f, 1.0f, 0f));
            mat.SetVector("_NightLift", new Vector4(0.0f, 0.008f, 0.03f, 0f));
            mat.SetVector("_Shadows", new Vector4(-0.015f, 0.0f, 0.035f, 0f));
            mat.SetVector("_Highlights", new Vector4(0.035f + Pulse * 0.25f, 0.015f - Pulse * 0.05f, -0.02f - Pulse * 0.05f, 0f));
            mat.SetFloat("_Vignette", (Mood ? 0.62f : 0.42f) + Pulse * 0.4f);
            mat.SetVector("_VigColor", new Vector4(0.08f, 0.11f, 0.2f, 1f));
            mat.SetFloat("_Fringe", Quality >= 3 ? 0.012f : 0f);
            mat.SetFloat("_Grain", Quality >= 3 ? 0.03f : Quality >= 2 ? 0.02f : 0f);
            mat.SetFloat("_Time2", Mathf.Repeat(Time.unscaledTime * 13.7f, 100f));
            Graphics.Blit(src, dst, mat, 2);
            if (b1 != null) RenderTexture.ReleaseTemporary(b1);
        }
    }
}
