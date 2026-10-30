using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Creates a safe, separate ShipBuilder prototype scene without replacing the existing menu scene.</summary>
public static class STARFORGEPrototypeSceneBuilder
{
    [MenuItem("STARFORGE/Create Ship Builder Prototype Scene")]
    public static void CreateScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        const string folder = "Assets/Scenes";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets", "Scenes");

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject cameraObject = new GameObject("Main Camera");
        Camera cam = cameraObject.AddComponent<Camera>();
        cameraObject.tag = "MainCamera";
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.012f, 0.025f, 0.055f);
        cam.orthographic = true;
        cam.orthographicSize = 12f;
        cameraObject.AddComponent<AudioListener>();

        GameObject lightObject = new GameObject("Shipyard Light");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.15f;
        lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.ambientLight = new Color(0.35f, 0.40f, 0.48f);

        GameObject controller = new GameObject("STARFORGE Ship Builder");
        controller.AddComponent<ShipBuilderPrototype>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, folder + "/ShipBuilder.unity");

        List<EditorBuildSettingsScene> buildScenes = new List<EditorBuildSettingsScene>();
        bool exists = false;
        EditorBuildSettingsScene[] currentScenes = EditorBuildSettings.scenes;
        for (int i = 0; i < currentScenes.Length; i++)
        {
            buildScenes.Add(currentScenes[i]);
            if (currentScenes[i].path == folder + "/ShipBuilder.unity") exists = true;
        }
        if (!exists) buildScenes.Add(new EditorBuildSettingsScene(folder + "/ShipBuilder.unity", true));
        EditorBuildSettings.scenes = buildScenes.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("STARFORGE: ShipBuilder scene created. Press Play to test the ship-building prototype.");
    }
}
