using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Unity 7 has no built-in render pipeline: cameras draw nothing without a pipeline asset. This makes the project's
/// URP asset (a Universal Renderer, no HDR, no MSAA, no URP post-processing; the game's own lighting and effects stay)
/// in Resources, so the game can switch to it at start (Unity7Boot) whatever ProjectSettings say, and assigns it in the
/// editor too. Batch: -executeMethod StarforgeURP.Setup
/// </summary>
public static class StarforgeURP
{
    public const string AssetPath = "Assets/STARFORGE/Resources/Rendering/STARFORGE_URP.asset";

    [MenuItem("STARFORGE/Unity 7: настроить URP")]
    public static void Setup()
    {
        System.IO.Directory.CreateDirectory("Assets/STARFORGE/Resources/Rendering");
        UniversalRenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
        if (asset == null)
        {
            MethodInfo make = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset", BindingFlags.NonPublic | BindingFlags.Static);
            Type rt = typeof(UniversalRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.Universal.RendererType");
            ScriptableRendererData data = (ScriptableRendererData)make.Invoke(null, new object[] { AssetPath, Enum.Parse(rt, "UniversalRenderer"), true, "Renderer" });
            asset = UniversalRenderPipelineAsset.Create(data);
            AssetDatabase.CreateAsset(asset, AssetPath);
        }
        asset.supportsHDR = false;
        asset.msaaSampleCount = 1;
        asset.renderScale = 1f;
        EditorUtility.SetDirty(asset);
        GraphicsSettings.defaultRenderPipeline = asset;
        int keep = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = asset;
        }
        QualitySettings.SetQualityLevel(keep, false);
        AssetDatabase.SaveAssets();
        Debug.Log("STARFORGE: URP asset " + AssetPath + " assigned");
    }
}
