#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Management;

namespace CarRepair.Editor
{
    // Records the scripted air filter replacement as image frames (ffmpeg joins them into the in-game guide video)
    // and verifies that the guide page plays that video. Run with -executeMethod ...Run or ...VerifyGuide.
    [InitializeOnLoad]
    public static class WorkshopTutorialCapture
    {
        const string Key = "CarRepair.TutorialCapture";
        const int Fps = 30;
        static double deadline;
        static bool driving;
        static int errors;

        [Serializable] sealed class Cue { public float t; public string en, zh; }
        [Serializable] sealed class CueFile { public List<Cue> cues = new List<Cue>(); }

        static string Output => Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE") ?? Path.GetFullPath("Temp/TutorialCapture");

        static WorkshopTutorialCapture() { EditorApplication.update += Tick; }

        public static void Run() { Begin("record"); }
        public static void VerifyGuide() { Begin("verify"); }

        static void Begin(string mode)
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            if (XRGeneralSettings.Instance) XRGeneralSettings.Instance.InitManagerOnStart = false;
            Application.runInBackground = true;
            SessionState.SetString(Key, mode);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            string mode = SessionState.GetString(Key, "");
            if (mode == "" || !EditorApplication.isPlaying || Time.frameCount < 35) return;
            if (driving)
            {
                if (EditorApplication.timeSinceStartup > deadline) Finish("Tutorial capture timed out.");
                return;
            }
            driving = true;
            deadline = EditorApplication.timeSinceStartup + (mode == "record" ? 420 : 120);
            errors = 0;
            Application.logMessageReceived += OnLog;
            try
            {
                var shop = UnityEngine.Object.FindObjectOfType<WorkshopShift>();
                if (!(shop.ActiveJob is FirstSedanJob)) throw new Exception("Tutorial capture needs the first sedan job.");
                shop.StartCoroutine(Drive(mode == "record" ? Record(shop) : Verify(shop)));
            }
            catch (Exception e) { Finish(e.ToString()); }
        }

        static void OnLog(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++; }

        static void Finish(string reason)
        {
            SessionState.SetString(Key, "");
            Application.logMessageReceived -= OnLog;
            Time.captureDeltaTime = 0;
            if (reason != null) Debug.LogError(reason);
            else Debug.Log("Tutorial capture finished; scene errors: " + errors);
            EditorApplication.Exit(reason == null && errors == 0 ? 0 : 1);
        }

