#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace QualityKit
{
    /// <summary>临时诊断工具：绕着一台车拍一圈 + 若干特写 + 一组灰模，用来找几何/法线缺陷。用完可删。</summary>
    public static class QKCarInspect
    {
        const int W = 1400;
        const int H = 900;
        const string CarPath = "ShopRoot/05_Props/CarBay/Car/ServiceSedan";

        [MenuItem("Tools/Quality Kit/Inspect Car")]
        public static void Capture()
        {
            if (EditorApplication.isCompiling)
            {
                Debug.LogWarning("[QK] 正在编译，稍后再试。");
                return;
            }

            var car = GameObject.Find(CarPath);
            if (car == null)
            {
                Debug.LogError("[QK] 找不到 " + CarPath);
                return;
            }

            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "QualityShots", "car"));
            Directory.CreateDirectory(output);

            var bounds = ComputeBounds(car);
            var hidden = new List<GameObject>();
            var renderers = car.GetComponentsInChildren<Renderer>(false);
            Debug.Log("[QK] renderers=" + renderers.Length + " center=" + bounds.center + " size=" + bounds.size);

            var originalMats = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
                originalMats[i] = renderers[i].sharedMaterials;

            GameObject lightGo = null;
            GameObject fillGo = null;

            var camGo = new GameObject("QK_CarCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 36f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.17f, 0.18f, 0.2f);
            cam.allowHDR = false;
            cam.allowMSAA = true;
            var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpData.renderShadows = true;
            urpData.renderPostProcessing = false;
            urpData.antialiasing = AntialiasingMode.None;

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };

            var clayShader = Shader.Find("Universal Render Pipeline/Lit");
            if (clayShader == null) clayShader = Shader.Find("Standard");
            var clay = new Material(clayShader);
            clay.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f));
            clay.SetFloat("_Smoothness", 0.06f);
            clay.SetFloat("_Glossiness", 0.06f);
            clay.SetFloat("_Metallic", 0f);

            try
            {
                var c = bounds.center;
                var radius = Mathf.Max(bounds.extents.magnitude, 0.5f);
                var dist = radius * 2.35f;
                var fwd = car.transform.forward;
                var right = car.transform.right;
                var up = Vector3.up;

                // 1) 先拍「玩家实际看到的样子」：不隐藏别的物体、不加补光，用场景本身的光照
                Shot(cam, rt, c, dist, 45f, 18f, Path.Combine(output, "z0_scene_front34.png"));
                Shot(cam, rt, c, dist, 90f, 6f, Path.Combine(output, "z1_scene_right.png"));
                ShotAt(cam, rt, c + fwd * 1.5f + up * 1.05f, c + up * 0.6f, 42f, Path.Combine(output, "z2_scene_hood.png"));

                HideCompetingRoots(car, hidden);

                lightGo = new GameObject("QK_CarLight");
                var sun = lightGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.15f;
                sun.color = new Color(1f, 0.98f, 0.94f);
                lightGo.transform.rotation = Quaternion.Euler(38f, 145f, 0f);

                fillGo = new GameObject("QK_CarFill");
                var fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.5f;
                fill.color = new Color(0.74f, 0.82f, 0.94f);
                fillGo.transform.rotation = Quaternion.Euler(20f, -40f, 0f);

                Shot(cam, rt, c, dist, 45f, 18f, Path.Combine(output, "a_front34.png"));
                Shot(cam, rt, c, dist, 135f, 18f, Path.Combine(output, "b_rear34.png"));
                Shot(cam, rt, c, dist, -90f, 6f, Path.Combine(output, "c_left.png"));
                Shot(cam, rt, c, dist, 90f, 6f, Path.Combine(output, "d_right.png"));
                Shot(cam, rt, c, dist, 0f, 8f, Path.Combine(output, "e_front.png"));
                Shot(cam, rt, c, dist, 180f, 8f, Path.Combine(output, "f_rear.png"));
                Shot(cam, rt, c, dist * 0.85f, 25f, 62f, Path.Combine(output, "g_top.png"));

                // 和参考图同款三个机位，便于逐张对照
                Shot(cam, rt, c + up * 0.15f, dist * 0.95f, -38f, 6f, Path.Combine(output, "r1_ref_front34.png"));
                Shot(cam, rt, c + up * 0.1f, dist * 0.95f, 90f, 2f, Path.Combine(output, "r2_ref_side.png"));
                Shot(cam, rt, c + up * 0.15f, dist * 0.95f, 218f, 6f, Path.Combine(output, "r3_ref_rear34.png"));

                var dash = FindT(car, "SedanShell/Cabin/Dashboard");
                var hood = FindT(car, "SedanShell/HoodHinge/HoodPanel");
                var wheel = FindT(car, "WheelSeat_FR/ServiceWheel_FR/Wheel_FR");
                var bench = FindT(car, "SedanShell/Cabin/Rear bench");
                var lining = FindT(car, "SedanShell/Cabin/Cabin lining");

                if (dash != null)
                    ShotAt(cam, rt, dash.position + fwd * 1.9f + up * 0.3f, dash.position, 46f, Path.Combine(output, "m_dash.png"));
                if (bench != null)
                    ShotAt(cam, rt, bench.position + fwd * 1.7f + up * 0.85f, bench.position + up * 0.2f, 52f, Path.Combine(output, "n_cabin.png"));
                if (hood != null)
                    ShotAt(cam, rt, hood.position + fwd * 1.5f + up * 1.0f, hood.position, 40f, Path.Combine(output, "o_hood.png"));
                if (wheel != null)
                    ShotAt(cam, rt, wheel.position + right * 1.5f + up * 0.3f + fwd * 0.7f, wheel.position, 35f, Path.Combine(output, "p_wheel.png"));
                if (lining != null)
                    ShotAt(cam, rt, lining.position + right * 1.6f + up * 0.75f, lining.position + up * 0.1f, 50f, Path.Combine(output, "r_lining.png"));
                ShotAt(cam, rt, c + fwd * 1.8f + up * 0.95f, c + up * 0.55f, 42f, Path.Combine(output, "s_roof.png"));
                ShotAt(cam, rt, c + right * 1.4f - up * 0.5f, c - up * 0.25f, 55f, Path.Combine(output, "t_under.png"));

                var seatC = CenterOf(car, "SedanShell/Cabin/Driver seat");
                var pseatC = CenterOf(car, "SedanShell/Cabin/Passenger seat");
                var swheelC = CenterOf(car, "SedanShell/Cabin/Steering wheel");
                var pedalsC = CenterOf(car, "SedanShell/Cabin/Pedals");
                var dashC = CenterOf(car, "SedanShell/Cabin/Dashboard");

                ShotAt(cam, rt, seatC + right * 1.25f + up * 0.4f + fwd * 0.1f, seatC, 45f, Path.Combine(output, "y_driver_seat.png"));
                ShotAt(cam, rt, seatC + up * 0.5f - fwd * 1.75f, dashC + up * 0.15f, 66f, Path.Combine(output, "z_cockpit.png"));
                ShotAt(cam, rt, seatC + up * 1.15f - fwd * 0.15f, seatC, 55f, Path.Combine(output, "aa_seat_top.png"));
                ShotAt(cam, rt, pseatC + right * 1.25f + up * 0.4f + fwd * 0.1f, pseatC, 45f, Path.Combine(output, "ab_passenger_seat.png"));
                ShotAt(cam, rt, pedalsC + up * 0.45f - fwd * 0.45f, pedalsC, 45f, Path.Combine(output, "ac_pedals.png"));
                ShotAt(cam, rt, swheelC + up * 0.3f - fwd * 0.85f, swheelC, 42f, Path.Combine(output, "ad_wheel.png"));

                var eye = new Vector3(seatC.x, seatC.y + 0.24f, seatC.z - 0.16f);
                ShotAt(cam, rt, eye, new Vector3(seatC.x, seatC.y - 0.05f, seatC.z - 1.0f), 68f, Path.Combine(output, "ae_driver_pov.png"));
                var peye = new Vector3(pseatC.x, pseatC.y + 0.24f, pseatC.z - 0.16f);
                ShotAt(cam, rt, peye, new Vector3(pseatC.x, pseatC.y - 0.05f, pseatC.z - 1.0f), 68f, Path.Combine(output, "af_passenger_pov.png"));

                ShotAt(cam, rt, new Vector3(seatC.x, seatC.y + 0.25f, seatC.z + 0.1f), new Vector3(seatC.x, seatC.y - 0.05f, seatC.z - 1.1f), 80f, Path.Combine(output, "ag_driver_eye.png"));
                ShotAt(cam, rt, new Vector3(0f, 1.34f, c.z + 1.0f), new Vector3(0f, 1.1f, c.z - 1.3f), 78f, Path.Combine(output, "ah_cockpit_wide.png"));

                DumpBounds(car, "SedanShell/Cabin/Driver seat");
                DumpBounds(car, "SedanShell/Cabin/Passenger seat");
                DumpBounds(car, "SedanShell/Cabin/Steering wheel");
                DumpBounds(car, "SedanShell/Cabin/Pedals");
                DumpBounds(car, "SedanShell/Cabin/Dashboard");
                DumpBounds(car, "SedanShell/Cabin/Instruments");
                DumpBounds(car, "SedanShell/Cabin/Centre console");
                DumpBounds(car, "SedanShell/Cabin/Centre stack");
                DumpBounds(car, "SedanShell/Cabin/Rearview mirror");

                var matCount = new Dictionary<string, int>();
                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    foreach (var m in mats)
                    {
                        var n = m == null ? "<NULL>" : m.name;
                        matCount[n] = matCount.TryGetValue(n, out var v) ? v + 1 : 1;
                    }
                }
                foreach (var kv in matCount)
                    Debug.Log("[QK] MAT " + kv.Key + " x" + kv.Value);

                DumpBounds(car, "WheelSeat_FL/ServiceWheel_FL/Wheel_FL");
                DumpBounds(car, "WheelSeat_FR/ServiceWheel_FR/Wheel_FR");
                DumpBounds(car, "WheelSeat_RL/ServiceWheel_RL/Wheel_RL");
                DumpBounds(car, "WheelSeat_RR/ServiceWheel_RR/Wheel_RR");
                DumpBounds(car, "SedanShell/SedanShell");
                DumpBounds(car, "SedanShell");

                for (int i = 0; i < renderers.Length; i++)
                {
                    var count = Mathf.Max(1, renderers[i].sharedMaterials.Length);
                    var array = new Material[count];
                    for (int j = 0; j < count; j++) array[j] = clay;
                    renderers[i].sharedMaterials = array;
                }

                Shot(cam, rt, c, dist, 45f, 18f, Path.Combine(output, "u_clay_front34.png"));
                Shot(cam, rt, c, dist, 150f, 12f, Path.Combine(output, "v_clay_rear34.png"));
                Shot(cam, rt, c, dist * 0.8f, 20f, 60f, Path.Combine(output, "w_clay_top.png"));
                Shot(cam, rt, c, dist * 0.55f, 55f, 10f, Path.Combine(output, "x_clay_nose.png"));
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].sharedMaterials = originalMats[i];
                for (int i = 0; i < hidden.Count; i++)
                    if (hidden[i] != null) hidden[i].SetActive(true);

                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(clay);
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(lightGo);
                UnityEngine.Object.DestroyImmediate(fillGo);
            }

            Debug.Log("[QK] 车体检查图已写到 " + output);
        }

        static Transform FindT(GameObject root, string path)
        {
            var t = root.transform.Find(path);
            if (t == null) Debug.LogWarning("[QK] 找不到子物体 " + path);
            return t;
        }

        static Vector3 CenterOf(GameObject root, string path)
        {
            var t = root.transform.Find(path);
            if (t == null)
            {
                Debug.LogWarning("[QK] 找不到子物体 " + path);
                return root.transform.position;
            }
            var r = t.GetComponent<Renderer>();
            return r != null ? r.bounds.center : t.position;
        }

        static void DumpBounds(GameObject root, string path)
        {
            var t = root.transform.Find(path);
            if (t == null)
            {
                Debug.LogWarning("[QK] 找不到子物体 " + path);
                return;
            }
            var r = t.GetComponent<Renderer>();
            if (r == null)
            {
                Debug.Log("[QK] " + path + " 没有 Renderer");
                return;
            }
            var b = r.bounds;
            Debug.Log("[QK] " + path + " center=" + b.center.ToString("F3") + " size=" + b.size.ToString("F3"));
        }

        static void Shot(Camera cam, RenderTexture rt, Vector3 center, float dist, float yaw, float pitch, string path)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var pos = center + rot * (Vector3.back * dist);
            ShotAt(cam, rt, pos, center, cam.fieldOfView, path);
        }

        static void ShotAt(Camera cam, RenderTexture rt, Vector3 eye, Vector3 look, float fov, string path)
        {
            cam.fieldOfView = fov;
            cam.transform.position = eye;
            cam.transform.LookAt(look);
            cam.targetTexture = rt;
            cam.Render();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;

            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void HideCompetingRoots(GameObject car, List<GameObject> hidden)
        {
            var scene = car.scene;
            var kept = new HashSet<int>();
            for (var t = car.transform; t != null; t = t.parent) kept.Add(t.gameObject.GetInstanceID());

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.activeSelf) continue;
                if (kept.Contains(root.GetInstanceID())) continue;
                hidden.Add(root);
                root.SetActive(false);
            }
        }

        static Bounds ComputeBounds(GameObject root)
        {
            var has = false;
            var bounds = new Bounds(root.transform.position, Vector3.one * 0.5f);
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null) continue;
                if (has) bounds.Encapsulate(r.bounds);
                else { bounds = r.bounds; has = true; }
            }
            return bounds;
        }
    }
}
#endif
