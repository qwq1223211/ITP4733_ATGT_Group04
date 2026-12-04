#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>编辑模式下用带 URP 数据的临时相机出评审图。</summary>
public static class ShopPreviewRenderer
{
    struct Shot
    {
        public string name;
        public Vector3 eye;
        public Vector3 target;
        public Shot(string n, Vector3 e, Vector3 t) { name = n; eye = e; target = t; }
    }

    static readonly Shot[] Shots =
    {
        new Shot("door",     new Vector3(0f, 1.65f, -7.25f),   new Vector3(0f, 1.4f, 0f)),
        new Shot("overview", new Vector3(4.5f, 2.2f, -4.0f),  new Vector3(0f, 1.2f, 0.5f)),
        new Shot("bay",      new Vector3(-2.5f, 1.5f, -2.0f), new Vector3(0f, 0.9f, 0.6f)),
        new Shot("hood",     new Vector3(0f, 1.62f, -2.20f), new Vector3(0f, .92f, -.70f)),
        new Shot("bench",    new Vector3(-3.52f, 1.60f, -.95f),  new Vector3(-5.9f, 1.33f, .8f)),
        new Shot("tool-room",new Vector3(-4.58f, 1.62f, 3.71f),  new Vector3(-6.30f, 1.24f, 1.85f)),
        new Shot("stock",    new Vector3(-6.10f, 1.52f, 3.38f),  new Vector3(-6.65f, .95f, 2.55f)),
        new Shot("engine",   new Vector3(3.24f, 1.69f, -1.52f),  new Vector3(4.85f, 1.18f, .15f)),
        new Shot("engine-mount",new Vector3(5.33f,1.33f,-.88f),new Vector3(4.99f,1.03f,.15f)),
        new Shot("desk",     new Vector3(-1.91f, 1.63f, -4.27f), new Vector3(-2.85f, 1.43f, -2.88f)),
    };

    public static void RenderWorkshop()
    {
        EditorSceneManager.OpenScene(ModernWorkshop.ScenePath);
        RenderAll();
    }

    [MenuItem("Tools/CarRepair/Render Preview Shots")]
    public static void RenderAll()
    {
        string dir = System.Environment.GetEnvironmentVariable("WORKSHOP_PREVIEW_DIR") ??
            Path.Combine(Directory.GetCurrentDirectory(), "Logs/ShopPreviewShots");
        Directory.CreateDirectory(dir);

        var camGo = new GameObject("__PreviewCam");
        var cam = camGo.AddComponent<Camera>();
        camGo.AddComponent<UniversalAdditionalCameraData>();
        cam.fieldOfView = 65f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 60f;
        cam.clearFlags = CameraClearFlags.Skybox;

        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        cam.targetTexture = rt;

        foreach (var s in Shots)
        {
            camGo.transform.position = s.eye;
            camGo.transform.rotation = Quaternion.LookRotation(s.target - s.eye);
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, "preview_" + s.name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Preview] wrote preview_" + s.name + ".png");
        }

        cam.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo);
        Debug.Log("[Preview] done -> " + dir);
    }
}
#endif
