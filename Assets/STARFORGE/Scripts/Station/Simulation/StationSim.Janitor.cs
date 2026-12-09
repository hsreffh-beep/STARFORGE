using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Cleaning after BM (tg wiki "General items"):
    ///  • mop (mop.dm): holds mopcap units (5, the advanced one 10 and refills itself 1 a life tick); a tile is cleaned
    ///    when it holds at least 1 u of water, holy water, vodka or space cleaner — the blood, dirt, vomit and graffiti
    ///    on it go and 1 u is used; a dry mop does nothing; dipped into a bucket (glass.dm) it takes mopcap units;
    ///  • soap (clown_items.dm): cleans a tile with no water, in cleanspeed deciseconds (50; homemade 45, deluxe 40,
    ///    Syndicate 10).
    /// </summary>
    public partial class StationSim
    {
        public static bool IsMop(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/mop"); }
        public static bool IsSoap(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/soap"); }
        public static bool IsBucket(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/reagent_containers/glass/bucket"); }

        static readonly string[] MopReagents = { "/datum/reagent/water", "/datum/reagent/water/holywater", "/datum/reagent/consumable/ethanol/vodka", "/datum/reagent/space_cleaner" };

        static float MopCap(ItemDef d) { return d.type.Contains("/advanced") ? 10f : 5f; }

        ReagentHolder MopChem(ItemEntity mop)
        {
            if (mop.Chem == null) mop.Chem = new ReagentHolder(MopCap(mop.Def));
            return mop.Chem;
        }

        /// <summary>The soap's do_after, seconds; the mop is instant (a melee click).</summary>
        public static float CleanSeconds(ItemDef d)
        {
            if (IsMop(d)) return 0f;
            string t = d.type;
            return (t.Contains("syndie") ? 10f : t.Contains("deluxe") ? 40f : t.Contains("homemade") ? 45f : 50f) / 10f;
        }

        /// <summary>glass.dm attackby mop: a bucket with water wets the mop with mopcap units.</summary>
        public string WetMop(CrewMember c, ItemEntity mop, ItemEntity bucket)
        {
            if (bucket.Chem == null || bucket.Chem.Total < 1f) return bucket.Def.name + ": нет воды!";
            float moved = bucket.Chem.TransferTo(MopChem(mop), MopCap(mop.Def));
            Sfx("slosh", bucket.Pos);
            return moved > 0f ? "Вы смачиваете швабру в " + bucket.Def.name + "." : "Швабра уже мокрая.";
        }

        /// <summary>mop.dm clean / soap afterattack on a tile next to the cleaner.</summary>
        public string CleanTile(CrewMember c, Int2 cell, ItemEntity tool)
        {
            if (tool == null || (!IsMop(tool.Def) && !IsSoap(tool.Def))) return null;
            if (Mathf.Max(Mathf.Abs(cell.x - c.Cell.x), Mathf.Abs(cell.y - c.Cell.y)) > 1) return "Слишком далеко.";
            if (c.StamCrit > 0f) return "Вы слишком устали.";
            if (IsMop(tool.Def))
            {
                ReagentHolder h = MopChem(tool);
                if (h.Total < 1f) return "Швабра сухая!";
                bool wet = false;
                foreach (string id in MopReagents) if (h.Amount(id) >= 1f) wet = true;
                WetFromReagents(cell, h.Amount(Chem.Water) * 10f, h.Amount("/datum/reagent/lube") * 10f);
                h.RemoveAny(1f);
                c.StaminaLoss = Mathf.Min(120f, c.StaminaLoss + 2f);   // stamusage
                Sfx("slosh", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                if (!wet) return "Вы размазываете грязь шваброй.";
            }
            int before = Messes.Count;
            Messes.RemoveAll(m => m.Cell.x == cell.x && m.Cell.y == cell.y);
            bool cleaned = Messes.Count != before;
            if (cleaned && MessesChanged != null) MessesChanged();
            CleanGraffiti(cell);
            c.Facing = cell.x > c.Cell.x ? 2 : cell.x < c.Cell.x ? 3 : cell.y > c.Cell.y ? 1 : 0;
            c.AttackAnim = 0.22f;
            c.AttackDir = new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position;
            return cleaned ? "Вы моете пол." : "Здесь и так чисто.";
        }

        // ------------------------------------------------------------ light replacer (lightreplacer.dm)

        public static bool IsLightReplacer(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/lightreplacer"); }
        const int ReplacerMax = 20, ReplacerGlass = 5;   // max_uses, increment

        static int ReplacerUses(ItemEntity e) { if (e.Matter < 0) e.Matter = ReplacerMax / 2; return e.Matter; }   // New: uses = max_uses / 2

        /// <summary>attack_self shows the count; with glass or a shard in the other hand it is refilled (attackby).</summary>
        string LightReplacerInHand(CrewMember c, ItemEntity e)
        {
            int uses = ReplacerUses(e);
            foreach (ItemEntity h in c.Hands)
            {
                if (h == null || h == e) continue;
                bool glass = h.Def.type == "/obj/item/stack/sheet/glass", shard = h.Def.type.StartsWith("/obj/item/shard");
                if (!glass && !shard) continue;
                if (uses >= ReplacerMax) return e.Def.name + " полон.";
                e.Matter = Mathf.Min(ReplacerMax, uses + (glass ? ReplacerGlass : Mathf.RoundToInt(ReplacerGlass * 0.75f)));
                if (glass && h.Amount > 1) h.Amount--; else Destroy(h);
                Sfx("button", c.Position);
                return "Вы вставляете " + (glass ? "лист стекла" : "осколок") + ": ламп — " + e.Matter + ".";
            }
            return e.Def.name + ": ламп осталось " + uses + " из " + ReplacerMax + ".";
        }

        /// <summary>Replace a broken or missing tube in the selected fixture.</summary>
        public string ReplaceLightAt(CrewMember c, Int2 cell, ItemEntity e)
        {
            LightSource fixture = Lights.Find(l => !l.Removed && (l.Broken || l.Empty) && l.Info.x == cell.x && l.Info.y == cell.y);
            return ReplaceLight(c, fixture, e);
        }

        public string ReplaceLight(CrewMember c, LightSource best, ItemEntity e)
        {
            if (e == null || !IsLightReplacer(e.Def) || best == null || best.Removed || (!best.Broken && !best.Empty)) return null;
            bool blue = e.Def.type.Contains("bluespace");
            Vector2 at = new Vector2(best.Info.x + 0.5f, best.Info.y + 0.5f);
            if (!blue && (at - c.Position).magnitude > 1.8f) return "Подойдите ближе.";
            if (blue && !CanSee(c.Position, at, 8f)) return "Лампа вне поля зрения.";
            if (ReplacerUses(e) <= 0) return e.Def.name + ": кончились лампы. Заправьте стеклом.";
            e.Matter--;
            best.Broken = false;
            best.Empty = false;
            PowerDirty = true;
            foreach (StationTask t in Tasks) if (t.Kind == TaskKind.ReplaceLight && t.Light == best) t.Done = true;
            Sfx(blue ? "pshoom" : "button", at);
            return "Вы меняете лампу. Осталось " + e.Matter + ".";
        }

        // ------------------------------------------------------------ light tubes by hand (machinery/lighting.dm)

        public LightSource LampAt(Int2 cell) { return Lights.Find(l => l.Info.x == cell.x && l.Info.y == cell.y); }

        static bool IsLightBulb(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/light/"); }

        /// <summary>attack_hand: the tube comes out into the hand (a working one is hot — BM burns bare hands for 2 burn
        /// unless gloved); attackby a tube: it goes in, a broken one stays broken.</summary>
        public string LampHand(CrewMember c, LightSource l, ItemEntity held)
        {
            Vector2 at = new Vector2(l.Info.x + 0.5f, l.Info.y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Подойдите ближе.";
            string tube = l.Info.fixture ? "/obj/item/light/tube" : "/obj/item/light/bulb";
            if (held != null)
            {
                if (!IsLightBulb(held.Def)) return null;
                if (!l.Empty) return "В светильнике уже есть лампа.";
                bool broken = held.Def.type.Contains("broken") || held.Mode == 1;
                Destroy(held);
                l.Empty = false;
                l.Broken = broken;
                PowerDirty = true;
                Sfx("button", at);
                return broken ? "Вы вставляете разбитую лампу. Света не будет." : "Вы вставляете лампу.";
            }
            if (l.Empty) return "В светильнике нет лампы.";
            bool wasBroken = l.Broken;
            ItemEntity gloves;
            bool gloved = c.Worn.TryGetValue("gloves", out gloves) && gloves != null;
            if (!wasBroken && sim_LightLit(l) && !gloved) { c.Burn += 2f; Pain(c, 5f); }   // BM: the lit tube burns the fingers
            l.Empty = true;
            l.Broken = false;
            PowerDirty = true;
            foreach (StationTask t in Tasks) if (t.Kind == TaskKind.ReplaceLight && t.Light == l) t.Done = true;
            ItemEntity out1 = SpawnItem(wasBroken ? tube + "/broken" : tube, c.Position);
            if (out1 == null) out1 = SpawnItem(tube, c.Position);
            if (out1 != null) { if (wasBroken) out1.Mode = 1; PickUp(c, out1); }
            Sfx("tap", at);
            return wasBroken ? "Вы вынимаете разбитую лампу." : "Вы вынимаете лампу" + (!gloved ? " — горячо!" : ".");
        }

        bool sim_LightLit(LightSource l) { return l.On && LightPowered(l.Area); }

        /// <summary>The advanced mop's condenser: 1 u of water a life tick up to its cap.</summary>
        void TickMops(float dt)
        {
            mopTimer += dt;
            if (mopTimer < LifeTick) return;
            mopTimer -= LifeTick;
            foreach (CrewMember c in Crew)
                foreach (ItemEntity h in c.Hands)
                    if (h != null && h.Def.type.StartsWith("/obj/item/mop/advanced") && MopChem(h).Total < MopCap(h.Def)) h.Chem.Add(Chem.Water, 1f, AtmosGrid.T20C);
        }
        float mopTimer;
    }
}
