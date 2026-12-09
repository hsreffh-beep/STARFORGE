using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The R&amp;D console's tech web (BM techweb nodes and their prerequisites) as a map you explore: every node a card in
    /// the column of its depth, traces from what it needs, pulses running along researched paths. Drag the board, wheel to
    /// zoom, click a card: its designs, cost and prerequisites on the side; researching it scans for a moment, then the
    /// card lights up and its new links come alive.
    /// </summary>
    public partial class StationUI
    {
        readonly Dictionary<string, Vector2> techPos = new Dictionary<string, Vector2>();
        Vector2 techPan = new Vector2(30f, 30f);
        float techZoom = 1f;
        string techSelected, techScanning;
        float techScanStart;
        readonly Dictionary<string, float> techLit = new Dictionary<string, float>();
        bool techDragging;
        Vector2 techDragFrom, techPanFrom;
        const float CardW = 176f, CardH = 52f, ColW = 230f, RowH = 70f;

        void LayoutTech()
        {
            if (techPos.Count > 0) return;
            List<TechNode> nodes = ContentDB.Instance.Nodes;
            Dictionary<string, int> depth = new Dictionary<string, int>();
            System.Func<TechNode, int> deep = null;
            deep = n =>
            {
                int d;
                if (depth.TryGetValue(n.id, out d)) return d;
                depth[n.id] = 0;   // cycle guard
                d = 0;
                foreach (string p in n.prereqs) { TechNode pn = ContentDB.Instance.Node(p); if (pn != null) d = Mathf.Max(d, deep(pn) + 1); }
                depth[n.id] = d;
                return d;
            };
            foreach (TechNode n in nodes) deep(n);
            // columns by depth; inside a column, ordered by where their prerequisites sit (fewer crossings)
            Dictionary<int, List<TechNode>> cols = new Dictionary<int, List<TechNode>>();
            foreach (TechNode n in nodes) { List<TechNode> l; if (!cols.TryGetValue(depth[n.id], out l)) { l = new List<TechNode>(); cols[depth[n.id]] = l; } l.Add(n); }
            List<int> keys = new List<int>(cols.Keys);
            keys.Sort();
            foreach (int d in keys)
            {
                List<TechNode> l = cols[d];
                l.Sort((a, b) => Anchor(a).CompareTo(Anchor(b)));
                for (int i = 0; i < l.Count; i++) techPos[l[i].id] = new Vector2(d * ColW, i * RowH);
            }
        }

        float Anchor(TechNode n)
        {
            float s = 0f; int k = 0;
            foreach (string p in n.prereqs) { Vector2 v; if (techPos.TryGetValue(p, out v)) { s += v.y; k++; } }
            return k > 0 ? s / k : n.cost * 0.001f;
        }

        Machine techScanningConsole;

        void DrawResearchTree(Machine m, Rect view, bool canUse)
        {
            if (!canUse || (techScanning != null && techScanningConsole != m)) techScanning = null;
            LayoutTech();
            Event e = Event.current;
            Rect side = new Rect(view.xMax - 250f, view.y, 250f, view.height);
            Rect board = new Rect(view.x, view.y, view.width - 258f, view.height);
            UIKit.Draw9(board, UIKit.Field, 10f);
            // drag and zoom the board
            if (board.Contains(e.mousePosition))
            {
                if (e.type == EventType.ScrollWheel) { float z = techZoom; techZoom = Mathf.Clamp(techZoom * (e.delta.y > 0 ? 0.9f : 1.1f), 0.45f, 1.5f); Vector2 mp = e.mousePosition - board.position; techPan = mp - (mp - techPan) * (techZoom / z); e.Use(); }
                if (e.type == EventType.MouseDown && e.button == 0) { techDragging = true; techDragFrom = e.mousePosition; techPanFrom = techPan; }
            }
            if (techDragging && e.type == EventType.MouseDrag) { techPan = techPanFrom + (e.mousePosition - techDragFrom); e.Use(); }
            if (e.rawType == EventType.MouseUp) techDragging = false;

            GUI.BeginGroup(board);
            float t = Time.unscaledTime;
            List<TechNode> nodes = ContentDB.Instance.Nodes;
            // traces first, under the cards: from the prerequisite's right edge to the node's left edge, an elbow
            foreach (TechNode n in nodes)
            {
                Vector2 to;
                if (!techPos.TryGetValue(n.id, out to)) continue;
                foreach (string p in n.prereqs)
                {
                    Vector2 from;
                    if (!techPos.TryGetValue(p, out from)) continue;
                    bool done = Sim.Researched.Contains(p) && Sim.Researched.Contains(n.id);
                    bool open = Sim.Researched.Contains(p) && !Sim.Researched.Contains(n.id);
                    Color c = done ? new Color(0.35f, 1f, 0.6f, 0.75f) : open ? new Color(0.35f, 0.85f, 1f, 0.7f) : new Color(0.35f, 0.45f, 0.65f, 0.35f);
                    Vector2 a = Board(from + new Vector2(CardW, CardH * 0.5f)), b = Board(to + new Vector2(0f, CardH * 0.5f));
                    float mid = (a.x + b.x) * 0.5f;
                    float w = Mathf.Max(1f, 2f * techZoom);
                    Line(new Vector2(a.x, a.y), new Vector2(mid, a.y), w, c);
                    Line(new Vector2(mid, a.y), new Vector2(mid, b.y), w, c);
                    Line(new Vector2(mid, b.y), new Vector2(b.x, b.y), w, c);
                    if (done || open)
                    {
                        // a pulse running along the trace
                        float len = Mathf.Abs(mid - a.x) + Mathf.Abs(b.y - a.y) + Mathf.Abs(b.x - mid);
                        float s = Mathf.Repeat(t * 120f + from.y, Mathf.Max(1f, len));
                        Vector2 q = s < mid - a.x ? new Vector2(a.x + s, a.y) : s < (mid - a.x) + Mathf.Abs(b.y - a.y) ? new Vector2(mid, a.y + Mathf.Sign(b.y - a.y) * (s - (mid - a.x))) : new Vector2(mid + (s - (mid - a.x) - Mathf.Abs(b.y - a.y)), b.y);
                        UIKit.GlowAt(q, 7f * techZoom, new Color(c.r, c.g, c.b, 0.9f));
                    }
                }
            }
            // the cards
            foreach (TechNode n in nodes)
            {
                Vector2 p;
                if (!techPos.TryGetValue(n.id, out p)) continue;
                Vector2 tl = Board(p);
                Rect card = new Rect(tl.x, tl.y, CardW * techZoom, CardH * techZoom);
                if (card.xMax < 0 || card.yMax < 0 || card.x > board.width || card.y > board.height) continue;
                bool done = Sim.Researched.Contains(n.id), avail = Sim.CanResearch(n);
                float lit;
                techLit.TryGetValue(n.id, out lit);
                if (done && lit > 0f) UIKit.GlowAt(card.center, card.width * (0.7f + lit * 0.6f), new Color(0.4f, 1f, 0.6f, 0.5f * lit));
                if (avail) UIKit.GlowAt(card.center, card.width * 0.65f, new Color(0.3f, 0.85f, 1f, 0.10f + 0.07f * Mathf.Sin(t * 3f + p.y)));
                UIKit.Draw9(card, done ? UIKit.SlotGood : avail ? UIKit.SlotHot : UIKit.Slot, 9f);
                if (techSelected == n.id) { Color k = GUI.color; GUI.color = new Color(1f, 0.9f, 0.4f, 1f); UIKit.Draw9(new Rect(card.x - 2, card.y - 2, card.width + 4, card.height + 4), UIKit.Tab, 9f); GUI.color = k; }
                // the node's picture: what its first design makes (BM techweb shows the design icons)
                Sprite icon = NodeIcon(n);
                float iconW = 0f;
                if (icon != null)
                {
                    float sz = card.height - 10f * techZoom;
                    Color k = GUI.color;
                    if (!done && !avail) GUI.color = new Color(1f, 1f, 1f, 0.45f);
                    theme.Sprite(new Rect(card.x + 5f * techZoom, card.y + (card.height - sz) * 0.5f, sz, sz), icon);
                    GUI.color = k;
                    iconW = sz + 4f * techZoom;
                }
                if (techZoom > 0.6f)
                {
                    float half = (card.height - 6f) * 0.5f;
                    GUI.Label(new Rect(card.x + 8f + iconW, card.y + 3f, card.width - 14f - iconW, half), UITheme.Colored("<b>" + n.name + "</b>", done ? new Color(0.75f, 1f, 0.8f) : avail ? Color.white : UITheme.Dim), CardText());
                    GUI.Label(new Rect(card.x + 8f + iconW, card.y + 3f + half, card.width - 14f - iconW, half), UITheme.Colored(done ? "изучено" : n.cost + " очк. · " + n.designs.Length + " черт.", done ? UITheme.Green : avail ? UITheme.Teal : UITheme.Dim), CardText());
                }
                if (techScanning == n.id)
                {
                    float k = Mathf.Clamp01((t - techScanStart) / 1.6f);
                    theme.Fill(new Rect(card.x + 4f, card.yMax - 4f, (card.width - 8f) * k, 2f), new Color(0.4f, 1f, 0.9f, 1f));
                    theme.Fill(new Rect(card.x + 4f + (card.width - 8f) * Mathf.Repeat(t * 1.5f, 1f), card.y + 3f, 2f, card.height - 6f), new Color(0.6f, 1f, 1f, 0.6f));
                }
                if (e.type == EventType.MouseUp && e.button == 0 && card.Contains(e.mousePosition) && (e.mousePosition - (techDragFrom - board.position)).magnitude < 6f)
                { techSelected = n.id; game.Sound.Click(); }
            }
            GUI.EndGroup();
            List<string> fading = new List<string>(techLit.Keys);
            foreach (string id in fading) if (e.type == EventType.Repaint) techLit[id] = Mathf.Max(0f, techLit[id] - Time.unscaledDeltaTime * 0.6f);

            // finish a scan
            if (techScanning != null && t - techScanStart > 1.6f)
            {
                TechNode sn = ContentDB.Instance.Node(techScanning);
                techScanning = null;
                if (sn != null && Sim.Research(sn, Sim.Player)) { techLit[sn.id] = 1f; Toast("Изучено: " + sn.name); game.Sound.Build(); }
            }

            // the side panel
            UIKit.Panel9(side);
            TechNode sel = ContentDB.Instance.Node(techSelected);
            if (sel == null)
            {
                GUI.Label(new Rect(side.x + 14f, side.y + 14f, side.width - 28f, 120f), UITheme.Colored("Выберите узел на карте технологий.\n\nПеретаскивайте карту мышью, колесо — масштаб.\nГолубые узлы доступны к изучению, зелёные изучены.", UITheme.Dim), theme.Small);
                return;
            }
            bool selDone = Sim.Researched.Contains(sel.id), selAvail = Sim.CanResearch(sel);
            GUI.Label(new Rect(side.x + 14f, side.y + 10f, side.width - 28f, 40f), "<b>" + sel.name + "</b>", theme.H2);
            GUI.Label(new Rect(side.x + 14f, side.y + 46f, side.width - 28f, 70f), UITheme.Colored(sel.desc, UITheme.Dim), theme.Small);
            float y = side.y + 118f;
            GUI.Label(new Rect(side.x + 14f, y, side.width - 28f, 18f), "Стоимость: <b>" + sel.cost + "</b> очков", theme.Small); y += 22f;
            if (sel.prereqs.Length > 0)
            {
                GUI.Label(new Rect(side.x + 14f, y, side.width - 28f, 18f), "Требует:", theme.Small); y += 18f;
                foreach (string p in sel.prereqs)
                {
                    TechNode pn = ContentDB.Instance.Node(p);
                    bool have = Sim.Researched.Contains(p);
                    GUI.Label(new Rect(side.x + 22f, y, side.width - 36f, 18f), UITheme.Colored((have ? "✔ " : "✖ ") + (pn != null ? pn.name : p), have ? UITheme.Green : UITheme.Red), MiniL()); y += 16f;
                }
                y += 6f;
            }
            GUI.Label(new Rect(side.x + 14f, y, side.width - 28f, 18f), "Чертежи (" + sel.designs.Length + "):", theme.Small); y += 18f;
            for (int i = 0; i < sel.designs.Length && y < side.yMax - 64f; i++)
            {
                DesignDef d = ContentDB.Instance.Design(sel.designs[i]);
                Sprite ds = d != null ? ContentDB.Instance.ItemSprite(ContentDB.Instance.Item(d.path)) : null;
                if (ds != null) theme.Sprite(new Rect(side.x + 16f, y, 20f, 20f), ds);
                GUI.Label(new Rect(side.x + 40f, y + 2f, side.width - 54f, 16f), UITheme.Colored(d != null ? d.name : sel.designs[i], UITheme.Text), MiniL()); y += 22f;
            }
            Rect btn = new Rect(side.x + 14f, side.yMax - 44f, side.width - 28f, 32f);
            if (selDone) GUI.Label(btn, UITheme.Colored("Изучено", UITheme.Green), theme.Center);
            else if (techScanning == sel.id) GUI.Label(btn, UITheme.Colored("Сканирование…", UITheme.Teal), theme.Center);
            else
            {
                GUI.enabled = canUse && selAvail && Sim.ResearchPoints >= sel.cost && techScanning == null;
                if (GUI.Button(btn, !selAvail ? "Сначала предпосылки" : Sim.ResearchPoints < sel.cost ? "Мало очков" : "Изучить", theme.ButtonPrimary))
                {
                    techScanning = sel.id;
                    techScanningConsole = m;
                    techScanStart = Time.unscaledTime;
                    game.Sound.PlayAt("terminal", Sim.Player.Position, Sim.Player.Position);
                }
                GUI.enabled = true;
            }
        }

        GUIStyle cardText;
        GUIStyle CardText()
        {
            if (cardText == null)
            {
                cardText = new GUIStyle(MiniL());
                cardText.padding = new RectOffset(0, 0, 0, 0);
                cardText.margin = new RectOffset(0, 0, 0, 0);
                cardText.clipping = TextClipping.Overflow;
            }
            return cardText;
        }

        Vector2 Board(Vector2 p) { return techPan + p * techZoom; }

        readonly Dictionary<string, Sprite> techIcon = new Dictionary<string, Sprite>();

        /// <summary>The first of a node's designs that has an item picture (cached).</summary>
        Sprite NodeIcon(TechNode n)
        {
            Sprite s;
            if (techIcon.TryGetValue(n.id, out s)) return s;
            s = null;
            foreach (string id in n.designs)
            {
                DesignDef d = ContentDB.Instance.Design(id);
                if (d == null) continue;
                s = ContentDB.Instance.ItemSprite(ContentDB.Instance.Item(d.path));
                if (s != null) break;
            }
            techIcon[n.id] = s;
            return s;
        }

        void Line(Vector2 a, Vector2 b, float w, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Rect r = a.x == b.x ? new Rect(a.x - w * 0.5f, Mathf.Min(a.y, b.y), w, Mathf.Abs(b.y - a.y) + w) : new Rect(Mathf.Min(a.x, b.x), a.y - w * 0.5f, Mathf.Abs(b.x - a.x) + w, w);
            theme.Fill(r, c);
        }
    }
}
