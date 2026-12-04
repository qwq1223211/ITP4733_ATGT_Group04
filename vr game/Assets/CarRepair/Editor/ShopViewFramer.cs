#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>把 Scene 视图摆到眼高，避免相机钻进墙里。</summary>
public static class ShopViewFramer
{
    static void SetView(Vector3 eye, Vector3 target, float size)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return;
        sv.pivot = target;
        sv.rotation = Quaternion.LookRotation(target - eye);
        sv.size = size;
        sv.orthographic = false;
        sv.Repaint();
        SceneView.RepaintAll();
    }

    [MenuItem("Tools/CarRepair/View - From Door")]
    public static void FromDoor() => SetView(new Vector3(0f, 1.6f, -7.25f), new Vector3(0f, 1.4f, 0f), 4.5f);

    [MenuItem("Tools/CarRepair/View - From East")]
    public static void FromEast() => SetView(new Vector3(4.2f, 1.6f, 0.2f), new Vector3(0f, 1.1f, 0.6f), 4.0f);

    [MenuItem("Tools/CarRepair/View - Car Bay")]
    public static void CarBay() => SetView(new Vector3(-2.5f, 1.5f, -2.0f), new Vector3(0f, 0.9f, 0.6f), 3.5f);

    [MenuItem("Tools/CarRepair/View - Bench")]
    public static void Bench() => SetView(new Vector3(-3.52f, 1.60f, -.95f), new Vector3(-5.9f, 1.33f, .8f), 2.6f);

    [MenuItem("Tools/CarRepair/View - Engine")]
    public static void Engine() => SetView(new Vector3(3.24f, 1.69f, -1.52f), new Vector3(4.85f, 1.18f, .15f), 2.6f);

    [MenuItem("Tools/CarRepair/View - Desk")]
    public static void Desk() => SetView(new Vector3(-1.91f, 1.63f, -4.27f), new Vector3(-2.85f, 1.43f, -2.88f), 2.0f);

    [MenuItem("Tools/CarRepair/View - Overview")]
    public static void Overview() => SetView(new Vector3(4.5f, 2.2f, -4.0f), new Vector3(0f, 1.2f, 0.5f), 6.0f);
}
#endif
