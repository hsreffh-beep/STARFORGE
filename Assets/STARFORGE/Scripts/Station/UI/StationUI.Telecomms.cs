using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// A telecommunications machine through the multitool (BM machine_interactions: the identification string, the
    /// network, power, the frequency filter, the links, the multitool buffer; a server's traffic log).
    /// </summary>
    public partial class StationUI
    {
        string tcommsNote;
        Vector2 tcommsScroll;

        static string FreqText(int f) { return (f / 10) + "." + (f % 10); }

        void DrawTelecomms(Machine m, Rect b)
        {
            TcommsNode n = Sim.TcommsOf(m);
            if (n == null) { GUI.Label(b, "Эта машина не в сети связи.", theme.Label); return; }
            CrewMember me = Sim.Player;
            bool tool = me != null && me.HeldItem != null && me.HeldItem.Def.tool == "multitool";
            float y = b.y;
            string kind = n.Kind == "receiver" ? "приёмник" : n.Kind == "hub" ? "хаб" : n.Kind == "bus" ? "шина" : n.Kind == "processor" ? "процессор"
                        : n.Kind == "server" ? "сервер" : n.Kind == "broadcaster" ? "вещатель" : n.Kind == "relay" ? "ретранслятор" : n.Kind;
            bool on = Sim.TcommsOn(n);
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>" + n.Id + "</b>  ·  " + kind + "  ·  сеть «" + n.Network + "»  ·  " + (on ? UITheme.Colored("работает", UITheme.Green) : UITheme.Colored(n.Toggled ? (n.EmpTimer > 0f ? "сбой (ЭМИ)" : "нет питания") : "выключен", UITheme.Red)), theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Трафик: " + n.Traffic + "   Частоты: " + (n.Freq.Count == 0 ? "все" : string.Join(", ", n.Freq.ConvertAll(FreqText).ToArray())), theme.Small);
            y += 24;
            if (!tool)
            {
                GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Настраивается мультитулом: возьмите его в руку.", UITheme.Amber), theme.Small);
                y += 26;
            }
            GUI.enabled = tool;
            if (GUI.Button(new Rect(b.x, y, 150, 28), n.Toggled ? "Выключить" : "Включить", theme.Button)) tcommsNote = Sim.TcommsToggle(n);
            if (GUI.Button(new Rect(b.x + 156, y, 170, 28), "В буфер мультитула", theme.Button)) tcommsNote = Sim.TcommsBufferAdd(n);
            if (GUI.Button(new Rect(b.x + 332, y, 230, 28), "Связать с буфером" + (Sim.TcommsBuffer != null ? " (" + Sim.TcommsBuffer.Id + ")" : ""), theme.ButtonPrimary)) tcommsNote = Sim.TcommsLink(n);
            if (GUI.Button(new Rect(b.x + 568, y, 150, 28), "Сеть: tcommsat", theme.Button)) tcommsNote = Sim.TcommsSetNetwork(n, "tcommsat");
            GUI.enabled = true;
            y += 34;
            if (tcommsNote != null) { GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored(tcommsNote, UITheme.Teal), theme.Small); y += 22; }
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Связи (" + n.Links.Count + ")</b>", theme.Small);
            y += 22;
            float listH = n.Kind == "server" ? (b.yMax - y) * 0.45f : b.yMax - y;
            Rect view = new Rect(b.x, y, b.width, listH);
            tcommsScroll = GUI.BeginScrollView(view, tcommsScroll, new Rect(0, 0, view.width - 20, n.Links.Count * 26));
            float ly = 0;
            foreach (TcommsNode o in n.Links.ToArray())
            {
                GUI.Label(new Rect(4, ly + 3, view.width - 160, 20), o.Id + "  " + UITheme.Colored(Sim.TcommsOn(o) ? "в сети" : "нет связи", Sim.TcommsOn(o) ? UITheme.Dim : UITheme.Red), theme.Small);
                GUI.enabled = tool;
                if (GUI.Button(new Rect(view.width - 140, ly, 110, 24), "Отвязать", theme.Button)) tcommsNote = Sim.TcommsUnlink(n, o);
                GUI.enabled = true;
                ly += 26;
            }
            GUI.EndScrollView();
            if (n.Kind == "server")
            {
                float sy = view.yMax + 8;
                GUI.Label(new Rect(b.x, sy, b.width, 20), "<b>Журнал сервера</b> (" + n.Log.Count + " записей, последние)", theme.Small);
                sy += 22;
                for (int i = Mathf.Max(0, n.Log.Count - 8); i < n.Log.Count && sy < b.yMax - 18; i++) { GUI.Label(new Rect(b.x, sy, b.width, 18), n.Log[i], MiniL()); sy += 18; }
            }
        }
    }
}
