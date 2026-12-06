using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace CarRepair.Editor
{
    /// <summary>
    /// Generates cinema-grade OpeningCG.mp4 and Tutorial_AirFilter.mp4 directly from the latest VR game.unity scene
    /// via high-MSAA URP offscreen rendering + FFmpeg filmic grading & cross-dissolve mastering.
    /// Also provides automated UI visual verification captures.
    /// </summary>
    public static class WorkshopCinematicStudio
    {
        const string WorkshopScenePath = "Assets/Scenes/VR game.unity";
        const string MainMenuScenePath = "Assets/Scenes/Main Menu.unity";
        const string VideoOutputDir = "Assets/CarRepair/Resources/Video";
        const string TempRenderRoot = "Temp/CinematicCapture";

        [MenuItem("Tools/Workshop/1. Regenerate Both Cinematic Videos (OpeningCG + Tutorial)")]
        public static void RegenerateBothVideos()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[WorkshopCinematicStudio] Exit Play Mode before regenerating videos.");
                return;
            }
            string prevScene = EditorSceneManager.GetActiveScene().path;
            try
            {
                RecordOpeningCGInternal();
                RecordAirFilterTutorialInternal();
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
                Debug.Log("[WorkshopCinematicStudio] Both OpeningCG.mp4 and Tutorial_AirFilter.mp4 regenerated successfully!");
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                    EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }
        }

        [MenuItem("Tools/Workshop/2. Regenerate OpeningCG.mp4 Only")]
        public static void RegenerateOpeningCG()
        {
            string prevScene = EditorSceneManager.GetActiveScene().path;
            try
            {
                RecordOpeningCGInternal();
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                    EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }
        }

        [MenuItem("Tools/Workshop/3. Regenerate Tutorial_AirFilter.mp4 Only")]
        public static void RegenerateTutorial()
        {
            string prevScene = EditorSceneManager.GetActiveScene().path;
            try
            {
                RecordAirFilterTutorialInternal();
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                    EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }
        }

        static string FindFfmpeg()
        {
            string[] candidates =
            {
                @"C:\Users\Leo\AppData\Local\Programs\ffmpeg\ffmpeg-9.0.2-essentials_build\bin\ffmpeg.exe",
                "ffmpeg.exe",
                "ffmpeg"
            };
            foreach (var c in candidates)
            {
                if (Path.IsPathRooted(c) && File.Exists(c)) return c;
            }
            return "ffmpeg";
        }

        static void RunFfmpeg(string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = FindFfmpeg(),
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            string err = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            if (proc.ExitCode != 0)
                throw new Exception($"FFmpeg failed (exit {proc.ExitCode}): {err}");
        }

        static Camera CreateStudioCamera(out RenderTexture rt, int width, int height)
        {
            var go = new GameObject("__CinematicStudioCamera");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 120f;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            var urp = cam.GetUniversalAdditionalCameraData();
            urp.allowXRRendering = false;
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            urp.antialiasingQuality = AntialiasingQuality.High;

            rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear
            };
            rt.Create();
            cam.targetTexture = rt;
            return cam;
        }

        static GameObject CreateStudioLights(AshfordServiceCar car)
        {
            var rig = new GameObject("__CinematicStudioLights");
            rig.hideFlags = HideFlags.HideAndDontSave;

            // Warm automotive key rim light (echoes Amber UI accent)
            var keyGo = new GameObject("WarmKeyRim");
            keyGo.transform.SetParent(rig.transform, false);
            keyGo.transform.position = car.Point(new Vector3(2.8f, 2.7f, 3.6f));
            keyGo.transform.LookAt(car.Point(new Vector3(0f, 0.72f, 0.2f)));
            var key = keyGo.AddComponent<Light>();
            key.type = LightType.Spot;
            key.color = new Color(1.00f, 0.87f, 0.70f);
            key.intensity = 18f;
            key.range = 14f;
            key.spotAngle = 58f;
            key.innerSpotAngle = 28f;
            key.shadows = LightShadows.Soft;

            // Cool architectural teal fill light (echoes Spatial Glass UI cool sheen)
            var fillGo = new GameObject("CoolTealFill");
            fillGo.transform.SetParent(rig.transform, false);
            fillGo.transform.position = car.Point(new Vector3(-3.2f, 2.2f, -2.4f));
            fillGo.transform.LookAt(car.Point(new Vector3(0f, 0.75f, 0.2f)));
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Spot;
            fill.color = new Color(0.68f, 0.88f, 0.96f);
            fill.intensity = 11f;
            fill.range = 14f;
            fill.spotAngle = 68f;
            fill.shadows = LightShadows.None;

            // Dedicated engine bay inspection fill light
            var bayGo = new GameObject("EngineBayAccent");
            bayGo.transform.SetParent(rig.transform, false);
            bayGo.transform.position = car.Point(new Vector3(-0.25f, 1.58f, 1.48f));
            var bay = bayGo.AddComponent<Light>();
            bay.type = LightType.Point;
            bay.color = new Color(1.00f, 0.94f, 0.84f);
            bay.intensity = 2.6f;
            bay.range = 2.8f;

            // Subtle warm headlight lens glow (no overexposure on chrome grille)
            foreach (float x in new[] { -0.52f, 0.52f })
            {
                var hlGo = new GameObject("HeadlightGlow");
                hlGo.transform.SetParent(rig.transform, false);
                hlGo.transform.position = car.Point(new Vector3(x, 0.67f, 2.22f));
                var hl = hlGo.AddComponent<Light>();
                hl.type = LightType.Point;
                hl.color = new Color(1.00f, 0.86f, 0.62f);
                hl.intensity = 0.42f;
                hl.range = 1.6f;
            }

            return rig;
        }

        static void SaveFrame(Camera cam, RenderTexture rt, Texture2D tex, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply(false, false);
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
        }

        static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float SmootherStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        static void PrepareWorkshopScene(out AshfordServiceCar car, out Transform cart, out GameObject shell)
        {
            EditorSceneManager.OpenScene(WorkshopScenePath, OpenSceneMode.Single);
            shell = GameObject.Find("ShopRoot");
            if (!shell) throw new Exception("Could not find ShopRoot in VR game.unity.");

            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root == shell || root.name == "ShopGrade" || root.name == "ShopReflection") continue;
                root.SetActive(false);
            }

            car = shell.GetComponentInChildren<AshfordServiceCar>(true);
            if (!car) throw new Exception("Could not find AshfordServiceCar in VR game.unity.");
            car.Bind(null);
            car.FitBonnetLip();
            if (car.HasPart("HoodRelease")) car.Visible("HoodRelease", false);

            // Hide legacy sedan / clutter if present
            var legacyVehicle = shell.GetComponentInChildren<ServiceVehicle>(true);
            if (legacyVehicle && !legacyVehicle.transform.IsChildOf(car.transform))
                legacyVehicle.gameObject.SetActive(false);

            var bay = shell.transform.Find("05_Props/CarBay");
            cart = bay ? bay.Find("Repair parts cart") : null;
            if (bay)
            {
                var lift = bay.Find("VehicleLift");
                if (lift)
                {
                    foreach (var r in lift.GetComponentsInChildren<Renderer>(true))
                        if (!HydraulicLiftController.IsWheelTrack(r.name)) r.enabled = false;
                }
            }
        }

        static void RecordOpeningCGInternal()
        {
            const int W = 1280;
            const int H = 720;
            const int FPS = 30;

            string dir = Path.Combine(TempRenderRoot, "OpeningCG");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            PrepareWorkshopScene(out var car, out var cart, out _);
            // Keep foreground 100% unobstructed for hero shots
            if (cart) cart.gameObject.SetActive(false);

            var cam = CreateStudioCamera(out var rt, W, H);
            var lights = CreateStudioLights(car);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            try
            {
                // Shot definitions: 4 cohesive cinema shots, each exported to its own clip for smooth FFmpeg xfade transitions!
                int[] shotFrames = { 126, 126, 114, 114 }; // 4.2s, 4.2s, 3.8s, 3.8s (overlap 0.5s x3 => ~14.5s total)

                // SHOT 0: Low-angle 3/4 Hero Front Orbit across unobstructed pristine Ashford64 in Bay 01
                string s0Dir = Path.Combine(dir, "s0");
                Directory.CreateDirectory(s0Dir);
                car.SetHood(0f);
                car.SetStay(0f);
                car.SetDoor("DoorFL", 0f);
                car.SetDoor("DoorFR", 0f);
                for (int f = 0; f < shotFrames[0]; f++)
                {
                    float u = SmootherStep01(f / (float)(shotFrames[0] - 1));
                    float ang = Mathf.Lerp(34f, -24f, u) * Mathf.Deg2Rad;
                    float rad = Mathf.Lerp(4.05f, 3.65f, u);
                    Vector3 localPos = new Vector3(Mathf.Sin(ang) * rad, Mathf.Lerp(1.16f, 0.96f, u), Mathf.Cos(ang) * rad + 0.35f);
                    Vector3 localLook = new Vector3(Mathf.Lerp(-0.08f, 0.06f, u), 0.74f, Mathf.Lerp(0.45f, 0.85f, u));
                    cam.fieldOfView = Mathf.Lerp(34f, 38f, u);
                    cam.transform.position = car.Point(localPos);
                    cam.transform.LookAt(car.Point(localLook), Vector3.up);
                    SaveFrame(cam, rt, tex, Path.Combine(s0Dir, $"f_{f:D4}.png"));
                }

                // SHOT 1: Smooth Hood-Opening Reveal + Intimate Push-In to Detailed Engine Bay
                string s1Dir = Path.Combine(dir, "s1");
                Directory.CreateDirectory(s1Dir);
                for (int f = 0; f < shotFrames[1]; f++)
                {
                    float t = f / (float)(shotFrames[1] - 1);
                    float hoodU = SmootherStep01(Mathf.InverseLerp(0.06f, 0.52f, t));
                    car.SetHood(hoodU * 62f);
                    car.SetStay(SmootherStep01(Mathf.InverseLerp(0.20f, 0.55f, t)));

                    float camU = SmootherStep01(t);
                    Vector3 localPos = Vector3.Lerp(new Vector3(-1.35f, 1.48f, 2.75f), new Vector3(-0.62f, 1.42f, 2.02f), camU);
                    Vector3 localLook = Vector3.Lerp(new Vector3(-0.08f, 0.80f, 1.48f), new Vector3(-0.18f, 0.74f, 1.42f), camU);
                    cam.fieldOfView = Mathf.Lerp(36f, 40f, camU);
                    cam.transform.position = car.Point(localPos);
                    cam.transform.LookAt(car.Point(localLook), Vector3.up);
                    SaveFrame(cam, rt, tex, Path.Combine(s1Dir, $"f_{f:D4}.png"));
                }

                // SHOT 2: Inward-facing Flank & Workshop Tool Wall Glide (zero empty exterior skybox!)
                string s2Dir = Path.Combine(dir, "s2");
                Directory.CreateDirectory(s2Dir);
                car.SetHood(0f);
                car.SetStay(0f);
                car.SetDoor("DoorFR", 0.55f);
                for (int f = 0; f < shotFrames[2]; f++)
                {
                    float u = SmootherStep01(f / (float)(shotFrames[2] - 1));
                    // Glide along the right side looking INWARD toward the car cabin, tool wall & bay signage
                    Vector3 localPos = Vector3.Lerp(new Vector3(2.95f, 1.38f, 1.85f), new Vector3(2.65f, 1.24f, -1.55f), u);
                    Vector3 localLook = Vector3.Lerp(new Vector3(-0.35f, 0.86f, 0.35f), new Vector3(-0.45f, 0.88f, -0.35f), u);
                    cam.fieldOfView = 38f;
                    cam.transform.position = car.Point(localPos);
                    cam.transform.LookAt(car.Point(localLook), Vector3.up);
                    SaveFrame(cam, rt, tex, Path.Combine(s2Dir, $"f_{f:D4}.png"));
                }
                car.SetDoor("DoorFR", 0f);

                // SHOT 3: Wide Dramatic Hero Establishing Bay 01 Pull-Back (clean unobstructed silhouette)
                string s3Dir = Path.Combine(dir, "s3");
                Directory.CreateDirectory(s3Dir);
                for (int f = 0; f < shotFrames[3]; f++)
                {
                    float u = SmootherStep01(f / (float)(shotFrames[3] - 1));
                    Vector3 localPos = Vector3.Lerp(new Vector3(-0.40f, 1.06f, 3.45f), new Vector3(1.55f, 1.46f, 4.85f), u);
                    Vector3 localLook = Vector3.Lerp(new Vector3(0f, 0.76f, 0.85f), new Vector3(-0.15f, 0.86f, 0.15f), u);
                    cam.fieldOfView = Mathf.Lerp(34f, 38f, u);
                    cam.transform.position = car.Point(localPos);
                    cam.transform.LookAt(car.Point(localLook), Vector3.up);
                    SaveFrame(cam, rt, tex, Path.Combine(s3Dir, $"f_{f:D4}.png"));
                }

                // Encode each shot to intermediate lossless-ish mp4 and combine with FFmpeg xfade + filmic grading
                for (int s = 0; s < 4; s++)
                {
                    string inPattern = Path.Combine(dir, $"s{s}", "f_%04d.png").Replace('\\', '/');
                    string shotMp4 = Path.Combine(dir, $"shot{s}.mp4").Replace('\\', '/');
                    RunFfmpeg($"-y -framerate {FPS} -i \"{inPattern}\" -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p \"{shotMp4}\"");
                }

                string outPath = Path.Combine(VideoOutputDir, "OpeningCG.mp4").Replace('\\', '/');
                string s0 = Path.Combine(dir, "shot0.mp4").Replace('\\', '/');
                string s1 = Path.Combine(dir, "shot1.mp4").Replace('\\', '/');
                string s2 = Path.Combine(dir, "shot2.mp4").Replace('\\', '/');
                string s3 = Path.Combine(dir, "shot3.mp4").Replace('\\', '/');

                // Durations: 4.2, 4.2, 3.8, 3.8 with 0.5s smooth cross-dissolves -> offsets: 3.7, 7.4, 10.7 -> total 14.5s (bright from frame 0!)
                string filter =
                    "[0:v][1:v]xfade=transition=fade:duration=0.50:offset=3.70[v01];" +
                    "[v01][2:v]xfade=transition=fade:duration=0.50:offset=7.40[v012];" +
                    "[v012][3:v]xfade=transition=fade:duration=0.50:offset=10.70," +
                    "eq=contrast=1.06:saturation=1.10:brightness=0.015," +
                    "colorbalance=rs=0.022:gs=0.005:bs=-0.018:rm=0.012:bm=-0.010," +
                    "vignette=angle=PI/6.5[vout]";

                RunFfmpeg($"-y -i \"{s0}\" -i \"{s1}\" -i \"{s2}\" -i \"{s3}\" -filter_complex \"{filter}\" -map \"[vout]\" -c:v libx264 -profile:v high -level 4.1 -preset slow -crf 17 -pix_fmt yuv420p -movflags +faststart \"{outPath}\"");
                Debug.Log($"[WorkshopCinematicStudio] Wrote cinema-grade OpeningCG.mp4 -> {outPath}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(lights);
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(cam.gameObject);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static void RecordAirFilterTutorialInternal()
        {
            const int W = 1280;
            const int H = 720;
            const int FPS = 30;
            const float Duration = 19.5f;
            int totalFrames = Mathf.RoundToInt(Duration * FPS);

            string dir = Path.Combine(TempRenderRoot, "TutorialAirFilter");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            PrepareWorkshopScene(out var car, out var cart, out _);
            car.SetHood(62f);
            car.SetStay(1f);

            // Park cart right next to the left front fender so BOTH airbox and cart trays are cleanly visible
            Vector3 bayOrigin = new Vector3(car.Frame.position.x, 0f, car.Frame.position.z);
            if (cart)
            {
                cart.gameObject.SetActive(true);
                cart.SetPositionAndRotation(bayOrigin + new Vector3(-1.80f, 0f, -1.08f), Quaternion.Euler(0f, 90f, 0f));
            }

            // Build temporary animated old/new filters matching FirstSedanJob exact world coordinates
            var propsRoot = new GameObject("__TutorialTempProps");
            propsRoot.hideFlags = HideFlags.HideAndDontSave;

            var origFilter = car.Part("AirFilter");
            Vector3 seatPos = origFilter.GetComponent<Renderer>().bounds.center;
            Quaternion seatRot = car.Frame.rotation;
            car.Visible("AirFilter", false);

            Vector3 cartTop = cart ? cart.position + Vector3.up * 0.90f : car.Point(new Vector3(-1.35f, 0.90f, 1.35f));
            Vector3 usedTrayPos = cart ? cart.TransformPoint(new Vector3(-0.16f, 0.91f, 0.08f)) : cartTop + Vector3.back * 0.16f;
            Vector3 newTrayPos = cart ? cart.TransformPoint(new Vector3(-0.16f, 0.91f, 0.36f)) : cartTop + Vector3.forward * 0.16f;

            var oldHolder = new GameObject("OldFilterHolder").transform;
            oldHolder.SetParent(propsRoot.transform, false);
            oldHolder.SetPositionAndRotation(seatPos, seatRot);
            var oldFilterMesh = car.CopyVisual("AirFilter", oldHolder);
            var grime = new MaterialPropertyBlock();
            grime.SetColor("_BaseColor", new Color(0.50f, 0.39f, 0.29f));
            foreach (var r in oldHolder.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(grime);

            var newHolder = new GameObject("NewFilterHolder").transform;
            newHolder.SetParent(propsRoot.transform, false);
            newHolder.SetPositionAndRotation(seatPos, seatRot);
            car.CopyVisual("AirFilter", newHolder);
            newHolder.SetPositionAndRotation(newTrayPos + Vector3.up * 0.03f, seatRot);

            var oldFilterGo = oldHolder.gameObject;
            var newFilterGo = newHolder.gameObject;

            // Subtle highlight rings on cart slots
            var usedSlotPad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            usedSlotPad.transform.SetParent(propsRoot.transform, false);
            usedSlotPad.transform.SetPositionAndRotation(usedTrayPos - Vector3.up * 0.015f, cart ? cart.rotation : seatRot);
            usedSlotPad.transform.localScale = new Vector3(0.25f, 0.008f, 0.18f);
            usedSlotPad.GetComponent<Renderer>().sharedMaterial = WorkshopProps.Finish(new Color32(180, 96, 52, 255));

            var newSlotPad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            newSlotPad.transform.SetParent(propsRoot.transform, false);
            newSlotPad.transform.SetPositionAndRotation(newTrayPos - Vector3.up * 0.015f, cart ? cart.rotation : seatRot);
            newSlotPad.transform.localScale = new Vector3(0.25f, 0.008f, 0.18f);
            newSlotPad.GetComponent<Renderer>().sharedMaterial = WorkshopProps.Finish(new Color32(58, 178, 158, 255));

            var cam = CreateStudioCamera(out var rt, W, H);
            var lights = CreateStudioLights(car);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

            try
            {
                // Synchronized precisely with Tutorial_AirFilter.cues.json:
                // 0.83s: Release both airbox clips
                // 4.70s: Lift the old filter out and set it on the USED tray
                // 9.90s: Take the new filter from the cart
                // 12.57s: Lower it into the box from above
                // 15.77s: Trigger the lid to close it
                // 17.70s: Air filter replaced
                for (int f = 0; f < totalFrames; f++)
                {
                    float t = f / (float)FPS;

                    // Clips animation (unclip 1.0->2.2s, re-latch 16.9->17.6s)
                    float clipOpen = SmootherStep01(Mathf.InverseLerp(1.00f, 1.95f, t))
                                   - SmootherStep01(Mathf.InverseLerp(16.95f, 17.65f, t));
                    float clipLeft = SmootherStep01(Mathf.InverseLerp(1.00f, 1.65f, t))
                                   - SmootherStep01(Mathf.InverseLerp(16.95f, 17.60f, t));
                    float clipRight = SmootherStep01(Mathf.InverseLerp(1.65f, 2.35f, t))
                                    - SmootherStep01(Mathf.InverseLerp(17.00f, 17.65f, t));
                    car.Pose("AirboxClipLeft", new Vector3(-.324f, .700f, 1.398f), Vector3.right, clipLeft * 65f, Vector3.zero);
                    car.Pose("AirboxClipRight", new Vector3(-.516f, .700f, 1.398f), Vector3.right, clipRight * 65f, Vector3.zero);

                    // Airbox lid animation (swing open 2.55->3.85s, close 15.85->16.95s)
                    float lidOpen = SmootherStep01(Mathf.InverseLerp(2.55f, 3.85f, t))
                                  - SmootherStep01(Mathf.InverseLerp(15.85f, 16.95f, t));
                    car.Pose("AirboxLid", new Vector3(-.420f, .716f, 1.189f), Vector3.right, -105f * lidOpen, Vector3.zero);

                    // Old filter motion: 4.85->6.2s lift straight up, 6.2->9.1s arc to USED tray on cart
                    if (t < 4.85f)
                    {
                        oldFilterGo.transform.position = seatPos;
                    }
                    else if (t < 6.20f)
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(4.85f, 6.20f, t));
                        oldFilterGo.transform.position = seatPos + Vector3.up * (0.28f * u);
                    }
                    else if (t < 9.20f)
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(6.20f, 9.20f, t));
                        Vector3 p0 = seatPos + Vector3.up * 0.28f;
                        Vector3 p1 = usedTrayPos + Vector3.up * 0.03f;
                        Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * 0.22f;
                        oldFilterGo.transform.position = QuadraticBezier(p0, mid, p1, u);
                    }
                    else
                    {
                        oldFilterGo.transform.position = usedTrayPos + Vector3.up * 0.03f;
                    }

                    // New filter motion: 9.95->12.45s lift from cart & arc over airbox, 12.60->14.95s descend into airbox seat
                    Vector3 hoverSeat = seatPos + Vector3.up * 0.26f;
                    if (t < 9.95f)
                    {
                        newFilterGo.transform.position = newTrayPos + Vector3.up * 0.03f;
                    }
                    else if (t < 12.45f)
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(9.95f, 12.45f, t));
                        Vector3 p0 = newTrayPos + Vector3.up * 0.03f;
                        Vector3 mid = (p0 + hoverSeat) * 0.5f + Vector3.up * 0.24f;
                        newFilterGo.transform.position = QuadraticBezier(p0, mid, hoverSeat, u);
                    }
                    else if (t < 14.95f)
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(12.60f, 14.95f, t));
                        newFilterGo.transform.position = Vector3.Lerp(hoverSeat, seatPos, u);
                    }
                    else
                    {
                        newFilterGo.transform.position = seatPos;
                    }

                    // Gentle smart camera choreography following the action cleanly
                    Vector3 baseCamLocal = new Vector3(-0.74f, 1.56f, 2.28f);
                    Vector3 closeAirboxCam = new Vector3(-0.62f, 1.38f, 1.96f);
                    Vector3 wideCartCam = new Vector3(-1.12f, 1.66f, 2.52f);

                    Vector3 camLocal;
                    Vector3 lookTarget;
                    if (t < 4.4f)
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(0.4f, 3.8f, t));
                        camLocal = Vector3.Lerp(baseCamLocal, closeAirboxCam, u);
                        lookTarget = car.Point(new Vector3(-0.40f, 0.72f, 1.36f));
                    }
                    else if (t < 12.5f)
                    {
                        float uIn = SmootherStep01(Mathf.InverseLerp(4.4f, 5.8f, t));
                        float uOut = SmootherStep01(Mathf.InverseLerp(11.4f, 12.5f, t));
                        camLocal = Vector3.Lerp(closeAirboxCam, wideCartCam, uIn * (1f - uOut * 0.55f));
                        Vector3 midWorld = Vector3.Lerp(seatPos, (usedTrayPos + newTrayPos) * 0.5f, 0.36f * uIn * (1f - uOut * 0.6f));
                        lookTarget = midWorld;
                    }
                    else
                    {
                        float u = SmootherStep01(Mathf.InverseLerp(12.5f, 17.8f, t));
                        camLocal = Vector3.Lerp(Vector3.Lerp(closeAirboxCam, wideCartCam, 0.45f), baseCamLocal, u);
                        lookTarget = Vector3.Lerp(seatPos, car.Point(new Vector3(-0.34f, 0.75f, 1.40f)), u);
                    }

                    cam.fieldOfView = 42f;
                    cam.transform.position = car.Point(camLocal);
                    cam.transform.LookAt(lookTarget, Vector3.up);
                    SaveFrame(cam, rt, tex, Path.Combine(dir, $"f_{f:D4}.png"));
                }

                string inPattern = Path.Combine(dir, "f_%04d.png").Replace('\\', '/');
                string outPath = Path.Combine(VideoOutputDir, "Tutorial_AirFilter.mp4").Replace('\\', '/');
                string vf = "eq=contrast=1.05:saturation=1.08:brightness=0.015,colorbalance=rs=0.015:bs=-0.010,vignette=angle=PI/7.0";
                RunFfmpeg($"-y -framerate {FPS} -i \"{inPattern}\" -vf \"{vf}\" -c:v libx264 -profile:v high -level 4.1 -preset slow -crf 18 -pix_fmt yuv420p -movflags +faststart \"{outPath}\"");
                Debug.Log($"[WorkshopCinematicStudio] Wrote synced Tutorial_AirFilter.mp4 -> {outPath}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(propsRoot);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(lights);
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(cam.gameObject);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static Vector3 QuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float it = 1f - t;
            return it * it * a + 2f * it * t * b + t * t * c;
        }
    }
}
