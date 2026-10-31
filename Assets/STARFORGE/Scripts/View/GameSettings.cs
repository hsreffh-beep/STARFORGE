using UnityEngine;

namespace Starforge
{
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
