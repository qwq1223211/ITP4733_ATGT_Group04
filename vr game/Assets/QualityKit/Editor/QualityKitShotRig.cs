#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace QualityKit
{
    // 通用「多机位截图」：不绑定任何具体游戏，任何 Unity 工程都能用。
    //
    // 用法：
    //   - 场景内容静态摆好：直接按 Ctrl+Shift+J
    //   - 内容运行时才生成（程序化地图/随机地牢/塔防）：先进 Play，再按
    //
    // 产物写到 <工程根>/QualityShots/：
    //   latest/            每次覆盖，用来和上一版对比
    //   archive/<时间戳>/   每次留一份，用来找回"改之前"
    //
    // 两个用途分开、不要混：
    //   1~4 号位是独立相机渲染 → 判几何/布局/材质有没有变（可逐像素比）
    //   5_game 是真实 Game 视图  → 判最终画面效果（带游戏相机自己的后处理）
    public static class QualityKitShotRig
    {
        const int W = 1600;
        const int H = 900;

        static string OutRoot
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QualityShots")); }
        }

        [MenuItem("Tools/Quality Kit/Capture 4 Views %#j")]
        public static void Capture()
        {
            if (EditorApplication.isCompiling)
            {
                Debug.LogWarning("[QualityKit] 编辑器正在编译，稍后再试。");
                return;
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string latest = Path.Combine(OutRoot, "latest");
            string archive = Path.Combine(OutRoot, "archive", stamp);
            Directory.CreateDirectory(latest);
            Directory.CreateDirectory(archive);

            int made = 0;
            if (TryGetSceneBounds(out Bounds b))
            {
                var camGo = new GameObject("QK_Cam");
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 55f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 5000f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 1f);

                try
                {
                    Vector3 c = b.center;
                    float size = Mathf.Max(b.size.x, b.size.z, 1f);
                    float h = Mathf.Max(b.size.y, 1f);

                    Shot(cam, c + new Vector3(0f, size * 1.15f + h, -size * 0.75f), c, 52f,
                         Path.Combine(latest, "1_overview.png"), archive);

                    Shot(cam, c + Vector3.up * 1.65f, c + new Vector3(0f, 1.4f, size * 0.5f), 68f,
                         Path.Combine(latest, "2_eye.png"), archive);

                    Shot(cam, c + new Vector3(size * 0.25f, 1.8f, size * 0.25f), c + Vector3.up * 1.0f, 45f,
                         Path.Combine(latest, "3_detail.png"), archive);

                    Shot(cam, c + new Vector3(-size * 0.7f, h * 0.9f, -size * 0.95f),
                         c + Vector3.up * h * 0.35f, 38f,
                         Path.Combine(latest, "4_silhouette.png"), archive);
                    made = 4;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(camGo);
                }
            }
            else
            {
                Debug.LogWarning("[QualityKit] 场景里没有 Renderer，跳过 1~4 号位。" +
                                 "如果内容要运行时才生成，请先进 Play 再按。");
            }

            // 5 号位：真实 Game 视图（带后处理/画面分级），仅在 Play 时可用。
            // ScreenCapture 是帧末写盘，所以这里只发起，落盘由下一次 editor update 完成。
            if (Application.isPlaying)
            {
                string gameShot = Path.Combine(latest, "5_game.png");
                ScreenCapture.CaptureScreenshot(gameShot);
                CopyWhenReady(gameShot, Path.Combine(archive, "5_game.png"));
                Debug.Log("[QualityKit] 5_game.png 已发起（帧末写入）。");
            }
            else
            {
                Debug.Log("[QualityKit] 未在 Play 模式，跳过 5_game（Game 视图只有 Play 时才有意义）。");
            }

            Debug.Log("[QualityKit] 完成，独立相机机位 " + made + " 张。\n  latest:  " + latest +
                      "\n  archive: " + archive);
        }

        // 等 ScreenCapture 把文件写出来，再复制一份进 archive（只挂钩一次）
        static void CopyWhenReady(string src, string dst)
        {
            int guard = 0;
            EditorApplication.CallbackFunction hook = null;
            hook = () =>
            {
                guard++;
                try
                {
                    if (File.Exists(src))
                    {
                        var bytes = File.ReadAllBytes(src);
                        if (bytes.Length > 0)
                        {
                            File.WriteAllBytes(dst, bytes);
                            EditorApplication.update -= hook;
                            return;
                        }
                    }
                }
                catch (Exception) { /* 文件正被写，下帧再试 */ }

                if (guard > 300) EditorApplication.update -= hook;   // 约 5 秒后放弃
            };
            EditorApplication.update += hook;
        }

        static void Shot(Camera cam, Vector3 from, Vector3 lookAt, float fov, string path, string archiveDir)
        {
            cam.transform.position = from;
            cam.fieldOfView = fov;
            Vector3 dir = lookAt - from;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;

                byte[] png = tex.EncodeToPNG();
                File.WriteAllBytes(path, png);
                File.WriteAllBytes(Path.Combine(archiveDir, Path.GetFileName(path)), png);

                var cols = tex.GetPixels32();
                long sum = 0;
                int dark = 0, bright = 0;
                for (int i = 0; i < cols.Length; i++)
                {
                    int l = (cols[i].r * 77 + cols[i].g * 151 + cols[i].b * 28) >> 8;
                    sum += l;
                    if (l < 10) dark++;
                    if (l > 200) bright++;
                }
                float n = cols.Length;
                Debug.Log(string.Format("[QualityKit] {0}  平均亮度 {1:F1}/255  近黑 {2:F1}%  高光 {3:F2}%",
                    Path.GetFileName(path), sum / n, dark * 100f / n, bright * 100f / n));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static bool TryGetSceneBounds(out Bounds bounds)
        {
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            var rs = UnityEngine.Object.FindObjectsOfType<Renderer>();
            if (rs == null || rs.Length == 0) return false;

            bool inited = false;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null) continue;
                if (r is ParticleSystemRenderer) continue;
                if (!inited) { bounds = r.bounds; inited = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return inited && bounds.size.sqrMagnitude > 0.0001f;
        }
    }
}
#endif
