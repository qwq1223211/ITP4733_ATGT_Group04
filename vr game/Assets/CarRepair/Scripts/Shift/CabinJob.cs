using System.Collections.Generic;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Ticket #2 (V2 Modular Architecture): Ashford64 Executive Cabin, Battery & Valve Cover Overhaul.
    /// Declaratively composed atop WorkshopTicketJob + CabinDiagnosticModule + CamshaftWipeModule +
    /// RemovableCoverUnit + LatchConnectorNode + ReplaceablePartUnit + FastenerHost.
    /// </summary>
    public sealed class CabinJob : WorkshopTicketJob
    {
        CabinDiagnosticModule cabinDiag;
        CamshaftWipeModule camshaftWipe;
        Mesh boltHexMesh;

        // Task 2: 2-bolt passenger under-dash trim panel & recessed HVAC blower module
        readonly SocketFastener[] trimBolts = new SocketFastener[2];
        RemovableCoverUnit trimCoverUnit;
        LatchConnectorNode blowerPlugLatch;
        ReplaceablePartUnit resistorUnit;
        Light gloveboxServiceLight;
        bool resistorRepaired;

        // Task 3: Engine bay 12V battery & top positive/negative terminal clamps
        SocketFastener retainerBolt, clampBolt;
        ReplaceablePartUnit batteryUnit;
        TMPro.TextMeshPro batteryStatusTag;
        ParticleSystem terminalSparkFx;
        bool batterySecured;

        // Task 4: Engine bay valve cover, 3D OHC camshaft wipe & rubber gasket
        readonly SocketFastener[] valveBolts = new SocketFastener[4];
        ReplaceablePartUnit gasketUnit, valveCoverUnit;
        bool coverSecured;

        public CabinDiagnosticModule CabinDiagnostics => cabinDiag;
        public CamshaftWipeModule CamshaftWipe => camshaftWipe;
        public RemovableCoverUnit TrimCoverUnit => trimCoverUnit;
        public ReplaceablePartUnit ValveCoverUnit => valveCoverUnit;
        public bool DiagnosedInCabin => cabinDiag != null && cabinDiag.FaultDiagnosed;
        public bool BlowerRepaired => resistorRepaired;
        public bool BatteryRepaired => batterySecured;
        public bool ValveCoverRepaired => coverSecured;
        public bool Verified => cabinDiag != null && cabinDiag.FinalVerified;
        public bool PrimaryComplaintsFixed => resistorRepaired && batterySecured;
        public bool HiddenHazardFixed => coverSecured;
        public bool HasAnyActivity =>
            DiagnosedInCabin ||
            (cabinDiag != null && cabinDiag.KeyPos != CabinKeyState.Off) ||
            (diagTablet != null && diagTablet.ScannedZoneCount > 0) ||
            DiscoveredFaultCount > 0 ||
            resistorRepaired || batterySecured || coverSecured ||
            (partsKiosk != null && partsKiosk.TotalTabCost > 0);

        public override ServiceStation PrimaryStation => ServiceStation.Cabin;
        public override bool ReadyForRecommendedHandover => PrimaryComplaintsFixed && CanHandOverSafely(out _);
        public override bool ReadyForMasterRank =>
            PrimaryComplaintsFixed && HiddenHazardFixed &&
            (partsKiosk == null || partsKiosk.WastedPartsCount == 0) &&
            CanHandOverSafely(out _);
        public override string GetGoalSummary() => NextGoalSummary();

        public void EnterDriverSeat() => bodyAccess?.EnterDriverSeat();
        public void EnterPassengerSeat() => bodyAccess?.EnterPassengerSeat();
        public void ExitCabin() => bodyAccess?.ExitCabin();
        public void CycleIgnitionKey() => cabinDiag?.CycleIgnitionKey();

        /// <summary>Deterministic helper for automated visual audit to unbolt & rest the passenger trim panel.</summary>
        public void RemovePassengerTrimForAudit()
        {
            for (int i = 0; i < trimBolts.Length; i++) trimBolts[i]?.SetTightImmediate(false);
            trimCoverUnit?.DockToCartOrPositionImmediate();
            RefreshAssemblyState();
        }

        /// <summary>Deterministic helper for automated visual audit to unbolt & lift off the oily valve cover.</summary>
        public void RemoveOldValveCoverForAudit()
        {
            for (int i = 0; i < valveBolts.Length; i++) valveBolts[i]?.SetTightImmediate(false);
            valveCoverUnit?.ExtractOldImmediate();
            RefreshAssemblyState();
        }

        public override void Begin(WorkshopShift owner, bool guided)
        {
            InitializeTicketBase(owner, trimVariant: 1, enableHood: true, enableCabinSeats: true,
                enableBoot: false, enableRearDoors: false, parkFlatBayLift: true, onSeatChanged: RefreshAssemblyState);

            boltHexMesh = MechanicalHardware.MakeHexHead();
            cabinDiag = new CabinDiagnosticModule(owner, car, cartRepo,
                () => (resistorRepaired, batterySecured, coverSecured), RefreshAssemblyState)
            {
                CanCrankSafely = (out string blockReason) =>
                {
                    if (valveCoverUnit != null && valveCoverUnit.OldExtracted && !valveCoverUnit.NewInstalled)
                    {
                        blockReason = WorkshopLocale.Tr("Refit the valve cover before cranking the engine!", "气门室盖处于掀开状态，请先装回盖板再点火！");
                        return false;
                    }
                    blockReason = null;
                    return true;
                },
                AccessoryInspected = () =>
                {
                    if (!batterySecured) MarkFaultDiscovered("battery");
                    if (!coverSecured) MarkFaultDiscovered("oil_leak");
                    RefreshAssemblyState();
                }
            };

            BuildUnderdashBlowerAssembly();
            BuildBatteryAssembly();
            BuildValveCoverAssembly();
            SetupTerminalsAndCatalog();

            bodyAccess.Changed += OnBodyAccessChanged;
            WorkshopLocale.Changed += RefreshAssemblyState;
            RefreshAssemblyState();
        }

        void OnBodyAccessChanged()
        {
            if (bodyAccess && bodyAccess.HoodOpen)
            {
                if (!batterySecured) MarkFaultDiscovered("battery");
                if (!coverSecured) MarkFaultDiscovered("oil_leak");
            }
            RefreshAssemblyState();
        }

        void SetupTerminalsAndCatalog()
        {
            // Next to the rolling cart off the front-left fender: 1 step from Driver Cabin, Engine Bay, and Cart!
            SetupNonLinearTerminals(new Vector3(-2.12f, 0f, 2.48f), new Vector3(-1.50f, 0f, .55f),
                BuildTabletOverview, RefreshAssemblyState);

            diagTablet.AddZone(new DiagnosticScanZone(
                "cabin_hvac",
                "Cabin Switchgear & HVAC",
                "座舱电控与空调鼓风系统",
                () => car.Point(new Vector3(.22f, .76f, .46f)),
                .90f,
                () =>
                {
                    string fLine = resistorRepaired
                        ? WorkshopLocale.Tr("[OK] HVAC Blower Resistor: Speeds 1/2/3 active", "【正常】鼓风机调速模块：1/2/3 档风速均正常")
                        : WorkshopLocale.Tr("[FAULT] HVAC Speed-2 Stage: Burnt resistor under passenger dash trim",
                            "【故障】鼓风机 2 档断风：副驾手套箱下护板内调速电阻烧蚀");
                    string cLine = WorkshopLocale.Tr("[OK] AC Compressor Clutch: Healthy", "【正常】空调压缩机离合器：工况正常");
                    return fLine + "\n" + cLine;
                },
                () => { MarkFaultDiscovered("blower"); RefreshAssemblyState(); }));

            // Unified Engine Bay scan zone: 1 scan reveals BOTH 12V Battery & Valve Cover Oil Seal (zero overlapping zone confusion!)
            diagTablet.AddZone(new DiagnosticScanZone(
                "engine_bay_all",
                "Engine Bay: 12V Battery & Cylinder Head",
                "前引擎舱总成：12V蓄电池与气门室盖",
                () => car.Point(new Vector3(.18f, .78f, 1.46f)),
                1.16f,
                () =>
                {
                    string bLine = batterySecured
                        ? WorkshopLocale.Tr("[OK] 12V AGM Battery: 12.8V · Ready to crank! ✓", "【正常】12V 蓄电池：电压 12.8V · 打火强劲 ✓")
                        : WorkshopLocale.Tr("[FAULT 1] 12V Battery: Dead cells (9.4V) -> Unbolt RED(+) & BLACK(-) top nuts & swap Battery",
                            "【主诉故障】12V 蓄电池亏电（仅9.4V）→ 松开顶面红(+)/黑(-)两颗螺母换新电瓶");
                    string vLine = coverSecured
                        ? WorkshopLocale.Tr("[OK] Valve Cover Seal: Wiped clean & torqued (Rank S ✓)", "【正常】气门室盖密封：缸盖已擦净换垫紧固（S级项 ✓）")
                        : WorkshopLocale.Tr("[ADVISORY] Valve Cover Oil Leak -> Unbolt 4 head bolts, wipe sludge & fit Seal Kit (+$120 Rank S)",
                            "【隐藏隐患】气门室盖渗机油 → 松 4 颗螺栓、擦油泥换密封套件（+S级奖）");
                    return bLine + "\n" + vLine;
                },
                () => { MarkFaultDiscovered("battery"); MarkFaultDiscovered("oil_leak"); RefreshAssemblyState(); }));

            partsKiosk.AddUnitItem("battery", "12V AGM Battery", "12V 免维护蓄电池", 45, batteryUnit);
            partsKiosk.AddUnitItem("resistor", "HVAC Blower Module", "鼓风机调速模块", 30, resistorUnit);
            partsKiosk.AddDualUnitKit("valve_kit", "Valve Cover Seal Kit", "气门室盖密封套件", 35, gasketUnit, valveCoverUnit);
            partsKiosk.AddDecoyItem("decoy_relay", "Starter Solenoid Relay", "起动机电磁继电器", 30);
            partsKiosk.AddDecoyItem("decoy_clutch", "AC Compressor Clutch", "空调压缩机离合器", 50);
            partsKiosk.RefreshUI();
        }

        string BuildTabletOverview()
        {
            int pDone = (resistorRepaired ? 1 : 0) + (batterySecured ? 1 : 0);
            string hState = coverSecured
                ? WorkshopLocale.Tr("FIXED ✓", "已排除 ✓")
                : IsFaultDiscovered("oil_leak")
                    ? WorkshopLocale.Tr("VALVE OIL WEEP", "气门室盖渗油")
                    : WorkshopLocale.Tr("UNSCANNED [?]", "待排查 [?]");
            return WorkshopLocale.Tr(
                $"Reported symptoms fixed: {pDone}/2\nHidden safety check: {hState}\nPoint at Cabin Dash or Engine Bay + hold Trigger.",
                $"车主报修主诉进度：{pDone}/2 项\n隐藏安全隐患：{hState}\n对准座舱仪表台或前引擎舱按住扳机扫描。");
        }

        void BuildUnderdashBlowerAssembly()
        {
            // Authentic classic-sedan behind-glovebox HVAC service bay (chest/waist-comfortable VR ergonomics, no floor crouching)
            var underdashAnchor = cartRepo.Own(car.Frame, "Passenger glovebox HVAC bay", new Vector3(.435f, .765f, .478f));
            underdashAnchor.localRotation = Quaternion.Euler(6f, 0f, 0f);

            var trimFbx = OverhaulPartLibrary.Spawn("PassengerUnderdashTrim", underdashAnchor);
            Transform coverVisual = null, plenumVisual = null;
            if (trimFbx)
            {
                coverVisual = OverhaulPartLibrary.FindDeep(trimFbx.transform, "UnderdashTrimCoverRoot");
                plenumVisual = OverhaulPartLibrary.FindDeep(trimFbx.transform, "HvacPlenumCavityRoot");
                if (coverVisual) coverVisual.SetParent(null, false);
                if (plenumVisual)
                {
                    plenumVisual.SetParent(underdashAnchor, false);
                    plenumVisual.localPosition = new Vector3(0f, 0f, .004f);
                    plenumVisual.localRotation = Quaternion.identity;
                }
            }
            if (!plenumVisual)
            {
                var fbDuct = Box(underdashAnchor, "Fallback plenum", new Vector3(0f, .01f, .065f), new Vector3(.32f, .13f, .09f), Color.black);
                fbDuct.GetComponent<Collider>().enabled = false;
                fbDuct.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            }

            // Soft built-in glovebox bay LED light (warm, glare-free illumination inside the plenum cavity once cover is removed)
            var bayLightGo = Node(underdashAnchor, "Glovebox service bay light", new Vector3(0f, .034f, -.004f));
            gloveboxServiceLight = bayLightGo.AddComponent<Light>();
            gloveboxServiceLight.type = LightType.Point;
            gloveboxServiceLight.color = new Color(1f, .94f, .84f);
            gloveboxServiceLight.range = .42f;
            gloveboxServiceLight.intensity = .35f;
            gloveboxServiceLight.shadows = LightShadows.None;
            gloveboxServiceLight.enabled = false;

            var resistorSeat = Node(underdashAnchor, "Recessed blower resistor socket", new Vector3(-.042f, .012f, .048f)).transform;
            blowerPlugLatch = LatchConnectorNode.CreateBevelKey(shift, underdashAnchor, "Blower 4-pin harness plug",
                new Vector3(.028f, -.008f, .016f), Quaternion.identity, new Vector3(.048f, .036f, .042f),
                WorkshopToolModels.AnodizedTeal, startEngaged: true, maxRayDistance: 1.75f);
            blowerPlugLatch.BindLocalPoseSwap(blowerPlugLatch.Root.transform,
                new Pose(new Vector3(.028f, -.008f, .016f), Quaternion.identity),
                new Pose(new Vector3(.028f, -.008f, -.018f), Quaternion.identity));
            blowerPlugLatch.AllowsToggle = wantPlugged =>
                !trimCoverUnit.AtPrimarySeat && (!wantPlugged || !resistorUnit.OldExtracted || resistorUnit.NewInstalled);
            blowerPlugLatch.BlockedReason = wantPlugged => trimCoverUnit.AtPrimarySeat
                ? WorkshopLocale.Tr("Unscrew & remove the glovebox access cover first", "请先用棘轮拆下副驾手套箱检修盖板")
                : WorkshopLocale.Tr("Insert the new blower resistor module before plugging in", "请先装入新鼓风机模块再插回线束");
            blowerPlugLatch.PromptSelector = plugged => plugged
                ? WorkshopLocale.Tr("Trigger · Unplug 4-pin harness", "扳机 · 拔下 4 针防水插头")
                : WorkshopLocale.Tr("Trigger · Reconnect 4-pin harness", "扳机 · 插回 4 针防水插头");
            blowerPlugLatch.StateChanged = _ => { EvaluateBlowerCompletion(); RefreshAssemblyState(); };
            blowerPlugLatch.ShouldGlow = () => !resistorRepaired && !trimCoverUnit.AtPrimarySeat &&
                (blowerPlugLatch.Engaged ? !resistorUnit.NewInstalled : resistorUnit.NewInstalled);

            var trimSeat = Node(underdashAnchor, "Glovebox access cover seat", Vector3.zero).transform;
            var trimCartSlot = cartRepo.CreateDeckSlot("Glovebox cover rest", new Vector2(.16f, .44f), new Vector2(.34f, .14f), CartSlotKind.Generic, "GLOVEBOX", "手套箱盖板", .035f);
            var coverRoot = cartRepo.Own(trimSeat, "Glovebox access cover", Vector3.zero);
            if (coverVisual)
            {
                coverVisual.SetParent(coverRoot, false);
                coverVisual.localPosition = Vector3.zero;
                coverVisual.localRotation = Quaternion.identity;
            }
            else
            {
                var fbCover = Box(coverRoot, "Fallback trim cover", Vector3.zero, new Vector3(.37f, .15f, .014f), Color.black);
                fbCover.GetComponent<Collider>().enabled = false;
                fbCover.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.TrimVinylMat;
            }
            var coverGrab = MakeGrabbable(coverRoot, new Vector3(.38f, .155f, .032f), rayDistance: 1.85f);
            trimCoverUnit = TrackUnit(new RemovableCoverUnit(shift, coverGrab, trimSeat, trimCartSlot)
            {
                PrimarySnapRadius = .24f,
                ExtractRadius = .11f,
                CartLocalRot = Quaternion.Euler(90f, 0f, 0f),
                CanRemoveFromPrimary = () => !resistorRepaired && FastenerHost.AllLoose(trimBolts) &&
                    (bodyAccess.PassengerDoorOpen || bodyAccess.SeatedPassenger),
                CanRefitToPrimary = () => (!resistorUnit.OldExtracted || resistorUnit.NewInstalled) && blowerPlugLatch.Engaged,
                LockedPromptProvider = () => !FastenerHost.AllLoose(trimBolts)
                    ? WorkshopLocale.Tr("Unscrew the 2 glovebox cover bolts with the ratchet first", "先用棘轮松开手套箱盖板 2 颗固定螺丝")
                    : null,
                RemovedFromPrimary = () => { MarkFaultDiscovered("blower"); RefreshAssemblyState(); },
                RefittedToPrimary = () => { EvaluateBlowerCompletion(); RefreshAssemblyState(); }
            });

            float[] tabX = { -.148f, .148f };
            for (int i = 0; i < 2; i++)
            {
                trimBolts[i] = fasteners.AddHexBolt(underdashAnchor, "Glovebox cover bolt " + (i + 1),
                    new Vector3(tabX[i], -.068f, -.008f), Quaternion.Euler(-90f, 0f, 0f),
                    startTight: true, onChanged: () => { EvaluateBlowerCompletion(); RefreshAssemblyState(); }, customHeadMesh: boltHexMesh);
                trimBolts[i].AllowsTurn = loosen => !resistorRepaired && (bodyAccess.PassengerDoorOpen || bodyAccess.SeatedPassenger) &&
                    (loosen ? trimCoverUnit.AtPrimarySeat : ((!resistorUnit.OldExtracted || resistorUnit.NewInstalled) && blowerPlugLatch.Engaged && trimCoverUnit.AtPrimarySeat));
            }

            var (resNewSlot, resUsedSlot) = cartRepo.CreatePairedStockSlots("Blower resistor stock",
                new Vector2(-.04f, -.47f), new Vector2(-.23f, -.47f), new Vector2(.13f, .10f), "HVAC", "鼓风机模块", .034f);

            var oldResGrab = BuildResistorGrab("Burnt blower resistor", resistorSeat, worn: true);
            var newResGrab = BuildResistorGrab("New blower resistor", resNewSlot, worn: false);
            resistorUnit = TrackUnit(new ReplaceablePartUnit(shift, resistorSeat, oldResGrab, newResGrab, resNewSlot, resUsedSlot, snapRadius: .24f)
            {
                ExtractRadius = .12f,
                CanExtractOld = () => !trimCoverUnit.AtPrimarySeat && !blowerPlugLatch.Engaged,
                OldLockedReason = () => trimCoverUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Remove the glovebox access cover first", "请先卸下副驾手套箱检修盖板")
                    : WorkshopLocale.Tr("Unplug the teal 4-pin harness first", "请先扳机拔下青色 4 针插头"),
                CanInstallNew = () => !trimCoverUnit.AtPrimarySeat && !blowerPlugLatch.Engaged,
                CanRemoveInstalledNew = () => !resistorRepaired && !blowerPlugLatch.Engaged,
                OldPartRemoved = RefreshAssemblyState,
                NewPartInstalled = () => { EvaluateBlowerCompletion(); RefreshAssemblyState(); }
            });
        }

        WorkshopGrab BuildResistorGrab(string title, Transform home, bool worn)
        {
            var root = cartRepo.Own(home, title, Vector3.zero);
            var fbx = OverhaulPartLibrary.Spawn("BlowerResistorModule", root, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            if (fbx && worn)
            {
                foreach (var r in fbx.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.Contains("CoolingFin") || r.name.Contains("Heatsink"))
                        r.sharedMaterial = OverhaulPartLibrary.OxidizedBurnMat;
            }
            else if (!fbx)
            {
                var box = Box(root, "Resistor body", Vector3.zero, new Vector3(.092f, .052f, .042f), Color.gray);
                box.GetComponent<Collider>().enabled = false;
                box.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.OxidizedBurnMat : WorkshopToolModels.BrushedAlloy;
            }
            return MakeGrabbable(root, new Vector3(.125f, .082f, .085f), rayDistance: 1.85f);
        }

        void EvaluateBlowerCompletion()
        {
            if (!resistorRepaired && resistorUnit != null && resistorUnit.NewInstalled &&
                blowerPlugLatch.Engaged && trimCoverUnit.AtPrimarySeat && FastenerHost.AllTight(trimBolts))
            {
                resistorRepaired = true;
                WorkshopAtmosphere.CelebrateStep(trimCoverUnit.PrimarySeat.position);
            }
        }

        void BuildBatteryAssembly()
        {
            var battOrig = car.Part("Battery");
            Vector3 battCenterLocal = car.Frame.InverseTransformPoint(battOrig.GetComponent<Renderer>().bounds.center);
            var batterySeat = cartRepo.Own(car.Frame, "Battery tray seat", battCenterLocal);
            car.Visible("Battery", false);
            car.Visible("BatteryClamps", true);
            car.Visible("BatteryClampsLoose", false);
            if (car.HasPart("BatteryRetainer")) car.Visible("BatteryRetainer", true);

            // Both battery nuts placed right on TOP of the battery (RED + positive & BLACK - negative posts) — zero hidden trench bolts!
            var posCap = Box(car.Frame, "Battery positive red collar", new Vector3(.429f, .782f, 1.545f), new Vector3(.044f, .016f, .044f), new Color32(218, 48, 42, 255));
            posCap.GetComponent<Collider>().enabled = false;
            cartRepo.RegisterOwned(posCap);
            var negCap = Box(car.Frame, "Battery negative black collar", new Vector3(.429f, .782f, 1.405f), new Vector3(.044f, .016f, .044f), new Color32(36, 42, 48, 255));
            negCap.GetComponent<Collider>().enabled = false;
            cartRepo.RegisterOwned(negCap);

            retainerBolt = fasteners.AddHexBolt(car.Frame, "Positive (+) terminal nut", new Vector3(.429f, .794f, 1.545f),
                Quaternion.identity, startTight: true, onChanged: OnBatteryBoltChanged, customHeadMesh: boltHexMesh);
            clampBolt = fasteners.AddHexBolt(car.Frame, "Negative (-) terminal nut", new Vector3(.429f, .794f, 1.405f),
                Quaternion.identity, startTight: true, onChanged: OnBatteryBoltChanged, customHeadMesh: boltHexMesh);

            retainerBolt.AllowsTurn = loosen => !batterySecured && bodyAccess.HoodOpen && (loosen ? !batteryUnit.OldExtracted : batteryUnit.NewInstalled);
            clampBolt.AllowsTurn = loosen => !batterySecured && bodyAccess.HoodOpen && (loosen ? !batteryUnit.OldExtracted : batteryUnit.NewInstalled);

            // Clear diegetic status badge right above the battery so players never overlook the weak battery complaint!
            batteryStatusTag = Label(car.Frame, "", new Vector3(.429f, .955f, 1.475f), .0155f);
            batteryStatusTag.fontStyle = TMPro.FontStyles.Bold;
            WorkshopLocale.Apply(batteryStatusTag);
            cartRepo.RegisterOwned(batteryStatusTag.gameObject);
            batteryStatusTag.gameObject.SetActive(false);

            // Crisp terminal power-up spark burst when fresh 12V battery is torqued down (stop first before setting duration to prevent Unity Assert!)
            var sparkGo = Node(car.Frame, "Battery terminal sparks", new Vector3(.429f, .81f, 1.545f));
            cartRepo.RegisterOwned(sparkGo);
            terminalSparkFx = sparkGo.AddComponent<ParticleSystem>();
            terminalSparkFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = terminalSparkFx.main;
            sm.playOnAwake = false;
            sm.loop = false;
            sm.duration = .35f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .38f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(.008f, .018f);
            sm.startColor = new Color(1f, .86f, .38f, 1f);
            sm.gravityModifier = .9f;
            var se = terminalSparkFx.emission;
            se.enabled = false;
            var sShape = terminalSparkFx.shape;
            sShape.shapeType = ParticleSystemShapeType.Sphere;
            sShape.radius = .02f;
            var sRen = terminalSparkFx.GetComponent<ParticleSystemRenderer>();
            sRen.material = WorkshopToolModels.SafetyOrange;
            terminalSparkFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var (battNewSlot, battUsedSlot) = cartRepo.CreatePairedStockSlots("Battery stock",
                new Vector2(.18f, -.22f), new Vector2(-.18f, -.22f), new Vector2(.22f, .20f), "BATTERY", "蓄电池", .110f);

            var oldBattGrab = BuildBatteryGrab("Weak 12V battery", batterySeat, worn: true);
            var newBattGrab = BuildBatteryGrab("Fresh 12V battery", battNewSlot, worn: false);
            batteryUnit = TrackUnit(new ReplaceablePartUnit(shift, batterySeat, oldBattGrab, newBattGrab, battNewSlot, battUsedSlot, snapRadius: .28f)
            {
                ExtractRadius = .15f,
                CanExtractOld = () => bodyAccess.HoodOpen && clampBolt.IsLoose && retainerBolt.IsLoose,
                OldLockedReason = () => WorkshopLocale.Tr("Unbolt both RED(+) and BLACK(-) top terminal nuts with ratchet first", "先用棘轮松开电瓶顶面红(+)、黑(-)两颗极柱螺母"),
                CanInstallNew = () => bodyAccess.HoodOpen && clampBolt.IsLoose && retainerBolt.IsLoose,
                CanRemoveInstalledNew = () => !batterySecured && clampBolt.IsLoose && retainerBolt.IsLoose,
                OldPartRemoved = RefreshAssemblyState,
                NewPartInstalled = RefreshAssemblyState
            });
        }

        WorkshopGrab BuildBatteryGrab(string title, Transform home, bool worn)
        {
            var battSource = car.Part("Battery");
            var root = cartRepo.Own(car.Frame, title, Vector3.zero);
            root.SetPositionAndRotation(battSource.position, car.Frame.rotation);
            var copy = car.CopyVisual("Battery", root);
            if (copy)
            {
                copy.transform.localPosition -= root.InverseTransformPoint(copy.bounds.center);
                if (worn)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", new Color(.56f, .50f, .44f, 1f));
                    copy.SetPropertyBlock(mpb);
                }
            }
            var badge = Box(root, worn ? "Corroded badge" : "Fresh charge badge", new Vector3(0, .108f, 0), new Vector3(.12f, .006f, .042f),
                worn ? new Color32(163, 70, 51, 255) : new Color32(110, 202, 135, 255));
            badge.GetComponent<Collider>().enabled = false;
            var grab = MakeGrabbable(root, new Vector3(.25f, .21f, .22f), rayDistance: 1.80f);
            grab.Dock(home, Vector3.zero, Quaternion.identity);
            return grab;
        }

        void OnBatteryBoltChanged()
        {
            bool clamped = clampBolt.IsTight;
            bool retained = retainerBolt.IsTight;
            car.Visible("BatteryClamps", clamped);
            car.Visible("BatteryClampsLoose", !clamped);
            if (car.HasPart("BatteryRetainer")) car.Visible("BatteryRetainer", retained);
            if (!batterySecured && batteryUnit != null && batteryUnit.NewInstalled && clamped && retained)
            {
                batterySecured = true;
                if (terminalSparkFx) terminalSparkFx.Emit(22);
                WorkshopAtmosphere.CelebrateStep(batteryUnit.TargetSeat.position);
                shift.Inform(WorkshopLocale.Tr(
                    "★ 12V AGM Battery connected (12.8V)! Starter circuit & cabin power fully restored!",
                    "★ 12V 新蓄电池已通电锁紧（12.8V）！全车电源与起动电路已恢复强劲！"));
            }
            RefreshAssemblyState();
        }

        void BuildValveCoverAssembly()
        {
            var coverOrig = car.Part("ValveCover");
            Vector3 coverCenterLocal = car.Frame.InverseTransformPoint(coverOrig.GetComponent<Renderer>().bounds.center);
            var coverSeat = cartRepo.Own(car.Frame, "Valve cover seat", coverCenterLocal);
            var gasketSeat = cartRepo.Own(car.Frame, "Cylinder head gasket seat", new Vector3(0f, .768f, 1.415f));
            car.Visible("ValveCover", false);

            Vector3[] boltPositions =
            {
                new Vector3(.194f, .825f, 1.669f),
                new Vector3(-.194f, .825f, 1.669f),
                new Vector3(.194f, .825f, 1.161f),
                new Vector3(-.194f, .825f, 1.161f),
            };
            string[] staticBolts = { "ValveBolt1", "ValveBolt2", "ValveBolt3", "ValveBolt4" };
            for (int i = 0; i < 4; i++)
            {
                if (car.HasPart(staticBolts[i])) car.Visible(staticBolts[i], false);
                valveBolts[i] = fasteners.AddHexBolt(car.Frame, "Valve cover bolt " + (i + 1), boltPositions[i],
                    Quaternion.identity, startTight: true, onChanged: OnValveBoltChanged, customHeadMesh: boltHexMesh);
                valveBolts[i].AllowsTurn = loosen => !coverSecured && bodyAccess.HoodOpen &&
                    (loosen ? !valveCoverUnit.OldExtracted : valveCoverUnit.NewInstalled);
            }

            var gasketSlot = cartRepo.CreateDeckSlot("New gasket slot", new Vector2(-.18f, .44f), new Vector2(.20f, .16f),
                CartSlotKind.NewStock, "GASKET", "新密封垫", .018f);
            var (covNewSlot, covUsedSlot) = cartRepo.CreatePairedStockSlots("Valve cover stock",
                new Vector2(.18f, .13f), new Vector2(-.18f, .13f), new Vector2(.22f, .26f), "COVER", "气门室盖", .062f);

            var gasketRoot = cartRepo.Own(gasketSlot, "New rubber valve gasket", Vector3.zero);
            var gFbx = OverhaulPartLibrary.Spawn("ValveCoverGasket", gasketRoot);
            Transform extractedRagVis = null;
            if (gFbx)
            {
                extractedRagVis = OverhaulPartLibrary.FindDeep(gFbx.transform, "OilWipeRagRoot");
                if (extractedRagVis) extractedRagVis.SetParent(null, false);
                gasketRoot.localScale = Vector3.one * .52f;
            }
            else
            {
                var fb = Box(gasketRoot, "Fallback gasket", Vector3.zero, new Vector3(.36f, .012f, .48f), Color.cyan);
                fb.GetComponent<Collider>().enabled = false;
            }
            var gasketGrab = MakeGrabbable(gasketRoot, new Vector3(.38f, .032f, .50f), rayDistance: 1.85f);
            if (gFbx)
            {
                gasketGrab.selectEntered.AddListener(_ => { if (gasketRoot) gasketRoot.localScale = Vector3.one; });
            }

            camshaftWipe = new CamshaftWipeModule(shift, car, cartRepo, coverSeat, extractedRagVis,
                (r, sz) => MakeGrabbable(r, sz, rayDistance: 1.85f))
            {
                WipedClean = RefreshAssemblyState
            };

            gasketUnit = TrackUnit(new ReplaceablePartUnit(shift, gasketSeat, oldGrab: null, newGrab: gasketGrab,
                newCartSlot: gasketSlot, usedCartSlot: null, snapRadius: .26f, ghostScale: 1f)
            {
                AllowRemountingNewBeforeLock = false,
                CanInstallNew = () => bodyAccess.HoodOpen && valveCoverUnit.OldExtracted && camshaftWipe.SurfaceWiped,
                NewLockedReason = () => !valveCoverUnit.OldExtracted
                    ? WorkshopLocale.Tr("Lift off the oily valve cover first", "请先掀开渗油旧气门室盖")
                    : !camshaftWipe.SurfaceWiped
                        ? WorkshopLocale.Tr("Wipe the dark oil sludge off the camshaft head rim first", "请先用擦油布擦净缸盖边缘油泥")
                        : null,
                NewPartInstalled = () =>
                {
                    gasketRoot.localScale = Vector3.one;
                    WorkshopAtmosphere.CelebrateStep(gasketSeat.position);
                    RefreshAssemblyState();
                },
                InstallBlocked = () =>
                {
                    if (!camshaftWipe.SurfaceWiped)
                        shift.ReportAttempt("wipe", WorkshopLocale.Tr("Wipe the dark oil sludge off the camshaft head rim first.", "请先用擦油布擦净缸盖边缘机油油泥再铺密封垫。"));
                }
            });

            var oldCoverGrab = BuildValveCoverGrab("Oily valve cover", coverSeat, oily: true);
            var newCoverGrab = BuildValveCoverGrab("Clean valve cover", covNewSlot, oily: false);
            valveCoverUnit = TrackUnit(new ReplaceablePartUnit(shift, coverSeat, oldCoverGrab, newCoverGrab, covNewSlot, covUsedSlot, snapRadius: .26f)
            {
                ExtractRadius = .16f,
                CanExtractOld = () => bodyAccess.HoodOpen && FastenerHost.AllLoose(valveBolts),
                OldLockedReason = () => WorkshopLocale.Tr("Unbolt all 4 valve cover bolts with the ratchet first", "先用棘轮松开四周 4 颗气门室盖螺栓"),
                CanInstallNew = () => bodyAccess.HoodOpen && gasketUnit.NewInstalled && FastenerHost.AllLoose(valveBolts),
                NewLockedReason = () => !gasketUnit.NewInstalled
                    ? WorkshopLocale.Tr("Wipe the head rim & lay the new rubber gasket first", "请先擦净油泥并铺上新橡胶密封垫")
                    : null,
                CanRemoveInstalledNew = () => !coverSecured && FastenerHost.AllLoose(valveBolts),
                OldPartRemoved = RefreshAssemblyState,
                NewPartInstalled = RefreshAssemblyState,
                InstallBlocked = () =>
                {
                    if (!gasketUnit.NewInstalled)
                        shift.ReportAttempt("gasket", WorkshopLocale.Tr("Lay the new rubber gasket onto the head rim first.", "请先铺上新的橡胶密封垫再装气门室盖。"));
                }
            });
        }

        WorkshopGrab BuildValveCoverGrab(string title, Transform home, bool oily)
        {
            var coverSource = car.Part("ValveCover");
            var root = cartRepo.Own(car.Frame, title, Vector3.zero);
            root.SetPositionAndRotation(coverSource.position, car.Frame.rotation);
            var copy = car.CopyVisual("ValveCover", root);
            if (copy)
            {
                copy.transform.localPosition -= root.InverseTransformPoint(copy.bounds.center);
                if (oily)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", new Color(.52f, .44f, .36f, 1f));
                    copy.SetPropertyBlock(mpb);
                }
            }
            var grab = MakeGrabbable(root, new Vector3(.30f, .12f, .42f), rayDistance: 1.80f);
            grab.Dock(home, Vector3.zero, Quaternion.identity);
            return grab;
        }

        void OnValveBoltChanged()
        {
            if (!coverSecured && valveCoverUnit != null && valveCoverUnit.NewInstalled && FastenerHost.AllTight(valveBolts))
            {
                coverSecured = true;
                WorkshopAtmosphere.CelebrateStep(valveCoverUnit.TargetSeat.position);
            }
            RefreshAssemblyState();
        }

        protected override void Update()
        {
            if (!shift || shift.ActiveJob != this) return;
            if (shift.Paused || shift.PanelOpen)
            {
                cabinDiag?.MuteAudio();
                if (shift.Paused) return;
            }
            base.Update();
        }

        protected override void OnTicketUpdate(float dt)
        {
            if (shift.PanelOpen) return;
            if (gasketUnit != null && !gasketUnit.NewInstalled && gasketUnit.NewGrab && !gasketUnit.NewGrab.Held &&
                gasketUnit.NewGrab.transform.parent == gasketUnit.NewCartSlot &&
                gasketUnit.NewGrab.transform.localScale.x > .6f)
            {
                gasketUnit.NewGrab.transform.localScale = Vector3.one * .52f;
            }
            camshaftWipe?.Tick(bodyAccess.HoodOpen && !IsSeated && valveCoverUnit.OldExtracted);
            cabinDiag?.Tick(dt, bodyAccess.SeatedDriver);
            UpdateBatteryStatusTag();
        }

        void UpdateBatteryStatusTag()
        {
            if (!batteryStatusTag || batteryUnit == null) return;
            bool show = bodyAccess && bodyAccess.HoodOpen && !IsSeated;
            if (batteryStatusTag.gameObject.activeSelf != show)
                batteryStatusTag.gameObject.SetActive(show);
            if (!show || !shift || !shift.Player || !shift.Player.Head) return;

            Vector3 away = batteryStatusTag.transform.position - shift.Player.Head.position;
            if (away.sqrMagnitude > .001f)
                batteryStatusTag.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);

            string msg;
            Color col;
            if (batterySecured)
            {
                col = new Color32(110, 232, 148, 255);
                msg = WorkshopLocale.Tr("✓ 12.8V AGM Battery Active", "✓ 12.8V 新蓄电池已通电");
            }
            else if (!batteryUnit.OldExtracted)
            {
                col = new Color32(255, 184, 68, 255);
                msg = (clampBolt.IsLoose && retainerBolt.IsLoose)
                    ? WorkshopLocale.Tr("▲ Lift Out Dead 12V Battery", "▲ 拔出亏电旧电瓶 → 换新电瓶")
                    : WorkshopLocale.Tr("▲ Dead Battery (9.4V) · Unbolt RED(+) & BLACK(-) Nuts", "▲ 亏电蓄电池 · 松开顶面红/黑 2 颗螺母");
            }
            else if (!batteryUnit.NewInstalled)
            {
                col = new Color32(78, 226, 218, 255);
                msg = batteryUnit.StockDispensed
                    ? WorkshopLocale.Tr("▼ Seat Fresh 12V Battery Here", "▼ 将小推车新 12V 电瓶放入此处")
                    : WorkshopLocale.Tr("▲ Order '12V AGM Battery' at Bay Kiosk", "▲ 到车旁备件终端申领「12V蓄电池」");
            }
            else
            {
                col = new Color32(78, 226, 218, 255);
                msg = WorkshopLocale.Tr("▼ Tighten RED(+) & BLACK(-) Top Nuts", "▼ 拧紧顶面红/黑 2 颗极柱螺母通电");
            }
            WorkshopLocale.Apply(batteryStatusTag);
            if (batteryStatusTag.text != msg) batteryStatusTag.text = msg;
            batteryStatusTag.color = col;
        }

        void RefreshAssemblyState()
        {
            if (!car) return;
            if (blowerPlugLatch != null && trimCoverUnit != null)
                blowerPlugLatch.Root.SetActive(!trimCoverUnit.AtPrimarySeat);
            if (resistorUnit != null && trimCoverUnit != null)
            {
                bool bayClosed = trimCoverUnit.AtPrimarySeat;
                if (resistorUnit.OldGrab && !resistorUnit.OldExtracted && !resistorUnit.OldGrab.Held)
                    resistorUnit.OldGrab.gameObject.SetActive(!bayClosed);
                if (resistorUnit.NewGrab && resistorUnit.NewInstalled && !resistorUnit.NewGrab.Held)
                    resistorUnit.NewGrab.gameObject.SetActive(!bayClosed);
            }
            if (gloveboxServiceLight && trimCoverUnit != null)
                gloveboxServiceLight.enabled = !trimCoverUnit.AtPrimarySeat;

            bool trimBoltsActive = !resistorRepaired && (bodyAccess.PassengerDoorOpen || bodyAccess.SeatedPassenger) &&
                trimCoverUnit != null && trimCoverUnit.AtPrimarySeat;
            StyleFastenerGroup(trimBolts, trimBoltsActive, trimCoverUnit != null && trimCoverUnit.AtPrimarySeat && !resistorUnit.NewInstalled);
            bool battBoltsActive = !batterySecured && bodyAccess.HoodOpen && batteryUnit != null &&
                (!batteryUnit.OldExtracted || batteryUnit.NewInstalled);
            if (retainerBolt != null && batteryUnit != null)
            {
                retainerBolt.Enabled = battBoltsActive;
                retainerBolt.SuggestedLoosen = !batteryUnit.OldExtracted;
                retainerBolt.Head.GetComponent<Renderer>().sharedMaterial = retainerBolt.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (clampBolt != null && batteryUnit != null)
            {
                clampBolt.Enabled = battBoltsActive;
                clampBolt.SuggestedLoosen = !batteryUnit.OldExtracted;
                clampBolt.Head.GetComponent<Renderer>().sharedMaterial = clampBolt.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            bool valveBoltsActive = !coverSecured && bodyAccess.HoodOpen && valveCoverUnit != null &&
                (!valveCoverUnit.OldExtracted || valveCoverUnit.NewInstalled);
            StyleFastenerGroup(valveBolts, valveBoltsActive, valveCoverUnit != null && !valveCoverUnit.OldExtracted);

            cabinDiag?.RefreshVisuals();
            partsKiosk?.RefreshUI();
            diagTablet?.RefreshScreenText();
            if (DiagnosedInCabin) MarkFaultDiscovered("blower");
            shift.SetVerified(ReadyForMasterRank);
            shift.SetInstruction(NextGoalSummary(), WorkshopLocale.Tr(
                "No fixed order: test in the driver cabin, scan with the Cart Tablet, or open the hood/passenger trim directly. Engine cranks as soon as the 12V battery is replaced!",
                "无顺序限制：可入座通电试车、用随车平板扫描，或直接开盖拆修；换好 12V 蓄电池即可随时点火启动发动机！"),
                BuildEvidence());
        }

        static void StyleFastenerGroup(IReadOnlyList<SocketFastener> group, bool enabled, bool suggestLoosen)
        {
            if (group == null) return;
            for (int i = 0; i < group.Count; i++)
            {
                var b = group[i];
                if (b == null) continue;
                b.Enabled = enabled;
                b.SuggestedLoosen = suggestLoosen;
                b.Head.GetComponent<Renderer>().sharedMaterial = b.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
        }

        string BuildEvidence()
        {
            var list = new List<string>();
            if (DiagnosedInCabin) list.Add(WorkshopLocale.Tr("Cabin check: speed 2 dead, battery & oil warnings", "座舱自检：2 档断风、电瓶与油压告警"));
            if (resistorRepaired) list.Add(WorkshopLocale.Tr("Under-dash trim opened & blower module replaced", "卸下副驾护板更换鼓风机模块"));
            if (batterySecured) list.Add(WorkshopLocale.Tr("Battery & hold-down serviced", "蓄电池与压条卡箍已换新"));
            if (coverSecured) list.Add(WorkshopLocale.Tr("Camshaft head wiped, gasket & valve cover torqued", "凸轮轴缸盖擦净换垫紧固"));
            if (Verified) list.Add(WorkshopLocale.Tr("Engine started · 1/2/3 HVAC verified", "点火怠速正常 · 空调三档通过"));
            return list.Count == 0 ? WorkshopLocale.Tr("Cabin inspection pending.", "待射线入座通电自检。") : string.Join(" · ", list);
        }

        public override bool CanHandOverSafely(out string safetyBlockReason)
        {
            if (!HasAnyActivity)
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Inspect or service the vehicle before handing it over.",
                    "请先对车辆进行通电点检、平板扫描或维修操作后再交车。");
                return false;
            }
            if (IsSeated)
            {
                safetyBlockReason = WorkshopLocale.Tr("Pull stick back to step out of the cabin before handover.", "请先向后拉摇杆下车后再办理交车。");
                return false;
            }
            if (trimCoverUnit != null && (!trimCoverUnit.AtPrimarySeat || !FastenerHost.AllTight(trimBolts) || !blowerPlugLatch.Engaged))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Reconnect the blower harness, refit the passenger under-dash trim, and tighten both screws first.",
                    "副驾下护板尚未复原：请插好线束、扣回护板并拧紧 2 颗螺丝后再交车。");
                return false;
            }
            if (batteryUnit != null && ((batteryUnit.OldExtracted && !batteryUnit.NewInstalled) || !clampBolt.IsTight || !retainerBolt.IsTight))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Seat the 12V battery and tighten both hold-down and terminal bolts before handover.",
                    "蓄电池尚未锁紧：请装好电瓶并拧紧压条与极柱螺栓后再交车。");
                return false;
            }
            if (valveCoverUnit != null && ((valveCoverUnit.OldExtracted && !valveCoverUnit.NewInstalled) || !FastenerHost.AllTight(valveBolts)))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Refit the valve cover and tighten all 4 cylinder head bolts before handover.",
                    "气门室盖尚未锁紧：请装回盖板并拧紧四周 4 颗螺栓后再交车。");
                return false;
            }
            if (bodyAccess && bodyAccess.HoodOpen)
            {
                safetyBlockReason = WorkshopLocale.Tr("Close the front hood before handing over the car.", "交车前请先合上引擎盖。");
                return false;
            }
            safetyBlockReason = null;
            return true;
        }

        public override ShiftGrade EvaluateHandoverGrade(out int wastedPartsCost, out string detailedReport)
        {
            wastedPartsCost = partsKiosk != null ? partsKiosk.WastedPartsCost : 0;
            int wastedCount = partsKiosk != null ? partsKiosk.WastedPartsCount : 0;

            var missed = new List<string>();
            if (!batterySecured) missed.Add(WorkshopLocale.Tr("Weak 12V battery", "亏电蓄电池未换"));
            if (!resistorRepaired) missed.Add(WorkshopLocale.Tr("Dead speed-2 HVAC resistor", "空调 2 档调速模块未换"));

            if (missed.Count > 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "Unresolved complaints: " + string.Join(", ", missed) + ".",
                    "未排除车主主诉：" + string.Join("、", missed) + "。");
                return ShiftGrade.C;
            }

            if (coverSecured && wastedCount == 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "✓ Weak crank & speed-2 AC resolved + Hidden weeping valve cover gasket discovered & sealed!",
                    "✓ 打火无力与空调 2 档断风全部修妥 + 主动排查并根治气门室盖渗机油隐患！");
                return ShiftGrade.S;
            }

            if (coverSecured)
            {
                detailedReport = WorkshopLocale.Tr(
                    $"✓ All faults & hidden oil leak fixed, but {wastedCount} unused Kiosk part(s) were not returned.",
                    $"✓ 主诉与气门室渗油均已修妥，但有 {wastedCount} 件未用备件未退回终端（已扣损耗）。");
                return ShiftGrade.A;
            }

            detailedReport = WorkshopLocale.Tr(
                "✓ Reported electrical complaints resolved. Missed hidden hazard: Weeping valve cover oil gasket (OIL lamp).",
                "✓ 2 项车主电路主诉已修妥。遗漏隐藏隐患：气门室盖密封垫渗机油（仪表 OIL 红灯告警，重修可冲 S 级）。");
            return ShiftGrade.A;
        }

        public string NextGoalSummary()
        {
            int pDone = (resistorRepaired ? 1 : 0) + (batterySecured ? 1 : 0);
            int wasted = partsKiosk != null ? partsKiosk.WastedPartsCount : 0;

            if (PrimaryComplaintsFixed && HiddenHazardFixed)
            {
                if (IsSeated)
                    return WorkshopLocale.Tr("★ All faults fixed! Pull stick back to exit cabin & HAND OVER", "★ 全车故障已修妥！摇杆后拉下车即可 S 级交车");
                if (bodyAccess && bodyAccess.HoodOpen)
                    return WorkshopLocale.Tr("★ All faults fixed! Close front hood to unlock RANK S Handover", "★ 全车故障已修妥！合上引擎盖即可 S 级交车");
                if (wasted > 0)
                    return WorkshopLocale.Tr("★ All faults fixed! Return unused Kiosk parts for clean RANK S", "★ 故障全修妥！请到备件终端退回未用备件拿满 S 级");
                return WorkshopLocale.Tr("★ RANK S READY — Electricals + oil seal fixed! Press HAND OVER", "★ S 级王牌就绪 — 电路主诉与渗油隐患全修妥！点击「交车」");
            }

            if (PrimaryComplaintsFixed)
            {
                if (IsSeated)
                    return WorkshopLocale.Tr("✓ Complaints 2/2 fixed! Exit cabin to check [?] OIL warning or HAND OVER", "✓ 主诉 2/2 已修妥！下车可查 OIL 红灯渗油隐患，或直接交车");
                if (bodyAccess && bodyAccess.HoodOpen && !coverSecured)
                    return WorkshopLocale.Tr("✓ Complaints 2/2 fixed! Fix weeping valve cover for Rank S or close hood for Rank A",
                        "✓ 主诉 2/2 已修妥！继续修气门室盖冲 S 级，或合上机盖拿 A 级交车");
                return WorkshopLocale.Tr("✓ Rank A Ready (2/2) · Check [?] OIL telltale/valve cover for Rank S or HAND OVER",
                    "✓ 已达 A 级 (2/2) · 排查 [?] 气门室渗油冲 S 级，或直接「交车」");
            }

            string hiddenTag = coverSecured
                ? WorkshopLocale.Tr("Hidden: ✓", "隐患: ✓已修")
                : IsFaultDiscovered("oil_leak")
                    ? WorkshopLocale.Tr("Hidden: Oil Weep!", "隐患: 缸盖渗油")
                    : WorkshopLocale.Tr("Hidden: [?]", "隐患: [待查]");
            return WorkshopLocale.Tr(
                $"Complaints: {pDone}/2  ·  {hiddenTag}  ·  Check Cabin / Scan Tablet / Order at Kiosk",
                $"主诉排障: {pDone}/2  ·  {hiddenTag}  ·  入座试车/平板扫描 · 车旁终端领料");
        }

        protected override (Transform anchor, string warningText) GetUnresolvedComplaintBeacon()
        {
            if (PrimaryComplaintsFixed || !HasAnyActivity || IsSeated) return (null, null);
            int doneCount = (resistorRepaired ? 1 : 0) + (batterySecured ? 1 : 0) + (coverSecured ? 1 : 0);
            if (doneCount == 0 && !shift.PanelOpen) return (null, null);
            if (!batterySecured && batteryUnit != null)
                return (batteryUnit.TargetSeat, WorkshopLocale.Tr("⚠ Unfinished: Swap Weak 12V Battery!", "⚠ 主诉未修：更换亏电 12V 蓄电池！"));
            if (!resistorRepaired && trimCoverUnit != null)
                return (trimCoverUnit.PrimarySeat, WorkshopLocale.Tr("⚠ Unfinished: Passenger Glovebox Blower!", "⚠ 主诉未修：副驾手套箱鼓风模块！"));
            return (null, null);
        }

        public override Transform InspectTarget
        {
            get
            {
                if (!car) return null;
                if (!DiagnosedInCabin) return cabinDiag?.KeyPivot ? cabinDiag.KeyPivot : car.Part("CabinDashboard");
                if (!resistorRepaired) return resistorUnit?.TargetSeat ? resistorUnit.TargetSeat : car.Part("DoorFR_OuterHandle");
                if (!batterySecured) return batteryUnit?.TargetSeat ? batteryUnit.TargetSeat : car.Part("Battery");
                if (!coverSecured) return valveCoverUnit?.TargetSeat ? valveCoverUnit.TargetSeat : car.Part("ValveCover");
                return cabinDiag?.KeyPivot ? cabinDiag.KeyPivot : car.Part("CabinDashboard");
            }
        }

        public override Transform HintAnchor
        {
            get
            {
                if (!car || !bodyAccess || cabinDiag == null) return null;
                if (!DiagnosedInCabin)
                {
                    if (!bodyAccess.SeatedDriver) return bodyAccess.DriverDoorOpen ? bodyAccess.DriverSeatCue : bodyAccess.DriverHandle;
                    return cabinDiag.KeyPos == CabinKeyState.Off ? cabinDiag.KeyPivot : cabinDiag.HvacDialPivot;
                }
                if (!resistorRepaired)
                {
                    if (bodyAccess.SeatedDriver) return bodyAccess.ExitCue;
                    if (!bodyAccess.PassengerDoorOpen && !bodyAccess.SeatedPassenger) return bodyAccess.PassengerHandle;
                    if (trimCoverUnit.AtPrimarySeat && !resistorUnit.NewInstalled)
                    {
                        var looseBolt = FastenerHost.FirstIncomplete(trimBolts, wantLoose: true);
                        return looseBolt != null ? looseBolt.Socket : trimCoverUnit.Grab.transform;
                    }
                    if (!resistorUnit.OldExtracted)
                        return blowerPlugLatch.Engaged ? blowerPlugLatch.Root.transform : resistorUnit.OldGrab.transform;
                    if (!resistorUnit.StockDispensed)
                        return partsKiosk != null ? partsKiosk.HintTarget : null;
                    if (!resistorUnit.NewInstalled)
                        return resistorUnit.NewGrab.Held ? resistorUnit.TargetSeat : resistorUnit.NewGrab.transform;
                    if (!blowerPlugLatch.Engaged) return blowerPlugLatch.Root.transform;
                    if (!trimCoverUnit.AtPrimarySeat)
                        return trimCoverUnit.Grab.Held ? trimCoverUnit.PrimarySeat : trimCoverUnit.Grab.transform;
                    return FastenerHost.FirstIncomplete(trimBolts, wantLoose: false)?.Socket;
                }
                if (!batterySecured || !coverSecured)
                {
                    if (IsSeated) return bodyAccess.ExitCue;
                    if (!bodyAccess.HoodOpen) return bodyAccess.HoodHandle;
                    if (!batterySecured)
                    {
                        if (!batteryUnit.OldExtracted)
                        {
                            if (!retainerBolt.IsLoose) return retainerBolt.Socket;
                            if (!clampBolt.IsLoose) return clampBolt.Socket;
                            return batteryUnit.OldGrab.transform;
                        }
                        if (!batteryUnit.NewInstalled)
                        {
                            if (!batteryUnit.StockDispensed) return partsKiosk != null ? partsKiosk.HintTarget : null;
                            return batteryUnit.NewGrab.Held ? batteryUnit.TargetSeat : batteryUnit.NewGrab.transform;
                        }
                        return !clampBolt.IsTight ? clampBolt.Socket : retainerBolt.Socket;
                    }
                    if (!valveCoverUnit.OldExtracted)
                    {
                        var lb = FastenerHost.FirstIncomplete(valveBolts, wantLoose: true);
                        return lb != null ? lb.Socket : valveCoverUnit.OldGrab.transform;
                    }
                    if (!camshaftWipe.SurfaceWiped)
                        return camshaftWipe.RagGrab.Held ? valveCoverUnit.TargetSeat : camshaftWipe.RagGrab.transform;
                    if (!gasketUnit.StockDispensed || !valveCoverUnit.StockDispensed)
                        return partsKiosk != null ? partsKiosk.HintTarget : null;
                    if (!gasketUnit.NewInstalled)
                        return gasketUnit.NewGrab.Held ? gasketUnit.TargetSeat : gasketUnit.NewGrab.transform;
                    if (!valveCoverUnit.NewInstalled)
                        return valveCoverUnit.NewGrab.Held ? valveCoverUnit.TargetSeat : valveCoverUnit.NewGrab.transform;
                    return FastenerHost.FirstIncomplete(valveBolts, wantLoose: false)?.Socket;
                }
                if (bodyAccess.HoodOpen) return bodyAccess.HoodHandle;
                return IsSeated ? bodyAccess.ExitCue : null;
            }
        }

        protected override string DescribeHintTarget(Transform target)
        {
            if (!target || !bodyAccess) return "";
            if (partsKiosk != null && target == partsKiosk.HintTarget)
                return WorkshopLocale.Tr("Order replacement part at Bay Kiosk", "在车旁备件终端申领对应新备件");
            if (target == bodyAccess.DriverHandle) return WorkshopLocale.Tr("Open driver door", "拉开主驾车门");
            if (target == bodyAccess.PassengerHandle) return WorkshopLocale.Tr("Open passenger door", "拉开副驾车门");
            if (target == bodyAccess.HoodHandle) return WorkshopLocale.Tr("Open hood", "抬起引擎盖");
            if (target == bodyAccess.DriverSeatCue) return WorkshopLocale.Tr("Point ray at seat & pull Trigger", "射线指主驾座扣扳机入座");
            if (target == bodyAccess.ExitCue) return WorkshopLocale.Tr("Pull stick back or ray-click door to exit", "摇杆后拉或点内门把手下车");
            if (cabinDiag != null && target == cabinDiag.KeyPivot)
                return cabinDiag.KeyPos == CabinKeyState.Off
                    ? WorkshopLocale.Tr("Turn key ON", "拧钥匙通电")
                    : WorkshopLocale.Tr("Start engine", "拧钥匙点火");
            if (cabinDiag != null && target == cabinDiag.HvacDialPivot)
                return !DiagnosedInCabin
                    ? WorkshopLocale.Tr("Test fan speed 2", "试拧空调 2 档")
                    : WorkshopLocale.Tr("Verify speeds 1/2/3", "复测空调 1/2/3 档");
            if (trimCoverUnit != null && (target == trimCoverUnit.Grab.transform || target == trimCoverUnit.PrimarySeat))
                return trimCoverUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Pull off under-dash trim panel", "取下副驾下护板")
                    : WorkshopLocale.Tr("Refit under-dash trim panel", "扣回副驾下护板");
            if (blowerPlugLatch != null && target == blowerPlugLatch.Root.transform)
                return blowerPlugLatch.Engaged
                    ? WorkshopLocale.Tr("Unplug 4-pin harness", "拔下鼓风机线束插头")
                    : WorkshopLocale.Tr("Reconnect 4-pin harness", "插回鼓风机线束插头");
            if (resistorUnit != null && target == resistorUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Pull out burnt resistor", "拔出深藏烧蚀调速模块");
            if (resistorUnit != null && (target == resistorUnit.NewGrab.transform || target == resistorUnit.TargetSeat))
                return resistorUnit.NewGrab.Held
                    ? WorkshopLocale.Tr("Seat into green guide", "对准绿虚影装入调速模块")
                    : WorkshopLocale.Tr("Take new blower module", "拿起新调速模块");
            if (batteryUnit != null && target == batteryUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Lift out weak battery", "提出亏电旧电瓶");
            if (batteryUnit != null && (target == batteryUnit.NewGrab.transform || target == batteryUnit.TargetSeat))
                return batteryUnit.NewGrab.Held
                    ? WorkshopLocale.Tr("Seat new battery", "对准绿虚影装入新电瓶")
                    : WorkshopLocale.Tr("Take fresh 12V battery", "拿起全新蓄电池");
            if (valveCoverUnit != null && target == valveCoverUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Lift off oily valve cover", "掀开渗油气门室盖");
            if (camshaftWipe != null && target == camshaftWipe.RagGrab.transform)
                return WorkshopLocale.Tr("Take oil wipe cloth", "拿起超细纤维擦油布");
            if (gasketUnit != null && (target == gasketUnit.NewGrab.transform || target == gasketUnit.TargetSeat))
                return gasketUnit.NewGrab.Held
                    ? WorkshopLocale.Tr("Lay gasket onto head deck", "对准绿虚影铺上新密封垫")
                    : WorkshopLocale.Tr("Take rubber gasket", "拿起新橡胶密封垫");
            if (valveCoverUnit != null && target == valveCoverUnit.NewGrab.transform)
                return WorkshopLocale.Tr("Take clean valve cover", "拿起新气门室盖");
            if (valveCoverUnit != null && target == valveCoverUnit.TargetSeat)
                return !camshaftWipe.SurfaceWiped
                    ? WorkshopLocale.Tr("Wipe oil sludge off head rim", "擦净凸轮轴缸盖边缘油泥")
                    : WorkshopLocale.Tr("Seat clean valve cover", "对准绿虚影盖回气门室盖");
            return WorkshopLocale.Tr("Operate bolt with belt ratchet", "用腰带棘轮拧动螺栓");
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed -= RefreshAssemblyState;
            if (bodyAccess) bodyAccess.Changed -= OnBodyAccessChanged;
            cabinDiag?.Dispose();
            if (boltHexMesh) Destroy(boltHexMesh);
            if (car)
            {
                car.Visible("Battery", true);
                car.Visible("BatteryClamps", true);
                car.Visible("BatteryClampsLoose", false);
                if (car.HasPart("BatteryRetainer")) car.Visible("BatteryRetainer", true);
                car.Visible("ValveCover", true);
                foreach (var n in new[] { "ValveBolt1", "ValveBolt2", "ValveBolt3", "ValveBolt4" })
                    if (car.HasPart(n)) car.Visible(n, true);
            }
            base.OnDisable();
        }
    }
}
