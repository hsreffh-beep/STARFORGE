using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Starforge
{
    /// <summary>Runtime errors caught from Unity's log (BM "runtime" panel): grouped by message, with counts and the stack.</summary>
    public static class RuntimeLog
    {
        public class Entry
        {
            public string Message, Stack, Time;
            public LogType Type;
            public int Count;
        }

        public static readonly List<Entry> Entries = new List<Entry>();
        static bool hooked;
        public static int Errors;

        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            if (type == LogType.Warning && msg.Contains("GetVirtualKey")) return;   // Unity 5.6 batch noise
            Entry e = Entries.Find(x => x.Message == msg && x.Type == type);
            if (e == null)
            {
                e = new Entry { Message = msg, Stack = stack, Type = type };
                Entries.Add(e);
                if (Entries.Count > 300) Entries.RemoveAt(0);
            }
            e.Count++;
            e.Time = DateTime.Now.ToString("HH:mm:ss");
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Errors++;
        }
    }

    /// <summary>
    /// Admin debugging after BlueMoon: the Runtime panel, View Variables (inspect and edit any object's fields, follow
    /// references), the ThunderHome test room; also the storage window and the welding visor overlay for players.
    /// </summary>
    public partial class StationUI
    {
        // ------------------------------------------------------------ runtime

        int runtimeOpen = -1;
        Vector2 runtimeScroll;

        void AdminRuntime(Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width - 120, 20), "Ошибок за сессию: <b>" + RuntimeLog.Errors + "</b> · записей: " + RuntimeLog.Entries.Count, theme.Small);
            if (GUI.Button(new Rect(b.xMax - 110, b.y - 2, 110, 24), "Очистить", theme.Button)) { RuntimeLog.Entries.Clear(); RuntimeLog.Errors = 0; runtimeOpen = -1; }
            Rect view = new Rect(b.x, b.y + 26, b.width, b.height - 26);
            float h = 0f;
            for (int i = 0; i < RuntimeLog.Entries.Count; i++) h += i == runtimeOpen ? 160f : 24f;
            runtimeScroll = GUI.BeginScrollView(view, runtimeScroll, new Rect(0, 0, view.width - 20, Mathf.Max(h, 10f)));
            float y = 0f;
            if (RuntimeLog.Entries.Count == 0) GUI.Label(new Rect(4, 4, view.width - 30, 20), UITheme.Colored("Ошибок нет.", UITheme.Green), theme.Small);
            for (int i = RuntimeLog.Entries.Count - 1; i >= 0; i--)
            {
                RuntimeLog.Entry e = RuntimeLog.Entries[i];
                Color col = e.Type == LogType.Warning ? UITheme.Amber : UITheme.Red;
                string line = e.Time + " ×" + e.Count + "  " + (e.Message.Length > 90 ? e.Message.Substring(0, 90) + "…" : e.Message);
                if (GUI.Button(new Rect(0, y, view.width - 24, 22), UITheme.Colored(line, col), theme.Small)) runtimeOpen = runtimeOpen == i ? -1 : i;
                y += 24f;
                if (runtimeOpen == i)
                {
                    GUI.TextArea(new Rect(4, y, view.width - 30, 132), e.Message + "\n" + e.Stack, theme.Field);
                    y += 136f;
                }
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------ view variables

        object vvTarget;
        readonly List<object> vvHistory = new List<object>();
        Vector2 vvScroll;
        string vvEditField;
        string vvEditText = "", vvFilter = "";
        int vvPage;
        const int VvPageSize = 80;
        readonly Dictionary<Type, List<MemberInfo>> vvMembers = new Dictionary<Type, List<MemberInfo>>();
        public bool VVPicking;

        public void ViewVariables(object o)
        {
            if (o == null) return;
            if (vvTarget != null && vvTarget != o) vvHistory.Add(vvTarget);
            vvTarget = o;
            ResetVariableView();
            showAdmin = true;
            adminTab = Array.IndexOf(AdminTabs, "VV");
        }

        void ResetVariableView()
        {
            vvScroll = Vector2.zero;
            vvEditField = null;
            vvFilter = "";
            vvPage = 0;
        }

        static bool EditableScalar(Type type)
        {
            return type.IsEnum || type == typeof(string) || (type.IsPrimitive && type != typeof(char)
                && type != typeof(IntPtr) && type != typeof(UIntPtr));
        }

        static bool Simple(Type t)
        {
            return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(Vector2) || t == typeof(Int2) || t == typeof(Color);
        }

        void AdminVV(Rect b)
        {
            float y = b.y;
            if (GUI.Button(new Rect(b.x, y, 100, 24), "Игрок", theme.Button)) ViewVariables(Sim.Player);
            if (GUI.Button(new Rect(b.x + 104, y, 150, 24), VVPicking ? "● Кликните в мире" : "Выбрать кликом", VVPicking ? theme.ButtonDanger : theme.Button)) VVPicking = !VVPicking;
            if (GUI.Button(new Rect(b.x + 258, y, 100, 24), "Симуляция", theme.Button)) ViewVariables(Sim);
            GUI.enabled = vvHistory.Count > 0;
            if (GUI.Button(new Rect(b.x + 362, y, 80, 24), "← Назад", theme.Button)) { vvTarget = vvHistory[vvHistory.Count - 1]; vvHistory.RemoveAt(vvHistory.Count - 1); ResetVariableView(); }
            GUI.enabled = true;
            y += 30;
            if (vvTarget == null) { GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Выберите объект: себя, «кликом» человека, предмет, машину, дверь или трубу.", UITheme.Dim), theme.Small); return; }
            Type type = vvTarget.GetType();
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>" + type.Name + "</b>  " + UITheme.Colored(VVTitle(vvTarget), UITheme.Dim), theme.Small);
            y += 24;
            if (vvTarget is System.Collections.IList collection)
            {
                DrawVariableList(collection, new Rect(b.x, y, b.width, b.yMax - y));
                return;
            }

            GUI.Label(new Rect(b.x, y + 4f, 85f, 20f), "Поиск поля", theme.Small);
            string filter = GUI.TextField(new Rect(b.x + 86f, y, b.width - 87f, 24f), vvFilter, 80, theme.Field);
            if (filter != vvFilter)
            {
                vvFilter = filter;
                vvEditField = null;
                vvScroll = Vector2.zero;
            }
            y += 31f;
            if (!vvMembers.TryGetValue(type, out List<MemberInfo> members))
            {
                members = new List<MemberInfo>();
                members.AddRange(type.GetFields(BindingFlags.Public | BindingFlags.Instance));
                foreach (PropertyInfo pr in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    if (pr.GetGetMethod() != null && pr.GetIndexParameters().Length == 0) members.Add(pr);
                members.Sort((a, z) => string.CompareOrdinal(a.Name, z.Name));
                vvMembers.Add(type, members);
            }
            string query = vvFilter.Trim();
            List<MemberInfo> visible = query.Length == 0 ? members
                : members.FindAll(member => member.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            if (visible.Count == 0)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22f), "Нет полей по этому запросу.", theme.Dimmed);
                return;
            }
            Rect view = new Rect(b.x, y, b.width, b.yMax - y);
            vvScroll = GUI.BeginScrollView(view, vvScroll, new Rect(0, 0, view.width - 20, visible.Count * 22));
            float ry = 0f;
            foreach (MemberInfo mi in visible)
            {
                Type mt = mi is FieldInfo ? ((FieldInfo)mi).FieldType : ((PropertyInfo)mi).PropertyType;
                object val = null;
                try { val = mi is FieldInfo ? ((FieldInfo)mi).GetValue(vvTarget) : ((PropertyInfo)mi).GetValue(vvTarget, null); }
                catch (Exception) { val = "<ошибка>"; }
                bool editable = EditableScalar(mt) && (val == null || mt.IsInstanceOfType(val))
                    && (mi is FieldInfo field ? !field.IsInitOnly : ((PropertyInfo)mi).GetSetMethod() != null);
                GUI.Label(new Rect(0, ry, 190, 20), UITheme.Colored(mi.Name, UITheme.Teal), theme.Small);
                Rect vr = new Rect(194, ry, view.width - 220, 20);
                if (vvEditField == mi.Name)
                {
                    vvEditText = GUI.TextField(new Rect(vr.x, vr.y, vr.width - 70, 20), vvEditText, theme.Field);
                    if (GUI.Button(new Rect(vr.xMax - 66, vr.y, 66, 20), "OK", theme.ButtonPrimary)
                        && SetMember(mi, mt, vvEditText)) vvEditField = null;
                }
                else if (Simple(mt))
                {
                    string shown = val == null ? "null" : val.ToString();
                    if (mt == typeof(bool) && editable) { if (GUI.Button(vr, shown, theme.Small)) SetMember(mi, mt, (!(bool)val).ToString()); }
                    else if (editable) { if (GUI.Button(vr, shown + UITheme.Colored("  ✎", UITheme.Dim), theme.Small)) { vvEditField = mi.Name; vvEditText = shown; } }
                    else GUI.Label(vr, UITheme.Colored(shown, UITheme.Dim), theme.Small);
                }
                else if (val == null) GUI.Label(vr, UITheme.Colored("null", UITheme.Dim), theme.Small);
                else
                {
                    string shown = val is System.Collections.ICollection ? mt.Name + " [" + ((System.Collections.ICollection)val).Count + "]" : VVTitle(val);
                    if (GUI.Button(vr, UITheme.Colored(shown + "  →", UITheme.Amber), theme.Small)) { ViewVariables(val); GUI.EndScrollView(); return; }
                }
                ry += 22;
            }
            GUI.EndScrollView();
        }

        void DrawVariableList(System.Collections.IList list, Rect area)
        {
            int pages = Mathf.Max(1, (list.Count + VvPageSize - 1) / VvPageSize);
            vvPage = Mathf.Clamp(vvPage, 0, pages - 1);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && vvPage > 0;
            if (GUI.Button(new Rect(area.x, area.y, 50f, 24f), "◄", theme.Button))
            {
                vvPage--;
                vvScroll = Vector2.zero;
            }
            GUI.enabled = enabled && vvPage + 1 < pages;
            if (GUI.Button(new Rect(area.x + 56f, area.y, 50f, 24f), "►", theme.Button))
            {
                vvPage++;
                vvScroll = Vector2.zero;
            }
            GUI.enabled = enabled;
            GUI.Label(new Rect(area.x + 118f, area.y + 2f, area.width - 118f, 22f),
                "Элементов: " + list.Count + "   ·   " + (vvPage + 1) + " / " + pages, theme.Small);
            Rect view = new Rect(area.x, area.y + 29f, area.width, area.height - 29f);
            int first = vvPage * VvPageSize, last = Mathf.Min(list.Count, first + VvPageSize);
            vvScroll = GUI.BeginScrollView(view, vvScroll, new Rect(0f, 0f, view.width - 20f, (last - first) * 23f));
            for (int i = first; i < last; i++)
            {
                float y = (i - first) * 23f;
                object item = list[i];
                Rect name = new Rect(60f, y, view.width - 82f, 22f);
                GUI.Label(new Rect(0f, y, 56f, 22f), "[" + i + "]", theme.Dimmed);
                if (item == null || Simple(item.GetType())) GUI.Label(name, item == null ? "null" : item.ToString(), theme.Small);
                else if (GUI.Button(name, VVTitle(item) + "  →", theme.ButtonGhost))
                {
                    ViewVariables(item);
                    GUI.EndScrollView();
                    return;
                }
            }
            GUI.EndScrollView();
        }

        static string VVTitle(object o)
        {
            if (o is CrewMember) return ((CrewMember)o).Name + " · " + ((CrewMember)o).JobName;
            if (o is ItemEntity) return ((ItemEntity)o).Def.name + " #" + ((ItemEntity)o).Id;
            if (o is Machine) return ((Machine)o).Name + " (" + ((Machine)o).Cls + ")";
            if (o is DoorState) return "дверь " + ((DoorState)o).Info.name;
            if (o is ItemDef) return ((ItemDef)o).type;
            if (o is System.Collections.IList)
            {
                System.Collections.IList l = (System.Collections.IList)o;
                return "список из " + l.Count;
            }
            return o.ToString();
        }

        bool SetMember(MemberInfo mi, Type t, string text)
        {
            try
            {
                if (!EditableScalar(t)) return false;
                string value = t == typeof(float) || t == typeof(double) ? text.Replace(',', '.') : text;
                object parsed = t.IsEnum ? Enum.Parse(t, value, true)
                    : Convert.ChangeType(value, t, System.Globalization.CultureInfo.InvariantCulture);
                if ((parsed is float f && !float.IsFinite(f)) || (parsed is double d && !double.IsFinite(d)))
                    throw new FormatException("Введите конечное число.");
                if (mi is FieldInfo field) field.SetValue(vvTarget, parsed);
                else ((PropertyInfo)mi).SetValue(vvTarget, parsed, null);
                Sim.UpdateAreaPower();
                Toast(mi.Name + " = " + parsed);
                return true;
            }
            catch (Exception e)
            {
                Toast("Не получилось: " + e.Message);
                return false;
            }
        }

        /// <summary>The world click that picks a VV target (when "Выбрать кликом" is on).</summary>
        public bool TryVVPick(StationGame.PickResult r, Int2 cell)
        {
            if (!VVPicking) return false;
            VVPicking = false;
            object o = (object)r.Crew ?? (object)r.Item ?? (object)r.Machine ?? (object)r.Door;
            if (o == null) { List<PipeSeg> pl = Sim.PipesAt(cell); if (pl != null && pl.Count > 0) o = pl[0]; }
            if (o == null) { List<Cable> cl = Sim.CablesAt(cell); if (cl != null && cl.Count > 0) o = cl[0]; }
            if (o == null && r.Object >= 0) o = Sim.Map.File.objects[r.Object];
            if (o != null) ViewVariables(o); else Toast("Здесь нечего смотреть.");
            return true;
        }

        /// <summary>Admin: step onto an isolated level (CentCom, the Thunderdome, the arena, Lavaland, the xenoarch cave).</summary>
        public void TeleportToLevel(string point, string title)
        {
            Vector2 at;
            if (!Sim.LevelPoint(point, out at)) { Toast(title + ": на этой карте нет."); return; }
            Sim.Teleport(Sim.Player, at);
            StationSector s = Sim.SectorAt(at);
            Toast(title + (s != null && !string.IsNullOrEmpty(s.desc) ? " — " + s.desc : ""));
        }

        public void TeleportToThunderHome()
        {
            StationRect th = Sim.Map.File.thunderhome;
            if (th == null || th.w <= 0) { Toast("ThunderHome на этой карте нет."); return; }
            Sim.Player.Position = new Vector2(th.x + th.w * 0.5f, th.y + th.h * 0.5f);
            Toast("ThunderHome: тестовая комната администратора.");
        }

        // ------------------------------------------------------------ storage window

        ItemEntity storageOpen;
        public void OpenStorage(ItemEntity box) { storageOpen = box; game.Sound.Click(); }

        void DrawStorage()
        {
            ItemEntity box = storageOpen;
            if (box == null) return;
            CrewMember me = Sim.Player;
            if (!Sim.StorageReach(me, box) || box.Def.storage <= 0) { storageOpen = null; return; }
            const float cell = 44f;
            int cols = Mathf.Min(7, Mathf.Max(1, box.Def.storage));
            int rows = Mathf.CeilToInt(box.Def.storage / (float)cols);
            Rect r = UIKit.Movable("storage", new Rect((W - (cols * (cell + 4) + 24)) * 0.5f, H - 230 - rows * (cell + 4), cols * (cell + 4) + 24, rows * (cell + 4) + 40), 26f, 36f, W, H);
            UIKit.Panel9(r);
            Block(r);
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 50, 20), "<b>" + box.Def.name + "</b> " + UITheme.Colored(box.Contents.Count + "/" + box.Def.storage, UITheme.Dim), theme.Small);
            if (GUI.Button(new Rect(r.xMax - 30, r.y + 4, 24, 20), "×", theme.ButtonGhost)) { storageOpen = null; return; }
            for (int i = 0; i < box.Def.storage; i++)
            {
                Rect c = new Rect(r.x + 12 + (i % cols) * (cell + 4), r.y + 30 + (i / cols) * (cell + 4), cell, cell);
                theme.BoxLight(c);
                if (i >= box.Contents.Count)
                {
                    // BM storage: an empty slot takes what is in the hand
                    bool canPut = me.HeldItem != null && me.HeldItem != box;
                    if (canPut && c.Contains(Event.current.mousePosition)) theme.Fill(new Rect(c.x + 2, c.y + 2, c.width - 4, c.height - 4), new Color(UITheme.Teal.r, UITheme.Teal.g, UITheme.Teal.b, 0.18f));
                    if (canPut && GUI.Button(c, "", GUIStyle.none)) { string pr = Sim.PutInStorage(me, box); if (pr != null) Toast(pr); return; }
                    continue;
                }
                ItemEntity e = box.Contents[i];
                theme.Sprite(new Rect(c.x + 4, c.y + 4, cell - 8, cell - 8), ContentDB.Instance.ItemSprite(e.Def));
                if (e.Amount > 1) GUI.Label(new Rect(c.x, c.yMax - 16, c.width - 3, 14), e.Amount.ToString(), Mini(theme.Right));
                if (c.Contains(Event.current.mousePosition)) tip = e.Def.name;
                if (GUI.Button(c, "", GUIStyle.none)) { string res = me.HeldItem != null && me.HeldItem != box ? Sim.PutInStorage(me, box) : Sim.TakeFromStorage(me, box, e); if (res != null) Toast(res); return; }
            }
        }

        // ------------------------------------------------------------ welding visor

        Texture2D visorTex;

        /// <summary>Behind a lowered welding visor the world is dark behind a fine grid (BM welding screen overlay).</summary>
        void DrawVisor(CrewMember me)
        {
            if (!StationSim.BehindVisor(me)) return;
            if (visorTex == null)
            {
                const int S = 16;
                visorTex = new Texture2D(S, S, TextureFormat.RGBA32, false);
                Color32[] px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                        px[x + y * S] = (x % 4 == 0 || y % 4 == 0) ? new Color32(0, 0, 0, 235) : new Color32(10, 18, 8, 165);
                visorTex.SetPixels32(px);
                visorTex.filterMode = FilterMode.Point;
                visorTex.wrapMode = TextureWrapMode.Repeat;
                visorTex.Apply();
            }
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, W, H), visorTex, new Rect(0, 0, W / 6f, H / 6f));
        }
    }
}
