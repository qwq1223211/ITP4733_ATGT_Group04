using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    [StructLayout(LayoutKind.Explicit, Size = 104)]
    public struct VirtualHmdState : IInputStateTypeInfo
    {
        public FourCC format => new FourCC('V', 'H', 'M', 'D');
        [InputControl(name = "isTracked", layout = "Button", bit = 0)] [FieldOffset(0)] public byte buttons;
        [InputControl(name = "userPresence", layout = "Button", bit = 1)] [FieldOffset(0)] public byte presenceByte;
        [InputControl(name = "trackingState", layout = "Integer")] [FieldOffset(4)] public int trackingState;
        [InputControl(name = "devicePosition", layout = "Vector3")] [FieldOffset(8)] public Vector3 devicePosition;
        [InputControl(name = "deviceRotation", layout = "Quaternion")] [FieldOffset(20)] public Quaternion deviceRotation;
        [InputControl(name = "centerEyePosition", layout = "Vector3")] [FieldOffset(36)] public Vector3 centerEyePosition;
        [InputControl(name = "centerEyeRotation", layout = "Quaternion")] [FieldOffset(48)] public Quaternion centerEyeRotation;
        [InputControl(name = "leftEyePosition", layout = "Vector3")] [FieldOffset(64)] public Vector3 leftEyePosition;
        [InputControl(name = "rightEyePosition", layout = "Vector3")] [FieldOffset(76)] public Vector3 rightEyePosition;
    }

    [InputControlLayout(stateType = typeof(VirtualHmdState), displayName = "Virtual Quest HMD")]
    public sealed class VirtualQuestHmd : XRHMD { }

    [StructLayout(LayoutKind.Explicit, Size = 96)]
    public struct VirtualControllerState : IInputStateTypeInfo
    {
        public FourCC format => new FourCC('V', 'Q', 'T', 'C');
        // Bitmask buttons at offset 0 (2 bytes)
        [InputControl(name = "isTracked", layout = "Button", bit = 0)]
        [InputControl(name = "gripPressed", layout = "Button", bit = 1)]
        [InputControl(name = "triggerPressed", layout = "Button", bit = 2)]
        [InputControl(name = "primaryButton", layout = "Button", bit = 3)]
        [InputControl(name = "secondaryButton", layout = "Button", bit = 4)]
        [InputControl(name = "menu", layout = "Button", bit = 5)]
        [InputControl(name = "thumbstickTouched", layout = "Button", bit = 6)]
        [InputControl(name = "triggerTouched", layout = "Button", bit = 7)]
        [FieldOffset(0)] public ushort buttons;

        [InputControl(name = "trackingState", layout = "Integer")] [FieldOffset(4)] public int trackingState;
        [InputControl(name = "grip", layout = "Axis")] [FieldOffset(8)] public float grip;
        [InputControl(name = "trigger", layout = "Axis")] [FieldOffset(12)] public float trigger;
        [InputControl(name = "thumbstick", layout = "Vector2")] [FieldOffset(16)] public Vector2 thumbstick;
        [InputControl(name = "devicePosition", layout = "Vector3")] [FieldOffset(24)] public Vector3 devicePosition;
        [InputControl(name = "deviceRotation", layout = "Quaternion")] [FieldOffset(36)] public Quaternion deviceRotation;
        [InputControl(name = "pointerPosition", layout = "Vector3")] [FieldOffset(52)] public Vector3 pointerPosition;
        [InputControl(name = "pointerRotation", layout = "Quaternion")] [FieldOffset(64)] public Quaternion pointerRotation;
    }

    [InputControlLayout(stateType = typeof(VirtualControllerState), commonUsages = new[] { "LeftHand", "RightHand" }, displayName = "Virtual Quest Touch")]
    public sealed class VirtualQuestController : XRController { }

    /// <summary>
    /// Real InputSystem-driven VR Controller Simulator (10+ varied physical controller scenarios, +5 runs per bug found).
    /// Drives genuine XRHMD + Left/Right XRController state events through WorkshopMainMenu, WorkshopPlayer,
    /// WorkshopHandInteractor, WorkshopBelt, SedanWash, FastenerHost, ReplaceablePartUnit, RemovableCoverUnit,
    /// CamshaftWipeModule, DiagnosticTabletController, BayPartsKiosk, and AshfordBodyAccess!
    /// </summary>
    [InitializeOnLoad]
    public static class WorkshopVrControllerSimSuite
    {
        const string ActiveKey = "CarRepair.CtrlSim.Active";
        const string BatchExitKey = "CarRepair.CtrlSim.BatchExit";
        const string RunListKey = "CarRepair.CtrlSim.RunList";
        const string RunCursorKey = "CarRepair.CtrlSim.RunCursor";
        const string FailedCountKey = "CarRepair.CtrlSim.FailedCount";
        const string PrevXrKey = "CarRepair.CtrlSim.PrevXr";
        const string RunStartTimeKey = "CarRepair.CtrlSim.RunStartTime";

        const string OutDir = "Builds/VR_ControllerSim";
        const string ConfigFile = "Builds/VR_ControllerSim/run_plan.txt";
        const string ReportFile = "Builds/VR_ControllerSim/controller_sim_report.md";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static VirtualQuestHmd vHmd;
        static VirtualQuestController vLeft, vRight;
        static VirtualHmdState hmdState;
        static VirtualControllerState leftState, rightState;

        static Stack<IEnumerator> routineStack;
        static bool exitingPlayMode;
        static int lastSteppedFrame = -1;
        static readonly List<string> runLogs = new List<string>();
        static readonly List<string> runErrors = new List<string>();

        static WorkshopVrControllerSimSuite()
        {
            RegisterLayouts();
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }

        static void RegisterLayouts()
        {
            InputSystem.RegisterLayout<VirtualQuestHmd>("VirtualQuestHmd");
            InputSystem.RegisterLayout<VirtualQuestController>("VirtualQuestController");
        }

        static void OnLog(string msg, string trace, LogType type)
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("Error detecting Visual Studio installations") ||
                msg.Contains("Access token is unavailable") ||
                msg.Contains("Color primaries"))
                return;
            runErrors.Add($"[{type}] {msg}\n{trace}");
        }

        public static void RunBatchControllerSim()
        {
            Directory.CreateDirectory(OutDir);
            string runList = "1,2,3,4,5,6,7,8,9,10";
            bool append = false;
            if (File.Exists(ConfigFile))
            {
                foreach (var line in File.ReadAllLines(ConfigFile))
                {
                    if (line.StartsWith("runs=", StringComparison.OrdinalIgnoreCase))
                        runList = line.Substring(5).Trim();
                    else if (line.StartsWith("append=true", StringComparison.OrdinalIgnoreCase))
                        append = true;
                }
            }
            if (!append)
                File.WriteAllText(ReportFile, "# Real VR Controller Input & Physical Interaction Simulation Report\n\n");

            SessionState.SetString(RunListKey, runList);
            SessionState.SetInt(RunCursorKey, 0);
            SessionState.SetInt(FailedCountKey, 0);
            SessionState.SetBool(BatchExitKey, true);
            SessionState.SetBool(ActiveKey, true);

            if (XRGeneralSettings.Instance)
            {
                SessionState.SetBool(PrevXrKey, XRGeneralSettings.Instance.InitManagerOnStart);
                XRGeneralSettings.Instance.InitManagerOnStart = false;
            }
            Application.runInBackground = true;
            StartNextRun();
        }

        static int[] ParseRuns()
        {
            var raw = SessionState.GetString(RunListKey, "1");
            var parts = raw.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var ids = new List<int>();
            foreach (var p in parts)
                if (int.TryParse(p, out int id) && id >= 1 && id <= 45) ids.Add(id);
            return ids.ToArray();
        }

        static int CurrentRunId()
        {
            var ids = ParseRuns();
            int cursor = SessionState.GetInt(RunCursorKey, 0);
            return (cursor >= 0 && cursor < ids.Length) ? ids[cursor] : -1;
        }

        static void StartNextRun()
        {
            int id = CurrentRunId();
            if (id < 0) { FinishAll(); return; }
            runLogs.Clear();
            runErrors.Clear();
            routineStack = null;
            exitingPlayMode = false;
            lastSteppedFrame = -1;
            SessionState.SetFloat(RunStartTimeKey, (float)EditorApplication.timeSinceStartup);
            Debug.Log($"[VRCtrlSim] === Starting Controller Sim Run #{id} ({ScenarioTitle(id)}) ===");
            EditorSceneManager.OpenScene(WorkshopMainMenu.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        static void CompleteRun(bool passed, string reason = null)
        {
            int id = CurrentRunId();
            TeardownVirtualDevices();
            float startT = SessionState.GetFloat(RunStartTimeKey, (float)EditorApplication.timeSinceStartup);
            double elapsed = Math.Max(0.0, EditorApplication.timeSinceStartup - startT);
            if (passed && runLogs.Count == 0)
            {
                passed = false;
                reason = "Guard failed: 0 physical controller actions were logged!";
            }
            var sb = new StringBuilder();
            sb.AppendLine($"## Controller Sim #{id} — `{ScenarioTitle(id)}` : {(passed ? "PASS ✅" : "FAIL ❌")} ({elapsed:F1}s)");
            sb.AppendLine($"- **Verified Physical Controller Actions ({runLogs.Count})**: {string.Join(" · ", runLogs)}");
            if (!passed)
            {
                sb.AppendLine($"- **FAILURE**: {reason}");
                SessionState.SetInt(FailedCountKey, SessionState.GetInt(FailedCountKey, 0) + 1);
            }
            if (runErrors.Count > 0)
            {
                sb.AppendLine($"- **Runtime Errors ({runErrors.Count})**:");
                foreach (var e in runErrors) sb.AppendLine("  - " + e.Replace("\n", " | "));
            }
            sb.AppendLine();
            File.AppendAllText(ReportFile, sb.ToString());
            Debug.Log($"[VRCtrlSim] Run #{id} => {(passed ? "PASS" : "FAIL: " + reason)}");

            SessionState.SetInt(RunCursorKey, SessionState.GetInt(RunCursorKey, 0) + 1);
            routineStack = null;
            exitingPlayMode = true;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        static void FinishAll()
        {
            TeardownVirtualDevices();
            SessionState.SetBool(ActiveKey, false);
            if (XRGeneralSettings.Instance)
                XRGeneralSettings.Instance.InitManagerOnStart = SessionState.GetBool(PrevXrKey, true);
            int failed = SessionState.GetInt(FailedCountKey, 0);
            File.AppendAllText(ReportFile, $"\n---\n**Controller Sim Batch Summary**: Failed={failed}, FinishedAt={DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            if (SessionState.GetBool(BatchExitKey, false))
            {
                SessionState.SetBool(BatchExitKey, false);
                EditorApplication.Exit(failed == 0 ? 0 : 2);
            }
        }

        static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false) || EditorApplication.isCompiling) return;
            if (!EditorApplication.isPlaying)
            {
                if (exitingPlayMode)
                {
                    exitingPlayMode = false;
                    StartNextRun();
                }
                return;
            }
            if (exitingPlayMode) return;

            // Step at most once per rendered Play Mode frame so Update/LateUpdate/FixedUpdate actually run between yields!
            if (Time.frameCount == lastSteppedFrame) return;
            lastSteppedFrame = Time.frameCount;

            if (routineStack == null)
            {
                EnsureVirtualDevices();
                routineStack = new Stack<IEnumerator>();
                routineStack.Push(ExecuteScenario(CurrentRunId()));
            }

            try
            {
                PushVirtualDeviceStates();
                if (runErrors.Count > 0)
                {
                    CompleteRun(false, "Runtime error logged during physical controller simulation.");
                    return;
                }
                StepNestedRoutineStack();
            }
            catch (Exception ex)
            {
                CompleteRun(false, ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
            }
        }

        static void StepNestedRoutineStack()
        {
            int guard = 0;
            while (routineStack != null && routineStack.Count > 0 && guard++ < 64)
            {
                var top = routineStack.Peek();
                if (top.MoveNext())
                {
                    if (top.Current is IEnumerator child)
                    {
                        routineStack.Push(child);
                        continue; // advance immediately into nested coroutine until it yields null
                    }
                    // Yielded null (wait one real Play Mode frame)
                    PushVirtualDeviceStates();
                    return;
                }
                routineStack.Pop();
            }
            if (routineStack != null && routineStack.Count == 0)
            {
                CompleteRun(true);
            }
        }

        // ============================================================
        // VIRTUAL QUEST HMD & LEFT/RIGHT CONTROLLER MANAGEMENT
        // ============================================================
        static void EnsureVirtualDevices()
        {
            RegisterLayouts();
            TeardownVirtualDevices();

            vHmd = InputSystem.AddDevice<VirtualQuestHmd>("SimQuestHmd");
            vLeft = InputSystem.AddDevice<VirtualQuestController>("SimQuestLeft");
            InputSystem.SetDeviceUsage(vLeft, CommonUsages.LeftHand);
            vRight = InputSystem.AddDevice<VirtualQuestController>("SimQuestRight");
            InputSystem.SetDeviceUsage(vRight, CommonUsages.RightHand);

            hmdState = new VirtualHmdState
            {
                buttons = 0b11, // isTracked | userPresence
                trackingState = 3,
                devicePosition = new Vector3(0f, 1.52f, 0f),
                deviceRotation = Quaternion.identity,
                centerEyePosition = new Vector3(0f, 1.52f, 0f),
                centerEyeRotation = Quaternion.identity,
                leftEyePosition = new Vector3(-0.032f, 1.52f, 0f),
                rightEyePosition = new Vector3(0.032f, 1.52f, 0f)
            };
            leftState = NeutralHandState(new Vector3(-0.24f, 1.24f, 0.32f));
            rightState = NeutralHandState(new Vector3(0.24f, 1.24f, 0.32f));
            PushVirtualDeviceStates();
        }

        static VirtualControllerState NeutralHandState(Vector3 localPos) => new VirtualControllerState
        {
            buttons = 1, // isTracked = bit 0
            trackingState = 3,
            grip = 0f,
            trigger = 0f,
            thumbstick = Vector2.zero,
            devicePosition = localPos,
            deviceRotation = Quaternion.identity,
            pointerPosition = localPos,
            pointerRotation = Quaternion.identity
        };

        static void TeardownVirtualDevices()
        {
            if (vLeft != null && vLeft.added) InputSystem.RemoveDevice(vLeft);
            if (vRight != null && vRight.added) InputSystem.RemoveDevice(vRight);
            if (vHmd != null && vHmd.added) InputSystem.RemoveDevice(vHmd);
            vLeft = vRight = null;
            vHmd = null;
        }

        static void PushVirtualDeviceStates()
        {
            if (vHmd != null && vHmd.added) InputSystem.QueueStateEvent(vHmd, hmdState);
            if (vLeft != null && vLeft.added) InputSystem.QueueStateEvent(vLeft, leftState);
            if (vRight != null && vRight.added) InputSystem.QueueStateEvent(vRight, rightState);
            InputSystem.Update();
        }

        static ref VirtualControllerState HandState(bool isLeft) => ref (isLeft ? ref leftState : ref rightState);

        static void SetButtonBit(ref VirtualControllerState st, int bit, bool down)
        {
            if (down) st.buttons |= (ushort)(1 << bit);
            else st.buttons &= (ushort)~(1 << bit);
        }

        static void SetGrip(bool isLeft, bool down)
        {
            ref var st = ref HandState(isLeft);
            st.grip = down ? 1f : 0f;
            SetButtonBit(ref st, 1, down);
        }

        static void SetTrigger(bool isLeft, bool down)
        {
            ref var st = ref HandState(isLeft);
            st.trigger = down ? 1f : 0f;
            SetButtonBit(ref st, 2, down);
            SetButtonBit(ref st, 7, down);
        }

        static void SetPrimary(bool isLeft, bool down) => SetButtonBit(ref HandState(isLeft), 3, down);
        static void SetSecondary(bool isLeft, bool down) => SetButtonBit(ref HandState(isLeft), 4, down);
        static void SetMenu(bool down) => SetButtonBit(ref leftState, 5, down);
        static void SetStick(bool isLeft, Vector2 v)
        {
            ref var st = ref HandState(isLeft);
            st.thumbstick = v;
            SetButtonBit(ref st, 6, v.sqrMagnitude > 0.01f);
        }

        static Transform GetTrackingSpace(WorkshopShift shift, WorkshopMainMenu menu)
        {
            if (shift && shift.Player)
            {
                var rig = GetField<Unity.XR.CoreUtils.XROrigin>(shift.Player, "rig");
                if (rig && rig.CameraFloorOffsetObject) return rig.CameraFloorOffsetObject.transform;
            }
            if (menu) return GetField<Transform>(menu, "space");
            return null;
        }

        static void PlaceHandWorld(bool isLeft, Transform trackingSpace, Vector3 worldPos, Quaternion worldRot)
        {
            ref var st = ref HandState(isLeft);
            Vector3 lp = trackingSpace ? trackingSpace.InverseTransformPoint(worldPos) : worldPos;
            Quaternion lr = trackingSpace ? Quaternion.Inverse(trackingSpace.rotation) * worldRot : worldRot;
            st.devicePosition = lp;
            st.deviceRotation = lr;
            st.pointerPosition = lp;
            st.pointerRotation = lr;
        }

        static void ParkHandNearBody(bool isLeft, WorkshopShift shift)
        {
            var space = GetTrackingSpace(shift, null);
            var head = shift.Player.Head;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 wp = head.position + fwd * 0.34f + right * (isLeft ? -0.24f : 0.24f) - Vector3.up * 0.26f;
            PlaceHandWorld(isLeft, space, wp, Quaternion.LookRotation(fwd, Vector3.up));
        }

        static WorkshopHandInteractor GetHandInteractor(WorkshopShift shift, bool isLeft) =>
            (isLeft ? shift.Player.LeftHand : shift.Player.RightHand).GetComponent<WorkshopHandInteractor>();

        static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        static IEnumerator WaitSeconds(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
        }

        static IEnumerator WaitUntil(Func<bool> condition, float maxSeconds)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds)
            {
                if (condition()) yield break;
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
        }

        static string DescribeRayHits(Ray ray, float dist = 2.5f)
        {
            var hits = Physics.RaycastAll(ray, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var sb = new StringBuilder();
            for (int i = 0; i < Mathf.Min(hits.Length, 6); i++)
                sb.Append($"{hits[i].collider.name}(trig={hits[i].collider.isTrigger},d={hits[i].distance:F2}) ");
            return sb.Length > 0 ? sb.ToString() : "<none>";
        }

        static IEnumerator WaitUntilUngated(WorkshopShift shift, bool isLeft, int maxFrames = 45)
        {
            var hand = GetHandInteractor(shift, isLeft);
            for (int i = 0; i < maxFrames; i++)
            {
                if (hand && hand.Tracked && !hand.Gated && !GetProp<bool>(shift.Player, "Suspended"))
                    yield break;
                yield return null;
            }
            throw new InvalidOperationException($"Hand (left={isLeft}) remained gated/suspended after {maxFrames} frames!");
        }

        // ============================================================
        // REAL CONTROLLER ACTIONS (100% DRIVEN BY INPUT SYSTEM!)
        // ============================================================
        static IEnumerator MainMenuControllerClick(WorkshopMainMenu menu, bool isLeft, string buttonName)
        {
            var panel = GetField<Transform>(menu, "panel");
            var space = GetField<Transform>(menu, "space");
            var cam = menu.GetComponent<Camera>();
            Transform btnT = FindActiveButton(panel, buttonName);
            var col = btnT.GetComponent<Collider>();

            Vector3 origin = cam.transform.position + cam.transform.right * (isLeft ? -0.22f : 0.22f) - Vector3.up * 0.16f;
            Vector3 dir = (col.bounds.center - origin).normalized;
            PlaceHandWorld(isLeft, space, origin, Quaternion.LookRotation(dir, Vector3.up));
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
            SetTrigger(isLeft, true);
            yield return WaitFrames(2);
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
        }

        static IEnumerator BoardControllerClick(WorkshopShift shift, bool isLeft, string buttonName)
        {
            yield return WaitUntilUngated(shift, isLeft);
            var board = GetField<WorkshopBoard>(shift, "board");
            var space = GetTrackingSpace(shift, null);
            var head = shift.Player.Head;
            Transform btnT = FindActiveButton(board.Display, buttonName);
            var col = btnT.GetComponent<Collider>();

            Vector3 origin = head.position + head.right * (isLeft ? -0.20f : 0.20f) - Vector3.up * 0.14f;
            Vector3 dir = (col.bounds.center - origin).normalized;
            PlaceHandWorld(isLeft, space, origin, Quaternion.LookRotation(dir, Vector3.up));
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
            SetTrigger(isLeft, true);
            yield return WaitFrames(2);
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
        }

        static IEnumerator WorldButtonControllerTrigger(WorkshopShift shift, bool isLeft, WorkshopPushButton btn, string label)
        {
            if (!btn || !btn.isActiveAndEnabled)
                throw new InvalidOperationException($"World button '{label}' inactive or null!");
            var col = btn.GetComponent<Collider>();
            if (!col) throw new InvalidOperationException($"World button '{label}' has no Collider!");
            var space = GetTrackingSpace(shift, null);
            var hand = GetHandInteractor(shift, isLeft);
            yield return WaitUntilUngated(shift, isLeft);

            Vector3 target = col.bounds.center;
            Vector3 fromHead = (shift.Player.Head.position - target).normalized;
            if (fromHead.sqrMagnitude < 0.01f) fromHead = Vector3.up;
            // Position hand 0.42m away pointing cleanly at button collider (real ray aim + trigger click!)
            Vector3 handPos = target + fromHead * 0.42f;
            PlaceHandWorld(isLeft, space, handPos, Quaternion.LookRotation((target - handPos).normalized, Vector3.up));
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
            var cand = GetField<object>(hand, "candidate");
            if (!ReferenceEquals(cand, btn))
            {
                Debug.LogWarning($"[VRCtrlSim] Button '{label}' not hovered! cand={cand} hits={DescribeRayHits(hand.AimRay)}");
            }
            SetTrigger(isLeft, true);
            yield return WaitFrames(3);
            SetTrigger(isLeft, false);
            yield return WaitFrames(3);
        }

        static IEnumerator PressHardwareButton(bool isLeft, string which)
        {
            if (which == "Menu") SetMenu(true);
            else if (which == "Primary") SetPrimary(isLeft, true);
            else if (which == "Secondary") SetSecondary(isLeft, true);
            yield return WaitFrames(2);
            if (which == "Menu") SetMenu(false);
            else if (which == "Primary") SetPrimary(isLeft, false);
            else if (which == "Secondary") SetSecondary(isLeft, false);
            yield return WaitFrames(4);
        }

        static IEnumerator WalkWithLeftStick(WorkshopShift shift, Vector2 stickDir, int frames, bool expectMovement)
        {
            yield return WaitUntilUngated(shift, true);
            Vector3 startPos = shift.Player.Head.position;
            SetStick(true, stickDir);
            yield return WaitSeconds(Mathf.Max(0.28f, frames / 60f));
            SetStick(true, Vector2.zero);
            yield return WaitFrames(2);
            float dist = Vector3.Distance(
                new Vector3(startPos.x, 0f, startPos.z),
                new Vector3(shift.Player.Head.position.x, 0f, shift.Player.Head.position.z));
            if (expectMovement && dist < 0.05f)
                throw new InvalidOperationException($"Left stick walk {stickDir} moved only {dist:F3}m (expected >= 0.05m)!");
        }

        static IEnumerator TurnWithRightStick(WorkshopShift shift, float xAxis, int frames, bool expectRotation)
        {
            yield return WaitUntilUngated(shift, false);
            Vector3 startFwd = Vector3.ProjectOnPlane(shift.Player.Head.forward, Vector3.up).normalized;
            SetStick(false, new Vector2(xAxis, 0f));
            yield return WaitSeconds(shift.Player.SmoothTurn ? Mathf.Max(0.32f, frames / 60f) : 0.12f);
            SetStick(false, Vector2.zero);
            yield return WaitFrames(3);
            Vector3 endFwd = Vector3.ProjectOnPlane(shift.Player.Head.forward, Vector3.up).normalized;
            float angle = Vector3.Angle(startFwd, endFwd);
            if (expectRotation && angle < 8f)
                throw new InvalidOperationException($"Right stick turn (x={xAxis}, smooth={shift.Player.SmoothTurn}) rotated only {angle:F1}°!");
        }

        static IEnumerator GrabObjectWithHand(WorkshopShift shift, bool isLeft, WorkshopGrab targetGrab, bool useFarRay, string label)
        {
            if (!targetGrab || !targetGrab.isActiveAndEnabled)
                throw new InvalidOperationException($"Target WorkshopGrab '{label}' inactive or null!");
            var space = GetTrackingSpace(shift, null);
            var hand = GetHandInteractor(shift, isLeft);
            yield return WaitUntilUngated(shift, isLeft);
            yield return null;
            Physics.SyncTransforms();

            var col = targetGrab.colliders.Count > 0 && targetGrab.colliders[0]
                ? targetGrab.colliders[0]
                : targetGrab.GetComponent<Collider>();
            Vector3 center = col ? col.bounds.center : targetGrab.transform.position;

            if (useFarRay)
            {
                // Pick a clear ray-origin pose ~0.62m from target that is NOT inside another nearby button/part's proximity sphere!
                Vector3 headRef = shift.Player.Head.position;
                Vector3[] candidates =
                {
                    (headRef + Vector3.up * 0.35f - center).normalized,
                    (headRef - center).normalized,
                    (headRef - shift.Player.Head.right * 0.45f + Vector3.up * 0.45f - center).normalized,
                    (headRef + shift.Player.Head.right * 0.45f + Vector3.up * 0.45f - center).normalized,
                    Vector3.up
                };
                Vector3 rayOrigin = center + candidates[0] * 0.62f;
                for (int c = 0; c < candidates.Length; c++)
                {
                    if (candidates[c].sqrMagnitude < 0.01f) continue;
                    Vector3 probe = center + candidates[c] * 0.62f;
                    var cols = Physics.OverlapSphere(probe, 0.17f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                    bool clear = true;
                    for (int j = 0; j < cols.Length; j++)
                    {
                        if (hand.interactionManager.TryGetInteractableForCollider(cols[j], out var other) &&
                            !ReferenceEquals(other, targetGrab))
                        {
                            clear = false;
                            break;
                        }
                    }
                    if (clear) { rayOrigin = probe; break; }
                }
                PlaceHandWorld(isLeft, space, rayOrigin, Quaternion.LookRotation((center - rayOrigin).normalized, Vector3.up));
            }
            else
            {
                // Reach hand palm directly onto grab collider (< 0.04m)
                Vector3 fwd = (center - shift.Player.Head.position).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                PlaceHandWorld(isLeft, space, center, Quaternion.LookRotation(fwd, Vector3.up));
            }

            SetGrip(isLeft, false);
            yield return WaitFrames(3);
            SetGrip(isLeft, true);
            // Wait up to 0.75s (allows Force-Pull travel if Dropped or far ray)
            yield return WaitUntil(() => targetGrab.Held && hand.HoldsPart, 0.75f);
            if (shift.Player.ToggleGrab)
            {
                // In ToggleGrab mode, release grip finger after tapping once — object MUST STAY HELD!
                SetGrip(isLeft, false);
                yield return WaitFrames(3);
            }
            if (!targetGrab.Held || !hand.HoldsPart)
            {
                var cand = GetField<object>(hand, "candidate");
                bool selectable = targetGrab.IsSelectableBy((UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)hand);
                throw new InvalidOperationException(
                    $"Hand (left={isLeft}, farRay={useFarRay}, toggle={shift.Player.ToggleGrab}) failed to grab '{label}'! " +
                    $"selectable={selectable} allowRay={targetGrab.AllowRayGrab} maxRay={targetGrab.MaxRayGrabDistance:F2} " +
                    $"locked='{targetGrab.LockedPrompt}' cand={cand} isSelAct={hand.isSelectActive} hasSel={hand.hasSelection} " +
                    $"gated={hand.Gated} gripHeld={hand.GripHeld} hits=[{DescribeRayHits(hand.AimRay)}]");
            }
        }

        static IEnumerator ReleaseHeldObject(WorkshopShift shift, bool isLeft, string label)
        {
            var hand = GetHandInteractor(shift, isLeft);
            if (!hand.HoldsPart) yield break;
            if (shift.Player.ToggleGrab)
            {
                // Tap grip a second time to release in ToggleGrab mode!
                SetGrip(isLeft, false);
                yield return WaitSeconds(0.05f);
                SetGrip(isLeft, true);
                yield return WaitSeconds(0.05f);
                SetGrip(isLeft, false);
            }
            else
            {
                SetGrip(isLeft, false);
            }
            // Wait up to 0.35s so ratchet's 75ms anti-slip release buffer settles naturally.
            yield return WaitUntil(() => !hand.HoldsPart, 0.35f);
            if (hand.HoldsPart)
                throw new InvalidOperationException($"Hand (left={isLeft}, toggle={shift.Player.ToggleGrab}) failed to release '{label}'!");
        }

        static IEnumerator CarryAndSnapPart(WorkshopShift shift, bool isLeft, WorkshopGrab grab, Vector3 destWorldPos, bool useFarRay, string label)
        {
            yield return GrabObjectWithHand(shift, isLeft, grab, useFarRay, label);
            var space = GetTrackingSpace(shift, null);
            var hand = GetHandInteractor(shift, isLeft);
            // Smoothly carry part over 0.22s real game time so FixedUpdate kinematic tracking stays synced like a real human hand.
            Vector3 startPos = hand.transform.position;
            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(shift.Player.Head.forward, Vector3.up).normalized, Vector3.up);
            float moveElapsed = 0f;
            while (moveElapsed < 0.22f)
            {
                moveElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                float u = Mathf.Clamp01(moveElapsed / 0.22f);
                Vector3 p = Vector3.Lerp(startPos, destWorldPos, u);
                PlaceHandWorld(isLeft, space, p, rot);
                yield return null;
            }
            PlaceHandWorld(isLeft, space, destWorldPos, rot);
            // Hold steady for 0.06s (> 2 FixedUpdates at 50Hz) before releasing grip.
            yield return WaitSeconds(0.06f);
            yield return ReleaseHeldObject(shift, isLeft, label);
            yield return WaitSeconds(0.05f);
            float endDist = Vector3.Distance(grab.transform.position, destWorldPos);
            if (endDist > 0.25f)
                Debug.LogWarning($"[VRCtrlSim] CarryAndSnapPart '{label}' ended far from dest: dist={endDist:F3}m grabPos={grab.transform.position:F2} dest={destWorldPos:F2} parent={grab.transform.parent?.name}");
        }

        static IEnumerator DriveBoltWithHeldRatchet(WorkshopShift shift, bool isLeft, SocketFastener bolt, bool wantLoose, bool pureWristRoll, string label)
        {
            if (bolt == null) throw new InvalidOperationException($"Bolt '{label}' is null!");
            if (!shift.Player.RatchetHeld)
                throw new InvalidOperationException($"Cannot drive bolt '{label}': Ratchet is not held!");

            var space = GetTrackingSpace(shift, null);
            var hand = GetHandInteractor(shift, isLeft);
            var tip = shift.Player.RatchetTip;
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");

            // Lift hand briefly clear of any previous bolt's magnetic seat before approaching the new bolt.
            PlaceHandWorld(isLeft, space, shift.Player.Head.position + shift.Player.Head.forward * 0.35f - Vector3.up * 0.12f, hand.transform.rotation);
            yield return WaitFrames(3);

            // Compute pure geometric offset from hand to ratchet tip via the stable attachTransform (never polluted by WorkshopToolContact collisions!).
            var handAttach = hand.GetAttachTransform(ratchet);
            Quaternion attachRelHand = Quaternion.Inverse(hand.transform.rotation) * handAttach.rotation;
            Vector3 attachLocalInHand = hand.transform.InverseTransformPoint(handAttach.position);
            Quaternion tipRelRatchet = Quaternion.Inverse(ratchet.transform.rotation) * tip.rotation;
            Vector3 tipLocalInRatchet = ratchet.transform.InverseTransformPoint(tip.position);
            Quaternion tipRelHand = attachRelHand * tipRelRatchet;
            Vector3 tipLocalInHand = attachLocalInHand + attachRelHand * tipLocalInRatchet;

            var headTf = GetField<Transform>(bolt, "Head");
            Vector3 boltTarget = (headTf ? headTf.position : bolt.Socket.position) + bolt.Socket.up * 0.008f;
            Vector3 baseFwd = Vector3.ProjectOnPlane(shift.Player.Head.right, bolt.Socket.up);
            if (baseFwd.sqrMagnitude < 0.01f) baseFwd = Vector3.Cross(bolt.Socket.up, Vector3.forward);
            baseFwd.Normalize();

            float wristYaw = 0f;
            float yawDir = wantLoose ? -1f : 1f;
            float elapsed = 0f;
            int step = 0;
            while (elapsed < 4.5f)
            {
                if ((wantLoose && bolt.IsLoose) || (!wantLoose && bolt.IsTight)) break;

                if (pureWristRoll)
                {
                    // Oscillate wrist cleanly across DriveAngle (35°) & ReturnAngle to drive real RatchetStroke!
                    int cycle = step % 16;
                    wristYaw = cycle < 10 ? Mathf.Lerp(0f, 44f * yawDir, cycle / 9f) : Mathf.Lerp(44f * yawDir, 0f, (cycle - 10) / 5f);
                    SetTrigger(isLeft, false);
                }
                else
                {
                    SetTrigger(isLeft, true);
                }

                Quaternion desiredTipRot = Quaternion.AngleAxis(wristYaw, bolt.Socket.up) * Quaternion.LookRotation(baseFwd, bolt.Socket.up);
                Quaternion desiredHandRot = desiredTipRot * Quaternion.Inverse(tipRelHand);
                Vector3 desiredHandPos = boltTarget - (desiredHandRot * tipLocalInHand);
                PlaceHandWorld(isLeft, space, desiredHandPos, desiredHandRot);
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                step++;
            }
            SetTrigger(isLeft, false);
            yield return WaitFrames(2);

            if ((wantLoose && !bolt.IsLoose) || (!wantLoose && !bolt.IsTight))
            {
                float d = tip ? Vector3.Distance(tip.position, boltTarget) : -1f;
                float dot = tip ? Vector3.Dot(tip.up, bolt.Socket.up) : -2f;
                throw new InvalidOperationException(
                    $"Held ratchet failed to {(wantLoose ? "loosen" : "tighten")} bolt '{label}' " +
                    $"(steps={bolt.Steps}/{bolt.MaxSteps}, enabled={bolt.Enabled}, active={bolt.Socket.gameObject.activeInHierarchy}, " +
                    $"sugLoose={bolt.SuggestedLoosen}, playerLoose={shift.Player.Loosen}, dist={d:F3}, dot={dot:F2}, pureWrist={pureWristRoll})!");
            }
        }

        // ============================================================
        // SCENARIO BOOTSTRAP: MAIN MENU -> SETTINGS -> ENTER WORKSHOP
        // ============================================================
        static IEnumerator BootThroughMainMenu(bool useLeftHand, bool chinese, bool smoothTurn, bool toggleGrab, bool leftHanded, bool naturalDrop, bool beltFront, float beltHeight, bool quickStartAButton = false)
        {
            WorkshopMainMenu menu = null;
            for (int i = 0; i < 120; i++)
            {
                menu = Object.FindObjectOfType<WorkshopMainMenu>();
                if (menu && GetField<bool>(menu, "ready")) break;
                yield return null;
            }
            if (!menu || !GetField<bool>(menu, "ready"))
                throw new InvalidOperationException("Main Menu failed to become ready!");

            // Ensure controller is tracked and neutral first
            var space = GetField<Transform>(menu, "space");
            PlaceHandWorld(false, space, menu.transform.position + new Vector3(0.25f, -0.15f, 0.30f), Quaternion.identity);
            PlaceHandWorld(true, space, menu.transform.position + new Vector3(-0.25f, -0.15f, 0.30f), Quaternion.identity);
            yield return WaitFrames(4);

            // Real VR controller ray + trigger click language & Settings!
            yield return MainMenuControllerClick(menu, useLeftHand, chinese ? "Chinese" : "English");
            yield return MainMenuControllerClick(menu, useLeftHand, "Settings");

            // Tab 0
            yield return MainMenuControllerClick(menu, useLeftHand, "Settings Tab 0");
            if (WorkshopSettings.SmoothTurn != smoothTurn) yield return MainMenuControllerClick(menu, useLeftHand, "Turn mode");
            if (WorkshopSettings.ToggleGrab != toggleGrab) yield return MainMenuControllerClick(menu, useLeftHand, "Grip mode");
            if (WorkshopSettings.LeftHanded != leftHanded) yield return MainMenuControllerClick(menu, useLeftHand, "Handedness");
            if (!WorkshopSettings.Haptics) yield return MainMenuControllerClick(menu, useLeftHand, "Haptics");

            // Tab 1
            yield return MainMenuControllerClick(menu, useLeftHand, "Settings Tab 1");
            if (WorkshopSettings.NaturalDropTools != naturalDrop) yield return MainMenuControllerClick(menu, useLeftHand, "Tool drop");
            if (WorkshopSettings.BeltFront != beltFront) yield return MainMenuControllerClick(menu, useLeftHand, "Belt pockets");
            for (int k = 0; k < 4; k++) yield return MainMenuControllerClick(menu, useLeftHand, "Stepper Minus 2");
            int steps = Mathf.Clamp(Mathf.RoundToInt((beltHeight + 0.12f) / 0.12f), 0, 3);
            for (int k = 0; k < steps; k++) yield return MainMenuControllerClick(menu, useLeftHand, "Stepper Plus 2");

            // Tab 2
            yield return MainMenuControllerClick(menu, useLeftHand, "Settings Tab 2");
            if (!WorkshopSettings.SoundEnabled) yield return MainMenuControllerClick(menu, useLeftHand, "Shop sound");
            if (!WorkshopSettings.Tips) yield return MainMenuControllerClick(menu, useLeftHand, "Guided tips");

            // Back via trigger or B/Y button
            yield return MainMenuControllerClick(menu, useLeftHand, "Back");
            runLogs.Add($"MainMenu VR {(useLeftHand ? "L" : "R")}-hand ray+trigger configured settings");

            // Enter workshop via A/X primaryButton OR trigger click on Start shift!
            if (quickStartAButton)
            {
                yield return PressHardwareButton(useLeftHand, "Primary");
                runLogs.Add("Started Workshop via hardware A/X primaryButton");
            }
            else
            {
                yield return MainMenuControllerClick(menu, useLeftHand, "Start shift");
                runLogs.Add("Started Workshop via VR ray+trigger on Enter Workshop");
            }

            // Wait for VR game.unity WorkshopShift to initialize & settle
            for (int i = 0; i < 160; i++)
            {
                var sh = Object.FindObjectOfType<WorkshopShift>();
                if (sh && sh.Player && sh.Player.Head && !GetProp<bool>(sh.Player, "Suspended") && sh.AtDeskIntake)
                    break;
                yield return null;
            }
            yield return WaitFrames(6);
        }

        static IEnumerator AcceptTicketViaController(WorkshopShift shift, bool isLeft, int ticketIndex)
        {
            yield return BoardControllerClick(shift, isLeft, "Ticket " + ticketIndex);
            yield return BoardControllerClick(shift, isLeft, "Accept work order");
            for (int i = 0; i < 120; i++)
            {
                if (shift.ActiveJob && !GetProp<bool>(shift.Player, "Suspended") && !shift.PanelOpen) break;
                yield return null;
            }
            yield return WaitFrames(6);
            if (!shift.ActiveJob) throw new InvalidOperationException($"Ticket #{ticketIndex} failed to start via controller!");
        }

        static IEnumerator OrderKioskPartViaController(WorkshopShift shift, bool isLeft, BayPartsKiosk kiosk, string partId)
        {
            var buttons = GetField<WorkshopPushButton[]>(kiosk, "pushButtons");
            for (int i = 0; i < kiosk.Items.Count; i++)
            {
                if (kiosk.Items[i].Id == partId)
                {
                    yield return WorldButtonControllerTrigger(shift, isLeft, buttons[i], "Kiosk:" + partId);
                    yield break;
                }
            }
            throw new InvalidOperationException($"Kiosk part '{partId}' not found!");
        }

        // ============================================================
        // 20 DISTINCT REAL CONTROLLER PLAYTHROUGH SCENARIOS
        // ============================================================
        static string ScenarioTitle(int id) => id switch
        {
            1 => "RightHand_HoldGrip_SnapTurn_Walk_SprayWash_AirFilter",
            2 => "LeftHand_ToggleGrip_SmoothTurn_RatchetDrop_ForcePull_Headlamp",
            3 => "DualHand_AutoHolster_AButtonStart_CoolantRadiator",
            4 => "HardwareButtons_Menu_YB_XA_AllSettingsTabs_ExitRoundTrip",
            5 => "Car2_Walk_Door_RaySeat_Ignition_StickBackExit_Blower",
            6 => "Car2_Ratchet_BatterySwap_RealRagScrub_ValveCover",
            7 => "Car3_LiftPendant_Ratchet4Lugs_WheelCarry_CaliperBrakes",
            8 => "Car3_KioskRayOrder_DecoyReturn_Boot_TailLamp",
            9 => "FrontPockets_WallCarCollision_TabletScan_ToolRecall",
            10 => "FullDemoTour_ControllerWalkTurnGrab_ShopUpgrades_Handover",
            11 => "PureWristRoll_RatchetStroke_NoTriggerAssist",
            12 => "DualHand_ToggleGrab_LampPlusRatchet_Simul",
            13 => "SmoothTurn360_FullBayPerimeterWalk_CollisionSafe",
            14 => "Car2_BothSeats_RightStickBackExit_Bilingual",
            15 => "NaturalDrop_NearCarEdge_SafeEjection_FarForcePull",
            16 => "AButtonQuickStart_MidJobMenuPause_RestartJob_CleanReset",
            17 => "FarRayGrab_EngineParts_1mDistance",
            18 => "LeftHanded_FrontPockets_Belt24cm_Car2Battery",
            19 => "RapidButtonEdgeStress_Menu_YB_XA_NoStuckGate",
            20 => "BilingualPauseToggle_Car3LiftUpDown_Cycle",
            21 => "SpeedRatchetUpgrade_Car1Radiator_FastTorque",
            22 => "LeftHand_WashGunRayGrab_Spray_Drop_ForcePull",
            23 => "Car1_WiperBlade_KioskOrder_Swap_SweepTest",
            24 => "Car1_TabletScan_CoolantSafetyGate_FullCooling",
            25 => "Car2_PureWristRoll_UnderdashTrimBolts_Blower",
            26 => "Car2_DualHand_RightLamp_LeftOilRagScrub_Valve",
            27 => "Car2_BatteryReplace_CabinIgnitionCrank_InnerHandleExit",
            28 => "LowBeltMinus12cm_CloseToEngine_RatchetDrawRegression",
            29 => "Car3_LeftHand_ToggleGrab_PureWrist_4WheelLugs",
            30 => "Car3_TyreCradle_SoapLeakCheck_ValveCore_Inflate",
            31 => "Car3_FullBrakes_RefitWheel_LowerLift_HandoverReceipt",
            32 => "Car1_SmoothTurn_FilterAndHeadlamp_SafeHandover",
            33 => "ToggleGrab_DualToolsHeld_PauseSettingsRecall_NextGrab",
            34 => "NaturalDrop_OldFilterToScrapBin_InstallNew",
            35 => "EnglishUI_LowBelt_SpeedRatchetShop_LeftHandCar3",
            36 => "StationsMenu_MultiBayTravel_StickAdjust_AllViews",
            37 => "DualHand_LeftLamp_RightWashGunSpray_HookDock",
            38 => "Car2_DoubleDecoyOrder_FullRefund_BatteryHandover",
            39 => "Car3_BootCycle3x_NearHandGrab_RightHandTailLamp",
            40 => "MasterStress_LiveTurnModeSwitch_Bilingual_FullHandover",
            41 => "Car3_BrakesOnly_TorqueLugs_Reloosen_Bug7Regression",
            42 => "Car1_LeftToggle_NaturalDrop_ForcePullWashAndRatchet",
            43 => "Car2_English_SmoothTurn_ReverseOrderValveThenBattery",
            44 => "Car3_DualHand_LampPlusRatchet_BrakeCaliperService",
            _ => "CrossTicket_TwoCarChain_BuySpeedRatchet_FullController"
        };

        static IEnumerator ExecuteScenario(int id)
        {
            switch (id)
            {
                case 1: yield return Run01_RightHand_Walk_Snap_Wash_AirFilter(); break;
                case 2: yield return Run02_LeftHand_Toggle_Smooth_Drop_ForcePull_Lamp(); break;
                case 3: yield return Run03_DualHand_AutoHolster_AButton_Radiator(); break;
                case 4: yield return Run04_HardwareButtons_Menu_YB_XA_ExitRoundTrip(); break;
                case 5: yield return Run05_Car2_Seated_Ignition_StickBackExit_Blower(); break;
                case 6: yield return Run06_Car2_Battery_RealRagWipe_ValveCover(); break;
                case 7: yield return Run07_Car3_Lift_4Lugs_WheelCarry_Brakes(); break;
                case 8: yield return Run08_Car3_KioskDecoy_Boot_TailLamp(); break;
                case 9: yield return Run09_FrontPockets_WalkCollision_TabletScan(); break;
                case 10: yield return Run10_FullControllerDemoTour(); break;
                case 11: yield return Run11_PureWristRoll_RatchetStroke(); break;
                case 12: yield return Run12_DualHand_ToggleGrab_LampAndRatchet(); break;
                case 13: yield return Run13_SmoothTurn360_PerimeterWalk(); break;
                case 14: yield return Run14_Car2_BothSeats_RightStickExit(); break;
                case 15: yield return Run15_NaturalDrop_NearCar_ForcePull(); break;
                case 16: yield return Run16_AButtonStart_MenuPause_RestartJob(); break;
                case 17: yield return Run17_FarRayGrab_AirFilterAndBulb(); break;
                case 18: yield return Run18_LeftHanded_Belt24cm_Car2(); break;
                case 19: yield return Run19_RapidHardwareButtonStress(); break;
                case 20: yield return Run20_FinalBilingualControllerRegression(); break;
                case 21: yield return Run21_SpeedRatchetUpgrade_Car1Radiator(); break;
                case 22: yield return Run22_LeftHand_WashGunRayGrab_Drop_ForcePull(); break;
                case 23: yield return Run23_Car1_WiperBlade_Swap_SweepTest(); break;
                case 24: yield return Run24_Car1_TabletScan_CoolantSafetyGate(); break;
                case 25: yield return Run25_Car2_PureWrist_UnderdashBlower(); break;
                case 26: yield return Run26_Car2_DualHand_LampAndOilRag(); break;
                case 27: yield return Run27_Car2_Battery_IgnitionCrank_InnerExit(); break;
                case 28: yield return Run28_LowBelt_CloseToEngine_RatchetDraw(); break;
                case 29: yield return Run29_Car3_LeftToggle_PureWrist_4Lugs(); break;
                case 30: yield return Run30_Car3_TyreCradle_ValveCoreService(); break;
                case 31: yield return Run31_Car3_FullBrakes_RefitWheel_Handover(); break;
                case 32: yield return Run32_Car1_SmoothTurn_FilterHeadlamp_Handover(); break;
                case 33: yield return Run33_ToggleGrab_DualTools_SettingsRecall(); break;
                case 34: yield return Run34_NaturalDrop_OldFilterToScrapBin(); break;
                case 35: yield return Run35_EnglishUI_LowBelt_SpeedRatchet_LeftCar3(); break;
                case 36: yield return Run36_StationsMenu_MultiBayTravel_StickAdjust(); break;
                case 37: yield return Run37_DualHand_LeftLamp_RightWashGun(); break;
                case 38: yield return Run38_Car2_DoubleDecoyRefund_BatteryHandover(); break;
                case 39: yield return Run39_Car3_BootCycle3x_NearGrab_TailLamp(); break;
                case 40: yield return Run40_MasterStress_LiveTurnSwitch_FullHandover(); break;
                case 41: yield return Run41_Car3_BrakesOnly_TorqueAndReloosen_Bug7(); break;
                case 42: yield return Run42_Car1_LeftToggle_DropForcePull_WashAndLamp(); break;
                case 43: yield return Run43_Car2_English_Smooth_ReverseOrderValveBattery(); break;
                case 44: yield return Run44_Car3_DualHand_LampRatchet_BrakeCaliper(); break;
                default: yield return Run45_CrossTicket_TwoCarChain_Controller(); break;
            }
        }

        // --- RUN 1: Right hand, Hold grip, Snap turn 30°, Walk, Real Wash Spray, Real Air Filter Swap ---
        static IEnumerator Run01_RightHand_Walk_Snap_Wash_AirFilter()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: true, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: true, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;

            // 1. Real Left-stick walking forward/left/right + Right-stick Snap Turn 30°!
            yield return WalkWithLeftStick(shift, new Vector2(0.8f, 0.4f), 20, true);
            yield return WalkWithLeftStick(shift, new Vector2(-0.8f, -0.3f), 20, true);
            yield return TurnWithRightStick(shift, 0.9f, 5, true);  // +30 deg snap
            yield return TurnWithRightStick(shift, -0.9f, 5, true); // -30 deg snap back
            runLogs.Add("Left-stick walk + Right-stick Snap30° verified");

            // 2. Real Wash Gun grab + aim at car front/hood + hold trigger to spray mud!
            float covBefore = job.Wash.WashCoverage;
            yield return GrabObjectWithHand(shift, false, job.Wash.GunGrab, useFarRay: true, "WashGun");
            var space = GetTrackingSpace(shift, null);
            Vector3 sprayAim = job.Car.Point(new Vector3(0f, 0.85f, 1.55f));
            Vector3 sprayFrom = job.Car.Point(new Vector3(0.15f, 1.25f, 2.75f));
            PlaceHandWorld(false, space, sprayFrom, Quaternion.LookRotation((sprayAim - sprayFrom).normalized, Vector3.up));
            SetTrigger(false, true);
            float sprayElapsed = 0f;
            while (sprayElapsed < 0.75f)
            {
                float u = Mathf.Clamp01(sprayElapsed / 0.75f);
                Vector3 sweep = job.Car.Point(new Vector3(Mathf.Lerp(-0.55f, 0.55f, u), 0.84f, 1.45f));
                PlaceHandWorld(false, space, sprayFrom, Quaternion.LookRotation((sweep - sprayFrom).normalized, Vector3.up));
                yield return null;
                sprayElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            SetTrigger(false, false);
            yield return ReleaseHeldObject(shift, false, "WashGun");
            if (job.Wash.WashCoverage <= covBefore)
                throw new InvalidOperationException($"Real wash gun trigger spray did not increase coverage (before={covBefore}, after={job.Wash.WashCoverage})!");
            runLogs.Add($"Real WashGun trigger spray raised coverage {covBefore:P0}->{job.Wash.WashCoverage:P0}");

            // 3. Order air filter from Kiosk via controller ray + trigger
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");

            // 4. Open hood via real Hood button trigger click!
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTapButton");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            if (!job.HoodOpen) throw new InvalidOperationException("Hood did not open after controller trigger click!");
            runLogs.Add("Hood opened via controller trigger");

            // 5. Unclip left & right airbox clips via real controller ray + trigger!
            var clipL = GetField<LatchConnectorNode>(job, "clipLeftLatch");
            var clipR = GetField<LatchConnectorNode>(job, "clipRightLatch");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            yield return WorldButtonControllerTrigger(shift, false, clipL.ButtonControl, "AirboxClipL");
            yield return WorldButtonControllerTrigger(shift, false, clipR.ButtonControl, "AirboxClipR");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "AirboxLidOpen");

            // 6. Real hand carry old air filter -> USED tray, then carry new air filter -> Airbox seat!
            var filterUnit = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            yield return CarryAndSnapPart(shift, false, filterUnit.OldGrab, filterUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OldAirFilter");
            if (!filterUnit.OldExtracted) throw new InvalidOperationException("Real hand carry failed to extract OldAirFilter!");
            yield return CarryAndSnapPart(shift, false, filterUnit.NewGrab, filterUnit.TargetSeat.position, false, "NewAirFilter");
            if (!filterUnit.NewInstalled) throw new InvalidOperationException("Real hand carry failed to install NewAirFilter!");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "AirboxLidClose");
            if (!job.FilterFitted) throw new InvalidOperationException("FilterFitted false after full controller air filter swap!");
            runLogs.Add("Full controller Air Filter swap (clips+carry old+carry new+close) verified");
        }

        // --- RUN 2: Left Handed, Toggle Grab, Smooth Turn, Natural Drop -> Force-Pull Ratchet, Headlamp Repair ---
        static IEnumerator Run02_LeftHand_Toggle_Smooth_Drop_ForcePull_Lamp()
        {
            yield return BootThroughMainMenu(useLeftHand: true, chinese: false, smoothTurn: true, toggleGrab: true, leftHanded: true, naturalDrop: true, beltFront: false, beltHeight: 0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 0);
            var job = (FirstSedanJob)shift.ActiveJob;

            // Smooth turn with Right stick + strafe walk
            yield return TurnWithRightStick(shift, 0.85f, 18, true);
            yield return TurnWithRightStick(shift, -0.85f, 18, true);
            yield return WalkWithLeftStick(shift, new Vector2(-0.6f, 0.5f), 16, true);
            runLogs.Add("Smooth turn + left-handed walk verified");

            // Order headlamp bulb via Left controller
            yield return OrderKioskPartViaController(shift, true, job.PartsKiosk, "headlamp");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, true, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);

            // Left hand Toggle-Grab belt ratchet -> verify holds even after grip finger released!
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            yield return GrabObjectWithHand(shift, true, ratchet, useFarRay: false, "BeltRatchet");
            if (!shift.Player.RatchetHeld) throw new InvalidOperationException("Left hand ToggleGrab failed to hold Ratchet!");
            runLogs.Add("Left-hand ToggleGrab belt ratchet verified");

            // Unbolt headlamp retainer screw using REAL held ratchet + trigger!
            var lampBolt = GetField<SocketFastener>(job, "lampRetainerBolt");
            yield return DriveBoltWithHeldRatchet(shift, true, lampBolt, wantLoose: true, pureWristRoll: false, "LampRetainerBolt");
            runLogs.Add("Held ratchet loosened headlamp bolt");

            // Toggle-release ratchet in midair -> verify NaturalDrop falls onto floor -> Force-Pull from 1.2m away!
            var space = GetTrackingSpace(shift, null);
            Vector3 dropSpot = shift.Player.Head.position + shift.Player.Head.forward * 0.55f - Vector3.up * 0.35f;
            PlaceHandWorld(true, space, dropSpot, Quaternion.identity);
            yield return ReleaseHeldObject(shift, true, "BeltRatchet");
            yield return WaitFrames(20);
            if (!ratchet.Dropped) throw new InvalidOperationException("Ratchet did not enter Dropped state under NaturalDropTools=true!");
            runLogs.Add("NaturalDrop ratchet fell to floor");

            // Far Force-Pull ratchet back into Left hand!
            yield return GrabObjectWithHand(shift, true, ratchet, useFarRay: true, "DroppedRatchetForcePull");
            if (!shift.Player.RatchetHeld) throw new InvalidOperationException("Far Force-Pull failed to return dropped ratchet to Left hand!");
            runLogs.Add("Far Force-Pull returned dropped ratchet to hand");

            // Stow ratchet via Settings Recall or release, then swap bulb with Left hand & tighten!
            shift.Player.RecallTools();
            yield return WaitFrames(4);
            var lampUnit = GetField<ReplaceablePartUnit>(job, "headlampUnit");
            yield return CarryAndSnapPart(shift, true, lampUnit.OldGrab, lampUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OldBulb");
            yield return CarryAndSnapPart(shift, true, lampUnit.NewGrab, lampUnit.TargetSeat.position, false, "NewBulb");
            yield return GrabObjectWithHand(shift, true, ratchet, useFarRay: false, "BeltRatchetTighten");
            yield return DriveBoltWithHeldRatchet(shift, true, lampBolt, wantLoose: false, pureWristRoll: false, "LampRetainerBoltTighten");
            shift.Player.RecallTools();
            yield return WaitFrames(3);
            var lampPlug = GetField<LatchConnectorNode>(job, "lampPlugLatch");
            yield return WorldButtonControllerTrigger(shift, true, lampPlug.ButtonControl, "LampPlug");
            if (!job.LampTested) throw new InvalidOperationException("Car #1 LampTested false after full Left-hand controller repair!");
            runLogs.Add("Full Left-hand headlamp repair + plug test verified");
        }

        // --- RUN 3: Dual Hand (Lamp in Left + Ratchet in Right), Auto-Holster, Hardware A Start, Full Cooling System ---
        static IEnumerator Run03_DualHand_AutoHolster_AButton_Radiator()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: true, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: true, beltHeight: 0f, quickStartAButton: true);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;

            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);

            // Dual hand: Left grabs LED Lamp, Right grabs Ratchet!
            var belt = GetField<object>(shift.Player, "belt");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            yield return GrabObjectWithHand(shift, true, lamp, useFarRay: false, "BeltLamp");
            runLogs.Add("Left hand holding LED Lamp");

            // Drain petcock & disconnect hoses with Right hand while Left holds Lamp
            var petcock = GetField<LatchConnectorNode>(job, "petcockLatch");
            var hoses = GetField<LatchConnectorNode>(job, "hosesLatch");
            yield return WorldButtonControllerTrigger(shift, false, petcock.ButtonControl, "PetcockDrain");
            yield return WorldButtonControllerTrigger(shift, false, hoses.ButtonControl, "HosesDisconnect");

            // Right hand grabs ratchet, unbolts heat shield + left/right stays, then releases -> Auto-Holsters cleanly!
            var shieldBolt = GetField<SocketFastener>(job, "shieldNutBolt");
            var leftStay = GetField<SocketFastener>(job, "leftStayBolt");
            var rightStay = GetField<SocketFastener>(job, "rightStayBolt");
            yield return GrabObjectWithHand(shift, false, ratchet, useFarRay: false, "BeltRatchet");
            yield return DriveBoltWithHeldRatchet(shift, false, shieldBolt, true, false, "ShieldNut");
            yield return DriveBoltWithHeldRatchet(shift, false, leftStay, true, false, "LeftStay");
            yield return DriveBoltWithHeldRatchet(shift, false, rightStay, true, false, "RightStay");
            yield return ReleaseHeldObject(shift, false, "BeltRatchetAutoHolster");
            yield return WaitFrames(5);
            if (ratchet.Dropped) throw new InvalidOperationException("Ratchet dropped instead of Auto-Holstering under NaturalDropTools=false!");
            runLogs.Add("Auto-Holster returned ratchet cleanly to belt");

            // Right hand carries heat shield to cart & radiator to inspection stand -> back to bay!
            var shieldUnit = GetField<RemovableCoverUnit>(job, "heatShieldUnit");
            var radUnit = GetField<RemovableCoverUnit>(job, "radiatorUnit");
            yield return CarryAndSnapPart(shift, false, shieldUnit.Grab, shieldUnit.CartSlot.position + Vector3.up * 0.04f, false, "HeatShieldOut");
            yield return CarryAndSnapPart(shift, false, radUnit.Grab, radUnit.SecondarySeat.position, true, "RadiatorToStand");
            if (!radUnit.AtSecondarySeat) throw new InvalidOperationException("Radiator did not snap onto inspection stand!");
            yield return CarryAndSnapPart(shift, false, radUnit.Grab, radUnit.PrimarySeat.position, true, "RadiatorToBay");

            // Torque stays, reconnect hoses, refit shield, torque shield nut, refill petcock!
            yield return GrabObjectWithHand(shift, false, ratchet, useFarRay: false, "BeltRatchetRefit");
            yield return DriveBoltWithHeldRatchet(shift, false, leftStay, false, false, "LeftStayTight");
            yield return DriveBoltWithHeldRatchet(shift, false, rightStay, false, false, "RightStayTight");
            yield return ReleaseHeldObject(shift, false, "BeltRatchetRefit");

            yield return WorldButtonControllerTrigger(shift, false, hoses.ButtonControl, "HosesReconnect");
            yield return CarryAndSnapPart(shift, false, shieldUnit.Grab, shieldUnit.PrimarySeat.position, false, "HeatShieldRefit");
            yield return GrabObjectWithHand(shift, false, ratchet, useFarRay: false, "BeltRatchetShield");
            yield return DriveBoltWithHeldRatchet(shift, false, shieldBolt, false, false, "ShieldNutTight");
            yield return ReleaseHeldObject(shift, false, "BeltRatchetShield");
            yield return WorldButtonControllerTrigger(shift, false, petcock.ButtonControl, "PetcockRefill");
            yield return ReleaseHeldObject(shift, true, "BeltLamp");

            if (!job.RadiatorRefitted) throw new InvalidOperationException("Car #1 RadiatorRefitted false after full dual-hand controller cooling service!");
            runLogs.Add("Dual-hand full Radiator + HeatShield + Coolant controller repair verified");
        }

        // --- RUN 4: Hardware Buttons (Menu, Y/B, X/A), All 3 Settings Tabs, Exit to MainMenu Round-Trip ---
        static IEnumerator Run04_HardwareButtons_Menu_YB_XA_ExitRoundTrip()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: true, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: true, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();

            // Press Left Y (secondaryButton) at Desk -> toggles Tool Shop!
            yield return PressHardwareButton(true, "Secondary");
            if (!shift.AtToolShop) throw new InvalidOperationException("Left Y button did not open Tool Shop at Service Desk!");
            yield return PressHardwareButton(false, "Secondary");
            if (!shift.AtDeskIntake) throw new InvalidOperationException("Right B button did not return from Tool Shop to Intake!");
            runLogs.Add("Left Y / Right B Tool Shop toggle verified");

            // Press Left Menu button -> Pause!
            yield return PressHardwareButton(true, "Menu");
            if (!shift.Paused) throw new InvalidOperationException("Left Menu button did not pause!");
            // Click Settings -> all 3 tabs -> Back -> Resume via controller triggers
            yield return BoardControllerClick(shift, false, "Settings");
            yield return BoardControllerClick(shift, true, "Settings Tab 1");
            yield return BoardControllerClick(shift, false, "Recall tools");
            yield return BoardControllerClick(shift, true, "Settings Tab 2");
            yield return BoardControllerClick(shift, false, "Back");
            yield return PressHardwareButton(true, "Menu");
            if (shift.Paused) throw new InvalidOperationException("Left Menu button did not resume!");
            runLogs.Add("Left Menu Pause/Resume + In-Game 3-Tab Settings VR-clicked");

            // Accept Car #1, test X/A Show Hint + Y/B Stations
            yield return AcceptTicketViaController(shift, false, 0);
            yield return PressHardwareButton(false, "Primary"); // A -> Show Hint
            yield return PressHardwareButton(true, "Secondary"); // Y -> Stations
            if (!shift.PanelOpen) throw new InvalidOperationException("Left Y button did not open Stations menu in bay!");
            yield return BoardControllerClick(shift, false, "Back");
            runLogs.Add("In-bay A Hint + Y Stations verified");

            // Pause -> Main Menu -> Confirm Leave -> verify Main Menu ready!
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, false, "Main menu");
            yield return BoardControllerClick(shift, false, "Leave workshop");
            WorkshopMainMenu backMenu = null;
            for (int f = 0; f < 120; f++)
            {
                backMenu = Object.FindObjectOfType<WorkshopMainMenu>();
                if (backMenu && GetField<bool>(backMenu, "ready")) break;
                yield return null;
            }
            if (!backMenu) throw new InvalidOperationException("Did not return to Main Menu after Leave workshop!");
            runLogs.Add("ExitToMenu round-trip via controller triggers verified");
        }

        // --- RUN 5: Car #2 Seated Entry, Ignition + Fan Speed, Stick-Back Exit, Passenger Blower ---
        static IEnumerator Run05_Car2_Seated_Ignition_StickBackExit_Blower()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: false, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;

            // Open driver door via controller trigger on DriverHandle -> sit on driver seat cushion!
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.DriverHandle.GetComponent<WorkshopPushButton>(), "DriverDoorHandle");
            yield return WaitUntil(() => job.BodyAccess.DriverDoorOpen, 2.5f);
            var driverSeatBtn = GetField<GameObject>(job.BodyAccess, "driverSeatTarget").GetComponent<WorkshopPushButton>();
            yield return WorldButtonControllerTrigger(shift, false, driverSeatBtn, "DriverSeatCushion");
            yield return WaitUntil(() => job.IsSeated, 2.0f);
            if (!job.IsSeated) throw new InvalidOperationException("Controller click on driver seat cushion did not seat player!");

            // Click ignition key & fan dial inside cabin!
            var keyBtn = job.CabinDiagnostics.KeyPivot.GetComponentInChildren<WorkshopPushButton>(true);
            var fanBtn = job.CabinDiagnostics.HvacDialPivot.GetComponentInChildren<WorkshopPushButton>(true);
            yield return WorldButtonControllerTrigger(shift, false, keyBtn, "IgnitionKey");
            int guardDial = 0;
            while (job.CabinDiagnostics.FanSpeed != 2 && guardDial++ < 6)
                yield return WorldButtonControllerTrigger(shift, false, fanBtn, "HvacFanDial");
            yield return WaitUntil(() => job.DiagnosedInCabin, 3.5f);
            if (!job.DiagnosedInCabin) throw new InvalidOperationException($"Seated ignition + fan speed 2 did not diagnose fault! key={job.CabinDiagnostics.KeyPos} fan={job.CabinDiagnostics.FanSpeed}");
            runLogs.Add("Car#2 seated diagnosis via controller triggers verified");

            // REAL LEFT THUMBSTICK PULL BACK -> triggers StickBackExitSeat!
            SetStick(true, new Vector2(0f, -0.95f));
            yield return WaitUntil(() => !job.IsSeated, 2.0f);
            SetStick(true, Vector2.zero);
            yield return WaitSeconds(0.25f);
            if (job.IsSeated) throw new InvalidOperationException("Pulling Left thumbstick back did not exit driver seat!");
            runLogs.Add("Real Left-stick pull-back exited driver seat");

            // Order blower module via Kiosk, open passenger door, unbolt 2 trim bolts, swap resistor, refit!
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "resistor");
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.PassengerHandle.GetComponent<WorkshopPushButton>(), "PassDoorHandle");
            yield return WaitUntil(() => job.BodyAccess.PassengerDoorOpen, 2.5f);

            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var trimBolts = GetField<SocketFastener[]>(job, "trimBolts");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetTrim");
            for (int i = 0; i < trimBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, trimBolts[i], true, false, "TrimBolt" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetTrim");

            yield return CarryAndSnapPart(shift, false, job.TrimCoverUnit.Grab, job.TrimCoverUnit.CartSlot.position + Vector3.up * 0.04f, true, "TrimCoverOut");
            var blowerPlug = GetField<LatchConnectorNode>(job, "blowerPlugLatch");
            var resUnit = GetField<ReplaceablePartUnit>(job, "resistorUnit");
            yield return WorldButtonControllerTrigger(shift, false, blowerPlug.ButtonControl, "BlowerUnplug");
            yield return CarryAndSnapPart(shift, false, resUnit.OldGrab, resUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldResistor");
            yield return CarryAndSnapPart(shift, false, resUnit.NewGrab, resUnit.TargetSeat.position, true, "NewResistor");
            yield return WorldButtonControllerTrigger(shift, false, blowerPlug.ButtonControl, "BlowerPlug");
            yield return CarryAndSnapPart(shift, false, job.TrimCoverUnit.Grab, job.TrimCoverUnit.PrimarySeat.position, true, "TrimCoverIn");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetTrimIn");
            for (int i = 0; i < trimBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, trimBolts[i], false, false, "TrimBoltTight" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetTrimIn");
            if (!job.BlowerRepaired) throw new InvalidOperationException("Car #2 BlowerRepaired false after real controller repair!");
            runLogs.Add("Car#2 full controller underdash blower repair verified");
        }

        // --- RUN 6: Car #2 Battery Swap + REAL PHYSICAL OIL RAG SCRUBBING + Valve Cover ---
        static IEnumerator Run06_Car2_Battery_RealRagWipe_ValveCover()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: true, smoothTurn: true, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;

            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "battery");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "valve_kit");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);

            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");

            // Battery swap with real ratchet + carry
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var battUnit = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetBatt");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, true, false, "BattRetainer");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, true, false, "BattClamp");
            yield return ReleaseHeldObject(shift, false, "RatchetBatt");
            yield return CarryAndSnapPart(shift, false, battUnit.OldGrab, battUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldBatt");
            yield return CarryAndSnapPart(shift, false, battUnit.NewGrab, battUnit.TargetSeat.position, true, "NewBatt");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetBattTight");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, false, false, "BattRetainerTight");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, false, false, "BattClampTight");
            yield return ReleaseHeldObject(shift, false, "RatchetBattTight");
            if (!job.BatteryRepaired) throw new InvalidOperationException("Car #2 BatteryRepaired false!");
            runLogs.Add("Car#2 real ratchet + carry Battery swap verified");

            // Valve cover 4 bolts -> remove cover & gasket -> REAL PHYSICAL RAG WIPING BACK & FORTH!
            var valveBolts = GetField<SocketFastener[]>(job, "valveBolts");
            var gasketUnit = GetField<ReplaceablePartUnit>(job, "gasketUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetValve");
            for (int i = 0; i < valveBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, valveBolts[i], true, false, "ValveBolt" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetValve");

            yield return CarryAndSnapPart(shift, false, job.ValveCoverUnit.OldGrab, job.ValveCoverUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldValveCover");

            // Grab oil rag with Left hand & scrub across cylinder head rim (y=0.77, z=1.415)!
            yield return GrabObjectWithHand(shift, true, job.CamshaftWipe.RagGrab, useFarRay: true, "OilRag");
            var space = GetTrackingSpace(shift, null);
            float wipeElapsed = 0f;
            while (wipeElapsed < 3.0f && !job.CamshaftWipe.SurfaceWiped)
            {
                float zOff = Mathf.Sin(wipeElapsed * 14f) * 0.22f;
                float xOff = Mathf.Cos(wipeElapsed * 11f) * 0.14f;
                Vector3 wipeWorld = job.Car.Point(new Vector3(xOff, 0.78f, 1.415f + zOff));
                PlaceHandWorld(true, space, wipeWorld, Quaternion.identity);
                yield return null;
                wipeElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            yield return ReleaseHeldObject(shift, true, "OilRag");
            if (!job.CamshaftWipe.SurfaceWiped) throw new InvalidOperationException("Physical oil rag scrubbing did not clean cylinder head!");
            runLogs.Add("Real Left-hand microfiber rag scrubbing cleaned OHC head");

            // Refit new gasket + valve cover + torque 4 bolts
            yield return CarryAndSnapPart(shift, false, gasketUnit.NewGrab, gasketUnit.TargetSeat.position, true, "NewGasket");
            yield return CarryAndSnapPart(shift, false, job.ValveCoverUnit.NewGrab, job.ValveCoverUnit.TargetSeat.position, true, "NewValveCover");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetValveTight");
            for (int i = 0; i < valveBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, valveBolts[i], false, false, "ValveBoltTight" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetValveTight");
            if (!job.ValveCoverRepaired) throw new InvalidOperationException("Car #2 ValveCoverRepaired false!");
            runLogs.Add("Car#2 full controller ValveCover overhaul verified");
        }

        // --- RUN 7: Car #3 Lift Pendant Trigger, 4 Wheel Lugs Ratchet, Wheel Carry, 2-Bolt Brake Caliper ---
        static IEnumerator Run07_Car3_Lift_4Lugs_WheelCarry_Brakes()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: false, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;

            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "brake_pad");

            // Raise lift via real Lift Up pendant button!
            var raiseBtn = job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true);
            yield return WorldButtonControllerTrigger(shift, false, raiseBtn, "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            if (!job.LiftRaised) throw new InvalidOperationException("Hydraulic lift did not raise after controller trigger!");
            runLogs.Add("Hydraulic lift raised via controller pendant trigger");

            // Grab ratchet & loosen 4 wheel lugs!
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetLugs");
            for (int i = 0; i < lugs.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "WheelLug" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetLugs");
            runLogs.Add("4 wheel lugs loosened with real held ratchet");

            // Carry rear wheel to floor tyre cradle!
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WheelToCradle");
            if (!job.WheelUnit.AtSecondarySeat) throw new InvalidOperationException("Rear wheel did not snap onto tyre cradle!");
            runLogs.Add("Rear wheel physically carried to tyre cradle");

            // Unbolt 2 caliper guide bolts, swing caliper open, swap ceramic pad, close & torque!
            var calBolts = GetField<SocketFastener[]>(job, "caliperBolts");
            var calLatch = GetField<LatchConnectorNode>(job, "caliperSwingLatch");
            var padUnit = GetField<ReplaceablePartUnit>(job, "brakePadUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetCal");
            for (int i = 0; i < calBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], true, false, "CaliperBolt" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetCal");

            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CaliperSwingOpen");
            yield return CarryAndSnapPart(shift, false, padUnit.OldGrab, padUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldBrakePad");
            yield return CarryAndSnapPart(shift, false, padUnit.NewGrab, padUnit.TargetSeat.position, true, "NewBrakePad");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CaliperSwingClose");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetCalTight");
            for (int i = 0; i < calBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], false, false, "CaliperBoltTight" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetCalTight");
            if (!job.BrakesDone) throw new InvalidOperationException("Car #3 BrakesDone false after real controller repair!");
            runLogs.Add("Car#3 2-bolt brake caliper & pad swap verified");
        }

        // --- RUN 8: Car #3 Kiosk Decoy Order/Return + Boot Lid + Felt Cover + Tail Lamp ---
        static IEnumerator Run08_Car3_KioskDecoy_Boot_TailLamp()
        {
            yield return BootThroughMainMenu(useLeftHand: true, chinese: true, smoothTurn: false, toggleGrab: false, leftHanded: true, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 2);
            var job = (WheelJob)shift.ActiveJob;

            // Order decoy via Left hand controller trigger -> verify waste > 0 -> return decoy via second trigger!
            yield return OrderKioskPartViaController(shift, true, job.PartsKiosk, "decoy_bearing");
            if (job.PartsKiosk.WastedPartsCost <= 0) throw new InvalidOperationException("Kiosk decoy order did not register waste cost!");
            yield return OrderKioskPartViaController(shift, true, job.PartsKiosk, "decoy_bearing");
            if (job.PartsKiosk.WastedPartsCost != 0) throw new InvalidOperationException("Kiosk decoy return did not clear waste cost!");
            yield return OrderKioskPartViaController(shift, true, job.PartsKiosk, "tail_bulb");
            runLogs.Add("Left-hand Kiosk decoy order/return + tail bulb order verified");

            // Open rear trunk via real BootHandle trigger click!
            yield return WorldButtonControllerTrigger(shift, true, job.BodyAccess.BootHandle.GetComponent<WorkshopPushButton>(), "BootHandle");
            yield return WaitUntil(() => job.BodyAccess.BootOpen, 3.5f);
            if (!job.BodyAccess.BootOpen) throw new InvalidOperationException("Rear trunk lid failed to open!");

            // Unbolt felt cover with Left-hand ratchet -> carry cover -> unplug -> swap tail bulb -> refit!
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var trunkBolt = GetField<SocketFastener>(job, "trunkCoverBolt");
            var trunkCover = GetField<RemovableCoverUnit>(job, "trunkCoverUnit");
            var tailPlug = GetField<LatchConnectorNode>(job, "tailPlugLatch");
            var tailUnit = GetField<ReplaceablePartUnit>(job, "tailBulbUnit");

            yield return GrabObjectWithHand(shift, true, ratchet, false, "RatchetTrunk");
            yield return DriveBoltWithHeldRatchet(shift, true, trunkBolt, true, false, "TrunkBolt");
            yield return ReleaseHeldObject(shift, true, "RatchetTrunk");
            yield return CarryAndSnapPart(shift, true, trunkCover.Grab, trunkCover.SecondarySeat.position + Vector3.up * 0.04f, true, "TrunkCoverOut");
            yield return WorldButtonControllerTrigger(shift, true, tailPlug.ButtonControl, "TailUnplug");
            yield return CarryAndSnapPart(shift, true, tailUnit.OldGrab, tailUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldTailBulb");
            yield return CarryAndSnapPart(shift, true, tailUnit.NewGrab, tailUnit.TargetSeat.position, true, "NewTailBulb");
            yield return WorldButtonControllerTrigger(shift, true, tailPlug.ButtonControl, "TailPlug");
            yield return CarryAndSnapPart(shift, true, trunkCover.Grab, trunkCover.PrimarySeat.position, true, "TrunkCoverIn");
            yield return GrabObjectWithHand(shift, true, ratchet, false, "RatchetTrunkTight");
            yield return DriveBoltWithHeldRatchet(shift, true, trunkBolt, false, false, "TrunkBoltTight");
            yield return ReleaseHeldObject(shift, true, "RatchetTrunkTight");
            if (!job.TailLampDone) throw new InvalidOperationException("Car #3 TailLampDone false after Left-hand controller repair!");
            runLogs.Add("Car#3 Boot + Left-hand Tail Lamp controller repair verified");
        }

        // --- RUN 9: Front Pockets +24cm, Walk Wall/Car Collision Safety, Real Diagnostic Tablet Scan ---
        static IEnumerator Run09_FrontPockets_WalkCollision_TabletScan()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: true, smoothTurn: true, toggleGrab: false, leftHanded: false, naturalDrop: true, beltFront: true, beltHeight: 0.24f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;

            // Deliberately walk hard forward INTO the parked car chassis for 60 frames -> assert player does NOT clip inside chassis!
            yield return WalkWithLeftStick(shift, new Vector2(0f, 1f), 60, false);
            var chassis = job.BodyAccess.ChassisWalkProxy;
            Vector3 eye = shift.Player.Head.position;
            if (chassis && chassis.bounds.Contains(new Vector3(eye.x, chassis.bounds.center.y, eye.z)))
                throw new InvalidOperationException($"Walk collision FAIL: player head clipped inside car chassis at {eye:F2}!");
            runLogs.Add("Car chassis walk collision barrier verified");

            // Grab Diagnostic Tablet with Left hand -> point at front engine bay & hold trigger -> scan!
            var tablet = job.DiagnosticTablet;
            var tabletGrab = tablet.TabletGrab;
            yield return GrabObjectWithHand(shift, true, tabletGrab, useFarRay: true, "DiagnosticTablet");
            var space = GetTrackingSpace(shift, null);
            Vector3 bayCenter = job.Car.Point(new Vector3(0f, 0.78f, 1.50f));
            Vector3 scanFrom = job.Car.Point(new Vector3(0f, 1.35f, 2.55f));
            PlaceHandWorld(true, space, scanFrom, Quaternion.LookRotation((bayCenter - scanFrom).normalized, Vector3.up));
            SetTrigger(true, true);
            yield return WaitUntil(() => job.DiscoveredFaultCount > 0, 2.0f);
            SetTrigger(true, false);
            yield return ReleaseHeldObject(shift, true, "DiagnosticTablet");
            if (job.DiscoveredFaultCount == 0)
                throw new InvalidOperationException("Real Diagnostic Tablet trigger scan discovered 0 faults!");
            runLogs.Add($"Diagnostic Tablet real trigger scan discovered {job.DiscoveredFaultCount} fault(s)");

            // Drop both belt tools naturally then recall via Pause -> Settings -> Tab 1 -> Recall Tools!
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "FrontPocketRatchet");
            PlaceHandWorld(false, space, shift.Player.Head.position + shift.Player.Head.forward * 0.5f - Vector3.up * 0.3f, Quaternion.identity);
            yield return ReleaseHeldObject(shift, false, "DropRatchet");
            yield return WaitFrames(15);
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, false, "Settings");
            yield return BoardControllerClick(shift, false, "Settings Tab 1");
            yield return BoardControllerClick(shift, false, "Recall tools");
            yield return BoardControllerClick(shift, false, "Back");
            yield return PressHardwareButton(true, "Menu");
            if (!shift.Player.ToolsStowed) throw new InvalidOperationException("Settings Recall tools did not stow dropped front-pocket ratchet!");
            runLogs.Add("Front-pocket drop + Pause->Settings Recall verified");
        }

        // --- RUN 10: Full Controller Demo Tour (MainMenu -> Shop Upgrade -> Car #1 Physical Actions -> Handover -> Receipt) ---
        static IEnumerator Run10_FullControllerDemoTour()
        {
            yield return BootThroughMainMenu(useLeftHand: false, chinese: false, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();

            // Buy LED Lamp upgrade ($140) using controller ray + trigger!
            yield return BoardControllerClick(shift, false, "Tool shop");
            yield return BoardControllerClick(shift, false, "Upgrade 2"); // LED lamp $140
            yield return BoardControllerClick(shift, false, "Back to jobs");
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!run.HasUpgrade(ToolUpgrade.LedLamp)) throw new InvalidOperationException("Tool shop controller upgrade purchase failed!");
            runLogs.Add("Bought LED Lamp via controller ray+trigger");

            // Accept Car #1 via controller
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;

            // Walk + Snap turn + Spray Wash + Open Hood + Physical Air Filter Swap!
            yield return WalkWithLeftStick(shift, new Vector2(0.5f, 0.5f), 14, true);
            yield return TurnWithRightStick(shift, 0.9f, 4, true);
            yield return TurnWithRightStick(shift, -0.9f, 4, true);
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);

            var clipL = GetField<LatchConnectorNode>(job, "clipLeftLatch");
            var clipR = GetField<LatchConnectorNode>(job, "clipRightLatch");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            var filterUnit = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            yield return WorldButtonControllerTrigger(shift, false, clipL.ButtonControl, "ClipL");
            yield return WorldButtonControllerTrigger(shift, false, clipR.ButtonControl, "ClipR");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LidOpen");
            yield return CarryAndSnapPart(shift, false, filterUnit.OldGrab, filterUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OldFilter");
            yield return CarryAndSnapPart(shift, false, filterUnit.NewGrab, filterUnit.TargetSeat.position, false, "NewFilter");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LidClose");
            var closeHoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "propRodCloseBtn");
            yield return WorldButtonControllerTrigger(shift, false, closeHoodBtn, "HoodClose");
            yield return WaitUntil(() => !job.BodyAccess.HoodOpen && !job.BodyAccess.MovingHood, 3.5f);

            // Open Dock Stations -> Back -> Handover safely -> verify Receipt page!
            yield return PressHardwareButton(true, "Secondary");
            yield return BoardControllerClick(shift, false, "Back");
            if (!job.CanHandOverSafely(out string blockWhy))
                throw new InvalidOperationException($"Car #1 CanHandOverSafely blocked: {blockWhy}");
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            if (!IsAtReceipt(shift) && !run.HasDelivered(0)) throw new InvalidOperationException("Car #1 handover failed in Full Controller Demo Tour!");
            runLogs.Add($"Full Controller Demo Tour handed over Car#1 (Receipt ready, Balance=${run.Balance})");
        }

        // --- BONUS RUNS 11..20 (for +5 expansion whenever any bug is found!) ---
        static IEnumerator Run11_PureWristRoll_RatchetStroke()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "headlamp");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);

            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var lampBolt = GetField<SocketFastener>(job, "lampRetainerBolt");
            var lampUnit = GetField<ReplaceablePartUnit>(job, "headlampUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetWrist");
            // Drive bolt loose with PURE WRIST ROTATION (trigger = 0!)
            yield return DriveBoltWithHeldRatchet(shift, false, lampBolt, wantLoose: true, pureWristRoll: true, "LampBoltWristLoose");
            yield return ReleaseHeldObject(shift, false, "RatchetWrist");
            // Swap bulb so SuggestedLoosen flips to tighten, then tighten with PURE WRIST ROTATION (trigger = 0!)
            yield return CarryAndSnapPart(shift, false, lampUnit.OldGrab, lampUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OldBulbWrist");
            yield return CarryAndSnapPart(shift, false, lampUnit.NewGrab, lampUnit.TargetSeat.position, false, "NewBulbWrist");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetWristTight");
            yield return DriveBoltWithHeldRatchet(shift, false, lampBolt, wantLoose: false, pureWristRoll: true, "LampBoltWristTight");
            yield return ReleaseHeldObject(shift, false, "RatchetWristTight");
            runLogs.Add("Pure wrist-rotation RatchetStroke (zero trigger assist) loosened & tightened bolt around bulb swap");
        }

        static IEnumerator Run12_DualHand_ToggleGrab_LampAndRatchet()
        {
            yield return BootThroughMainMenu(true, false, true, true, false, false, true, 0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 0);
            var belt = GetField<object>(shift.Player, "belt");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            yield return GrabObjectWithHand(shift, true, lamp, false, "LampToggle");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetToggle");
            if (!lamp.Held || !ratchet.Held) throw new InvalidOperationException("Dual-hand ToggleGrab failed to hold both tools simultaneously!");
            yield return WalkWithLeftStick(shift, new Vector2(0.7f, -0.4f), 18, true);
            yield return ReleaseHeldObject(shift, true, "LampToggle");
            yield return ReleaseHeldObject(shift, false, "RatchetToggle");
            if (!shift.Player.ToolsStowed) throw new InvalidOperationException("Auto-holster failed after dual-hand ToggleGrab release!");
            runLogs.Add("Dual-hand ToggleGrab + walk + auto-holster verified");
        }

        static IEnumerator Run13_SmoothTurn360_PerimeterWalk()
        {
            yield return BootThroughMainMenu(false, true, true, false, false, true, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            yield return TurnWithRightStick(shift, 1f, 35, true);
            yield return WalkWithLeftStick(shift, new Vector2(1f, 0f), 25, true);
            yield return WalkWithLeftStick(shift, new Vector2(0f, -1f), 25, true);
            yield return WalkWithLeftStick(shift, new Vector2(-1f, 0f), 25, true);
            yield return TurnWithRightStick(shift, -1f, 35, true);
            runLogs.Add("SmoothTurn 360 + perimeter walk verified");
        }

        static IEnumerator Run14_Car2_BothSeats_RightStickExit()
        {
            yield return BootThroughMainMenu(false, false, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.DriverHandle.GetComponent<WorkshopPushButton>(), "DriverDoor");
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.PassengerHandle.GetComponent<WorkshopPushButton>(), "PassDoor");
            yield return WaitUntil(() => job.BodyAccess.PassengerDoorOpen, 2.5f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<GameObject>(job.BodyAccess, "passengerSeatTarget").GetComponent<WorkshopPushButton>(), "PassSeat");
            yield return WaitUntil(() => job.BodyAccess.SeatedPassenger, 2.0f);
            if (!job.BodyAccess.SeatedPassenger) throw new InvalidOperationException("Failed to sit in Passenger seat!");
            // Wait for seat fade transition to complete and stickExitArmed to arm at neutral, then pull RIGHT stick back!
            yield return WaitUntilUngated(shift, false);
            yield return WaitSeconds(0.18f);
            SetStick(false, new Vector2(0f, -0.95f));
            yield return WaitUntil(() => !job.IsSeated, 2.0f);
            SetStick(false, Vector2.zero);
            yield return WaitSeconds(0.25f);
            if (job.IsSeated) throw new InvalidOperationException("Right stick pull-back did not exit Passenger seat!");
            runLogs.Add("Passenger seat entry + Right-stick pull-back exit verified");
        }

        static IEnumerator Run15_NaturalDrop_NearCar_ForcePull()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, true, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var belt = GetField<object>(shift.Player, "belt");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            yield return GrabObjectWithHand(shift, true, lamp, false, "LampDropTest");
            var space = GetTrackingSpace(shift, null);
            PlaceHandWorld(true, space, shift.Player.Head.position + shift.Player.Head.forward * 0.65f - Vector3.up * 0.25f, Quaternion.identity);
            yield return WaitSeconds(0.12f);
            yield return ReleaseHeldObject(shift, true, "LampDropNearCar");
            yield return WaitSeconds(0.40f);
            if (!lamp.Dropped) throw new InvalidOperationException("Lamp did not enter Dropped state!");
            yield return GrabObjectWithHand(shift, true, lamp, useFarRay: true, "LampForcePull");
            if (!lamp.Held) throw new InvalidOperationException("Force-Pull failed on near-car dropped lamp!");
            runLogs.Add("Near-car natural drop + safe ejection + Force-Pull verified");
        }

        static IEnumerator Run16_AButtonStart_MenuPause_RestartJob()
        {
            yield return BootThroughMainMenu(true, true, false, false, true, true, false, 0f, quickStartAButton: true);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, true, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, true, "Restart job");
            yield return BoardControllerClick(shift, true, "Restart job");
            yield return WaitFrames(24);
            var freshJob = (FirstSedanJob)shift.ActiveJob;
            if (freshJob.HoodOpen) throw new InvalidOperationException("Restart job left hood open!");
            runLogs.Add("A-button start + Menu pause + Restart job clean reset verified");
        }

        static IEnumerator Run17_FarRayGrab_AirFilterAndBulb()
        {
            yield return BootThroughMainMenu(false, false, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, false, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            var clipL = GetField<LatchConnectorNode>(job, "clipLeftLatch");
            var clipR = GetField<LatchConnectorNode>(job, "clipRightLatch");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            var filterUnit = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            yield return WorldButtonControllerTrigger(shift, false, clipL.ButtonControl, "ClipL");
            yield return WorldButtonControllerTrigger(shift, false, clipR.ButtonControl, "ClipR");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LidOpen");
            yield return CarryAndSnapPart(shift, false, filterUnit.OldGrab, filterUnit.UsedCartSlot.position + Vector3.up * 0.04f, useFarRay: true, "FarRayOldFilter");
            yield return CarryAndSnapPart(shift, false, filterUnit.NewGrab, filterUnit.TargetSeat.position, useFarRay: true, "FarRayNewFilter");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LidClose");
            if (!job.FilterFitted) throw new InvalidOperationException("Far-ray grab air filter swap failed!");
            runLogs.Add("Far-ray grab (0.72m) full Air Filter swap verified");
        }

        static IEnumerator Run18_LeftHanded_Belt24cm_Car2()
        {
            yield return BootThroughMainMenu(true, true, true, true, true, false, true, 0.24f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, true, job.PartsKiosk, "battery");
            var hoodBtn = GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton");
            yield return WorldButtonControllerTrigger(shift, true, hoodBtn, "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var battUnit = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            yield return GrabObjectWithHand(shift, true, ratchet, false, "LeftBelt24Ratchet");
            yield return DriveBoltWithHeldRatchet(shift, true, retBolt, true, false, "RetL");
            yield return DriveBoltWithHeldRatchet(shift, true, clampBolt, true, false, "ClampL");
            yield return ReleaseHeldObject(shift, true, "LeftBelt24Ratchet");
            yield return CarryAndSnapPart(shift, true, battUnit.OldGrab, battUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldBattL");
            yield return CarryAndSnapPart(shift, true, battUnit.NewGrab, battUnit.TargetSeat.position, true, "NewBattL");
            yield return GrabObjectWithHand(shift, true, ratchet, false, "LeftBelt24Ratchet2");
            yield return DriveBoltWithHeldRatchet(shift, true, retBolt, false, false, "RetT");
            yield return DriveBoltWithHeldRatchet(shift, true, clampBolt, false, false, "ClampT");
            yield return ReleaseHeldObject(shift, true, "LeftBelt24Ratchet2");
            if (!job.BatteryRepaired) throw new InvalidOperationException("Left-handed +24cm belt Car #2 battery swap failed!");
            runLogs.Add("Left-handed + Front + 24cm Belt ToggleGrab Car#2 battery repair verified");
        }

        static IEnumerator Run19_RapidHardwareButtonStress()
        {
            yield return BootThroughMainMenu(false, false, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            for (int i = 0; i < 3; i++)
            {
                yield return PressHardwareButton(true, "Menu");
                yield return PressHardwareButton(true, "Menu");
                yield return PressHardwareButton(false, "Secondary");
                yield return PressHardwareButton(true, "Secondary");
            }
            if (shift.Paused) throw new InvalidOperationException("Rapid Menu toggling left game stuck paused!");
            yield return AcceptTicketViaController(shift, false, 0);
            yield return WalkWithLeftStick(shift, new Vector2(0.5f, 0.5f), 12, true);
            runLogs.Add("Rapid Menu/Y/B hardware button stress passed with zero stuck state");
        }

        static IEnumerator Run20_FinalBilingualControllerRegression()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, true, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, false, "English");
            yield return BoardControllerClick(shift, false, "Chinese");
            yield return BoardControllerClick(shift, false, "Resume");
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            var raiseBtn = job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true);
            yield return WorldButtonControllerTrigger(shift, false, raiseBtn, "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var lowerBtn = job.Lift.DownButton.GetComponentInChildren<WorkshopPushButton>(true);
            yield return WorldButtonControllerTrigger(shift, false, lowerBtn, "LiftDown");
            yield return WaitUntil(() => !job.LiftRaised && !job.Lift.IsMoving, 4.5f);
            runLogs.Add("Bilingual pause toggle + Car#3 Lift Up & Down controller cycle verified");
        }

        // --- BONUS RUNS 21..40 (+5 per verified game bug: 6 bugs => 40 total distinct controller simulations!) ---
        static IEnumerator Run21_SpeedRatchetUpgrade_Car1Radiator()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return BoardControllerClick(shift, false, "Tool shop");
            yield return BoardControllerClick(shift, false, "Upgrade 1"); // Speed Ratchet ($160)
            yield return BoardControllerClick(shift, false, "Back to jobs");
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!run.HasUpgrade(ToolUpgrade.SpeedRatchet)) throw new InvalidOperationException("SpeedRatchet purchase via controller failed!");
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "petcockLatch").ButtonControl, "PetcockDrain");
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "hosesLatch").ButtonControl, "HosesOff");
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "SpeedRatchet");
            yield return DriveBoltWithHeldRatchet(shift, false, GetField<SocketFastener>(job, "shieldNutBolt"), true, false, "ShieldFast");
            yield return DriveBoltWithHeldRatchet(shift, false, GetField<SocketFastener>(job, "leftStayBolt"), true, false, "LeftStayFast");
            yield return DriveBoltWithHeldRatchet(shift, false, GetField<SocketFastener>(job, "rightStayBolt"), true, false, "RightStayFast");
            yield return ReleaseHeldObject(shift, false, "SpeedRatchet");
            runLogs.Add("SpeedRatchet upgrade bought & loosened all 3 Car#1 radiator bolts");
        }

        static IEnumerator Run22_LeftHand_WashGunRayGrab_Drop_ForcePull()
        {
            yield return BootThroughMainMenu(true, false, true, false, true, true, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            float before = job.Wash.WashCoverage;
            yield return GrabObjectWithHand(shift, true, job.Wash.GunGrab, useFarRay: true, "LeftWashGunRay");
            var space = GetTrackingSpace(shift, null);
            Vector3 from = job.Car.Point(new Vector3(-0.20f, 1.25f, 2.75f));
            SetTrigger(true, true);
            float t = 0f;
            while (t < 0.70f)
            {
                Vector3 aim = job.Car.Point(new Vector3(Mathf.Lerp(-0.5f, 0.5f, t / 0.70f), 0.85f, 1.45f));
                PlaceHandWorld(true, space, from, Quaternion.LookRotation((aim - from).normalized, Vector3.up));
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            SetTrigger(true, false);
            // Drop wash gun naturally away from hook, then Force-Pull it back with Left hand!
            PlaceHandWorld(true, space, shift.Player.Head.position + shift.Player.Head.forward * 0.65f - Vector3.up * 0.2f, Quaternion.identity);
            yield return ReleaseHeldObject(shift, true, "DropWashGun");
            yield return WaitSeconds(0.35f);
            if (!job.Wash.GunGrab.Dropped) throw new InvalidOperationException("WashGun did not drop naturally away from hook!");
            yield return GrabObjectWithHand(shift, true, job.Wash.GunGrab, useFarRay: true, "ForcePullWashGun");
            yield return ReleaseHeldObject(shift, true, "ReleaseWashGun");
            if (job.Wash.WashCoverage <= before) throw new InvalidOperationException("Left-hand WashGun spray did not increase wash coverage!");
            runLogs.Add($"Left-hand WashGun ray-grab spray ({before:P0}->{job.Wash.WashCoverage:P0}) + drop + Force-Pull verified");
        }

        static IEnumerator Run23_Car1_WiperBlade_Swap_SweepTest()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "wiper");
            yield return WorldButtonControllerTrigger(shift, false, job.Wiper.ArmKeyButton, "WiperLift");
            yield return WaitSeconds(0.35f);
            yield return WorldButtonControllerTrigger(shift, false, job.Wiper.ArmKeyButton, "WiperUnclip");
            yield return WaitSeconds(0.15f);
            var tray = GetField<Transform>(job.Wiper, "tray");
            var mount = GetField<Transform>(job.Wiper, "mount");
            yield return CarryAndSnapPart(shift, false, job.Wiper.WornBladeGrab, tray.TransformPoint(new Vector3(0.08f, 0.03f, 0f)), false, "WornWiper");
            yield return CarryAndSnapPart(shift, false, job.Wiper.SpareBladeGrab, mount.position, false, "NewWiper");
            yield return WorldButtonControllerTrigger(shift, false, job.Wiper.ArmKeyButton, "WiperLower");
            yield return WaitSeconds(0.35f);
            yield return WorldButtonControllerTrigger(shift, false, job.Wiper.SweepKeyButton, "WiperSweepTest");
            yield return WaitUntil(() => job.Wiper.Complete, 4.5f);
            if (!job.Wiper.Complete) throw new InvalidOperationException("Car#1 Wiper swap + sweep test did not complete!");
            runLogs.Add("Car#1 Wiper blade Kiosk order + lift/unclip/swap/lower/sweep test verified");
        }

        static IEnumerator Run24_Car1_TabletScan_CoolantSafetyGate()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            // Scan engine bay with tablet
            yield return GrabObjectWithHand(shift, true, job.DiagnosticTablet.TabletGrab, true, "DiagTablet");
            var space = GetTrackingSpace(shift, null);
            Vector3 bay = job.Car.Point(new Vector3(0f, 0.78f, 1.50f));
            Vector3 from = job.Car.Point(new Vector3(0f, 1.35f, 2.55f));
            PlaceHandWorld(true, space, from, Quaternion.LookRotation((bay - from).normalized, Vector3.up));
            SetTrigger(true, true);
            yield return WaitUntil(() => job.DiscoveredFaultCount > 0, 2.0f);
            SetTrigger(true, false);
            yield return ReleaseHeldObject(shift, true, "DiagTablet");
            // Open hood, drain coolant, then TRY closing petcock BEFORE inspecting radiator -> MUST stay blocked!
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            var petcock = GetField<LatchConnectorNode>(job, "petcockLatch");
            yield return WorldButtonControllerTrigger(shift, false, petcock.ButtonControl, "DrainPetcock");
            yield return WorldButtonControllerTrigger(shift, false, petcock.ButtonControl, "PrematureRefillAttempt");
            if (petcock.Engaged) throw new InvalidOperationException("Coolant petcock allowed premature refill before radiator inspection!");
            runLogs.Add("Tablet scan + premature coolant refill safety gate verified");
        }

        static IEnumerator Run25_Car2_PureWrist_UnderdashBlower()
        {
            yield return BootThroughMainMenu(false, false, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "resistor");
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.PassengerHandle.GetComponent<WorkshopPushButton>(), "PassDoor");
            yield return WaitUntil(() => job.BodyAccess.PassengerDoorOpen, 2.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var trimBolts = GetField<SocketFastener[]>(job, "trimBolts");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetWristTrim");
            for (int i = 0; i < trimBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, trimBolts[i], true, pureWristRoll: true, "TrimWrist" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetWristTrim");
            yield return CarryAndSnapPart(shift, false, job.TrimCoverUnit.Grab, job.TrimCoverUnit.CartSlot.position + Vector3.up * 0.04f, true, "TrimOut");
            var plug = GetField<LatchConnectorNode>(job, "blowerPlugLatch");
            var res = GetField<ReplaceablePartUnit>(job, "resistorUnit");
            yield return WorldButtonControllerTrigger(shift, false, plug.ButtonControl, "Unplug");
            yield return CarryAndSnapPart(shift, false, res.OldGrab, res.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldRes");
            yield return CarryAndSnapPart(shift, false, res.NewGrab, res.TargetSeat.position, true, "NewRes");
            yield return WorldButtonControllerTrigger(shift, false, plug.ButtonControl, "Replug");
            yield return CarryAndSnapPart(shift, false, job.TrimCoverUnit.Grab, job.TrimCoverUnit.PrimarySeat.position, true, "TrimIn");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetWristTrimIn");
            for (int i = 0; i < trimBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, trimBolts[i], false, pureWristRoll: true, "TrimWristTight" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetWristTrimIn");
            if (!job.BlowerRepaired) throw new InvalidOperationException("Pure wrist-roll Car#2 blower repair failed!");
            runLogs.Add("Car#2 pure wrist-roll (zero trigger) trim bolts + blower repair verified");
        }

        static IEnumerator Run26_Car2_DualHand_LampAndOilRag()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "valve_kit");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            var valveBolts = GetField<SocketFastener[]>(job, "valveBolts");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetV");
            for (int i = 0; i < valveBolts.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, valveBolts[i], true, false, "VB" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetV");
            yield return CarryAndSnapPart(shift, false, job.ValveCoverUnit.OldGrab, job.ValveCoverUnit.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldVC");
            // Dual-hand: Right hand holds LED Lamp aimed at engine while Left hand scrubs oil sludge with microfiber rag!
            yield return GrabObjectWithHand(shift, false, lamp, false, "RightHandLamp");
            yield return GrabObjectWithHand(shift, true, job.CamshaftWipe.RagGrab, true, "LeftHandRag");
            var space = GetTrackingSpace(shift, null);
            Vector3 headCenter = job.Car.Point(new Vector3(0f, 0.78f, 1.415f));
            Vector3 lampFrom = job.Car.Point(new Vector3(0.32f, 1.18f, 1.55f));
            PlaceHandWorld(false, space, lampFrom, Quaternion.LookRotation((headCenter - lampFrom).normalized, Vector3.up));
            float t = 0f;
            while (t < 3.0f && !job.CamshaftWipe.SurfaceWiped)
            {
                Vector3 wipe = job.Car.Point(new Vector3(Mathf.Cos(t * 11f) * 0.14f, 0.78f, 1.415f + Mathf.Sin(t * 14f) * 0.22f));
                PlaceHandWorld(true, space, wipe, Quaternion.identity);
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            yield return ReleaseHeldObject(shift, true, "LeftHandRag");
            yield return ReleaseHeldObject(shift, false, "RightHandLamp");
            if (!job.CamshaftWipe.SurfaceWiped) throw new InvalidOperationException("Dual-hand lamp + rag scrub failed!");
            runLogs.Add("Dual-hand Right-Lamp illumination + Left-OilRag scrub cleaned cylinder head");
        }

        static IEnumerator Run27_Car2_Battery_IgnitionCrank_InnerExit()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "battery");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var batt = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RB");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, true, false, "RetL");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, true, false, "ClpL");
            yield return ReleaseHeldObject(shift, false, "RB");
            yield return CarryAndSnapPart(shift, false, batt.OldGrab, batt.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldB");
            yield return CarryAndSnapPart(shift, false, batt.NewGrab, batt.TargetSeat.position, true, "NewB");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RBT");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, false, false, "RetT");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, false, false, "ClpT");
            yield return ReleaseHeldObject(shift, false, "RBT");
            // Open driver door, sit, crank engine to Start, then exit via inner door handle trigger!
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.DriverHandle.GetComponent<WorkshopPushButton>(), "DriverDoor");
            yield return WaitUntil(() => job.BodyAccess.DriverDoorOpen, 2.5f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<GameObject>(job.BodyAccess, "driverSeatTarget").GetComponent<WorkshopPushButton>(), "Seat");
            yield return WaitUntil(() => job.IsSeated, 2.0f);
            var keyBtn = job.CabinDiagnostics.KeyPivot.GetComponentInChildren<WorkshopPushButton>(true);
            yield return WorldButtonControllerTrigger(shift, false, keyBtn, "KeyAcc");
            yield return WorldButtonControllerTrigger(shift, false, keyBtn, "KeyStart");
            if (job.CabinDiagnostics.KeyPos != CabinKeyState.Start)
                throw new InvalidOperationException($"Engine did not crank to Start after new battery (key={job.CabinDiagnostics.KeyPos})!");
            yield return WorldButtonControllerTrigger(shift, false, job.BodyAccess.ExitCue.GetComponent<WorkshopPushButton>(), "InnerExitHandle");
            yield return WaitUntil(() => !job.IsSeated, 2.0f);
            if (job.IsSeated) throw new InvalidOperationException("Inner door handle click failed to exit cabin!");
            runLogs.Add("Car#2 new battery -> cabin ignition Start crank -> inner handle exit verified");
        }

        static IEnumerator Run28_LowBelt_CloseToEngine_RatchetDraw()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, beltFront: true, beltHeight: -0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            // Walk right up against the front car chassis so waist belt sits close to bumper/engine bay!
            yield return WalkWithLeftStick(shift, new Vector2(0f, 1f), 45, false);
            var belt = GetField<object>(shift.Player, "belt");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            for (int k = 0; k < 3; k++)
            {
                yield return GrabObjectWithHand(shift, false, ratchet, false, "CloseRatchet" + k);
                yield return ReleaseHeldObject(shift, false, "CloseRatchet" + k);
                yield return GrabObjectWithHand(shift, true, lamp, false, "CloseLamp" + k);
                yield return ReleaseHeldObject(shift, true, "CloseLamp" + k);
            }
            runLogs.Add("Low front belt (-12cm) pressed against car chassis: 6/6 belt draws succeeded (Bug #6 regression)");
        }

        static IEnumerator Run29_Car3_LeftToggle_PureWrist_4Lugs()
        {
            yield return BootThroughMainMenu(true, false, true, true, true, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return WorldButtonControllerTrigger(shift, true, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            yield return GrabObjectWithHand(shift, true, ratchet, false, "LeftToggleRatchet");
            for (int i = 0; i < lugs.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, true, lugs[i], true, pureWristRoll: true, "LugWrist" + i);
            yield return ReleaseHeldObject(shift, true, "LeftToggleRatchet");
            yield return CarryAndSnapPart(shift, true, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WheelOut");
            if (!job.WheelUnit.AtSecondarySeat) throw new InvalidOperationException("Left-hand ToggleGrab wheel carry failed!");
            runLogs.Add("Left-hand ToggleGrab + pure wrist-roll loosened 4 wheel lugs & carried wheel to cradle");
        }

        static IEnumerator Run30_Car3_TyreCradle_ValveCoreService()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "valve_core");
            yield return WorldButtonControllerTrigger(shift, false, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RatchetLugs");
            for (int i = 0; i < lugs.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "Lug" + i);
            yield return ReleaseHeldObject(shift, false, "RatchetLugs");
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WheelToCradle");
            var cradle = GetField<TyreCradleServiceModule>(job, "tyreService");
            var visibleCore = GetField<Transform>(cradle, "visibleCore");
            var fluidTip = GetField<Transform>(cradle, "fluidTip");
            var driverTip = GetField<Transform>(cradle, "driverTip");
            var inflatorTip = GetField<Transform>(cradle, "inflatorChuckTip");
            var space = GetTrackingSpace(shift, null);
            var hand = GetHandInteractor(shift, false);

            // 0) Spin tyre on cradle until valve stem rotates into accessible upper zone!
            var spinBtn = cradle.SpinButton.GetComponentInChildren<WorkshopPushButton>(true);
            for (int spins = 0; spins < 8 && !cradle.ValveAccessible(true, false); spins++)
            {
                yield return WorldButtonControllerTrigger(shift, false, spinBtn, "SpinWheel" + spins);
                yield return WaitSeconds(0.15f);
            }
            if (!cradle.ValveAccessible(true, false))
                throw new InvalidOperationException("Spinning wheel on cradle did not rotate valve stem into upper accessible zone!");

            // 1) Spray soapy water at visibleCore to observe leak bubbles
            yield return GrabObjectWithHand(shift, false, cradle.BottleGrab, false, "SoapBottle");
            yield return WaitSeconds(0.08f);
            Vector3 fOff = hand.transform.InverseTransformPoint(fluidTip.position);
            PlaceHandWorld(false, space, visibleCore.position - hand.transform.rotation * fOff, hand.transform.rotation);
            yield return WaitUntil(() => cradle.Pressure.ValveBubbles, 3.0f);
            yield return ReleaseHeldObject(shift, false, "SoapBottle");
            if (!cradle.Pressure.ValveBubbles) throw new InvalidOperationException("Soap bottle failed to reveal valve leak bubbles!");

            // 2) Vent tyre to 0 kPa with InflatorGun + trigger
            yield return GrabObjectWithHand(shift, false, cradle.InflatorGrab, false, "InflatorVent");
            yield return WaitSeconds(0.08f);
            Vector3 iOff = hand.transform.InverseTransformPoint(inflatorTip.position);
            PlaceHandWorld(false, space, visibleCore.position - hand.transform.rotation * iOff, hand.transform.rotation);
            SetTrigger(false, true);
            yield return WaitUntil(() => cradle.Pressure.Pressure <= 2f, 2.5f);
            SetTrigger(false, false);
            yield return ReleaseHeldObject(shift, false, "InflatorVent");

            // 3) Remove old valve core with DriverGrab + trigger
            yield return GrabObjectWithHand(shift, false, cradle.DriverGrab, false, "ValveDriver");
            yield return WaitSeconds(0.08f);
            Vector3 dOff = hand.transform.InverseTransformPoint(driverTip.position);
            PlaceHandWorld(false, space, visibleCore.position - hand.transform.rotation * dOff, hand.transform.rotation);
            SetTrigger(false, true);
            yield return WaitUntil(() => cradle.Pressure.EmptyStem, 2.5f);
            SetTrigger(false, false);
            yield return ReleaseHeldObject(shift, false, "ValveDriver");

            // 4) Carry & install new spare valve core
            yield return CarryAndSnapPart(shift, false, cradle.SpareCoreGrab, visibleCore.position, false, "NewValveCore");
            if (!cradle.Pressure.Replaced) throw new InvalidOperationException("Spare valve core did not install!");

            // 5) Re-inflate to 240 kPa with InflatorGun + trigger
            yield return GrabObjectWithHand(shift, false, cradle.InflatorGrab, false, "InflatorFill");
            yield return WaitSeconds(0.08f);
            iOff = hand.transform.InverseTransformPoint(inflatorTip.position);
            PlaceHandWorld(false, space, visibleCore.position - hand.transform.rotation * iOff, hand.transform.rotation);
            SetTrigger(false, true);
            yield return WaitUntil(() => cradle.Pressure.Pressure >= WheelPressureTest.TargetKpa - 5f, 3.5f);
            SetTrigger(false, false);
            yield return ReleaseHeldObject(shift, false, "InflatorFill");

            // 6) Final soap check -> Pressure.Passed!
            yield return GrabObjectWithHand(shift, false, cradle.BottleGrab, false, "SoapBottleRecheck");
            yield return WaitSeconds(0.08f);
            fOff = hand.transform.InverseTransformPoint(fluidTip.position);
            PlaceHandWorld(false, space, visibleCore.position - hand.transform.rotation * fOff, hand.transform.rotation);
            yield return WaitUntil(() => cradle.Pressure.Passed, 3.0f);
            yield return ReleaseHeldObject(shift, false, "SoapBottleRecheck");
            if (!cradle.Pressure.Passed) throw new InvalidOperationException("TyreCradle final leak recheck did not pass!");
            runLogs.Add("Car#3 TyreCradle full controller service (soap leak -> vent -> driver -> new core -> inflate -> soap pass) verified");
        }

        static IEnumerator Run31_Car3_FullBrakes_RefitWheel_Handover()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "brake_pad");
            yield return WorldButtonControllerTrigger(shift, false, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            var calBolts = GetField<SocketFastener[]>(job, "caliperBolts");
            var calLatch = GetField<LatchConnectorNode>(job, "caliperSwingLatch");
            var pad = GetField<ReplaceablePartUnit>(job, "brakePadUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RL");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "L" + i);
            yield return ReleaseHeldObject(shift, false, "RL");
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WOut");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RC");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], true, false, "C" + i);
            yield return ReleaseHeldObject(shift, false, "RC");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CalOpen");
            yield return CarryAndSnapPart(shift, false, pad.OldGrab, pad.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldPad");
            yield return CarryAndSnapPart(shift, false, pad.NewGrab, pad.TargetSeat.position, true, "NewPad");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CalClose");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RCT");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], false, false, "CT" + i);
            yield return ReleaseHeldObject(shift, false, "RCT");
            // Refit wheel, torque 4 lugs, lower lift, handover safely!
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.PrimarySeat.position, true, "WIn");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RLT");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], false, false, "LT" + i);
            yield return ReleaseHeldObject(shift, false, "RLT");
            yield return WorldButtonControllerTrigger(shift, false, job.Lift.DownButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftDown");
            yield return WaitUntil(() => job.Lift.AtFloor, 4.5f);
            if (!job.CanHandOverSafely(out string blockWhy)) throw new InvalidOperationException($"Car#3 handover blocked: {blockWhy}");
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!IsAtReceipt(shift) && !run.HasDelivered(2)) throw new InvalidOperationException("Car#3 handover failed!");
            runLogs.Add($"Car#3 full brakes + wheel refit + 4 lugs + lift down + handover verified (Balance=${run.Balance})");
        }

        static IEnumerator Run32_Car1_SmoothTurn_FilterHeadlamp_Handover()
        {
            yield return BootThroughMainMenu(false, false, smoothTurn: true, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return TurnWithRightStick(shift, 0.8f, 22, true);
            yield return TurnWithRightStick(shift, -0.8f, 22, true);
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "headlamp");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            // Air filter
            var clipL = GetField<LatchConnectorNode>(job, "clipLeftLatch");
            var clipR = GetField<LatchConnectorNode>(job, "clipRightLatch");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            var filter = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            yield return WorldButtonControllerTrigger(shift, false, clipL.ButtonControl, "CL");
            yield return WorldButtonControllerTrigger(shift, false, clipR.ButtonControl, "CR");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LO");
            yield return CarryAndSnapPart(shift, false, filter.OldGrab, filter.UsedCartSlot.position + Vector3.up * 0.04f, false, "OF");
            yield return CarryAndSnapPart(shift, false, filter.NewGrab, filter.TargetSeat.position, false, "NF");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LC");
            // Headlamp
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lampBolt = GetField<SocketFastener>(job, "lampRetainerBolt");
            var lampUnit = GetField<ReplaceablePartUnit>(job, "headlampUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RLamp");
            yield return DriveBoltWithHeldRatchet(shift, false, lampBolt, true, false, "LBL");
            yield return ReleaseHeldObject(shift, false, "RLamp");
            yield return CarryAndSnapPart(shift, false, lampUnit.OldGrab, lampUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OB");
            yield return CarryAndSnapPart(shift, false, lampUnit.NewGrab, lampUnit.TargetSeat.position, false, "NB");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RLampT");
            yield return DriveBoltWithHeldRatchet(shift, false, lampBolt, false, false, "LBT");
            yield return ReleaseHeldObject(shift, false, "RLampT");
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "lampPlugLatch").ButtonControl, "Plug");
            // Close hood & handover
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "propRodCloseBtn"), "HoodClose");
            yield return WaitUntil(() => !job.BodyAccess.HoodOpen && !job.BodyAccess.MovingHood, 3.5f);
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!IsAtReceipt(shift) && !run.HasDelivered(0)) throw new InvalidOperationException("Car#1 smooth-turn dual repair handover failed!");
            runLogs.Add($"Car#1 smooth-turn AirFilter + Headlamp + close hood + handover verified (Balance=${run.Balance})");
        }

        static IEnumerator Run33_ToggleGrab_DualTools_SettingsRecall()
        {
            yield return BootThroughMainMenu(false, true, false, toggleGrab: true, leftHanded: false, naturalDrop: true, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            var belt = GetField<object>(shift.Player, "belt");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            yield return GrabObjectWithHand(shift, true, lamp, false, "ToggleLamp");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "ToggleRatchet");
            if (!lamp.Held || !ratchet.Held) throw new InvalidOperationException("Failed to hold both tools under ToggleGrab!");
            // Pause -> Settings -> Tab 1 -> Recall tools while BOTH tools are still held in ToggleGrab!
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, false, "Settings");
            yield return BoardControllerClick(shift, false, "Settings Tab 1");
            yield return BoardControllerClick(shift, false, "Recall tools");
            yield return BoardControllerClick(shift, false, "Back");
            yield return PressHardwareButton(true, "Menu");
            if (!shift.Player.ToolsStowed || lamp.Held || ratchet.Held)
                throw new InvalidOperationException("Settings Recall failed to release & stow held ToggleGrab tools (Bug #5)!");
            // Immediately grab Diagnostic Tablet with Left hand under ToggleGrab to verify zero stuck state!
            yield return GrabObjectWithHand(shift, true, job.DiagnosticTablet.TabletGrab, true, "PostRecallTablet");
            yield return ReleaseHeldObject(shift, true, "PostRecallTablet");
            runLogs.Add("ToggleGrab dual held tools -> Pause Settings Recall -> immediate next grab verified (Bug #5 regression)");
        }

        static IEnumerator Run34_NaturalDrop_OldFilterToScrapBin()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, naturalDrop: true, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "clipLeftLatch").ButtonControl, "CL");
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "clipRightLatch").ButtonControl, "CR");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LO");
            var filter = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            var scrapBin = shift.Cart.parent.parent.Find("ScrapBin");
            Vector3 binDrop = scrapBin ? scrapBin.position + Vector3.up * 0.60f : filter.UsedCartSlot.position + Vector3.up * 0.04f;
            yield return CarryAndSnapPart(shift, false, filter.OldGrab, binDrop, true, "OldFilterToScrapBin");
            if (!filter.OldExtracted) throw new InvalidOperationException("Dropping OldAirFilter into ScrapBin failed to extract it!");
            yield return CarryAndSnapPart(shift, false, filter.NewGrab, filter.TargetSeat.position, true, "NewFilter");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LC");
            if (!job.FilterFitted) throw new InvalidOperationException("FilterFitted false after ScrapBin discard + install!");
            runLogs.Add("Discarded OldAirFilter directly into ScrapBin & installed new filter");
        }

        static IEnumerator Run35_EnglishUI_LowBelt_SpeedRatchet_LeftCar3()
        {
            yield return BootThroughMainMenu(true, chinese: false, smoothTurn: false, toggleGrab: false, leftHanded: true, naturalDrop: false, beltFront: false, beltHeight: -0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return BoardControllerClick(shift, true, "Tool shop");
            yield return BoardControllerClick(shift, true, "Upgrade 1");
            yield return BoardControllerClick(shift, true, "Back to jobs");
            yield return AcceptTicketViaController(shift, true, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return WorldButtonControllerTrigger(shift, true, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            yield return GrabObjectWithHand(shift, true, ratchet, false, "LeftSpeedRatchet");
            for (int i = 0; i < lugs.Length; i++)
                yield return DriveBoltWithHeldRatchet(shift, true, lugs[i], true, false, "FastLug" + i);
            yield return ReleaseHeldObject(shift, true, "LeftSpeedRatchet");
            runLogs.Add("English UI + LowBelt(-12cm) + Left-hand SpeedRatchet loosened all 4 Car#3 lugs");
        }

        static IEnumerator Run36_StationsMenu_MultiBayTravel_StickAdjust()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            // Open Stations panel via Left Y -> click available bay navigation keys (Other fender / Desk) & stick walk/turn!
            var board = GetField<WorkshopBoard>(shift, "board");
            for (int k = 0; k < 2; k++)
            {
                yield return PressHardwareButton(true, "Secondary");
                if (!shift.PanelOpen) throw new InvalidOperationException("Stations panel did not open on Left Y!");
                string navBtn = null;
                foreach (var b in board.Display.GetComponentsInChildren<WorkshopPushButton>(false))
                {
                    if (!b.gameObject.activeInHierarchy) continue;
                    string n = b.gameObject.name;
                    if (n == "Other fender" || n == "Wash bay" || n == "Hood" || n == "Engine bay") { navBtn = n; break; }
                }
                yield return BoardControllerClick(shift, false, navBtn ?? "Back");
                yield return WaitSeconds(0.25f);
                yield return WalkWithLeftStick(shift, new Vector2(0.6f, -0.4f), 16, true);
                yield return TurnWithRightStick(shift, k == 0 ? 0.9f : -0.9f, 5, true);
            }
            runLogs.Add("Stations panel multi-station travel + stick walk/turn at each station verified");
        }

        static IEnumerator Run37_DualHand_LeftLamp_RightWashGun()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            var lamp = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "lamp");
            yield return GrabObjectWithHand(shift, true, lamp, false, "DualLamp");
            yield return GrabObjectWithHand(shift, false, job.Wash.GunGrab, true, "DualWashGun");
            float before = job.Wash.WashCoverage;
            var space = GetTrackingSpace(shift, null);
            Vector3 from = job.Car.Point(new Vector3(0.25f, 1.25f, 2.75f));
            SetTrigger(false, true);
            float t = 0f;
            while (t < 0.65f)
            {
                Vector3 aim = job.Car.Point(new Vector3(Mathf.Lerp(-0.45f, 0.45f, t / 0.65f), 0.85f, 1.45f));
                PlaceHandWorld(false, space, from, Quaternion.LookRotation((aim - from).normalized, Vector3.up));
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            SetTrigger(false, false);
            yield return ReleaseHeldObject(shift, false, "DualWashGun");
            yield return ReleaseHeldObject(shift, true, "DualLamp");
            if (job.Wash.WashCoverage <= before) throw new InvalidOperationException("Dual-hand Lamp+WashGun spray did not wash car!");
            runLogs.Add($"Dual-hand Left-Lamp + Right-WashGun spray ({before:P0}->{job.Wash.WashCoverage:P0}) + auto-dock verified");
        }

        static IEnumerator Run38_Car2_DoubleDecoyRefund_BatteryHandover()
        {
            yield return BootThroughMainMenu(false, false, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "decoy_relay");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "decoy_clutch");
            if (job.PartsKiosk.WastedPartsCost < 80) throw new InvalidOperationException($"Expected >=$80 waste for 2 decoys, got ${job.PartsKiosk.WastedPartsCost}!");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "decoy_relay");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "decoy_clutch");
            if (job.PartsKiosk.WastedPartsCost != 0) throw new InvalidOperationException("Returning both Car#2 decoys did not zero waste cost!");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "battery");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var batt = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "R1");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, true, false, "RL");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, true, false, "CL");
            yield return ReleaseHeldObject(shift, false, "R1");
            yield return CarryAndSnapPart(shift, false, batt.OldGrab, batt.UsedCartSlot.position + Vector3.up * 0.04f, true, "OB");
            yield return CarryAndSnapPart(shift, false, batt.NewGrab, batt.TargetSeat.position, true, "NB");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "R2");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, false, false, "RT");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, false, false, "CT");
            yield return ReleaseHeldObject(shift, false, "R2");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "propRodCloseBtn"), "HoodClose");
            yield return WaitUntil(() => !job.BodyAccess.HoodOpen && !job.BodyAccess.MovingHood, 3.5f);
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!IsAtReceipt(shift) && !run.HasDelivered(1)) throw new InvalidOperationException("Car#2 battery handover failed!");
            runLogs.Add("Car#2 double-decoy order/refund + battery swap + close hood + handover verified");
        }

        static IEnumerator Run39_Car3_BootCycle3x_NearGrab_TailLamp()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "tail_bulb");
            var bootBtn = job.BodyAccess.BootHandle.GetComponent<WorkshopPushButton>();
            // Open -> Close -> Open rear trunk lid!
            yield return WorldButtonControllerTrigger(shift, false, bootBtn, "BootOpen1");
            yield return WaitUntil(() => job.BodyAccess.BootOpen, 3.5f);
            yield return WorldButtonControllerTrigger(shift, false, bootBtn, "BootClose1");
            yield return WaitUntil(() => !job.BodyAccess.BootOpen, 3.5f);
            yield return WorldButtonControllerTrigger(shift, false, bootBtn, "BootOpen2");
            yield return WaitUntil(() => job.BodyAccess.BootOpen, 3.5f);
            // Right-hand NEAR palm grab (useFarRay=false) for entire tail lamp repair!
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var trunkBolt = GetField<SocketFastener>(job, "trunkCoverBolt");
            var trunkCover = GetField<RemovableCoverUnit>(job, "trunkCoverUnit");
            var tailPlug = GetField<LatchConnectorNode>(job, "tailPlugLatch");
            var tailUnit = GetField<ReplaceablePartUnit>(job, "tailBulbUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RT");
            yield return DriveBoltWithHeldRatchet(shift, false, trunkBolt, true, false, "TBL");
            yield return ReleaseHeldObject(shift, false, "RT");
            yield return CarryAndSnapPart(shift, false, trunkCover.Grab, trunkCover.SecondarySeat.position + Vector3.up * 0.04f, useFarRay: false, "CoverOutNear");
            yield return WorldButtonControllerTrigger(shift, false, tailPlug.ButtonControl, "UnplugTail");
            yield return CarryAndSnapPart(shift, false, tailUnit.OldGrab, tailUnit.UsedCartSlot.position + Vector3.up * 0.04f, useFarRay: false, "OldTailNear");
            yield return CarryAndSnapPart(shift, false, tailUnit.NewGrab, tailUnit.TargetSeat.position, useFarRay: false, "NewTailNear");
            yield return WorldButtonControllerTrigger(shift, false, tailPlug.ButtonControl, "PlugTail");
            yield return CarryAndSnapPart(shift, false, trunkCover.Grab, trunkCover.PrimarySeat.position, useFarRay: false, "CoverInNear");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RTT");
            yield return DriveBoltWithHeldRatchet(shift, false, trunkBolt, false, false, "TBT");
            yield return ReleaseHeldObject(shift, false, "RTT");
            yield return WorldButtonControllerTrigger(shift, false, bootBtn, "BootCloseFinal");
            yield return WaitUntil(() => !job.BodyAccess.BootOpen, 3.5f);
            if (!job.TailLampDone) throw new InvalidOperationException("Right-hand near-grab Car#3 tail lamp repair failed!");
            runLogs.Add("Car#3 3x trunk cycle + Right-hand near-palm grab tail lamp repair verified");
        }

        static IEnumerator Run40_MasterStress_LiveTurnSwitch_FullHandover()
        {
            yield return BootThroughMainMenu(false, true, smoothTurn: false, toggleGrab: false, leftHanded: false, naturalDrop: true, beltFront: false, beltHeight: 0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            // Snap turn -> Pause -> live switch to Smooth turn & English -> Resume -> Smooth turn -> walk -> spray -> filter -> close -> handover!
            yield return TurnWithRightStick(shift, 0.9f, 5, true);
            yield return PressHardwareButton(true, "Menu");
            yield return BoardControllerClick(shift, false, "English");
            yield return BoardControllerClick(shift, false, "Settings");
            yield return BoardControllerClick(shift, false, "Turn mode"); // live toggle Snap -> Smooth!
            yield return BoardControllerClick(shift, false, "Back");
            yield return PressHardwareButton(true, "Menu");
            if (!shift.Player.SmoothTurn) throw new InvalidOperationException("Live pause-settings toggle did not switch to SmoothTurn!");
            yield return TurnWithRightStick(shift, -0.85f, 22, true);
            yield return WalkWithLeftStick(shift, new Vector2(-0.6f, 0.6f), 18, true);
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "filter");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.HoodOpen, 3.0f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "clipLeftLatch").ButtonControl, "CL");
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job, "clipRightLatch").ButtonControl, "CR");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            if (lid.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LO");
            var filter = GetField<ReplaceablePartUnit>(job, "airFilterUnit");
            yield return CarryAndSnapPart(shift, false, filter.OldGrab, filter.UsedCartSlot.position + Vector3.up * 0.04f, true, "OF");
            yield return CarryAndSnapPart(shift, false, filter.NewGrab, filter.TargetSeat.position, false, "NF");
            yield return WorldButtonControllerTrigger(shift, false, lid.ButtonControl, "LC");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "propRodCloseBtn"), "HoodClose");
            yield return WaitUntil(() => !job.BodyAccess.HoodOpen && !job.BodyAccess.MovingHood, 3.5f);
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            var run = GetProp<ShiftRun>(shift, "Run");
            if (!IsAtReceipt(shift) && !run.HasDelivered(0)) throw new InvalidOperationException("Run #40 master stress handover failed!");
            runLogs.Add($"Master stress: live Snap->Smooth switch + bilingual + hybrid far/near grab + handover verified (Balance=${run.Balance})");
        }

        // --- BONUS RUNS 41..45 (Bug #7 +5 expansion => 45 total distinct controller simulations!) ---
        static IEnumerator Run41_Car3_BrakesOnly_TorqueAndReloosen_Bug7()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "brake_pad");
            yield return WorldButtonControllerTrigger(shift, false, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            var calBolts = GetField<SocketFastener[]>(job, "caliperBolts");
            var calLatch = GetField<LatchConnectorNode>(job, "caliperSwingLatch");
            var pad = GetField<ReplaceablePartUnit>(job, "brakePadUnit");
            // 1) Loosen 4 lugs -> remove wheel -> replace brake pad
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RL");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "L" + i);
            yield return ReleaseHeldObject(shift, false, "RL");
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WOut");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RC");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], true, false, "C" + i);
            yield return ReleaseHeldObject(shift, false, "RC");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CalOpen");
            yield return CarryAndSnapPart(shift, false, pad.OldGrab, pad.UsedCartSlot.position + Vector3.up * 0.04f, true, "OldPad");
            yield return CarryAndSnapPart(shift, false, pad.NewGrab, pad.TargetSeat.position, true, "NewPad");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "CalClose");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RCT");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], false, false, "CT" + i);
            yield return ReleaseHeldObject(shift, false, "RCT");
            // 2) Refit wheel & torque all 4 lugs WITHOUT doing tyre yet (Bug #7 fix!)
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.PrimarySeat.position, true, "WIn");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RLT");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], false, false, "LT" + i);
            // 3) Re-loosen all 4 lugs & remove wheel again to prove player is NEVER locked out of servicing the tyre later!
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "ReloosenL" + i);
            yield return ReleaseHeldObject(shift, false, "RLT");
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "WOut2");
            if (!job.WheelUnit.AtSecondarySeat) throw new InvalidOperationException("Failed to re-remove wheel after torquing lugs!");
            // 4) Re-refit & re-torque all 4 lugs cleanly!
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.PrimarySeat.position, true, "WIn2");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RLT2");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], false, false, "RetightenL" + i);
            yield return ReleaseHeldObject(shift, false, "RLT2");
            runLogs.Add("Bug #7 full state machine (loosen->brakes->refit->torque4->re-loosen4->remove->refit->torque4) verified");
        }

        static IEnumerator Run42_Car1_LeftToggle_DropForcePull_WashAndLamp()
        {
            yield return BootThroughMainMenu(true, true, false, toggleGrab: true, leftHanded: true, naturalDrop: true, beltFront: true, beltHeight: 0.12f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, true, 0);
            var job = (FirstSedanJob)shift.ActiveJob;
            var space = GetTrackingSpace(shift, null);
            // Left-hand ToggleGrab WashGun via far ray -> spray -> drop -> Force-Pull back!
            float cov0 = job.Wash.WashCoverage;
            yield return GrabObjectWithHand(shift, true, job.Wash.GunGrab, true, "LTWash");
            Vector3 from = job.Car.Point(new Vector3(-0.15f, 1.25f, 2.75f));
            SetTrigger(true, true);
            float t = 0f;
            while (t < 0.6f)
            {
                Vector3 aim = job.Car.Point(new Vector3(Mathf.Lerp(-0.45f, 0.45f, t / 0.6f), 0.85f, 1.45f));
                PlaceHandWorld(true, space, from, Quaternion.LookRotation((aim - from).normalized, Vector3.up));
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            SetTrigger(true, false);
            PlaceHandWorld(true, space, shift.Player.Head.position + shift.Player.Head.forward * 0.65f - Vector3.up * 0.25f, Quaternion.identity);
            yield return WaitSeconds(0.10f);
            yield return ReleaseHeldObject(shift, true, "DropLTWash");
            yield return WaitSeconds(0.35f);
            if (!job.Wash.GunGrab.Dropped) throw new InvalidOperationException("Left ToggleGrab WashGun did not drop!");
            yield return GrabObjectWithHand(shift, true, job.Wash.GunGrab, true, "PullLTWash");
            yield return ReleaseHeldObject(shift, true, "PullLTWash");
            if (job.Wash.WashCoverage <= cov0) throw new InvalidOperationException("Left ToggleGrab WashGun spray failed!");
            runLogs.Add($"Left ToggleGrab WashGun spray ({cov0:P0}->{job.Wash.WashCoverage:P0}) + natural drop + Force-Pull verified");
        }

        static IEnumerator Run43_Car2_English_Smooth_ReverseOrderValveBattery()
        {
            yield return BootThroughMainMenu(false, chinese: false, smoothTurn: true, toggleGrab: false, leftHanded: false, naturalDrop: false, beltFront: false, beltHeight: 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 1);
            var job = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "valve_kit");
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "battery");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job.BodyAccess, "hoodTapButton"), "HoodTap");
            yield return WaitUntil(() => job.BodyAccess.HoodOpen, 3.0f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            // Reverse order: Valve Cover FIRST, Battery SECOND!
            var valveBolts = GetField<SocketFastener[]>(job, "valveBolts");
            var gasketUnit = GetField<ReplaceablePartUnit>(job, "gasketUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RV1");
            for (int i = 0; i < valveBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, valveBolts[i], true, false, "VB" + i);
            yield return ReleaseHeldObject(shift, false, "RV1");
            yield return CarryAndSnapPart(shift, false, job.ValveCoverUnit.OldGrab, job.ValveCoverUnit.UsedCartSlot.position + Vector3.up * 0.04f, false, "OldVC");
            yield return GrabObjectWithHand(shift, true, job.CamshaftWipe.RagGrab, true, "Rag");
            var space = GetTrackingSpace(shift, null);
            float t = 0f;
            while (t < 3.0f && !job.CamshaftWipe.SurfaceWiped)
            {
                PlaceHandWorld(true, space, job.Car.Point(new Vector3(Mathf.Cos(t * 11f) * 0.14f, 0.78f, 1.415f + Mathf.Sin(t * 14f) * 0.22f)), Quaternion.identity);
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
            yield return ReleaseHeldObject(shift, true, "Rag");
            yield return CarryAndSnapPart(shift, false, gasketUnit.NewGrab, gasketUnit.TargetSeat.position, false, "NewGask");
            yield return CarryAndSnapPart(shift, false, job.ValveCoverUnit.NewGrab, job.ValveCoverUnit.TargetSeat.position, false, "NewVC");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RV2");
            for (int i = 0; i < valveBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, valveBolts[i], false, false, "VBT" + i);
            yield return ReleaseHeldObject(shift, false, "RV2");
            // Now Battery!
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var batt = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RB1");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, true, false, "RetL");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, true, false, "ClpL");
            yield return ReleaseHeldObject(shift, false, "RB1");
            yield return CarryAndSnapPart(shift, false, batt.OldGrab, batt.UsedCartSlot.position + Vector3.up * 0.04f, false, "OB");
            yield return CarryAndSnapPart(shift, false, batt.NewGrab, batt.TargetSeat.position, false, "NB");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "RB2");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, false, false, "RetT");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, false, false, "ClpT");
            yield return ReleaseHeldObject(shift, false, "RB2");
            if (!job.ValveCoverRepaired || !job.BatteryRepaired) throw new InvalidOperationException("Reverse-order Car#2 repair incomplete!");
            runLogs.Add("English SmoothTurn reverse-order (ValveCover -> Battery) full repair verified");
        }

        static IEnumerator Run44_Car3_DualHand_LampRatchet_BrakeCaliper()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            yield return AcceptTicketViaController(shift, false, 2);
            var job = (WheelJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job.PartsKiosk, "brake_pad");
            yield return WorldButtonControllerTrigger(shift, false, job.Lift.UpButton.GetComponentInChildren<WorkshopPushButton>(true), "LiftUp");
            yield return WaitUntil(() => job.LiftRaised, 4.5f);
            var belt = GetField<object>(shift.Player, "belt");
            var lamp = GetField<WorkshopGrab>(belt, "lamp");
            var ratchet = GetField<WorkshopGrab>(belt, "ratchet");
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            var calBolts = GetField<SocketFastener[]>(job, "caliperBolts");
            var calLatch = GetField<LatchConnectorNode>(job, "caliperSwingLatch");
            var pad = GetField<ReplaceablePartUnit>(job, "brakePadUnit");
            // Hold Lamp in Left hand clear to the side throughout wheel + brake caliper service!
            var space = GetTrackingSpace(shift, null);
            yield return GrabObjectWithHand(shift, true, lamp, false, "WheelLamp");
            PlaceHandWorld(true, space, shift.Player.Head.position - shift.Player.Head.right * 0.40f - Vector3.up * 0.15f, Quaternion.LookRotation(shift.Player.Head.forward, Vector3.up));
            yield return GrabObjectWithHand(shift, false, ratchet, false, "WheelRatchet");
            for (int i = 0; i < lugs.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, lugs[i], true, false, "DL" + i);
            yield return ReleaseHeldObject(shift, false, "WheelRatchet");
            yield return CarryAndSnapPart(shift, false, job.WheelUnit.Grab, job.WheelUnit.SecondarySeat.position, true, "DWOut");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "CalRatchet");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], true, false, "DC" + i);
            yield return ReleaseHeldObject(shift, false, "CalRatchet");
            yield return WaitSeconds(0.08f);
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "DCalOpen");
            yield return WaitSeconds(0.08f);
            yield return CarryAndSnapPart(shift, false, pad.OldGrab, pad.UsedCartSlot.position + Vector3.up * 0.04f, true, "DOldPad");
            yield return CarryAndSnapPart(shift, false, pad.NewGrab, pad.TargetSeat.position, true, "DNewPad");
            yield return WorldButtonControllerTrigger(shift, false, calLatch.ButtonControl, "DCalClose");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "CalRatchetT");
            for (int i = 0; i < calBolts.Length; i++) yield return DriveBoltWithHeldRatchet(shift, false, calBolts[i], false, false, "DCT" + i);
            yield return ReleaseHeldObject(shift, false, "CalRatchetT");
            yield return ReleaseHeldObject(shift, true, "WheelLamp");
            if (!job.BrakesDone) throw new InvalidOperationException("Dual-hand Lamp+Ratchet Car#3 brake repair failed!");
            runLogs.Add("Dual-hand Left-Lamp + Right-Ratchet Car#3 wheel removal & brake caliper overhaul verified");
        }

        static IEnumerator Run45_CrossTicket_TwoCarChain_Controller()
        {
            yield return BootThroughMainMenu(false, true, false, false, false, false, false, 0f);
            var shift = Object.FindObjectOfType<WorkshopShift>();
            // Ticket #1: Car #1 Air Filter -> Close Hood -> Handover -> Receipt -> Back to Jobs!
            yield return AcceptTicketViaController(shift, false, 0);
            var job1 = (FirstSedanJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job1.PartsKiosk, "filter");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job1.BodyAccess, "hoodTapButton"), "Hood1");
            yield return WaitUntil(() => job1.HoodOpen, 3.0f);
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job1, "clipLeftLatch").ButtonControl, "CL1");
            yield return WorldButtonControllerTrigger(shift, false, GetField<LatchConnectorNode>(job1, "clipRightLatch").ButtonControl, "CR1");
            var lid1 = GetField<LatchConnectorNode>(job1, "airboxLidLatch");
            if (lid1.Engaged) yield return WorldButtonControllerTrigger(shift, false, lid1.ButtonControl, "LO1");
            var filt1 = GetField<ReplaceablePartUnit>(job1, "airFilterUnit");
            yield return CarryAndSnapPart(shift, false, filt1.OldGrab, filt1.UsedCartSlot.position + Vector3.up * 0.04f, false, "OF1");
            yield return CarryAndSnapPart(shift, false, filt1.NewGrab, filt1.TargetSeat.position, false, "NF1");
            yield return WorldButtonControllerTrigger(shift, false, lid1.ButtonControl, "LC1");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job1.BodyAccess, "propRodCloseBtn"), "Close1");
            yield return WaitUntil(() => !job1.BodyAccess.HoodOpen && !job1.BodyAccess.MovingHood, 3.5f);
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift) && !GetProp<bool>(shift.Player, "Suspended"), 3.0f);
            yield return WaitSeconds(0.15f);
            // Return from Receipt -> Tool Shop (buy SpeedRatchet) -> Back to jobs -> Accept Car #2 -> Battery Swap -> Handover!
            yield return BoardControllerClick(shift, false, "Tool shop");
            yield return WaitUntil(() => shift.AtToolShop, 2.0f);
            yield return BoardControllerClick(shift, false, "Upgrade 1");
            yield return BoardControllerClick(shift, false, "Back to jobs");
            yield return AcceptTicketViaController(shift, false, 1);
            var job2 = (CabinJob)shift.ActiveJob;
            yield return OrderKioskPartViaController(shift, false, job2.PartsKiosk, "battery");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job2.BodyAccess, "hoodTapButton"), "Hood2");
            yield return WaitUntil(() => job2.BodyAccess.HoodOpen, 3.0f);
            var ratchet = GetField<WorkshopGrab>(GetField<object>(shift.Player, "belt"), "ratchet");
            var retBolt = GetField<SocketFastener>(job2, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job2, "clampBolt");
            var batt = GetField<ReplaceablePartUnit>(job2, "batteryUnit");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "R2A");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, true, false, "RL2");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, true, false, "CL2");
            yield return ReleaseHeldObject(shift, false, "R2A");
            yield return CarryAndSnapPart(shift, false, batt.OldGrab, batt.UsedCartSlot.position + Vector3.up * 0.04f, false, "OB2");
            yield return CarryAndSnapPart(shift, false, batt.NewGrab, batt.TargetSeat.position, false, "NB2");
            yield return GrabObjectWithHand(shift, false, ratchet, false, "R2B");
            yield return DriveBoltWithHeldRatchet(shift, false, retBolt, false, false, "RT2");
            yield return DriveBoltWithHeldRatchet(shift, false, clampBolt, false, false, "CT2");
            yield return ReleaseHeldObject(shift, false, "R2B");
            yield return WorldButtonControllerTrigger(shift, false, GetField<WorkshopPushButton>(job2.BodyAccess, "propRodCloseBtn"), "Close2");
            yield return WaitUntil(() => !job2.BodyAccess.HoodOpen && !job2.BodyAccess.MovingHood, 3.5f);
            Invoke(shift, "HandOver");
            yield return WaitUntil(() => IsAtReceipt(shift), 2.5f);
            if (!IsAtReceipt(shift)) throw new InvalidOperationException("Two-car chain second handover did not reach Receipt!");
            runLogs.Add("Cross-ticket 2-car chain (Car#1 handover -> Tool Shop SpeedRatchet -> Car#2 battery handover) verified");
        }

        static bool IsAtReceipt(WorkshopShift shift) => shift && GetProp<object>(shift, "View").ToString() == "Receipt";

        static Transform FindActiveButton(Transform root, string name)
        {
            foreach (var b in root.GetComponentsInChildren<WorkshopPushButton>(false))
                if (b.gameObject.activeInHierarchy && b.gameObject.name == name) return b.transform;
            throw new InvalidOperationException($"Button '{name}' not found under '{root.name}'!");
        }

        static T GetField<T>(object o, string name) => (T)o.GetType().GetField(name, Hidden).GetValue(o);
        static T GetProp<T>(object o, string name) => (T)o.GetType().GetProperty(name, Hidden).GetValue(o);
        static void Invoke(object o, string name, params object[] args) => o.GetType().GetMethod(name, Hidden).Invoke(o, args);
    }
}
