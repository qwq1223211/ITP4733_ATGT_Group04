using System.Collections.Generic;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Ticket #3 (V2 Modular Architecture): Ashford64 Commercial Lift, 2-Bolt Brake Caliper, Tyre Cradle & Trunk Tail-Lamp Overhaul.
    /// Declaratively composed atop WorkshopTicketJob + HydraulicLiftController + TyreCradleServiceModule +
    /// RemovableCoverUnit + LatchConnectorNode + ReplaceablePartUnit + FastenerHost.
    /// </summary>
    public sealed class WheelJob : WorkshopTicketJob
    {
        HydraulicLiftController lift;
        TyreCradleServiceModule tyreService;
        Mesh lugHexMesh;

        // Task 1 & 3: Rear-right wheel & 4 lug nuts
        Transform axle;
        readonly SocketFastener[] lugs = new SocketFastener[4];
        RemovableCoverUnit wheelUnit;
        bool refittingWheel;

        // Task 2: 2-Bolt floating brake caliper & ceramic pad
        Transform caliperHinge;
        Quaternion caliperBaseLocalRot = Quaternion.identity;
        Vector3 caliperSwingAxis = Vector3.right;
        float caliperOpenSign = -1f;
        readonly SocketFastener[] caliperBolts = new SocketFastener[2];
        LatchConnectorNode caliperSwingLatch;
        ReplaceablePartUnit brakePadUnit;
        bool brakesSecured, celebratedBrakes;

        // Task 4: Hinged BootMoving trunk felt access cover & right tail-lamp socket
        SocketFastener trunkCoverBolt;
        RemovableCoverUnit trunkCoverUnit;
        LatchConnectorNode tailPlugLatch;
        ReplaceablePartUnit tailBulbUnit;
        Renderer leftTailLensGlow, rightTailLensGlow;
        Light leftTailSpot, rightTailSpot;
        bool tailLampRepaired;

        bool verified;

        public HydraulicLiftController Lift => lift;
        public TyreCradleServiceModule TyreService => tyreService;
        public Transform Axle => axle;
        public RemovableCoverUnit WheelUnit => wheelUnit;
        public bool LiftRaised => lift != null && lift.AtWorkHeight;
        public bool BrakesDone => brakesSecured;
        public bool TyreDone => tyreService != null && tyreService.Pressure.Passed;
        public bool TailLampDone => tailLampRepaired;
        public bool Verified => verified;
        public bool PrimaryComplaintsFixed => brakesSecured && TyreDone;
        public bool HiddenHazardFixed => tailLampRepaired;
        public bool HasAnyActivity =>
            (lift != null && !lift.AtFloor) ||
            (diagTablet != null && diagTablet.ScannedZoneCount > 0) ||
            DiscoveredFaultCount > 0 ||
            brakesSecured || TyreDone || tailLampRepaired ||
            (tyreService != null && tyreService.Pressure.WetValve) ||
            (partsKiosk != null && partsKiosk.TotalTabCost > 0);

        public override ServiceStation PrimaryStation => ServiceStation.Wheel;
        public override bool AvoidLiftColumnsOnSummon => true;
        protected override bool AdditionalTravelBlock => lift != null && lift.IsMoving;
        public override bool ReadyForRecommendedHandover => PrimaryComplaintsFixed && CanHandOverSafely(out _);
        public override bool ReadyForMasterRank =>
            PrimaryComplaintsFixed && HiddenHazardFixed &&
            (partsKiosk == null || partsKiosk.WastedPartsCount == 0) &&
            CanHandOverSafely(out _);
        public override string GetGoalSummary() => NextGoalSummary();

        /// <summary>Deterministic audit helpers for BlindPlaytestAudit visual verification.</summary>
        public void RemoveTrunkCoverOntoFloorForAudit()
        {
            trunkCoverBolt?.SetTightImmediate(false);
            trunkCoverUnit?.DockToCartOrPositionImmediate(car.Point(new Vector3(-.05f, .625f, -1.82f)));
            RefreshAssemblyState();
        }

        public void CompleteTailBulbSwapForAudit()
        {
            tailPlugLatch?.SetEngagedImmediate(false);
            tailBulbUnit?.InstallNewImmediate();
            tailPlugLatch?.SetEngagedImmediate(true);
            RefreshAssemblyState();
        }

        public void RaiseLiftAndOpenCaliperForAudit(bool openCaliper)
        {
            lift?.SetHeightImmediate(HydraulicLiftController.StandardWorkHeight);
            for (int i = 0; i < lugs.Length; i++) lugs[i]?.SetTightImmediate(false);
            wheelUnit?.DockToSecondaryImmediate();
            if (openCaliper)
            {
                for (int i = 0; i < caliperBolts.Length; i++) caliperBolts[i]?.SetTightImmediate(false);
                caliperSwingLatch?.SetEngagedImmediate(false, notify: true);
            }
            RefreshAssemblyState();
        }

        public override void Begin(WorkshopShift owner, bool guided)
        {
            InitializeTicketBase(owner, trimVariant: 2, enableHood: false, enableCabinSeats: false,
                enableBoot: true, enableRearDoors: false, parkFlatBayLift: false);

            AddCommercialServiceStripes();
            lugHexMesh = MechanicalHardware.MakeHexHead();

            lift = new HydraulicLiftController(owner, car, RestoreLegacyLiftMasts)
            {
                AllowsCommand = ValidateLiftCommand,
                StateSettled = RefreshAssemblyState
            };

            BuildWheelAndCradleAssembly();
            BuildBrakeCaliperAssembly();
            BuildTrunkTailLampAssembly();
            SetupTerminalsAndCatalog();

            bodyAccess.Changed += OnBodyAccessChanged;
            WorkshopLocale.Changed += RefreshAssemblyState;
            RefreshAssemblyState();
        }

        void OnBodyAccessChanged()
        {
            if (bodyAccess && bodyAccess.BootOpen && !tailLampRepaired)
                MarkFaultDiscovered("taillamp");
            RefreshAssemblyState();
        }

        void SetupTerminalsAndCatalog()
        {
            // Rear-right bay corner facing arrival / wheel cradle / cart / trunk: zero interference with lift columns!
            SetupNonLinearTerminals(new Vector3(2.65f, 0f, -3.18f), new Vector3(1.85f, 0f, -1.85f),
                BuildTabletOverview, RefreshAssemblyState);

            diagTablet.AddZone(new DiagnosticScanZone(
                "rear_hub_assembly",
                "Right-Rear Wheel, Valve & Brake Hub",
                "右后轮胎气门与制动卡钳总成",
                () => axle.position,
                .95f,
                () =>
                {
                    string tLine = TyreDone
                        ? WorkshopLocale.Tr("[OK] Schrader Valve Core: 240 kPa leak-free", "【正常】轮胎气门芯：已换新并充气 240 kPa ✓")
                        : WorkshopLocale.Tr("[FAULT 1] Tyre Valve: Leaking core (130 kPa) -> Place on cradle, swap core & inflate",
                            "【故障1】右后胎亏气：气门芯漏气 → 放上检修架，起子换芯 + 充气枪充至 240 kPa");
                    string pLine = brakesSecured
                        ? WorkshopLocale.Tr("[OK] Ceramic Brake Pad: Torqued & quiet", "【正常】后轮陶瓷刹车片：已换新紧固无异响 ✓")
                        : WorkshopLocale.Tr("[FAULT 2] Brake Caliper: Friction pad worn to 1.2mm -> Unbolt caliper & swap Ceramic Pad",
                            "【故障2】后轮刹车尖叫：摩擦片磨穿 → 拆卡钳导向销更换陶瓷刹车片");
                    return tLine + "\n" + pLine;
                },
                () => { MarkFaultDiscovered("tyre"); MarkFaultDiscovered("brakes"); RefreshAssemblyState(); }));

            diagTablet.AddZone(new DiagnosticScanZone(
                "tail_lamps",
                "Rear Trunk & Tail Lighting",
                "车尾后备箱与尾灯照明",
                () => car.Point(new Vector3(.45f, .76f, -2.10f)),
                .92f,
                () => tailLampRepaired
                    ? WorkshopLocale.Tr("[OK] Right Tail Lamp: Ruby beam restored (Rank S ✓)", "【正常】右后尾灯：红光点亮正常（S级项已修妥 ✓）")
                    : WorkshopLocale.Tr("[ADVISORY] Right Tail Lamp OUT: Corroded socket inside trunk!\n-> Open trunk & swap Bulb Holder for Rank S (+$120)",
                        "【隐藏隐患】右后尾灯熄灭：后备箱右侧内衬后方灯座氧化断路！\n→ 掀开后备箱更换灯座，可获 S 级隐患奖 (+$120)"),
                () => { MarkFaultDiscovered("taillamp"); RefreshAssemblyState(); }));

            partsKiosk.AddUnitItem("brake_pad", "Ceramic Brake Pad", "后轮陶瓷刹车片", 40, brakePadUnit);
            partsKiosk.AddUnitItem("tail_bulb", "Tail Lamp Bulb Holder", "右尾灯插口灯座", 20, tailBulbUnit);
            partsKiosk.AddDecoyItem("decoy_bearing", "Rear Hub Bearing", "后轮毂轴承单元", 55);
            partsKiosk.AddDecoyItem("decoy_dot4", "DOT-4 Brake Fluid", "DOT4 制动液补充瓶", 25);
            partsKiosk.RefreshUI();
        }

        string BuildTabletOverview()
        {
            int pDone = (brakesSecured ? 1 : 0) + (TyreDone ? 1 : 0);
            string hState = tailLampRepaired
                ? WorkshopLocale.Tr("FIXED ✓", "已排除 ✓")
                : IsFaultDiscovered("taillamp")
                    ? WorkshopLocale.Tr("RIGHT TAIL OUT", "右后尾灯熄灭")
                    : WorkshopLocale.Tr("UNSCANNED [?]", "待排查 [?]");
            return WorkshopLocale.Tr(
                $"Reported symptoms fixed: {pDone}/2\nHidden safety check: {hState}\nPoint at Rear Wheel/Hub or Rear Trunk + hold Trigger.",
                $"车主报修主诉进度：{pDone}/2 项\n隐藏安全隐患：{hState}\n对准右后轮胎/轮毂或车尾灯按住扳机扫描。");
        }

        void AddCommercialServiceStripes()
        {
            foreach (float sx in new[] { -.815f, .815f })
            {
                var stripe = cartRepo.Own(car.Frame, "Service stripe " + (sx > 0 ? "R" : "L"), new Vector3(sx, .66f, -.05f));
                var bar = Box(stripe, "Stripe mesh", Vector3.zero, new Vector3(.006f, .042f, 2.75f), Color.white);
                bar.GetComponent<Collider>().enabled = false;
                bar.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SafetyOrange;
            }
        }

        bool ValidateLiftCommand(float targetHeight)
        {
            if (Mathf.Abs(targetHeight - lift.CurrentHeight) < .01f && !lift.IsMoving)
                return false;
            if (lift.IsMoving || shift.Player.BusyHands || !wheelUnit.AtPrimarySeat || !FastenerHost.AllTight(lugs))
            {
                shift.Inform(WorkshopLocale.Tr(
                    "Lift interlock: refit the rear wheel, tighten all 4 lugs and free hands first.",
                    "举升安全锁：请先装回车轮、拧紧 4 颗螺母并空手操作。"));
                return false;
            }
            if (targetHeight > .1f && bodyAccess && bodyAccess.BootOpen)
                bodyAccess.SetBootOpenImmediate(false);
            return true;
        }

        void BuildWheelAndCradleAssembly()
        {
            Vector3 rrLocal = car.HasPart("WheelRR")
                ? car.Frame.InverseTransformPoint(car.Part("WheelRR").GetComponent<Renderer>().bounds.center)
                : new Vector3(.780f, .310f, -1.340f);
            axle = cartRepo.Own(car.Frame, "Right rear axle hub", rrLocal);

            for (int i = 0; i < lugs.Length; i++)
            {
                float ang = (i * 90f + 45f) * Mathf.Deg2Rad;
                Vector3 lp = new Vector3(.088f, .068f * Mathf.Cos(ang), .068f * Mathf.Sin(ang));
                lugs[i] = fasteners.AddHexBolt(axle, "Wheel lug " + (i + 1), lp, Quaternion.Euler(0f, 0f, -90f),
                    startTight: true, onChanged: OnLugChanged, customHeadMesh: lugHexMesh);
                lugs[i].AllowsTurn = _ => lift.AtWorkHeight && wheelUnit.AtPrimarySeat && !wheelUnit.AnyHeld;
            }

            var wheelRoot = cartRepo.Own(axle, "Original rear wheel", Vector3.zero);
            if (car.HasPart("WheelRR"))
            {
                car.Visible("WheelRR", false);
                var copy = car.CopyVisual("WheelRR", wheelRoot);
                if (copy) copy.transform.localPosition -= wheelRoot.InverseTransformPoint(copy.bounds.center);
            }
            else
            {
                var fb = Cylinder(wheelRoot, "Fallback wheel", Vector3.zero, new Vector3(.62f, .105f, .62f), Color.black);
                fb.transform.localRotation = Quaternion.Euler(0, 0, 90);
                fb.GetComponent<Collider>().enabled = false;
            }

            tyreService = new TyreCradleServiceModule(shift, car, cartRepo, wheelRoot,
                (r, sz, rel) => MakeGrabbable(r, sz, rayDistance: 1.85f, onReleased: rel), RefreshAssemblyState);

            var wheelGrab = MakeGrabbable(wheelRoot, new Vector3(.22f, .60f, .60f), rayDistance: 1.85f);
            wheelUnit = TrackUnit(new RemovableCoverUnit(shift, wheelGrab, primarySeat: axle,
                cartSlot: null, secondarySeat: tyreService.CradleSeat)
            {
                PrimarySnapRadius = .36f,
                SecondarySnapRadius = .46f,
                ExtractRadius = .20f,
                CanRemoveFromPrimary = () => !lift.IsMoving && lift.AtWorkHeight && FastenerHost.AllLoose(lugs),
                CanPlaceOnSecondary = () => !(brakesSecured && tyreService.Pressure.Passed),
                CanRefitToPrimary = () => lift.AtWorkHeight && FastenerHost.AllLoose(lugs),
                LockedPromptProvider = () => !lift.AtWorkHeight
                    ? WorkshopLocale.Tr("Raise the hydraulic lift first", "请先升起双柱举升机")
                    : !FastenerHost.AllLoose(lugs)
                        ? WorkshopLocale.Tr("Unscrew all 4 wheel lugs with the ratchet first", "请先用棘轮拆下 4 颗轮毂螺母")
                        : null,
                PlacedOnSecondary = () => { refittingWheel = false; tyreService.ResetWheelSpin(); RefreshAssemblyState(); },
                RemovedFromPrimary = () => { refittingWheel = false; RefreshAssemblyState(); },
                RefittedToPrimary = () => { refittingWheel = true; tyreService.ResetWheelSpin(); RefreshAssemblyState(); }
            });
        }

        void OnLugChanged()
        {
            if (refittingWheel && wheelUnit.AtPrimarySeat && FastenerHost.AllTight(lugs))
                refittingWheel = false;
            if (brakesSecured && tyreService.Pressure.Passed && wheelUnit.AtPrimarySeat && FastenerHost.AllTight(lugs))
                WorkshopAtmosphere.CelebrateStep(axle.position);
            RefreshAssemblyState();
        }

        void BuildBrakeCaliperAssembly()
        {
            var brakeRoot = cartRepo.Own(axle, "Rear brake assembly", new Vector3(-.018f, 0f, 0f));
            brakeRoot.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var fbx = OverhaulPartLibrary.Spawn("BrakeHubAssembly", brakeRoot, Vector3.zero, Quaternion.identity);

            Transform wornPadVisual = null, newPadVisual = null, guideUpperVis = null, guideLowerVis = null, calBodyVis = null;
            Vector3 padLocalPos = new Vector3(.012f, .012f, .122f);
            Vector3 upperBoltPos = new Vector3(.026f, .092f, .135f);
            Vector3 lowerBoltPos = new Vector3(.026f, -.048f, .125f);
            if (fbx)
            {
                caliperHinge = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperHingePivot");
                wornPadVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "WornBrakePad");
                newPadVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "NewBrakePad");
                guideUpperVis = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperGuideBolt");
                guideLowerVis = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperGuideBoltLower");
                calBodyVis = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperBodyOuter");
                if (wornPadVisual) wornPadVisual.SetParent(null, false);
                if (newPadVisual) newPadVisual.SetParent(null, false);
                if (calBodyVis && calBodyVis.GetComponent<Renderer>())
                {
                    Vector3 calLocal = axle.InverseTransformPoint(calBodyVis.GetComponent<Renderer>().bounds.center);
                    padLocalPos = new Vector3(.012f, calLocal.y, calLocal.z - .012f);
                }
                if (guideUpperVis)
                {
                    var gmr = guideUpperVis.GetComponent<Renderer>();
                    upperBoltPos = axle.InverseTransformPoint(gmr ? gmr.bounds.center : guideUpperVis.position);
                    upperBoltPos.x = Mathf.Max(upperBoltPos.x, .026f);
                    guideUpperVis.gameObject.SetActive(false);
                }
                if (guideLowerVis)
                {
                    var gmr2 = guideLowerVis.GetComponent<Renderer>();
                    lowerBoltPos = axle.InverseTransformPoint(gmr2 ? gmr2.bounds.center : guideLowerVis.position);
                    lowerBoltPos.x = Mathf.Max(lowerBoltPos.x, .026f);
                    guideLowerVis.gameObject.SetActive(false);
                }
                if (caliperHinge)
                {
                    caliperBaseLocalRot = caliperHinge.localRotation;
                    caliperSwingAxis = caliperHinge.InverseTransformDirection(axle.right).normalized;
                    Vector3 bodyCenter = calBodyVis && calBodyVis.GetComponent<Renderer>()
                        ? calBodyVis.GetComponent<Renderer>().bounds.center
                        : caliperHinge.position + Vector3.up * .07f;
                    Vector3 radialFromHub = Vector3.ProjectOnPlane(bodyCenter - axle.position, axle.right);
                    Vector3 pivotToBody = bodyCenter - caliperHinge.position;
                    caliperOpenSign = Vector3.Dot(Vector3.Cross(axle.right, pivotToBody), radialFromHub) >= 0f ? 1f : -1f;
                }
            }
            if (!caliperHinge)
            {
                var rotor = Cylinder(brakeRoot, "Fallback rotor", Vector3.zero, new Vector3(.31f, .014f, .31f), Color.gray);
                rotor.transform.localRotation = Quaternion.Euler(0, 0, 90);
                rotor.GetComponent<Collider>().enabled = false;
                rotor.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.ChromeSteel;
                caliperHinge = Node(brakeRoot, "Fallback caliper hinge", new Vector3(0f, -.02f, .14f)).transform;
                caliperBaseLocalRot = caliperHinge.localRotation;
                caliperSwingAxis = Vector3.right;
                caliperOpenSign = -1f;
                var calBody = Box(caliperHinge, "Fallback red caliper", new Vector3(.01f, .068f, -.016f), new Vector3(.068f, .128f, .072f), Color.red);
                calBody.GetComponent<Collider>().enabled = false;
                calBody.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.CaliperRed;
            }

            Vector3[] pinCoords = { upperBoltPos, lowerBoltPos };
            for (int i = 0; i < 2; i++)
            {
                caliperBolts[i] = fasteners.AddHexBolt(axle, "Caliper guide pin " + (i + 1), pinCoords[i],
                    Quaternion.Euler(0f, 0f, -90f), startTight: true, onChanged: OnCaliperBoltChanged, customHeadMesh: lugHexMesh);
                caliperBolts[i].AllowsTurn = loosen => !brakesSecured && !wheelUnit.AtPrimarySeat && caliperSwingLatch.Engaged &&
                    (loosen ? !brakePadUnit.NewInstalled : (!brakePadUnit.OldExtracted || brakePadUnit.NewInstalled));
            }

            Vector3 flipLocal = calBodyVis && calBodyVis.GetComponent<Renderer>()
                ? caliperHinge.InverseTransformPoint(calBodyVis.GetComponent<Renderer>().bounds.center)
                : new Vector3(.02f, .068f, -.015f);
            var flipNode = Node(caliperHinge, "Caliper flip handle", flipLocal);
            var flipCol = flipNode.AddComponent<BoxCollider>();
            flipCol.size = new Vector3(.10f, .15f, .11f);
            flipCol.isTrigger = true;
            // Engaged == caliper closed; !Engaged == caliper swung open!
            caliperSwingLatch = new LatchConnectorNode(shift, flipNode, startEngaged: true, maxRayDistance: 1.95f)
            {
                AllowsToggle = wantClosed => !brakesSecured && !wheelUnit.AtPrimarySeat &&
                    (wantClosed ? (!brakePadUnit.OldExtracted || brakePadUnit.NewInstalled) : FastenerHost.AllLoose(caliperBolts)),
                BlockedReason = wantClosed => !wantClosed
                    ? WorkshopLocale.Tr("Unbolt BOTH upper and lower caliper guide pins with the ratchet first", "请先用棘轮松开上、下 2 颗卡钳导向销螺栓")
                    : WorkshopLocale.Tr("Fit a brake pad into the caliper carrier before closing", "请先在卡钳内安装刹车片再合回卡钳"),
                PromptSelector = closed => closed
                    ? WorkshopLocale.Tr("Trigger · Pull brake caliper open", "扳机 · 掀开红色卡钳")
                    : WorkshopLocale.Tr("Trigger · Close brake caliper", "扳机 · 合回红色卡钳"),
                StateChanged = closed => { if (!closed) MarkFaultDiscovered("brakes"); RefreshAssemblyState(); },
                ShouldGlow = () => !brakesSecured && !wheelUnit.AtPrimarySeat &&
                    (caliperSwingLatch.Engaged ? FastenerHost.AllLoose(caliperBolts) : brakePadUnit.NewInstalled)
            };

            var padSeat = Node(axle, "Brake pad carrier seat", padLocalPos).transform;
            var (padNewSlot, padUsedSlot) = cartRepo.CreatePairedStockSlots("Brake pad stock",
                new Vector2(.06f, .24f), new Vector2(-.22f, .24f), new Vector2(.15f, .13f), "PAD", "陶瓷片", .022f);

            var wornPadGrab = BuildPadGrab("Worn brake pad", padSeat, wornPadVisual, worn: true);
            var newPadGrab = BuildPadGrab("New ceramic brake pad", padNewSlot, newPadVisual, worn: false);
            brakePadUnit = TrackUnit(new ReplaceablePartUnit(shift, padSeat, wornPadGrab, newPadGrab, padNewSlot, padUsedSlot, snapRadius: .22f)
            {
                NewCartRot = Quaternion.Euler(0f, 0f, 90f),
                UsedCartRot = Quaternion.Euler(0f, 0f, 90f),
                ExtractRadius = .11f,
                CanExtractOld = () => !wheelUnit.AtPrimarySeat && !caliperSwingLatch.Engaged,
                OldLockedReason = () => WorkshopLocale.Tr("Unbolt both caliper guide pins & swing caliper open first", "请先松开上下 2 颗卡钳导向销并掀开红卡钳"),
                CanInstallNew = () => !wheelUnit.AtPrimarySeat && !caliperSwingLatch.Engaged,
                CanRemoveInstalledNew = () => !brakesSecured && !caliperSwingLatch.Engaged,
                OldPartRemoved = RefreshAssemblyState,
                NewPartInstalled = RefreshAssemblyState
            });
        }

        WorkshopGrab BuildPadGrab(string title, Transform home, Transform fbxVis, bool worn)
        {
            var root = cartRepo.Own(home, title, Vector3.zero);
            if (fbxVis)
            {
                fbxVis.SetParent(root, false);
                fbxVis.localPosition = Vector3.zero;
                fbxVis.localRotation = Quaternion.identity;
                var renderers = fbxVis.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    fbxVis.localPosition -= root.InverseTransformPoint(b.center);
                }
            }
            else
            {
                var p = Box(root, "Pad visual", Vector3.zero, new Vector3(worn ? .012f : .022f, .105f, .052f), Color.gray);
                p.GetComponent<Collider>().enabled = false;
                p.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.WornPadMat : OverhaulPartLibrary.NewCeramicPadMat;
            }
            return MakeGrabbable(root, new Vector3(.042f, .118f, .068f), rayDistance: 1.85f);
        }

        void OnCaliperBoltChanged()
        {
            if (!brakesSecured && brakePadUnit != null && brakePadUnit.NewInstalled &&
                caliperSwingLatch.Engaged && FastenerHost.AllTight(caliperBolts))
            {
                brakesSecured = true;
                if (!celebratedBrakes)
                {
                    celebratedBrakes = true;
                    WorkshopAtmosphere.CelebrateStep(axle.position);
                }
            }
            RefreshAssemblyState();
        }

        void BuildTrunkTailLampAssembly()
        {
            leftTailLensGlow = MakeTailLampGlow("Left tail lamp glow", new Vector3(-.595f, .756f, -2.275f), out leftTailSpot);
            rightTailLensGlow = MakeTailLampGlow("Right tail lamp glow", new Vector3(.595f, .756f, -2.275f), out rightTailSpot);

            var tailServiceAnchor = cartRepo.Own(car.Frame, "Trunk right tail-lamp service bay", new Vector3(.485f, .785f, -1.90f));
            tailServiceAnchor.localRotation = Quaternion.LookRotation(new Vector3(.78f, -.52f, .34f).normalized, Vector3.up);

            var housingCollar = Box(tailServiceAnchor, "Trunk lamp inner shroud", new Vector3(0f, 0f, .072f), new Vector3(.256f, .162f, .076f), Color.black);
            housingCollar.GetComponent<Collider>().enabled = false;
            housingCollar.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

            var fbx = OverhaulPartLibrary.Spawn("TrunkTailLampAssembly", tailServiceAnchor);
            Transform coverVis = null, backshellVis = null, oldBulbVis = null, newBulbVis = null;
            if (fbx)
            {
                coverVis = OverhaulPartLibrary.FindDeep(fbx.transform, "TrunkAccessCoverRoot");
                backshellVis = OverhaulPartLibrary.FindDeep(fbx.transform, "TailLampBackshellRoot");
                oldBulbVis = OverhaulPartLibrary.FindDeep(fbx.transform, "CorrodedBulbHolderRoot");
                newBulbVis = OverhaulPartLibrary.FindDeep(fbx.transform, "FreshBulbHolderRoot");
                if (coverVis) coverVis.SetParent(null, false);
                if (oldBulbVis) oldBulbVis.SetParent(null, false);
                if (newBulbVis) newBulbVis.SetParent(null, false);
                if (backshellVis)
                {
                    backshellVis.SetParent(tailServiceAnchor, false);
                    backshellVis.localPosition = new Vector3(0f, 0f, .036f);
                    backshellVis.localRotation = Quaternion.identity;
                }
            }
            if (!backshellVis)
            {
                var fbBox = Box(tailServiceAnchor, "Fallback backshell", new Vector3(0, 0, .04f), new Vector3(.22f, .14f, .05f), Color.black);
                fbBox.GetComponent<Collider>().enabled = false;
            }

            var tailBulbSeat = Node(tailServiceAnchor, "Tail bulb socket port", new Vector3(-.028f, 0f, .028f)).transform;
            tailPlugLatch = LatchConnectorNode.CreateBevelKey(shift, tailServiceAnchor, "Tail 3-pin harness plug",
                new Vector3(.048f, -.018f, .024f), Quaternion.identity, new Vector3(.042f, .030f, .028f),
                WorkshopToolModels.AnodizedTeal, startEngaged: true, maxRayDistance: 1.85f);
            tailPlugLatch.BindLocalPoseSwap(tailPlugLatch.Root.transform,
                new Pose(new Vector3(.048f, -.018f, .022f), Quaternion.identity),
                new Pose(new Vector3(.048f, -.018f, -.014f), Quaternion.identity));
            tailPlugLatch.AllowsToggle = wantPlugged =>
                !trunkCoverUnit.AtPrimarySeat && (!wantPlugged || !tailBulbUnit.OldExtracted || tailBulbUnit.NewInstalled);
            tailPlugLatch.BlockedReason = _ => trunkCoverUnit.AtPrimarySeat
                ? WorkshopLocale.Tr("Unscrew & remove the felt inner tail-lamp cover first", "请先拆下毛毡尾灯检修盖板")
                : WorkshopLocale.Tr("Insert the new tail bulb holder before reconnecting the plug", "请先装入新尾灯灯泡座再插回插头");
            tailPlugLatch.PromptSelector = plugged => plugged
                ? WorkshopLocale.Tr("Trigger · Unplug tail harness", "扳机 · 拔下尾灯线束插头")
                : WorkshopLocale.Tr("Trigger · Reconnect tail harness", "扳机 · 插回尾灯线束插头");
            tailPlugLatch.StateChanged = _ => { EvaluateTailLampCompletion(); RefreshAssemblyState(); };

            var trunkCoverSeat = Node(tailServiceAnchor, "Trunk felt cover seat", Vector3.zero).transform;
            var trunkCoverRest = cartRepo.Own(car.Frame, "Trunk floor temporary rest", new Vector3(-.05f, .622f, -1.82f));
            var coverRoot = cartRepo.Own(trunkCoverSeat, "Trunk tail-lamp felt cover", Vector3.zero);
            if (coverVis)
            {
                coverVis.SetParent(coverRoot, false);
                coverVis.localPosition = Vector3.zero;
                coverVis.localRotation = Quaternion.identity;
            }
            else
            {
                var fbPlate = Box(coverRoot, "Fallback felt cover", Vector3.zero, new Vector3(.24f, .15f, .014f), Color.black);
                fbPlate.GetComponent<Collider>().enabled = false;
                fbPlate.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.TrimVinylMat;
            }
            var coverGrab = MakeGrabbable(coverRoot, new Vector3(.24f, .15f, .028f), rayDistance: 1.95f);
            trunkCoverUnit = TrackUnit(new RemovableCoverUnit(shift, coverGrab, primarySeat: trunkCoverSeat,
                cartSlot: null, secondarySeat: trunkCoverRest)
            {
                PrimarySnapRadius = .22f,
                SecondarySnapRadius = .52f,
                ExtractRadius = .10f,
                CartLocalRot = Quaternion.Euler(90f, 0f, 0f),
                CanRemoveFromPrimary = () => !tailLampRepaired && trunkCoverBolt.IsLoose && bodyAccess.BootOpen,
                CanPlaceOnSecondary = () => !(tailBulbUnit.NewInstalled && tailPlugLatch.Engaged),
                CanRefitToPrimary = () => (!tailBulbUnit.OldExtracted || tailBulbUnit.NewInstalled) && tailPlugLatch.Engaged,
                LockedPromptProvider = () => !trunkCoverBolt.IsLoose
                    ? WorkshopLocale.Tr("Unscrew the chrome cover nut with the ratchet first", "请先用棘轮拧松左侧镀铬固定螺母")
                    : null,
                RemovedFromPrimary = () => { MarkFaultDiscovered("taillamp"); RefreshAssemblyState(); },
                RefittedToPrimary = () => { EvaluateTailLampCompletion(); RefreshAssemblyState(); }
            });

            trunkCoverBolt = fasteners.AddHexBolt(tailServiceAnchor, "Trunk lamp cover nut", new Vector3(-.078f, 0f, -.008f),
                Quaternion.Euler(-90f, 0f, 0f), startTight: true,
                onChanged: () => { EvaluateTailLampCompletion(); RefreshAssemblyState(); }, customHeadMesh: lugHexMesh);
            trunkCoverBolt.AllowsTurn = loosen => !tailLampRepaired && bodyAccess.BootOpen &&
                (loosen ? trunkCoverUnit.AtPrimarySeat : ((!tailBulbUnit.OldExtracted || tailBulbUnit.NewInstalled) && tailPlugLatch.Engaged && trunkCoverUnit.AtPrimarySeat));

            var (bulbNewSlot, bulbUsedSlot) = cartRepo.CreatePairedStockSlots("Tail bulb stock",
                new Vector2(-.04f, .44f), new Vector2(-.22f, .44f), new Vector2(.12f, .10f), "BULB", "尾灯座", .026f);

            var oldBulbGrab = BuildBulbHolderGrab("Corroded tail bulb holder", tailBulbSeat, oldBulbVis, worn: true);
            var newBulbGrab = BuildBulbHolderGrab("Fresh tail bulb holder", bulbNewSlot, newBulbVis, worn: false);
            tailBulbUnit = TrackUnit(new ReplaceablePartUnit(shift, tailBulbSeat, oldBulbGrab, newBulbGrab, bulbNewSlot, bulbUsedSlot, snapRadius: .21f)
            {
                ExtractRadius = .10f,
                CanExtractOld = () => !trunkCoverUnit.AtPrimarySeat && !tailPlugLatch.Engaged,
                OldLockedReason = () => trunkCoverUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Remove the felt trunk access cover first", "请先取下毛毡尾灯检修盖")
                    : WorkshopLocale.Tr("Unplug the teal 3-pin tail harness first", "请先扳机拔下青色 3 针尾灯插头"),
                CanInstallNew = () => !trunkCoverUnit.AtPrimarySeat && !tailPlugLatch.Engaged,
                CanRemoveInstalledNew = () => !tailLampRepaired && !tailPlugLatch.Engaged,
                OldPartRemoved = RefreshAssemblyState,
                NewPartInstalled = () => { EvaluateTailLampCompletion(); RefreshAssemblyState(); }
            });
        }

        Renderer MakeTailLampGlow(string title, Vector3 localPos, out Light spot)
        {
            var lens = cartRepo.Own(car.Frame, title, localPos);
            var mesh = Box(lens, "Lens quad", Vector3.zero, new Vector3(.24f, .075f, .006f), Color.red);
            mesh.GetComponent<Collider>().enabled = false;
            var r = mesh.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lNode = Node(lens, "Tail beam", new Vector3(0f, 0f, -.02f)).transform;
            lNode.rotation = Quaternion.LookRotation(-car.Frame.forward, car.Frame.up);
            spot = lNode.gameObject.AddComponent<Light>();
            spot.type = LightType.Point;
            spot.range = .85f;
            spot.intensity = 1.25f;
            spot.color = new Color(1f, .16f, .12f);
            return r;
        }

        WorkshopGrab BuildBulbHolderGrab(string title, Transform home, Transform fbxVis, bool worn)
        {
            var root = cartRepo.Own(home, title, Vector3.zero);
            if (fbxVis)
            {
                fbxVis.SetParent(root, false);
                fbxVis.localPosition = Vector3.zero;
                fbxVis.localRotation = Quaternion.identity;
                var renderers = fbxVis.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    fbxVis.localPosition -= root.InverseTransformPoint(b.center);
                }
            }
            else
            {
                var fb = Cylinder(root, "Fallback bulb socket", Vector3.zero, new Vector3(.042f, .035f, .042f), Color.gray);
                fb.GetComponent<Collider>().enabled = false;
                fb.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.WornPadMat : WorkshopToolModels.AnodizedTeal;
            }
            return MakeGrabbable(root, new Vector3(.062f, .062f, .085f), rayDistance: 1.85f);
        }

        void EvaluateTailLampCompletion()
        {
            if (!tailLampRepaired && tailBulbUnit != null && tailBulbUnit.NewInstalled &&
                tailPlugLatch.Engaged && trunkCoverUnit.AtPrimarySeat && trunkCoverBolt.IsTight)
            {
                tailLampRepaired = true;
                WorkshopAtmosphere.CelebrateStep(rightTailLensGlow.transform.position);
            }
        }

        protected override void Update()
        {
            if (!shift || shift.ActiveJob != this) return;
            if (shift.Paused || shift.PanelOpen)
            {
                lift?.MuteAudio();
                tyreService?.MuteAudio();
                if (shift.Paused) return;
            }
            lift?.Tick(Time.deltaTime, shift.Run.HasUpgrade(ToolUpgrade.ProKit));
            base.Update();
        }

        protected override void OnTicketUpdate(float dt)
        {
            if (shift.PanelOpen) return;
            bool onCradle = wheelUnit != null && wheelUnit.AtSecondarySeat;
            bool onHubAtFloor = wheelUnit != null && wheelUnit.AtPrimarySeat && lift.AtFloor;
            tyreService?.Tick(dt, onCradle, onHubAtFloor, wheelUnit != null && wheelUnit.AnyHeld);
        }

        void RefreshAssemblyState()
        {
            if (!car || wheelUnit == null) return;

            bool caliperOpen = caliperSwingLatch != null && !caliperSwingLatch.Engaged;
            if (caliperHinge)
                caliperHinge.localRotation = caliperBaseLocalRot * Quaternion.AngleAxis(caliperOpen ? caliperOpenSign * 56f : 0f, caliperSwingAxis);

            for (int i = 0; i < caliperBolts.Length; i++)
            {
                var cb = caliperBolts[i];
                if (cb == null) continue;
                cb.Socket.gameObject.SetActive(!wheelUnit.AtPrimarySeat);
                cb.Enabled = !brakesSecured && !wheelUnit.AtPrimarySeat && caliperSwingLatch.Engaged;
                cb.SuggestedLoosen = !brakePadUnit.NewInstalled;
                cb.Head.GetComponent<Renderer>().sharedMaterial = cb.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (caliperSwingLatch != null)
                caliperSwingLatch.Root.SetActive(!wheelUnit.AtPrimarySeat);

            for (int i = 0; i < lugs.Length; i++)
            {
                var lug = lugs[i];
                if (lug == null) continue;
                lug.Socket.gameObject.SetActive(wheelUnit.AtPrimarySeat);
                lug.Enabled = lift.AtWorkHeight && wheelUnit.AtPrimarySeat && !wheelUnit.AnyHeld;
                // Once the wheel has been placed back on the hub (refittingWheel), keep SuggestedLoosen=false until all 4 lugs are tight
                // (preventing soft-lock or 1-step oscillation), then automatically flip back to true if remaining brake/tyre work requires re-removal.
                lug.SuggestedLoosen = (brakesSecured && TyreDone) || refittingWheel ? false : true;
                lug.Head.GetComponent<Renderer>().sharedMaterial = lug.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }

            if (trunkCoverBolt != null)
            {
                trunkCoverBolt.Socket.gameObject.SetActive(bodyAccess && bodyAccess.BootOpen);
                trunkCoverBolt.Enabled = !tailLampRepaired && bodyAccess && bodyAccess.BootOpen && trunkCoverUnit.AtPrimarySeat;
                trunkCoverBolt.SuggestedLoosen = trunkCoverUnit.AtPrimarySeat && !tailBulbUnit.NewInstalled;
                trunkCoverBolt.Head.GetComponent<Renderer>().sharedMaterial = trunkCoverBolt.IsTight ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (tailPlugLatch != null)
                tailPlugLatch.Root.SetActive(bodyAccess && bodyAccess.BootOpen && !trunkCoverUnit.AtPrimarySeat);

            if (leftTailLensGlow) leftTailLensGlow.sharedMaterial = OverhaulPartLibrary.TailRubyGlow;
            if (leftTailSpot) leftTailSpot.enabled = true;
            bool rightLit = tailBulbUnit != null && tailBulbUnit.NewInstalled && tailPlugLatch.Engaged;
            if (rightTailLensGlow) rightTailLensGlow.sharedMaterial = rightLit ? OverhaulPartLibrary.TailRubyGlow : OverhaulPartLibrary.TailDimOff;
            if (rightTailSpot) rightTailSpot.enabled = rightLit;

            tyreService?.SyncValveVisuals();
            if (tyreService != null && tyreService.Pressure.ValveBubbles) MarkFaultDiscovered("tyre");
            partsKiosk?.RefreshUI();
            diagTablet?.RefreshScreenText();

            verified = ReadyForMasterRank;
            shift.SetVerified(verified);

            shift.SetInstruction(NextGoalSummary(), WorkshopLocale.Tr(
                "Walk freely around the car: raise the two-post lift or inspect the rear trunk in any order, scan with the Cart Tablet, and order needed parts at the Bay Kiosk.",
                "全程无顺序限制：可先升双柱举升机查后轮，或先绕车尾排查灯光；用随车平板扫描并在车旁终端按需领料，复原落地后即可交车评级。"),
                BuildEvidence());
        }

        string BuildEvidence()
        {
            var e = new List<string>();
            if (brakesSecured) e.Add(WorkshopLocale.Tr("2-pin caliper & ceramic brake pad torqued", "双导向销卡钳与陶瓷刹车片已紧固"));
            if (TyreDone) e.Add(WorkshopLocale.Tr("Valve core & 240 kPa seal verified", "气门芯换新与 240 kPa 密封通过"));
            if (tailLampRepaired) e.Add(WorkshopLocale.Tr("Trunk trim opened & right tail lamp restored", "后备箱内衬检修与右尾灯已点亮"));
            if (verified) e.Add(WorkshopLocale.Tr("Wheel torqued, lift lowered & trunk closed", "车轮紧固落地 · 后备箱已合上"));
            return e.Count == 0 ? WorkshopLocale.Tr("Inspect rear tyre & dead right tail lamp.", "绕车检查右后亏气轮胎与熄灭的右尾灯。") : string.Join(" · ", e);
        }

        public override bool CanHandOverSafely(out string safetyBlockReason)
        {
            if (!HasAnyActivity)
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Inspect or service the vehicle before handing it over.",
                    "请先对车辆进行实车检查、平板扫描或维修操作后再交车。");
                return false;
            }
            if (caliperSwingLatch != null && (!caliperSwingLatch.Engaged || !FastenerHost.AllTight(caliperBolts) ||
                (brakePadUnit != null && brakePadUnit.OldExtracted && !brakePadUnit.NewInstalled)))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Close the rear brake caliper and tighten both guide pins before handover.",
                    "后轮卡钳尚未锁紧：请装好刹车片、合回红卡钳并拧紧 2 颗导向销后再交车。");
                return false;
            }
            if (tyreService != null && tyreService.Pressure.EmptyStem)
            {
                safetyBlockReason = WorkshopLocale.Tr("Install a Schrader valve core into the rear tyre stem first.", "轮胎气门嘴尚未装回气门芯，请先安装气门芯后再装轮。");
                return false;
            }
            if (wheelUnit != null && (!wheelUnit.AtPrimarySeat || !FastenerHost.AllTight(lugs)))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Mount the right-rear wheel onto the hub and tighten all 4 lug nuts first.",
                    "交车安全锁：请先将右后轮装回轮毂并拧紧全部 4 颗轮毂螺母。");
                return false;
            }
            if (lift != null && (!lift.AtFloor || lift.IsMoving))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Lower the two-post hydraulic lift completely to the floor before handover.",
                    "交车安全锁：请先按降落键将双柱举升机完全降回地面。");
                return false;
            }
            if (trunkCoverUnit != null && (!trunkCoverUnit.AtPrimarySeat || !trunkCoverBolt.IsTight || !tailPlugLatch.Engaged))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Reconnect the tail-lamp plug and bolt the felt trunk access cover back on first.",
                    "后备箱右侧检修盖尚未复原：请插回尾灯插头、扣回毛毡盖板并拧紧螺母。");
                return false;
            }
            if (bodyAccess && bodyAccess.BootOpen)
            {
                safetyBlockReason = WorkshopLocale.Tr("Close the rear trunk lid before handing over the car.", "交车前请先合上车尾后备箱盖。");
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
            if (!TyreDone) missed.Add(WorkshopLocale.Tr("Leaking right-rear tyre valve", "右后胎慢撒气未修妥"));
            if (!brakesSecured) missed.Add(WorkshopLocale.Tr("Squealing worn rear brake pad", "后轮磨损尖叫刹车片未换"));

            if (missed.Count > 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "Unresolved complaints: " + string.Join(", ", missed) + ".",
                    "未排除车主主诉：" + string.Join("、", missed) + "。");
                return ShiftGrade.C;
            }

            if (tailLampRepaired && wastedCount == 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "✓ Rear tyre leak & brake squeal resolved + Hidden dead right tail lamp discovered & restored!",
                    "✓ 右后胎漏气与刹车异响全部修妥 + 主动绕车发现并修亮熄灭右尾灯！");
                return ShiftGrade.S;
            }

            if (tailLampRepaired)
            {
                detailedReport = WorkshopLocale.Tr(
                    $"✓ All faults & hidden tail lamp fixed, but {wastedCount} unused Kiosk part(s) were not returned.",
                    $"✓ 主诉与右尾灯均已修妥，但有 {wastedCount} 件未用备件未退回终端（已扣损耗）。");
                return ShiftGrade.A;
            }

            detailedReport = WorkshopLocale.Tr(
                "✓ Reported tyre & brake complaints resolved. Missed hidden hazard: Burnt-out right tail lamp.",
                "✓ 2 项底盘主诉已修妥。遗漏隐藏隐患：车尾右侧尾灯熄灭断路（重修排妥可冲击 S 级）。");
            return ShiftGrade.A;
        }

        public string NextGoalSummary()
        {
            int pDone = (brakesSecured ? 1 : 0) + (TyreDone ? 1 : 0);
            int wasted = partsKiosk != null ? partsKiosk.WastedPartsCount : 0;
            bool chassisSafe = wheelUnit != null && wheelUnit.AtPrimarySeat && FastenerHost.AllTight(lugs) && lift != null && lift.AtFloor;

            if (PrimaryComplaintsFixed && HiddenHazardFixed)
            {
                if (!chassisSafe)
                    return WorkshopLocale.Tr("★ All faults fixed! Torque wheel & lower lift to floor for RANK S", "★ 全车故障已修妥！装轮锁紧并降下举升机即可 S 级交车");
                if (bodyAccess && bodyAccess.BootOpen)
                    return WorkshopLocale.Tr("★ All faults fixed! Close rear trunk lid to unlock RANK S Handover", "★ 全车故障已修妥！关上后备箱盖即可 S 级交车");
                if (wasted > 0)
                    return WorkshopLocale.Tr("★ All faults fixed! Return unused Kiosk parts for clean RANK S", "★ 故障全修妥！请到备件终端退回未用备件拿满 S 级");
                return WorkshopLocale.Tr("★ RANK S READY — Chassis + tail lamp fixed! Press HAND OVER", "★ S 级王牌就绪 — 底盘主诉与右尾灯全修妥！点击「交车」");
            }

            if (PrimaryComplaintsFixed)
            {
                if (!chassisSafe)
                    return WorkshopLocale.Tr("✓ Complaints 2/2 fixed! Refit wheel, torque 4 lugs & lower lift", "✓ 底盘主诉 2/2 已修妥！请装回车轮拧紧螺母并降落举升机");
                string hidHint = IsFaultDiscovered("taillamp")
                    ? WorkshopLocale.Tr("Fix dead right tail lamp for Rank S", "修亮右后尾灯可升 S 级")
                    : WorkshopLocale.Tr("Walk behind car / scan [?] for Rank S", "绕车尾排查 [?] 灯光隐患可升 S 级");
                return WorkshopLocale.Tr($"✓ Rank A Ready (2/2) · {hidHint} or HAND OVER", $"✓ 已达 A 级 (2/2) · {hidHint}，或直接「交车」");
            }

            string hiddenTag = tailLampRepaired
                ? WorkshopLocale.Tr("Hidden: ✓", "隐患: ✓已修")
                : IsFaultDiscovered("taillamp")
                    ? WorkshopLocale.Tr("Hidden: Tail Lamp!", "隐患: 右尾灯灭")
                    : WorkshopLocale.Tr("Hidden: [?]", "隐患: [待查]");
            return WorkshopLocale.Tr(
                $"Complaints: {pDone}/2  ·  {hiddenTag}  ·  Lift / Trunk any order · Kiosk dispenses parts",
                $"主诉排障: {pDone}/2  ·  {hiddenTag}  ·  举升/后备箱无序拆检 · 车旁终端领料");
        }

        protected override (Transform anchor, string warningText) GetUnresolvedComplaintBeacon()
        {
            if (PrimaryComplaintsFixed || !HasAnyActivity) return (null, null);
            int doneCount = (brakesSecured ? 1 : 0) + (TyreDone ? 1 : 0) + (tailLampRepaired ? 1 : 0);
            if (doneCount == 0 && !shift.PanelOpen) return (null, null);
            if (!TyreDone && tyreService != null)
                return (wheelUnit != null && wheelUnit.AtSecondarySeat ? tyreService.Stem : axle,
                    WorkshopLocale.Tr("⚠ Unfinished: Rear Tyre Valve & 240 kPa!", "⚠ 主诉未修：轮胎换气门芯并充至 240 kPa！"));
            if (!brakesSecured)
                return (axle, WorkshopLocale.Tr("⚠ Unfinished: Swap Rear Ceramic Brake Pad!", "⚠ 主诉未修：更换后轮陶瓷刹车片！"));
            return (null, null);
        }

        public override Transform InspectTarget => !tailLampRepaired && lift != null && lift.AtFloor && brakesSecured && TyreDone
            ? tailBulbUnit?.TargetSeat
            : (wheelUnit != null && wheelUnit.AtPrimarySeat ? axle : wheelUnit?.Grab.transform);

        public override Transform HintAnchor
        {
            get
            {
                if (!car || lift == null || lift.IsMoving) return null;
                bool underbodyDone = brakesSecured && TyreDone;
                if (!underbodyDone && !LiftRaised && wheelUnit.AtPrimarySeat) return lift.UpButton;
                if (!underbodyDone && wheelUnit.AtPrimarySeat)
                {
                    if (wheelUnit.AnyHeld) return tyreService.CradleSeat;
                    var lb = FastenerHost.FirstIncomplete(lugs, wantLoose: true);
                    return lb != null ? lb.Socket : wheelUnit.Grab.transform;
                }
                if (!wheelUnit.AtPrimarySeat && !wheelUnit.AtSecondarySeat)
                    return wheelUnit.AnyHeld ? tyreService.CradleSeat : wheelUnit.Grab.transform;

                if (!brakesSecured)
                {
                    if (caliperSwingLatch.Engaged && !brakePadUnit.NewInstalled)
                    {
                        var cb = FastenerHost.FirstIncomplete(caliperBolts, wantLoose: true);
                        return cb != null ? cb.Socket : caliperSwingLatch.Root.transform;
                    }
                    if (!brakePadUnit.OldExtracted) return brakePadUnit.OldGrab.transform;
                    if (!brakePadUnit.StockDispensed) return partsKiosk != null ? partsKiosk.HintTarget : null;
                    if (!brakePadUnit.NewInstalled)
                        return brakePadUnit.NewGrab.Held ? brakePadUnit.TargetSeat : brakePadUnit.NewGrab.transform;
                    if (!caliperSwingLatch.Engaged) return caliperSwingLatch.Root.transform;
                    return FastenerHost.FirstIncomplete(caliperBolts, wantLoose: false)?.Socket;
                }

                if (!TyreDone)
                {
                    if (!wheelUnit.AtSecondarySeat) return tyreService.CradleSeat;
                    var p = tyreService.Pressure;
                    if (!p.Replaced)
                        return tyreService.DriverGrab.Held ? tyreService.Stem : tyreService.DriverGrab.transform;
                    return tyreService.InflatorGrab.Held ? tyreService.Stem : tyreService.InflatorGrab.transform;
                }

                if (!wheelUnit.AtPrimarySeat) return wheelUnit.AnyHeld ? axle : wheelUnit.Grab.transform;
                var tightLug = FastenerHost.FirstIncomplete(lugs, wantLoose: false);
                if (tightLug != null) return tightLug.Socket;
                if (!lift.AtFloor) return lift.DownButton;

                if (!tailLampRepaired)
                {
                    if (!bodyAccess.BootOpen) return bodyAccess.BootHandle;
                    if (trunkCoverUnit.AtPrimarySeat && !tailBulbUnit.NewInstalled)
                        return !trunkCoverBolt.IsLoose ? trunkCoverBolt.Socket : trunkCoverUnit.Grab.transform;
                    if (!tailBulbUnit.OldExtracted)
                        return tailPlugLatch.Engaged ? tailPlugLatch.Root.transform : tailBulbUnit.OldGrab.transform;
                    if (!tailBulbUnit.StockDispensed)
                        return partsKiosk != null ? partsKiosk.HintTarget : null;
                    if (!tailBulbUnit.NewInstalled)
                        return tailBulbUnit.NewGrab.Held ? tailBulbUnit.TargetSeat : tailBulbUnit.NewGrab.transform;
                    if (!tailPlugLatch.Engaged) return tailPlugLatch.Root.transform;
                    if (!trunkCoverUnit.AtPrimarySeat)
                        return trunkCoverUnit.AnyHeld ? trunkCoverUnit.PrimarySeat : trunkCoverUnit.Grab.transform;
                    return trunkCoverBolt.Socket;
                }
                if (bodyAccess.BootOpen) return bodyAccess.BootHandle;
                return null;
            }
        }

        protected override string DescribeHintTarget(Transform target)
        {
            if (!target) return "";
            if (partsKiosk != null && target == partsKiosk.HintTarget)
                return WorkshopLocale.Tr("Order replacement part at Bay Kiosk", "在车旁备件终端申领对应新备件");
            if (lift != null && target == lift.UpButton) return WorkshopLocale.Tr("Press UP to raise lift", "按「升起」举升车辆");
            if (lift != null && target == lift.DownButton) return WorkshopLocale.Tr("Press DOWN to lower car", "按「降落」四轮落地");
            if (bodyAccess && target == bodyAccess.BootHandle)
                return bodyAccess.BootOpen
                    ? WorkshopLocale.Tr("Close rear trunk lid", "关上后备箱盖")
                    : WorkshopLocale.Tr("Open rear trunk lid", "掀开后备箱盖");
            if (wheelUnit != null && target == wheelUnit.Grab.transform)
                return wheelUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Lift rear wheel off hub", "取下右后车轮")
                    : WorkshopLocale.Tr("Carry wheel back to hub", "抱起车轮装回轮毂");
            if (tyreService != null && target == tyreService.CradleSeat)
                return WorkshopLocale.Tr("Seat wheel on floor cradle", "放入车旁轮胎检修架");
            if (target == axle)
                return WorkshopLocale.Tr("Seat wheel onto green hub guide", "对准绿虚影装回轮毂");
            if (tyreService != null && target == tyreService.SpinButton)
                return WorkshopLocale.Tr("Rotate valve to top", "旋转轮胎让气门嘴朝上");
            if (caliperSwingLatch != null && target == caliperSwingLatch.Root.transform)
                return caliperSwingLatch.Engaged
                    ? WorkshopLocale.Tr("Pull brake caliper open", "向外掀开红色制动卡钳")
                    : WorkshopLocale.Tr("Close red brake caliper", "合回红色制动卡钳");
            if (brakePadUnit != null && target == brakePadUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Pull out worn brake pad", "拔出磨损旧刹车片");
            if (brakePadUnit != null && (target == brakePadUnit.NewGrab.transform || target == brakePadUnit.TargetSeat))
                return brakePadUnit.NewGrab.Held
                    ? WorkshopLocale.Tr("Seat into green caliper slot", "对准绿虚影卡入新刹车片")
                    : WorkshopLocale.Tr("Take new ceramic pad", "拿起新陶瓷刹车片");
            if (trunkCoverUnit != null && (target == trunkCoverUnit.Grab.transform || target == trunkCoverUnit.PrimarySeat))
                return trunkCoverUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Pull off felt lamp cover", "取下毛毡尾灯检修盖")
                    : WorkshopLocale.Tr("Refit felt lamp cover", "扣回毛毡尾灯检修盖");
            if (tailPlugLatch != null && target == tailPlugLatch.Root.transform)
                return tailPlugLatch.Engaged
                    ? WorkshopLocale.Tr("Unplug tail-lamp connector", "拔下尾灯 3 针插头")
                    : WorkshopLocale.Tr("Reconnect tail-lamp plug", "插回尾灯 3 针插头");
            if (tailBulbUnit != null && target == tailBulbUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Pull burnt tail bulb holder", "拔出烧蚀旧尾灯座");
            if (tailBulbUnit != null && (target == tailBulbUnit.NewGrab.transform || target == tailBulbUnit.TargetSeat))
                return tailBulbUnit.NewGrab.Held
                    ? WorkshopLocale.Tr("Insert into tail-lamp port", "对准绿虚影装入新尾灯座")
                    : WorkshopLocale.Tr("Take fresh tail bulb holder", "拿起全新尾灯灯泡座");
            if (tyreService != null)
            {
                if (target == tyreService.DriverGrab.transform) return WorkshopLocale.Tr("Take ① Valve Core Driver (auto-swap)", "拿起「①气门芯起子」一键换新芯");
                if (target == tyreService.InflatorGrab.transform) return WorkshopLocale.Tr("Take ② Air Inflator (240 kPa)", "拿起「②充气胎压枪」充至 240 kPa");
                if (target == tyreService.Stem) return WorkshopLocale.Tr("Magnetic snap onto valve + Trigger", "靠近气门嘴磁吸 + 扣扳机操作");
            }
            return WorkshopLocale.Tr("Operate bolt with belt ratchet", "用腰带棘轮拧动螺栓");
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed -= RefreshAssemblyState;
            if (bodyAccess) bodyAccess.Changed -= OnBodyAccessChanged;
            lift?.Dispose();
            tyreService?.Dispose();
            if (lugHexMesh) Destroy(lugHexMesh);
            if (car && car.HasPart("WheelRR")) car.Visible("WheelRR", true);
            base.OnDisable();
        }
    }
}
