using UnityEngine;

namespace Starforge
{
    public class GunpointState { public CrewMember Source, Target; public ItemEntity Gun; public float Since; public bool Locked; }

    /// <summary>
    /// Holding someone at gunpoint (WhiteMoon modular_skyrat/modules/gunpoint): with a gun in hand, "Взять на прицел" from
    /// the interaction wheel aims at them; 0.7 s later the aim locks (targeton.ogg, the crosshair over them). It breaks when
    /// the gun leaves the hand, the aimer is stunned, knocked down or lies down, or the target leaves view (7 tiles); choosing
    /// it again lowers the gun (targetoff.ogg). Here the crew react to it too: a held-up crewmember freezes with raised hands
    /// and drops what they hold; a traitor may bolt instead.
    /// </summary>
    public partial class StationSim
    {
        public readonly System.Collections.Generic.List<GunpointState> Gunpoints = new System.Collections.Generic.List<GunpointState>();

        public GunpointState GunpointBy(CrewMember c) { return Gunpoints.Find(g => g.Source == c); }
        public bool HeldAtGunpoint(CrewMember c) { return Gunpoints.Exists(g => g.Target == c && g.Locked); }

        public string ToggleGunpoint(CrewMember src, CrewMember t)
        {
            GunpointState cur = GunpointBy(src);
            if (cur != null) { EndGunpoint(cur, true); if (cur.Target == t) return null; }
            ItemEntity gun = src.HeldItem;
            if (gun == null || gun.Def.kind != "gun") return "Нужно оружие в руке.";
            if (src.Lying || src.Stun > 0f) return "Чтобы как следует прицелиться, нужно стоять.";
            if (!CanSee(src.Position, t.Position, 7f)) return "Цель вне поля зрения.";
            Gunpoints.Add(new GunpointState { Source = src, Target = t, Gun = gun, Since = Elapsed });
            Facing(src, t.Position);
            Notice(src.FirstName + " целится в " + t.FirstName + " из " + gun.Def.name + "!", src);
            return null;
        }

        void EndGunpoint(GunpointState g, bool sound)
        {
            Gunpoints.Remove(g);
            if (g.Locked)
            {
                if (sound) Sfx("wm_targetoff", g.Source.Position);
                Notice(g.Source.FirstName + " больше не держит " + g.Target.FirstName + " на прицеле.", g.Target);
            }
        }

        void TickGunpoints(float dt)
        {
            for (int k = Gunpoints.Count - 1; k >= 0; k--)
            {
                GunpointState g = Gunpoints[k];
                CrewMember s = g.Source, t = g.Target;
                bool ok = !s.Dead && !t.Dead && s.HeldItem == g.Gun && !s.Lying && s.Stun <= 0f && s.Knockdown <= 0f
                    && CanSee(s.Position, t.Position, 7f);
                if (!ok) { EndGunpoint(g, s.HeldItem != g.Gun); continue; }
                Facing(s, t.Position);
                if (!g.Locked && Elapsed - g.Since >= 0.7f)
                {
                    g.Locked = true;
                    Sfx("wm_targeton", s.Position);
                    Notice(s.FirstName + " держит " + t.FirstName + " на прицеле!", t);
                    if (t.IsPlayer) Notice("Вы можете двигаться, но " + s.FirstName + " целится в вас!");
                    else GunpointReact(t, s);
                }
            }
        }

        /// <summary>A held-up bot: a traitor may run for it, the rest put their hands up and drop what they hold.</summary>
        void GunpointReact(CrewMember t, CrewMember s)
        {
            t.ChangeOpinion(s, -6f);
            t.MoodBonus -= 5f;
            if (t.Antag != null && Random01 < 0.4f) { Say(t, "Не дождёшься!"); return; }
            string[] lines = { "Не стреляй! Не стреляй!", "Ладно, ладно, руки вверх!", "Спокойно... я ничего не делаю.", "Эй, опусти пушку!" };
            Say(t, lines[rng.Next(lines.Length)]);
            if (t.HeldItem != null) Drop(t, t.HeldItem);
            Finish(t);
        }

        /// <summary>Think(): a held-up bot (not a bolting traitor) stays put, hands up.</summary>
        bool FrozenAtGunpoint(CrewMember c)
        {
            if (!HeldAtGunpoint(c)) return false;
            if (c.Antag != null && c.OpinionOf(Gunpoints.Find(g => g.Target == c).Source) < -50f) return false;
            c.Velocity = Vector2.zero;
            c.Path.Clear();
            c.Travelling = false;
            return true;
        }
    }
}
