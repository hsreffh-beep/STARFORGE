using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Starforge
{
    /// <summary>Optional local texture bindings. The manifest contains no executable code.</summary>
    public static class TexturePack
    {
        [Serializable] sealed class Entry
        {
            public string kind;
            public string id;
            public string file;
        }

        [Serializable] sealed class Manifest
        {
            public int version;
            public Entry[] entries;
        }

        public const string WornPrefix = "texturepack/worn/";
        static Dictionary<(string, string), string> files;
        static readonly Dictionary<(string, string), Texture2D> textures = new Dictionary<(string, string), Texture2D>();
        static readonly Dictionary<(string, string), Sprite[]> hands = new Dictionary<(string, string), Sprite[]>();

        static void Load()
        {
            files = new Dictionary<(string, string), string>();
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-texturePack");
                if (index >= 0 && index + 1 >= args.Length)
                    throw new InvalidDataException("Specify the directory after -texturePack.");
                string root = index >= 0 ? args[index + 1]
                    : Path.Combine(Path.GetDirectoryName(Application.dataPath), "TexturePack");
                string path = Path.Combine(root, "texture-pack.json");
                if (!File.Exists(path)) return;
                if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Manifest exceeds 1 MiB.");
                var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(path));
                if (manifest == null || manifest.version != 1 || manifest.entries == null || manifest.entries.Length > 4096)
                    throw new InvalidDataException("Expected texture pack manifest version 1 with up to 4096 entries.");
                foreach (Entry entry in manifest.entries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.id) || string.IsNullOrEmpty(entry.file)
                        || !string.Equals(entry.file, Path.GetFileName(entry.file), StringComparison.Ordinal)
                        || !string.Equals(Path.GetExtension(entry.file), ".png", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Textures must be PNG files directly inside the pack directory.");
                    var key = (entry.kind, entry.id);
                    if (files.ContainsKey(key)) throw new InvalidDataException("Duplicate texture binding: " + key);
                    files.Add(key, Path.Combine(root, entry.file));
                }
                Debug.Log("STARFORGE: loaded texture pack (" + files.Count + " bindings)");
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                files.Clear();
                Debug.LogWarning("STARFORGE texture pack: " + e.Message);
            }
        }

        public static bool Has(string kind, string id)
        {
            if (files == null) Load();
            return id != null && files.ContainsKey((kind, id));
        }

        public static Texture2D Texture(string kind, string id)
        {
            if (!Has(kind, id)) return null;
            var key = (kind, id);
            if (textures.TryGetValue(key, out Texture2D existing)) return existing;
            textures[key] = null;
            string path = files[key];
            Texture2D texture = null;
            try
            {
                if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("PNG exceeds 1 MiB.");
                byte[] data = File.ReadAllBytes(path);
                int width = kind == "icon" ? 32 : 128;
                if (data.Length < 24 || data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71
                    || data[16] != 0 || data[17] != 0 || data[18] != 0 || data[19] != width
                    || data[20] != 0 || data[21] != 0 || data[22] != 0 || data[23] != 32)
                    throw new InvalidDataException("Expected PNG dimensions " + width + "×32.");
                texture = new Texture2D(width, 32, TextureFormat.RGBA32, false)
                {
                    name = "TexturePack/" + id, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                if (!texture.LoadImage(data) || texture.width != width || texture.height != 32)
                    throw new InvalidDataException("Could not decode PNG.");
                textures[key] = texture;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException || e is UnityException)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
                Debug.LogWarning("STARFORGE texture pack: " + id + " — " + e.Message);
                return null;
            }
            return texture;
        }

        public static Sprite[] InHand(string id, bool left, bool active)
        {
            string kind = left ? "left" : "right";
            if (active && Has(kind + "_on", id)) kind += "_on";
            var key = (kind, id);
            if (hands.TryGetValue(key, out Sprite[] result)) return result;
            Texture2D texture = Texture(kind, id);
            if (texture == null) return null;
            result = new Sprite[4];
            for (int i = 0; i < result.Length; i++)
                result[i] = Sprite.Create(texture, new Rect(i * 32, 0, 32, 32), new Vector2(0.5f, 0.3f), 32f, 0, SpriteMeshType.FullRect);
            hands[key] = result;
            return result;
        }
    }
}
