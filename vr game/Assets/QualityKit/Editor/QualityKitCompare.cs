#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace QualityKit
{
    // 自动对比：latest 和上一个 archive 逐张比，输出平均像素差 + 变化像素占比。
    // 全部在编辑器内完成，不依赖 Python / ImageMagick。
    //
    // 判据（默认）：平均差 > 0.5/255 或 变化像素 > 1% 视为「有视觉变化」。
    // 改材质、改导入设置这类"应该零变化"的改动，跑这个就能立刻确认。
    public static class QualityKitCompare
    {
        const float MeanThreshold = 0.5f;     // /255
        const float ChangedThreshold = 1.0f;  // %
        const int Step = 2;                   // 采样步长，2 = 每 4 像素取 1，够用且快

        [MenuItem("Tools/Quality Kit/Compare with previous %#k")]
        public static void CompareWithPrevious()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QualityShots"));
            string latest = Path.Combine(root, "latest");
            string archiveRoot = Path.Combine(root, "archive");

            if (!Directory.Exists(latest))
            {
                Debug.LogWarning("[QualityKit] 还没有 latest，先跑一次 Capture 4 Views。");
                return;
            }
            if (!Directory.Exists(archiveRoot))
            {
                Debug.LogWarning("[QualityKit] 还没有 archive，至少拍两次才有得比。");
                return;
            }

            var dirs = Directory.GetDirectories(archiveRoot);
            if (dirs.Length == 0)
            {
                Debug.LogWarning("[QualityKit] archive 是空的，至少拍两次才有得比。");
                return;
            }
            Array.Sort(dirs, (a, b) => string.CompareOrdinal(b, a));   // 时间戳降序
            string prev = dirs[0];

            Compare(prev, latest);
        }

        public static void Compare(string beforeDir, string afterDir)
        {
            var files = Directory.GetFiles(afterDir, "*.png");
            Array.Sort(files, string.CompareOrdinal);
            if (files.Length == 0)
            {
                Debug.LogWarning("[QualityKit] " + afterDir + " 里没有 png。");
                return;
            }

            int compared = 0, skipped = 0, flagged = 0;
            var lines = new List<string>();
            lines.Add("[QualityKit] 对比 " + Path.GetFileName(beforeDir) + "  vs  latest");

            foreach (var afterPath in files)
            {
                string name = Path.GetFileName(afterPath);
                string beforePath = Path.Combine(beforeDir, name);
                if (!File.Exists(beforePath))
                {
                    lines.Add("  " + name + "  ——  旧版没有这张，跳过");
                    skipped++;
                    continue;
                }

                Color32[] a = LoadPixels(beforePath, out int wa, out int ha);
                Color32[] b = LoadPixels(afterPath, out int wb, out int hb);
                if (a == null || b == null) { lines.Add("  " + name + "  ——  读取失败，跳过"); skipped++; continue; }
                if (wa != wb || ha != hb)
                {
                    lines.Add("  " + name + "  ——  分辨率不同 (" + wa + "x" + ha + " → " + wb + "x" + hb + ")，跳过");
                    skipped++;
                    continue;
                }

                double sum = 0;
                long counted = 0, changed = 0;
                for (int y = 0; y < ha; y += Step)
                {
                    int row = y * wa;
                    for (int x = 0; x < wa; x += Step)
                    {
                        int i = row + x;
                        int la = Luma(a[i]);
                        int lb = Luma(b[i]);
                        int d = Math.Abs(la - lb);
                        sum += d;
                        counted++;
                        if (d > 8) changed++;
                    }
                }

                double mean = sum / counted;
                double pct = counted > 0 ? changed * 100.0 / counted : 0;
                bool flag = mean > MeanThreshold || pct > ChangedThreshold;
                if (flag) flagged++;

                lines.Add(string.Format("  {0,-18} 平均差 {1,5:F2}/255   变化 {2,5:F2}%{3}",
                    name, mean, pct, flag ? "   ← 有变化" : ""));
                compared++;
            }

            lines.Add(flagged == 0
                ? "[QualityKit] 结论：**无显著视觉变化**（" + compared + " 张比完，跳过 " + skipped + "）"
                : "[QualityKit] 结论：**检测到视觉变化**（" + flagged + "/" + compared + " 张超阈值）");

            string report = string.Join("\n", lines);
            if (flagged == 0) Debug.Log(report);
            else Debug.LogWarning(report);
        }

        static Color32[] LoadPixels(string path, out int w, out int h)
        {
            w = h = 0;
            try
            {
                var bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes)) { UnityEngine.Object.DestroyImmediate(tex); return null; }
                w = tex.width; h = tex.height;
                var px = tex.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tex);
                return px;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[QualityKit] 读 " + Path.GetFileName(path) + " 失败: " + ex.Message);
                return null;
            }
        }

        static int Luma(Color32 c)
        {
            return (c.r * 77 + c.g * 151 + c.b * 28) >> 8;
        }
    }
}
#endif
