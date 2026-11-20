using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The RCD and RPD windows (BM tgui RapidConstructionDevice / RapidPipeDispenser), opened with Z on the device in hand:
    ///   - RCD: the matter gauge, the mode (floors and walls, deconstruction, airlocks) with what each costs, loading from
    ///     the other hand.
    ///   - RPD: the category (atmos pipes, devices, plumbing ducts), lay or erase, the piping layer 1–5, the pipe colour,
    ///     the device and the way it faces (or where you look).
    ///   - The plumbing constructor: its blueprints with matter cost.
    /// Changes apply at once; the device then works on tiles with a click as before.
    /// </summary>
    public partial class StationUI
    {
        ItemEntity openRapid;
        static readonly int[] RpdDirs = { 0, 1, 4, 2, 8 };
        static readonly string[] RpdDirNames = { "куда смотрю", "север", "восток", "юг", "запад" };

        public void OpenRapid(ItemEntity e) { openRapid = openRapid == e ? null : e; }

        static bool IsRcdAmmo(ItemEntity o)
        {
            if (o == null) return false;
            string t = o.Def.type;
            return t.StartsWith("/obj/item/rcd_ammo") || t.StartsWith("/obj/item/stack/sheet/plasteel") || t.StartsWith("/obj/item/stack/sheet/metal") || t.StartsWith("/obj/item/stack/sheet/glass");
        }

        void DrawRapid(StationSim sim)
        {
            ItemEntity e = openRapid;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openRapid = null; return; }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { openRapid = null; Event.current.Use(); return; }
            bool rcd = StationSim.IsRcd(e.Def), rpd = StationSim.IsRpd(e.Def), plumb = StationSim.IsPlumbRcd(e.Def);
            float h = rpd ? 470f : plumb ? 120f + StationSim.PlumbKinds.Length * 30f : 300f;
            Rect r = new Rect(W - 520, 120, 500, h);
            r = Movable("rapid", r);   // drag it by its title out of the way
            theme.Panel(r, e.Def.name, UITheme.Amber);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openRapid = null; return; }
            Rect b = new Rect(r.x + 16, r.y + 46, r.width - 32, r.height - 58);
            if (rcd) DrawRcdPanel(sim, me, e, b);
            else if (rpd) DrawRpdPanel(e, b);
            else if (plumb) DrawPlumbPanel(sim, me, e, b);
        }

        void DrawMatter(StationSim sim, ItemEntity e, Rect b, int max)
        {
            int matter = sim.Matter(e);
            GUI.Label(new Rect(b.x, b.y, 160, 20), "Материя: <b>" + matter + "</b> / " + max, theme.Label);
            theme.Bar(new Rect(b.x + 170, b.y + 6, b.width - 170, 10), max > 0 ? matter / (float)max : 0f, matter < max * 0.15f ? UITheme.Red : UITheme.Amber);
        }

        void DrawRcdPanel(StationSim sim, CrewMember me, ItemEntity e, Rect b)
        {
            DrawMatter(sim, e, b, StationSim.RcdMaxMatter);
            float y = b.y + 30;
            string[] costs = { "покрытие 1–3, стена 16 (2 с)", "стена 25 (4 с), пол 33 (5 с), шлюз 32 (5 с)", "шлюз 16 (5 с)" };
            for (int i = 0; i < StationSim.RcdModes.Length; i++)
            {
                if (GUI.Button(new Rect(b.x, y, 170, 30), StationSim.RcdModes[i], e.Mode == i ? theme.TabActive : theme.Tab)) { e.Mode = i; sim.Sfx("button", me.Position); }
                GUI.Label(new Rect(b.x + 180, y + 6, b.width - 180, 20), UITheme.Colored(costs[i], UITheme.Dim), theme.Small);
                y += 36;
            }
            y += 6;
            ItemEntity other = me.OtherHand;
            GUI.enabled = IsRcdAmmo(other);
            if (GUI.Button(new Rect(b.x, y, 260, 30), other != null && GUI.enabled ? "Зарядить: " + other.Def.name : "Зарядить из другой руки", theme.ButtonPrimary)) Toast(sim.RapidInHand(me, e));
            GUI.enabled = true;
            y += 38;
            GUI.Label(new Rect(b.x, y, b.width, 54), UITheme.Colored("Листы металла и стекла дают 4 единицы, пласталь 12, картридж материи 80, большой картридж 320. Клик по клетке на расстоянии до 7 тайлов выполняет выбранный режим. Укреплённые стены разбирает только боевой RCD.", UITheme.Dim), LeftSmall());
        }

        void DrawRpdPanel(ItemEntity e, Rect b)
        {
            int cat = e.Mode == 3 ? 1 : e.Mode == 2 ? 2 : 0;
            string[] cats = { "Трубы", "Устройства", "Сантехника" };
            for (int i = 0; i < cats.Length; i++)
                if (GUI.Button(new Rect(b.x + i * 122, b.y, 118, 28), cats[i], cat == i ? theme.TabActive : theme.Tab))
                {
                    if (i == 0) { e.Mode = 0; e.Uses = 0; }
                    else if (i == 1) { e.Mode = 3; e.Uses = 0; }
                    else e.Mode = 2;
                }
            bool erase = e.Mode == 1;
            if (GUI.Button(new Rect(b.xMax - 100, b.y, 100, 28), "Удаление", erase ? theme.ButtonDanger : theme.Tab)) e.Mode = erase ? 0 : 1;
            float y = b.y + 40;
            if (erase)
            {
                GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Режим удаления: клик по клетке снимает верхнюю трубу или канал. Газ из снятой трубы выходит в помещение.", UITheme.Amber), LeftSmall());
                return;
            }
            if (e.Mode == 0)
            {
                int layer = e.SigCode >= 1 && e.SigCode <= 5 ? e.SigCode : 3;
                GUI.Label(new Rect(b.x, y + 5, 100, 20), "Слой труб:", theme.Small);
                for (int l = 1; l <= 5; l++)
                    if (GUI.Button(new Rect(b.x + 100 + (l - 1) * 44, y, 40, 28), l.ToString(), layer == l ? theme.TabActive : theme.Tab)) e.SigCode = l;
                y += 38;
                GUI.Label(new Rect(b.x, y, b.width, 20), "Цвет трубы:", theme.Small);
                y += 22;
                int color = Mathf.Clamp(e.Uses % StationSim.RpdColors.Length, 0, StationSim.RpdColors.Length - 1);
                for (int i = 0; i < StationSim.RpdColors.Length; i++)
                {
                    Rect cr = new Rect(b.x + (i % 3) * (b.width / 3f), y + (i / 3) * 32, b.width / 3f - 6, 28);
                    Color tint = StationRenderer.PipeTint(new PipeSeg { Color = StationSim.RpdColors[i], Kind = "pipe" });
                    theme.Fill(new Rect(cr.x, cr.y, 6, cr.height), tint);
                    if (GUI.Button(new Rect(cr.x + 7, cr.y, cr.width - 7, cr.height), StationSim.RpdColorNames[i], color == i ? theme.TabActive : theme.Tab)) e.Uses = i;
                }
                y += 3 * 32 + 8;
                GUI.Label(new Rect(b.x, y, b.width, 70), UITheme.Colored("Клик по соседней клетке кладёт трубу на выбранный слой. Она сама соединяется с трубами этого слоя и с узлами устройств рядом, соседние трубы поворачиваются к ней. Трубы разных слоёв не соединяются: переходите между ними через многослойный переходник.", UITheme.Dim), LeftSmall());
                return;
            }
            if (e.Mode == 3)
            {
                int dev = Mathf.Clamp(e.Uses, 0, StationSim.RpdDevices.Length - 1);
                for (int i = 0; i < StationSim.RpdDevices.Length; i++)
                {
                    Rect dr = new Rect(b.x + (i % 2) * (b.width / 2f), y + (i / 2) * 30, b.width / 2f - 6, 26);
                    if (GUI.Button(dr, StationSim.RpdDevices[i].Name, dev == i ? theme.TabActive : theme.Tab)) e.Uses = i;
                }
                y += ((StationSim.RpdDevices.Length + 1) / 2) * 30 + 8;
                GUI.Label(new Rect(b.x, y + 5, 110, 20), "Направление:", theme.Small);
                for (int i = 0; i < RpdDirs.Length; i++)
                    if (GUI.Button(new Rect(b.x + 110 + i * 74, y, 70, 28), RpdDirNames[i], e.RpdDir == RpdDirs[i] ? theme.TabActive : theme.Tab)) e.RpdDir = RpdDirs[i];
                y += 38;
                GUI.Label(new Rect(b.x, y, b.width, 70), UITheme.Colored("Устройство ставится на средний слой (2) выходом в выбранную сторону, вход сзади; у фильтра и смесителя третий узел сбоку. Трубы этого слоя рядом сразу поворачиваются к его узлам. Новое устройство выключено: настройте его кликом.", UITheme.Dim), LeftSmall());
                return;
            }
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Каналы для жидкостей (сантехника): клик по клетке прокладывает канал, он соединяется с соседними каналами и машинами химии.", UITheme.Dim), LeftSmall());
        }

        void DrawPlumbPanel(StationSim sim, CrewMember me, ItemEntity e, Rect b)
        {
            DrawMatter(sim, e, b, StationSim.PlumbMaxMatter);
            float y = b.y + 30;
            for (int i = 0; i < StationSim.PlumbKinds.Length; i++)
            {
                StationSim.PlumbKind k = StationSim.PlumbKinds[i];
                if (GUI.Button(new Rect(b.x, y, 260, 26), k.name, e.Mode == i ? theme.TabActive : theme.Tab)) { e.Mode = i; sim.Sfx("button", me.Position); }
                GUI.Label(new Rect(b.x + 270, y + 4, b.width - 270, 20), UITheme.Colored(k.cost + " материи, " + k.delay.ToString("0.#") + " с", UITheme.Dim), theme.Small);
                y += 30;
            }
            ItemEntity other = me.OtherHand;
            GUI.enabled = IsRcdAmmo(other);
            if (GUI.Button(new Rect(b.x, y + 4, 260, 28), "Зарядить из другой руки", theme.ButtonPrimary)) Toast(sim.PlumbRcdInHand(me, e));
            GUI.enabled = true;
        }
    }
}
