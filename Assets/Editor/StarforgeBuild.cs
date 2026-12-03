using UnityEditor;
using UnityEngine;

/// <summary>Builds a Windows player of the Station scene. Batch: -executeMethod StarforgeBuild.BuildWindows</summary>
public static class StarforgeBuild
{
    /// <summary>Where the player goes: Build, or STARFORGE_BUILD_DIR (a second folder while the first one is running).</summary>
    static string Dir { get { string d = System.Environment.GetEnvironmentVariable("STARFORGE_BUILD_DIR"); return string.IsNullOrEmpty(d) ? "Build" : d; } }
    [MenuItem("STARFORGE/Собрать Windows-версию")]

    public static void BuildWindows()
    {
        StarforgeStationTools.CreateScene();
        // The factory keeps running when the window loses focus; resolution is chosen in the in-game settings.
        PlayerSettings.bundleVersion = "0.90.0";
        PlayerSettings.runInBackground = true;
        PlayerSettings.displayResolutionDialog = ResolutionDialogSetting.Disabled;
        // The game opens on its own boot screen (StationUI.Boot). Unity's splash goes where the licence allows it
        // (Plus/Pro); with a Personal licence Unity keeps "Made with Unity", so it is made short and dark like ours.
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.SplashScreen.backgroundColor = new Color(0.004f, 0.008f, 0.02f);
        PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
        PlayerSettings.SplashScreen.animationMode = PlayerSettings.SplashScreen.AnimationMode.Static;
        PlayerSettings.SplashScreen.overlayOpacity = 0f;
        string[] scenes = { StarforgeStationTools.ScenePath };
        System.DateTime started = System.DateTime.Now.AddSeconds(-1);
        UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(scenes, Dir + "/STARFORGE.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        string error = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? null : report.summary.result + ", " + report.summary.totalErrors + " errors";
        // the player data being written is what decides success (editor messages can be counted as build errors)
        bool written = System.IO.File.Exists(Dir + "/STARFORGE_Data/level0") && System.IO.File.GetLastWriteTime(Dir + "/STARFORGE_Data/level0") >= started;
        if (string.IsNullOrEmpty(error)) Debug.Log("STARFORGE: build finished: " + Dir + "/STARFORGE.exe");
        else if (written) Debug.LogWarning("STARFORGE: build finished, Unity reported: " + error);
        else Debug.LogError("STARFORGE: build failed: " + error);
        if (UnityEditorInternal.InternalEditorUtility.inBatchMode) EditorApplication.Exit(written ? 0 : 1);
    }
}
