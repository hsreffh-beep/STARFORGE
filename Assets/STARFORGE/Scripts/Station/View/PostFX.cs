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
                mat.SetFloat("_Threshold", Quality >= 3 ? 0.72f : 0.66f);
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
            mat.SetFloat("_BloomAmount", bloom ? (Quality >= 3 ? 0.5f : 0.6f) : 0f);
            mat.SetFloat("_Relief", Quality >= 3 ? 1.1f : Quality >= 2 ? 0.75f : 0f);
            mat.SetFloat("_Cavity", Quality >= 2 ? 1.6f : 0f);
            mat.SetFloat("_Step", Mathf.Max(1, PixelStep));
            mat.SetFloat("_Contrast", 1.08f);
            mat.SetFloat("_Saturation", 1.12f);
            mat.SetVector("_Shadows", new Vector4(-0.012f, 0.004f, 0.03f, 0f));
            mat.SetVector("_Highlights", new Vector4(0.03f + Pulse * 0.25f, 0.012f - Pulse * 0.05f, -0.015f - Pulse * 0.05f, 0f));
            mat.SetFloat("_Vignette", 0.42f + Pulse * 0.4f);
            mat.SetFloat("_Fringe", Quality >= 3 ? 0.012f : 0f);
            mat.SetFloat("_Grain", Quality >= 3 ? 0.025f : 0f);
            mat.SetFloat("_Time2", Mathf.Repeat(Time.unscaledTime * 13.7f, 100f));
            Graphics.Blit(src, dst, mat, 2);
            if (b1 != null) RenderTexture.ReleaseTemporary(b1);
        }
    }
}
