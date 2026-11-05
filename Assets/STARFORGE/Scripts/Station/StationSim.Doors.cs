using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Airlock maintenance after BlueMoon: a screwdriver opens the panel, the wires inside are cut and mended with
    /// wirecutters or pulsed with a multitool. Without power an airlock does not open by itself, but a crowbar pries
    /// it open and it stays open until the power comes back. Refused cards make the lights blink red with a buzz.
    /// </summary>
    public partial class StationSim
    {
        public const int WirePower = 0, WireBolts = 1, WireIdScan = 2, WireTiming = 3;
        public static readonly string[] WireColors = { "красный", "синий", "зелёный", "жёлтый", "оранжевый", "фиолетовый" };
        public static readonly Color[] WireTints =
        {
            new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.5f, 1f), new Color(0.3f, 0.85f, 0.35f),
            new Color(0.95f, 0.85f, 0.2f), new Color(1f, 0.55f, 0.15f), new Color(0.7f, 0.35f, 0.9f),
        };
        float doorPowerTimer;

        public bool DoorPowered(DoorState d)
        {
            return !d.Unpowered;
        }

        /// <summary>Wire colours differ between doors (BM wires are randomised per round).</summary>
        public int[] WiresOf(DoorState d)
        {
            if (d.WireColor != null) return d.WireColor;
            System.Random r = new System.Random(d.Info.x * 7919 + d.Info.y * 104729 + Seed);
            int[] all = { 0, 1, 2, 3, 4, 5 };
            for (int i = all.Length - 1; i > 0; i--) { int j = r.Next(i + 1); int tmp = all[i]; all[i] = all[j]; all[j] = tmp; }
            d.WireColor = new[] { all[0], all[1], all[2], all[3] };
            return d.WireColor;
        }

        void TickDoorPower(float dt)
        {
            doorPowerTimer -= dt;
            if (doorPowerTimer > 0f) return;
            doorPowerTimer = 0.5f;
            foreach (DoorState d in Map.Doors)
            {
                if (d.ButtonOnly) continue;
                StationArea a = Map.AreaAt(d.Info.x, d.Info.y);
                int ai = Map.File.area[Map.Index(d.Info.x, d.Info.y)];
                bool on = EnvPowered(ai) && !d.WireCut[WirePower] && Elapsed >= d.PowerOffUntil;
                bool was = !d.Unpowered;
                d.Unpowered = !on;
                if (on && !was && d.Forced)
                {
                    // Power is back: the door's motor closes it again.
                    d.Forced = false;
                    d.Open = false;
                }
            }
        }

        /// <summary>The red blink and the buzz when a card is refused (instead of a message on the screen).</summary>
        public void DenyAt(DoorState d)
        {
            if (d.DeniedFlash > 0.3f) return;
            d.DeniedFlash = 1f;
            Sfx("denied", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
        }

        /// <summary>Screwdriver: opens or closes the maintenance panel.</summary>
        public string TogglePanel(CrewMember c, DoorState d)
        {
            if (d.ButtonOnly) return "У гермозатвора нет панели обслуживания.";
            d.PanelOpen = !d.PanelOpen;
            Sfx("screwdriver", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
            Notice(c.FirstName + (d.PanelOpen ? " откручивает" : " закручивает") + " панель обслуживания шлюза.", c);
            return null;
        }

        /// <summary>Wirecutters cut (or mend) a wire, a multitool pulses it.</summary>
        public string WorkWire(CrewMember c, DoorState d, int wire, bool pulse)
        {
            Vector2 at = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f);
            if (!d.PanelOpen) return "Панель закрыта.";
            if ((at - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (pulse)
            {
                if (c.FindItem(x => x.tool == "multitool") == null) return "Нужен мультитул.";
                if (d.WireCut[wire]) return "Провод перерезан — импульс не пройдёт.";
                Sfx("multitool", at);
                switch (wire)
                {
                    case WirePower: d.PowerOffUntil = Elapsed + 30f; d.Unpowered = true; doorPowerTimer = 0f; return "Питание шлюза отключено на 30 секунд.";
                    case WireBolts: SetBolts(d, !d.Bolted); return d.Bolted ? "Болты опущены." : "Болты подняты.";
                    case WireIdScan: DenyAt(d); return "Индикатор мигнул красным.";
                    default: if (d.Open && !d.Forced) { d.Open = false; } return "Шлюз щёлкнул механизмом.";
                }
            }
            if (c.FindItem(x => x.tool == "wirecutter") == null) return "Нужны кусачки.";
            d.WireCut[wire] = !d.WireCut[wire];
            Sfx("wirecut", at);
            if (!d.WireCut[wire]) { doorPowerTimer = 0f; return "Провод восстановлен."; }
            if (!d.Unpowered && wire != WireTiming && Random01 < 0.35f)
            {
                // Cutting live wires bites.
                DamageStamina(c, 25f);
                c.Burn += 3f;
                Sfx("zap", at);
                Effect("spark", at, at, new Color(1f, 0.9f, 0.4f), 0.3f);
            }
            switch (wire)
            {
                case WirePower: doorPowerTimer = 0f; return "Питание перерезано: шлюз обесточен.";
                case WireBolts: SetBolts(d, true); return "Болты упали.";
                case WireIdScan: return "Сканер ID отключён: шлюз больше не проверяет доступ.";
                default: return "Таймер закрытия отключён.";
            }
        }

        void SetBolts(DoorState d, bool down)
        {
            if (d.Bolted == down) return;
            d.Bolted = down;
            Sfx(down ? "bolts_down" : "bolts_up", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
        }

        /// <summary>A crowbar on an airlock without power pries it open (or shut). Bolted doors do not move.</summary>
        public string PryDoor(CrewMember c, DoorState d)
        {
            Vector2 at = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f);
            if (d.Firelock) return PryFirelock(c, d);
            if (d.ButtonOnly) return "Гермозатвор ломом не открыть.";
            if (!d.Unpowered) return "Шлюз под питанием: мотор не даёт раздвинуть створки.";
            if (d.Bolted) return "Болты держат створки.";
            d.Open = !d.Open;
            d.Forced = d.Open;
            Sfx("crowbar", at);
            Notice(c.FirstName + (d.Open ? " раздвигает створки шлюза ломом." : " задвигает створки шлюза."), c);
            return null;
        }

        /// <summary>The ID scanner wire cut: the door opens for everyone.</summary>
        public static bool ScannerCut(DoorState d) { return d.WireCut[WireIdScan]; }
    }
}
