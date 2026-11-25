using UnityEngine;
using UnityEngine.Rendering;

namespace Starforge
{
    /// <summary>Unity 7 (no built-in render pipeline): before the first scene loads, the game switches to its own URP
    /// asset from Resources if none is set, so the cameras draw (Assets/Editor/StarforgeURP makes the asset).</summary>
    public static class Unity7Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void UsePipeline()
        {
            if (GraphicsSettings.defaultRenderPipeline != null) return;
            RenderPipelineAsset a = Resources.Load<RenderPipelineAsset>("Rendering/STARFORGE_URP");
            if (a != null) GraphicsSettings.defaultRenderPipeline = a;
            else Debug.LogError("STARFORGE: no render pipeline asset (Resources/Rendering/STARFORGE_URP)");
        }
    }
}
