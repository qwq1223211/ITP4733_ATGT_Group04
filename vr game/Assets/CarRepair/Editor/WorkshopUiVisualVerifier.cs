using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    /// <summary>
    /// Play Mode UI visual verification tool: renders real Start Screen, 3-Tab Settings, WorkshopBoard pages,
    /// and WorkshopDock into Temp/UI_Verify/ for pixel-level aesthetic review.
    /// </summary>
    [InitializeOnLoad]
    public static class WorkshopUiVisualVerifier
    {
        const string ActiveKey = "CarRepair.UiVerify.Active";
        const string StageKey = "CarRepair.UiVerify.Stage";
        const string BatchExitKey = "CarRepair.UiVerify.BatchExit";
        const string PrevXrKey = "CarRepair.UiVerify.PrevXr";
        const string PrevSceneKey = "CarRepair.UiVerify.PrevScene";
        const string OutDir = "Builds/UI_Verify";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int waitFrames;
        static int subStep;

        static WorkshopUiVisualVerifier()
        {
            EditorApplication.update += Tick;
        }

        public static void RunBatchUiCapture()
        {
            SessionState.SetBool(BatchExitKey, true);
            StartUiCapture();
        }

        public static void RunBatchOpeningAndUiCapture()
        {
            WorkshopCinematicStudio.RegenerateOpeningCG();
            SessionState.SetBool(BatchExitKey, true);
            StartUiCapture();
        }

        [MenuItem("Tools/Workshop/4. Capture All UI Verification Screenshots")]
        public static void StartUiCapture()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[UiVerifier] Exit Play Mode first.");
                return;
            }
            Directory.CreateDirectory(OutDir);
            SessionState.SetString(PrevSceneKey, EditorSceneManager.GetActiveScene().path);
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(StageKey, 0); // Stage 0 = Main Menu, Stage 1 = VR game
            subStep = 0;
            waitFrames = 0;

            if (XRGeneralSettings.Instance)
            {
                SessionState.SetBool(PrevXrKey, XRGeneralSettings.Instance.InitManagerOnStart);
                XRGeneralSettings.Instance.InitManagerOnStart = false;
            }
            Application.runInBackground = true;
            EditorSceneManager.OpenScene(WorkshopMainMenu.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            int stage = SessionState.GetInt(StageKey, 0);

            if (!EditorApplication.isPlaying)
            {
                if (stage == 1)
                {
                    // Transitioned out of Main Menu Play Mode -> now enter VR game Play Mode
                    SessionState.SetInt(StageKey, 2);
                    subStep = 0;
                    waitFrames = 0;
                    EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath, OpenSceneMode.Single);
                    EditorApplication.EnterPlaymode();
                }
                else if (stage == 3)
                {
                    FinishCapture();
                }
                return;
            }

            if (waitFrames > 0) { waitFrames--; return; }

            if (stage == 0) TickMainMenuStage();
            else if (stage == 2) TickWorkshopStage();
        }

        static void TickMainMenuStage()
        {
            var menu = Object.FindObjectOfType<WorkshopMainMenu>();
            if (!menu) return;
            bool ready = (bool)typeof(WorkshopMainMenu).GetField("ready", Hidden).GetValue(menu);
            if (!ready) return;

            var cam = menu.GetComponent<Camera>();
            var showSettings = typeof(WorkshopMainMenu).GetMethod("ShowSettings", Hidden);
            var settingsField = typeof(WorkshopMainMenu).GetField("settingsView", Hidden);
            var settingsView = settingsField?.GetValue(menu);
            var selectTab = settingsView?.GetType().GetMethod("SelectTab", Hidden);

            switch (subStep)
            {
                case 0:
                    WorkshopLocale.SetChinese(true);
                    showSettings?.Invoke(menu, new object[] { false });
                    waitFrames = 36;
                    subStep = 1;
                    break;
                case 1:
                    CaptureCamera(cam, "01_MainMenu_Home_ZH.png");
                    WorkshopLocale.SetChinese(false);
                    waitFrames = 4;
                    subStep = 2;
                    break;
                case 2:
                    CaptureCamera(cam, "02_MainMenu_Home_EN.png");
                    WorkshopLocale.SetChinese(true);
                    showSettings?.Invoke(menu, new object[] { true });
                    selectTab?.Invoke(settingsView, new object[] { 0 });
                    waitFrames = 4;
                    subStep = 3;
                    break;
                case 3:
                    CaptureCamera(cam, "03_MainMenu_Settings_Tab0_Comfort.png");
                    selectTab?.Invoke(settingsView, new object[] { 1 });
                    waitFrames = 4;
                    subStep = 4;
                    break;
                case 4:
                    CaptureCamera(cam, "04_MainMenu_Settings_Tab1_Tools.png");
                    selectTab?.Invoke(settingsView, new object[] { 2 });
                    waitFrames = 4;
                    subStep = 5;
                    break;
                case 5:
                    CaptureCamera(cam, "05_MainMenu_Settings_Tab2_Audio.png");
                    SessionState.SetInt(StageKey, 1);
                    EditorApplication.ExitPlaymode();
                    break;
            }
        }

        static void TickWorkshopStage()
        {
            var shift = Object.FindObjectOfType<WorkshopShift>();
            if (!shift || !shift.Player || !shift.Player.Head) return;
            var cam = shift.Player.Head.GetComponent<Camera>();
            if (!cam) return;

            var openMethod = typeof(WorkshopShift).GetMethod("Open", Hidden);
            var pageType = typeof(WorkshopShift).GetNestedType("Page", Hidden);
            var board = typeof(WorkshopShift).GetField("board", Hidden)?.GetValue(shift) as WorkshopBoard;
            if (!board) return;

            switch (subStep)
            {
                case 0:
                    WorkshopLocale.SetChinese(true);
                    waitFrames = 22;
                    subStep = 1;
                    break;
                case 1:
                    CaptureCamera(cam, "06_Board_Intake_ZH.png");
                    openMethod?.Invoke(shift, new[] { Enum.Parse(pageType, "Shop") });
                    waitFrames = 5;
                    subStep = 2;
                    break;
                case 2:
                    CaptureCamera(cam, "07_Board_Shop_ZH.png");
                    openMethod?.Invoke(shift, new[] { Enum.Parse(pageType, "Pause") });
                    waitFrames = 5;
                    subStep = 3;
                    break;
                case 3:
                    CaptureCamera(cam, "08_Board_Pause_ZH.png");
                    openMethod?.Invoke(shift, new[] { Enum.Parse(pageType, "Settings") });
                    waitFrames = 5;
                    subStep = 4;
                    break;
                case 4:
                    CaptureCamera(cam, "09_Board_Settings_ZH.png");
                    openMethod?.Invoke(shift, new[] { Enum.Parse(pageType, "Controls") });
                    waitFrames = 5;
                    subStep = 5;
                    break;
                case 5:
                    CaptureCamera(cam, "10_Board_Controls_ZH.png");
                    openMethod?.Invoke(shift, new[] { Enum.Parse(pageType, "Guide") });
                    waitFrames = 36;
                    subStep = 6;
                    break;
                case 6:
                    CaptureCamera(cam, "11_Board_GuideVideo_ZH.png");
                    var accept = typeof(WorkshopShift).GetMethod("AcceptSelectedJob", Hidden);
                    accept?.Invoke(shift, null);
                    waitFrames = 26;
                    subStep = 7;
                    break;
                case 7:
                    if (board.TravelKey)
                    {
                        Vector3 dockCenter = board.TravelKey.parent.position + Vector3.up * 0.05f;
                        Vector3 eye = dockCenter - board.TravelKey.parent.forward * 0.78f + Vector3.up * 0.05f;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(dockCenter - eye, Vector3.up));
                    }
                    waitFrames = 4;
                    subStep = 8;
                    break;
                case 8:
                    CaptureCamera(cam, "12_Dock_InBay_ZH.png");
                    SessionState.SetInt(StageKey, 3);
                    EditorApplication.ExitPlaymode();
                    break;
            }
        }

        static void CaptureCamera(Camera cam, string fileName)
        {
            if (!cam) return;
            const int W = 1920;
            const int H = 1080;
            var prevTarget = cam.targetTexture;
            var prevStereo = cam.stereoTargetEye;
            var urp = cam.GetUniversalAdditionalCameraData();
            bool prevXr = urp ? urp.allowXRRendering : false;

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();
            try
            {
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                if (urp) urp.allowXRRendering = false;
                cam.targetTexture = rt;
                cam.Render();

                var prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply(false, false);
                RenderTexture.active = prevActive;

                Directory.CreateDirectory(OutDir);
                File.WriteAllBytes(Path.Combine(OutDir, fileName), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log("[UiVerifier] Captured " + fileName);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.stereoTargetEye = prevStereo;
                if (urp) urp.allowXRRendering = prevXr;
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        static void FinishCapture()
        {
            SessionState.SetBool(ActiveKey, false);
            if (XRGeneralSettings.Instance)
                XRGeneralSettings.Instance.InitManagerOnStart = SessionState.GetBool(PrevXrKey, true);
            string prevScene = SessionState.GetString(PrevSceneKey, "");
            if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            Debug.Log("[UiVerifier] All UI screenshots captured to " + Path.GetFullPath(OutDir));
            if (SessionState.GetBool(BatchExitKey, false))
            {
                SessionState.SetBool(BatchExitKey, false);
                EditorApplication.Exit(0);
            }
        }
    }
}
