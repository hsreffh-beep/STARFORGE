using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// First playable STARFORGE ship-construction prototype.
/// Designed to work with the legacy input system (including Unity 5.6).
/// LMB: place; RMB: remove; 1-5: select module; R: rotate; wheel: zoom; WASD/arrows: pan.
/// </summary>
public class ShipBuilderPrototype : MonoBehaviour
{
    private enum ModuleType { Hull, Generator, Drill, Assembler, Research }

    [Header("Grid")]
    public int gridSize = 20;
    public float cameraZoom = 12f;

    private Camera sceneCamera;
    private Transform modulesRoot;
    private Transform hoverRoot;
    private Renderer hoverRenderer;
    private Material[] moduleMaterials;
    private Material hoverMaterial;
    private Material darkMaterial;
    private Material gridMaterial;
    private Material accentGridMaterial;
    private readonly Dictionary<int, GameObject> placed = new Dictionary<int, GameObject>();
    private ModuleType selected = ModuleType.Hull;
    private int hoveredX = -1;
    private int hoveredZ = -1;
    private int rotationSteps;
    private Vector3 cameraFocus = new Vector3(10f, 0f, 10f);
    private float sidebarWidth = 320f;
    private GUIStyle titleStyle;
    private GUIStyle subtitleStyle;
    private GUIStyle bodyStyle;
    private GUIStyle smallStyle;
    private GUIStyle buttonStyle;

    private static readonly string[] ModuleNames = { "Корпус", "Генератор", "Бур", "Сборщик", "Лаборатория" };
    private static readonly string[] ModuleDescriptions = {
        "Базовый строительный модуль",
        "Вырабатывает энергию (пока макет)",
        "Добывает руду (пока макет)",
        "Производит компоненты (макет)",
        "Открывает путь к исследованиям"
    };

    private void Start()
    {
        sceneCamera = Camera.main;
        if (sceneCamera == null) sceneCamera = FindObjectOfType<Camera>();
        if (sceneCamera != null)
        {
            sceneCamera.orthographic = true;
            sceneCamera.orthographicSize = cameraZoom;
            sceneCamera.backgroundColor = new Color(0.012f, 0.025f, 0.055f);
            UpdateCameraTransform();
        }
        CreateMaterials();
        CreateWorld();
        CreateStyles();
    }

