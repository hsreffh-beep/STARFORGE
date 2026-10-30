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
        if (!sprites && !characters && !stations) return;
        TextureImporter ti = (TextureImporter)assetImporter;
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
