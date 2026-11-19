using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Gibtonite deposits (BM game/turfs/simulated/minerals.dm /turf/closed/mineral/gibtonite).
    ///   - Rolled with the rest of the ore: weight 4 in mineralSpawnChanceList, beside iron's 40.
    ///   - det_time = rand(8, 10).
    ///   - Struck by a pick (gets_drilled, GIBTONITE_UNSTRUCK) the rock does not break: the reaction starts. Every 5 ds
    ///     det_time drops by one and the deposit pulses; at 0 it explodes, explosion(1, 3, 5).
    ///   - Struck again while active it goes off at once, explosion(1, 2, 5).
    ///   - A mining scanner held to an active deposit stops the reaction (defuse, GIBTONITE_STABLE). A stable deposit
    ///     digs out as a gibtonite ore whose quality rewards the nerve: det_time 0 → 3, 1–2 → 2, else 1. The quality is
    ///     kept in ItemEntity.Mode.
    ///   - Mining bots carry scanners and dig round a gibtonite deposit.
    /// </summary>
    public partial class StationSim
    {
        public const int GibtoniteWeight = 4;
        public enum GibStage { Unstruck, Active, Stable }
        public class GibDeposit { public GibStage Stage; public int DetTime; public float Pulse; public CrewMember By; }
        public readonly Dictionary<int, GibDeposit> Gibtonite = new Dictionary<int, GibDeposit>();

        public GibDeposit GibtoniteAt(Int2 cell)
        {
            GibDeposit g;
            return Map.InBounds(cell.x, cell.y) && Gibtonite.TryGetValue(Map.Index(cell.x, cell.y), out g) ? g : null;
        }

        public static bool IsMiningScanner(ItemDef d)
        {
            return d != null && (d.type.StartsWith("/obj/item/mining_scanner") || d.type.StartsWith("/obj/item/t_scanner/adv_mining_scanner"));
        }

        /// <summary>gets_drilled on a gibtonite deposit. Returns null when the rock is to be dug out as usual (a stable one),
        /// else what happened (the rock stays, or is blown away).</summary>
        string DrillGibtonite(CrewMember c, Int2 cell, out bool dugOut)
        {
            dugOut = false;
            GibDeposit g = GibtoniteAt(cell);
            if (g == null) return null;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (g.Stage == GibStage.Unstruck)
            {
                g.Stage = GibStage.Active;
                g.By = c;
                g.Pulse = 0.5f;
                Sfx("glassbr", at);   // hit_on_shattered_glass
                Notice("В породе гибтонит! Сейчас рванёт!", c);
                return "В породе гибтонит! Сейчас рванёт! Шахтёрский сканер остановит реакцию.";
            }
            if (g.Stage == GibStage.Active)
            {
                Gibtonite.Remove(Map.Index(cell.x, cell.y));
                BmExplosion(at, 1, 2, 5, c);
                return "Гибтонит взрывается!";
            }
            // stable: the ore comes out, its quality by how close it came
            dugOut = true;
            int quality = g.DetTime <= 0 ? 3 : g.DetTime <= 2 ? 2 : 1;
            Gibtonite.Remove(Map.Index(cell.x, cell.y));
            ItemDef gd = Content.Item("/obj/item/gibtonite");
            if (gd != null) { ItemEntity e = SpawnItem(gd, at, true); if (e != null) e.Mode = quality; }
            return "Вы извлекаете гибтонит (качество " + quality + ").";
        }

        /// <summary>defuse: a mining scanner held to an active deposit.</summary>
        public string DefuseGibtonite(CrewMember c, Int2 cell, ItemEntity scanner)
        {
            GibDeposit g = GibtoniteAt(cell);
            if (g == null || scanner == null || !IsMiningScanner(scanner.Def)) return null;
            if (g.Stage != GibStage.Active) return "Сканер: в породе гибтонит. Не бейте по нему киркой.";
            g.Stage = GibStage.Stable;
            if (g.DetTime < 0) g.DetTime = 0;
            Sfx("ping", c.Position);
            return "Цепная реакция остановлена! До взрыва оставалось " + g.DetTime + " реакц. Теперь гибтонит можно добыть.";
        }

        // ------------------------------------------------------------ the ore (ores_coins.dm /obj/item/gibtonite)
        // Struck with a mining tool or anything of force 10 or more it primes (GibtoniteReaction): det_time 100 ds, then
        // explosion by its quality: high (3) 2/4/9, medium (2) 1/2/5, low (1) 0/1/3. A mining scanner or a multitool on a
        // primed ore stops it and leaves it low quality. An explosion within reach primes it too (ex_act): a chain.
        public const float GibtoniteOreFuse = 10f;
        readonly Dictionary<ItemEntity, float> primedGibtonite = new Dictionary<ItemEntity, float>();

        public static bool IsGibtoniteOre(ItemDef d) { return d != null && d.type == "/obj/item/gibtonite"; }
        public bool GibtonitePrimed(ItemEntity e) { return e != null && primedGibtonite.ContainsKey(e); }

        /// <summary>attackby on the ore with what is in the other hand: a pick or a heavy blow primes it, a scanner or a
        /// multitool defuses it. Null when the tool does nothing to it.</summary>
        public string StrikeGibtonite(CrewMember c, ItemEntity ore, ItemEntity tool)
        {
            if (ore == null || !IsGibtoniteOre(ore.Def) || tool == null) return null;
            // BM gibtonite/attackby with an igniter (set_wires: the explosive wires): the charge gets its detonator. A holder
            // with an igniter in it goes on whole, so its signaler, timer or sensor sets the ore off (wires/explosive pulse).
            bool igniter = IsIgniterOrHolder(tool);
            if (igniter)
            {
                if (GibtoniteDetonator(ore) != null) return "К гибтониту уже прикреплён детонатор.";
                Unhold(c, tool);
                tool.InItem = ore;
                ore.Contents.Add(tool);
                Sfx("screwdriver", c.Position);
                return "Вы прикрепляете " + (IsAssemblyHolder(tool.Def) ? ItemName(tool) : "воспламенитель") + " к гибтониту — теперь это заряд.";
            }
            if (tool.Def.tool == "screwdriver" && GibtoniteDetonator(ore) != null && !GibtonitePrimed(ore))
            {
                ItemEntity det = GibtoniteDetonator(ore);
                ore.Contents.Remove(det);
                det.InItem = null;
                Give(c, det);
                Sfx("screwdriver", c.Position);
                return "Вы снимаете детонатор с гибтонита.";
            }
            if (GibtonitePrimed(ore) && (IsMiningScanner(tool.Def) || tool.Def.tool == "multitool"))
            {
                primedGibtonite.Remove(ore);
                ore.Mode = 1;
                return "Цепная реакция остановлена… но качество руды упало.";
            }
            if (tool.Def.tool == "mining" || tool.Def.force >= 10f)
            {
                if (PrimeGibtoniteOre(ore, c)) { Notice(c.FirstName + " бьёт по гибтониту — пошла цепная реакция!", c); return "Вы бьёте по гибтониту — пошла цепная реакция! Бегите."; }
                return "Гибтонит уже вот-вот взорвётся!";
            }
            return null;
        }

        static bool IsIgniterOrHolder(ItemEntity e)
        {
            if (e == null) return false;
            if (IsIgniter(e.Def)) return true;
            if (IsAssemblyHolder(e.Def)) foreach (ItemEntity p in e.Contents) if (IsIgniter(p.Def)) return true;
            return false;
        }

        /// <summary>The igniter or holder attached to a gibtonite charge.</summary>
        public static ItemEntity GibtoniteDetonator(ItemEntity ore)
        {
            if (ore == null) return null;
            foreach (ItemEntity e in ore.Contents) if (IsIgniterOrHolder(e)) return e;
            return null;
        }

        /// <summary>An igniter fired inside a gibtonite charge (alone, or in a holder on it) sets the ore off (triggered_by 2).</summary>
        bool IgniteGibtonite(ItemEntity igniter)
        {
            ItemEntity host = igniter.InItem;
            if (host != null && IsAssemblyHolder(host.Def)) host = host.InItem;
            if (host == null || !IsGibtoniteOre(host.Def)) return false;
            if (PrimeGibtoniteOre(host, null)) Notice("Гибтонит щёлкает и начинает цепную реакцию!");
            return true;
        }

        bool PrimeGibtoniteOre(ItemEntity ore, CrewMember by)
        {
            if (primedGibtonite.ContainsKey(ore)) return false;
            primedGibtonite[ore] = GibtoniteOreFuse;
            Sfx("glassbr", ItemWorldPos(ore));
            return true;
        }

        /// <summary>ex_act: every gibtonite ore within an explosion's reach starts its own countdown.</summary>
        void PrimeGibtoniteNear(Vector2 at, int radius)
        {
            foreach (ItemEntity e in Items)
                if (IsGibtoniteOre(e.Def) && (ItemWorldPos(e) - at).magnitude <= radius + 0.5f) PrimeGibtoniteOre(e, null);
        }

        void TickGibtoniteOre(float dt)
        {
            if (primedGibtonite.Count == 0) return;
            List<ItemEntity> boom = null;
            foreach (ItemEntity e in new List<ItemEntity>(primedGibtonite.Keys))
            {
                if (!Items.Contains(e)) { primedGibtonite.Remove(e); continue; }
                float left = primedGibtonite[e] - dt;
                primedGibtonite[e] = left;
                if (left <= 0f) { if (boom == null) boom = new List<ItemEntity>(); boom.Add(e); }
            }
            if (boom == null) return;
            foreach (ItemEntity e in boom)
            {
                primedGibtonite.Remove(e);
                Vector2 at = ItemWorldPos(e);
                int q = e.Mode;
                Destroy(e);
                if (q >= 3) BmExplosion(at, 2, 4, 9, null);
                else if (q == 2) BmExplosion(at, 1, 2, 5, null);
                else BmExplosion(at, 0, 1, 3, null);
            }
        }

        /// <summary>countdown: a pulse every 5 ds, the blast at 0.</summary>
        void TickGibtonite(float dt)
        {
            TickGibtoniteOre(dt);
            if (Gibtonite.Count == 0) return;
            List<int> boom = null;
            foreach (KeyValuePair<int, GibDeposit> kv in Gibtonite)
            {
                GibDeposit g = kv.Value;
                if (g.Stage != GibStage.Active) continue;
                g.Pulse -= dt;
                while (g.Pulse <= 0f && g.DetTime > 0)
                {
                    g.Pulse += 0.5f;
                    g.DetTime--;
                    Int2 cc = Map.FromIndex(kv.Key);
                    Vector2 at = new Vector2(cc.x + 0.5f, cc.y + 0.5f);
                    Effect("spark", at, at, new Color(1f, 0.45f, 0.2f), 0.35f);
                }
                if (g.DetTime <= 0 && g.Pulse <= 0f) { if (boom == null) boom = new List<int>(); boom.Add(kv.Key); }
            }
            if (boom == null) return;
            foreach (int i in boom)
            {
                GibDeposit g = Gibtonite[i];
                Gibtonite.Remove(i);
                Int2 cc = Map.FromIndex(i);
                BmExplosion(new Vector2(cc.x + 0.5f, cc.y + 0.5f), 1, 3, 5, g.By);
            }
        }
    }
}
