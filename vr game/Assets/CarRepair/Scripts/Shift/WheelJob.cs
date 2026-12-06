using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Ticket #3: Ashford64 Commercial Service Edition — Real 57-part VehicleLift.fbx hydraulic lift
    /// + 7,660-poly Rear Wheel Removal + 2-Bolt Floating Brake Caliper & Ceramic Pad Disassembly
    /// + Floor Cradle Bubble Leak Test, Valve Core & Handheld Pneumatic Inflator Gun (240 kPa)
    /// + Hinged Rear Trunk (BootMoving) Inner Felt Cover Disassembly & Right Tail-Lamp Socket Repair.
    /// Unified smart ratchet, translucent fit ghosts, and zero part snap-back!
    /// </summary>
    public sealed class WheelJob : FleetFixture
    {
        enum WheelPlace { Hub, Cradle, Loose }

        const float LiftWorkHeight = .58f;

        AshfordServiceCar car;
        AshfordBodyAccess bodyAccess;
        Vector3 carBasePos;

        // Real VehicleLift.fbx + 4 dynamic telescoping yellow arms
        Transform realLiftRoot;
        GameObject bakedLiftFixed;
        bool restoreLiftActive, restoreBakedLiftActive;
        readonly List<(MeshRenderer r, bool wasEnabled)> toggledLiftRenderers = new List<(MeshRenderer, bool)>();
        readonly List<(Transform t, Vector3 baseWorldPos)> movingLiftParts = new List<(Transform, Vector3)>();
        float liftHeight, liftDemand;
        Transform liftUpBtn, liftDownBtn;
        TextMeshPro liftReadout;
        AudioSource liftPumpAudio;
        AudioClip liftPumpClip;

        // Unified ratchet fastener list (4 wheel lugs + 2 caliper guide pins + 1 trunk trim nut)
        readonly WheelPressureTest pressureTest = new WheelPressureTest();
        readonly SocketFastener[] lugs = new SocketFastener[4];
        readonly SocketFastener[] caliperBolts = new SocketFastener[2];
        SocketFastener trunkCoverBolt;
        readonly List<SocketFastener> activeFasteners = new List<SocketFastener>();
        SocketFastener engagedFastener;
        readonly RatchetStroke pawl = new RatchetStroke();
        PartAudio boltAudio;
        Mesh lugHexMesh;

        // Rear-right wheel & floor cradle
        Transform axle, wheel, stem, visibleCore, cradleSeat, spinStepBtn;
        WorkshopGrab tyreGrab;
        PartFitGhost wheelCradleGhost, wheelHubGhost;
        WheelPlace wheelPlace = WheelPlace.Hub;
        float wheelSpinAngle;
        GameObject wetFilm, oldCoreVisual;
        readonly Transform[] bubbles = new Transform[6];
        float bubbleTime;
        AudioSource leakHissAudio;
        AudioClip leakHissClip;

        // 2-Bolt Brake Caliper & Pads (BrakeHubAssembly.fbx)
        Transform caliperHinge, padSeat, padUsedSlot, padNewSlot;
        Quaternion caliperBaseLocalRot = Quaternion.identity;
        Vector3 caliperSwingAxis = Vector3.right;
        float caliperOpenSign = -1f;
        GameObject caliperFlipBtn;
        WorkshopGrab wornPadGrab, newPadGrab;
        PartFitGhost padGhost;
        bool caliperSwungOpen, wornPadExtracted, padSwapped, brakesSecured;

        // Trunk / Rear Tail-Lamp Disassembly (BootMoving + TrunkTailLampAssembly.fbx)
        Transform trunkCoverSeat, trunkCoverRest, tailBulbSeat, tailBulbUsedSlot, tailBulbNewSlot;
        GameObject tailPlugBtn;
        Renderer leftTailLensGlow, rightTailLensGlow;
        Light leftTailSpot, rightTailSpot;
        WorkshopGrab trunkCoverGrab, oldTailBulbGrab, newTailBulbGrab;
        PartFitGhost trunkCoverGhost, tailBulbGhost;
        bool trunkCoverRemoved, trunkCoverRefitted = true;
        bool tailPlugged = true, oldTailBulbExtracted, newTailBulbInstalled, tailLampRepaired;

        // Cart tools: leak bottle, core driver, new core sleeve, handheld pneumatic inflator gun
        Transform bottleRest, driverRest, spareCoreRest, inflatorRest;
        Transform fluidTip, driverTip, inflatorChuckTip, inflatorNeedle;
        TextMeshPro inflatorDigitalReadout;
        WorkshopGrab bottleGrab, driverGrab, spareCoreGrab, inflatorGrab;
        GameObject spareCoreCarrier;
        AudioSource inflateAirAudio;
        bool fluidTouching, coreEngaged;
        float inflateVisualKpa;
        Vector3 prevDriverRadial;
        float coreTurnAccum;
        int trackingEpoch = -1;
        bool celebratedBubble, celebratedCore, celebratedSeal, celebratedInflate, celebratedBrakes, verified;

        bool LiftMoving => Mathf.Abs(liftHeight - liftDemand) > .001f;
        bool LiftAtWork => !LiftMoving && Mathf.Abs(liftHeight - LiftWorkHeight) < .01f;
        bool LiftAtFloor => !LiftMoving && liftHeight < .01f;

        bool AllLugs(int depth)
        {
            for (int i = 0; i < lugs.Length; i++)
                if (lugs[i] == null || lugs[i].Steps != depth) return false;
            return true;
        }

        bool AllCaliperBolts(int depth)
        {
            for (int i = 0; i < caliperBolts.Length; i++)
                if (caliperBolts[i] == null || caliperBolts[i].Steps != depth) return false;
            return true;
        }

        bool ValveAccessible => wheelPlace == WheelPlace.Cradle && !tyreGrab.Held && stem && (stem.position.y - wheel.position.y > .06f);

        public AshfordServiceCar Car => car;
        public bool LiftRaised => LiftAtWork;
        public bool BrakesDone => brakesSecured;
        public bool TyreDone => pressureTest.Passed;
        public bool TailLampDone => tailLampRepaired;
        public bool Verified => verified;

        public override bool ShowBenchInspection => false;
        public override bool CanTravel => !LiftMoving &&
            !AnyHeld(tyreGrab, wornPadGrab, newPadGrab, trunkCoverGrab, oldTailBulbGrab, newTailBulbGrab,
                     bottleGrab, driverGrab, spareCoreGrab, inflatorGrab);

        static bool AnyHeld(params WorkshopGrab[] items)
        {
            for (int i = 0; i < items.Length; i++)
                if (items[i] && items[i].Held) return true;
            return false;
        }

        public override Transform InspectTarget => !tailLampRepaired && LiftAtFloor && brakesSecured && pressureTest.Passed
            ? tailBulbSeat
            : (wheelPlace == WheelPlace.Hub ? axle : wheel);

        public override Transform HintAnchor
        {
            get
            {
                if (!car || LiftMoving) return null;
                bool underbodyDone = brakesSecured && pressureTest.Passed;
                // 1. Raise lift & remove wheel
                if (!underbodyDone && !LiftAtWork && wheelPlace == WheelPlace.Hub) return liftUpBtn;
                if (!underbodyDone && wheelPlace == WheelPlace.Hub)
                {
                    if (tyreGrab.Held) return cradleSeat;
                    for (int i = 0; i < lugs.Length; i++)
                        if (lugs[i].Steps > 0) return lugs[i].Socket;
                    return wheel;
                }
                if (wheelPlace == WheelPlace.Loose) return tyreGrab.Held ? cradleSeat : wheel;
                // 2. Service 2-bolt brake caliper & ceramic pad
                if (!brakesSecured)
                {
                    if (!caliperSwungOpen && !padSwapped)
                    {
                        for (int i = 0; i < caliperBolts.Length; i++)
                            if (caliperBolts[i].Steps > 0) return caliperBolts[i].Socket;
                        return caliperFlipBtn.transform;
                    }
                    if (!wornPadExtracted) return wornPadGrab.transform;
                    if (!padSwapped) return newPadGrab.Held ? padSeat : newPadGrab.transform;
                    if (caliperSwungOpen) return caliperFlipBtn.transform;
                    for (int i = 0; i < caliperBolts.Length; i++)
                        if (caliperBolts[i].Steps < 2) return caliperBolts[i].Socket;
                }
                // 3. Service tyre on floor cradle
                if (!pressureTest.Passed)
                {
                    if (wheelPlace != WheelPlace.Cradle) return cradleSeat;
                    if (!ValveAccessible) return spinStepBtn;
                    if (!pressureTest.ValveBubbles && !pressureTest.Replaced)
                        return bottleGrab.Held ? stem : bottleGrab.transform;
                    if (!pressureTest.EmptyStem && !pressureTest.Replaced)
                    {
                        if (pressureTest.Pressure > 2f)
                            return inflatorGrab.Held ? stem : inflatorGrab.transform;
                        return driverGrab.Held ? stem : driverGrab.transform;
                    }
                    if (pressureTest.EmptyStem)
                        return spareCoreGrab.Held ? stem : spareCoreGrab.transform;
                    if (pressureTest.Pressure < WheelPressureTest.TargetKpa - 3f)
                        return inflatorGrab.Held ? stem : inflatorGrab.transform;
                    return bottleGrab.Held ? stem : bottleGrab.transform;
                }
                // 4. Refit wheel, torque 4 lugs & lower lift
                if (wheelPlace != WheelPlace.Hub) return tyreGrab.Held ? axle : wheel;
                for (int i = 0; i < lugs.Length; i++)
                    if (lugs[i].Steps < 2) return lugs[i].Socket;
                if (!LiftAtFloor) return liftDownBtn;
                // 5. Open rear trunk, remove felt trim & replace right tail-lamp bulb socket!
                if (!tailLampRepaired)
                {
                    if (!bodyAccess.BootOpen) return bodyAccess.BootHandle;
                    if (!trunkCoverRemoved)
                        return trunkCoverBolt.Steps > 0 ? trunkCoverBolt.Socket : trunkCoverGrab.transform;
                    if (!oldTailBulbExtracted)
                        return tailPlugged ? tailPlugBtn.transform : oldTailBulbGrab.transform;
                    if (!newTailBulbInstalled)
                        return newTailBulbGrab.Held ? tailBulbSeat : newTailBulbGrab.transform;
                    if (!tailPlugged) return tailPlugBtn.transform;
                    if (!trunkCoverRefitted)
                        return trunkCoverGrab.Held ? trunkCoverSeat : trunkCoverGrab.transform;
                    return trunkCoverBolt.Socket;
                }
                if (bodyAccess.BootOpen) return bodyAccess.BootHandle;
                return null;
            }
        }

        protected override string ActionText(Transform target)
        {
            if (!target) return "";
            if (target == liftUpBtn) return WorkshopLocale.Tr("Press UP to raise lift", "按「升起」举升车辆");
            if (target == liftDownBtn) return WorkshopLocale.Tr("Press DOWN to lower car", "按「降落」四轮落地");
            if (bodyAccess && target == bodyAccess.BootHandle) return bodyAccess.BootOpen
                ? WorkshopLocale.Tr("Close rear trunk lid", "关上后备箱盖")
                : WorkshopLocale.Tr("Open rear trunk lid", "掀开后备箱盖");
            if (target == wheel) return wheelPlace == WheelPlace.Hub
                ? WorkshopLocale.Tr("Lift rear wheel off hub", "取下右后车轮")
                : WorkshopLocale.Tr("Carry wheel back to hub", "抱起车轮装回轮毂");
            if (target == cradleSeat) return WorkshopLocale.Tr("Seat wheel on floor cradle", "放入车旁轮胎检修架");
            if (target == axle) return WorkshopLocale.Tr("Seat wheel onto green hub guide", "对准绿虚影装回轮毂");
            if (target == spinStepBtn) return WorkshopLocale.Tr("Rotate valve to top", "旋转轮胎让气门嘴朝上");
            for (int i = 0; i < caliperBolts.Length; i++)
                if (caliperBolts[i] != null && target == caliperBolts[i].Socket)
                    return !padSwapped
                        ? WorkshopLocale.Tr("Unbolt caliper guide pin (Ratchet)", "棘轮松开卡钳导向销")
                        : WorkshopLocale.Tr("Torque caliper guide pin (Ratchet)", "棘轮拧紧卡钳导向销");
            if (caliperFlipBtn && target == caliperFlipBtn.transform) return caliperSwungOpen
                ? WorkshopLocale.Tr("Close red brake caliper", "合回红色制动卡钳")
                : WorkshopLocale.Tr("Pull brake caliper open", "向外掀开红色制动卡钳");
            if (wornPadGrab && target == wornPadGrab.transform) return WorkshopLocale.Tr("Pull out worn brake pad", "拔出磨损旧刹车片");
            if (newPadGrab && target == newPadGrab.transform) return WorkshopLocale.Tr("Take new ceramic pad", "拿起新陶瓷刹车片");
            if (target == padSeat) return WorkshopLocale.Tr("Seat into green caliper slot", "对准绿虚影卡入新刹车片");
            if (trunkCoverBolt != null && target == trunkCoverBolt.Socket) return !trunkCoverRemoved
                ? WorkshopLocale.Tr("Unscrew trunk lamp cover (Ratchet)", "棘轮松开尾灯检修内衬螺母")
                : WorkshopLocale.Tr("Tighten trunk lamp cover (Ratchet)", "棘轮拧紧尾灯检修内衬螺母");
            if (trunkCoverGrab && target == trunkCoverGrab.transform) return !trunkCoverRemoved
                ? WorkshopLocale.Tr("Pull off felt lamp cover", "取下毛毡尾灯检修盖")
                : WorkshopLocale.Tr("Take felt lamp cover", "拿起毛毡尾灯检修盖");
            if (target == trunkCoverSeat) return WorkshopLocale.Tr("Refit felt lamp cover", "扣回毛毡尾灯检修盖");
            if (tailPlugBtn && target == tailPlugBtn.transform) return tailPlugged
                ? WorkshopLocale.Tr("Unplug tail-lamp connector", "拔下尾灯 3 针插头")
                : WorkshopLocale.Tr("Reconnect tail-lamp plug", "插回尾灯 3 针插头");
            if (oldTailBulbGrab && target == oldTailBulbGrab.transform) return WorkshopLocale.Tr("Pull burnt tail bulb holder", "拔出烧蚀旧尾灯座");
            if (newTailBulbGrab && target == newTailBulbGrab.transform) return WorkshopLocale.Tr("Take fresh tail bulb holder", "拿起全新尾灯灯泡座");
            if (target == tailBulbSeat) return WorkshopLocale.Tr("Insert into tail-lamp port", "对准绿虚影装入新尾灯座");
            if (bottleGrab && target == bottleGrab.transform) return WorkshopLocale.Tr("Take leak fluid bottle", "拿起肥皂水检漏液");
            if (driverGrab && target == driverGrab.transform) return WorkshopLocale.Tr("Take valve core driver", "拿起气门芯拆装起子");
            if (spareCoreGrab && target == spareCoreGrab.transform) return WorkshopLocale.Tr("Take new brass core", "拿起新黄铜气门芯");
            if (inflatorGrab && target == inflatorGrab.transform) return pressureTest.Replaced
                ? WorkshopLocale.Tr("Take pneumatic inflator gun", "拿起手持气动充气枪")
                : WorkshopLocale.Tr("Vent pressure (Inflator/Stem)", "用充气枪放气归零");
            if (target == stem)
            {
                if (pressureTest.EmptyStem) return WorkshopLocale.Tr("Insert new brass core", "装入新气门芯");
                if (!pressureTest.ValveBubbles && !pressureTest.Replaced) return WorkshopLocale.Tr("Dab leak fluid on valve", "涂抹检漏液查冒泡");
                if (!pressureTest.Replaced && pressureTest.Pressure > 2f) return WorkshopLocale.Tr("Trigger near stem to vent", "靠近气门嘴按扳机放气");
                if (!pressureTest.Replaced) return WorkshopLocale.Tr("Twist to unscrew old core", "旋出旧气门芯");
                if (pressureTest.Pressure < WheelPressureTest.TargetKpa - 3f) return WorkshopLocale.Tr("Hold Trigger to fill 240 kPa", "扣住扳机充气至 240 kPa");
                return WorkshopLocale.Tr("Re-dab valve to verify seal", "补涂检漏液确认无气泡");
            }
            return (brakesSecured && pressureTest.Passed)
                ? WorkshopLocale.Tr("Tighten lug nut (Ratchet)", "棘轮拧紧轮毂螺母")
                : WorkshopLocale.Tr("Loosen lug nut (Ratchet)", "棘轮松开轮毂螺母");
        }

        public string NextGoalSummary()
        {
            int done = (brakesSecured ? 1 : 0) +
                       (pressureTest.Replaced ? 1 : 0) +
                       (pressureTest.Passed ? 1 : 0) +
                       (tailLampRepaired ? 1 : 0) +
                       (verified ? 1 : 0);
            if (verified)
                return WorkshopLocale.Tr("✓ 5/5 DONE — Press HAND OVER below", "✓ 5/5 全部完成 — 点击下方「交车」结账");
            if (!LiftAtWork && wheelPlace == WheelPlace.Hub && (!brakesSecured || !pressureTest.Passed))
                return WorkshopLocale.Tr($"[{done}/5] Operate two-post lift to raise car (or open trunk first)", $"[{done}/5] 操作双柱举升机升车（也可先去车尾修尾灯）");
            if (wheelPlace == WheelPlace.Hub && (!brakesSecured || !pressureTest.Passed))
                return WorkshopLocale.Tr($"[{done}/5] Undo 4 lugs & place rear wheel onto floor cradle", $"[{done}/5] 拆下 4 颗螺母，将右后轮放到车旁落地胎架");
            if (!brakesSecured)
                return WorkshopLocale.Tr($"[{done}/5] Rear hub: unbolt BOTH guide pins, open caliper & swap pad", $"[{done}/5] 右后轮毂：松开上下 2 颗导向销，掀红卡钳换新陶瓷片");
            if (!pressureTest.Passed)
                return WorkshopLocale.Tr($"[{done}/5] Floor cradle: leak-test, swap valve core & inflate 240 kPa", $"[{done}/5] 车旁胎架：查漏换气门芯并气动枪充至 240 kPa");
            if (wheelPlace != WheelPlace.Hub || !AllLugs(2) || !LiftAtFloor)
                return WorkshopLocale.Tr($"[{done}/5] Refit wheel, torque 4 lugs & lower lift to floor", $"[{done}/5] 装回车轮拧紧 4 颗螺母，降下举升机落地");
            if (!tailLampRepaired)
                return WorkshopLocale.Tr($"[{done}/5] Rear trunk: open boot, unbolt inner felt cover & fix right tail lamp", $"[{done}/5] 车尾后备箱：掀盖拆右侧内衬护板，更换右尾灯座");
            return WorkshopLocale.Tr($"[{done}/5] Close rear trunk lid to finish", $"[{done}/5] 关上后备箱盖完成交检");
        }

        public override void Begin(WorkshopShift owner, bool guided)
        {
            shift = owner;
            car = shift.FirstCar;
            if (!car)
            {
                Debug.LogError("WheelJob requires the studio-grade AshfordServiceCar instance.");
                return;
            }
            car.ApplyTrimVariant(2);
            AddCommercialServiceStripes();
            carBasePos = car.Frame.position;

            bodyAccess = gameObject.AddComponent<AshfordBodyAccess>();
            bodyAccess.Build(car, shift, enableHood: false, enableCabinSeats: false, enableBoot: true);
            bodyAccess.Changed += Refresh;

            boltAudio = car.GetComponent<PartAudio>();
            lugHexMesh = MechanicalHardware.MakeHexHead();

            BindRealHydraulicLift();
            BuildAudio();
            BuildHubAndBrakes();
            BuildFloorWheelCradle();
            BuildWheelAndValve();
            BuildTrunkTailLampService();
            BuildCartTools();
            WorkshopLocale.Changed += Refresh;
            Refresh();
        }

        void AddCommercialServiceStripes()
        {
            foreach (float sx in new[] { -.815f, .815f })
            {
                var stripe = Box(car.Frame, "Service stripe " + (sx > 0 ? "R" : "L"),
                    new Vector3(sx, .66f, -.05f), new Vector3(.006f, .042f, 2.75f), Amber);
                stripe.GetComponent<Collider>().enabled = false;
                stripe.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SafetyOrange;
            }
        }

        void BindRealHydraulicLift()
        {
            realLiftRoot = shift.Cart && shift.Cart.parent ? shift.Cart.parent.Find("VehicleLift") : null;
            Transform controlHost = null;
            if (realLiftRoot)
            {
                restoreLiftActive = realLiftRoot.gameObject.activeSelf;
                realLiftRoot.gameObject.SetActive(true);
                RestoreLegacyLiftMasts();

                var baked = realLiftRoot.Find("Combined Workshop lift fixed hardware");
                if (baked)
                {
                    bakedLiftFixed = baked.gameObject;
                    restoreBakedLiftActive = bakedLiftFixed.activeSelf;
                    bakedLiftFixed.SetActive(false);
                }

                foreach (var t in realLiftRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (!t || t == realLiftRoot || (bakedLiftFixed && t.IsChildOf(bakedLiftFixed.transform))) continue;
                    t.gameObject.SetActive(true);
                    var mr = t.GetComponent<MeshRenderer>();
                    string n = t.name;
                    bool isArmPart = n.StartsWith("Arm sleeve") || n.StartsWith("Telescoping arm") ||
                                     n.StartsWith("Adjuster") || n.StartsWith("Pad carrier") || n.StartsWith("Lift pad");
                    if (isArmPart)
                    {
                        if (mr && mr.enabled)
                        {
                            toggledLiftRenderers.Add((mr, true));
                            mr.enabled = false;
                        }
                        continue;
                    }
                    if (mr && !mr.enabled)
                    {
                        toggledLiftRenderers.Add((mr, false));
                        mr.enabled = true;
                    }
                    if (n.StartsWith("Carriage") || n.StartsWith("Swing pivot"))
                    {
                        movingLiftParts.Add((t, t.position));
                    }
                    else if (n == "Control housing")
                    {
                        controlHost = t;
                    }
                }
                BuildDynamicLiftArms(realLiftRoot);
            }

            Transform panelAnchor;
            if (controlHost)
            {
                panelAnchor = Own(realLiftRoot, "Hydraulic lift controls", Vector3.zero);
                var b = controlHost.GetComponent<Renderer>() ? controlHost.GetComponent<Renderer>().bounds : new Bounds(controlHost.position, Vector3.one * .2f);
                Vector3 outward = b.center.x < carBasePos.x ? Vector3.left : Vector3.right;
                panelAnchor.position = new Vector3(b.center.x + outward.x * (b.extents.x + .035f), Mathf.Clamp(b.center.y - .13f, .96f, 1.15f), b.center.z);
                panelAnchor.rotation = Quaternion.LookRotation(-outward, Vector3.up);
            }
            else
            {
                panelAnchor = Own(shift.Bay, "Hydraulic lift controls", new Vector3(1.58f, 1.08f, 0f));
                panelAnchor.localRotation = Quaternion.Euler(0f, -90f, 0f);
            }

            var plate = Box(panelAnchor, "Control faceplate", new Vector3(0, 0, .008f), new Vector3(.23f, .25f, .022f), Iron);
            plate.GetComponent<Collider>().enabled = false;
            plate.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            plate.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

            liftReadout = Text(panelAnchor, "0 cm", new Vector3(0, .084f, -.009f), .020f);
            liftReadout.color = Amber;
            WorkshopLocale.Apply(liftReadout);

            var upGo = Key(panelAnchor, "Raise hydraulic lift", new Vector3(0, .016f, -.016f), new Vector3(.165f, .052f, .024f), Amber, () => CommandLift(LiftWorkHeight));
            upGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            upGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SafetyOrange;
            upGo.GetComponent<BoxCollider>().isTrigger = true;
            var upPush = upGo.GetComponent<WorkshopPushButton>();
            upPush.MaxRayDistance = 2.8f;
            upPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Raise hydraulic lift", "扳机 · 升起双柱举升机");
            var upLbl = Text(panelAnchor, WorkshopLocale.Tr("UP  RAISE", "升起举升机"), new Vector3(0, .016f, -.031f), .017f);
            upLbl.color = Color.white;
            upLbl.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(upLbl);
            liftUpBtn = upGo.transform;

            var dnGo = Key(panelAnchor, "Lower hydraulic lift", new Vector3(0, -.058f, -.016f), new Vector3(.165f, .052f, .024f), Teal, () => CommandLift(0f));
            dnGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            dnGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            dnGo.GetComponent<BoxCollider>().isTrigger = true;
            var dnPush = dnGo.GetComponent<WorkshopPushButton>();
            dnPush.MaxRayDistance = 2.8f;
            dnPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Lower car to floor", "扳机 · 降下举升机落地");
            var dnLbl = Text(panelAnchor, WorkshopLocale.Tr("DOWN  LOWER", "降落落地"), new Vector3(0, -.058f, -.031f), .017f);
            dnLbl.color = Color.white;
            dnLbl.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(dnLbl);
            liftDownBtn = dnGo.transform;
        }

        void BuildDynamicLiftArms(Transform liftRoot)
        {
            var armsHost = Own(liftRoot, "Dynamic hydraulic lift arms", Vector3.zero);
            var liftYellow = WorkshopProps.Finish(new Color32(216, 174, 44, 255));
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1f, 1f })
                {
                    Vector3 pivotPos = new Vector3(sx * 1.24f, .105f, sz * .085f);
                    Vector3 padPos = new Vector3(sx * .68f, .105f, sz * .74f);
                    Vector3 span = padPos - pivotPos;
                    float len = span.magnitude;
                    var arm = Node(armsHost, $"HydraulicArm_{(sx > 0 ? "R" : "L")}_{(sz > 0 ? "F" : "R")}", pivotPos);
                    arm.localRotation = Quaternion.LookRotation(span.normalized, Vector3.up);

                    var knuckle = WorkshopProps.Cylinder(arm, "PivotKnuckle", Vector3.zero, new Vector3(.085f, .052f, .085f), Amber);
                    knuckle.GetComponent<Collider>().enabled = false;
                    knuckle.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var outer = Box(arm, "OuterSleeve", new Vector3(0f, 0f, len * .30f), new Vector3(.092f, .072f, len * .56f), Amber);
                    outer.GetComponent<Collider>().enabled = false;
                    outer.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                    outer.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var inner = Box(arm, "InnerSlide", new Vector3(0f, 0f, len * .72f), new Vector3(.068f, .054f, len * .56f), Amber);
                    inner.GetComponent<Collider>().enabled = false;
                    inner.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                    inner.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var stemPost = WorkshopProps.Cylinder(arm, "PadAdjuster", new Vector3(0f, .058f, len), new Vector3(.042f, .058f, .042f), Iron);
                    stemPost.GetComponent<Collider>().enabled = false;
                    stemPost.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

                    var pad = WorkshopProps.Cylinder(arm, "RubberLiftPad", new Vector3(0f, .112f, len), new Vector3(.135f, .018f, .135f), Recess);
                    pad.GetComponent<Collider>().enabled = false;
                    pad.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
                }
            }
            movingLiftParts.Add((armsHost, armsHost.position));
        }

        void BuildAudio()
        {
            const int rate = 22050;
            var rng = new System.Random(733);
            var pData = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float t = (float)i / rate;
                pData[i] = .11f * Mathf.Sin(2f * Mathf.PI * 112f * t) + .05f * Mathf.Sin(2f * Mathf.PI * 224f * t) + ((float)rng.NextDouble() - .5f) * .025f;
            }
            liftPumpClip = AudioClip.Create("HydraulicLiftPump", rate, 1, rate, false);
            liftPumpClip.SetData(pData, 0);
            liftPumpAudio = Own(shift.Bay, "Lift pump audio", new Vector3(-1.35f, 1.1f, 0f)).gameObject.AddComponent<AudioSource>();
            liftPumpAudio.clip = liftPumpClip;
            liftPumpAudio.loop = true;
            liftPumpAudio.playOnAwake = false;
            liftPumpAudio.spatialBlend = 1f;
            liftPumpAudio.volume = 0f;
            liftPumpAudio.Play();

            var hData = new float[rate];
            float lp = 0f;
            for (int i = 0; i < rate; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp += .32f * (w - lp);
                hData[i] = (w - lp) * .30f;
            }
            leakHissClip = AudioClip.Create("TyreAirHiss", rate, 1, rate, false);
            leakHissClip.SetData(hData, 0);
        }

        void BuildHubAndBrakes()
        {
            Vector3 rrLocal = car.HasPart("WheelRR")
                ? car.Frame.InverseTransformPoint(car.Part("WheelRR").GetComponent<Renderer>().bounds.center)
                : new Vector3(.780f, .310f, -1.340f);
            axle = Own(car.Frame, "Right rear axle hub", rrLocal);

            for (int i = 0; i < lugs.Length; i++)
            {
                float ang = (i * 90f + 45f) * Mathf.Deg2Rad;
                Vector3 lp = new Vector3(.088f, .068f * Mathf.Cos(ang), .068f * Mathf.Sin(ang));
                var lug = new SocketFastener(axle, "Wheel lug " + (i + 1), lp, new MechanicalBolt(true, OnLugChanged));
                lug.Socket.localRotation = Quaternion.Euler(0f, 0f, -90f);
                lug.Head.GetComponent<MeshFilter>().sharedMesh = lugHexMesh;
                lug.AllowsTurn = loosen => LiftAtWork && wheelPlace == WheelPlace.Hub && !tyreGrab.Held;
                lugs[i] = lug;
                activeFasteners.Add(lug);
            }

            // 3 o'clock ventilated brake rotor + 2-bolt red floating caliper + removable brake pads!
            var brakeRoot = Own(axle, "Rear brake assembly", new Vector3(-.018f, 0f, 0f));
            brakeRoot.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var fbx = OverhaulPartLibrary.Spawn("BrakeHubAssembly", brakeRoot, Vector3.zero, Quaternion.identity);
            Transform wornPadVisual = null, newPadVisual = null, guideUpperVisual = null, guideLowerVisual = null, calBodyVisual = null;
            Vector3 padLocalPos = new Vector3(.012f, .012f, .122f);
            Vector3 upperBoltPos = new Vector3(.026f, .092f, .135f);
            Vector3 lowerBoltPos = new Vector3(.026f, -.048f, .125f);
            if (fbx)
            {
                caliperHinge = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperHingePivot");
                wornPadVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "WornBrakePad");
                newPadVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "NewBrakePad");
                guideUpperVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperGuideBolt");
                guideLowerVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperGuideBoltLower");
                calBodyVisual = OverhaulPartLibrary.FindDeep(fbx.transform, "CaliperBodyOuter");
                if (wornPadVisual) wornPadVisual.SetParent(null, false);
                if (newPadVisual) newPadVisual.SetParent(null, false);
                if (calBodyVisual && calBodyVisual.GetComponent<Renderer>())
                {
                    Vector3 calLocal = axle.InverseTransformPoint(calBodyVisual.GetComponent<Renderer>().bounds.center);
                    padLocalPos = new Vector3(.012f, calLocal.y, calLocal.z - .012f);
                }
                if (guideUpperVisual)
                {
                    var gmr = guideUpperVisual.GetComponent<Renderer>();
                    upperBoltPos = axle.InverseTransformPoint(gmr ? gmr.bounds.center : guideUpperVisual.position);
                    upperBoltPos.x = Mathf.Max(upperBoltPos.x, .026f);
                    guideUpperVisual.gameObject.SetActive(false);
                }
                if (guideLowerVisual)
                {
                    var gmr2 = guideLowerVisual.GetComponent<Renderer>();
                    lowerBoltPos = axle.InverseTransformPoint(gmr2 ? gmr2.bounds.center : guideLowerVisual.position);
                    lowerBoltPos.x = Mathf.Max(lowerBoltPos.x, .026f);
                    guideLowerVisual.gameObject.SetActive(false);
                }
                if (caliperHinge)
                {
                    caliperBaseLocalRot = caliperHinge.localRotation;
                    caliperSwingAxis = caliperHinge.InverseTransformDirection(axle.right).normalized;
                    Vector3 bodyCenter = calBodyVisual && calBodyVisual.GetComponent<Renderer>()
                        ? calBodyVisual.GetComponent<Renderer>().bounds.center
                        : caliperHinge.position + Vector3.up * .07f;
                    Vector3 radialFromHub = Vector3.ProjectOnPlane(bodyCenter - axle.position, axle.right);
                    Vector3 pivotToBody = bodyCenter - caliperHinge.position;
                    caliperOpenSign = Vector3.Dot(Vector3.Cross(axle.right, pivotToBody), radialFromHub) >= 0f ? 1f : -1f;
                }
            }
            if (!caliperHinge)
            {
                var rotor = Disc(brakeRoot, "Fallback rotor", Vector3.zero, .31f, .028f, Alloy);
                rotor.transform.localRotation = Quaternion.Euler(0, 0, 90);
                rotor.GetComponent<Collider>().enabled = false;
                rotor.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.ChromeSteel;
                caliperHinge = Node(brakeRoot, "Fallback caliper hinge", new Vector3(0f, -.02f, .14f));
                caliperBaseLocalRot = caliperHinge.localRotation;
                caliperSwingAxis = Vector3.right;
                caliperOpenSign = -1f;
                var calBody = Box(caliperHinge, "Fallback red caliper", new Vector3(.01f, .068f, -.016f), new Vector3(.068f, .128f, .072f), Red);
                calBody.GetComponent<Collider>().enabled = false;
                calBody.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.CaliperRed;
            }

            // 2 ratchet-operable caliper guide pin bolts (upper & lower ears!)
            Vector3[] pinCoords = { upperBoltPos, lowerBoltPos };
            for (int i = 0; i < 2; i++)
            {
                var cb = new SocketFastener(axle, "Caliper guide pin " + (i + 1), pinCoords[i],
                    new MechanicalBolt(true, OnCaliperBoltChanged));
                cb.Socket.localRotation = Quaternion.Euler(0f, 0f, -90f);
                cb.Head.GetComponent<MeshFilter>().sharedMesh = lugHexMesh;
                cb.AllowsTurn = loosen => wheelPlace != WheelPlace.Hub && !caliperSwungOpen && (loosen ? !padSwapped : padSwapped);
                caliperBolts[i] = cb;
                activeFasteners.Add(cb);
            }

            Vector3 flipLocal = calBodyVisual && calBodyVisual.GetComponent<Renderer>()
                ? caliperHinge.InverseTransformPoint(calBodyVisual.GetComponent<Renderer>().bounds.center)
                : new Vector3(.02f, .068f, -.015f);
            var flipNode = Node(caliperHinge, "Caliper flip handle", flipLocal);
            flipNode.gameObject.SetActive(false);
            var flipCol = flipNode.gameObject.AddComponent<BoxCollider>();
            flipCol.size = new Vector3(.10f, .15f, .11f);
            flipCol.isTrigger = true;
            var flipBtn = WorkshopProps.Button(flipNode.gameObject, ToggleCaliperSwing);
            flipBtn.MaxRayDistance = 1.95f;
            flipBtn.PromptProvider = () => caliperSwungOpen
                ? WorkshopLocale.Tr("Trigger · Close brake caliper", "扳机 · 合回红色卡钳")
                : WorkshopLocale.Tr("Trigger · Pull brake caliper open", "扳机 · 掀开红色卡钳");
            flipBtn.colliders.Clear();
            flipBtn.colliders.Add(flipCol);
            flipNode.gameObject.SetActive(true);
            caliperFlipBtn = flipNode.gameObject;

            padSeat = Node(axle, "Brake pad carrier seat", padLocalPos);
            padSeat.localRotation = Quaternion.identity;

            float surface = CartSurfaceY();
            padUsedSlot = Own(shift.Cart, "Used brake pad slot", new Vector3(-.22f, surface + .022f, .24f));
            padUsedSlot.localRotation = Quaternion.Euler(0f, 0f, 90f);
            padNewSlot = Own(shift.Cart, "New brake pad slot", new Vector3(.06f, surface + .022f, .24f));
            padNewSlot.localRotation = Quaternion.Euler(0f, 0f, 90f);
            AddCartSlotMarker(shift.Cart, new Vector3(-.22f, surface + .002f, .24f), .15f, .13f, WorkshopLocale.Tr("OLD PAD", "旧刹车片"));
            AddCartSlotMarker(shift.Cart, new Vector3(.06f, surface + .002f, .24f), .15f, .13f, WorkshopLocale.Tr("NEW PAD", "新陶瓷片"));

            wornPadGrab = CreatePadGrab("Worn brake pad", padSeat, wornPadVisual, worn: true, ReleaseWornPad);
            wornPadGrab.AllowRayGrab = true;
            wornPadGrab.MaxRayGrabDistance = 1.85f;
            wornPadGrab.CanGrab = () => wornPadExtracted || (wheelPlace != WheelPlace.Hub && caliperSwungOpen);
            wornPadGrab.LockedPrompt = WorkshopLocale.Tr("Unbolt both caliper guide pins & swing caliper open first", "请先松开上下 2 颗卡钳导向销并掀开红卡钳");

            newPadGrab = CreatePadGrab("New ceramic brake pad", padNewSlot, newPadVisual, worn: false, ReleaseNewPad);
            newPadGrab.AllowRayGrab = true;
            newPadGrab.MaxRayGrabDistance = 1.85f;
            newPadGrab.CanGrab = () => !brakesSecured && (!padSwapped || caliperSwungOpen);
            padGhost = new PartFitGhost(padSeat, newPadGrab.transform);
        }

        WorkshopGrab CreatePadGrab(string title, Transform home, Transform fbxVisual, bool worn, System.Action<WorkshopGrab> onRelease)
        {
            var root = Own(home, title, Vector3.zero);
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(.042f, .118f, .068f);
            if (fbxVisual)
            {
                fbxVisual.SetParent(root, false);
                fbxVisual.localPosition = Vector3.zero;
                fbxVisual.localRotation = Quaternion.identity;
                var renderers = fbxVisual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    Vector3 localOffset = root.InverseTransformPoint(b.center);
                    fbxVisual.localPosition -= localOffset;
                }
            }
            else
            {
                var p = Box(root, "Pad visual", Vector3.zero, new Vector3(worn ? .012f : .022f, .105f, .052f), worn ? Recess : Teal);
                p.GetComponent<Collider>().enabled = false;
                p.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.WornPadMat : OverhaulPartLibrary.NewCeramicPadMat;
            }
            return Pickable(root, col, onRelease);
        }

        void BuildFloorWheelCradle()
        {
            Vector3 cradleWorld = car.Point(new Vector3(1.75f, 0f, -2.02f));
            cradleWorld.y = 0f;
            var cradleRoot = Own(shift.Bay, "Floor wheel service cradle", Vector3.zero);
            cradleRoot.SetPositionAndRotation(cradleWorld, Quaternion.LookRotation(-car.Frame.right, Vector3.up) * Quaternion.Euler(0f, -22f, 0f));
            var fbx = OverhaulPartLibrary.Spawn("FloorWheelCradle", cradleRoot, Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
            if (!fbx)
            {
                Box(cradleRoot, "Cradle base", new Vector3(0, .03f, 0), new Vector3(.62f, .06f, .34f), Iron).GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
                foreach (float sx in new[] { -.24f, .24f })
                    Box(cradleRoot, "Cradle upright", new Vector3(sx, .16f, 0), new Vector3(.04f, .26f, .26f), Teal).GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            }

            cradleSeat = Node(cradleRoot, "Cradle wheel seat", new Vector3(0f, .465f, -.01f));
            cradleSeat.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var spinGo = Key(cradleRoot, "Spin wheel on rollers", new Vector3(.30f, .30f, -.14f), new Vector3(.095f, .048f, .032f), Teal, SpinCradleWheel);
            spinGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            spinGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            spinGo.GetComponent<BoxCollider>().isTrigger = true;
            var spinPush = spinGo.GetComponent<WorkshopPushButton>();
            spinPush.MaxRayDistance = 2.4f;
            spinPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Spin wheel on rollers", "扳机 · 旋转轮胎找气门嘴");
            var sLbl = Text(cradleRoot, WorkshopLocale.Tr("TURN", "转轮胎"), new Vector3(.30f, .30f, -.162f), .015f);
            sLbl.color = Color.white;
            sLbl.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(sLbl);
            spinStepBtn = spinGo.transform;
        }

        void BuildWheelAndValve()
        {
            wheel = Own(axle, "Original rear wheel", Vector3.zero);
            if (car.HasPart("WheelRR"))
            {
                car.Visible("WheelRR", false);
                var copy = car.CopyVisual("WheelRR", wheel);
                if (copy) copy.transform.localPosition = Vector3.zero;
            }
            else
            {
                var fallback = Disc(wheel, "Fallback wheel", Vector3.zero, .62f, .21f, Recess);
                fallback.transform.localRotation = Quaternion.Euler(0, 0, 90);
                fallback.GetComponent<Collider>().enabled = false;
            }

            var wheelCol = wheel.gameObject.AddComponent<BoxCollider>();
            wheelCol.size = new Vector3(.22f, .60f, .60f);

            stem = Node(wheel, "Valve stem", new Vector3(.082f, -.185f, .055f));
            WorkshopToolModels.BuildValveStemVisuals(stem, out visibleCore);

            wetFilm = Disc(stem, "Soap test film", new Vector3(.026f, 0, 0), .054f, .003f, Teal);
            wetFilm.transform.localRotation = Quaternion.Euler(0, 0, 90);
            wetFilm.GetComponent<Collider>().enabled = false;
            wetFilm.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SoapGreen;
            wetFilm.SetActive(false);

            for (int i = 0; i < bubbles.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "Leak soap bubble " + i;
                b.GetComponent<Collider>().enabled = false;
                b.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SoapGreen;
                b.transform.SetParent(stem, false);
                b.SetActive(false);
                bubbles[i] = b.transform;
            }

            leakHissAudio = stem.gameObject.AddComponent<AudioSource>();
            leakHissAudio.clip = leakHissClip;
            leakHissAudio.loop = true;
            leakHissAudio.playOnAwake = false;
            leakHissAudio.spatialBlend = 1f;
            leakHissAudio.minDistance = .14f;
            leakHissAudio.maxDistance = 1.4f;
            leakHissAudio.volume = 0f;
            leakHissAudio.Play();

            tyreGrab = Pickable(wheel, wheelCol, ReleaseWheel);
            tyreGrab.AllowRayGrab = true;
            tyreGrab.MaxRayGrabDistance = 1.85f;
            tyreGrab.CanGrab = () => !LiftMoving && (wheelPlace != WheelPlace.Hub || (LiftAtWork && AllLugs(0)));
            tyreGrab.LockedPrompt = WorkshopLocale.Tr("Raise the lift & unscrew all 4 wheel lugs first", "请先升起举升机并用棘轮拆下 4 颗螺母");
            wheelCradleGhost = new PartFitGhost(cradleSeat, wheel);
            wheelHubGhost = new PartFitGhost(axle, wheel);
        }

        void BuildTrunkTailLampService()
        {
            // Diegetic exterior tail-lamp visual story: Left tail lamp glows ruby-red, Right tail lamp is DEAD until repaired!
            leftTailLensGlow = MakeTailLampGlow("Left tail lamp glow", new Vector3(-.595f, .756f, -2.275f), out leftTailSpot);
            rightTailLensGlow = MakeTailLampGlow("Right tail lamp glow", new Vector3(.595f, .756f, -2.275f), out rightTailSpot);

            // Mounted inside the open LuggageTub right-rear inner wall:
            // TrunkTailLampAssembly front face is local -Z, so local +Z points into the hollow right-rear fender (+X, -Y, +Z/-Z),
            // while local -Z faces (-.78, +.52, -.34) straight inward, upward, and out the open trunk lid toward the mechanic!
            var tailServiceAnchor = Own(car.Frame, "Trunk right tail-lamp service bay", new Vector3(.485f, .785f, -1.90f));
            tailServiceAnchor.localRotation = Quaternion.LookRotation(new Vector3(.78f, -.52f, .34f).normalized, Vector3.up);

            // Molded inner-fender shroud collar recessed behind z = +0.034f so the bulb holder & backshell sit cleanly in front of it
            var housingCollar = Box(tailServiceAnchor, "Trunk lamp inner shroud", new Vector3(0f, 0f, .072f), new Vector3(.256f, .162f, .076f), Recess);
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
                var fbBox = Box(tailServiceAnchor, "Fallback backshell", new Vector3(0, 0, .04f), new Vector3(.22f, .14f, .05f), Recess);
                fbBox.GetComponent<Collider>().enabled = false;
            }

            // Recessed twist-lock bulb holder socket + 3-pin tail harness plug recessed cleanly behind the felt cover!
            tailBulbSeat = Node(tailServiceAnchor, "Tail bulb socket port", new Vector3(-.028f, 0f, .028f));
            tailPlugBtn = Key(tailServiceAnchor, "Tail 3-pin harness plug", new Vector3(.048f, -.018f, .024f), new Vector3(.042f, .030f, .028f), Teal, ToggleTailPlug);
            tailPlugBtn.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            tailPlugBtn.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            tailPlugBtn.GetComponent<BoxCollider>().isTrigger = true;
            var tpBtn = tailPlugBtn.GetComponent<WorkshopPushButton>();
            tpBtn.MaxRayDistance = 1.85f;
            tpBtn.PromptProvider = () => tailPlugged
                ? WorkshopLocale.Tr("Trigger · Unplug tail harness", "扳机 · 拔下尾灯线束插头")
                : WorkshopLocale.Tr("Trigger · Reconnect tail harness", "扳机 · 插回尾灯线束插头");

            // Carpeted inner felt access cover + 1 ratchet hex captive nut
            trunkCoverSeat = Node(tailServiceAnchor, "Trunk felt cover seat", Vector3.zero);
            trunkCoverRest = Own(car.Frame, "Trunk floor temporary rest", new Vector3(-.05f, .622f, -1.82f));

            var coverRoot = Own(trunkCoverSeat, "Trunk tail-lamp felt cover", Vector3.zero);
            var coverCol = coverRoot.gameObject.AddComponent<BoxCollider>();
            coverCol.size = new Vector3(.24f, .15f, .028f);
            if (coverVis)
            {
                coverVis.SetParent(coverRoot, false);
                coverVis.localPosition = Vector3.zero;
                coverVis.localRotation = Quaternion.identity;
            }
            else
            {
                var fbPlate = Box(coverRoot, "Fallback felt cover", Vector3.zero, new Vector3(.24f, .15f, .014f), Recess);
                fbPlate.GetComponent<Collider>().enabled = false;
                fbPlate.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.TrimVinylMat;
            }
            trunkCoverGrab = Pickable(coverRoot, coverCol, ReleaseTrunkCover);
            trunkCoverGrab.AllowRayGrab = true;
            trunkCoverGrab.MaxRayGrabDistance = 1.95f;
            trunkCoverGrab.CanGrab = () => !tailLampRepaired && trunkCoverBolt.Steps == 0 && (bodyAccess.BootOpen || trunkCoverRemoved);
            trunkCoverGrab.LockedPrompt = WorkshopLocale.Tr("Unscrew the chrome cover nut with the ratchet first", "请先用棘轮拧松左侧镀铬固定螺母");
            trunkCoverGhost = new PartFitGhost(trunkCoverSeat, coverRoot);

            trunkCoverBolt = new SocketFastener(tailServiceAnchor, "Trunk lamp cover nut", new Vector3(-.078f, 0f, -.008f),
                new MechanicalBolt(true, OnTrunkBoltChanged));
            trunkCoverBolt.Socket.localRotation = Quaternion.Euler(-90f, 0f, 0f); // Faces -Z out the open trunk!
            trunkCoverBolt.Head.GetComponent<MeshFilter>().sharedMesh = lugHexMesh;
            trunkCoverBolt.AllowsTurn = loosen => bodyAccess.BootOpen &&
                (loosen ? !trunkCoverRemoved : (newTailBulbInstalled && tailPlugged && trunkCoverRefitted));
            activeFasteners.Add(trunkCoverBolt);

            float surface = CartSurfaceY();
            tailBulbUsedSlot = Own(shift.Cart, "Used tail bulb slot", new Vector3(-.22f, surface + .026f, .44f));
            tailBulbNewSlot = Own(shift.Cart, "New tail bulb slot", new Vector3(-.04f, surface + .026f, .44f));
            AddCartSlotMarker(shift.Cart, new Vector3(-.22f, surface + .002f, .44f), .12f, .10f, WorkshopLocale.Tr("OLD BULB", "旧尾灯座"));
            AddCartSlotMarker(shift.Cart, new Vector3(-.04f, surface + .002f, .44f), .12f, .10f, WorkshopLocale.Tr("NEW BULB", "新尾灯座"));

            oldTailBulbGrab = CreateBulbHolderGrab("Corroded tail bulb holder", tailBulbSeat, oldBulbVis, worn: true, ReleaseOldTailBulb);
            oldTailBulbGrab.AllowRayGrab = true;
            oldTailBulbGrab.MaxRayGrabDistance = 1.85f;
            oldTailBulbGrab.CanGrab = () => trunkCoverRemoved && (!tailPlugged || oldTailBulbExtracted);
            oldTailBulbGrab.LockedPrompt = WorkshopLocale.Tr("Unplug the teal 3-pin tail harness first", "请先扳机拔下青色 3 针尾灯插头");

            newTailBulbGrab = CreateBulbHolderGrab("Fresh tail bulb holder", tailBulbNewSlot, newBulbVis, worn: false, ReleaseNewTailBulb);
            newTailBulbGrab.AllowRayGrab = true;
            newTailBulbGrab.MaxRayGrabDistance = 1.85f;
            newTailBulbGrab.CanGrab = () => !tailLampRepaired && (!newTailBulbInstalled || !tailPlugged);
            tailBulbGhost = new PartFitGhost(tailBulbSeat, newTailBulbGrab.transform);
        }

        Renderer MakeTailLampGlow(string title, Vector3 localPos, out Light spot)
        {
            var lens = Box(car.Frame, title, localPos, new Vector3(.24f, .075f, .006f), Red);
            lens.GetComponent<Collider>().enabled = false;
            var r = lens.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lNode = Node(lens.transform, "Tail beam", new Vector3(0f, 0f, -.02f));
            lNode.rotation = Quaternion.LookRotation(-car.Frame.forward, car.Frame.up);
            spot = lNode.gameObject.AddComponent<Light>();
            spot.type = LightType.Point;
            spot.range = .85f;
            spot.intensity = 1.25f;
            spot.color = new Color(1f, .16f, .12f);
            return r;
        }

        WorkshopGrab CreateBulbHolderGrab(string title, Transform home, Transform fbxVis, bool worn, System.Action<WorkshopGrab> onRelease)
        {
            var root = Own(home, title, Vector3.zero);
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(.062f, .062f, .085f);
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
                var fb = WorkshopProps.Cylinder(root, "Fallback bulb socket", Vector3.zero, new Vector3(.042f, .035f, .042f), worn ? Recess : Teal);
                fb.GetComponent<Collider>().enabled = false;
                fb.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.WornPadMat : WorkshopToolModels.AnodizedTeal;
            }
            return Pickable(root, col, onRelease);
        }

        void BuildCartTools()
        {
            float surface = CartSurfaceY();

            bottleRest = Own(shift.Cart, "Leak fluid rest", new Vector3(-.22f, surface + .060f, -.36f));
            var bottleNode = Own(bottleRest, "Leak fluid bottle", Vector3.zero);
            var bCol = bottleNode.gameObject.AddComponent<BoxCollider>();
            bCol.size = new Vector3(.062f, .118f, .052f);
            WorkshopToolModels.BuildLeakBottleVisuals(bottleNode);
            fluidTip = Node(bottleNode, "Fluid dauber tip", new Vector3(0, .080f, .068f));
            bottleGrab = Pickable(bottleNode, bCol, g => PartPlacementHelper.ReleaseExtractedPart(shift, g, bottleRest));
            bottleGrab.AllowRayGrab = true;

            driverRest = Own(shift.Cart, "Valve core driver rest", new Vector3(-.04f, surface + .030f, -.36f));
            var driverNode = Own(driverRest, "Valve core driver", Vector3.zero);
            var dCol = driverNode.gameObject.AddComponent<BoxCollider>();
            dCol.size = new Vector3(.040f, .040f, .120f);
            WorkshopToolModels.BuildValveCoreDriverVisuals(driverNode);
            driverTip = Node(driverNode, "Slotted fork tip", new Vector3(0, 0, .106f));
            driverGrab = Pickable(driverNode, dCol, g => PartPlacementHelper.ReleaseExtractedPart(shift, g, driverRest));
            driverGrab.AllowRayGrab = true;

            spareCoreRest = Own(shift.Cart, "New core nest", new Vector3(.12f, surface + .030f, -.36f));
            var spareNode = Own(spareCoreRest, "New valve core sleeve", Vector3.zero);
            var sCol = spareNode.gameObject.AddComponent<BoxCollider>();
            sCol.size = new Vector3(.044f, .042f, .078f);
            WorkshopToolModels.BuildCoreSleeveVisuals(spareNode);
            spareCoreCarrier = spareNode.gameObject;
            spareCoreGrab = Pickable(spareNode, sCol, ReleaseSpareCore);
            spareCoreGrab.AllowRayGrab = true;
            spareCoreGrab.CanGrab = () => pressureTest.EmptyStem;

            oldCoreVisual = WorkshopToolModels.BuildRemovedCoreVisuals(shift.Cart, new Vector3(.26f, surface + .018f, -.36f));
            oldCoreVisual.SetActive(false);

            inflatorRest = Own(shift.Cart, "Pneumatic inflator rest", new Vector3(.02f, surface + .126f, -.06f));
            inflatorRest.localRotation = Quaternion.Euler(0f, -20f, 0f);
            var gunNode = Own(inflatorRest, "Pneumatic tyre inflator gun", Vector3.zero);
            var gCol = gunNode.gameObject.AddComponent<BoxCollider>();
            gCol.size = new Vector3(.065f, .165f, .22f);
            var gunFbx = OverhaulPartLibrary.Spawn("PneumaticInflatorGun", gunNode, Vector3.zero, Quaternion.identity);
            if (gunFbx)
            {
                inflatorNeedle = OverhaulPartLibrary.FindDeep(gunFbx.transform, "GaugeNeedle");
            }
            else
            {
                var fb = Box(gunNode, "Fallback inflator body", new Vector3(0, .02f, .02f), new Vector3(.04f, .04f, .14f), Alloy);
                fb.GetComponent<Collider>().enabled = false;
                inflatorNeedle = Node(gunNode, "Fallback needle", new Vector3(0, .07f, 0));
            }
            inflatorChuckTip = Node(gunNode, "Brass air chuck tip", new Vector3(0f, .024f, .205f));
            inflatorDigitalReadout = Text(gunNode, "0 kPa", new Vector3(0f, .122f, -.006f), .015f);
            inflatorDigitalReadout.color = Amber;
            WorkshopLocale.Apply(inflatorDigitalReadout);

            inflateAirAudio = gunNode.gameObject.AddComponent<AudioSource>();
            inflateAirAudio.clip = leakHissClip;
            inflateAirAudio.loop = true;
            inflateAirAudio.playOnAwake = false;
            inflateAirAudio.spatialBlend = 1f;
            inflateAirAudio.pitch = 1.38f;
            inflateAirAudio.volume = 0f;
            inflateAirAudio.Play();

            inflatorGrab = Pickable(gunNode, gCol, g => PartPlacementHelper.ReleaseExtractedPart(shift, g, inflatorRest));
            inflatorGrab.AllowRayGrab = true;
            inflatorGrab.SprayGrip = gunNode;

            AddCartSlotMarker(shift.Cart, new Vector3(.02f, surface + .002f, -.06f), .24f, .22f, WorkshopLocale.Tr("AIR INFLATOR", "气动充气胎压枪"));
            AddCartSlotMarker(shift.Cart, new Vector3(-.04f, surface + .002f, -.36f), .44f, .14f, WorkshopLocale.Tr("VALVE TOOLS", "检漏与气门芯工具"));
        }

        float CartSurfaceY()
        {
            var counter = shift.Cart.Find("Counter");
            if (!counter) return .86f;
            var box = counter.GetComponent<BoxCollider>();
            return box ? shift.Cart.InverseTransformPoint(new Vector3(counter.position.x, box.bounds.max.y, counter.position.z)).y : .86f;
        }

        void AddCartSlotMarker(Transform cart, Vector3 localPos, float w, float d, string caption)
        {
            var frame = Own(cart, "Slot " + caption, localPos);
            var pad = Box(frame, "Pad", Vector3.zero, new Vector3(w, .003f, d), Recess);
            pad.GetComponent<Collider>().enabled = false;
            pad.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
            var lbl = Text(frame, caption, new Vector3(0, .004f, -d * .5f - .018f), .013f);
            lbl.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lbl.color = Alloy;
            WorkshopLocale.Apply(lbl);
        }

        // =========================================================================
        // Interactions: Lift, Wheel, 2-Bolt Caliper, Tyre, Open-Boot Tail Lamp
        // =========================================================================
        void CommandLift(float targetHeight)
        {
            if (LiftMoving || tyreGrab.Held || shift.Player.BusyHands || wheelPlace != WheelPlace.Hub || !AllLugs(2))
            {
                shift.Inform(WorkshopLocale.Tr(
                    "Lift interlock: refit the rear wheel, tighten all 4 lugs and free hands first.",
                    "举升安全锁：请先装回车轮、拧紧 4 颗螺母并空手操作。"));
                return;
            }
            if (targetHeight > .1f && bodyAccess && bodyAccess.BootOpen)
                bodyAccess.SetBootOpenImmediate(false);
            liftDemand = targetHeight;
            WorkshopAtmosphere.PlayUiClick();
            Click(targetHeight > .1f ? liftUpBtn : liftDownBtn);
            Refresh();
        }

        void OnLugChanged()
        {
            if (brakesSecured && pressureTest.Passed && wheelPlace == WheelPlace.Hub && AllLugs(2))
                WorkshopAtmosphere.CelebrateStep(axle.position);
            Refresh();
        }

        void OnCaliperBoltChanged()
        {
            if (!brakesSecured && padSwapped && !caliperSwungOpen && AllCaliperBolts(2))
            {
                brakesSecured = true;
                if (!celebratedBrakes)
                {
                    celebratedBrakes = true;
                    WorkshopAtmosphere.CelebrateStep(axle.position);
                }
            }
            Refresh();
        }

        void ToggleCaliperSwing()
        {
            if (wheelPlace == WheelPlace.Hub) return;
            if (!caliperSwungOpen && !AllCaliperBolts(0))
            {
                Fail("caliper", WorkshopLocale.Tr("Unbolt BOTH upper and lower caliper guide pins with the ratchet first.", "请先用棘轮松开上、下 2 颗卡钳导向销螺栓。"));
                return;
            }
            if (caliperSwungOpen && !wornPadExtracted)
            {
                Fail("pad", WorkshopLocale.Tr("Pull out the worn brake pad & fit the new ceramic pad before closing.", "请先更换磨损刹车片再合回卡钳。"));
                return;
            }
            caliperSwungOpen = !caliperSwungOpen;
            WorkshopAtmosphere.PlayHoodClunk();
            Click(caliperFlipBtn.transform);
            Refresh();
        }

        void ReleaseWornPad(WorkshopGrab grab)
        {
            if (!wornPadExtracted && Distance(grab.transform, padSeat) <= .11f)
            {
                grab.Dock(padSeat, Vector3.zero, Quaternion.identity);
                Refresh();
                return;
            }
            wornPadExtracted = true;
            PartPlacementHelper.ReleaseExtractedPart(shift, grab, padUsedSlot);
            Refresh();
        }

        void ReleaseNewPad(WorkshopGrab grab)
        {
            PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, padSeat, .22f, padNewSlot, Quaternion.identity,
                canInstall: () => caliperSwungOpen && wornPadExtracted,
                onInstalled: () =>
                {
                    padSwapped = true;
                    WorkshopAtmosphere.PlayRatchetClick();
                },
                onBlocked: () => Fail("pad-slot", WorkshopLocale.Tr("Open the caliper & remove the worn pad first.", "请先掀开卡钳并取出旧刹车片。")));
            Refresh();
        }

        void ReleaseWheel(WorkshopGrab grab)
        {
            if (Distance(wheel, cradleSeat) < .46f)
            {
                wheelPlace = WheelPlace.Cradle;
                wheelSpinAngle = 0f;
                grab.Dock(cradleSeat, Vector3.zero, Quaternion.identity);
                Click(cradleSeat);
                WorkshopAtmosphere.PlayHoodClunk();
            }
            else if (LiftAtWork && Distance(wheel, axle) < .36f)
            {
                wheelPlace = WheelPlace.Hub;
                wheelSpinAngle = 0f;
                grab.Dock(axle, Vector3.zero, Quaternion.identity);
                Click(axle);
                WorkshopAtmosphere.PlayHoodClunk();
            }
            else if (wheelPlace == WheelPlace.Hub && Distance(wheel, axle) <= .20f)
            {
                grab.Dock(axle, Vector3.zero, Quaternion.identity);
            }
            else
            {
                // Pulled clear of hub/cradle: rest naturally on the shop floor with Force-Pull instead of teleporting onto the car!
                wheelPlace = WheelPlace.Loose;
                PartPlacementHelper.ReleaseExtractedPart(shift, grab, cradleSeat);
            }
            Refresh();
        }

        void SpinCradleWheel()
        {
            if (wheelPlace != WheelPlace.Cradle || tyreGrab.Held) return;
            wheelSpinAngle = Mathf.Repeat(wheelSpinAngle + 60f, 360f);
            wheel.localRotation = Quaternion.AngleAxis(-wheelSpinAngle, Vector3.right);
            WorkshopAtmosphere.PlayRatchetClick();
            Click(spinStepBtn);
            Refresh();
        }

        void ReleaseSpareCore(WorkshopGrab grab)
        {
            Vector3 nose = grab.transform.TransformPoint(new Vector3(0, 0, .068f));
            if (wheelPlace == WheelPlace.Cradle && !tyreGrab.Held && visibleCore &&
                Vector3.Distance(nose, visibleCore.position) < .11f && pressureTest.InstallCore())
            {
                spareCoreCarrier.SetActive(false);
                Click(stem);
                if (!celebratedCore)
                {
                    celebratedCore = true;
                    WorkshopAtmosphere.CelebrateStep(stem.position);
                }
            }
            else
            {
                PartPlacementHelper.ReleaseExtractedPart(shift, grab, spareCoreRest);
            }
            Refresh();
        }

        void OnTrunkBoltChanged()
        {
            CheckTailLampComplete();
            Refresh();
        }

        void ReleaseTrunkCover(WorkshopGrab grab)
        {
            if (!trunkCoverRemoved)
            {
                if (Distance(grab.transform, trunkCoverSeat) > .10f)
                {
                    trunkCoverRemoved = true;
                    trunkCoverRefitted = false;
                    WorkshopAtmosphere.PlayHoodClunk();
                    if (Distance(grab.transform, trunkCoverRest) < .58f)
                        grab.Dock(trunkCoverRest, Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
                    else
                        PartPlacementHelper.ReleaseExtractedPart(shift, grab, trunkCoverRest, Quaternion.Euler(90f, 0f, 0f));
                }
                else grab.Dock(trunkCoverSeat, Vector3.zero, Quaternion.identity);
            }
            else
            {
                if (newTailBulbInstalled && tailPlugged && Distance(grab.transform, trunkCoverSeat) <= .22f)
                {
                    trunkCoverRefitted = true;
                    grab.Dock(trunkCoverSeat, Vector3.zero, Quaternion.identity);
                    WorkshopAtmosphere.PlayHoodClunk();
                    Click(trunkCoverSeat);
                }
                else
                {
                    trunkCoverRefitted = false;
                    if (Distance(grab.transform, trunkCoverRest) < .58f)
                        grab.Dock(trunkCoverRest, Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
                    else
                        PartPlacementHelper.ReleaseExtractedPart(shift, grab, trunkCoverRest, Quaternion.Euler(90f, 0f, 0f));
                }
            }
            CheckTailLampComplete();
            Refresh();
        }

        void ToggleTailPlug()
        {
            if (!trunkCoverRemoved)
            {
                Fail("trunk-cover", WorkshopLocale.Tr("Unscrew & remove the felt inner tail-lamp cover first.", "请先拆下毛毡尾灯检修盖板。"));
                return;
            }
            if (oldTailBulbExtracted && !newTailBulbInstalled)
            {
                Fail("tail-plug", WorkshopLocale.Tr("Insert the new tail bulb holder before reconnecting the plug.", "请先装入新尾灯灯泡座再插回插头。"));
                return;
            }
            tailPlugged = !tailPlugged;
            WorkshopAtmosphere.PlayUiClick();
            Click(tailPlugBtn.transform);
            CheckTailLampComplete();
            Refresh();
        }

        void ReleaseOldTailBulb(WorkshopGrab grab)
        {
            if (!oldTailBulbExtracted && Distance(grab.transform, tailBulbSeat) <= .10f)
            {
                grab.Dock(tailBulbSeat, Vector3.zero, Quaternion.identity);
                Refresh();
                return;
            }
            oldTailBulbExtracted = true;
            PartPlacementHelper.ReleaseExtractedPart(shift, grab, tailBulbUsedSlot);
            Refresh();
        }

        void ReleaseNewTailBulb(WorkshopGrab grab)
        {
            PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, tailBulbSeat, .21f, tailBulbNewSlot, Quaternion.identity,
                canInstall: () => trunkCoverRemoved && oldTailBulbExtracted,
                onInstalled: () =>
                {
                    newTailBulbInstalled = true;
                    WorkshopAtmosphere.PlayRatchetClick();
                },
                onBlocked: () => Fail("tail-slot", WorkshopLocale.Tr("Remove the corroded tail bulb holder first.", "请先拔出烧蚀的旧尾灯座。")));
            CheckTailLampComplete();
            Refresh();
        }

        void CheckTailLampComplete()
        {
            if (!tailLampRepaired && newTailBulbInstalled && tailPlugged && trunkCoverRefitted && trunkCoverBolt.Steps == 2)
            {
                tailLampRepaired = true;
                WorkshopAtmosphere.CelebrateStep(rightTailLensGlow.transform.position);
            }
        }

        void Update()
        {
            if (!car || !shift) return;
            if (shift.Paused)
            {
                if (liftPumpAudio) liftPumpAudio.volume = 0f;
                if (leakHissAudio) leakHissAudio.volume = 0f;
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
                return;
            }

            UpdateLiftMotion(Time.deltaTime);
            if (shift.PanelOpen) return;

            if (trackingEpoch != shift.Player.TrackingEpoch)
            {
                trackingEpoch = shift.Player.TrackingEpoch;
                fluidTouching = coreEngaged = false;
                coreTurnAccum = 0f;
                SocketFastener.Disengage(ref engagedFastener, pawl);
            }

            if (shift.Player.RatchetHeld && shift.Player.RatchetTip)
                SocketFastener.SamplePose(shift, activeFasteners, ref engagedFastener, pawl, boltAudio, null,
                    shift.Player.RatchetTip, shift.Player.Loosen);
            else
                SocketFastener.Disengage(ref engagedFastener, pawl);

            // Live translucent fit ghosts
            wheelCradleGhost?.Refresh(tyreGrab && tyreGrab.Held && !(brakesSecured && pressureTest.Passed),
                wheel ? wheel.position : Vector3.zero, .46f);
            wheelHubGhost?.Refresh(tyreGrab && tyreGrab.Held && LiftAtWork && brakesSecured && pressureTest.Passed,
                wheel ? wheel.position : Vector3.zero, .36f);
            padGhost?.Refresh(caliperSwungOpen && wornPadExtracted && !padSwapped && newPadGrab && newPadGrab.Held,
                newPadGrab ? newPadGrab.transform.position : Vector3.zero, .22f);
            tailBulbGhost?.Refresh(trunkCoverRemoved && oldTailBulbExtracted && !newTailBulbInstalled && newTailBulbGrab && newTailBulbGrab.Held,
                newTailBulbGrab ? newTailBulbGrab.transform.position : Vector3.zero, .21f);
            trunkCoverGhost?.Refresh(trunkCoverRemoved && !trunkCoverRefitted && newTailBulbInstalled && tailPlugged && trunkCoverGrab && trunkCoverGrab.Held,
                trunkCoverGrab ? trunkCoverGrab.transform.position : Vector3.zero, .22f);

            if (wheelPlace == WheelPlace.Cradle && !tyreGrab.Held)
            {
                SampleLeakFluid();
                SampleCoreDriver();
                SampleInflatorGun(Time.deltaTime);
            }
            else
            {
                fluidTouching = coreEngaged = false;
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
            }

            UpdatePressureAndBubbles(Time.deltaTime);
        }

        void UpdateLiftMotion(float dt)
        {
            if (LiftMoving)
            {
                float speed = shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? .48f : .30f;
                liftHeight = Mathf.MoveTowards(liftHeight, liftDemand, speed * dt);
                ApplyLiftHeight(liftHeight);
                if (liftPumpAudio) liftPumpAudio.volume = Mathf.MoveTowards(liftPumpAudio.volume, .24f, dt * 4f);
                if (liftReadout) liftReadout.text = Mathf.RoundToInt(liftHeight * 100f) + " cm";
                if (!LiftMoving)
                {
                    WorkshopAtmosphere.PlayHoodClunk();
                    Refresh();
                }
            }
            else if (liftPumpAudio)
            {
                liftPumpAudio.volume = Mathf.MoveTowards(liftPumpAudio.volume, 0f, dt * 6f);
            }
        }

        void ApplyLiftHeight(float height)
        {
            if (car) car.Frame.position = carBasePos + Vector3.up * height;
            for (int i = 0; i < movingLiftParts.Count; i++)
            {
                var (t, baseWorldPos) = movingLiftParts[i];
                if (t) t.position = baseWorldPos + Vector3.up * height;
            }
            Physics.SyncTransforms();
        }

        void SampleLeakFluid()
        {
            if (!bottleGrab || !bottleGrab.Held || !fluidTip || !visibleCore) { fluidTouching = false; return; }
            bool near = Vector3.Distance(fluidTip.position, visibleCore.position) < .085f;
            if (near && !fluidTouching)
            {
                pressureTest.Spray(true);
                Click(fluidTip);
                Refresh();
            }
            fluidTouching = near;
        }

        void SampleCoreDriver()
        {
            if (!driverGrab || !driverGrab.Held || !driverTip || !visibleCore ||
                pressureTest.EmptyStem || pressureTest.Replaced)
            {
                coreEngaged = false;
                coreTurnAccum = 0f;
                return;
            }
            if (Vector3.Distance(driverTip.position, visibleCore.position) > .088f)
            {
                coreEngaged = false;
                coreTurnAccum = 0f;
                return;
            }
            var radial = Vector3.ProjectOnPlane(driverTip.up, stem.right);
            if (radial.sqrMagnitude < .01f) return;
            if (!coreEngaged)
            {
                coreEngaged = true;
                prevDriverRadial = radial;
                return;
            }
            float step = Vector3.SignedAngle(prevDriverRadial, radial, stem.right);
            prevDriverRadial = radial;
            if (Mathf.Abs(step) > 55f) { coreTurnAccum = 0f; return; }
            coreTurnAccum += Mathf.Abs(step);
            if (coreTurnAccum < 30f) return;
            coreTurnAccum = 0f;
            if (!pressureTest.RemoveCore())
            {
                shift.Inform(WorkshopLocale.Tr(
                    "Core still under pressure — hold the inflator gun at the valve & press Trigger to vent to 0 kPa first.",
                    "气门芯仍有气压——请先将充气枪扣在气门嘴上按扳机放气至 0 kPa。"));
                return;
            }
            WorkshopAtmosphere.PlayRatchetClick();
            Click(driverTip);
            Refresh();
        }

        void SampleInflatorGun(float dt)
        {
            if (!inflatorGrab || !inflatorGrab.Held || !inflatorChuckTip || !visibleCore)
            {
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
                return;
            }
            var hand = inflatorGrab.firstInteractorSelecting as WorkshopHandInteractor;
            bool trigger = hand && hand.TriggerHeld;
            bool attached = Vector3.Distance(inflatorChuckTip.position, visibleCore.position) < .12f;

            float shownKpa = attached ? Mathf.Max(pressureTest.Pressure, inflateVisualKpa) : 0f;
            UpdateInflatorGaugeVisual(shownKpa);

            if (!attached || !trigger)
            {
                if (!attached) inflateVisualKpa = 0f;
                if (inflateAirAudio) inflateAirAudio.volume = Mathf.MoveTowards(inflateAirAudio.volume, 0f, dt * 8f);
                return;
            }
            if (pressureTest.EmptyStem)
            {
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
                return;
            }

            if (inflateAirAudio) inflateAirAudio.volume = .28f;

            if (!pressureTest.Replaced)
            {
                if (pressureTest.Pressure > 0f)
                {
                    pressureTest.Vent();
                    inflateVisualKpa = 0f;
                    WorkshopAtmosphere.PlayRatchetClick();
                    Click(inflatorChuckTip);
                    Refresh();
                }
            }
            else if (pressureTest.Pressure < WheelPressureTest.TargetKpa)
            {
                float stepRate = shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 185f : 125f;
                inflateVisualKpa = Mathf.Min(WheelPressureTest.TargetKpa, Mathf.Max(inflateVisualKpa, pressureTest.Pressure) + stepRate * dt);
                UpdateInflatorGaugeVisual(inflateVisualKpa);
                if (inflateVisualKpa >= WheelPressureTest.TargetKpa - 1f)
                {
                    pressureTest.Fill();
                    inflateVisualKpa = WheelPressureTest.TargetKpa;
                    if (!celebratedInflate)
                    {
                        celebratedInflate = true;
                        WorkshopAtmosphere.CelebrateStep(inflatorChuckTip.position);
                    }
                    Refresh();
                }
            }
        }

        void UpdateInflatorGaugeVisual(float kpa)
        {
            if (inflatorNeedle)
            {
                float norm = Mathf.Clamp01(kpa / 320f);
                float deg = Mathf.Lerp(-125f, 125f, norm);
                inflatorNeedle.localRotation = Quaternion.Euler(0f, 0f, -deg);
            }
            if (inflatorDigitalReadout)
            {
                string txt = Mathf.RoundToInt(kpa) + " kPa";
                if (inflatorDigitalReadout.text != txt) inflatorDigitalReadout.text = txt;
                inflatorDigitalReadout.color = Mathf.Abs(kpa - WheelPressureTest.TargetKpa) <= 5f ? Green : Amber;
            }
        }

        void UpdatePressureAndBubbles(float dt)
        {
            float pace = shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 2.2f : 1f;
            bool wasBubbles = pressureTest.ValveBubbles;
            bool wasPassed = pressureTest.Passed;
            pressureTest.Observe(dt * pace, ValveAccessible);

            if (wheel)
            {
                bool squashed = wheelPlace == WheelPlace.Hub && LiftAtFloor && pressureTest.Pressure < WheelPressureTest.TargetKpa - 10f;
                Vector3 targetScale = squashed ? new Vector3(1.04f, .945f, 1.03f) : Vector3.one;
                if (wheel.localScale != targetScale) wheel.localScale = Vector3.MoveTowards(wheel.localScale, targetScale, dt * .8f);
            }

            bool leaking = !pressureTest.EmptyStem && !pressureTest.Replaced && pressureTest.Pressure >= 20f;
            if (leakHissAudio)
                leakHissAudio.volume = leaking ? (.18f * Mathf.Clamp01(pressureTest.Pressure / WheelPressureTest.TargetKpa)) : 0f;

            bubbleTime += dt;
            bool showBubbles = pressureTest.ProducesBubbles && wheelPlace == WheelPlace.Cradle;
            for (int i = 0; i < bubbles.Length; i++)
            {
                if (!bubbles[i]) continue;
                if (bubbles[i].gameObject.activeSelf != showBubbles) bubbles[i].gameObject.SetActive(showBubbles);
                if (!showBubbles) continue;
                float age = Mathf.Repeat(bubbleTime * .75f + i * .18f, 1f);
                bubbles[i].localPosition = new Vector3(.028f + age * .022f, .011f * Mathf.Sin(i * 2.1f) + age * .010f, .011f * Mathf.Cos(i * 2.1f));
                bubbles[i].localScale = Vector3.one * (.005f + age * .020f);
            }

            if (wasBubbles != pressureTest.ValveBubbles || wasPassed != pressureTest.Passed)
            {
                if (pressureTest.ValveBubbles && !celebratedBubble)
                {
                    celebratedBubble = true;
                    WorkshopAtmosphere.CelebrateStep(stem.position);
                }
                if (pressureTest.Passed && !celebratedSeal)
                {
                    celebratedSeal = true;
                    WorkshopAtmosphere.CelebrateStep(stem.position);
                }
                Refresh();
            }
        }

        void Refresh()
        {
            if (!car) return;

            if (caliperHinge)
                caliperHinge.localRotation = caliperBaseLocalRot * Quaternion.AngleAxis(caliperSwungOpen ? caliperOpenSign * 56f : 0f, caliperSwingAxis);
            for (int i = 0; i < caliperBolts.Length; i++)
            {
                if (caliperBolts[i] == null) continue;
                caliperBolts[i].Socket.gameObject.SetActive(wheelPlace != WheelPlace.Hub);
                caliperBolts[i].SuggestedLoosen = !padSwapped;
                caliperBolts[i].Head.GetComponent<Renderer>().sharedMaterial = caliperBolts[i].Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (caliperFlipBtn) caliperFlipBtn.SetActive(wheelPlace != WheelPlace.Hub);

            for (int i = 0; i < lugs.Length; i++)
            {
                if (lugs[i] == null) continue;
                lugs[i].Socket.gameObject.SetActive(wheelPlace == WheelPlace.Hub);
                lugs[i].SuggestedLoosen = !(brakesSecured && pressureTest.Passed);
                lugs[i].Head.GetComponent<Renderer>().sharedMaterial = lugs[i].Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }

            // Trunk tail-lamp state & exterior ruby-red tail lights!
            if (trunkCoverBolt != null)
            {
                trunkCoverBolt.Socket.gameObject.SetActive(bodyAccess && bodyAccess.BootOpen);
                trunkCoverBolt.SuggestedLoosen = !trunkCoverRemoved;
                trunkCoverBolt.Head.GetComponent<Renderer>().sharedMaterial = trunkCoverBolt.Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (tailPlugBtn)
            {
                tailPlugBtn.SetActive(bodyAccess && bodyAccess.BootOpen && trunkCoverRemoved);
                tailPlugBtn.transform.localPosition = new Vector3(.048f, -.018f, tailPlugged ? .022f : -.014f);
            }
            if (leftTailLensGlow) leftTailLensGlow.sharedMaterial = OverhaulPartLibrary.TailRubyGlow;
            if (leftTailSpot) leftTailSpot.enabled = true;
            bool rightLit = newTailBulbInstalled && tailPlugged;
            if (rightTailLensGlow) rightTailLensGlow.sharedMaterial = rightLit ? OverhaulPartLibrary.TailRubyGlow : OverhaulPartLibrary.TailDimOff;
            if (rightTailSpot) rightTailSpot.enabled = rightLit;

            if (visibleCore) visibleCore.gameObject.SetActive(!pressureTest.EmptyStem);
            if (oldCoreVisual) oldCoreVisual.SetActive(pressureTest.EmptyStem || pressureTest.Replaced);
            if (wetFilm) wetFilm.SetActive(pressureTest.WetValve);
            if (liftReadout && !LiftMoving)
                SetLocalizedText(liftReadout, LiftAtWork ? WorkshopLocale.Tr("58 cm · LOCKED", "58 cm · 已锁") : WorkshopLocale.Tr("0 cm · FLOOR", "0 cm · 落地"));

            verified = brakesSecured && pressureTest.Passed && tailLampRepaired &&
                       wheelPlace == WheelPlace.Hub && AllLugs(2) && LiftAtFloor && !(bodyAccess && bodyAccess.BootOpen);
            shift.SetVerified(verified);

            string goal = NextGoalSummary();
            string hint = WorkshopLocale.Tr(
                "Walk freely around the car. Raise the two-post lift, unbolt both caliper pins for the brake pad, inflate the tyre to 240 kPa, and open the trunk to repair the dead right tail lamp.",
                "全程自由绕车：双柱举升拆轮→松双导向销换陶瓷刹车片→胎架换芯充气 240 kPa→掀开后备箱拆右侧毛毡护板修好右尾灯。");
            shift.SetInstruction(goal, hint, BuildEvidence());
        }

        string BuildEvidence()
        {
            var e = new List<string>();
            if (brakesSecured) e.Add(WorkshopLocale.Tr("2-pin caliper & ceramic brake pad torqued", "双导向销卡钳与陶瓷刹车片已紧固"));
            if (pressureTest.Passed) e.Add(WorkshopLocale.Tr("Valve core & 240 kPa seal verified", "气门芯换新与 240 kPa 密封通过"));
            if (tailLampRepaired) e.Add(WorkshopLocale.Tr("Trunk trim opened & right tail lamp restored", "后备箱内衬检修与右尾灯已点亮"));
            if (verified) e.Add(WorkshopLocale.Tr("Wheel torqued, lift lowered & trunk closed", "车轮紧固落地 · 后备箱已合上"));
            return e.Count == 0 ? WorkshopLocale.Tr("Inspect rear tyre & dead right tail lamp.", "绕车检查右后亏气轮胎与熄灭的右尾灯。") : string.Join(" · ", e);
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed -= Refresh;
            if (bodyAccess) bodyAccess.Changed -= Refresh;
            ApplyLiftHeight(0f);
            for (int i = 0; i < toggledLiftRenderers.Count; i++)
            {
                var (r, wasEnabled) = toggledLiftRenderers[i];
                if (r) r.enabled = wasEnabled;
            }
            toggledLiftRenderers.Clear();
            if (bakedLiftFixed) bakedLiftFixed.SetActive(restoreBakedLiftActive);
            if (realLiftRoot) realLiftRoot.gameObject.SetActive(restoreLiftActive);
            if (liftPumpAudio) liftPumpAudio.Stop();
            if (leakHissAudio) leakHissAudio.Stop();
            if (inflateAirAudio) inflateAirAudio.Stop();
            if (liftPumpClip) Destroy(liftPumpClip);
            if (leakHissClip) Destroy(leakHissClip);
            if (lugHexMesh) Destroy(lugHexMesh);
            base.OnDisable();
        }
    }
}
