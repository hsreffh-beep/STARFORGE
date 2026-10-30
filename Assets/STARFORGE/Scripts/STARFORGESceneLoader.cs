using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Attach to a GameObject and connect a UI Button OnClick to LoadFactory (or LoadShipBuilder).</summary>
public class STARFORGESceneLoader : MonoBehaviour
{
    public string shipBuilderSceneName = "ShipBuilder";
    public string factorySceneName = "Factory";

    public void LoadShipBuilder()
    {
        Load(shipBuilderSceneName);
    }

    public void LoadFactory()
    {
        Load(factorySceneName);
    }

    void Load(string sceneName)
    {
        if (Application.CanStreamedLevelBeLoaded(sceneName))
            SceneManager.LoadScene(sceneName);
        else
            Debug.LogWarning("STARFORGE: Scene '" + sceneName + "' is missing from Build Settings.");
    }
}
