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
        public float UiScale = 1f;
        public bool ShowOverlays = true;

        public static readonly float[] UiScales = { 1f, 1.25f, 1.5f, 2f };

        public static GameSettings Load()
        {
            GameSettings s = new GameSettings();
            s.MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("sf.volume", s.MasterVolume));
            s.Fullscreen = PlayerPrefs.GetInt("sf.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            s.VSync = PlayerPrefs.GetInt("sf.vsync", 1) == 1;
            s.Quality = PlayerPrefs.GetInt("sf.quality", QualitySettings.GetQualityLevel());
            s.UiScale = Mathf.Clamp(PlayerPrefs.GetFloat("sf.uiscale", DefaultUiScale()), 1f, 2f);
            s.ShowOverlays = PlayerPrefs.GetInt("sf.overlays", 1) == 1;
            return s;
        }

        static float DefaultUiScale()
        {
            return Screen.height >= 1400 ? 1.5f : (Screen.height >= 1000 ? 1.25f : 1f);
        }

        public void Save()
        {
            PlayerPrefs.SetFloat("sf.volume", MasterVolume);
            PlayerPrefs.SetInt("sf.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("sf.vsync", VSync ? 1 : 0);
            PlayerPrefs.SetInt("sf.quality", Quality);
            PlayerPrefs.SetFloat("sf.uiscale", UiScale);
            PlayerPrefs.SetInt("sf.overlays", ShowOverlays ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Apply()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (Quality >= 0 && Quality < QualitySettings.names.Length && Quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(Quality, true);
            if (!Application.isEditor && Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
        }
    }
}
