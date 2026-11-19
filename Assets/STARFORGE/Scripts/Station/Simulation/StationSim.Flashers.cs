using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Wall flashers (BM code/game/machinery/flasher.dm) and their buttons, and the portable air scrubber
    /// (atmospherics/machinery/portable/scrubber.dm).
    /// A flash button sets off every flasher with its id: each flashes everyone it can see within 2 tiles
    /// (flash_act: eyes not protected by flash_protect ≥ 1 — sunglasses, welding gear) and knocks them down for 10 s
    /// (strength 100); a flasher recharges for 15 s. Portable ones (on a stand) go off on their own when someone walks
    /// up to them. A portable scrubber, switched on, scrubs 1000 L of its tile a cycle of plasma, CO2, N2O, tritium and
    /// water vapour into its own 1000 L tank; on a connector port its tank is part of the pipe net.
    /// </summary>
    public partial class StationSim
    {
        public const float FlasherRange = 2f, FlasherKnockdown = 10f, FlasherCooldown = 15f, PScrubberRate = 1000f;

        void InitFlashers()
        {
            foreach (Machine m in machinesByClass("flasher")) { m.Timer = 0f; m.On = !IsPortableFlasher(m); }   // a portable one starts unanchored
            foreach (Machine m in machinesByClass("pscrubber")) { m.On = false; m.Gas = new GasMix { Volume = 1000f }; }
            foreach (Machine m in machinesByClass("ppump")) { m.On = false; m.Gas = new GasMix { Volume = 1000f }; m.Target = OneAtm; m.VentSiphon = false; }
        }

        public bool EyesProtected(CrewMember c)
        {
            int p = 0;
            foreach (ItemEntity e in c.Worn.Values) if (e != null) p += e.Def.flashProtect;
            // improved cybernetic eyes carry a flash shield (BM shield eyes)
            bool shieldEyes = c.Profile != null && c.Profile.organs != null && c.Profile.organs.Length > 0 && c.Profile.organs[0] == CharacterProfile.OrganKinds[2];
            return p >= 1 || shieldEyes;
        }

        /// <summary>flasher/flash(): returns how many were flashed (or −1 while recharging).</summary>
        public int FlasherFlash(Machine f)
        {
            if (f.Broken || !Powered(f)) return 0;
            if (f.Timer > 0f) return -1;
            f.Timer = FlasherCooldown;
            f.Active = 0.6f;
            Sfx("flash", f.Center);
            int n = 0;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead) continue;
                float d = Mathf.Max(Mathf.Abs(c.Cell.x - f.X), Mathf.Abs(c.Cell.y - f.Y));
                if (d > FlasherRange || !CanSee(f.Center, c.Position, FlasherRange + 1.5f)) continue;
                if (EyesProtected(c)) continue;
                c.Knockdown = Mathf.Max(c.Knockdown, FlasherKnockdown);
                n++;
            }
            Effect("flash", f.Center, f.Center, Color.white, 0.3f);
            return n;
        }

        public string PressFlashButton(CrewMember c, Machine b)
        {
            if (c != null && !AccessAllows(c.Access, b.Info.access, b.Info.oneAccess)) return "Доступ запрещён.";
            if (!Powered(b)) return "Нет питания.";
            Sfx("button", b.Center);
            int fired = 0, flashed = 0;
            foreach (Machine f in machinesByClass("flasher"))
            {
                if (f.Info.id != b.Info.id || string.IsNullOrEmpty(f.Info.id)) continue;
                int r = FlasherFlash(f);
                if (r >= 0) { fired++; flashed += r; }
            }
            if (fired == 0) return "Вспышки перезаряжаются.";
            return "Вспышки сработали" + (flashed > 0 ? ": ослеплено " + flashed + "." : ".");
        }

        public static bool IsPortableFlasher(Machine m) { return m.Type != null && m.Type.Contains("/portable"); }

        /// <summary>portable flasher: a wrench anchors it (only then it reacts to people), again unanchors.</summary>
        public string WrenchFlasher(Machine f)
        {
            f.On = !f.On;
            Sfx("ratchet", f.Center);
            return f.On ? "Вспышка закреплена: сработает на любого, кто пробежит рядом." : "Вспышка откреплена.";
        }

        void TickFlashers(float dt)
        {
            foreach (Machine f in machinesByClass("flasher"))
            {
                if (f.Timer > 0f) f.Timer -= dt;
                // portable/HasProximity: anchored, it goes off when a carbon mob that is not walking comes within range
                if (IsPortableFlasher(f) && f.Timer <= 0f && f.On)
                    foreach (CrewMember c in Crew)
                        if (!c.Dead && !c.Lying && !c.IsSilicon && !c.Walking && c.Velocity.sqrMagnitude > 0.01f && (c.Position - f.Center).magnitude <= FlasherRange && !EyesProtected(c)) { FlasherFlash(f); break; }
            }
        }

        /// <summary>scrubber/process_atmos: scrub_into its tank at volume_rate / tile volume.</summary>
        public void PortableScrubberCycle(Machine m)
        {
            if (!m.On || m.Gas == null) return;
            int i = Map.Index(m.X, m.Y);
            if (Atmos.IsBlocked(i) || Atmos.IsSpace(i)) return;
            float ratio = Mathf.Min(1f, PScrubberRate / AtmosGrid.TileVolume);
            GasMix got = ScrubTile(i, ratio);
            float h2o = Atmos.H2O[i] * ratio;
            Atmos.H2O[i] -= h2o;
            got.H2O += h2o;
            if (got.Moles > 0.001f) { m.Gas.Add(got); m.Active = 0.5f; }
        }

        /// <summary>portable pump: an internal pressure pump between its tank and the tile — "out" fills the tile up to the
        /// target, "in" pulls the tile's air into the tank up to the target (PUMP_MIN 10.1 – PUMP_MAX 2533 kPa).</summary>
        public void PortablePumpCycle(Machine m)
        {
            if (!m.On || m.Gas == null) return;
            int i = Map.Index(m.X, m.Y);
            if (Atmos.IsBlocked(i)) return;
            if (!m.VentSiphon)
            {
                float tp = Atmos.IsSpace(i) ? 0f : Atmos.Pressure(i);
                if (m.Gas.Moles <= 0.01f || tp >= m.Target) return;
                float mol = Mathf.Min(m.Gas.Moles * Mathf.Min(1f, ComponentVolume / m.Gas.Volume), (m.Target - tp) * AtmosGrid.TileVolume / (AtmosGrid.R * Mathf.Max(2.7f, m.Gas.Temp)));
                if (mol > 0.001f) { PutToTile(i, m.Gas.Take(mol)); m.Active = 0.5f; }
            }
            else
            {
                if (Atmos.IsSpace(i) || Atmos.Moles(i) <= 0.01f || m.Gas.Pressure >= m.Target) return;
                float mol = Mathf.Min(Atmos.Moles(i) * (ComponentVolume / AtmosGrid.TileVolume), MolesFor(m.Target, m.Gas.Pressure, m.Gas.Volume, Atmos.Temp[i]));
                if (mol > 0.001f) { m.Gas.Add(TakeFromTile(i, mol, false)); m.Active = 0.5f; }
            }
        }

        public string TogglePortableScrubber(Machine m)
        {
            m.On = !m.On;
            Sfx("button", m.Center);
            return m.On ? "Портативный скруббер включён." : "Портативный скруббер выключен.";
        }
    }
}
