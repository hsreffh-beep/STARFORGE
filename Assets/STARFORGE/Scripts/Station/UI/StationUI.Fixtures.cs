using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Windows and world readouts of station fixtures: the camera console (look through any camera), requests console,
    /// newscaster, status displays; numbers drawn on the world (brig cell timers, status displays, pipe meters).
    /// </summary>
    public partial class StationUI
    {
        // ------------------------------------------------------------ cameras

        public Machine CameraView;   // the camera the player looks through (null: the player's own eyes)
        Machine cameraConsole;
        string cameraFilter = "";
        Vector2 cameraScroll;

        /// <summary>Camera console (BM /obj/machinery/computer/security): the list of cameras, grouped by area.</summary>
        void DrawCameraConsole(Machine console, Rect b)
        {
            if (!HasAccess(1) && !HasAccess(4) && !HasAccess(19)) { GUI.Label(new Rect(b.x, b.y, b.width, 30), UITheme.Colored("Доступ запрещён. Нужен доступ службы безопасности.", UITheme.Red), theme.Label); return; }
            List<Machine> cams = Sim.MachinesOf("camera").FindAll(c => !c.Broken);
            cameraFilter = GUI.TextField(new Rect(b.x, b.y, b.width, 26), cameraFilter, 40, theme.Field);
            if (cameraFilter.Length == 0) GUI.Label(new Rect(b.x + 8, b.y + 4, 300, 20), UITheme.Colored("поиск по названию зоны…", UITheme.Dim), theme.Small);
            cams = cams.FindAll(c => cameraFilter.Length == 0 || Sim.Map.File.areas[c.Area].name.ToLower().Contains(cameraFilter.ToLower()));
            cams.Sort((a, c) => string.Compare(Sim.Map.File.areas[a.Area].name, Sim.Map.File.areas[c.Area].name));
            Rect view = new Rect(b.x, b.y + 32, b.width, b.height - 32);
            cameraScroll = GUI.BeginScrollView(view, cameraScroll, new Rect(0, 0, view.width - 20, cams.Count * 28));
            float y = 0;
            foreach (Machine c in cams)
            {
                bool powered = Sim.AreaPowered(c.Area);
                GUI.enabled = powered;
                if (GUI.Button(new Rect(0, y, view.width - 24, 26), Sim.Map.File.areas[c.Area].name + UITheme.Colored("   " + c.Name + (powered ? "" : " · нет питания"), UITheme.Dim), theme.Button))
                {
                    CameraView = c;
                    cameraConsole = console;
                    openMachine = null;
                    Sim.Sfx("terminal", Sim.Player.Position);
                }
                GUI.enabled = true;
                y += 28;
            }
            GUI.EndScrollView();
        }

        /// <summary>While looking through a camera: its name, previous / next, back to your own eyes.</summary>
        void DrawCameraOverlay()
        {
            if (CameraView == null) return;
            if (cameraConsole == null || (cameraConsole.Center - Sim.Player.Position).magnitude > 2.6f || !Sim.Player.CanAct || CameraView.Broken || !Sim.AreaPowered(CameraView.Area)) { CameraView = null; return; }
            Rect r = new Rect((W - 520) * 0.5f, 60, 520, 40);
            theme.Box(r);
            Block(r);
            List<Machine> cams = Sim.MachinesOf("camera").FindAll(c => !c.Broken && Sim.AreaPowered(c.Area));
            int i = cams.IndexOf(CameraView);
            if (GUI.Button(new Rect(r.x + 6, r.y + 6, 32, 28), "◀", theme.Button) && cams.Count > 0) CameraView = cams[(i - 1 + cams.Count) % cams.Count];
            GUI.Label(new Rect(r.x + 44, r.y + 10, 340, 22), UITheme.Colored("● REC ", UITheme.Red) + Sim.Map.File.areas[CameraView.Area].name, theme.Label);
            if (GUI.Button(new Rect(r.x + 390, r.y + 6, 32, 28), "▶", theme.Button) && cams.Count > 0) CameraView = cams[(i + 1) % cams.Count];
            if (GUI.Button(new Rect(r.x + 428, r.y + 6, 86, 28), "Выйти", theme.ButtonDanger)) CameraView = null;
            // scan lines over the picture
            Color old = GUI.color;
            GUI.color = new Color(0.4f, 1f, 0.6f, 0.06f);
            for (float yy = 0; yy < H; yy += 4) GUI.DrawTexture(new Rect(0, yy, W, 1), Texture2D.whiteTexture);
            GUI.color = old;
        }

        // ------------------------------------------------------------ requests, news, status

        string requestText = "";
        int requestDept;
        static readonly string[] RequestDepts = { "engineering", "medical", "security", "science", "supply", "service", "command" };
        static readonly string[] RequestNames = { "Инженерия", "Медицина", "СБ", "Наука", "Снабжение", "Сервис", "Командование" };

        void DrawRequests(Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Отдел:", theme.Small);
            for (int i = 0; i < RequestDepts.Length; i++)
                if (GUI.Button(new Rect(b.x + (i % 4) * 128, b.y + 22 + (i / 4) * 30, 124, 26), RequestNames[i], requestDept == i ? theme.TabActive : theme.Button)) requestDept = i;
            GUI.Label(new Rect(b.x, b.y + 90, b.width, 20), "Сообщение:", theme.Small);
            requestText = GUI.TextField(new Rect(b.x, b.y + 112, b.width - 140, 28), requestText, 160, theme.Field);
            if (GUI.Button(new Rect(b.xMax - 130, b.y + 112, 130, 28), "Отправить", theme.ButtonPrimary))
            {
                string r = Sim.SendRequest(Sim.Player, RequestDepts[requestDept], requestText);
                if (r != null) Toast(r); else { Toast("Запрос отправлен в отдел «" + RequestNames[requestDept] + "»."); requestText = ""; }
            }
            GUI.Label(new Rect(b.x, b.y + 150, b.width, 40), UITheme.Colored("Запрос уходит на рацию отдела; дежурный отвечает и берётся за дело.", UITheme.Dim), theme.Small);
        }

        Vector2 newsScroll;

        void DrawNewscaster(Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "<b>Новости станции " + Sim.StationName + "</b>", theme.H2);
            Rect view = new Rect(b.x, b.y + 28, b.width, b.height - 28);
            newsScroll = GUI.BeginScrollView(view, newsScroll, new Rect(0, 0, view.width - 20, Mathf.Max(10f, Sim.News.Count * 40f)));
            float y = 0;
            for (int i = Sim.News.Count - 1; i >= 0; i--) { GUI.Label(new Rect(4, y, view.width - 30, 38), Sim.News[i], theme.Small); y += 40f; }
            if (Sim.News.Count == 0) GUI.Label(new Rect(4, 4, view.width - 30, 20), UITheme.Colored("Новостей пока нет.", UITheme.Dim), theme.Small);
            GUI.EndScrollView();
        }

        string StatusText(Machine m)
        {
            string t = m.Info.type ?? "";
            if (t.Contains("evac") || t.Contains("shuttle"))
            {
                switch (Sim.Shuttle)
                {
                    case ShuttleState.Called: return "ETA " + Clock(Sim.ShuttleTimer);
                    case ShuttleState.Docked: return "ETD " + Clock(Sim.ShuttleTimer);
                    case ShuttleState.Left: return "ОТБЫЛ";
                }
                return Sim.TimeText;
            }
            if (t.Contains("ai")) return Sim.Alert == AlertLevel.Green ? ":)" : Sim.Alert == AlertLevel.Blue ? ":|" : "!!";
            return Sim.TimeText;
        }

        void DrawStatusWindow(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 60), "<size=40><b>" + StatusText(m) + "</b></size>", theme.Label);
            GUI.Label(new Rect(b.x, b.y + 70, b.width, 40), UITheme.Colored("Табло показывает время смены, а при вызове шаттла — отсчёт до его прибытия и отбытия.", UITheme.Dim), theme.Small);
        }

        // ------------------------------------------------------------ numbers in the world

        /// <summary>Brig cell timers count down over their screens, status displays show their text, meters their pressure.</summary>
        void DrawWorldReadouts(StationSim sim)
        {
            Camera cam = game.CameraRig.Cam;
            foreach (BrigCell cell in sim.BrigCells)
            {
                if (!FogOfWar.Visible(cell.Timer.Center) || !FogOfWar.Visible(SpriteCenter(sim, cell.Timer))) continue;
                string txt = cell.Prisoner != null ? Clock(cell.Prisoner.BrigTimer) : cell.Name;
                ScreenText(cam, SpriteCenter(sim, cell.Timer), txt, cell.Prisoner != null ? new Color(1f, 0.35f, 0.3f) : new Color(0.4f, 1f, 0.5f), 0.8f);
            }
            foreach (Machine m in sim.MachinesOf("status_display"))
                if ((m.ObjIndex < 0 || !sim.Map.Removed[m.ObjIndex]) && FogOfWar.Visible(m.Center) && FogOfWar.Visible(SpriteCenter(sim, m)))   // not one gone with its shuttle
                ScreenText(cam, SpriteCenter(sim, m), StatusText(m), new Color(0.45f, 0.9f, 1f), 0.8f);
            CrewMember me = sim.Player;
            foreach (Machine m in sim.MachinesOf("meter"))
            {
                if ((m.Center - me.Position).magnitude > 4f || !FogOfWar.Visible(m.Center)) continue;
                List<PipeSeg> l = sim.PipesAt(m.Cell);
                GasMix g = l != null && l.Count > 0 ? sim.PipeNet(l[0].Net) : null;
                if (g != null) WorldLabel(cam, m.Center + new Vector2(0f, 0.45f), g.Pressure.ToString("0") + " кПа", new Color(1f, 0.85f, 0.4f));
            }
        }

        /// <summary>Where a wall-mounted machine is actually drawn: its tile plus the BM pixel_x / pixel_y of the map object.</summary>
        static Vector2 SpriteCenter(StationSim sim, Machine m)
        {
            Vector2 c = m.Center;
            if (m.ObjIndex >= 0 && m.ObjIndex < sim.Map.File.objects.Length)
            {
                StationObject o = sim.Map.File.objects[m.ObjIndex];
                c += new Vector2(o.px / 32f, o.py / 32f);
            }
            return c;
        }

        /// <summary>Text on a screen in the world (status displays, brig timers): centred on the screen, sized to the zoom so it
        /// never spills past the screen's width (worldWidth tiles); hidden when too small to read.</summary>
        GUIStyle screenStyle;

        void ScreenText(Camera cam, Vector2 at, string text, Color color, float worldWidth)
        {
            if (string.IsNullOrEmpty(text)) return;
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(at.x, at.y, 0f));
            if (sp.x < 0 || sp.x > Screen.width || sp.y < 0 || sp.y > Screen.height) return;
            float ppu = (cam.WorldToScreenPoint(new Vector3(at.x + 1f, at.y, 0f)).x - sp.x) / Scale;   // GUI pixels per tile
            if (screenStyle == null) screenStyle = new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = false, clipping = TextClipping.Clip };
            GUIStyle st = screenStyle;
            int size = Mathf.Clamp(Mathf.RoundToInt(ppu * 0.3f), 1, 16);
            st.fontSize = size;
            float w = st.CalcSize(new GUIContent(text)).x;
            if (w > ppu * worldWidth) { size = Mathf.Max(1, Mathf.FloorToInt(size * ppu * worldWidth / w)); st.fontSize = size; }
            if (size < 6) return;
            Vector2 p = new Vector2(sp.x / Scale, (Screen.height - sp.y) / Scale);
            float h = ppu * 0.4f;
            GUI.Label(new Rect(p.x - ppu * worldWidth * 0.5f, p.y - h * 0.5f, ppu * worldWidth, h), UITheme.Colored(text, color), st);
        }

        void WorldLabel(Camera cam, Vector2 at, string text, Color color)
        {
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(at.x, at.y, 0f));
            if (sp.x < 0 || sp.x > Screen.width || sp.y < 0 || sp.y > Screen.height) return;
            Vector2 p = new Vector2(sp.x / Scale, (Screen.height - sp.y) / Scale);
            GUIContent c = new GUIContent(text);
            Vector2 size = theme.Small.CalcSize(c);
            Rect r = new Rect(p.x - size.x * 0.5f - 3, p.y - 9, size.x + 6, 17);
            theme.Fill(r, new Color(0f, 0.02f, 0.04f, 0.75f));
            GUI.Label(new Rect(r.x + 3, r.y - 1, size.x + 2, 18), UITheme.Colored(text, color), theme.Small);
        }
    }
}
