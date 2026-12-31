using UnityEngine;

public static class PerformanceOverlay
{
    // FPS p50/p1, frame ms, draw calls, triangles, managed heap, memory, quality tier.
    // Toggled from DEV in the HUD; logs a 60s soak sample in Windows player builds.
    public static bool Enabled { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoStart()
    {
        if (Enabled)
        {
            Debug.Log("PerformanceOverlay: enabled, quality tier " + QualitySettings.GetQualityLevel());
        }
    }

    public static void SetEnabled(bool value)
    {
        Enabled = value;
        Debug.Log("PerformanceOverlay: " + (value ? "on" : "off"));
    }

    public static void LogSample(int frame, float fps, int drawCalls, int triangles, long managedHeap, long totalMemory)
    {
        Debug.Log("PerformanceOverlay sample: frame=" + frame
            + " fps=" + fps.ToString("F1")
            + " draw=" + drawCalls
            + " tris=" + triangles
            + " heap=" + managedHeap
            + " mem=" + totalMemory);
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Domino Rush/Create Performance Overlay")]
    public static void CreateOverlay()
    {
        const string overlayPath = "Assets/Editor/PerformanceOverlay.prefab";
        if (!System.IO.File.Exists(overlayPath))
        {
            Debug.LogError("PerformanceOverlay prefab not found at " + overlayPath);
            return;
        }

        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(overlayPath);
        if (prefab == null) { Debug.LogError("Failed to load prefab"); return; }

        var go = UnityEditor.PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        go.name = "PerformanceOverlay";
        go.transform.SetAsLastSibling();

        var txt = go.GetComponentInChildren<UnityEngine.UI.Text>();
        if (txt != null)
        {
            txt.text = "FPS: -- / Draw: -- / Mem: --";
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 14;
            txt.alignment = TextAnchor.UpperLeft;
        }

        Debug.Log("Performance overlay created.");
    }
#endif
}
