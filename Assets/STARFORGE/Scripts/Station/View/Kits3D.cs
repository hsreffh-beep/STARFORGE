using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// 3D bodies for the station's machines (Tools/blender_kits.py makes them in Blender). A kit is drawn in SS13's
    /// oblique view — the floor depth squeezed to <see cref="Dk"/>, the height rising up the screen by <see cref="Hk"/> —
    /// fitted into the opaque part of the machine's own BM sprite, and the sprite is painted onto it along that view: the
    /// machine keeps its BM look, the 3D body gives it light and shade, glowing screens, glossy glass and a cast shadow.
    /// </summary>
    public static class Kits3D
    {
        public const float Dk = 0.42f, Hk = 0.62f;
        public const int SlotBody = 0, SlotTrim = 1, SlotDark = 2, SlotMetal = 3, SlotGlass = 4, SlotScreen = 5, SlotLight = 6;

        /// <summary>A triangle; UA..UC is where it was in the shut kit, so the sprite stays stuck to a part that moves.</summary>
        struct Tri { public int Slot; public Vector3 A, B, C, N, UA, UB, UC; }

        static readonly Dictionary<string, List<Tri>> raw = new Dictionary<string, List<Tri>>();
        static readonly Dictionary<string, KitMesh> meshes = new Dictionary<string, KitMesh>();

        public class KitMesh { public Mesh Mesh, Shadow; public Rect Bounds; }

        /// <summary>Which kit a map object becomes (null: it stays a sprite).</summary>
        public static string KitFor(string type)
        {
            if (string.IsNullOrEmpty(type)) return null;
            if (type.StartsWith("/obj/machinery/computer") && !type.Contains("/security/telescreen") && !type.Contains("arcade/") && !type.Contains("/terminal")) return "console";
            if (type.StartsWith("/obj/machinery/vending") && !type.Contains("wallmed") && !type.Contains("/wall")) return "vending";
            if (type.StartsWith("/obj/structure/closet/crate")) return "crate";
            if (type.StartsWith("/obj/structure/closet") && !type.Contains("/body_bag") && !type.Contains("/cardboard") && !type.Contains("/coffin")) return "locker";
            if (type.StartsWith("/obj/machinery/portable_atmospherics")) return "canister";
            if (type.StartsWith("/obj/structure/reagent_dispensers/watertank") || type.StartsWith("/obj/structure/reagent_dispensers/fueltank")) return "tank";
            if (type.StartsWith("/obj/machinery/rnd/server") || type.StartsWith("/obj/machinery/telecomms") || type.StartsWith("/obj/machinery/power/smes")
                || type.StartsWith("/obj/machinery/suit_storage_unit") || type.StartsWith("/obj/machinery/smartfridge") || type.StartsWith("/obj/machinery/power/port_gen")
                || type.StartsWith("/obj/machinery/recharge_station") || type.StartsWith("/obj/machinery/clonepod") || type.StartsWith("/obj/machinery/dna_scannernew")) return "tall";
            if (type.StartsWith("/obj/machinery/rnd") || type.StartsWith("/obj/machinery/autolathe") || type.StartsWith("/obj/machinery/mecha_part_fabricator")
                || type.StartsWith("/obj/machinery/chem_dispenser") || type.StartsWith("/obj/machinery/chem_master") || type.StartsWith("/obj/machinery/photocopier")
                || type.StartsWith("/obj/machinery/space_heater") || type.StartsWith("/obj/machinery/ore_silo") || type.StartsWith("/obj/machinery/mineral")
                || type.StartsWith("/obj/machinery/chem_heater") || type.StartsWith("/obj/machinery/biogenerator") || type.StartsWith("/obj/machinery/washing_machine")
                || type.StartsWith("/obj/machinery/limbgrower")) return "machine";
            if (type.StartsWith("/obj/machinery/hydroponics") || type.StartsWith("/obj/structure/bodycontainer/morgue") || type.StartsWith("/obj/machinery/sleeper")
                || type.StartsWith("/obj/machinery/stasis")) return "low";
            if (type.StartsWith("/obj/machinery/disposal/bin")) return "bin";
            return null;
        }

        static List<Tri> Raw(string name)
        {
            List<Tri> l;
            if (raw.TryGetValue(name, out l)) return l;
            l = new List<Tri>();
            TextAsset t = Resources.Load<TextAsset>("Models/kits/" + name);
            if (t != null)
            {
                foreach (string line in t.text.Split('\n'))
                {
                    if (line.Length < 3 || line[0] != 't') continue;
                    string[] p = line.Trim().Split(' ');
                    if (p.Length < 14) continue;
                    float[] f = new float[12];
                    for (int i = 0; i < 12; i++) f[i] = float.Parse(p[i + 2], CultureInfo.InvariantCulture);
                    Vector3 a = new Vector3(f[0], f[1], f[2]), b = new Vector3(f[3], f[4], f[5]), c = new Vector3(f[6], f[7], f[8]);
                    l.Add(new Tri { Slot = int.Parse(p[1]), A = a, B = b, C = c, N = new Vector3(f[9], f[10], f[11]), UA = a, UB = b, UC = c });
                }
            }
            raw[name] = l;
            return l;
        }

        public static bool Has(string kit)
        {
            if (kit == null) return false;
            if (kit == "door_airlock") return Raw("airlock_frame").Count > 0 && Raw("airlock_left").Count > 0;
            if (kit == "door_shutter") return Raw("shutter_frame").Count > 0;
            if (kit == "door_windoor") return Raw("windoor_frame").Count > 0;
            if (kit == "door_firelock") return Raw("firelock_frame").Count > 0;
            return Raw(kit).Count > 0;
        }

        /// <summary>A part turned about an axis through a pivot (a locker door on its hinge, a crate lid).</summary>
        static IEnumerable<Tri> Turned(List<Tri> src, Vector3 pivot, Vector3 axis, float deg)
        {
            Quaternion q = Quaternion.AngleAxis(deg, axis);
            foreach (Tri t in src)
                yield return new Tri { Slot = t.Slot, A = pivot + q * (t.A - pivot), B = pivot + q * (t.B - pivot), C = pivot + q * (t.C - pivot), N = q * t.N, UA = t.UA, UB = t.UB, UC = t.UC };
        }

        /// <summary>The firelock's roll: the panel squeezes up toward its housing as k goes to 1.</summary>
        static IEnumerable<Tri> Squeezed(List<Tri> src, float top, float k)
        {
            float s = Mathf.Max(0.04f, 1f - k);
            foreach (Tri t in src)
                yield return new Tri { Slot = t.Slot, A = Sq(t.A, top, s), B = Sq(t.B, top, s), C = Sq(t.C, top, s), N = t.N, UA = t.UA, UB = t.UB, UC = t.UC };
        }

        static Vector3 Sq(Vector3 p, float top, float s) { return new Vector3(p.x, p.y, top - (top - p.z) * s); }

        static IEnumerable<Tri> Moved(List<Tri> src, Vector3 by)
        {
            foreach (Tri t in src)
                yield return new Tri { Slot = t.Slot, A = t.A + by, B = t.B + by, C = t.C + by, N = t.N, UA = t.UA, UB = t.UB, UC = t.UC };
        }

        /// <summary>A shutter going up into its housing as a solid sheet: it slides up by k of its height and whatever has
        /// passed the housing's lower edge is gone (slat by slat), so the picture on it never squeezes.</summary>
        static IEnumerable<Tri> Rolled(List<Tri> src, float housing, float k)
        {
            float up = k * housing;
            foreach (Tri t in src)
            {
                float lo = Mathf.Min(t.A.z, Mathf.Min(t.B.z, t.C.z)) + up;
                if (lo >= housing - 0.005f) continue;   // inside the housing
                Vector3 by = new Vector3(0f, 0f, up);
                yield return new Tri { Slot = t.Slot, A = t.A + by, B = t.B + by, C = t.C + by, N = t.N, UA = t.UA, UB = t.UB, UC = t.UC };
            }
        }

        public const int DoorSteps = 8;
        public static bool UseDoorKits = false;
        public static int Steps(string kit) { return kit != null && kit.StartsWith("door_") ? DoorSteps : SwingSteps; }

        /// <summary>The 3D door for a door of the map (null: it stays a sprite).</summary>
        public static string DoorKit(DoorState d)
        {
            // doors play BM's own frames, detailed in Blender (Tools/doors_hd.py); the 3D door bodies are off
            if (!UseDoorKits) return null;
            if (d.Info.spanX != 0 || d.Info.spanY != 0) return null;
            if (d.Info.windoor) return d.Info.dir == 1 || d.Info.dir == 2 ? "door_windoor" : null;   // side ones stay sprites
            if (d.Info.kind == "airlock") return "door_airlock";
            if (d.Info.kind == "firelock") return null;   // BM's own frame animation: any 3D roll distorted its picture
            if (d.Info.kind == "shutter") return "door_shutter";
            return null;
        }

        public const int SwingSteps = 5;

        /// <summary>The kit with its door or lid at a step of its swing (0 shut … SwingSteps − 1 wide open).</summary>
        static List<Tri> Parts(string kit, int step)
        {
            if (kit.StartsWith("door_"))
            {
                float kd = Mathf.Clamp01(step / (float)(DoorSteps - 1));
                kd = kd * kd * (3f - 2f * kd);   // smoothstep: the leaves start and stop softly
                List<Tri> d = new List<Tri>();
                if (kit == "door_airlock")
                {
                    // the whole door in two rigid halves parting sideways into the wall (cut off at the frame's edges)
                    d.AddRange(Raw("airlock_frame"));
                    d.AddRange(Moved(Raw("airlock_left"), new Vector3(-0.5f * kd, 0f, 0f)));
                    d.AddRange(Moved(Raw("airlock_right"), new Vector3(0.5f * kd, 0f, 0f)));
                }
                else if (kit == "door_windoor")
                {
                    d.AddRange(Raw("windoor_frame"));
                    d.AddRange(Moved(Raw("windoor_panel"), new Vector3(0.82f * kd, 0f, 0f)));
                }
                else if (kit == "door_shutter")
                {
                    d.AddRange(Raw("shutter_frame"));
                    d.AddRange(Rolled(Raw("shutter_panel"), 0.86f, kd));
                }
                else
                {
                    d.AddRange(Raw("firelock_frame"));
                    d.AddRange(Squeezed(Raw("firelock_panel"), 0.86f, kd));
                }
                return d;
            }
            List<Tri> l = new List<Tri>(Raw(kit));
            float k = Mathf.Clamp01(step / (float)(SwingSteps - 1));
            k = 1f - (1f - k) * (1f - k);   // eases out: it flies open, then slows
            if (kit == "locker")
            {
                List<Tri> door = Raw("locker_door");
                if (step > 0) l.AddRange(Turned(door, new Vector3(0.13f, 0.29f, 0f), Vector3.forward, -105f * k));
                else l.AddRange(door);
            }
            else if (kit == "crate")
            {
                List<Tri> lid = Raw("crate_lid");
                if (step > 0) l.AddRange(Turned(lid, new Vector3(0.5f, 0.81f, 0.56f), Vector3.right, 100f * k));
                else l.AddRange(lid);
            }
            return l;
        }

        /// <summary>BYOND dir → turn of a kit that faces south: north 180°, east +90°, west −90°.</summary>
        static float DirAngle(int dir) { return dir == 1 ? 180f : dir == 4 ? 90f : dir == 8 ? -90f : 0f; }

        public static KitMesh Get(string kit, int dir, bool open) { return Get(kit, dir, open ? SwingSteps - 1 : 0); }

        public static KitMesh Get(string kit, int dir, int step)
        {
            string key = kit + "|" + dir + "|" + step;
            KitMesh km;
            if (meshes.TryGetValue(key, out km)) return km;
            Quaternion turn = Quaternion.AngleAxis(DirAngle(kit == "console" || kit == "vending" || kit == "machine" ? dir : 2), Vector3.forward);
            Vector3 c = new Vector3(0.5f, 0.5f, 0f);
            // the fit box comes from the closed kit, so an open door may swing outside the sprite
            Rect b = ScreenBounds(Parts(kit, 0), turn, c);
            List<Tri> tris = Parts(kit, step);
            int n = tris.Count * 3;
            Vector3[] v = new Vector3[n], nr = new Vector3[n];
            Vector2[] uv = new Vector2[n], uv2 = new Vector2[n];
            int[] idx = new int[n];
            Vector3[] sv = new Vector3[n];
            for (int i = 0; i < tris.Count; i++)
            {
                Tri t = tris[i];
                Vector3[] p = { c + turn * (t.A - c), c + turn * (t.B - c), c + turn * (t.C - c) };
                Vector3[] pu = { c + turn * (t.UA - c), c + turn * (t.UB - c), c + turn * (t.UC - c) };
                Vector3 nn = turn * t.N;
                for (int k = 0; k < 3; k++)
                {
                    int j = i * 3 + k;
                    Vector3 q = p[k];
                    float sx = q.x, sy = q.y * Dk + q.z * Hk;
                    v[j] = new Vector3(sx, sy, 0.1f * (Hk * q.y - Dk * q.z));
                    nr[j] = nn;
                    float ux = pu[k].x, uy = pu[k].y * Dk + pu[k].z * Hk;   // the sprite where the part was when shut
                    uv[j] = new Vector2((ux - b.xMin) / b.width, (uy - b.yMin) / b.height);
                    uv2[j] = new Vector2(t.Slot, 0f);
                    idx[j] = j;
                    // the shadow: the point dropped to the floor along the light, then seen the same way
                    float gx = q.x + q.z * 0.45f, gy = q.y - q.z * 0.12f;
                    sv[j] = new Vector3(gx, gy * Dk, 0f);
                }
            }
            Mesh m = new Mesh();
            m.vertices = v; m.normals = nr; m.uv = uv; m.uv2 = uv2; m.triangles = idx;
            m.RecalculateBounds();
            Mesh s = new Mesh();
            s.vertices = sv; s.uv = uv; s.triangles = idx;
            s.RecalculateBounds();
            km = new KitMesh { Mesh = m, Shadow = s, Bounds = b };
            meshes[key] = km;
            return km;
        }

        static Rect ScreenBounds(List<Tri> tris, Quaternion turn, Vector3 c)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (Tri t in tris)
                foreach (Vector3 p0 in new[] { t.A, t.B, t.C })
                {
                    Vector3 q = c + turn * (p0 - c);
                    float sx = q.x, sy = q.y * Dk + q.z * Hk;
                    x0 = Mathf.Min(x0, sx); x1 = Mathf.Max(x1, sx); y0 = Mathf.Min(y0, sy); y1 = Mathf.Max(y1, sy);
                }
            return x0 > x1 ? new Rect(0, 0, 1, 1) : Rect.MinMaxRect(x0, y0, x1, y1);
        }

        // ------------------------------------------------------------ sprites: the opaque box and the body colour

        public struct SpriteFit { public Rect Px; public Color Body; public bool Ok; }
        static readonly Dictionary<int, SpriteFit> fits = new Dictionary<int, SpriteFit>();

        /// <summary>The opaque pixels of an atlas sprite (in its own pixels) and their average colour.</summary>
        public static SpriteFit Fit(StationAtlas atlas, int id)
        {
            SpriteFit f;
            if (fits.TryGetValue(id, out f)) return f;
            f = new SpriteFit();
            if (atlas.Valid(id))
            {
                StationSprite r = atlas.Rect(id);
                Texture2D tex = atlas.Sheet(r.sheet);
                Color[] px = null;
                try { px = tex.GetPixels(r.x, r.y, r.w, r.h); } catch { }
                if (px != null)
                {
                    int x0 = r.w, y0 = r.h, x1 = -1, y1 = -1, cnt = 0;
                    Color sum = Color.clear;
                    Dictionary<int, int> hist = new Dictionary<int, int>();
                    for (int y = 0; y < r.h; y++)
                        for (int x = 0; x < r.w; x++)
                        {
                            Color c = px[y * r.w + x];
                            if (c.a < 0.5f) continue;
                            x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                            sum += c; cnt++;
                            float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                            if (lum > 0.14f && lum < 0.95f)
                            {
                                int key = ((int)(c.r * 15f) << 8) | ((int)(c.g * 15f) << 4) | (int)(c.b * 15f);
                                int hc; hist.TryGetValue(key, out hc); hist[key] = hc + 1;
                            }
                        }
                    if (cnt > 20)
                    {
                        f.Px = Rect.MinMaxRect(x0, y0, x1 + 1, y1 + 1);
                        // the body colour: the commonest mid-tone of the sprite (the average is muddied by outlines and screens)
                        int best = -1, bc = 0;
                        foreach (KeyValuePair<int, int> kv in hist) if (kv.Value > bc) { bc = kv.Value; best = kv.Key; }
                        f.Body = best >= 0 ? new Color(((best >> 8) & 15) / 15f + 1f / 30f, ((best >> 4) & 15) / 15f + 1f / 30f, (best & 15) / 15f + 1f / 30f, 1f) : sum / cnt;
                        f.Body.a = 1f;
                        f.Ok = true;
                    }
                }
            }
            fits[id] = f;
            return f;
        }
    }

    /// <summary>One machine drawn as a 3D kit: the body (lit, painted with its sprite) and its shadow on the floor.</summary>
    public class KitView
    {
        public GameObject Go;
        MeshFilter mf, sf;
        MeshRenderer mr, sr;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        string kit;
        int dir, sprite = -2;
        bool open;
        public bool Valid { get; private set; }

        static Material bodyMat, shadowMat;

        public static KitView Create(Transform parent, StationAtlas atlas, string kit, int dir, int spriteId, int order)
        {
            Kits3D.SpriteFit fit = Kits3D.Fit(atlas, spriteId);
            if (!fit.Ok || !Kits3D.Has(kit)) return null;
            if (bodyMat == null)
            {
                Shader s = Resources.Load<Shader>("Shaders/Kit3D");
                Shader ss = Resources.Load<Shader>("Shaders/KitShadow");
                if (s == null || ss == null) return null;
                bodyMat = new Material(s);
                float mix = PlayerPrefs.GetFloat("sf.kitmix", 0.15f);
                string[] a = System.Environment.GetCommandLineArgs();
                int ai = System.Array.IndexOf(a, "-sfkitmix");
                if (ai >= 0 && ai + 1 < a.Length) float.TryParse(a[ai + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out mix);
                bodyMat.SetFloat("_Mix", mix);
                shadowMat = new Material(ss);
            }
            KitView k = new KitView();
            k.Go = new GameObject("Kit_" + kit);
            k.Go.transform.SetParent(parent, false);
            k.mf = k.Go.AddComponent<MeshFilter>();
            k.mr = k.Go.AddComponent<MeshRenderer>();
            k.mr.sharedMaterial = bodyMat;
            k.mr.sortingOrder = order;
            GameObject sh = new GameObject("Shadow");
            sh.transform.SetParent(k.Go.transform, false);
            sh.transform.localPosition = new Vector3(0f, 0f, 1f);
            k.sf = sh.AddComponent<MeshFilter>();
            k.sr = sh.AddComponent<MeshRenderer>();
            k.sr.sharedMaterial = shadowMat;
            k.sr.sortingOrder = order - 1;
            foreach (MeshRenderer r in new[] { k.mr, k.sr })
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            k.kit = kit;
            k.dir = dir;
            k.Set(atlas, spriteId, false);
            k.Valid = true;
            return k;
        }

        /// <summary>Puts the kit over a sprite drawn at origin (its bottom-left corner), open or shut.</summary>
        public void Place(Vector2 origin, float depthY)
        {
            Kits3D.KitMesh km = Kits3D.Get(kit, dir, 0);
            Rect px = fitPx;
            float w = px.width / 32f, h = px.height / 32f;
            Go.transform.position = new Vector3(origin.x + px.x / 32f - km.Bounds.xMin * w / km.Bounds.width, origin.y + px.y / 32f - km.Bounds.yMin * h / km.Bounds.height, 5f + depthY * 0.01f);
            Go.transform.localScale = new Vector3(w / km.Bounds.width, h / km.Bounds.height, 1f);
        }

        Rect fitPx;

        float swing;          // 0 shut .. 1 open, follows `open` over a quarter of a second
        int shownStep = -1;

        public void Set(StationAtlas atlas, int spriteId, bool isOpen)
        {
            // the door swings over a few frames (steps of a precomputed mesh)
            float target = isOpen ? 1f : 0f;
            if (mf.sharedMesh == null) swing = target;
            swing = Mathf.MoveTowards(swing, target, Time.deltaTime * 4f);
            ShowFrac(swing);
            if (spriteId == sprite && isOpen == open) return;
            sprite = spriteId;
            open = isOpen;
            Kits3D.SpriteFit fit = Kits3D.Fit(atlas, spriteId);
            if (!fit.Ok) return;
            fitPx = fit.Px;
            StationSprite r = atlas.Rect(spriteId);
            Texture2D tex = atlas.Sheet(r.sheet);
            block.Clear();
            block.SetTexture("_MainTex", tex);
            block.SetVector("_Rect", new Vector4((r.x + fit.Px.x) / tex.width, (r.y + fit.Px.y) / tex.height, fit.Px.width / tex.width, fit.Px.height / tex.height));
            block.SetColor("_Body", fit.Body);
            block.SetFloat("_ClipX", kit.StartsWith("door_") ? 1f : 0f);
            block.SetFloat("_ClipTop", Kits3D.Get(kit, dir, 0).Bounds.yMax + 0.002f);
            mr.SetPropertyBlock(block);
            sr.SetPropertyBlock(block);
        }

        public void SetActive(bool on) { if (Go.activeSelf != on) Go.SetActive(on); }

        /// <summary>How far open the moving parts are (0 shut, 1 open): a door follows its DoorState.Anim.</summary>
        public void ShowFrac(float f)
        {
            int step = Mathf.RoundToInt(Mathf.Clamp01(f) * (Kits3D.Steps(kit) - 1));
            if (step == shownStep && mf.sharedMesh != null) return;
            shownStep = step;
            Kits3D.KitMesh km = Kits3D.Get(kit, dir, step);
            mf.sharedMesh = km.Mesh;
            sf.sharedMesh = km.Shadow;
        }

        public void SetOrder(int order)
        {
            if (mr.sortingOrder == order) return;
            mr.sortingOrder = order;
            sr.sortingOrder = order - 1;
        }
    }
}
