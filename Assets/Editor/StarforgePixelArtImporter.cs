using UnityEditor;
using UnityEngine;

/// <summary>Imports STARFORGE sprite strips as crisp, uncompressed, readable pixel art.</summary>
public class StarforgePixelArtImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        string p = assetPath.Replace('\\', '/');
        bool sprites = p.Contains("STARFORGE/Resources/Sprites/");
        bool characters = p.Contains("STARFORGE/Resources/Characters/");
        bool stations = p.Contains("STARFORGE/Resources/Stations/");
        TextureImporter ti = (TextureImporter)assetImporter;
        if (p.Contains("STARFORGE/Resources/UI/"))
        {
            // HUD icons: smooth artwork, drawn scaled down — keep them sharp and uncompressed.
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            return;
        }
        if (!sprites && !characters && !stations) return;
        ti.textureType = TextureImporterType.Default;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.mipmapEnabled = false;
        ti.filterMode = FilterMode.Point;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.alphaIsTransparency = true;
        ti.isReadable = !stations; // station atlases are only drawn, never read on the CPU
        ti.maxTextureSize = 2048;
    }
}
