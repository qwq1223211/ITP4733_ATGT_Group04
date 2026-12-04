#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Dumps every transform + renderer bounds of ShopShell.prefab to Logs/ShopDump/arch_dump.txt.</summary>
public static class ShopArchDumper
{
    const string PrefabPath = "Assets/CarRepair/Prefabs/Shop/ShopShell.prefab";

    [MenuItem("Tools/CarRepair/Dump Architecture")]
    public static void Dump()
    {
        var stage = PrefabStageUtility.OpenPrefab(PrefabPath);
        if (stage == null) { Debug.LogError("[Dump] cannot open prefab"); return; }
        var root = stage.prefabContentsRoot.transform;

        var sb = new StringBuilder();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root) continue;
            var r = t.GetComponent<Renderer>();
            string bounds = r != null
                ? string.Format("c=({0:F2},{1:F2},{2:F2}) s=({3:F2},{4:F2},{5:F2})",
                    r.bounds.center.x, r.bounds.center.y, r.bounds.center.z,
                    r.bounds.size.x, r.bounds.size.y, r.bounds.size.z)
                : "-";
            string mat = r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "-";
            sb.AppendLine(string.Format("{0}\tpos=({1:F2},{2:F2},{3:F2})\trot=({4:F1},{5:F1},{6:F1})\tscale=({7:F2},{8:F2},{9:F2})\t{10}\tmat={11}",
                PathOf(root, t),
                t.localPosition.x, t.localPosition.y, t.localPosition.z,
                t.localEulerAngles.x, t.localEulerAngles.y, t.localEulerAngles.z,
                t.localScale.x, t.localScale.y, t.localScale.z,
                bounds, mat));
        }

        string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/ShopDump");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "arch_dump.txt"), sb.ToString());
        Debug.Log("[Dump] wrote arch_dump.txt lines=" + sb.Length);
    }

    static string PathOf(Transform root, Transform t)
    {
        var parts = new System.Collections.Generic.List<string>();
        var cur = t;
        while (cur != null && cur != root) { parts.Insert(0, cur.name); cur = cur.parent; }
        return string.Join("/", parts);
    }
}
#endif
