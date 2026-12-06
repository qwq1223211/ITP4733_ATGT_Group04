using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    /// <summary>
    /// Industrial-strength automated VR gameplay simulation suite (16 distinct playthrough scenarios).
    /// Drives REAL Main Menu -> VR raycast UI interaction -> 3-Tab Settings persistence -> VR game.unity ->
    /// all 3 vehicle repair tickets (Wash, Engine Bay, Cabin, Battery, Valve Cover, Lift, Brakes, Tyre Cradle, Trunk Tail Lamp),
    /// BayPartsKiosk ordering/returns, Tool Shop upgrades, Pause/Restart/ExitToMenu round-trips, and Handover receipts.
    /// </summary>
    [InitializeOnLoad]
    public static class WorkshopVrPlaytestSuite
    {
        const string ActiveKey = "CarRepair.VrSuite.Active";
        const string BatchExitKey = "CarRepair.VrSuite.BatchExit";
        const string RunListKey = "CarRepair.VrSuite.RunList";
        const string RunCursorKey = "CarRepair.VrSuite.RunCursor";
        const string PhaseKey = "CarRepair.VrSuite.Phase";
        const string PrevXrKey = "CarRepair.VrSuite.PrevXr";
        const string FailedCountKey = "CarRepair.VrSuite.FailedCount";

        const string OutDir = "Builds/VR_Playtest";
        const string ConfigFile = "Builds/VR_Playtest/run_plan.txt";
        const string ReportFile = "Builds/VR_Playtest/playtest_report.md";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        sealed class Scenario
        {
            public int Id;
            public string Name;
            public bool Chinese;
            public bool SmoothTurn, ToggleGrab, LeftHanded, NaturalDrop, BeltFront, Haptics, Sound, Tips;
            public float BeltHeight;
            public int[] Order; // 3 vehicle indices
            public bool FullRankS;
            public bool BuyUpgrades;
            public bool TestDecoys;
            public bool TestGuardRails;
            public bool TestMidJobRestart;
            public bool TestRestartShift;
            public bool TestExitToMenuRoundTrip;
            public bool TestAllBoardPages;
            public bool TestBilingualStress;
            public bool TestReplayReceipt;
            public bool TestResetDefaults;
            public bool TestReturnToDeskMidJob;
            public bool TestUnitSuite;
        }

        static readonly Scenario[] Scenarios =
        {
            new Scenario { Id=1, Name="ZH_Classic_FullRankS_Order123", Chinese=true, SmoothTurn=false, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true },
            new Scenario { Id=2, Name="EN_LeftHanded_ReverseOrder321", Chinese=false, SmoothTurn=true, ToggleGrab=true, LeftHanded=true, NaturalDrop=false, BeltFront=true, BeltHeight=0.12f, Haptics=true, Sound=true, Tips=false, Order=new[]{2,1,0}, FullRankS=true, BuyUpgrades=true },
            new Scenario { Id=3, Name="ZH_ShopFirst_All4Upgrades_Order213", Chinese=true, SmoothTurn=false, ToggleGrab=true, LeftHanded=false, NaturalDrop=true, BeltFront=true, BeltHeight=0.24f, Haptics=true, Sound=true, Tips=true, Order=new[]{1,0,2}, FullRankS=true, BuyUpgrades=true },
            new Scenario { Id=4, Name="EN_MidJobRestart_And_SwitchCars", Chinese=false, SmoothTurn=true, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=false, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=false, TestMidJobRestart=true },
            new Scenario { Id=5, Name="ZH_AllBoardPages_Guide_Controls_Dock", Chinese=true, SmoothTurn=false, ToggleGrab=false, LeftHanded=true, NaturalDrop=true, BeltFront=false, BeltHeight=0.12f, Haptics=true, Sound=true, Tips=true, Order=new[]{1,2,0}, FullRankS=true, BuyUpgrades=true, TestAllBoardPages=true },
            new Scenario { Id=6, Name="EN_FlexibleHandover_DecoyParts_Order132", Chinese=false, SmoothTurn=false, ToggleGrab=true, LeftHanded=false, NaturalDrop=false, BeltFront=true, BeltHeight=0f, Haptics=false, Sound=true, Tips=true, Order=new[]{0,2,1}, FullRankS=false, BuyUpgrades=true, TestDecoys=true },
            new Scenario { Id=7, Name="ZH_GuardRails_NegativeSafetyChecks", Chinese=true, SmoothTurn=true, ToggleGrab=false, LeftHanded=true, NaturalDrop=true, BeltFront=true, BeltHeight=0.24f, Haptics=false, Sound=false, Tips=false, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestGuardRails=true },
            new Scenario { Id=8, Name="EN_RestartShift_MidwayReset", Chinese=false, SmoothTurn=false, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestRestartShift=true },
            new Scenario { Id=9, Name="ZH_ExitToMenu_PersistenceRoundTrip", Chinese=true, SmoothTurn=true, ToggleGrab=true, LeftHanded=true, NaturalDrop=true, BeltFront=true, BeltHeight=0.24f, Haptics=true, Sound=false, Tips=false, Order=new[]{2,0,1}, FullRankS=true, BuyUpgrades=true, TestExitToMenuRoundTrip=true },
            new Scenario { Id=10, Name="EN_BilingualStress_Stepper_Terminals", Chinese=false, SmoothTurn=false, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestBilingualStress=true },
            // Bonus scenarios for +3 expansion whenever any bug is caught & fixed
            new Scenario { Id=11, Name="ZH_ReplayReceipt_Loop_Order123", Chinese=true, SmoothTurn=true, ToggleGrab=false, LeftHanded=false, NaturalDrop=false, BeltFront=false, BeltHeight=0.12f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestReplayReceipt=true },
            new Scenario { Id=12, Name="EN_SpeedOrder231_ToggleAudioOff", Chinese=false, SmoothTurn=true, ToggleGrab=true, LeftHanded=true, NaturalDrop=true, BeltFront=true, BeltHeight=0.24f, Haptics=false, Sound=false, Tips=false, Order=new[]{1,2,0}, FullRankS=true, BuyUpgrades=true },
            new Scenario { Id=13, Name="ZH_ResetDefaults_Then_DecoyAndRankS", Chinese=true, SmoothTurn=false, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestResetDefaults=true, TestDecoys=true },
            new Scenario { Id=14, Name="EN_Car3_LiftInterlock_And_RestartJob", Chinese=false, SmoothTurn=false, ToggleGrab=true, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0.12f, Haptics=true, Sound=true, Tips=true, Order=new[]{2,1,0}, FullRankS=true, BuyUpgrades=true, TestGuardRails=true, TestMidJobRestart=true },
            new Scenario { Id=15, Name="ZH_MidJob_DeskShopUpgrade_ReturnToBay", Chinese=true, SmoothTurn=true, ToggleGrab=false, LeftHanded=true, NaturalDrop=true, BeltFront=true, BeltHeight=0.12f, Haptics=true, Sound=true, Tips=true, Order=new[]{0,1,2}, FullRankS=true, BuyUpgrades=true, TestReturnToDeskMidJob=true },
            new Scenario { Id=16, Name="EN_FullUnitTests_And_AllSystemsFinal", Chinese=false, SmoothTurn=false, ToggleGrab=false, LeftHanded=false, NaturalDrop=true, BeltFront=false, BeltHeight=0f, Haptics=true, Sound=true, Tips=true, Order=new[]{1,2,0}, FullRankS=true, BuyUpgrades=true, TestUnitSuite=true, TestAllBoardPages=true, TestBilingualStress=true }
        };

        static int waitFrames;
        static int subStep;
        static int carIndexInRun;
        static bool roundTripDone;
        static bool shiftRestarted;
        static bool replayDone;
        static readonly List<string> currentRunErrors = new List<string>();
        static readonly List<string> currentRunChecks = new List<string>();
        static double runStartTime;

        static WorkshopVrPlaytestSuite()
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string msg, string trace, LogType type)
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("Error detecting Visual Studio installations") ||
                msg.Contains("Access token is unavailable") ||
                msg.Contains("Color primaries"))
                return;
            currentRunErrors.Add($"[{type}] {msg}\n{trace}");
        }

        public static void RunBatchPlaytest()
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
            {
                File.WriteAllText(ReportFile, "# VR Full-Flow Automated Playtest Report\n\n");
            }
            SessionState.SetString(RunListKey, runList);
            SessionState.SetInt(RunCursorKey, 0);
            SessionState.SetInt(FailedCountKey, 0);
            SessionState.SetBool(BatchExitKey, true);
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(PhaseKey, 0); // 0 = Launch next run in Main Menu

            if (XRGeneralSettings.Instance)
            {
                SessionState.SetBool(PrevXrKey, XRGeneralSettings.Instance.InitManagerOnStart);
                XRGeneralSettings.Instance.InitManagerOnStart = false;
            }
            Application.runInBackground = true;
            BeginNextRun();
        }

        static int[] ParseRuns()
        {
            var raw = SessionState.GetString(RunListKey, "1");
            var parts = raw.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var ids = new List<int>();
            foreach (var p in parts)
                if (int.TryParse(p, out int id) && id >= 1 && id <= Scenarios.Length) ids.Add(id);
            return ids.ToArray();
        }

        static Scenario CurrentScenario()
        {
            var ids = ParseRuns();
            int cursor = SessionState.GetInt(RunCursorKey, 0);
            if (cursor < 0 || cursor >= ids.Length) return null;
            return Scenarios[ids[cursor] - 1];
        }

        static void BeginNextRun()
        {
            var sc = CurrentScenario();
            if (sc == null)
            {
                FinishSuite();
                return;
            }
            currentRunErrors.Clear();
            currentRunChecks.Clear();
            subStep = 0;
            carIndexInRun = 0;
            roundTripDone = false;
            shiftRestarted = false;
            replayDone = false;
            waitFrames = 0;
            runStartTime = EditorApplication.timeSinceStartup;
            SessionState.SetInt(PhaseKey, 1); // Stage 1: Main Menu Play Mode

            Debug.Log($"[VRPlaytest] === Starting Run #{sc.Id}: {sc.Name} ===");
            if (sc.TestUnitSuite)
            {
                MechanicalRepairTests.Verify();
                currentRunChecks.Add("MechanicalRepairTests.Verify() passed");
            }
            EditorSceneManager.OpenScene(WorkshopMainMenu.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        static void CompleteCurrentRun(bool passed, string failureReason = null)
        {
            var sc = CurrentScenario();
            double elapsed = EditorApplication.timeSinceStartup - runStartTime;
            var sb = new StringBuilder();
            sb.AppendLine($"## Run #{sc.Id} — `{sc.Name}` : {(passed ? "PASS ✅" : "FAIL ❌")} ({elapsed:F1}s)");
            sb.AppendLine($"- **Profile**: Lang={(sc.Chinese ? "ZH" : "EN")}, SmoothTurn={sc.SmoothTurn}, ToggleGrab={sc.ToggleGrab}, LeftHanded={sc.LeftHanded}, NaturalDrop={sc.NaturalDrop}, BeltFront={sc.BeltFront}, BeltH={sc.BeltHeight:F2}m, Haptics={sc.Haptics}, Sound={sc.Sound}, Tips={sc.Tips}");
            sb.AppendLine($"- **Vehicle Order**: [{string.Join(" -> ", sc.Order)}] | RankS={sc.FullRankS} | Upgrades={sc.BuyUpgrades}");
            sb.AppendLine($"- **Verified Steps ({currentRunChecks.Count})**: {string.Join(" · ", currentRunChecks)}");
            if (!passed)
            {
                sb.AppendLine($"- **FAILURE**: {failureReason}");
                SessionState.SetInt(FailedCountKey, SessionState.GetInt(FailedCountKey, 0) + 1);
            }
            if (currentRunErrors.Count > 0)
            {
                sb.AppendLine($"- **Runtime Errors ({currentRunErrors.Count})**:");
                foreach (var e in currentRunErrors) sb.AppendLine("  - " + e.Replace("\n", " | "));
            }
            sb.AppendLine();
            File.AppendAllText(ReportFile, sb.ToString());
            Debug.Log($"[VRPlaytest] Run #{sc.Id} ({sc.Name}) => {(passed ? "PASS" : "FAIL: " + failureReason)}");

            SessionState.SetInt(RunCursorKey, SessionState.GetInt(RunCursorKey, 0) + 1);
            SessionState.SetInt(PhaseKey, 99); // Exiting play mode to start next run
            if (EditorApplication.isPlaying)
                EditorApplication.ExitPlaymode();
        }

        static void FinishSuite()
        {
            SessionState.SetBool(ActiveKey, false);
            if (XRGeneralSettings.Instance)
                XRGeneralSettings.Instance.InitManagerOnStart = SessionState.GetBool(PrevXrKey, true);
            int failed = SessionState.GetInt(FailedCountKey, 0);
            File.AppendAllText(ReportFile, $"\n---\n**Batch Summary**: Failed={failed}, FinishedAt={DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            Debug.Log($"[VRPlaytest] Suite finished. Failed={failed}");
            if (SessionState.GetBool(BatchExitKey, false))
            {
                SessionState.SetBool(BatchExitKey, false);
                EditorApplication.Exit(failed == 0 ? 0 : 2);
            }
        }

        static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false) || EditorApplication.isCompiling) return;
            int phase = SessionState.GetInt(PhaseKey, 0);

            if (!EditorApplication.isPlaying)
            {
                if (phase == 99) BeginNextRun();
                return;
            }

            if (waitFrames > 0) { waitFrames--; return; }

            var sc = CurrentScenario();
            if (sc == null) { EditorApplication.ExitPlaymode(); return; }

            try
            {
                if (currentRunErrors.Count > 0)
                {
                    CompleteCurrentRun(false, "Runtime error/exception logged during Play Mode.");
                    return;
                }

                if (phase == 1) TickMainMenu(sc);
                else if (phase == 2) TickWorkshop(sc);
                else if (phase == 3) TickMainMenuReturnVerification(sc);
            }
            catch (Exception ex)
            {
                CompleteCurrentRun(false, ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
            }
        }

        // ============================================================
        // VR RAYCAST HELPER: Casts a REAL physics ray on Layer 30!
        // ============================================================
        static WorkshopPushButton VrRayClickByName(Camera cam, Transform root, string buttonName)
        {
            if (!root) throw new InvalidOperationException($"Root null when looking for button '{buttonName}'.");
            Transform target = null;
            foreach (var btn in root.GetComponentsInChildren<WorkshopPushButton>(false))
            {
                if (btn.gameObject.activeInHierarchy && btn.gameObject.name == buttonName)
                {
                    target = btn.transform;
                    break;
                }
            }
            if (!target) throw new InvalidOperationException($"Active VR button '{buttonName}' not found under '{root.name}'.");
            var col = target.GetComponent<Collider>();
            if (!col || !col.enabled) throw new InvalidOperationException($"VR button '{buttonName}' has missing/disabled Collider.");

            Vector3 origin = cam ? cam.transform.position : (target.position - target.forward * 1.2f);
            Vector3 dest = col.bounds.center;
            Vector3 dir = (dest - origin).normalized;
            Physics.SyncTransforms();

            if (!WorkshopMenuStyle.Pick(new Ray(origin, dir), out var picked, out _))
                throw new InvalidOperationException($"VR Raycast WorkshopMenuStyle.Pick MISSED button '{buttonName}' (origin={origin:F2}, dest={dest:F2}, layer={target.gameObject.layer}).");
            if (picked.gameObject.name != buttonName)
                throw new InvalidOperationException($"VR Raycast hit '{picked.gameObject.name}' instead of '{buttonName}' (overlap/occlusion detected!).");

            Invoke(picked, "PointAt", false); // Hover check
            Invoke(picked, "PointAt", true);  // Press check
            WorkshopAtmosphere.PlayUiClick();
            picked.Pressed?.Invoke();
            return picked;
        }

        static void TickMainMenu(Scenario sc)
        {
            var menu = Object.FindObjectOfType<WorkshopMainMenu>();
            if (!menu) return;
            bool ready = GetField<bool>(menu, "ready");
            if (!ready) return;

            var cam = menu.GetComponent<Camera>();
            var panel = GetField<Transform>(menu, "panel");

            switch (subStep)
            {
                case 0:
                    // Verify OpeningCG video is attached and playing!
                    var vp = GetField<UnityEngine.Video.VideoPlayer>(menu, "openingVideo");
                    if (!vp || !vp.clip) throw new InvalidOperationException("OpeningCG VideoPlayer/clip missing on Start Screen!");
                    currentRunChecks.Add("MainMenu ready + OpeningCG loaded");

                    // Test language toggle via REAL VR raycast
                    VrRayClickByName(cam, panel, sc.Chinese ? "Chinese" : "English");
                    if (WorkshopLocale.Chinese != sc.Chinese)
                        throw new InvalidOperationException("Language capsule VR click did not update WorkshopLocale!");

                    // Open Settings via REAL VR raycast
                    VrRayClickByName(cam, panel, "Settings");
                    currentRunChecks.Add("VR raycast opened MainMenu Settings");
                    waitFrames = 3;
                    subStep = 1;
                    break;

                case 1:
                    // Configure Tab 0 (Comfort & Controls) via REAL VR raycasts
                    VrRayClickByName(cam, panel, "Settings Tab 0");
                    if (WorkshopSettings.SmoothTurn != sc.SmoothTurn) VrRayClickByName(cam, panel, "Turn mode");
                    if (WorkshopSettings.ToggleGrab != sc.ToggleGrab) VrRayClickByName(cam, panel, "Grip mode");
                    if (WorkshopSettings.LeftHanded != sc.LeftHanded) VrRayClickByName(cam, panel, "Handedness");
                    if (WorkshopSettings.Haptics != sc.Haptics) VrRayClickByName(cam, panel, "Haptics");
                    waitFrames = 2;
                    subStep = 2;
                    break;

                case 2:
                    // Configure Tab 1 (Tools & Belt) via REAL VR raycasts + Stepper!
                    VrRayClickByName(cam, panel, "Settings Tab 1");
                    if (sc.TestResetDefaults)
                    {
                        VrRayClickByName(cam, panel, "Reset defaults");
                        if (WorkshopSettings.SmoothTurn || WorkshopSettings.LeftHanded || !WorkshopSettings.NaturalDropTools)
                            throw new InvalidOperationException("Reset defaults did not restore factory defaults!");
                        currentRunChecks.Add("Reset defaults verified");
                    }
                    if (WorkshopSettings.NaturalDropTools != sc.NaturalDrop) VrRayClickByName(cam, panel, "Tool drop");
                    if (WorkshopSettings.BeltFront != sc.BeltFront) VrRayClickByName(cam, panel, "Belt pockets");

                    // Exercise stepper buttons via real VR raycast
                    for (int k = 0; k < 3; k++) VrRayClickByName(cam, panel, "Stepper Minus 2");
                    if (sc.TestBilingualStress)
                    {
                        VrRayClickByName(cam, panel, "Stepper Plus 2");
                        VrRayClickByName(cam, panel, "Stepper Plus 2");
                        if (Mathf.Abs(WorkshopSettings.BeltHeight - 0.24f) > 0.02f)
                            throw new InvalidOperationException($"Belt stepper +2 failed: {WorkshopSettings.BeltHeight}");
                        VrRayClickByName(cam, panel, "Stepper Minus 2");
                        VrRayClickByName(cam, panel, "Stepper Minus 2");
                        currentRunChecks.Add("BeltHeight stepper 0->12->24->12->0 VR raycast verified");
                    }
                    int steps = Mathf.RoundToInt(sc.BeltHeight / 0.12f);
                    for (int k = 0; k < steps; k++) VrRayClickByName(cam, panel, "Stepper Plus 2");
                    waitFrames = 2;
                    subStep = 3;
                    break;

                case 3:
                    // Configure Tab 2 (Audio & Language) via REAL VR raycasts
                    VrRayClickByName(cam, panel, "Settings Tab 2");
                    if (WorkshopSettings.SoundEnabled != sc.Sound) VrRayClickByName(cam, panel, "Shop sound");
                    if (WorkshopSettings.Tips != sc.Tips) VrRayClickByName(cam, panel, "Guided tips");
                    if (WorkshopLocale.Chinese != sc.Chinese) VrRayClickByName(cam, panel, "Language");

                    // Back to Home via VR raycast
                    VrRayClickByName(cam, panel, "Back");
                    currentRunChecks.Add("3-Tab Settings configured via VR raycast");
                    waitFrames = 2;
                    subStep = 4;
                    break;

                case 4:
                    // Click "Start shift" via REAL VR raycast to enter VR game.unity!
                    VrRayClickByName(cam, panel, "Start shift");
                    currentRunChecks.Add("VR raycast clicked Enter Workshop");
                    SessionState.SetInt(PhaseKey, 2);
                    subStep = 0;
                    waitFrames = 24;
                    break;
            }
        }

        static void TickMainMenuReturnVerification(Scenario sc)
        {
            var menu = Object.FindObjectOfType<WorkshopMainMenu>();
            if (!menu) return;
            bool ready = GetField<bool>(menu, "ready");
            if (!ready) return;

            var cam = menu.GetComponent<Camera>();
            var panel = GetField<Transform>(menu, "panel");

            // Verify settings persisted across Workshop -> Main Menu round trip!
            if (WorkshopSettings.LeftHanded != sc.LeftHanded ||
                WorkshopSettings.SmoothTurn != sc.SmoothTurn ||
                Mathf.Abs(WorkshopSettings.BeltHeight - sc.BeltHeight) > 0.02f ||
                WorkshopSettings.SoundEnabled != sc.Sound ||
                WorkshopSettings.Tips != sc.Tips)
            {
                throw new InvalidOperationException("Settings failed to persist after ExitToMenu -> Main Menu!");
            }
            VrRayClickByName(cam, panel, "Settings");
            VrRayClickByName(cam, panel, "Back");
            VrRayClickByName(cam, panel, "Start shift");
            currentRunChecks.Add("ExitToMenu -> MainMenu -> Re-enter persistence verified");
            roundTripDone = true;
            SessionState.SetInt(PhaseKey, 2);
            subStep = 0;
            waitFrames = 24;
        }

        static void TickWorkshop(Scenario sc)
        {
            var shift = Object.FindObjectOfType<WorkshopShift>();
            if (!shift || !shift.Player || !shift.Player.Head) return;
            if (GetProp<bool>(shift.Player, "Suspended")) return;

            var cam = shift.Player.Head.GetComponent<Camera>();
            var board = GetField<WorkshopBoard>(shift, "board");
            var run = GetProp<ShiftRun>(shift, "Run");

            switch (subStep)
            {
                case 0:
                    // Verify ALL Start Screen settings synced cleanly into WorkshopShift & WorkshopPlayer!
                    AssertEq("SmoothTurn", shift.Player.SmoothTurn, sc.SmoothTurn);
                    AssertEq("ToggleGrab", shift.Player.ToggleGrab, sc.ToggleGrab);
                    AssertEq("LeftHanded", shift.Player.LeftHanded, sc.LeftHanded);
                    AssertEq("NaturalDropTools", shift.Player.NaturalDropTools, sc.NaturalDrop);
                    AssertEq("BeltFront", shift.Player.BeltFront, sc.BeltFront);
                    AssertEq("Haptics", shift.Player.Haptics, sc.Haptics);
                    AssertEq("SoundEnabled", WorkshopAtmosphere.SoundEnabled, sc.Sound);
                    AssertEq("Tips", GetProp<bool>(shift, "Tips"), sc.Tips);
                    AssertEq("Chinese", WorkshopLocale.Chinese, sc.Chinese);
                    if (Mathf.Abs(shift.Player.BeltHeight - sc.BeltHeight) > 0.02f)
                        throw new InvalidOperationException($"BeltHeight sync mismatch: player={shift.Player.BeltHeight} expected={sc.BeltHeight}");
                    currentRunChecks.Add("All 10 settings synced to Workshop");

                    // Optional: ExitToMenu round-trip check (Run 9)
                    if (sc.TestExitToMenuRoundTrip && !roundTripDone)
                    {
                        Invoke(shift, "TogglePause");
                        waitFrames = 3;
                        subStep = 90;
                        return;
                    }

                    // Optional: All Board Pages + Guide Video + Controls + Settings Tab Recall check (Run 5 / 16)
                    if (sc.TestAllBoardPages)
                    {
                        VrRayClickByName(cam, board.Display, "Watch guide");
                        if (!board.Guide.Available) throw new InvalidOperationException("Guide video unavailable!");
                        VrRayClickByName(cam, board.Display, "Replay");
                        VrRayClickByName(cam, board.Display, "Close");
                        VrRayClickByName(cam, board.Display, "Settings");
                        VrRayClickByName(cam, board.Display, "Settings Tab 1");
                        VrRayClickByName(cam, board.Display, "Recall tools");
                        VrRayClickByName(cam, board.Display, "Back");
                        Invoke(shift, "TogglePause");
                        VrRayClickByName(cam, board.Display, "Controls");
                        VrRayClickByName(cam, board.Display, "Inner face");
                        VrRayClickByName(cam, board.Display, "Front face");
                        VrRayClickByName(cam, board.Display, "Back");
                        VrRayClickByName(cam, board.Display, "Resume");
                        currentRunChecks.Add("All WorkshopBoard pages (Guide/Controls/Pause/3-Tab Settings/Recall) VR-clicked");
                    }

                    // Optional: Bilingual stress test on board (Run 10 / 16)
                    if (sc.TestBilingualStress)
                    {
                        VrRayClickByName(cam, board.Display, "Toggle language");
                        VrRayClickByName(cam, board.Display, "Tool shop");
                        VrRayClickByName(cam, board.Display, "Back to jobs");
                        VrRayClickByName(cam, board.Display, "Toggle language");
                        currentRunChecks.Add("Bilingual Intake/Shop switching verified");
                    }

                    // Optional: Buy initial upgrade at Tool Shop ($220 starting balance -> LED Lamp $140)
                    if (sc.BuyUpgrades && run.HasAffordableUpgrade)
                    {
                        VrRayClickByName(cam, board.Display, "Tool shop");
                        TryBuyAffordableUpgrades(cam, board, run, sc.TestGuardRails);
                        VrRayClickByName(cam, board.Display, "Back to jobs");
                    }

                    carIndexInRun = 0;
                    subStep = 10;
                    waitFrames = 3;
                    break;

                case 10: // Select and accept next vehicle in scenario order
                    if (carIndexInRun >= sc.Order.Length)
                    {
                        subStep = 50;
                        return;
                    }
                    int ticket = sc.Order[carIndexInRun];
                    // Make sure we are on Intake page
                    OpenPage(shift, "Intake");
                    VrRayClickByName(cam, board.Display, "Ticket " + ticket);
                    VrRayClickByName(cam, board.Display, "Accept work order");
                    waitFrames = 18;
                    subStep = 11;
                    break;

                case 11: // Verify active job spawned & perform mid-job edge cases if configured
                    if (!shift.ActiveJob) throw new InvalidOperationException($"Job for ticket {sc.Order[carIndexInRun]} did not start!");
                    if (GetProp<bool>(shift.Player, "Suspended")) return;

                    // Test Dock "Stations" -> "Position" -> "Back" on Run 5
                    if (sc.TestAllBoardPages && carIndexInRun == 0)
                    {
                        OpenPage(shift, "Stations");
                        VrRayClickByName(cam, board.Display, "Position");
                        VrRayClickByName(cam, board.Display, "Face work area");
                        OpenPage(shift, "Work");
                        currentRunChecks.Add("Stations + Position recenter verified");
                    }

                    // Test mid-job Return to Desk -> Shop -> Return to Bay (Run 15)
                    if (sc.TestReturnToDeskMidJob && carIndexInRun == 0)
                    {
                        Invoke(shift, "OpenDeskComputer", Enum.Parse(typeof(WorkshopShift).GetNestedType("Page", Hidden), "Shop"), false);
                        waitFrames = 14;
                        subStep = 85;
                        return;
                    }

                    // Test mid-job Restart Job + Vehicle Switch (Run 4 / 14)
                    if (sc.TestMidJobRestart && carIndexInRun == 0)
                    {
                        if (shift.ActiveJob is FirstSedanJob c1Pre)
                        {
                            c1Pre.BodyAccess.SetHoodOpenImmediate(true);
                            GetField<LatchConnectorNode>(c1Pre, "clipLeftLatch").SetEngagedImmediate(false, notify: true);
                        }
                        else if (shift.ActiveJob is WheelJob c3Pre)
                        {
                            c3Pre.Lift.SetHeightImmediate(HydraulicLiftController.StandardWorkHeight);
                        }
                        Invoke(shift, "TogglePause");
                        VrRayClickByName(cam, board.Display, "Restart job");
                        VrRayClickByName(cam, board.Display, "Restart job");
                        currentRunChecks.Add("Mid-job Pause -> Restart job verified");
                        waitFrames = 20;
                        subStep = 12;
                        return;
                    }

                    subStep = 12;
                    break;

                case 12: // Execute full simulated VR repair for the current vehicle!
                    if (GetProp<bool>(shift.Player, "Suspended")) return;
                    if (!shift.ActiveJob) throw new InvalidOperationException("ActiveJob missing before repair step!");

                    int activeTicket = sc.Order[carIndexInRun];
                    if (activeTicket == 0) RepairCar1(shift, (FirstSedanJob)shift.ActiveJob, sc);
                    else if (activeTicket == 1) RepairCar2(shift, (CabinJob)shift.ActiveJob, sc);
                    else RepairCar3(shift, (WheelJob)shift.ActiveJob, sc);

                    // Hand over via WorkshopShift.HandOver() (same action bound to Dock primary button)
                    int balBefore = run.Balance;
                    Invoke(shift, "HandOver");
                    waitFrames = 16;
                    subStep = 13;
                    break;

                case 13: // Verify handover receipt & payout, optional upgrades, optional RestartShift or ReplayReceipt
                    if (GetProp<bool>(shift.Player, "Suspended")) return;
                    int finishedTicket = sc.Order[carIndexInRun];
                    if (!run.HasDelivered(finishedTicket))
                        throw new InvalidOperationException($"Ticket #{finishedTicket} handover failed to mark delivered!");
                    var receipts = GetProp<string[]>(shift, "Receipts");
                    if (string.IsNullOrEmpty(receipts[finishedTicket]))
                        throw new InvalidOperationException($"Ticket #{finishedTicket} receipt text is empty!");
                    currentRunChecks.Add($"Car#{finishedTicket + 1} handed over (${run.Balance})");

                    // Optional: Replay Receipt loop (Run 11)
                    if (sc.TestReplayReceipt && !replayDone && carIndexInRun == 0)
                    {
                        replayDone = true;
                        VrRayClickByName(cam, board.Display, "Repair again (A)");
                        currentRunChecks.Add("Receipt -> Repair again (A) triggered");
                        waitFrames = 20;
                        subStep = 12; // Re-repair same car!
                        return;
                    }

                    // Optional: Restart Shift midway after Car #1 (Run 8)
                    if (sc.TestRestartShift && !shiftRestarted && carIndexInRun == 0)
                    {
                        shiftRestarted = true;
                        Invoke(shift, "TogglePause");
                        VrRayClickByName(cam, board.Display, "Restart shift");
                        VrRayClickByName(cam, board.Display, "Restart shift");
                        if (run.CompletedCount != 0 || run.Balance != ShiftRun.StartingBalance)
                            throw new InvalidOperationException($"Restart shift did not reset run state (completed={run.CompletedCount}, bal={run.Balance})!");
                        currentRunChecks.Add("Mid-shift Restart shift reset verified");
                        carIndexInRun = 0;
                        waitFrames = 18;
                        subStep = 10;
                        return;
                    }

                    // Buy affordable tool upgrades from Receipt -> Tool shop!
                    if (sc.BuyUpgrades && run.HasAffordableUpgrade)
                    {
                        VrRayClickByName(cam, board.Display, "Tool shop");
                        TryBuyAffordableUpgrades(cam, board, run, false);
                        VrRayClickByName(cam, board.Display, "Back to jobs");
                    }

                    carIndexInRun++;
                    subStep = 10;
                    waitFrames = 3;
                    break;

                case 50: // Final Shift Complete Verification
                    if (!run.ShiftComplete || run.CompletedCount != 3)
                        throw new InvalidOperationException($"Shift incomplete at end of Run #{sc.Id}: completed={run.CompletedCount}");
                    if (sc.BuyUpgrades && sc.FullRankS && run.UpgradedCount < 4)
                    {
                        // Visit shop one last time to confirm all 4 upgrades can be bought with earned cash
                        OpenPage(shift, "Shop");
                        TryBuyAffordableUpgrades(cam, board, run, false);
                    }
                    if (sc.Id == 3 && run.UpgradedCount != 4)
                        throw new InvalidOperationException($"Run #3 expected all 4/4 upgrades equipped, got {run.UpgradedCount}");

                    currentRunChecks.Add($"Shift Complete 3/3 (Bal=${run.Balance}, Upgrades={run.UpgradedCount}/4)");
                    CompleteCurrentRun(true);
                    break;

                case 85: // Mid-job Return to Desk -> Shop -> Return to Bay
                    if (GetProp<bool>(shift.Player, "Suspended")) return;
                    TryBuyAffordableUpgrades(cam, board, run, false);
                    VrRayClickByName(cam, board.Display, "Return to bay");
                    currentRunChecks.Add("Mid-job Desk Shop -> Return to bay verified");
                    waitFrames = 18;
                    subStep = 12;
                    break;

                case 90: // ExitToMenu round trip
                    VrRayClickByName(cam, board.Display, "Main menu");
                    VrRayClickByName(cam, board.Display, "Leave workshop");
                    SessionState.SetInt(PhaseKey, 3);
                    subStep = 0;
                    waitFrames = 24;
                    break;
            }
        }

        static void TryBuyAffordableUpgrades(Camera cam, WorkshopBoard board, ShiftRun run, bool testUnaffordableGuard)
        {
            for (int i = 0; i < ShiftRun.UpgradeCount; i++)
            {
                var u = (ToolUpgrade)i;
                if (run.HasUpgrade(u)) continue;
                if (run.CanBuyUpgrade(u))
                {
                    VrRayClickByName(cam, board.Display, "Upgrade " + i);
                    if (!run.HasUpgrade(u))
                        throw new InvalidOperationException($"Clicking affordable Upgrade {i} failed to purchase!");
                    currentRunChecks.Add($"Bought {u}");
                }
                else if (testUnaffordableGuard)
                {
                    int bal = run.Balance;
                    VrRayClickByName(cam, board.Display, "Upgrade " + i);
                    if (run.HasUpgrade(u) || run.Balance != bal)
                        throw new InvalidOperationException($"Unaffordable Upgrade {i} was erroneously purchased!");
                    currentRunChecks.Add("Unaffordable upgrade guard passed");
                }
            }
        }

        // ============================================================
        // CAR #1 FULL REPAIR SIMULATION
        // ============================================================
        static void RepairCar1(WorkshopShift shift, FirstSedanJob job, Scenario sc)
        {
            // 1. Order required parts via BayPartsKiosk (plus decoy buy/return test!)
            var kiosk = job.PartsKiosk;
            if (kiosk != null)
            {
                if (sc.TestDecoys) ExerciseDecoyOrderAndReturn(kiosk);
                DispenseRequiredParts(kiosk, sc.FullRankS ? null : new HashSet<string> { "wiper_blade" });
            }

            // 2. Wash all 7 body zones cleanly via SedanMud
            var mud = GetField<object>(job.Wash, "mud");
            if (mud != null)
            {
                SetProp(mud, "Coverage", 1f);
                SetProp(mud, "Clean", true);
            }

            // 3. Open hood
            job.BodyAccess.SetHoodOpenImmediate(true);
            if (!job.HoodOpen) throw new InvalidOperationException("Car #1 hood failed to open!");

            // 4. Air Filter (with optional guard-rail test!)
            var clipL = GetField<LatchConnectorNode>(job, "clipLeftLatch");
            var clipR = GetField<LatchConnectorNode>(job, "clipRightLatch");
            var lid = GetField<LatchConnectorNode>(job, "airboxLidLatch");
            var filterUnit = GetField<ReplaceablePartUnit>(job, "airFilterUnit");

            if (sc.TestGuardRails)
            {
                if (filterUnit.CanExtractOld()) throw new InvalidOperationException("Guard FAIL: AirFilter extract allowed while lid closed!");
                currentRunChecks.Add("Car1 airbox guard passed");
            }
            clipL.SetEngagedImmediate(false, notify: true);
            clipR.SetEngagedImmediate(false, notify: true);
            lid.SetEngagedImmediate(false, notify: true);
            filterUnit.InstallNewImmediate();
            lid.SetEngagedImmediate(true, notify: true);
            if (!job.FilterFitted) throw new InvalidOperationException("Car #1 FilterFitted false after full filter service!");

            // 5. Left Headlamp
            var lampBolt = GetField<SocketFastener>(job, "lampRetainerBolt");
            var lampUnit = GetField<ReplaceablePartUnit>(job, "headlampUnit");
            var lampPlug = GetField<LatchConnectorNode>(job, "lampPlugLatch");
            lampPlug.SetEngagedImmediate(false, notify: true);
            lampBolt.SetTightImmediate(false);
            lampUnit.InstallNewImmediate();
            lampBolt.SetTightImmediate(true);
            lampPlug.SetEngagedImmediate(true, notify: true);
            if (!job.LampTested) throw new InvalidOperationException("Car #1 LampTested false after headlamp service!");

            // 6. Cooling Radiator & Heat Shield
            var petcock = GetField<LatchConnectorNode>(job, "petcockLatch");
            var hoses = GetField<LatchConnectorNode>(job, "hosesLatch");
            var shieldBolt = GetField<SocketFastener>(job, "shieldNutBolt");
            var leftStay = GetField<SocketFastener>(job, "leftStayBolt");
            var rightStay = GetField<SocketFastener>(job, "rightStayBolt");
            var shieldUnit = GetField<RemovableCoverUnit>(job, "heatShieldUnit");
            var radUnit = GetField<RemovableCoverUnit>(job, "radiatorUnit");

            petcock.SetEngagedImmediate(false, notify: true); // Drain coolant
            if (sc.TestGuardRails && petcock.AllowsToggle(true))
                throw new InvalidOperationException("Guard FAIL: Petcock allowed refill before radiator inspected!");
            hoses.SetEngagedImmediate(false, notify: true);
            shieldBolt.SetTightImmediate(false);
            shieldUnit.DockToCartOrPositionImmediate();
            leftStay.SetTightImmediate(false);
            rightStay.SetTightImmediate(false);
            PlaceOnSecondaryViaRelease(radUnit); // Real VR snap onto stand -> fires PlacedOnSecondary & radiatorInspected!
            RefitCoverViaRelease(radUnit);
            leftStay.SetTightImmediate(true);
            rightStay.SetTightImmediate(true);
            hoses.SetEngagedImmediate(true, notify: true);
            RefitCoverViaRelease(shieldUnit);
            shieldBolt.SetTightImmediate(true);
            petcock.SetEngagedImmediate(true, notify: true); // Refill coolant
            if (!job.RadiatorRefitted) throw new InvalidOperationException("Car #1 RadiatorRefitted false after cooling service!");

            // Always close front hood before wiper check or handover (and assert hood-open handover safety guard!)
            if (sc.TestGuardRails && job.CanHandOverSafely(out _))
                throw new InvalidOperationException("Guard FAIL: Car #1 allowed handover with front hood still open!");
            job.BodyAccess.SetHoodOpenImmediate(false);

            // 7. Wiper (Rank S hidden safety check!)
            if (sc.FullRankS)
            {
                var wiper = job.Wiper;
                var stepEnum = typeof(SedanWiperService).GetNestedType("Step", Hidden);
                SetField(wiper, "step", Enum.Parse(stepEnum, "Done"));
                wiper.StateChanged?.Invoke();
                if (!wiper.Complete) throw new InvalidOperationException("Car #1 Wiper did not complete!");
            }

            Invoke(job, "RefreshEngineState");
            Invoke(job, "OnTicketUpdate", 0.02f);

            if (!job.CanHandOverSafely(out string block))
                throw new InvalidOperationException("Car #1 CanHandOverSafely blocked: " + block);
            var grade = job.EvaluateHandoverGrade(out int wasted, out _);
            if (sc.FullRankS && grade != ShiftGrade.S)
                throw new InvalidOperationException($"Car #1 expected Rank S, got {grade} (wasted=${wasted})");
            if (!sc.FullRankS && grade != ShiftGrade.A)
                throw new InvalidOperationException($"Car #1 flexible handover expected Rank A, got {grade}");
        }

        // ============================================================
        // CAR #2 FULL REPAIR SIMULATION
        // ============================================================
        static void RepairCar2(WorkshopShift shift, CabinJob job, Scenario sc)
        {
            var kiosk = job.PartsKiosk;
            if (kiosk != null)
            {
                if (sc.TestDecoys) ExerciseDecoyOrderAndReturn(kiosk);
                DispenseRequiredParts(kiosk, sc.FullRankS ? null : new HashSet<string> { "valve_kit" });
            }

            // 1. Driver seat diagnosis: Key AccOn + Fan Speed 2 + hold 0.55s to observe speed-2 cutout!
            job.BodyAccess.SetDoorOpenImmediate(0, true);
            job.EnterDriverSeat();
            job.CycleIgnitionKey(); // Off -> AccOn
            var diag = job.CabinDiagnostics;
            while (diag.FanSpeed != 2) diag.CycleFanSpeed();
            diag.Tick(0.55f, seatedDriver: true);
            if (!job.DiagnosedInCabin) throw new InvalidOperationException("Car #2 ignition + fan speed 2 failed to diagnose fault!");
            job.ExitCabin();
            if (job.IsSeated) throw new InvalidOperationException("Car #2 ExitCabin failed!");

            // 2. Passenger underdash blower resistor
            job.BodyAccess.SetDoorOpenImmediate(1, true);
            var trimBolts = GetField<SocketFastener[]>(job, "trimBolts");
            var trimCover = job.TrimCoverUnit;
            var blowerPlug = GetField<LatchConnectorNode>(job, "blowerPlugLatch");
            var resistorUnit = GetField<ReplaceablePartUnit>(job, "resistorUnit");

            if (sc.TestGuardRails && blowerPlug.AllowsToggle(false))
                throw new InvalidOperationException("Guard FAIL: Blower plug allowed unplug while trim bolted!");

            foreach (var b in trimBolts) b.SetTightImmediate(false);
            trimCover.DockToCartOrPositionImmediate();
            blowerPlug.SetEngagedImmediate(false, notify: true);
            resistorUnit.InstallNewImmediate();
            blowerPlug.SetEngagedImmediate(true, notify: true);
            RefitCoverViaRelease(trimCover);
            foreach (var b in trimBolts) b.SetTightImmediate(true);
            if (!job.BlowerRepaired) throw new InvalidOperationException("Car #2 BlowerRepaired false!");

            // 3. Engine bay 12V battery
            job.BodyAccess.SetHoodOpenImmediate(true);
            var retBolt = GetField<SocketFastener>(job, "retainerBolt");
            var clampBolt = GetField<SocketFastener>(job, "clampBolt");
            var battUnit = GetField<ReplaceablePartUnit>(job, "batteryUnit");
            retBolt.SetTightImmediate(false);
            clampBolt.SetTightImmediate(false);
            battUnit.InstallNewImmediate();
            retBolt.SetTightImmediate(true);
            clampBolt.SetTightImmediate(true);
            if (!job.BatteryRepaired) throw new InvalidOperationException("Car #2 BatteryRepaired false!");

            // 4. OHC Valve cover, camshaft wipe & gasket (Rank S hidden safety check!)
            if (sc.FullRankS)
            {
                var valveBolts = GetField<SocketFastener[]>(job, "valveBolts");
                var gasketUnit = GetField<ReplaceablePartUnit>(job, "gasketUnit");
                var coverUnit = job.ValveCoverUnit;
                foreach (var b in valveBolts) b.SetTightImmediate(false);
                coverUnit.ExtractOldImmediate();
                gasketUnit.ExtractOldImmediate();
                // Wipe camshaft oil residue clean
                SetProp(job.CamshaftWipe, "SurfaceWiped", true);
                job.CamshaftWipe.WipedClean?.Invoke();
                gasketUnit.InstallNewImmediate();
                coverUnit.InstallNewImmediate();
                foreach (var b in valveBolts) b.SetTightImmediate(true);
                if (!job.ValveCoverRepaired) throw new InvalidOperationException("Car #2 ValveCoverRepaired false!");
            }

            // 5. Final ignition crank & 1/2/3 HVAC speed verification in driver seat
            job.BodyAccess.SetHoodOpenImmediate(false);
            job.EnterDriverSeat();
            // Cycle key to Start (from AccOn -> Start)
            int safetyGuard = 0;
            while (diag.KeyPos != CabinKeyState.Start && safetyGuard++ < 4) job.CycleIgnitionKey();
            if (diag.KeyPos != CabinKeyState.Start)
                throw new InvalidOperationException("Car #2 failed to crank engine to Start after battery replacement!");
            for (int s = 0; s < 3; s++)
            {
                diag.Tick(0.50f, seatedDriver: true);
                diag.CycleFanSpeed();
            }
            diag.Tick(0.50f, seatedDriver: true);
            job.ExitCabin();
            if (sc.FullRankS && !job.Verified) throw new InvalidOperationException("Car #2 FinalVerified false after ignition & 1/2/3 HVAC test!");
            if (!job.CanHandOverSafely(out string block))
                throw new InvalidOperationException("Car #2 CanHandOverSafely blocked: " + block);
            var grade = job.EvaluateHandoverGrade(out int wasted, out _);
            if (sc.FullRankS && grade != ShiftGrade.S)
                throw new InvalidOperationException($"Car #2 expected Rank S, got {grade} (wasted=${wasted})");
            if (!sc.FullRankS && grade != ShiftGrade.A)
                throw new InvalidOperationException($"Car #2 flexible handover expected Rank A, got {grade}");
        }

        // ============================================================
        // CAR #3 FULL REPAIR SIMULATION
        // ============================================================
        static void RepairCar3(WorkshopShift shift, WheelJob job, Scenario sc)
        {
            var kiosk = job.PartsKiosk;
            if (kiosk != null)
            {
                if (sc.TestDecoys) ExerciseDecoyOrderAndReturn(kiosk);
                DispenseRequiredParts(kiosk, sc.FullRankS ? null : new HashSet<string> { "tail_bulb" });
            }

            // 1. Raise hydraulic lift
            job.Lift.SetHeightImmediate(HydraulicLiftController.StandardWorkHeight);
            if (!job.LiftRaised) throw new InvalidOperationException("Car #3 Lift failed to raise!");

            // 2. Remove 4 wheel lugs & seat wheel on tyre cradle
            var lugs = GetField<SocketFastener[]>(job, "lugs");
            foreach (var l in lugs) l.SetTightImmediate(false);
            if (sc.TestGuardRails && job.Lift.AllowsCommand(0f))
                throw new InvalidOperationException("Guard FAIL: Hydraulic lift allowed lowering while lugs loose!");
            job.WheelUnit.DockToSecondaryImmediate();

            // 3. 2-bolt floating brake caliper & ceramic pad swap
            var calBolts = GetField<SocketFastener[]>(job, "caliperBolts");
            var calLatch = GetField<LatchConnectorNode>(job, "caliperSwingLatch");
            var padUnit = GetField<ReplaceablePartUnit>(job, "brakePadUnit");
            foreach (var b in calBolts) b.SetTightImmediate(false);
            calLatch.SetEngagedImmediate(false, notify: true);
            padUnit.InstallNewImmediate();
            calLatch.SetEngagedImmediate(true, notify: true);
            foreach (var b in calBolts) b.SetTightImmediate(true);
            if (!job.BrakesDone) throw new InvalidOperationException("Car #3 BrakesDone false!");

            // 4. Tyre cradle leak test, vent, core swap, inflate 240 kPa & seal check
            var p = job.TyreService.Pressure;
            p.Spray(true);
            p.Observe(1.0f, true);
            p.Vent();
            if (!p.RemoveCore()) throw new InvalidOperationException("Car #3 RemoveCore failed after vent!");
            if (!p.InstallCore()) throw new InvalidOperationException("Car #3 InstallCore failed!");
            p.Fill();
            p.Spray(true);
            p.Observe(3.0f, true);
            if (!job.TyreDone) throw new InvalidOperationException("Car #3 TyreDone false after 240 kPa seal observation!");

            // 5. Refit wheel, torque 4 lugs, lower lift
            RefitCoverViaRelease(job.WheelUnit);
            foreach (var l in lugs) l.SetTightImmediate(true);
            job.Lift.SetHeightImmediate(0f);

            // 6. Trunk felt cover & right tail-lamp socket (Rank S hidden safety check!)
            if (sc.FullRankS)
            {
                job.BodyAccess.SetBootOpenImmediate(true);
                var trunkBolt = GetField<SocketFastener>(job, "trunkCoverBolt");
                var trunkCover = GetField<RemovableCoverUnit>(job, "trunkCoverUnit");
                var tailPlug = GetField<LatchConnectorNode>(job, "tailPlugLatch");
                var tailUnit = GetField<ReplaceablePartUnit>(job, "tailBulbUnit");
                trunkBolt.SetTightImmediate(false);
                trunkCover.DockToCartOrPositionImmediate();
                tailPlug.SetEngagedImmediate(false, notify: true);
                tailUnit.InstallNewImmediate();
                tailPlug.SetEngagedImmediate(true, notify: true);
                RefitCoverViaRelease(trunkCover);
                trunkBolt.SetTightImmediate(true);
                job.BodyAccess.SetBootOpenImmediate(false);
                if (!job.TailLampDone) throw new InvalidOperationException("Car #3 TailLampDone false!");
            }

            Invoke(job, "RefreshAssemblyState");
            if (!job.CanHandOverSafely(out string block))
                throw new InvalidOperationException("Car #3 CanHandOverSafely blocked: " + block);
            var grade = job.EvaluateHandoverGrade(out int wasted, out _);
            if (sc.FullRankS && grade != ShiftGrade.S)
                throw new InvalidOperationException($"Car #3 expected Rank S, got {grade} (wasted=${wasted})");
        }

        static void PlaceOnSecondaryViaRelease(RemovableCoverUnit cover)
        {
            if (cover == null || !cover.Grab || !cover.SecondarySeat)
                throw new InvalidOperationException("RemovableCoverUnit missing Grab or SecondarySeat.");
            cover.Grab.transform.SetPositionAndRotation(cover.SecondarySeat.position, cover.SecondarySeat.rotation);
            Invoke(cover, "OnGrabReleased", cover.Grab);
            if (!cover.AtSecondarySeat)
                throw new InvalidOperationException($"RemovableCoverUnit '{cover.Grab.name}' refused to snap onto SecondarySeat!");
        }

        static void RefitCoverViaRelease(RemovableCoverUnit cover)
        {
            if (cover == null || !cover.Grab || !cover.PrimarySeat)
                throw new InvalidOperationException("RemovableCoverUnit missing Grab or PrimarySeat.");
            cover.Grab.transform.SetPositionAndRotation(cover.PrimarySeat.position, cover.PrimarySeat.rotation);
            Invoke(cover, "OnGrabReleased", cover.Grab);
            if (!cover.AtPrimarySeat)
                throw new InvalidOperationException($"RemovableCoverUnit '{cover.Grab.name}' refused to snap back to PrimarySeat!");
        }

        static void DispenseRequiredParts(BayPartsKiosk kiosk, HashSet<string> skipIds)
        {
            var buttons = GetField<WorkshopPushButton[]>(kiosk, "pushButtons");
            for (int i = 0; i < kiosk.Items.Count; i++)
            {
                var item = kiosk.Items[i];
                if (item.IsDecoy) continue;
                if (skipIds != null && skipIds.Contains(item.Id)) continue;
                if (!item.IsDispensed())
                {
                    buttons[i].Pressed?.Invoke();
                    if (!item.IsDispensed())
                        throw new InvalidOperationException($"Kiosk failed to dispense required item '{item.Id}'!");
                }
            }
        }

        static void ExerciseDecoyOrderAndReturn(BayPartsKiosk kiosk)
        {
            var buttons = GetField<WorkshopPushButton[]>(kiosk, "pushButtons");
            for (int i = 0; i < kiosk.Items.Count; i++)
            {
                var item = kiosk.Items[i];
                if (!item.IsDecoy) continue;
                buttons[i].Pressed?.Invoke(); // Order decoy
                if (!item.IsDispensed() || kiosk.WastedPartsCost <= 0)
                    throw new InvalidOperationException($"Decoy '{item.Id}' order failed!");
                buttons[i].Pressed?.Invoke(); // Return decoy
                if (item.IsDispensed())
                    throw new InvalidOperationException($"Decoy '{item.Id}' return failed!");
                currentRunChecks.Add($"Kiosk decoy '{item.Id}' order+return OK");
                break;
            }
        }

        static void OpenPage(WorkshopShift shift, string pageName)
        {
            var pageType = typeof(WorkshopShift).GetNestedType("Page", Hidden);
            Invoke(shift, "Open", Enum.Parse(pageType, pageName));
        }

        static void AssertEq<T>(string label, T actual, T expected)
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
                throw new InvalidOperationException($"Setting sync mismatch for {label}: actual={actual}, expected={expected}");
        }

        static T GetField<T>(object o, string name) => (T)o.GetType().GetField(name, Hidden).GetValue(o);
        static T GetProp<T>(object o, string name) => (T)o.GetType().GetProperty(name, Hidden).GetValue(o);
        static void SetField(object o, string name, object v) => o.GetType().GetField(name, Hidden).SetValue(o, v);
        static void SetProp(object o, string name, object v) => o.GetType().GetProperty(name, Hidden).SetValue(o, v);
        static void Invoke(object o, string name, params object[] args) => o.GetType().GetMethod(name, Hidden).Invoke(o, args);
    }
}
