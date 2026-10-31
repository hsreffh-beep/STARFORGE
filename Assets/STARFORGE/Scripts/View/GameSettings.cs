using UnityEngine;

namespace Starforge
{
    /// <summary>Rebindable keys (arrows always move as well).</summary>
    public static class Keybinds
    {
        public static readonly string[] Actions = { "up", "down", "left", "right", "use", "drop", "swap", "interact", "throw", "rest", "resist", "combat" };
        public static readonly string[] Names = { "Вверх", "Вниз", "Влево", "Вправо", "Использовать предмет", "Бросить / отпустить", "Сменить руку", "Действие рядом", "Кинуть", "Лечь / встать", "Сопротивляться", "Боевой режим" };
        static readonly KeyCode[] Defaults = { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Z, KeyCode.Q, KeyCode.X, KeyCode.E, KeyCode.G, KeyCode.B, KeyCode.R, KeyCode.C };
        static readonly KeyCode[] keys = (KeyCode[])Defaults.Clone();

        static int Index(string action) { return System.Array.IndexOf(Actions, action); }
        public static KeyCode Get(string action) { int i = Index(action); return i >= 0 ? keys[i] : KeyCode.None; }
        public static void Set(string action, KeyCode k)
        {
            int i = Index(action);
            if (i < 0) return;
            for (int j = 0; j < keys.Length; j++) if (j != i && keys[j] == k) keys[j] = keys[i];   // swap with whoever had it
            keys[i] = k;
        }
        public static bool Down(string action) { return Input.GetKeyDown(Get(action)); }
        public static bool Held(string action) { return Input.GetKey(Get(action)); }
        public static void Reset() { for (int i = 0; i < keys.Length; i++) keys[i] = Defaults[i]; }
        public static void Load()
        {
            for (int i = 0; i < keys.Length; i++)
                keys[i] = (KeyCode)PlayerPrefs.GetInt("sf.key." + Actions[i], (int)Defaults[i]);
        }
        public static void Save() { for (int i = 0; i < keys.Length; i++) PlayerPrefs.SetInt("sf.key." + Actions[i], (int)keys[i]); }
    }

    /// <summary>Player settings stored in PlayerPrefs.</summary>
    public class GameSettings
    {
        public float MasterVolume = 0.8f;
        public bool Fullscreen = true;
        public bool VSync = true;
        public int Quality = -1;
        public float UiScale = 1.15f;
        public string CritEmote = "задыхается!";
        public string DeathEmote = "";        // empty: the default "Его тело застывает..."
        public bool ShowOverlays = true;

        // Sound channels, interface, lighting, AI and world (the settings tabs).
        public float MusicVolume = 0.45f, SfxVolume = 0.8f, AmbientVolume = 0.5f, RadioVolume = 0.7f;
        public float TextScale = 1f, WindowOpacity = 0.95f, WheelSensitivity = 1f;
        public int LightQuality = 2;          // 0 off, 1 flat, 2 soft shadows, 3 bounce light
        public bool GasFx = true, MenuParallax = true, Bloom = true;
        public float EventRate = 1f;          // random events per hour, relative
        public int AiLevel = 1;               // 0 simple, 1 normal, 2 rich (more mischief and socialising)
        public int ShiftMinutes = 0;          // 0 = endless, else the evacuation shuttle is sent after this long
        public bool Threats = true;

        public static readonly string[] LightNames = { "Выключено", "Плоское", "Мягкие тени", "Трассировка" };
        public static readonly string[] AiNames = { "Простое", "Обычное", "Живое" };
        public static readonly int[] ShiftChoices = { 0, 30, 45, 60, 90 };

        public static readonly float[] UiScales = { 0.85f, 1f, 1.15f, 1.3f };
        public int ResWidth, ResHeight;   // 0 = keep the current one

        public static GameSettings Load()
        {
            GameSettings s = new GameSettings();
            s.MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("sf.volume", s.MasterVolume));
            s.Fullscreen = PlayerPrefs.GetInt("sf.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            s.VSync = PlayerPrefs.GetInt("sf.vsync", 1) == 1;
            s.Quality = PlayerPrefs.GetInt("sf.quality", QualitySettings.GetQualityLevel());
            s.UiScale = Mathf.Clamp(PlayerPrefs.GetFloat("sf.uiscale2", 1.15f), 0.85f, 1.3f);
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
            PlayerPrefs.SetFloat("sf.uiscale2", UiScale);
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
