using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Rebindable keys after BlueMoon's /datum/keybinding defaults (throw G, resist R and rest B stay STARFORGE's).
    /// A binding is a key plus modifiers (1 Shift, 2 Ctrl, 4 Alt); arrows always move as well.
    /// </summary>
    public static class Keybinds
    {
        public const int Shift = 1, Ctrl = 2, Alt = 4;
        const int Version = 2;

        public static readonly string[] Actions = {
            "up", "down", "left", "right", "jump", "pixelshift", "tilt",
            "use", "drop", "swap", "throw", "rest", "resist", "combat", "equip", "belt", "suitstore", "bag", "give", "show", "stoppull",
            "block", "parry",
            "say", "whisper", "emote",
            "t_head", "t_chest", "t_groin", "t_rarm", "t_larm", "t_rleg", "t_lleg",
            "manifest", "tasks", "inventory", "orders", "blueprints",
            "help", "screenshot", "console", "aghost", "playerpanel", "buildmode", "invisimin", "tags", "fullscreen", "minhud" };
        public static readonly string[] Names = {
            "Вверх", "Вниз", "Влево", "Вправо", "Прыжок", "Сдвиг на пиксель (удерживать + движение)", "Наклон (удерживать + влево/вправо)",
            "Использовать предмет", "Бросить / отпустить", "Сменить руку", "Кинуть", "Лечь / встать", "Сопротивляться", "Боевой режим",
            "Быстро надеть / действие рядом", "Пояс", "Хранилище костюма", "Рюкзак", "Передать предмет", "Показать предмет", "Перестать тащить",
            "Блок (удерживать)", "Парирование",
            "Сказать", "Шёпот", "Эмоут (me)",
            "Цель: голова", "Цель: торс", "Цель: пах", "Цель: правая рука", "Цель: левая рука", "Цель: правая нога", "Цель: левая нога",
            "Экипаж", "Задачи", "Инвентарь", "Приказы (глава)", "Чертежи стройки",
            "Подсказка по клавишам", "Скриншот", "Консоль", "Админ-призрак", "Панель игроков", "Режим строительства", "Невидимость админа", "Метки (теги)", "Полный экран", "Минимальный HUD" };
        public static readonly string[] Groups = {
            "Движение", "", "", "", "", "", "",
            "Действия", "", "", "", "", "", "", "", "", "", "", "", "", "",
            "Бой", "",
            "Речь", "", "",
            "Часть тела (NumPad)", "", "", "", "", "", "",
            "Окна", "", "", "", "",
            "Клиент и админка", "", "", "", "", "", "", "", "", "" };
        static readonly KeyCode[] DefKeys = {
            KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Space, KeyCode.V, KeyCode.N,
            KeyCode.Z, KeyCode.Q, KeyCode.X, KeyCode.G, KeyCode.B, KeyCode.R, KeyCode.C, KeyCode.E, KeyCode.E, KeyCode.Q, KeyCode.B, KeyCode.G, KeyCode.G, KeyCode.H,
            KeyCode.F, KeyCode.Insert,
            KeyCode.T, KeyCode.Y, KeyCode.M,
            KeyCode.Keypad8, KeyCode.Keypad5, KeyCode.Keypad2, KeyCode.Keypad4, KeyCode.Keypad6, KeyCode.Keypad1, KeyCode.Keypad3,
            KeyCode.Tab, KeyCode.J, KeyCode.I, KeyCode.O, KeyCode.K,
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F5, KeyCode.F6, KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F11, KeyCode.F12 };
        static readonly int[] DefMods = {
            0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, Shift, Shift, Shift, Ctrl, Shift, 0,
            0, 0,
            0, 0, 0,
            0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        static readonly KeyCode[] keys = (KeyCode[])DefKeys.Clone();
        static readonly int[] mods = (int[])DefMods.Clone();

        static int Index(string action) { return System.Array.IndexOf(Actions, action); }
        public static KeyCode Get(string action) { int i = Index(action); return i >= 0 ? keys[i] : KeyCode.None; }
        public static int ModsOf(string action) { int i = Index(action); return i >= 0 ? mods[i] : 0; }

        public static int CurrentMods()
        {
            int m = 0;
            if (GIn.V != null) return GIn.V.Mods;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) m |= Shift;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) m |= Ctrl;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) m |= Alt;
            return m;
        }

        public static void Set(string action, KeyCode k) { Set(action, k, 0); }
        public static void Set(string action, KeyCode k, int m)
        {
            int i = Index(action);
            if (i < 0) return;
            for (int j = 0; j < keys.Length; j++)
                if (j != i && keys[j] == k && mods[j] == m) { keys[j] = keys[i]; mods[j] = mods[i]; }   // swap with whoever had it
            keys[i] = k;
            mods[i] = m;
        }

        /// <summary>Pressed this frame with exactly its modifiers (E and Shift+E are different actions, like in BM).</summary>
        public static bool Down(string action)
        {
            int i = Index(action);
            if (GIn.V != null) return GIn.V.Actions.Contains(action);   // a network client's own bindings, resolved there
            return i >= 0 && keys[i] != KeyCode.None && Input.GetKeyDown(keys[i]) && CurrentMods() == mods[i];
        }

        /// <summary>Held, modifiers ignored (movement, block).</summary>
        public static bool Held(string action) { return GIn.V != null ? GIn.V.HeldActions.Contains(action) : Input.GetKey(Get(action)); }

        public static string Label(string action)
        {
            int i = Index(action);
            return i < 0 ? "" : Label(keys[i], mods[i]);
        }

        public static string Label(KeyCode k, int m)
        {
            string s = k.ToString();
            if (s.StartsWith("Alpha")) s = s.Substring(5);
            else if (s.StartsWith("Keypad")) s = "NUM" + s.Substring(6);
            else if (s == "Space") s = "ПРОБЕЛ";
            else if (s == "None") s = "—";
            s = s.ToUpper();
            if ((m & Alt) != 0) s = "ALT+" + s;
            if ((m & Shift) != 0) s = "SHIFT+" + s;
            if ((m & Ctrl) != 0) s = "CTRL+" + s;
            return s;
        }

        public static void Reset() { for (int i = 0; i < keys.Length; i++) { keys[i] = DefKeys[i]; mods[i] = DefMods[i]; } }
        public static void Load()
        {
            if (PlayerPrefs.GetInt("sf.keyver", 0) != Version) { Reset(); return; }   // older layouts had other defaults
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = (KeyCode)PlayerPrefs.GetInt("sf.key." + Actions[i], (int)DefKeys[i]);
                mods[i] = PlayerPrefs.GetInt("sf.mod." + Actions[i], DefMods[i]);
            }
        }
        public static void Save()
        {
            PlayerPrefs.SetInt("sf.keyver", Version);
            for (int i = 0; i < keys.Length; i++) { PlayerPrefs.SetInt("sf.key." + Actions[i], (int)keys[i]); PlayerPrefs.SetInt("sf.mod." + Actions[i], mods[i]); }
        }
    }

    /// <summary>Player settings stored in PlayerPrefs.</summary>
    public class GameSettings
    {
        public float MasterVolume = 0.8f;
        public bool Fullscreen = true;
        public bool VSync = true;
        public int Quality = -1;
        public float UiScale = 1.3f;
        public string CritEmote = "задыхается!";
        public string DeathEmote = "";        // empty: the default "Его тело застывает..."
        public bool ShowOverlays = true;

        // Sound channels, interface, lighting, AI and world (the settings tabs).
        public float MusicVolume = 0.45f, SfxVolume = 0.8f, AmbientVolume = 0.5f, RadioVolume = 0.7f;
        public float TextScale = 1f, WindowOpacity = 0.95f, WheelSensitivity = 1f;
        public int LightQuality = 2;          // 0 off, 1 flat, 2 soft shadows, 3 bounce light
        public bool GasFx = true, MenuParallax = true, Bloom = true, ScreenShake = true;
        public bool EyeGlow = true, MachineGlow = true;   // eyes and machines' indicator lights glowing in the dark
        public float EventRate = 1f;          // random events per hour, relative
        public int AiLevel = 1;               // 0 simple, 1 normal, 2 rich (more mischief and socialising)
        public int ShiftMinutes = 0;          // 0 = endless, else the evacuation shuttle is sent after this long
        public bool Threats = true;
        public int PlayerAntag = 1;           // 0 never, 1 sometimes (20 %), 2 always an InteQ traitor

        public static readonly string[] LightNames = { "Выключено", "Плоское", "Мягкие тени", "Трассировка" };
        public static readonly string[] AiNames = { "Простое", "Обычное", "Живое" };
        public static readonly int[] ShiftChoices = { 0, 30, 45, 60, 90 };

        public static readonly float[] UiScales = { 0.85f, 1f, 1.15f, 1.3f, 1.45f, 1.6f };
        public int ResWidth, ResHeight;   // 0 = keep the current one

        public static GameSettings Load()
        {
            GameSettings s = new GameSettings();
            s.MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("sf.volume", s.MasterVolume));
            s.Fullscreen = PlayerPrefs.GetInt("sf.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            s.VSync = PlayerPrefs.GetInt("sf.vsync", 1) == 1;
            s.Quality = PlayerPrefs.GetInt("sf.quality", QualitySettings.GetQualityLevel());
            s.UiScale = Mathf.Clamp(PlayerPrefs.GetFloat("sf.uiscale3", 1.3f), 0.85f, 1.6f);
            s.ResWidth = PlayerPrefs.GetInt("sf.resw", 0);
            s.ResHeight = PlayerPrefs.GetInt("sf.resh", 0);
            s.ShowOverlays = PlayerPrefs.GetInt("sf.overlays", 1) == 1;
            s.CritEmote = PlayerPrefs.GetString("sf.critemote", s.CritEmote);
            s.DeathEmote = PlayerPrefs.GetString("sf.deathemote", s.DeathEmote);
            s.MusicVolume = PlayerPrefs.GetFloat("sf.music", s.MusicVolume);
            s.SfxVolume = PlayerPrefs.GetFloat("sf.sfx", s.SfxVolume);
            s.AmbientVolume = PlayerPrefs.GetFloat("sf.ambient", s.AmbientVolume);
            s.RadioVolume = PlayerPrefs.GetFloat("sf.radio", s.RadioVolume);
            s.TextScale = Mathf.Clamp(PlayerPrefs.GetFloat("sf.textscale", 1f), 0.85f, 1.3f);
            s.WindowOpacity = Mathf.Clamp(PlayerPrefs.GetFloat("sf.opacity", s.WindowOpacity), 0.5f, 1f);
            s.WheelSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("sf.wheel", 1f), 0.3f, 3f);
            s.LightQuality = Mathf.Clamp(PlayerPrefs.GetInt("sf.light", 2), 0, 3);
            s.GasFx = PlayerPrefs.GetInt("sf.gasfx", 1) == 1;
            s.MenuParallax = PlayerPrefs.GetInt("sf.parallax", 1) == 1;
            s.Bloom = PlayerPrefs.GetInt("sf.bloom", 1) == 1;
            s.EyeGlow = PlayerPrefs.GetInt("sf.eyeglow", 1) == 1;
            s.MachineGlow = PlayerPrefs.GetInt("sf.machglow", 1) == 1;
            s.ScreenShake = PlayerPrefs.GetInt("sf.shake", 1) == 1;
            s.PlayerAntag = Mathf.Clamp(PlayerPrefs.GetInt("sf.antag", 1), 0, 2);
            s.EventRate = Mathf.Clamp(PlayerPrefs.GetFloat("sf.events", 1f), 0.25f, 3f);
            s.AiLevel = Mathf.Clamp(PlayerPrefs.GetInt("sf.ailevel", 1), 0, 2);
            s.ShiftMinutes = PlayerPrefs.GetInt("sf.shift", 0);
            s.Threats = PlayerPrefs.GetInt("sf.threats", 1) == 1;
            Keybinds.Load();
            return s;
        }

        public void Save()
        {
            PlayerPrefs.SetFloat("sf.volume", MasterVolume);
            PlayerPrefs.SetInt("sf.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("sf.vsync", VSync ? 1 : 0);
            PlayerPrefs.SetInt("sf.quality", Quality);
            PlayerPrefs.SetFloat("sf.uiscale3", UiScale);
            PlayerPrefs.SetInt("sf.resw", ResWidth);
            PlayerPrefs.SetInt("sf.resh", ResHeight);
            PlayerPrefs.SetInt("sf.overlays", ShowOverlays ? 1 : 0);
            PlayerPrefs.SetString("sf.critemote", CritEmote ?? "");
            PlayerPrefs.SetString("sf.deathemote", DeathEmote ?? "");
            PlayerPrefs.SetFloat("sf.music", MusicVolume);
            PlayerPrefs.SetFloat("sf.sfx", SfxVolume);
            PlayerPrefs.SetFloat("sf.ambient", AmbientVolume);
            PlayerPrefs.SetFloat("sf.radio", RadioVolume);
            PlayerPrefs.SetFloat("sf.textscale", TextScale);
            PlayerPrefs.SetFloat("sf.opacity", WindowOpacity);
            PlayerPrefs.SetFloat("sf.wheel", WheelSensitivity);
            PlayerPrefs.SetInt("sf.light", LightQuality);
            PlayerPrefs.SetInt("sf.gasfx", GasFx ? 1 : 0);
            PlayerPrefs.SetInt("sf.parallax", MenuParallax ? 1 : 0);
            PlayerPrefs.SetInt("sf.bloom", Bloom ? 1 : 0);
            PlayerPrefs.SetInt("sf.eyeglow", EyeGlow ? 1 : 0);
            PlayerPrefs.SetInt("sf.machglow", MachineGlow ? 1 : 0);
            PlayerPrefs.SetInt("sf.shake", ScreenShake ? 1 : 0);
            PlayerPrefs.SetInt("sf.antag", PlayerAntag);
            PlayerPrefs.SetFloat("sf.events", EventRate);
            PlayerPrefs.SetInt("sf.ailevel", AiLevel);
            PlayerPrefs.SetInt("sf.shift", ShiftMinutes);
            PlayerPrefs.SetInt("sf.threats", Threats ? 1 : 0);
            Keybinds.Save();
            PlayerPrefs.Save();
        }

        public void Apply()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (Quality >= 0 && Quality < QualitySettings.names.Length && Quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(Quality, true);
            if (Application.isEditor) return;
            if (ResWidth > 0 && ResHeight > 0 && (Screen.width != ResWidth || Screen.height != ResHeight || Screen.fullScreen != Fullscreen))
                Screen.SetResolution(ResWidth, ResHeight, Fullscreen);
            else if (Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
        }
    }
}
