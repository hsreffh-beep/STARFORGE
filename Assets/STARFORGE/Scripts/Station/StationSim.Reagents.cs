using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Reagent containers after BM: each has its own capacity (volume) and pours or is sipped in its own portion
    /// (amount_per_transfer_from_this) — a beaker 60 units by 10, a mug 50 by 5, a bucket 120 by 20. Filled at sinks and
    /// tanks, poured from one into another; a mix of different things is just "смесь".
    /// </summary>
    public partial class StationSim
    {
        public static string VolumeText(ItemEntity e)
        {
            if (e.Def.volume <= 0f) return "";
            if (e.Units <= 0.01f) return "Пусто (вмещает " + Mathf.RoundToInt(e.Def.volume) + " ед.)";
            return "Внутри: " + e.Reagent + ", " + Mathf.RoundToInt(e.Units) + " из " + Mathf.RoundToInt(e.Def.volume) + " ед. (по " + Mathf.RoundToInt(Mathf.Max(1f, e.Def.transfer)) + ")";
        }

        static void AddReagent(ItemEntity e, string what, float units)
        {
            if (units <= 0f) return;
            if (e.Units <= 0.01f || string.IsNullOrEmpty(e.Reagent)) e.Reagent = what;
            else if (e.Reagent != what) e.Reagent = "смесь";
            e.Units = Mathf.Min(e.Def.volume, e.Units + units);
        }

        /// <summary>Fill a container to the brim from a sink or a tank.</summary>
        public string FillWith(ItemEntity e, string what, Vector2 at)
        {
            float room = e.Def.volume - e.Units;
            if (room <= 0.01f) return e.Def.name + ": полно.";
            AddReagent(e, what, room);
            Sfx("hiss", at);
            return e.Def.name + ": " + VolumeText(e).ToLower() + ".";
        }

        /// <summary>Pour one portion (the source's transfer amount) from the held container into another.</summary>
        public string Pour(CrewMember c, ItemEntity from, ItemEntity to)
        {
            if (from == to) return null;
            if (from.Units <= 0.01f) return from.Def.name + ": пусто.";
            float room = to.Def.volume - to.Units;
            if (room <= 0.01f) return to.Def.name + ": полно.";
            float amount = Mathf.Min(Mathf.Max(1f, from.Def.transfer), from.Units, room);
            string what = from.Reagent;
            from.Units -= amount;
            if (from.Units <= 0.01f) { from.Units = 0f; from.Reagent = ""; }
            AddReagent(to, what, amount);
            Sfx("drink", c.Position);
            return "Вы переливаете " + Mathf.RoundToInt(amount) + " ед. в " + to.Def.name + " (" + Mathf.RoundToInt(to.Units) + "/" + Mathf.RoundToInt(to.Def.volume) + ").";
        }

        /// <summary>A thrown or dropped open container splashes out what is inside (BM SplashReagents).</summary>
        public void Splash(ItemEntity e, Vector2 at)
        {
            if (e.Def.volume <= 0f || e.Units <= 0.01f || e.Def.kind == "drink" && e.Def.type.Contains("/drinks/bottle")) return;
            e.Units = 0f;
            e.Reagent = "";
            AddMess(Cell(at), "fx_bm_drip1");
            Sfx("drink", at);
        }
    }
}
