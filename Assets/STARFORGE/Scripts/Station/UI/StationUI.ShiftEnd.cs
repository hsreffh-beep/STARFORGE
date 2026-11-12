using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The end of the shift (BM round end): the emergency shuttle has jumped away with the escape pods. Once it is gone
    /// a card slides in with what became of you (evacuated, left behind, dead), the crew's tally and your objectives.
    /// You can go back to the menu or stay on the empty station.
    /// </summary>
    public partial class StationUI
    {
        float shiftEndAt = -1f;
        bool shiftEndClosed;
        StationSim shiftEndSim;

        void DrawShiftEnd(StationSim sim)
        {
            if (sim == null || sim.Player == null) return;
            if (sim != shiftEndSim) { shiftEndSim = sim; shiftEndAt = -1f; shiftEndClosed = false; }
            if (!sim.ShiftOver || shiftEndClosed) return;
            StationSector here = sim.SectorAt(sim.Player.Position);
            if (shiftEndAt < 0f || sim.Player.InTransit || (here != null && here.kind == "transit")) shiftEndAt = Time.unscaledTime;   // still flying: wait for the landing   // still flying to CentCom: wait for the landing
            float t = Time.unscaledTime - shiftEndAt;
            if (t < StationSim.ShuttleFlight * 0.8f) return;   // let the shuttle fly off first
            float k = UIKit.Ease("shiftend", true, 4f);
            CrewMember me = sim.Player;
            int saved = 0, dead = 0, left = 0;
            foreach (CrewMember c in sim.Crew)
            {
                if (c.Dead) dead++;
                else if (c.Evacuated) saved++;
                else left++;
            }
            string outcome = me.Dead ? "Вы погибли на станции." :
                             me.Evacuated ? "Вы эвакуировались (" + (me.EvacuatedOn ?? "шаттл").ToLowerInvariant() + ")" + (sim.SectorAt(me.Position) != null && sim.SectorAt(me.Position).kind == "centcom" ? " и прибыли на ЦентКом." : ".") :
                             "Шаттл улетел без вас. Вы остались на станции.";
            Color tone = me.Dead ? new Color(1f, 0.45f, 0.4f) : me.Evacuated ? new Color(0.5f, 1f, 0.7f) : new Color(1f, 0.8f, 0.4f);

            Color keep = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f * k);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, k);
            float pw = 600f, ph = 330f + (me.Antag != null ? 22f * me.Antag.Objectives.Count + 24f : 0f);
            Rect r = new Rect((W - pw) * 0.5f, (H - ph) * 0.5f + (1f - k) * 60f, pw, ph);
            UIKit.Panel9(r);
            const string title = "СМЕНА ОКОНЧЕНА";
            PixelFont.Draw(new Vector2(r.center.x - PixelFont.Measure(title, 4f) * 0.5f, r.y + 26f), title, 4f, new Color(0.55f, 0.85f, 1f, k));
            string sub = sim.StationName.ToUpperInvariant() + " · " + sim.TimeText;
            PixelFont.Draw(new Vector2(r.center.x - PixelFont.Measure(sub, 2f) * 0.5f, r.y + 76f), sub, 2f, new Color(1f, 1f, 1f, 0.6f * k));
            GUI.Label(new Rect(r.x + 30f, r.y + 110f, r.width - 60f, 30f), UITheme.Colored("<b>" + outcome + "</b>", tone), theme.H2);
            float y = r.y + 150f;
            Stat(new Rect(r.x + 30f, y, (r.width - 80f) / 3f, 64f), "эвакуированы", saved, new Color(0.5f, 1f, 0.7f));
            Stat(new Rect(r.x + 40f + (r.width - 80f) / 3f, y, (r.width - 80f) / 3f, 64f), "остались", left, new Color(1f, 0.8f, 0.4f));
            Stat(new Rect(r.x + 50f + 2f * (r.width - 80f) / 3f, y, (r.width - 80f) / 3f, 64f), "погибли", dead, new Color(1f, 0.45f, 0.4f));
            y += 80f;
            if (me.Antag != null && me.Antag.Objectives.Count > 0)
            {
                GUI.Label(new Rect(r.x + 30f, y, r.width - 60f, 20f), UITheme.Colored("Цели:", UITheme.Dim), theme.Small);
                y += 22f;
                foreach (AntagObjective o in me.Antag.Objectives)
                {
                    bool done = o.Kind == "escape" ? me.Evacuated && !me.Dead : o.Done;
                    GUI.Label(new Rect(r.x + 40f, y, r.width - 70f, 20f), UITheme.Colored((done ? "выполнено — " : "провалено — ") + o.Text, done ? UITheme.Green : new Color(1f, 0.5f, 0.45f)), theme.Small);
                    y += 22f;
                }
            }
            Rect b1 = new Rect(r.center.x - 210f, r.yMax - 58f, 200f, 34f), b2 = new Rect(r.center.x + 10f, r.yMax - 58f, 200f, 34f);
            if (GUI.Button(b1, "В главное меню", theme.ButtonPrimary)) { shiftEndClosed = true; game.QuitToMenu(); }
            if (GUI.Button(b2, me.Evacuated || me.Dead ? "Смотреть станцию" : "Остаться", theme.Button)) shiftEndClosed = true;
            GUI.color = keep;
        }

        void Stat(Rect r, string label, int n, Color c)
        {
            UIKit.Draw9(r, UIKit.Slot, 9f);
            string num = n.ToString();
            PixelFont.Draw(new Vector2(r.center.x - PixelFont.Measure(num, 4f) * 0.5f, r.y + 8f), num, 4f, c);
            GUI.Label(new Rect(r.x, r.y + 40f, r.width, 20f), UITheme.Colored(label, UITheme.Dim), MiniC());
        }
    }
}
