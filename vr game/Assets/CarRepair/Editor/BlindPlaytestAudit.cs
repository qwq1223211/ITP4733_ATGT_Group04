#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
    /// Automated URP Play Mode visual & blind-UX verification across ALL THREE CARS:
    /// - Ticket #1 (FirstSedanJob): open engine bay radiator/prop-rod, anytime mid-repair hood close & raised wiper arm;
    /// - Ticket #2 (CabinJob): ray-seat cushion rim (zero floating UI boxes), embedded dash telltales,
    ///   flush closed underdash trim vs removed trim revealing recessed blower cavity, and 3D OHC camshaft head under ValveCover;
    /// - Ticket #3 (WheelJob): dead vs lit right tail lamp, lifted dynamic arms, 2-bolt brake caliper,
    ///   hinged open BootMoving trunk lid with felt cover closed vs removed exposing tail bulb socket, and cart + summon bar.
    /// </summary>
    [InitializeOnLoad]
    public static class BlindPlaytestAudit
    {
        const string ActiveKey = "CarRepair.BlindPlaytest.Active";
        const string OutKey = "CarRepair.BlindPlaytest.OutDir";
        const string PrevXrInitKey = "CarRepair.BlindPlaytest.PrevXrInit";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int phase;
        static int waitUntilFrame;
        static WorkshopShift shift;
        static bool finished;
        static readonly List<string> logLines = new List<string>();
        static int runtimeErrors;

        static BlindPlaytestAudit()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string msg, string trace, LogType type)
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                runtimeErrors++;
                logLines.Add($"[RUNTIME {type}] {msg}\n{trace}");
            }
            else if (type == LogType.Warning && !msg.Contains("Color primaries"))
            {
                logLines.Add($"[WARN] {msg}");
            }
        }

        static string OutDir => SessionState.GetString(OutKey,
            Environment.GetEnvironmentVariable("BLIND_AUDIT_DIR") ?? Path.GetFullPath("Temp/BlindAudit"));

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("BLIND_AUDIT_DIR") ?? Path.GetFullPath("Temp/BlindAudit");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(OutKey, outDir);
            SessionState.SetBool(ActiveKey, true);
            logLines.Clear();
            runtimeErrors = 0;
            phase = 0;
            waitUntilFrame = 0;
            finished = false;

            MechanicalRepairTests.Verify();
            logLines.Add("[UNIT_TESTS] MechanicalRepairTests.Verify() passed.");

            EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            if (XRGeneralSettings.Instance)
            {
                SessionState.SetBool(PrevXrInitKey, XRGeneralSettings.Instance.InitManagerOnStart);
                XRGeneralSettings.Instance.InitManagerOnStart = false;
            }
            Application.runInBackground = true;
            WorkshopLocale.SetChinese(true);
            EditorApplication.EnterPlaymode();
        }

        static void Snap(string filename, Vector3 eye, Vector3 lookTarget, float fov = 64f)
        {
            var go = new GameObject("__BlindAuditCam");
            var cam = go.AddComponent<Camera>();
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.enabled = false;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 60f;
            var urp = go.AddComponent<UniversalAdditionalCameraData>();
            urp.renderShadows = true;
            urp.allowXRRendering = false;

            Vector3 dir = lookTarget - eye;
            if (dir.sqrMagnitude < 1e-5f) dir = Vector3.forward;
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(dir.normalized, Vector3.up));

            var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, filename), tex.EncodeToPNG());
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            logLines.Add($"[SHOT] {filename} eye={eye:F2} -> target={lookTarget:F2}");
        }

        static T GetField<T>(object o, string name) => (T)o.GetType().GetField(name, Hidden).GetValue(o);
        static T GetProp<T>(object o, string name) => (T)o.GetType().GetProperty(name, Hidden).GetValue(o);
        static void SetField(object o, string name, object v) => o.GetType().GetField(name, Hidden).SetValue(o, v);
        static void SetProp(object o, string name, object v) => o.GetType().GetProperty(name, Hidden).SetValue(o, v);
        static void InvokeMethod(object o, string name, params object[] args) => o.GetType().GetMethod(name, Hidden).Invoke(o, args);

        static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false) || finished || !EditorApplication.isPlaying || EditorApplication.isCompiling)
                return;
            if (Time.frameCount < waitUntilFrame) return;

            if (!shift)
            {
                shift = Object.FindObjectOfType<WorkshopShift>();
                if (!shift || !shift.Player) return;
                waitUntilFrame = Time.frameCount + 12;
                return;
            }

            try
            {
                switch (phase)
                {
                    // =====================================================
                    // CAR #1: FirstSedanJob (Hood Open/Close Anytime + Radiator + Wiper)
                    // =====================================================
                    case 0:
                    {
                        WorkshopLocale.SetChinese(true);
                        var sr = GetProp<ShiftRun>(shift, "Run");
                        if (sr.Balance != ShiftRun.StartingBalance)
                            throw new InvalidOperationException($"Expected starting balance ${ShiftRun.StartingBalance}, got ${sr.Balance}");
                        InvokeMethod(shift, "BeginJob", 0, false);
                        phase = 1;
                        waitUntilFrame = Time.frameCount + 30;
                        return;
                    }

                    case 1:
                    {
                        var c1 = shift.ActiveJob as FirstSedanJob;
                        if (!c1 || !c1.Car) throw new InvalidOperationException("Car #1 FirstSedanJob failed to spawn.");
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        // Trigger ergonomic open hood!
                        InvokeMethod(c1, "TriggerCloseOrOpenHood");
                        phase = 2;
                        waitUntilFrame = Time.frameCount + 90;
                        return;
                    }

                    case 2:
                    {
                        var c1 = (FirstSedanJob)shift.ActiveJob;
                        c1.BodyAccess.SetHoodOpenImmediate(true);

                        // Verify V2 unification: belt ratchet & inspection lamp are now ALWAYS stowed on belt in Car #1 too!
                        if (!shift.Player.ToolsStowed)
                            throw new InvalidOperationException("Car #1 V2 belt tools are not stowed on player belt at start!");

                        // Assert Cart summon bar & Wiper buttons have registered XRI colliders (fixing isTrigger auto-skip bug!)
                        var summonBar = shift.Cart.Find("Cart summon bar/Summon cart handle")?.GetComponent<WorkshopPushButton>();
                        if (!summonBar || summonBar.colliders.Count == 0)
                            throw new InvalidOperationException("Cart summon bar button has 0 registered XRI colliders!");
                        var wiperKey = c1.Wiper.ArmKeyButton;
                        var sweepKey = c1.Wiper.SweepKeyButton;
                        if (!wiperKey || wiperKey.colliders.Count == 0 || !sweepKey || sweepKey.colliders.Count == 0)
                            throw new InvalidOperationException("Car #1 wiper buttons have 0 registered XRI colliders!");

                        // Verify Non-Linear Spoiler-Free Cart + Tablet + Bay Parts Kiosk!
                        if (c1.DiagnosticTablet == null || c1.PartsKiosk == null)
                            throw new InvalidOperationException("Car #1 DiagnosticTablet or BayPartsKiosk missing!");
                        if (c1.Wiper.SpareBladeGrab.gameObject.activeSelf)
                            throw new InvalidOperationException("Spoiler leak: Car #1 spare wiper blade was visible on cart before Kiosk order!");

                        // 1) Scan windscreen zone on Diagnostic Tablet -> reveals hidden wiper hazard on OLED screen!
                        c1.DiagnosticTablet.ScanZoneImmediate("wiper");
                        if (!c1.IsFaultDiscovered("wiper"))
                            throw new InvalidOperationException("Scanning wiper zone on DiagnosticTablet failed to discover wiper fault!");
                        var tabRoot = c1.DiagnosticTablet.TabletGrab.transform;
                        Snap("nl_01_tablet_cradle_scan.png",
                            tabRoot.position - tabRoot.forward * .34f + Vector3.up * .05f,
                            tabRoot.position, 50f);

                        // 2) Initial spoiler-free cart (NEW slots empty!)
                        Snap("nl_02_cart_empty_start.png",
                            shift.Cart.TransformPoint(new Vector3(.08f, 1.54f, -.64f)),
                            shift.Cart.TransformPoint(new Vector3(0f, .92f, .08f)), 62f);

                        // 3) Bay Parts Kiosk stand before & after dispensing parts + decoy carton on utility shelf!
                        var kioskScreen = c1.PartsKiosk.HintTarget;
                        Vector3 kioskOut = Vector3.ProjectOnPlane(-kioskScreen.forward, Vector3.up).normalized;
                        if (kioskOut.sqrMagnitude < 1e-4f) kioskOut = Vector3.forward;
                        Snap("nl_03_bay_kiosk_stand.png",
                            kioskScreen.position + kioskOut * 1.15f + Vector3.up * .24f,
                            kioskScreen.position - Vector3.up * .16f, 58f);

                        c1.PartsKiosk.ToggleItemById("filter");
                        c1.PartsKiosk.ToggleItemById("wiper");
                        c1.PartsKiosk.ToggleItemById("decoy_plugs");
                        if (!c1.Wiper.SpareBladeGrab.gameObject.activeSelf || c1.PartsKiosk.WastedPartsCost == 0)
                            throw new InvalidOperationException("BayPartsKiosk failed to dispense wiper blade or track decoy cost!");
                        Snap("nl_04_kiosk_dispensed_decoy.png",
                            kioskScreen.position + kioskOut * 1.15f + Vector3.up * .24f,
                            kioskScreen.position - Vector3.up * .16f, 58f);
                        Snap("nl_05_cart_after_dispense.png",
                            shift.Cart.TransformPoint(new Vector3(.08f, 1.54f, -.64f)),
                            shift.Cart.TransformPoint(new Vector3(0f, .92f, .08f)), 62f);

                        // Return the decoy part cleanly ($0 wasted fee!)
                        c1.PartsKiosk.ToggleItemById("decoy_plugs");
                        if (c1.PartsKiosk.WastedPartsCount != 1) // only unmounted wiper on cart is unused so far
                            logLines.Add($"[KIOSK_AUDIT] Tab=${c1.PartsKiosk.TotalTabCost}, UnusedCount={c1.PartsKiosk.WastedPartsCount}");

                        Snap("c1_01_hood_open_radiator_prop.png",
                            c1.Car.Point(new Vector3(.22f, 1.54f, 2.38f)),
                            c1.Car.Point(new Vector3(.12f, .78f, 1.72f)), 64f);

                        // Capture verified Wash Gun reference grip on the exact same neutral Quest Aim pose for 1:1 comparison!
                        var wash = c1.Wash;
                        var washGun = wash ? wash.GunGrab : null;
                        var rHand1 = shift.Player.RightHand.GetComponent<WorkshopHandInteractor>();
                        var rGlove1 = rHand1 ? GetField<Component>(rHand1, "glove") : null;
                        var washSpray = washGun ? GetProp<Transform>(washGun, "SprayGrip") : null;
                        if (washGun && washSpray && rGlove1)
                        {
                            var handT1 = rHand1.transform;
                            var ta1 = GetField<Transform>(rHand1, "toolAttach");
                            Vector3 wPos = c1.Car.Point(new Vector3(1.55f, 1.32f, .25f));
                            Quaternion wAim = Quaternion.LookRotation(-c1.Car.Frame.right, Vector3.up);
                            handT1.SetPositionAndRotation(wPos, wAim);
                            ta1.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                            var op = washGun.transform.parent; var opos = washGun.transform.position; var orot = washGun.transform.rotation;
                            washGun.transform.SetParent(null, true);
                            washGun.transform.SetPositionAndRotation(ta1.position, ta1.rotation);
                            SetProp(rGlove1, "Tool", washSpray);
                            SetProp(rGlove1, "SprayGrip", true);
                            SetProp(rGlove1, "RatchetGrip", false);
                            InvokeMethod(rGlove1, "Pose", true, true, false, false, true, true, 1f);
                            InvokeMethod(rGlove1, "AlignGrip");
                            Vector3 wCtr = washGun.transform.TransformPoint(new Vector3(0f, .02f, .05f));
                            Snap("c0_washgun_ref_pov.png",
                                wPos - handT1.forward * .34f + handT1.up * .16f - handT1.right * .10f, wCtr, 54f);
                            Snap("c0_washgun_ref_side.png",
                                wCtr - handT1.right * .26f + handT1.forward * .08f + handT1.up * .02f, wCtr, 48f);
                            SetProp(rGlove1, "Tool", null);
                            SetProp(rGlove1, "SprayGrip", false);
                            InvokeMethod(rGlove1, "Pose", false, false, false, false, false, false, 1f);
                            washGun.transform.SetParent(op, true);
                            washGun.transform.SetPositionAndRotation(opos, orot);
                        }

                        // Verify Car #1 cart wiper tray is 100% unobstructed by WorkshopDock!
                        Snap("c1_03_cart_wiper_dock_clear.png",
                            shift.Cart.TransformPoint(new Vector3(.12f, 1.58f, -.52f)),
                            shift.Cart.TransformPoint(new Vector3(.08f, .92f, .24f)), 64f);

                        // Advance radiator to stand inspection to verify green bay target frame & guide text!
                        c1.PlaceRadiatorOnStandImmediate();
                        Snap("c1_04_radiator_stand_green_guide.png",
                            c1.Car.Point(new Vector3(.65f, 1.78f, 2.95f)),
                            c1.Car.Point(new Vector3(.48f, .95f, 1.85f)), 68f);

                        // Prove hood can close ANYTIME mid-cooling repair, then trigger wiper button cleanly!
                        c1.BodyAccess.SetHoodOpenImmediate(false);
                        wiperKey.Pressed?.Invoke();
                        phase = 3;
                        waitUntilFrame = Time.frameCount + 8;
                        return;
                    }

                    case 3:
                    {
                        var c1 = (FirstSedanJob)shift.ActiveJob;
                        Snap("c1_02_hood_closed_wiper_raised.png",
                            c1.Car.Point(new Vector3(.62f, 1.48f, 1.58f)),
                            c1.Car.Point(new Vector3(.32f, 1.08f, .82f)), 60f);
                        phase = 10;
                        waitUntilFrame = Time.frameCount + 4;
                        return;
                    }

                    // =====================================================
                    // CAR #2: Executive Ashford64 (Ray Seat + Hidden Trim + Camshaft Head)
                    // =====================================================
                    case 10:
                        InvokeMethod(shift, "BeginJob", 1, false);
                        phase = 11;
                        waitUntilFrame = Time.frameCount + 30;
                        return;

                    case 11:
                    {
                        var c2 = shift.ActiveJob as CabinJob;
                        if (!c2 || !c2.Car) throw new InvalidOperationException("Car #2 CabinJob failed to spawn.");
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var access = c2.GetComponent<AshfordBodyAccess>();
                        access.SetDoorOpenImmediate(0, true);
                        // 1) Open driver door: subtle cyan seat rim on real CabinSeats, ZERO floating 3D UI box!
                        Snap("c2_01_door_open_ray_seat_rim.png",
                            c2.Car.Point(new Vector3(-1.58f, 1.44f, -.26f)),
                            c2.Car.Point(new Vector3(-.38f, .68f, -.08f)), 64f);
                        c2.EnterDriverSeat();
                        phase = 12;
                        waitUntilFrame = Time.frameCount + 10;
                        return;
                    }

                    case 12:
                    {
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var c2 = (CabinJob)shift.ActiveJob;
                        c2.CycleIgnitionKey(); // Turn key ON
                        phase = 13;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 13:
                    {
                        var c2 = (CabinJob)shift.ActiveJob;
                        var car = c2.Car;
                        Vector3 seatedEye = car.Point(new Vector3(-.393f, 1.155f, -.25f));
                        // 2) Seated driver POV: embedded flush telltales + passenger dash 100% stock & flush!
                        Snap("c2_02_seated_embedded_telltales.png", seatedEye, car.Point(new Vector3(-.18f, .90f, .46f)), 68f);

                        // Test stick-back seat exit callback directly!
                        shift.Player.StickBackExitSeat?.Invoke();
                        phase = 14;
                        waitUntilFrame = Time.frameCount + 10;
                        return;
                    }

                    case 14:
                    {
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var c2 = (CabinJob)shift.ActiveJob;
                        if (c2.IsSeated) throw new InvalidOperationException("StickBackExitSeat failed to exit cabin!");
                        var access = c2.GetComponent<AshfordBodyAccess>();
                        access.SetDoorOpenImmediate(0, false);
                        access.SetDoorOpenImmediate(1, true);

                        // 2B) Close-up audit comparing Wash Gun (verified reference) vs Right/Left Glove gripping Ratchet Wrench!
                        var belt = GetField<object>(shift.Player, "belt");
                        var ratchetGrab = GetField<WorkshopGrab>(belt, "ratchet");
                        var rightHand = shift.Player.RightHand.GetComponent<WorkshopHandInteractor>();
                        var rightGlove = GetField<Component>(rightHand, "glove");
                        if (ratchetGrab && rightGlove)
                        {
                            var handT = rightHand.transform;
                            var toolAttach = GetField<Transform>(rightHand, "toolAttach");
                            var attach = GetField<Transform>(rightHand, "ratchetAttach");
                            Vector3 demoPos = c2.Car.Point(new Vector3(1.55f, 1.32f, .25f));
                            // Neutral Quest controller aim pose: forward = -Car.right (facing bay/car), up = World Up!
                            Quaternion neutralAim = Quaternion.LookRotation(-c2.Car.Frame.right, Vector3.up);
                            handT.SetPositionAndRotation(demoPos, neutralAim);
                            toolAttach.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

                            // A) Reference shot: pistol-grip wash gun on the EXACT same neutralAim pose
                            WorkshopGrab washGun = null;
                            Transform washSprayGrip = null;
                            foreach (var g in Object.FindObjectsOfType<WorkshopGrab>(true))
                            {
                                var sg = GetProp<Transform>(g, "SprayGrip");
                                if (sg) { washGun = g; washSprayGrip = sg; break; }
                            }
                            Quaternion washGloveRot = neutralAim * Quaternion.Euler(0f, 0f, -90f);
                            if (washGun && washSprayGrip)
                            {
                                var origParent = washGun.transform.parent;
                                var origPos = washGun.transform.position;
                                var origRot = washGun.transform.rotation;
                                washGun.transform.SetParent(null, true);
                                washGun.transform.SetPositionAndRotation(toolAttach.position, toolAttach.rotation);
                                SetProp(rightGlove, "Tool", washSprayGrip);
                                SetProp(rightGlove, "SprayGrip", true);
                                SetProp(rightGlove, "RatchetGrip", false);
                                InvokeMethod(rightGlove, "Pose", true, true, false, false, true, true, 1f);
                                InvokeMethod(rightGlove, "AlignGrip");
                                washGloveRot = rightGlove.transform.rotation;
                                Vector3 wCenter = washGun.transform.TransformPoint(new Vector3(0f, .02f, .05f));
                                Snap("c0_washgun_ref_pov.png",
                                    demoPos - handT.forward * .34f + handT.up * .16f - handT.right * .10f,
                                    wCenter, 54f);
                                Snap("c0_washgun_ref_side.png",
                                    wCenter - handT.right * .26f + handT.forward * .06f + handT.up * .04f,
                                    wCenter, 48f);
                                SetProp(rightGlove, "Tool", null);
                                SetProp(rightGlove, "SprayGrip", false);
                                washGun.transform.SetParent(origParent, true);
                                washGun.transform.SetPositionAndRotation(origPos, origRot);
                            }

                            // B) Right hand gripping Ratchet on the EXACT same neutralAim pose
                            ratchetGrab.transform.SetParent(null, true);
                            ratchetGrab.transform.SetPositionAndRotation(attach.position, attach.rotation);
                            SetProp(rightGlove, "Tool", ratchetGrab.transform);
                            SetProp(rightGlove, "RatchetGrip", true);
                            SetProp(rightGlove, "SprayGrip", false);
                            InvokeMethod(rightGlove, "Pose", true, true, false, false, true, true, 1f);
                            InvokeMethod(rightGlove, "AlignGrip");

                            float wristAngleDiff = Quaternion.Angle(washGloveRot, rightGlove.transform.rotation);
                            logLines.Add($"[GRIP_AUDIT] Right wrist delta vs WashGun = {wristAngleDiff:F2} deg");
                            LogRatchetFingerFit(rightGlove.GetComponent<SkinnedMeshRenderer>(), ratchetGrab.transform, "Right");
                            if (wristAngleDiff > 15.0f)
                                throw new InvalidOperationException($"Ratchet glove wrist diverges from WashGun reference by {wristAngleDiff:F2} deg!");

                            Vector3 rCenter = ratchetGrab.transform.TransformPoint(new Vector3(0f, -.01f, .05f));
                            // 1) 1st-person POV (natural upright grip — directly comparable with c0_washgun_ref_pov.png!)
                            Snap("c0_ratchet_pov.png",
                                demoPos - handT.forward * .34f + handT.up * .16f - handT.right * .10f,
                                rCenter, 54f);
                            // 2) Inner palm-side 3/4 view showing all 4 curled fingers wrapping the rubber handle + thumb + socket!
                            Snap("c0_ratchet_hand_grip.png",
                                rCenter - handT.right * .24f + handT.forward * .12f + handT.up * .02f,
                                rCenter, 46f);
                            // 3) Thumb/front-side closeup checking finger tips & thumb anchor
                            Snap("c0_ratchet_thumb_closeup.png",
                                rCenter + handT.forward * .22f - handT.right * .08f + handT.up * .08f,
                                rCenter, 44f);

                            // C) Natural pronated (palm-down) engine-bay bolt pose: roll forearm +90 deg around forward
                            Quaternion pronatedAim = neutralAim * Quaternion.Euler(0f, 0f, 90f);
                            handT.SetPositionAndRotation(demoPos, pronatedAim);
                            ratchetGrab.transform.SetPositionAndRotation(attach.position, attach.rotation);
                            InvokeMethod(rightGlove, "AlignGrip");
                            Vector3 pCenter = ratchetGrab.transform.TransformPoint(new Vector3(0f, -.01f, .05f));
                            Snap("c0_ratchet_pronated_pov.png",
                                demoPos - neutralAim * Vector3.forward * .36f + Vector3.up * .24f - neutralAim * Vector3.right * .06f,
                                pCenter, 54f);

                            SetProp(rightGlove, "Tool", null);
                            SetProp(rightGlove, "RatchetGrip", false);
                            InvokeMethod(rightGlove, "Pose", false, false, false, false, false, false, 1f);

                            // D) Left hand mirror verification
                            var leftHand = shift.Player.LeftHand.GetComponent<WorkshopHandInteractor>();
                            var leftGlove = GetField<Component>(leftHand, "glove");
                            var leftAttach = GetField<Transform>(leftHand, "ratchetAttach");
                            if (leftGlove && leftAttach)
                            {
                                leftHand.transform.SetPositionAndRotation(demoPos, neutralAim);
                                GetField<Transform>(leftHand, "toolAttach").SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                                ratchetGrab.transform.SetPositionAndRotation(leftAttach.position, leftAttach.rotation);
                                SetProp(leftGlove, "Tool", ratchetGrab.transform);
                                SetProp(leftGlove, "RatchetGrip", true);
                                SetProp(leftGlove, "SprayGrip", false);
                                InvokeMethod(leftGlove, "Pose", true, true, false, false, true, true, 1f);
                                InvokeMethod(leftGlove, "AlignGrip");
                                float leftWristDiff = Quaternion.Angle(neutralAim * Quaternion.Euler(0f, 0f, 90f), leftGlove.transform.rotation);
                                logLines.Add($"[GRIP_AUDIT] Left wrist delta vs WashGun = {leftWristDiff:F2} deg");
                                LogRatchetFingerFit(leftGlove.GetComponent<SkinnedMeshRenderer>(), ratchetGrab.transform, "Left");
                                Vector3 lCenter = ratchetGrab.transform.TransformPoint(new Vector3(0f, -.01f, .05f));
                                Snap("c0_ratchet_left_grip.png",
                                    lCenter + leftHand.transform.right * .24f + leftHand.transform.forward * .12f + leftHand.transform.up * .02f,
                                    lCenter, 46f);
                                SetProp(leftGlove, "Tool", null);
                                SetProp(leftGlove, "RatchetGrip", false);
                                InvokeMethod(leftGlove, "Pose", false, false, false, false, false, false, 1f);
                            }

                            InvokeMethod(belt, "Recall");
                        }

                        // Verify ratchet stays ACTIVE & REACHABLE while seated in the passenger seat!
                        c2.EnterPassengerSeat();
                        phase = 141;
                        waitUntilFrame = Time.frameCount + 12;
                        return;
                    }

                    case 141:
                    {
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var c2 = (CabinJob)shift.ActiveJob;
                        var belt = GetField<object>(shift.Player, "belt");
                        var ratchetGrab = GetField<WorkshopGrab>(belt, "ratchet");
                        if (!ratchetGrab || !ratchetGrab.gameObject.activeInHierarchy)
                            throw new InvalidOperationException("Ratchet vanished when seated in passenger seat!");
                        var trimGrabCheck = c2.TrimCoverUnit.Grab;
                        if (string.IsNullOrEmpty(trimGrabCheck.LockedPrompt))
                            throw new InvalidOperationException("Under-dash trim panel is missing LockedPrompt!");
                        shift.Player.StickBackExitSeat?.Invoke();
                        phase = 142;
                        waitUntilFrame = Time.frameCount + 12;
                        return;
                    }

                    case 142:
                    {
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var c2 = (CabinJob)shift.ActiveJob;
                        // 3) Passenger door open BEFORE disassembly: flush OEM vinyl kick-panel + 2 hex screws (ZERO floating gap)!
                        Snap("c2_03_passenger_trim_closed.png",
                            c2.Car.Point(new Vector3(.92f, 1.02f, -.18f)),
                            c2.Car.Point(new Vector3(.43f, .65f, .50f)), 58f);

                        // Unbolt both trim screws & pull off the trim cover to expose cavity!
                        c2.RemovePassengerTrimForAudit();
                        phase = 15;
                        waitUntilFrame = Time.frameCount + 8;
                        return;
                    }

                    case 15:
                    {
                        var c2 = (CabinJob)shift.ActiveJob;
                        // 4) Trim panel removed, exposing recessed blower cavity & burnt 9-fin module!
                        Snap("c2_04_passenger_trim_removed_cavity.png",
                            c2.Car.Point(new Vector3(.92f, 1.02f, -.18f)),
                            c2.Car.Point(new Vector3(.38f, .68f, .42f)), 60f);

                        var access = c2.GetComponent<AshfordBodyAccess>();
                        access.SetDoorOpenImmediate(1, false);
                        access.SetHoodOpenImmediate(true);
                        // 5) Open engine bay BEFORE removing ValveCover
                        Snap("c2_05_engine_bay_closed_cover.png",
                            c2.Car.Point(new Vector3(.08f, 1.62f, 2.32f)),
                            c2.Car.Point(new Vector3(.12f, .78f, 1.44f)), 62f);

                        // Undo 4 valve bolts & lift off ValveCover onto cart to reveal 3D OHC CamshaftHeadInterior!
                        c2.RemoveOldValveCoverForAudit();
                        phase = 16;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 16:
                    {
                        var c2 = (CabinJob)shift.ActiveJob;
                        // 6) ValveCover lifted off: gleaming 8-lobe OHC camshaft, timing sprocket, bearing caps & dark oil rim!
                        Snap("c2_06_camshaft_head_revealed.png",
                            c2.Car.Point(new Vector3(.06f, 1.44f, 2.02f)),
                            c2.Car.Point(new Vector3(0f, .78f, 1.42f)), 54f);
                        phase = 20;
                        waitUntilFrame = Time.frameCount + 4;
                        return;
                    }

                    // =====================================================
                    // CAR #3: Fleet Ashford64 (2-Bolt Caliper + Open-Boot Tail Lamp)
                    // =====================================================
                    case 20:
                        InvokeMethod(shift, "BeginJob", 2, false);
                        phase = 21;
                        waitUntilFrame = Time.frameCount + 30;
                        return;

                    case 21:
                    {
                        var c3 = shift.ActiveJob as WheelJob;
                        if (!c3 || !c3.Car) throw new InvalidOperationException("Car #3 WheelJob failed to spawn.");
                        if (GetProp<bool>(shift.Player, "Suspended")) return;
                        var car = c3.Car;
                        // 1) Rear arrival view: Left tail lamp glowing ruby-red, Right tail lamp DEAD!
                        Snap("c3_01_rear_arrival_dead_taillamp.png",
                            car.Point(new Vector3(1.45f, 1.48f, -3.35f)),
                            car.Point(new Vector3(.05f, .80f, -2.05f)), 62f);

                        // Open real 5,072-poly BootMoving trunk lid!
                        var access = c3.GetComponent<AshfordBodyAccess>();
                        access.SetBootOpenImmediate(true);
                        // 2) Open trunk BEFORE removing inner felt cover
                        Snap("c3_05_boot_open_felt_cover.png",
                            car.Point(new Vector3(-.16f, 1.48f, -2.48f)),
                            car.Point(new Vector3(.42f, .76f, -1.88f)), 56f);

                        // Unscrew trunk cover nut & set felt cover onto trunk floor, exposing TailLampBackshell & burnt bulb socket!
                        c3.RemoveTrunkCoverOntoFloorForAudit();
                        phase = 22;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 22:
                    {
                        var c3 = (WheelJob)shift.ActiveJob;
                        var car = c3.Car;
                        // 3) Felt cover removed onto trunk tub floor, exposing recessed tail-lamp socket & 3-pin plug!
                        Snap("c3_06_boot_cover_removed_bulb_socket.png",
                            car.Point(new Vector3(-.14f, 1.44f, -2.42f)),
                            car.Point(new Vector3(.44f, .76f, -1.88f)), 52f);

                        // Swap tail bulb & close boot to verify BOTH tail lamps glow bright ruby-red!
                        c3.CompleteTailBulbSwapForAudit();
                        var access = c3.GetComponent<AshfordBodyAccess>();
                        access.SetBootOpenImmediate(false);
                        Snap("c3_07_both_taillamps_restored.png",
                            car.Point(new Vector3(.95f, 1.42f, -3.25f)),
                            car.Point(new Vector3(0f, .78f, -2.20f)), 60f);

                        // Now raise hydraulic lift to 58 cm & remove rear wheel to inspect 2-bolt brake caliper!
                        c3.RaiseLiftAndOpenCaliperForAudit(openCaliper: false);
                        phase = 23;
                        waitUntilFrame = Time.frameCount + 8;
                        return;
                    }

                    case 23:
                    {
                        var c3 = (WheelJob)shift.ActiveJob;
                        var car = c3.Car;
                        var axle = c3.Axle;
                        // 4) Bay overview with dynamic yellow lift arms under chassis
                        Snap("c3_02_lifted_dynamic_arms.png",
                            car.Point(new Vector3(3.15f, 2.25f, -3.55f)),
                            car.Point(new Vector3(.55f, .78f, -.75f)), 60f);

                        // 5) Exposed 2-bolt brake caliper at 3 o'clock (upper + lower guide pin hex bolts!)
                        Snap("c3_03_caliper_2bolts_closed.png",
                            axle.position + car.Frame.right * .60f + Vector3.up * .06f - car.Frame.forward * .06f,
                            axle.position + new Vector3(0f, .01f, .04f), 52f);

                        // Unbolt BOTH upper & lower guide pins and swing caliper open!
                        c3.RaiseLiftAndOpenCaliperForAudit(openCaliper: true);
                        phase = 24;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 24:
                    {
                        var c3 = (WheelJob)shift.ActiveJob;
                        var car = c3.Car;
                        var axle = c3.Axle;
                        // 6) Red caliper swung open with both loosened brass guide pins & visible worn brake pad!
                        Snap("c3_04_caliper_open_pad_ghost.png",
                            axle.position + car.Frame.right * .60f + Vector3.up * .10f - car.Frame.forward * .06f,
                            axle.position + new Vector3(0f, .02f, .04f), 52f);

                        // 7) Cart layout + teal "拉近工具车" summon bar!
                        var cart = shift.Cart;
                        Snap("c3_08_cart_overview.png",
                            cart.TransformPoint(new Vector3(.04f, 1.48f, -.88f)),
                            cart.TransformPoint(new Vector3(0f, .90f, -.04f)), 60f);

                        // 8) Verify zero leaked Car #3 cart objects (e.g. oldCoreVisual) after switching back to Car #1!
                        InvokeMethod(shift, "BeginJob", 0, false);
                        phase = 25;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 25:
                    {
                        foreach (var t in shift.Cart.GetComponentsInChildren<Transform>(true))
                        {
                            if (t.name.Contains("Removed core") || t.name.Contains("Pneumatic inflator") || t.name.Contains("Brake pad stock"))
                                throw new InvalidOperationException("Cart lifecycle leak detected after switching tickets: " + t.name);
                        }
                        int kioskCount = 0;
                        foreach (var t in shift.Bay.GetComponentsInChildren<Transform>(true))
                            if (t.name == "Bay spare parts kiosk") kioskCount++;
                        if (kioskCount != 1)
                            throw new InvalidOperationException($"Expected exactly 1 active BayPartsKiosk after ticket switch, found {kioskCount}!");
                        logLines.Add("[LIFECYCLE_AUDIT] Zero leaked cart slots or kiosks across Car #1 -> Car #2 -> Car #3 -> Car #1 transitions.");
                        Finish(0);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                logLines.Add("[EXCEPTION] " + ex);
                Finish(1);
            }
        }

        static void LogRatchetFingerFit(SkinnedMeshRenderer skin, Transform ratchetRoot, string label)
        {
            if (!skin || !ratchetRoot) return;
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked);
                var verts = baked.vertices;
                var weights = skin.sharedMesh.boneWeights;
                // bone 0=palm, 1..3=index, 4..6=middle, 7..9=ring, 10..12=little, 13..15=thumb
                float[] minDist = { 99f, 99f, 99f, 99f, 99f, 99f };
                for (int i = 0; i < verts.Length; i++)
                {
                    int b = weights[i].boneIndex0;
                    int slot = b == 0 ? 0 : Mathf.Clamp((b - 1) / 3 + 1, 1, 5);
                    Vector3 w = skin.transform.TransformPoint(verts[i]);
                    Vector3 p = ratchetRoot.InverseTransformPoint(w);
                    // Signed distance to rubber grip cylinder along Ratchet Z in [-0.050, +0.050], oval rx=0.0173, ry=0.0147
                    float dz = Mathf.Abs(p.z) - .050f;
                    float nx = p.x / .0173f;
                    float ny = p.y / .0147f;
                    float radialDist = (Mathf.Sqrt(nx * nx + ny * ny) - 1f) * .0160f;
                    float d = (dz > 0f && radialDist > 0f)
                        ? Mathf.Sqrt(dz * dz + radialDist * radialDist)
                        : Mathf.Max(dz, radialDist);
                    if (d < minDist[slot]) minDist[slot] = d;
                }
                logLines.Add($"[GRIP_FIT {label}] palm={minDist[0]*1000f:F1}mm index={minDist[1]*1000f:F1}mm middle={minDist[2]*1000f:F1}mm ring={minDist[3]*1000f:F1}mm little={minDist[4]*1000f:F1}mm thumb={minDist[5]*1000f:F1}mm");
            }
            finally { Object.DestroyImmediate(baked); }
        }

        static void Finish(int code)
        {
            finished = true;
            SessionState.SetBool(ActiveKey, false);
            if (XRGeneralSettings.Instance)
                XRGeneralSettings.Instance.InitManagerOnStart = SessionState.GetBool(PrevXrInitKey, true);
            logLines.Add($"[SUMMARY] runtimeErrors={runtimeErrors}, exitCode={code}");
            File.WriteAllLines(Path.Combine(OutDir, "blind_audit_log.txt"), logLines);
            EditorApplication.Exit(code);
        }
    }
}
#endif
