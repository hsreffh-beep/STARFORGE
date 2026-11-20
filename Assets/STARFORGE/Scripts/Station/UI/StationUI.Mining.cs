using UnityEngine;

namespace Starforge
{
    /// <summary>The mining equipment vendor (BM prize_list): the points on your ID card buy the miners' gear.</summary>
    public partial class StationUI
    {
        public Vector2? ShowMiningVendor;
        Vector2 vendorScroll;
        string vendorNote;

        void DrawMiningVendor(StationSim sim)
        {
            CrewMember me = sim.Player;
            Vector2 at = ShowMiningVendor.Value;
            if ((at - me.Position).magnitude > 2.5f) { ShowMiningVendor = null; return; }
            Rect r = new Rect((W - 720) * 0.5f, 80, 720, Mathf.Min(H - 160, 600));
            r = Movable("mining0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Вендомат шахтёрского снаряжения", new Color(0.85f, 0.6f, 0.25f));
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowMiningVendor = null; return; }
            ItemEntity id = me.IdCard;
            GUI.Label(new Rect(r.x + 14, r.y + 44, r.width - 28, 22), id == null ? UITheme.Colored("Вставьте ID-карту (наденьте её), чтобы тратить очки.", UITheme.Amber)
                      : "<b>Очки на карте: " + id.MiningPoints + "</b>   " + UITheme.Colored("на счету печи: " + Mathf.FloorToInt(sim.OrmPoints), UITheme.Dim), theme.Label);
            Rect view = new Rect(r.x + 12, r.y + 72, r.width - 24, r.height - 110);
            MiningPrize[] prizes = Mining.Prizes;
            vendorScroll = GUI.BeginScrollView(view, vendorScroll, new Rect(0, 0, view.width - 20, prizes.Length * 46));
            float y = 0;
            foreach (MiningPrize pr in prizes)
            {
                ItemDef d = ContentDB.Instance.Item(pr.item);
                if (d != null) theme.Sprite(new Rect(2, y + 4, 36, 36), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(46, y + 12, view.width - 200, 22), pr.name, theme.Small);
                GUI.enabled = id != null && id.MiningPoints >= pr.cost;
                if (GUI.Button(new Rect(view.width - 130, y + 8, 100, 28), pr.cost + " очк.", theme.Button)) vendorNote = sim.BuyMiningPrize(me, pr, at);
                GUI.enabled = true;
                y += 46;
            }
            GUI.EndScrollView();
            if (vendorNote != null) GUI.Label(new Rect(r.x + 14, r.yMax - 32, r.width - 28, 22), UITheme.Colored(vendorNote, UITheme.Teal), LeftSmall());
        }
    }
}
