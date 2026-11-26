using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class GraffitiStencil
    {
        public string id, name, group, groupName;
        public int x, y;
        public bool oriented;
    }

    /// <summary>BM crayon stencils (Tools/import_spray.py → Resources/FX/graffiti.png, Data/graffiti.json).</summary>
    public static class GraffitiDB
    {
        [Serializable] class FileData { public List<GraffitiStencil> stencils = new List<GraffitiStencil>(); }
        static List<GraffitiStencil> list;
        static Texture2D sheet;
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        public static List<GraffitiStencil> All
        {
            get
            {
                if (list != null) return list;
                TextAsset t = Resources.Load<TextAsset>("Data/graffiti");
                list = t != null ? JsonUtility.FromJson<FileData>(t.text).stencils : new List<GraffitiStencil>();
                return list;
            }
        }

        public static GraffitiStencil Get(string id) { return All.Find(s => s.id == id); }

        public static Sprite Sprite(string id)
        {
            Sprite s;
            if (sprites.TryGetValue(id, out s)) return s;
            GraffitiStencil st = Get(id);
            if (sheet == null) { sheet = Resources.Load<Texture2D>("FX/graffiti"); if (sheet != null) sheet.filterMode = FilterMode.Point; }
            s = st != null && sheet != null ? UnityEngine.Sprite.Create(sheet, new Rect(st.x, st.y, 32, 32), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect) : null;
            sprites[id] = s;
            return s;
        }
    }

    /// <summary>A can's settings (BM crayon vars): cap, colour, stencil, charges, and the bluespace can's light mode.</summary>
    public class SprayState
    {
        public bool Capped = true;
        public Color Color;
        public string Stencil = "splatter";
        public int Charges;
        public bool LightMode;   // bluespace can: spraying a lamp or a device changes its light colour (SPLURT can_change_light_color)
    }

    public class Graffiti
    {
        public int X, Y;
        public string Stencil;
        public Color Color;
        public float Rot;
        public bool Wall;
    }

    /// <summary>
    /// Spray cans (BM crayons.dm /obj/item/toy/crayon/spraycan, SPLURT bluespace can): graffiti on floors and walls
    /// (1 charge, instant), paint on machines, furniture and doors (2 charges; colours too dark are refused, BM hsl < 0.25),
    /// in the face of a person (10 charges: blurred, and without eye protection stunned for a moment), and with the
    /// bluespace can the colour of a lamp's light (2 charges). 30 charges, the bluespace can 60.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Graffiti> GraffitiList = new List<Graffiti>();
        public readonly Dictionary<int, Color> ObjectPaint = new Dictionary<int, Color>();
        public readonly Dictionary<DoorState, Color> DoorPaint = new Dictionary<DoorState, Color>();
        readonly Dictionary<int, SprayState> sprays = new Dictionary<int, SprayState>();
        public event Action GraffitiChanged;
        public event Action LightsRepainted;
        public const int MaxGraffiti = 600;

        static readonly Color[] CanColors = { Hex("#DA0000"), Hex("#FF9300"), Hex("#FFF200"), Hex("#A8E61D"), Hex("#00B7EF"), Hex("#DA00FF") };

        static Color Hex(string h) { Color c; ColorUtility.TryParseHtmlString(h, out c); return c; }

        public static bool IsSpraycan(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/toy/crayon/spraycan"); }
        public static bool IsBluespaceCan(ItemDef d) { return d != null && d.type == "/obj/item/toy/crayon/spraycan/bluespace"; }

        public SprayState Spray(ItemEntity e)
        {
            SprayState s;
            if (sprays.TryGetValue(e.Id, out s)) return s;
            s = new SprayState { Color = CanColors[(e.Id * 7) % CanColors.Length], Charges = IsBluespaceCan(e.Def) ? 60 : 30 };
            sprays[e.Id] = s;
            return s;
        }

        string UseCharges(SprayState s, int n)
        {
            if (s.Charges <= 0) return "Баллончик пуст.";
            s.Charges = Mathf.Max(0, s.Charges - n);
            return null;
        }

        /// <summary>Sprays what was clicked. Returns the message, or null when the can does nothing here.</summary>
        public string SprayAt(CrewMember c, ItemEntity can, Vector2 at, Int2 cell, int obj, DoorState door, CrewMember who)
        {
            SprayState s = Spray(can);
            if ((at - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            if (s.Capped) return "Сначала снимите колпачок (баллончик в руке: Z).";
            if (s.Charges <= 0) return "Баллончик пуст.";
            Facing(c, at);
            // a person: paint in the face
            if (who != null && who != c)
            {
                UseCharges(s, 10);
                Sfx("spray", c.Position); Effect("mist", c.Position, at, s.Color, 0.45f);   // a puff of paint toward the target
                ItemEntity eyes;
                bool eyesSafe = who.Worn.TryGetValue("eyes", out eyes) && eyes != null && eyes.Def.flashProtect > 0;
                if (!eyesSafe) who.Stun = Mathf.Max(who.Stun, 1.5f);   // BM: no eye protection, it burns
                Notice(c.Name + " брызгает краской в лицо " + who.Name + "!", who);
                return "Вы брызгаете краской в лицо " + who.Name + ".";
            }
            // the bluespace can on a lamp: the light's colour
            LightSource lampHere = Lights.Find(x => x.Info.x == cell.x && x.Info.y == cell.y);
            if ((s.LightMode && IsBluespaceCan(can.Def)) || (lampHere != null && !IsBluespaceCan(can.Def) && obj < 0 && door == null))
            {
                LightSource l = lampHere;
                if (l == null) return "Здесь нет источника света.";
                if (l.Empty) return "В светильнике нет лампы — красить нечего.";
                string e1 = UseCharges(s, 2);
                if (e1 != null) return e1;
                l.Info.color = "#" + ColorUtility.ToHtmlStringRGB(s.Color);
                l.Painted = true;
                PowerDirty = true;
                if (LightsRepainted != null) LightsRepainted();
                Sfx("spray", c.Position); Effect("mist", c.Position, at, s.Color, 0.45f);   // a puff of paint toward the target
                return "Цвет света изменён.";
            }
            float h, sat, v;
            Color.RGBToHSV(s.Color, out h, out sat, out v);
            // a door or an object: paint it
            if (door != null || obj >= 0)
            {
                bool glassy = obj >= 0 && (Map.File.objects[obj].kind == "window" || Map.File.objects[obj].kind == "grille");
                if (v < 0.25f && !glassy) return "Таким тёмным цветом это красить не стоит.";
                string e2 = UseCharges(s, 2);
                if (e2 != null) return e2;
                Color paint = Color.Lerp(Color.white, s.Color, 0.75f);   // the coat, over the object's own colours
                if (door != null) DoorPaint[door] = paint;
                else { ObjectPaint[obj] = paint; if (ObjectsChanged != null) ObjectsChanged(cell); }
                Sfx("spray", c.Position); Effect("mist", c.Position, at, s.Color, 0.45f);   // a puff of paint toward the target
                return door != null ? "Вы покрываете дверь краской." : "Вы покрываете " + (Map.File.objects[obj].name ?? "объект") + " краской.";
            }
            // floor or wall: graffiti
            if (!Map.InBounds(cell.x, cell.y)) return null;
            int ti = Map.Index(cell.x, cell.y);
            bool wall = Map.File.turfKind[ti] == StationFile.TurfWall;
            if (!wall && Map.File.turfKind[ti] != StationFile.TurfFloor) return "Тут не на чем рисовать.";
            GraffitiStencil st = GraffitiDB.Get(s.Stencil);
            if (st == null && wall)
            {
                // Celadon wall painter (mod_celadon/wall_painter): no stencil chosen, the whole wall takes the colour
                if (v < 0.2f) return "Слишком тёмный цвет: выберите светлее.";
                string ew = UseCharges(s, 1);
                if (ew != null) return ew;
                WallPaint[ti] = Color.Lerp(Color.white, s.Color, 0.7f);
                if (ObjectsChanged != null) ObjectsChanged(cell);
                Sfx("spray", c.Position); Effect("mist", c.Position, at, s.Color, 0.45f);
                return "Вы красите стену.";
            }
            if (st == null) return "Выберите трафарет (баллончик в руке: Z).";
            string e3 = UseCharges(s, 1);
            if (e3 != null) return e3;
            // oriented stencils turn to face where the painter looks (BM: dir of the drawer)
            float rot = st.oriented ? (c.Facing == 1 ? 0f : c.Facing == 0 ? 180f : c.Facing == 2 ? -90f : 90f) : 0f;
            int onTile = GraffitiList.FindAll(g => g.X == cell.x && g.Y == cell.y).Count;
            if (onTile >= 3) GraffitiList.Remove(GraffitiList.Find(g => g.X == cell.x && g.Y == cell.y));
            if (GraffitiList.Count >= MaxGraffiti) GraffitiList.RemoveAt(0);
            GraffitiList.Add(new Graffiti { X = cell.x, Y = cell.y, Stencil = st.id, Color = s.Color, Rot = rot, Wall = wall });
            Sfx("spray", c.Position); Effect("mist", c.Position, at, s.Color, 0.45f);   // a puff of paint toward the target
            if (GraffitiChanged != null) GraffitiChanged();
            return null;
        }

        /// <summary>Cleaning a tile (mop, soap, cleaner) takes the graffiti off it, as BM cleanables.</summary>
        public void CleanGraffiti(Int2 cell)
        {
            if (GraffitiList.RemoveAll(g => g.X == cell.x && g.Y == cell.y) > 0 && GraffitiChanged != null) GraffitiChanged();
        }

        // ------------------------------------------------------------ WhiteMoon polarized windows (modules/polarized_windows)

        /// <summary>Windows with a polarization controller (a capacitor put into them): tile -> darkened now.</summary>
        public readonly Dictionary<int, bool> Polarized = new Dictionary<int, bool>();
        public static event System.Action PolarizedChanged;

        int WindowAt(Int2 cell)
        {
            foreach (int k in Map.ObjectsAt(cell.x, cell.y)) if (!Map.Removed[k] && Map.File.objects[k].kind == "window") return k;
            return -1;
        }

        /// <summary>A capacitor on a window installs the controller; a multitool on a polarizable window darkens or clears
        /// every polarizable window of the room at once (the polarizer button's id: here, the area).</summary>
        public string UsePolarizer(CrewMember c, Int2 cell, ItemEntity h)
        {
            if (h == null || !Map.InBounds(cell.x, cell.y)) return null;
            int i = Map.Index(cell.x, cell.y);
            int w = WindowAt(cell);
            if (w < 0) return null;
            if (h.Def.type.StartsWith("/obj/item/stock_parts/capacitor"))
            {
                if (Polarized.ContainsKey(i)) return "Контроллер поляризации уже установлен.";
                Unhold(c, h);
                Destroy(h);
                Polarized[i] = false;
                Sfx("ratchet", c.Position);
                return "Контроллер поляризации установлен: мультитулом окно затемняется.";
            }
            if (h.Def.tool != "multitool" || !Polarized.ContainsKey(i)) return null;
            bool dark = !Polarized[i];
            int area = Map.File.area[i];
            List<int> keys = new List<int>(Polarized.Keys);
            foreach (int k in keys)
            {
                if (Map.File.area[k] != area) continue;
                Polarized[k] = dark;
                Int2 kc = Map.FromIndex(k);
                int wk = WindowAt(kc);
                if (wk >= 0) { if (dark) ObjectPaint[wk] = new Color(0.16f, 0.16f, 0.18f); else ObjectPaint.Remove(wk); }
                if (ObjectsChanged != null) ObjectsChanged(kc);
            }
            if (PolarizedChanged != null) PolarizedChanged();
            Sfx("button", c.Position);
            return dark ? "Окна комнаты затемнены." : "Окна снова прозрачны.";
        }

        public bool PolarizedDark(int i) { bool d; return Polarized.TryGetValue(i, out d) && d; }

        void Facing(CrewMember c, Vector2 at)
        {
            Vector2 d = at - c.Position;
            if (d.sqrMagnitude < 0.01f) return;
            c.Facing = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0 ? 2 : 3) : (d.y > 0 ? 1 : 0);
        }

        /// <summary>Spray cans on the station: a few in Art Supply Storage (BM crayon boxes and cans), and one for taggers.</summary>
        void InitSprayCans()
        {
            ItemDef can = Content.Item("/obj/item/toy/crayon/spraycan"), bs = Content.Item("/obj/item/toy/crayon/spraycan/bluespace");
            if (can == null) return;
            for (int y = 0; y < Map.Height; y++)
                for (int x = 0; x < Map.Width; x++)
                {
                    StationArea a = Map.AreaAt(x, y);
                    if (a == null || a.name != "Art Supply Storage" || Map.File.turfKind[Map.Index(x, y)] != StationFile.TurfFloor) continue;
                    SpawnItem(can, new Vector2(x + 0.35f, y + 0.5f), false);
                    SpawnItem(can, new Vector2(x + 0.65f, y + 0.45f), false);
                    if (bs != null) SpawnItem(bs, new Vector2(x + 0.5f, y + 0.6f), false);
                    return;
                }
        }
    }
}
