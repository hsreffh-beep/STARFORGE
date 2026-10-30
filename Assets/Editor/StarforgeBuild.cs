using UnityEditor;
using UnityEngine;

/// <summary>Builds a Windows player of the Station scene. Batch: -executeMethod StarforgeBuild.BuildWindows</summary>
public static class StarforgeBuild
{
    [MenuItem("STARFORGE/Собрать Windows-версию")]
    public static void BuildWindows()
    {
        StarforgeStationTools.CreateScene();
        // The factory keeps running when the window loses focus; resolution is chosen in the in-game settings.
        PlayerSettings.runInBackground = true;
        PlayerSettings.displayResolutionDialog = ResolutionDialogSetting.Disabled;
        string[] scenes = { StarforgeStationTools.ScenePath };
        System.DateTime started = System.DateTime.Now.AddSeconds(-1);
        string error = BuildPipeline.BuildPlayer(scenes, "Build/STARFORGE.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        // Unity 5.6 counts unrelated editor messages (e.g. "GetVirtualKey" with a non-English keyboard layout)
        // as build errors; the player data being written is what decides success.
        bool written = System.IO.File.Exists("Build/STARFORGE_Data/level0") && System.IO.File.GetLastWriteTime("Build/STARFORGE_Data/level0") >= started;
        if (string.IsNullOrEmpty(error)) Debug.Log("STARFORGE: build finished: Build/STARFORGE.exe");
        else if (written) Debug.LogWarning("STARFORGE: build finished, Unity reported: " + error);
        else Debug.LogError("STARFORGE: build failed: " + error);
        if (UnityEditorInternal.InternalEditorUtility.inBatchMode) EditorApplication.Exit(written ? 0 : 1);
    }
}