        static IEnumerator Drive(IEnumerator suite)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(suite);
            while (stack.Count > 0)
            {
                var current = stack.Peek();
                bool more;
                try { more = current.MoveNext(); }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); }
                else if (current.Current is IEnumerator child) stack.Push(child);
                else yield return current.Current;
            }
            Finish(null);
        }

        static IEnumerator ToEngineBay(WorkshopShift shop)
        {
            var job = (FirstSedanJob)shop.ActiveJob;
            var hood = job.HoodTarget;
            shop.Player.Travel(hood.position - hood.forward * .46f - Vector3.up * hood.position.y, hood.forward);
            yield return new WaitForSecondsRealtime(.55f);
            yield return FirstSedanPlayerChecks.OpenHoodAtCar(shop, verifyMovement: false);
            var work = job.Engine.Point("Airbox seat");
            var cut = work.position + Vector3.right * .18f + Vector3.back * .77f;
            cut.y = 0;
            shop.Player.Travel(cut, Vector3.ProjectOnPlane(work.position - cut, Vector3.up));
            yield return new WaitForSecondsRealtime(.55f);
            var head = shop.Player.Head;
            head.position = new Vector3(head.position.x, 1.65f, head.position.z);
            yield return null;
        }

        static IEnumerator Record(WorkshopShift shop)
        {
            yield return ToEngineBay(shop);
            var job = (FirstSedanJob)shop.ActiveJob;
            var head = shop.Player.Head;
            var service = job.Engine;
            var framesDirectory = Path.Combine(Output, "frames");
            Directory.CreateDirectory(framesDirectory);
            foreach (var old in Directory.GetFiles(framesDirectory, "*.jpg")) File.Delete(old);

            var center = (service.Point("Airbox seat").position + service.Point("Used filter rest").position + service.Point("New air filter").position) / 3f;
            var seatPoint = service.Point("Airbox seat").position;
            var aim = Vector3.Lerp(center, seatPoint, .35f);
            var eye = head.position + Vector3.up * .10f + head.forward * .25f;
            var recorder = new GameObject("Tutorial recorder").AddComponent<TutorialRecorder>();
            recorder.Begin(framesDirectory, eye, aim);

            var file = new CueFile();
            Time.captureDeltaTime = 1f / Fps;
            yield return null;
            yield return SedanEngineExercise.RunAirFilterTutorial(shop, (en, zh) =>
                file.cues.Add(new Cue { t = recorder.Frame / (float)Fps, en = en, zh = zh }));
            yield return null;
            int total = recorder.Frame;
            recorder.enabled = false;
            Time.captureDeltaTime = 0;
            File.WriteAllText(Path.Combine(Output, "cues.json"), JsonUtility.ToJson(file, true));
            File.WriteAllText(Path.Combine(Output, "frames.txt"), total.ToString());
            if (total < 300) throw new Exception("Tutorial recording is implausibly short: " + total + " frames.");
            Debug.Log("Tutorial recorded " + total + " frames (" + (total / (float)Fps).ToString("F1") + " s).");
        }

        static IEnumerator Verify(WorkshopShift shop)
        {
            var job = (FirstSedanJob)shop.ActiveJob;
            var guide = shop.GuideVideo;
            if (guide == null || !guide.Available) throw new Exception("The guide video asset is missing from Resources/Video.");
            shop.OpenGuide();
            if (!shop.GuideOpen) throw new Exception("The guide page did not open.");
            float end = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < end && !(guide.IsPlaying && guide.Frame > 60)) yield return null;
            if (!guide.IsPlaying || guide.Frame <= 60)
                throw new Exception("The guide video is not advancing: playing=" + guide.IsPlaying + " frame=" + guide.Frame);
            yield return new WaitForSecondsRealtime(.4f);
            if (string.IsNullOrEmpty(guide.PeekCaption)) throw new Exception("The guide has no caption.");
            Debug.Log("Guide playing at frame " + guide.Frame + ", caption: " + guide.PeekCaption);
            var display = shop.Board.Display;
            var eye = display.position + display.forward * -.55f + Vector3.up * .02f;
            bool originalChinese = WorkshopLocale.Chinese;
            WorkshopLocale.SetChinese(false);
            yield return new WaitForSecondsRealtime(.8f);
            if (guide.PeekCaption.Length == 0) throw new Exception("The English caption is empty.");
            WorkshopShiftSceneAudit.Render("guide-board-en.png", eye, display.position, 48);
            WorkshopLocale.SetChinese(true);
            yield return new WaitForSecondsRealtime(1.2f);
            if (string.IsNullOrEmpty(guide.PeekCaption)) throw new Exception("The Chinese caption is empty.");
            WorkshopShiftSceneAudit.Render("guide-board-zh.png", eye, display.position, 48);
            yield return new WaitForSecondsRealtime(1.0f);
            WorkshopShiftSceneAudit.Render("guide-board-zh2.png", eye, display.position, 48);
            WorkshopLocale.SetChinese(originalChinese);
            shop.CloseGuide();
            yield return null;
            if (shop.GuideOpen || guide.IsPlaying) throw new Exception("Closing the guide page did not stop the video.");
        }
    }

    public sealed class TutorialRecorder : MonoBehaviour
    {
        Camera view;
        RenderTexture surface;
        Texture2D pixels;
        string folder;
        public int Frame { get; private set; }

        public void Begin(string directory, Vector3 eye, Vector3 target)
        {
            folder = directory;
            view = gameObject.AddComponent<Camera>();
            view.enabled = false;
            view.stereoTargetEye = StereoTargetEyeMask.None;
            view.fieldOfView = 62;
            view.nearClipPlane = .03f;
            surface = new RenderTexture(1280, 720, 24);
            surface.Create();
            view.targetTexture = surface;
            pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up));
        }

        void LateUpdate()
        {
            if (!view) return;
            view.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = surface;
            pixels.ReadPixels(new Rect(0, 0, surface.width, surface.height), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, Frame.ToString("D5") + ".jpg"), pixels.EncodeToJPG(88));
            Frame++;
        }

        void OnDestroy()
        {
            if (surface) { surface.Release(); Destroy(surface); }
            if (pixels) Destroy(pixels);
        }
    }
}
#endif