    private void Update()
    {
        if (sceneCamera == null) return;
        UpdateCameraInput();
        UpdateHover();

        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) Select(ModuleType.Hull);
        if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) Select(ModuleType.Generator);
        if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) Select(ModuleType.Drill);
        if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) Select(ModuleType.Assembler);
        if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) Select(ModuleType.Research);
        if (Input.GetKeyDown(KeyCode.R)) rotationSteps = (rotationSteps + 1) % 4;

        if (!PointerOverSidebar() && hoveredX >= 0 && hoveredZ >= 0)
        {
            if (Input.GetMouseButtonDown(0)) PlaceModule(hoveredX, hoveredZ);
            if (Input.GetMouseButtonDown(1)) RemoveModule(hoveredX, hoveredZ);
        }
    }

    private void UpdateCameraInput()
    {
        float speed = 9f * Time.deltaTime;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) cameraFocus.x -= speed;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) cameraFocus.x += speed;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) cameraFocus.z += speed;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) cameraFocus.z -= speed;
        float wheel = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(wheel) > 0.001f) cameraZoom = Mathf.Clamp(cameraZoom - wheel * 3f, 5f, 22f);
        sceneCamera.orthographicSize = cameraZoom;
        UpdateCameraTransform();
    }

    private void UpdateCameraTransform()
    {
        if (sceneCamera == null) return;
        sceneCamera.transform.position = cameraFocus + new Vector3(12f, 17f, -12f);
        sceneCamera.transform.LookAt(cameraFocus);
    }

    private bool PointerOverSidebar()
    {
        Vector3 mouse = Input.mousePosition;
        return mouse.x < sidebarWidth && Screen.height - mouse.y < Screen.height;
    }

    private void CreateMaterials()
    {
        moduleMaterials = new Material[5];
        moduleMaterials[0] = NewMaterial(new Color(0.16f, 0.31f, 0.43f));
        moduleMaterials[1] = NewMaterial(new Color(1.00f, 0.40f, 0.10f));
        moduleMaterials[2] = NewMaterial(new Color(0.12f, 0.72f, 0.82f));
        moduleMaterials[3] = NewMaterial(new Color(0.23f, 0.66f, 0.45f));
        moduleMaterials[4] = NewMaterial(new Color(0.55f, 0.43f, 0.91f));
        hoverMaterial = NewMaterial(new Color(0.25f, 0.92f, 1.0f));
        darkMaterial = NewMaterial(new Color(0.025f, 0.07f, 0.12f));
        gridMaterial = NewMaterial(new Color(0.055f, 0.19f, 0.27f));
        accentGridMaterial = NewMaterial(new Color(0.10f, 0.34f, 0.43f));
    }

    private Material NewMaterial(Color color)
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Diffuse");
        Material mat = new Material(shader);
        mat.color = color;
        return mat;
    }

    private void CreateWorld()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Shipyard_Floor";
        floor.transform.position = new Vector3(gridSize * 0.5f, -0.16f, gridSize * 0.5f);
        floor.transform.localScale = new Vector3(gridSize, 0.3f, gridSize);
        floor.GetComponent<Renderer>().sharedMaterial = darkMaterial;

        GameObject gridRoot = new GameObject("Grid_Lines");
        for (int i = 0; i <= gridSize; i++)
        {
            Material lineMat = (i % 5 == 0) ? accentGridMaterial : gridMaterial;
            CreateLine(gridRoot.transform, new Vector3(i, -0.005f, gridSize * 0.5f), new Vector3(0.018f, 0.018f, gridSize), "Grid_Z_" + i, lineMat);
            CreateLine(gridRoot.transform, new Vector3(gridSize * 0.5f, -0.005f, i), new Vector3(gridSize, 0.018f, 0.018f), "Grid_X_" + i, lineMat);
        }

        GameObject mods = new GameObject("Placed_Modules");
        modulesRoot = mods.transform;
        GameObject hover = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hover.name = "Cell_Highlight";
        hover.transform.localScale = new Vector3(0.94f, 0.035f, 0.94f);
        hover.GetComponent<Renderer>().sharedMaterial = hoverMaterial;
        Collider c = hover.GetComponent<Collider>();
        if (c != null) Destroy(c);
        hoverRoot = hover.transform;
        hoverRoot.gameObject.SetActive(false);
    }

    private void CreateLine(Transform parent, Vector3 position, Vector3 scale, string objectName, Material mat)
    {
        GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        line.name = objectName;
        line.transform.parent = parent;
        line.transform.position = position;
        line.transform.localScale = scale;
        line.GetComponent<Renderer>().sharedMaterial = mat;
        Collider c = line.GetComponent<Collider>();
        if (c != null) Destroy(c);
    }

    private void UpdateHover()
    {
        if (PointerOverSidebar())
        {
            hoverRoot.gameObject.SetActive(false);
            hoveredX = -1; hoveredZ = -1;
            return;
        }
        Ray ray = sceneCamera.ScreenPointToRay(Input.mousePosition);
        Plane plane = new Plane(Vector3.up, Vector3.zero);
        float distance;
        if (plane.Raycast(ray, out distance))
        {
            Vector3 hit = ray.GetPoint(distance);
            int x = Mathf.FloorToInt(hit.x);
            int z = Mathf.FloorToInt(hit.z);
            if (x >= 0 && z >= 0 && x < gridSize && z < gridSize)
            {
                hoveredX = x; hoveredZ = z;
                hoverRoot.position = new Vector3(x + 0.5f, 0.025f, z + 0.5f);
                hoverRoot.gameObject.SetActive(true);
                return;
            }
        }
        hoveredX = -1; hoveredZ = -1;
        hoverRoot.gameObject.SetActive(false);
    }

    private int CellKey(int x, int z) { return x + z * gridSize; }

    private void PlaceModule(int x, int z)
    {
        int key = CellKey(x, z);
        if (placed.ContainsKey(key)) return;

        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = "Module_" + ModuleNames[(int)selected] + "_" + x + "_" + z;
        block.transform.parent = modulesRoot;
        float width = 0.82f, height = 0.58f, depth = 0.82f;
        if (selected == ModuleType.Hull) { width = 0.90f; height = 0.25f; depth = 0.90f; }
        if (selected == ModuleType.Generator) { width = 0.66f; height = 0.68f; depth = 0.66f; }
        if (selected == ModuleType.Drill) { width = 0.72f; height = 0.78f; depth = 0.72f; }
        if (selected == ModuleType.Assembler) { width = 0.78f; height = 0.48f; depth = 0.78f; }
        if (selected == ModuleType.Research) { width = 0.68f; height = 0.76f; depth = 0.68f; }
        block.transform.position = new Vector3(x + 0.5f, height * 0.5f + 0.035f, z + 0.5f);
        block.transform.localScale = new Vector3(width, height, depth);
        block.transform.rotation = Quaternion.Euler(0f, rotationSteps * 90f, 0f);
        block.GetComponent<Renderer>().sharedMaterial = moduleMaterials[(int)selected];
        placed.Add(key, block);
    }

    private void RemoveModule(int x, int z)
    {
        int key = CellKey(x, z);
        GameObject block;
        if (placed.TryGetValue(key, out block))
        {
            placed.Remove(key);
            Destroy(block);
        }
    }

    private void Select(ModuleType type) { selected = type; }

    private void CreateStyles()
    {
        titleStyle = new GUIStyle(GUI.skin.label); titleStyle.fontSize = 25; titleStyle.fontStyle = FontStyle.Bold; titleStyle.normal.textColor = new Color(0.85f, 0.96f, 1f);
        subtitleStyle = new GUIStyle(GUI.skin.label); subtitleStyle.fontSize = 12; subtitleStyle.normal.textColor = new Color(0.24f, 0.75f, 0.90f);
        bodyStyle = new GUIStyle(GUI.skin.label); bodyStyle.fontSize = 15; bodyStyle.normal.textColor = new Color(0.78f, 0.88f, 0.95f); bodyStyle.wordWrap = true;
        smallStyle = new GUIStyle(GUI.skin.label); smallStyle.fontSize = 11; smallStyle.normal.textColor = new Color(0.48f, 0.65f, 0.76f); smallStyle.wordWrap = true;
        buttonStyle = new GUIStyle(GUI.skin.button); buttonStyle.fontSize = 13; buttonStyle.fontStyle = FontStyle.Bold; buttonStyle.wordWrap = true;
    }

    private void OnGUI()
    {
        if (titleStyle == null) CreateStyles();
        sidebarWidth = Mathf.Clamp(Screen.width * 0.27f, 300f, 360f);
        Color old = GUI.color;
        GUI.color = new Color(0.015f, 0.035f, 0.065f, 0.96f);
        GUI.Box(new Rect(0, 0, sidebarWidth, Screen.height), "");
        GUI.color = old;
        GUI.Label(new Rect(20, 18, sidebarWidth - 40, 36), "STARFORGE", titleStyle);
        GUI.Label(new Rect(22, 52, sidebarWidth - 40, 22), "КОРАБЕЛЬНАЯ ВЕРФЬ // ST-01", subtitleStyle);
        GUI.Box(new Rect(18, 83, sidebarWidth - 36, 2), "");
        GUI.Label(new Rect(22, 98, sidebarWidth - 44, 24), "КОНСТРУКЦИЯ КОРАБЛЯ", bodyStyle);
        GUI.Label(new Rect(22, 124, sidebarWidth - 44, 36), "Выбери модуль, затем кликни по свободной клетке.", smallStyle);

        float bw = (sidebarWidth - 52f) / 2f;
        float bh = 48f;
        float y = 168f;
        DrawModuleButton(ModuleType.Hull, new Rect(18, y, bw, bh), "1  КОРПУС", new Color(0.10f, 0.28f, 0.40f));
        DrawModuleButton(ModuleType.Generator, new Rect(26 + bw, y, bw, bh), "2  ГЕНЕРАТОР", new Color(0.48f, 0.20f, 0.07f));
        y += 56f;
        DrawModuleButton(ModuleType.Drill, new Rect(18, y, bw, bh), "3  БУР", new Color(0.06f, 0.32f, 0.39f));
        DrawModuleButton(ModuleType.Assembler, new Rect(26 + bw, y, bw, bh), "4  СБОРЩИК", new Color(0.10f, 0.33f, 0.22f));
        y += 56f;
        DrawModuleButton(ModuleType.Research, new Rect(18, y, sidebarWidth - 36, bh), "5  НАУЧНАЯ ЛАБОРАТОРИЯ", new Color(0.27f, 0.20f, 0.45f));

        GUI.Label(new Rect(22, 350, sidebarWidth - 44, 22), "ВЫБРАНО: " + ModuleNames[(int)selected].ToUpper(), bodyStyle);
        GUI.Label(new Rect(22, 375, sidebarWidth - 44, 36), ModuleDescriptions[(int)selected], smallStyle);
        GUI.Box(new Rect(18, 418, sidebarWidth - 36, 2), "");
        GUI.Label(new Rect(22, 432, sidebarWidth - 44, 25), "МОДУЛЕЙ ПОСТРОЕНО: " + placed.Count, bodyStyle);
        GUI.Label(new Rect(22, 466, sidebarWidth - 44, 112), "УПРАВЛЕНИЕ\nЛКМ — построить\nПКМ — убрать модуль\n1–5 — выбрать модуль\nR — поворот\nWASD / стрелки — камера\nКолёсико — масштаб", smallStyle);
        GUI.Label(new Rect(22, Screen.height - 48, sidebarWidth - 44, 30), "ПРОТОТИП 0.1  //  ПЕРВЫЙ КОРПУС", subtitleStyle);

        GUI.color = new Color(0.02f, 0.06f, 0.10f, 0.82f);
        GUI.Box(new Rect(sidebarWidth + 12, 12, 260, 50), "");
        GUI.color = old;
        GUI.Label(new Rect(sidebarWidth + 24, 20, 244, 20), "СЕКТОР 7-3  •  ВЕРФЬ", subtitleStyle);
        GUI.Label(new Rect(sidebarWidth + 24, 40, 244, 18), "СЕТКА " + gridSize + " × " + gridSize, smallStyle);
    }

    private void DrawModuleButton(ModuleType type, Rect rect, string label, Color color)
    {
        Color old = GUI.backgroundColor;
        GUI.backgroundColor = (selected == type) ? new Color(0.95f, 0.54f, 0.16f) : color;
        if (GUI.Button(rect, label, buttonStyle)) Select(type);
        GUI.backgroundColor = old;
    }
}
