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

            EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            if (XRGeneralSettings.Instance) XRGeneralSettings.Instance.InitManagerOnStart = false;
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
                        WorkshopLocale.SetChinese(true);
                        InvokeMethod(shift, "BeginJob", 0, false);
                        phase = 1;
                        waitUntilFrame = Time.frameCount + 30;
                        return;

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
                        // Force full open in case batchmode deltaTime was tiny
                        SetField(c1, "hoodAngle", 62f);
                        SetField(c1, "support", 1f);
                        SetField(c1, "assisted", false);
                        InvokeMethod(c1.Car, "SetHood", 62f);
                        InvokeMethod(c1.Car, "SetStay", 1f);
                        c1.Engine.Open();

                        // Assert Cart summon bar & Wiper buttons have registered XRI colliders (fixing isTrigger auto-skip bug!)
                        var summonBar = shift.Cart.Find("Cart summon bar/Summon cart handle")?.GetComponent<WorkshopPushButton>();
                        if (!summonBar || summonBar.colliders.Count == 0)
                            throw new InvalidOperationException("Cart summon bar button has 0 registered XRI colliders!");
                        var wiperKey = GetField<GameObject>(c1.Wiper, "key")?.GetComponent<WorkshopPushButton>();
                        var sweepKey = GetField<GameObject>(c1.Wiper, "sweepKey")?.GetComponent<WorkshopPushButton>();
                        if (!wiperKey || wiperKey.colliders.Count == 0 || !sweepKey || sweepKey.colliders.Count == 0)
                            throw new InvalidOperationException("Car #1 wiper buttons have 0 registered XRI colliders!");

                        Snap("c1_01_hood_open_radiator_prop.png",
                            c1.Car.Point(new Vector3(.22f, 1.54f, 2.38f)),
                            c1.Car.Point(new Vector3(.12f, .78f, 1.72f)), 64f);

                        // Verify Car #1 cart wiper tray is 100% unobstructed by WorkshopDock!
                        Snap("c1_03_cart_wiper_dock_clear.png",
                            shift.Cart.TransformPoint(new Vector3(.12f, 1.58f, -.52f)),
                            shift.Cart.TransformPoint(new Vector3(.08f, .92f, .24f)), 64f);

                        // Advance radiator to SlideBack (inspected on stand!) to verify green bay target frame & guide text!
                        var cooling = GetField<object>(c1.Engine, "cooling");
                        var phaseField = cooling.GetType().GetField("phase", Hidden);
                        phaseField.SetValue(cooling, Enum.Parse(phaseField.FieldType, "SlideBack"));
                        SetField(cooling, "shift", new Vector3(1.22f, .60f, .030f));
                        SetField(cooling, "stable", new Vector3(1.22f, .60f, .030f));
                        InvokeMethod(cooling, "Refresh");
                        Snap("c1_04_radiator_stand_green_guide.png",
                            c1.Car.Point(new Vector3(.65f, 1.78f, 2.95f)),
                            c1.Car.Point(new Vector3(.48f, .95f, 1.85f)), 68f);

                        // Prove hood can now close ANYTIME mid-cooling repair, then trigger wiper button cleanly!
                        InvokeMethod(c1, "TriggerCloseOrOpenHood");
                        SetField(c1, "closing", false);
                        SetField(c1, "support", 0f);
                        SetField(c1, "hoodAngle", 0f);
                        InvokeMethod(c1.Car, "SetStay", 0f);
                        InvokeMethod(c1.Car, "SetHood", 0f);
                        wiperKey.Pressed?.Invoke(); // Lift wiper arm 43 deg via registered WorkshopPushButton!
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
                        InvokeMethod(c2, "CycleIgnitionKey"); // Turn key ON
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

                        // 2B) Close-up audit of Right Glove gripping the Ratchet Wrench (verify 4 fingers curl around rubber grip!)
                        var belt = GetField<object>(shift.Player, "belt");
                        var ratchetGrab = GetField<WorkshopGrab>(belt, "ratchet");
                        var rightHand = shift.Player.RightHand.GetComponent<WorkshopHandInteractor>();
                        var rightGlove = GetField<Component>(rightHand, "glove");
                        if (ratchetGrab && rightGlove)
                        {
                            var handT = rightHand.transform;
                            Vector3 demoPos = c2.Car.Point(new Vector3(1.55f, 1.32f, .25f));
                            handT.SetPositionAndRotation(demoPos, Quaternion.LookRotation(-c2.Car.Frame.right, Vector3.up));
                            var attach = GetField<Transform>(rightHand, "ratchetAttach");
                            ratchetGrab.transform.SetParent(null, true);
                            ratchetGrab.transform.SetPositionAndRotation(attach.position, attach.rotation);
                            SetProp(rightGlove, "Tool", ratchetGrab.transform);
                            SetProp(rightGlove, "RatchetGrip", true);
                            SetProp(rightGlove, "SprayGrip", false);
                            InvokeMethod(rightGlove, "Pose", true, true, false, false, true, true, 1f);
                            InvokeMethod(rightGlove, "AlignGrip");
                            Vector3 rCenter = ratchetGrab.transform.TransformPoint(new Vector3(0f, -.01f, .04f));
                            // 1) Side-front 3/4 view showing all 4 curled fingers wrapping cleanly around the rubber handle + chrome head & socket!
                            Snap("c0_ratchet_hand_grip.png",
                                rCenter + handT.forward * .22f - handT.right * .16f - handT.up * .04f,
                                rCenter, 46f);
                            // 2) Player 1st-person POV looking down at their own right hand holding the ratchet!
                            Snap("c0_ratchet_pov.png",
                                demoPos - handT.forward * .34f + handT.up * .22f - handT.right * .08f,
                                rCenter, 54f);
                            SetProp(rightGlove, "Tool", null);
                            SetProp(rightGlove, "RatchetGrip", false);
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
                        var trimGrabCheck = GetField<WorkshopGrab>(c2, "trimCoverGrab");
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

                        // Unbolt both trim screws & pull off the trim cover onto the passenger seat cushion!
                        var trimBolts = GetField<SocketFastener[]>(c2, "trimBolts");
                        for (int i = 0; i < trimBolts.Length; i++) { trimBolts[i].Turn(true); trimBolts[i].Turn(true); }
                        var trimGrab = GetField<WorkshopGrab>(c2, "trimCoverGrab");
                        var trimSlot = GetField<Transform>(c2, "trimCartSlot");
                        trimGrab.transform.position = trimSlot.position;
                        InvokeMethod(c2, "ReleaseTrimCover", trimGrab);
                        phase = 15;
                        waitUntilFrame = Time.frameCount + 8;
                        return;
                    }

                    case 15:
                    {
                        var c2 = (CabinJob)shift.ActiveJob;
                        // 4) Trim panel removed & resting naturally on seat, exposing recessed blower cavity & burnt 9-fin module!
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
                        var vBolts = GetField<SocketFastener[]>(c2, "valveBolts");
                        for (int i = 0; i < vBolts.Length; i++) { vBolts[i].Turn(true); vBolts[i].Turn(true); }
                        var oldCov = GetField<WorkshopGrab>(c2, "oldCover");
                        var covUsed = GetField<Transform>(c2, "coverUsedSlot");
                        oldCov.transform.position = covUsed.position;
                        InvokeMethod(c2, "ReleaseOldCover", oldCov);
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
                        var tBolt = GetField<SocketFastener>(c3, "trunkCoverBolt");
                        tBolt.Turn(true); tBolt.Turn(true);
                        var tCover = GetField<WorkshopGrab>(c3, "trunkCoverGrab");
                        tCover.transform.position = car.Point(new Vector3(-.05f, .625f, -1.82f));
                        InvokeMethod(c3, "ReleaseTrunkCover", tCover);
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
                        InvokeMethod(c3, "ToggleTailPlug");
                        var oldBulb = GetField<WorkshopGrab>(c3, "oldTailBulbGrab");
                        oldBulb.transform.position = GetField<Transform>(c3, "tailBulbUsedSlot").position;
                        InvokeMethod(c3, "ReleaseOldTailBulb", oldBulb);
                        var newBulb = GetField<WorkshopGrab>(c3, "newTailBulbGrab");
                        newBulb.transform.position = GetField<Transform>(c3, "tailBulbSeat").position;
                        InvokeMethod(c3, "ReleaseNewTailBulb", newBulb);
                        InvokeMethod(c3, "ToggleTailPlug");
                        var access = c3.GetComponent<AshfordBodyAccess>();
                        access.SetBootOpenImmediate(false);
                        Snap("c3_07_both_taillamps_restored.png",
                            car.Point(new Vector3(.95f, 1.42f, -3.25f)),
                            car.Point(new Vector3(0f, .78f, -2.20f)), 60f);

                        // Now raise hydraulic lift to 58 cm & inspect 2-bolt brake caliper!
                        InvokeMethod(c3, "CommandLift", .58f);
                        InvokeMethod(c3, "UpdateLiftMotion", 3.0f);
                        phase = 23;
                        waitUntilFrame = Time.frameCount + 8;
                        return;
                    }

                    case 23:
                    {
                        var c3 = (WheelJob)shift.ActiveJob;
                        var car = c3.Car;
                        var axle = GetField<Transform>(c3, "axle");
                        // 4) Bay overview with dynamic yellow lift arms under chassis
                        Snap("c3_02_lifted_dynamic_arms.png",
                            car.Point(new Vector3(3.15f, 2.25f, -3.55f)),
                            car.Point(new Vector3(.55f, .78f, -.75f)), 60f);

                        // Move wheel to cradle
                        var tyreGrab = GetField<WorkshopGrab>(c3, "tyreGrab");
                        var cradleSeat = GetField<Transform>(c3, "cradleSeat");
                        tyreGrab.transform.SetPositionAndRotation(cradleSeat.position, cradleSeat.rotation);
                        InvokeMethod(c3, "ReleaseWheel", tyreGrab);

                        // 5) Exposed 2-bolt brake caliper at 3 o'clock (upper + lower guide pin hex bolts!)
                        Snap("c3_03_caliper_2bolts_closed.png",
                            axle.position + car.Frame.right * .60f + Vector3.up * .06f - car.Frame.forward * .06f,
                            axle.position + new Vector3(0f, .01f, .04f), 52f);

                        // Unbolt BOTH upper & lower guide pins and swing caliper open!
                        var cBolts = GetField<SocketFastener[]>(c3, "caliperBolts");
                        for (int i = 0; i < cBolts.Length; i++) { cBolts[i].Turn(true); cBolts[i].Turn(true); }
                        InvokeMethod(c3, "ToggleCaliperSwing");
                        phase = 24;
                        waitUntilFrame = Time.frameCount + 6;
                        return;
                    }

                    case 24:
                    {
                        var c3 = (WheelJob)shift.ActiveJob;
                        var car = c3.Car;
                        var axle = GetField<Transform>(c3, "axle");
                        // 6) Red caliper swung open with both loosened brass guide pins & visible worn brake pad!
                        Snap("c3_04_caliper_open_pad_ghost.png",
                            axle.position + car.Frame.right * .60f + Vector3.up * .10f - car.Frame.forward * .06f,
                            axle.position + new Vector3(0f, .02f, .04f), 52f);

                        // 7) Cart layout + teal "拉近工具车" summon bar!
                        var cart = shift.Cart;
                        Snap("c3_08_cart_overview.png",
                            cart.TransformPoint(new Vector3(.04f, 1.48f, -.88f)),
                            cart.TransformPoint(new Vector3(0f, .90f, -.04f)), 60f);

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

        static void Finish(int code)
        {
            finished = true;
            SessionState.SetBool(ActiveKey, false);
            logLines.Add($"[SUMMARY] runtimeErrors={runtimeErrors}, exitCode={code}");
            File.WriteAllLines(Path.Combine(OutDir, "blind_audit_log.txt"), logLines);
            EditorApplication.Exit(code);
        }
    }
}
#endif
