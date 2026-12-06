using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Ticket #2: Ashford64 Executive Trim — Ray-Point Cabin Seat Entry & Stick-Back Exit
    /// + Flush Embedded Gauge Cluster Telltales + 2-Bolt Flush Passenger Under-Dash Trim Disassembly
    /// + Recessed Blower Resistor Swap + Battery Retainer/Clamps + 3D OHC Camshaft & Valve Cover Gasket Overhaul.
    /// Zero floating UI seat boxes, zero exposed surface boxes, and zero part snap-back into the car!
    /// </summary>
    public sealed class CabinJob : FleetFixture
    {
        enum KeyPos { Off, AccOn, Start }

        AshfordServiceCar car;
        AshfordBodyAccess bodyAccess;
        readonly List<GameObject> parkedLiftParts = new List<GameObject>();

        // Seated cabin & flush embedded dashboard controls
        Transform keyPivot, hvacDialPivot;
        KeyPos keyPos = KeyPos.Off;
        int fanSpeed = 2;
        bool inspectedFaultInCabin, finalVerified;
        int testedFinalSpeedsMask;
        float speedHoldTimer;
        Renderer lampBattery, lampOil, lampHvac;
        TextMeshPro dashStatusText, hvacReadout;
        AudioSource cabinBlowerAudio, engineIdleAudio;
        AudioClip blowerClip, idleClip;

        // Unified ratchet fastener list (cabin trim screws + engine bay bolts)
        readonly List<SocketFastener> allFasteners = new List<SocketFastener>();
        SocketFastener engagedBolt;
        readonly RatchetStroke pawl = new RatchetStroke();
        PartAudio boltAudio;
        Mesh boltHexMesh;

        // Task 2: Flush 2-bolt passenger under-dash trim panel concealing deep HVAC blower cavity
        readonly SocketFastener[] trimBolts = new SocketFastener[2];
        Transform trimCoverSeat, trimCartSlot, resistorSeat, resistorUsedSlot, resistorNewSlot;
        GameObject blowerPlugBtn;
        WorkshopGrab trimCoverGrab, oldResistor, newResistor;
        PartFitGhost trimCoverGhost, resistorGhost;
        bool trimRemoved, trimRefitted = true;
        bool blowerPlugged = true, oldResistorExtracted, newResistorInstalled, resistorRepaired;

        // Task 3: Engine bay battery & native retainer/clamps (1,694-poly Battery + BatteryRetainer + BatteryClamps)
        SocketFastener clampBolt, retainerBolt;
        Transform batterySeat, batteryUsedSlot, batteryNewSlot;
        WorkshopGrab oldBattery, newBattery;
        PartFitGhost batteryGhost;
        bool oldBatteryExtracted, batterySwapped, batterySecured;

        // Task 4: Engine bay valve cover, 3D OHC camshaft interior & gasket (1,636-poly ValveCover + 4x ValveBolt)
        readonly SocketFastener[] valveBolts = new SocketFastener[4];
        Transform coverSeat, coverUsedSlot, coverNewSlot, gasketSeat, gasketSlot, ragRest;
        GameObject oilResidueGroup;
        WorkshopGrab oldCover, newCover, gasketGrab, ragGrab;
        PartFitGhost gasketGhost, coverGhost;
        bool oldCoverExtracted, surfaceWiped, gasketFitted, coverSwapped, coverSecured;
        float wipeProgress;
        bool ragTouching;
        Vector3 lastRagPos;
        int trackingEpoch = -1;

        public AshfordServiceCar Car => car;
        public bool IsSeated => bodyAccess && bodyAccess.IsSeated;
        public bool DiagnosedInCabin => inspectedFaultInCabin;
        public bool BlowerRepaired => resistorRepaired;
        public bool BatteryRepaired => batterySecured;
        public bool ValveCoverRepaired => coverSecured;
        public bool Verified => finalVerified;

        public override bool ShowBenchInspection => false;
        public override bool CanTravel => !IsSeated && !(bodyAccess && bodyAccess.MovingHood) &&
            !AnyHeld(trimCoverGrab, oldResistor, newResistor, oldBattery, newBattery, oldCover, newCover, gasketGrab, ragGrab);

        static bool AnyHeld(params WorkshopGrab[] items)
        {
            for (int i = 0; i < items.Length; i++)
                if (items[i] && items[i].Held) return true;
            return false;
        }

        public void EnterDriverSeat() => bodyAccess?.EnterDriverSeat();
        public void EnterPassengerSeat() => bodyAccess?.EnterPassengerSeat();
        public void ExitCabin() => bodyAccess?.ExitCabin();

        public override Transform InspectTarget
        {
            get
            {
                if (!car) return null;
                if (!inspectedFaultInCabin) return keyPivot ? keyPivot : car.Part("CabinDashboard");
                if (!resistorRepaired) return resistorSeat ? resistorSeat : car.Part("DoorFR_OuterHandle");
                if (!batterySecured) return batterySeat ? batterySeat : car.Part("Battery");
                if (!coverSecured) return coverSeat ? coverSeat : car.Part("ValveCover");
                return keyPivot ? keyPivot : car.Part("CabinDashboard");
            }
        }

        public override Transform HintAnchor
        {
            get
            {
                if (!car || !bodyAccess) return null;
                // 1. Diagnose inside driver seat
                if (!inspectedFaultInCabin)
                {
                    if (!bodyAccess.SeatedDriver)
                        return bodyAccess.DriverDoorOpen ? bodyAccess.DriverSeatCue : bodyAccess.DriverHandle;
                    if (keyPos == KeyPos.Off) return keyPivot;
                    return hvacDialPivot;
                }
                // 2. Disassemble passenger under-dash trim & replace recessed blower resistor
                if (!resistorRepaired)
                {
                    if (bodyAccess.SeatedDriver) return bodyAccess.ExitCue;
                    if (!bodyAccess.PassengerDoorOpen && !bodyAccess.SeatedPassenger) return bodyAccess.PassengerHandle;
                    if (!trimRemoved)
                    {
                        for (int i = 0; i < trimBolts.Length; i++)
                            if (trimBolts[i].Steps > 0) return trimBolts[i].Socket;
                        return trimCoverGrab.transform;
                    }
                    if (!oldResistorExtracted)
                    {
                        if (blowerPlugged) return blowerPlugBtn.transform;
                        return oldResistor.transform;
                    }
                    if (!newResistorInstalled)
                        return newResistor.Held ? resistorSeat : newResistor.transform;
                    if (!blowerPlugged) return blowerPlugBtn.transform;
                    if (!trimRefitted)
                        return trimCoverGrab.Held ? trimCoverSeat : trimCoverGrab.transform;
                    for (int i = 0; i < trimBolts.Length; i++)
                        if (trimBolts[i].Steps < 2) return trimBolts[i].Socket;
                }
                // 3. Engine bay: Battery & Valve Cover
                if (!batterySecured || !coverSecured)
                {
                    if (IsSeated) return bodyAccess.ExitCue;
                    if (!bodyAccess.HoodOpen) return bodyAccess.HoodHandle;
                    if (!batterySecured)
                    {
                        if (!oldBatteryExtracted)
                        {
                            if (retainerBolt.Steps > 0) return retainerBolt.Socket;
                            if (clampBolt.Steps > 0) return clampBolt.Socket;
                            return oldBattery.transform;
                        }
                        if (!batterySwapped)
                            return newBattery.Held ? batterySeat : newBattery.transform;
                        if (clampBolt.Steps < 2) return clampBolt.Socket;
                        return retainerBolt.Socket;
                    }
                    if (!oldCoverExtracted)
                    {
                        for (int i = 0; i < valveBolts.Length; i++)
                            if (valveBolts[i].Steps > 0) return valveBolts[i].Socket;
                        return oldCover.transform;
                    }
                    if (!surfaceWiped) return ragGrab.Held ? coverSeat : ragGrab.transform;
                    if (!gasketFitted) return gasketGrab.Held ? gasketSeat : gasketGrab.transform;
                    if (!coverSwapped) return newCover.Held ? coverSeat : newCover.transform;
                    for (int i = 0; i < valveBolts.Length; i++)
                        if (valveBolts[i].Steps < 2) return valveBolts[i].Socket;
                }
                // 4. Final seated ignition & HVAC check
                if (!finalVerified)
                {
                    if (!bodyAccess.SeatedDriver)
                        return bodyAccess.DriverDoorOpen ? bodyAccess.DriverSeatCue : bodyAccess.DriverHandle;
                    if (keyPos != KeyPos.Start) return keyPivot;
                    return hvacDialPivot;
                }
                return IsSeated ? bodyAccess.ExitCue : null;
            }
        }

        protected override string ActionText(Transform target)
        {
            if (!target || !bodyAccess) return "";
            if (target == bodyAccess.DriverHandle) return WorkshopLocale.Tr("Open driver door", "拉开主驾车门");
            if (target == bodyAccess.PassengerHandle) return WorkshopLocale.Tr("Open passenger door", "拉开副驾车门");
            if (target == bodyAccess.HoodHandle) return WorkshopLocale.Tr("Open hood", "抬起引擎盖");
            if (target == bodyAccess.DriverSeatCue) return WorkshopLocale.Tr("Point ray at seat & pull Trigger", "射线指主驾座扣扳机入座");
            if (target == bodyAccess.ExitCue) return WorkshopLocale.Tr("Pull stick back or ray-click door to exit", "摇杆后拉或点内门把手下车");
            if (target == keyPivot) return keyPos == KeyPos.Off
                ? WorkshopLocale.Tr("Turn key ON", "拧钥匙通电")
                : WorkshopLocale.Tr("Start engine", "拧钥匙点火");
            if (target == hvacDialPivot) return !inspectedFaultInCabin
                ? WorkshopLocale.Tr("Test fan speed 2", "试拧空调 2 档")
                : WorkshopLocale.Tr("Verify speeds 1/2/3", "复测空调 1/2/3 档");
            for (int i = 0; i < trimBolts.Length; i++)
                if (trimBolts[i] != null && target == trimBolts[i].Socket)
                    return !trimRemoved
                        ? WorkshopLocale.Tr("Unscrew lower dash trim (Ratchet)", "棘轮拆下手套箱护板螺丝")
                        : WorkshopLocale.Tr("Tighten dash trim screw (Ratchet)", "棘轮拧紧手套箱护板螺丝");
            if (trimCoverGrab && target == trimCoverGrab.transform)
                return !trimRemoved
                    ? WorkshopLocale.Tr("Pull off under-dash trim panel", "取下副驾下护板")
                    : WorkshopLocale.Tr("Pick up under-dash trim panel", "拿起副驾下护板");
            if (target == trimCoverSeat) return WorkshopLocale.Tr("Refit under-dash trim panel", "扣回副驾下护板");
            if (blowerPlugBtn && target == blowerPlugBtn.transform) return blowerPlugged
                ? WorkshopLocale.Tr("Unplug 4-pin harness", "拔下鼓风机线束插头")
                : WorkshopLocale.Tr("Reconnect 4-pin harness", "插回鼓风机线束插头");
            if (oldResistor && target == oldResistor.transform) return WorkshopLocale.Tr("Pull out burnt resistor", "拔出深藏烧蚀调速模块");
            if (newResistor && target == newResistor.transform) return WorkshopLocale.Tr("Take new blower module", "拿起新调速模块");
            if (target == resistorSeat) return WorkshopLocale.Tr("Seat into green guide", "对准绿虚影装入调速模块");
            if (retainerBolt != null && target == retainerBolt.Socket) return !oldBatteryExtracted
                ? WorkshopLocale.Tr("Unbolt battery hold-down (Ratchet)", "棘轮拆下电瓶固定压条")
                : WorkshopLocale.Tr("Tighten battery hold-down (Ratchet)", "棘轮拧紧电瓶固定压条");
            if (clampBolt != null && target == clampBolt.Socket) return !oldBatteryExtracted
                ? WorkshopLocale.Tr("Loosen terminal clamp (Ratchet)", "棘轮松开电瓶极柱卡箍")
                : WorkshopLocale.Tr("Tighten terminal clamp (Ratchet)", "棘轮拧紧电瓶极柱卡箍");
            if (oldBattery && target == oldBattery.transform) return WorkshopLocale.Tr("Lift out weak battery", "提出亏电旧电瓶");
            if (newBattery && target == newBattery.transform) return WorkshopLocale.Tr("Take fresh 12V battery", "拿起全新蓄电池");
            if (target == batterySeat) return WorkshopLocale.Tr("Seat new battery", "对准绿虚影装入新电瓶");
            if (oldCover && target == oldCover.transform) return WorkshopLocale.Tr("Lift off oily valve cover", "掀开渗油气门室盖");
            if (ragGrab && target == ragGrab.transform) return WorkshopLocale.Tr("Take oil wipe cloth", "拿起超细纤维擦油布");
            if (gasketGrab && target == gasketGrab.transform) return WorkshopLocale.Tr("Take rubber gasket", "拿起新橡胶密封垫");
            if (newCover && target == newCover.transform) return WorkshopLocale.Tr("Take clean valve cover", "拿起新气门室盖");
            if (target == gasketSeat) return WorkshopLocale.Tr("Lay gasket onto head deck", "对准绿虚影铺上新密封垫");
            if (target == coverSeat) return !surfaceWiped
                ? WorkshopLocale.Tr("Wipe oil sludge off head rim", "擦净凸轮轴缸盖边缘油泥")
                : WorkshopLocale.Tr("Seat clean valve cover", "对准绿虚影盖回气门室盖");
            return !oldCoverExtracted
                ? WorkshopLocale.Tr("Unbolt valve cover (Ratchet)", "棘轮拆松气门室盖螺栓")
                : WorkshopLocale.Tr("Torque valve cover bolt (Ratchet)", "棘轮拧紧气门室盖螺栓");
        }

        public string NextGoalSummary()
        {
            int done = (inspectedFaultInCabin ? 1 : 0) + (resistorRepaired ? 1 : 0) +
                       (batterySecured ? 1 : 0) + (coverSecured ? 1 : 0) + (finalVerified ? 1 : 0);
            if (finalVerified)
                return WorkshopLocale.Tr("✓ 5/5 DONE — Pull stick back to exit & HAND OVER", "✓ 5/5 全部完成 — 摇杆后拉下车点击「交车」");
            if (!inspectedFaultInCabin)
                return WorkshopLocale.Tr($"[{done}/5] Open door · Ray-click driver seat · Turn key & check HVAC", $"[{done}/5] 拉门用射线指驾驶座入座 · 通电排查仪表与空调");
            if (!resistorRepaired)
                return WorkshopLocale.Tr($"[{done}/5] Passenger dash: unbolt trim cover & swap recessed blower module", $"[{done}/5] 副驾仪表下沿：拆 2 颗螺丝卸下护板，更换深藏鼓风机模块");
            if (!batterySecured)
                return WorkshopLocale.Tr($"[{done}/5] Engine bay: unbolt hold-down & terminal clamp, swap 12V battery", $"[{done}/5] 引擎舱：拆压条与卡箍，更换蓄电池并紧固");
            if (!coverSecured)
                return WorkshopLocale.Tr($"[{done}/5] Engine bay: lift valve cover, wipe head rim, fit gasket & cover", $"[{done}/5] 引擎舱：掀盖露出凸轮轴，擦净油泥换密封垫与新盖");
            return WorkshopLocale.Tr($"[{done}/5] Ray-click driver seat · Start engine & verify HVAC 1/2/3", $"[{done}/5] 射线入座主驾 · 点火启动并复测空调三档");
        }

        public override void Begin(WorkshopShift owner, bool guided)
        {
            shift = owner;
            car = shift.FirstCar;
            if (!car)
            {
                Debug.LogError("CabinJob requires the studio-grade AshfordServiceCar instance.");
                return;
            }
            car.ApplyTrimVariant(1);
            ParkUnusedLegacyLift();
            bodyAccess = gameObject.AddComponent<AshfordBodyAccess>();
            bodyAccess.Build(car, shift, enableHood: true, enableCabinSeats: true, enableBoot: false, seatChangedCallback: Refresh);
            bodyAccess.Changed += Refresh;

            boltAudio = car.GetComponent<PartAudio>();
            boltHexMesh = MechanicalHardware.MakeHexHead();
            BuildAudio();
            BuildCabinControls();
            BuildHiddenUnderdashBlowerService();
            BuildBatteryService();
            BuildValveCoverAndCamshaftService();
            WorkshopLocale.Changed += Refresh;
            Refresh();
        }

        void ParkUnusedLegacyLift()
        {
            var lift = shift.Cart && shift.Cart.parent ? shift.Cart.parent.Find("VehicleLift") : null;
            if (!lift) return;
            HideLegacyLiftMasts(lift);
            foreach (var piece in lift.GetComponentsInChildren<Transform>())
            {
                if (FirstSedanJob.IsWheelTrack(piece.name) || (!piece.GetComponent<Renderer>() && !piece.GetComponent<Collider>())) continue;
                parkedLiftParts.Add(piece.gameObject);
                piece.gameObject.SetActive(false);
            }
        }

        void BuildAudio()
        {
            const int rate = 22050;
            var rng = new System.Random(204);
            var bData = new float[rate];
            float n = 0f;
            for (int i = 0; i < rate; i++)
            {
                n = n * .88f + ((float)rng.NextDouble() - .5f) * .18f;
                bData[i] = n + .025f * Mathf.Sin(2f * Mathf.PI * 82f * i / rate);
            }
            blowerClip = AudioClip.Create("CabinHvacBlower", rate, 1, rate, false);
            blowerClip.SetData(bData, 0);
            cabinBlowerAudio = Own(car.Frame, "Cabin blower audio", new Vector3(.38f, .74f, .52f)).gameObject.AddComponent<AudioSource>();
            cabinBlowerAudio.clip = blowerClip;
            cabinBlowerAudio.loop = true;
            cabinBlowerAudio.playOnAwake = false;
            cabinBlowerAudio.spatialBlend = 1f;
            cabinBlowerAudio.minDistance = .35f;
            cabinBlowerAudio.maxDistance = 3.2f;
            cabinBlowerAudio.volume = 0f;
            cabinBlowerAudio.Play();

            var eData = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float t = (float)i / rate;
                eData[i] = .14f * Mathf.Sin(2f * Mathf.PI * 34f * t) +
                           .09f * Mathf.Sin(2f * Mathf.PI * 68f * t) +
                           .04f * Mathf.Sin(2f * Mathf.PI * 102f * t) +
                           ((float)rng.NextDouble() - .5f) * .03f;
            }
            idleClip = AudioClip.Create("AshfordIdle", rate, 1, rate, false);
            idleClip.SetData(eData, 0);
            engineIdleAudio = Own(car.Frame, "Engine idle audio", new Vector3(0f, .76f, 1.42f)).gameObject.AddComponent<AudioSource>();
            engineIdleAudio.clip = idleClip;
            engineIdleAudio.loop = true;
            engineIdleAudio.playOnAwake = false;
            engineIdleAudio.spatialBlend = 1f;
            engineIdleAudio.minDistance = .65f;
            engineIdleAudio.maxDistance = 5.5f;
            engineIdleAudio.volume = 0f;
            engineIdleAudio.Play();
        }

        void BuildCabinControls()
        {
            // 1. Steering-Column Ignition Key + Flush Center-Console HVAC Rotary Dial (operable by hand OR short ray!)
            var ignAnchor = Own(car.Frame, "Steering column ignition", new Vector3(-.235f, .865f, .310f));
            ignAnchor.localRotation = Quaternion.Euler(-8f, 18f, 0f);
            var ignFbx = OverhaulPartLibrary.Spawn("CabinIgnitionAndHvac", ignAnchor);
            if (ignFbx)
            {
                var hvacPart = OverhaulPartLibrary.FindDeep(ignFbx.transform, "HvacDialAssembly");
                if (hvacPart)
                {
                    hvacPart.SetParent(car.Frame, false);
                    hvacPart.localPosition = new Vector3(.018f, .848f, .474f);
                    hvacPart.localRotation = Quaternion.Euler(-6f, 0f, 0f);
                    hvacPart.localScale = Vector3.one * .78f;
                    hvacDialPivot = OverhaulPartLibrary.FindDeep(hvacPart, "HvacDialPivot") ?? hvacPart;
                }
                keyPivot = OverhaulPartLibrary.FindDeep(ignFbx.transform, "KeyPivot") ?? ignAnchor;
            }
            else
            {
                keyPivot = Node(ignAnchor, "FallbackKeyPivot", Vector3.zero);
                var kBox = Box(keyPivot, "KeyFob", V(0, 0, -.02f), V(.012f, .028f, .042f), Recess);
                kBox.GetComponent<Collider>().enabled = false;
                var hvacFallback = Own(car.Frame, "Center HVAC dial", new Vector3(.02f, .855f, .452f));
                hvacFallback.localRotation = Quaternion.Euler(-10f, 0f, 0f);
                hvacDialPivot = Node(hvacFallback, "FallbackDial", Vector3.zero);
                var knob = WorkshopProps.Node(hvacDialPivot, "Knob", Vector3.zero);
                knob.AddComponent<MeshFilter>().sharedMesh = WorkshopToolModels.BuildKnurledKnobMesh(.048f, .024f);
                knob.AddComponent<MeshRenderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
            }

            var keyHit = Node(keyPivot, "Ignition key trigger", new Vector3(0, 0, -.02f));
            keyHit.gameObject.SetActive(false);
            var keyCol = keyHit.gameObject.AddComponent<BoxCollider>();
            keyCol.size = new Vector3(.085f, .085f, .095f);
            keyCol.isTrigger = true;
            var keyBtn = WorkshopProps.Button(keyHit.gameObject, CycleIgnitionKey);
            keyBtn.MaxRayDistance = 1.65f;
            keyBtn.PromptProvider = () => keyPos == KeyPos.Off
                ? WorkshopLocale.Tr("Trigger · Turn ignition ON", "扳机 · 拧钥匙通电")
                : keyPos == KeyPos.AccOn
                    ? WorkshopLocale.Tr("Trigger · Crank starter", "扳机 · 拧钥匙点火")
                    : WorkshopLocale.Tr("Trigger · Turn ignition OFF", "扳机 · 关闭点火");
            keyBtn.colliders.Clear();
            keyBtn.colliders.Add(keyCol);
            keyHit.gameObject.SetActive(true);

            var dialHit = Node(hvacDialPivot, "HVAC speed dial trigger", Vector3.zero);
            dialHit.gameObject.SetActive(false);
            var dialCol = dialHit.gameObject.AddComponent<BoxCollider>();
            dialCol.size = new Vector3(.095f, .095f, .080f);
            dialCol.isTrigger = true;
            var dialBtn = WorkshopProps.Button(dialHit.gameObject, CycleFanSpeed);
            dialBtn.MaxRayDistance = 1.65f;
            dialBtn.PromptProvider = () => WorkshopLocale.Tr("Trigger · Cycle fan speed 1/2/3", "扳机 · 切换空调 1/2/3 档");
            dialBtn.colliders.Clear();
            dialBtn.colliders.Add(dialCol);
            dialHit.gameObject.SetActive(true);

            var hvacLabelNode = Own(car.Frame, "HVAC readout", new Vector3(.018f, .892f, .464f));
            hvacLabelNode.localRotation = Quaternion.Euler(8f, 0f, 0f);
            hvacReadout = Text(hvacLabelNode, "OFF", Vector3.zero, .014f);
            hvacReadout.color = Alloy;
            WorkshopLocale.Apply(hvacReadout);

            // 2. Diegetic Flush Instrument Cluster Telltale Lenses embedded directly in the upper binnacle warning strip!
            var cluster = Own(car.Frame, "Embedded gauge telltales", new Vector3(-.393f, 1.064f, .482f));
            cluster.localRotation = Quaternion.Euler(8f, 0f, 0f);
            lampBattery = MakeFlushTelltale(cluster, "BAT", -.044f);
            lampOil = MakeFlushTelltale(cluster, "OIL", 0f);
            lampHvac = MakeFlushTelltale(cluster, "FAN", .044f);
            dashStatusText = Text(cluster, "", new Vector3(0, -.092f, -.004f), .0095f);
            dashStatusText.color = Alloy;
            WorkshopLocale.Apply(dashStatusText);
        }

        Renderer MakeFlushTelltale(Transform parent, string caption, float x)
        {
            var bulb = Box(parent, caption + " telltale lens", new Vector3(x, .005f, 0f), new Vector3(.028f, .0095f, .0016f), Recess);
            bulb.GetComponent<Collider>().enabled = false;
            var r = bulb.GetComponent<Renderer>();
            r.sharedMaterial = OverhaulPartLibrary.DashOffMat;
            var t = Text(parent, caption, new Vector3(x, .005f, -.0018f), .0074f);
            t.color = new Color(1f, 1f, 1f, .92f);
            t.fontStyle = FontStyles.Bold;
            return r;
        }

        void BuildHiddenUnderdashBlowerService()
        {
            // Flush passenger lower dash mounting frame recessed cleanly into Ashford64's lower glovebox underside (Z >= 0.48m)!
            var underdashAnchor = Own(car.Frame, "Passenger underdash assembly", new Vector3(.435f, .615f, .512f));
            underdashAnchor.localRotation = Quaternion.Euler(14f, 0f, 0f);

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
                var fallbackDuct = Box(underdashAnchor, "Fallback plenum", new Vector3(0f, .01f, .065f), new Vector3(.32f, .13f, .09f), Recess);
                fallbackDuct.GetComponent<Collider>().enabled = false;
                fallbackDuct.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            }

            // Deep recessed blower resistor socket + 4-pin harness plug INSIDE the concealed plenum!
            resistorSeat = Node(underdashAnchor, "Recessed blower resistor socket", new Vector3(-.042f, .012f, .048f));
            blowerPlugBtn = Key(underdashAnchor, "Blower 4-pin harness plug", new Vector3(.028f, -.010f, .034f), new Vector3(.046f, .034f, .040f), Teal, ToggleBlowerPlug);
            blowerPlugBtn.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            blowerPlugBtn.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            blowerPlugBtn.GetComponent<BoxCollider>().isTrigger = true;
            var plugPush = blowerPlugBtn.GetComponent<WorkshopPushButton>();
            plugPush.MaxRayDistance = 1.65f;
            plugPush.PromptProvider = () => blowerPlugged
                ? WorkshopLocale.Tr("Trigger · Unplug 4-pin harness", "扳机 · 拔下 4 针防水插头")
                : WorkshopLocale.Tr("Trigger · Reconnect 4-pin harness", "扳机 · 插回 4 针防水插头");

            // Removable flush factory vinyl kick-panel cover + 2 real hex trim bolts!
            trimCoverSeat = Node(underdashAnchor, "Underdash trim cover seat", Vector3.zero);
            float surface = CartSurfaceY();
            trimCartSlot = Own(shift.Cart, "Trim panel rest", new Vector3(0f, surface + .035f, -.25f));

            var coverRoot = Own(trimCoverSeat, "Passenger under-dash trim panel", Vector3.zero);
            var coverCol = coverRoot.gameObject.AddComponent<BoxCollider>();
            coverCol.size = new Vector3(.38f, .155f, .032f);
            if (coverVisual)
            {
                coverVisual.SetParent(coverRoot, false);
                coverVisual.localPosition = Vector3.zero;
                coverVisual.localRotation = Quaternion.identity;
            }
            else
            {
                var fbCover = Box(coverRoot, "Fallback trim cover", Vector3.zero, new Vector3(.37f, .15f, .014f), Recess);
                fbCover.GetComponent<Collider>().enabled = false;
                fbCover.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.TrimVinylMat;
            }
            trimCoverGrab = Pickable(coverRoot, coverCol, ReleaseTrimCover);
            trimCoverGrab.AllowRayGrab = true;
            trimCoverGrab.MaxRayGrabDistance = 1.85f;
            trimCoverGrab.CanGrab = () => !resistorRepaired && AllTrimBolts(0) &&
                (bodyAccess.PassengerDoorOpen || bodyAccess.SeatedPassenger || trimRemoved);
            trimCoverGrab.LockedPrompt = WorkshopLocale.Tr("Unscrew the 2 lower bolts with the ratchet first", "先用棘轮松开下方 2 颗护板螺丝");
            trimCoverGhost = new PartFitGhost(trimCoverSeat, coverRoot);

            // 2 real ratchet-operable hex screws along the lower mounting tabs of the kick-panel!
            float[] tabX = { -.148f, .148f };
            for (int i = 0; i < 2; i++)
            {
                var tb = new SocketFastener(underdashAnchor, "Underdash trim screw " + (i + 1),
                    new Vector3(tabX[i], -.068f, -.008f), new MechanicalBolt(true, OnTrimBoltChanged));
                tb.Socket.localRotation = Quaternion.Euler(-90f, 0f, 0f); // Bolt head faces outward (-Z) toward passenger footwell!
                tb.Head.GetComponent<MeshFilter>().sharedMesh = boltHexMesh;
                tb.AllowsTurn = loosen => (bodyAccess.PassengerDoorOpen || bodyAccess.SeatedPassenger) &&
                    (loosen ? !trimRemoved : (newResistorInstalled && blowerPlugged && trimRefitted));
                trimBolts[i] = tb;
                allFasteners.Add(tb);
            }

            // Cart slots for blower modules
            resistorUsedSlot = Own(shift.Cart, "Used resistor slot", new Vector3(-.22f, surface + .034f, -.47f));
            resistorNewSlot = Own(shift.Cart, "New resistor slot", new Vector3(-.02f, surface + .034f, -.47f));
            AddCartSlotMarker(shift.Cart, new Vector3(-.22f, surface + .002f, -.47f), .14f, .10f, WorkshopLocale.Tr("OLD HVAC", "旧鼓风机模块"));
            AddCartSlotMarker(shift.Cart, new Vector3(-.02f, surface + .002f, -.47f), .14f, .10f, WorkshopLocale.Tr("NEW HVAC", "新鼓风机模块"));

            oldResistor = CreateResistorGrab("Burnt blower resistor", resistorSeat, worn: true, ReleaseOldResistor);
            oldResistor.AllowRayGrab = true;
            oldResistor.MaxRayGrabDistance = 1.75f;
            oldResistor.CanGrab = () => trimRemoved && (!blowerPlugged || oldResistorExtracted);
            oldResistor.LockedPrompt = WorkshopLocale.Tr("Unplug the teal 4-pin harness first", "请先扳机拔下青色 4 针插头");

            newResistor = CreateResistorGrab("New blower resistor", resistorNewSlot, worn: false, ReleaseNewResistor);
            newResistor.AllowRayGrab = true;
            newResistor.MaxRayGrabDistance = 1.85f;
            newResistor.CanGrab = () => !resistorRepaired && (!newResistorInstalled || !blowerPlugged);
            resistorGhost = new PartFitGhost(resistorSeat, newResistor.transform);
        }

        WorkshopGrab CreateResistorGrab(string title, Transform home, bool worn, System.Action<WorkshopGrab> onRelease)
        {
            var root = Own(home, title, Vector3.zero);
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(.105f, .068f, .062f);
            var fbx = OverhaulPartLibrary.Spawn("BlowerResistorModule", root, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            if (fbx && worn)
            {
                foreach (var r in fbx.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.Contains("CoolingFin") || r.name.Contains("Heatsink"))
                        r.sharedMaterial = OverhaulPartLibrary.OxidizedBurnMat;
            }
            else if (!fbx)
            {
                var box = Box(root, "Resistor body", Vector3.zero, new Vector3(.092f, .052f, .042f), worn ? Recess : Alloy);
                box.GetComponent<Collider>().enabled = false;
                box.GetComponent<Renderer>().sharedMaterial = worn ? OverhaulPartLibrary.OxidizedBurnMat : WorkshopToolModels.BrushedAlloy;
            }
            return Pickable(root, col, onRelease);
        }

        void BuildBatteryService()
        {
            var battOrig = car.Part("Battery");
            Vector3 battCenterLocal = car.Frame.InverseTransformPoint(battOrig.GetComponent<Renderer>().bounds.center);
            batterySeat = Own(car.Frame, "Battery tray seat", battCenterLocal);
            batterySeat.localRotation = Quaternion.identity;
            car.Visible("Battery", false);
            car.Visible("BatteryClamps", true);
            car.Visible("BatteryClampsLoose", false);
            if (car.HasPart("BatteryRetainer")) car.Visible("BatteryRetainer", true);

            // 1) Base hold-down retainer bolt + 2) Positive terminal clamp bolt
            retainerBolt = new SocketFastener(car.Frame, "Battery hold-down bolt", new Vector3(.425f, .645f, 1.622f),
                new MechanicalBolt(true, OnBatteryBoltChanged));
            retainerBolt.Head.GetComponent<MeshFilter>().sharedMesh = boltHexMesh;
            retainerBolt.AllowsTurn = loosen => bodyAccess.HoodOpen && (loosen ? !oldBatteryExtracted : batterySwapped);
            allFasteners.Add(retainerBolt);

            clampBolt = new SocketFastener(car.Frame, "Battery clamp nut", new Vector3(.429f, .792f, 1.405f),
                new MechanicalBolt(true, OnBatteryBoltChanged));
            clampBolt.Head.GetComponent<MeshFilter>().sharedMesh = boltHexMesh;
            clampBolt.AllowsTurn = loosen => bodyAccess.HoodOpen && (loosen ? !oldBatteryExtracted : batterySwapped);
            allFasteners.Add(clampBolt);

            float surface = CartSurfaceY();
            batteryUsedSlot = Own(shift.Cart, "Used battery slot", new Vector3(-.19f, surface + .110f, -.25f));
            batteryNewSlot = Own(shift.Cart, "New battery slot", new Vector3(.17f, surface + .110f, -.25f));
            AddCartSlotMarker(shift.Cart, new Vector3(-.19f, surface + .002f, -.25f), .24f, .20f, WorkshopLocale.Tr("OLD BATTERY", "旧蓄电池"));
            AddCartSlotMarker(shift.Cart, new Vector3(.17f, surface + .002f, -.25f), .24f, .20f, WorkshopLocale.Tr("NEW BATTERY", "新蓄电池"));

            oldBattery = CreateBatteryGrab("Weak 12V battery", batterySeat, worn: true, ReleaseOldBattery);
            oldBattery.AllowRayGrab = true;
            oldBattery.MaxRayGrabDistance = 1.75f;
            oldBattery.CanGrab = () => oldBatteryExtracted || (bodyAccess.HoodOpen && clampBolt.Steps == 0 && retainerBolt.Steps == 0);
            oldBattery.LockedPrompt = WorkshopLocale.Tr("Unbolt hold-down bar & terminal clamp with ratchet first", "先用棘轮松开电瓶压条与极柱卡箍螺栓");

            newBattery = CreateBatteryGrab("Fresh 12V battery", batteryNewSlot, worn: false, ReleaseNewBattery);
            newBattery.AllowRayGrab = true;
            newBattery.MaxRayGrabDistance = 1.85f;
            newBattery.CanGrab = () => !batterySecured && (!batterySwapped || (clampBolt.Steps == 0 && retainerBolt.Steps == 0));
            batteryGhost = new PartFitGhost(batterySeat, newBattery.transform);
        }

        WorkshopGrab CreateBatteryGrab(string title, Transform home, bool worn, System.Action<WorkshopGrab> onRelease)
        {
            var battSource = car.Part("Battery");
            var root = Own(car.Frame, title, Vector3.zero);
            root.SetPositionAndRotation(battSource.position, car.Frame.rotation);
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(.25f, .21f, .22f);
            var copy = car.CopyVisual("Battery", root);
            if (copy)
            {
                Vector3 localCenter = root.InverseTransformPoint(copy.bounds.center);
                copy.transform.localPosition -= localCenter;
                if (worn)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", new Color(.56f, .50f, .44f, 1f));
                    copy.SetPropertyBlock(mpb);
                }
            }
            var badge = Box(root, worn ? "Corroded badge" : "Fresh charge badge", new Vector3(0, .108f, 0), new Vector3(.12f, .006f, .042f), worn ? Red : Green);
            badge.GetComponent<Collider>().enabled = false;
            var grab = Pickable(root, col, onRelease);
            grab.Dock(home, Vector3.zero, Quaternion.identity);
            return grab;
        }

        void BuildValveCoverAndCamshaftService()
        {
            var coverOrig = car.Part("ValveCover");
            Vector3 coverCenterLocal = car.Frame.InverseTransformPoint(coverOrig.GetComponent<Renderer>().bounds.center);
            coverSeat = Own(car.Frame, "Valve cover seat", coverCenterLocal);
            coverSeat.localRotation = Quaternion.identity;
            car.Visible("ValveCover", false);

            // Real 3D OHC camshaft, 8 cam lobes, bearing bridges & timing sprocket hidden inside the head!
            var camHeadAnchor = Own(car.Frame, "OHC camshaft valvetrain interior", new Vector3(0f, .758f, 1.415f));
            OverhaulPartLibrary.Spawn("CamshaftHeadInterior", camHeadAnchor);

            gasketSeat = Own(car.Frame, "Cylinder head gasket seat", new Vector3(0f, .768f, 1.415f));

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
                var bolt = new SocketFastener(car.Frame, "Valve cover bolt " + (i + 1), boltPositions[i],
                    new MechanicalBolt(true, OnValveBoltChanged));
                bolt.Head.GetComponent<MeshFilter>().sharedMesh = boltHexMesh;
                bolt.AllowsTurn = loosen => bodyAccess.HoodOpen && (loosen ? !oldCoverExtracted : coverSwapped);
                valveBolts[i] = bolt;
                allFasteners.Add(bolt);
            }

            // Wet oil sludge film around the machined camshaft head flange (wiped clean by microfiber cloth!)
            oilResidueGroup = Own(car.Frame, "Cylinder head oil residue", new Vector3(0f, .769f, 1.415f)).gameObject;
            foreach (float sx in new[] { -.188f, .188f })
            {
                var strip = Box(oilResidueGroup.transform, "Oil leak strip", new Vector3(sx, 0f, 0f), new Vector3(.028f, .005f, .52f), Recess);
                strip.GetComponent<Collider>().enabled = false;
                strip.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.OilSheenMat;
            }
            foreach (float sz in new[] { -.255f, .255f })
            {
                var strip = Box(oilResidueGroup.transform, "Oil leak end", new Vector3(0f, 0f, sz), new Vector3(.40f, .005f, .028f), Recess);
                strip.GetComponent<Collider>().enabled = false;
                strip.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.OilSheenMat;
            }

            float surface = CartSurfaceY();
            coverUsedSlot = Own(shift.Cart, "Used cover slot", new Vector3(-.19f, surface + .062f, .16f));
            coverNewSlot = Own(shift.Cart, "New cover slot", new Vector3(.17f, surface + .062f, .16f));
            gasketSlot = Own(shift.Cart, "New gasket slot", new Vector3(-.19f, surface + .018f, .46f));
            ragRest = Own(shift.Cart, "Oil rag slot", new Vector3(.19f, surface + .024f, -.47f));
            AddCartSlotMarker(shift.Cart, new Vector3(-.19f, surface + .002f, .16f), .22f, .28f, WorkshopLocale.Tr("OLD COVER", "旧气门室盖"));
            AddCartSlotMarker(shift.Cart, new Vector3(.17f, surface + .002f, .16f), .22f, .28f, WorkshopLocale.Tr("NEW COVER", "新气门室盖"));
            AddCartSlotMarker(shift.Cart, new Vector3(-.19f, surface + .002f, .46f), .20f, .18f, WorkshopLocale.Tr("GASKET", "新密封垫"));
            AddCartSlotMarker(shift.Cart, new Vector3(.19f, surface + .002f, -.47f), .16f, .12f, WorkshopLocale.Tr("OIL RAG", "擦油布"));

            oldCover = CreateValveCoverGrab("Oily valve cover", coverSeat, oily: true, ReleaseOldCover);
            oldCover.AllowRayGrab = true;
            oldCover.MaxRayGrabDistance = 1.75f;
            oldCover.CanGrab = () => oldCoverExtracted || (bodyAccess.HoodOpen && AllValveBolts(0));
            oldCover.LockedPrompt = WorkshopLocale.Tr("Unbolt all 4 valve cover bolts with the ratchet first", "先用棘轮松开四周 4 颗气门室盖螺栓");

            newCover = CreateValveCoverGrab("Clean valve cover", coverNewSlot, oily: false, ReleaseNewCover);
            newCover.AllowRayGrab = true;
            newCover.MaxRayGrabDistance = 1.85f;
            newCover.CanGrab = () => !coverSecured && (!coverSwapped || AllValveBolts(0));
            coverGhost = new PartFitGhost(coverSeat, newCover.transform);

            var gasketRoot = Own(gasketSlot, "New rubber valve gasket", Vector3.zero);
            var gCol = gasketRoot.gameObject.AddComponent<BoxCollider>();
            gCol.size = new Vector3(.38f, .032f, .50f);
            var gFbx = OverhaulPartLibrary.Spawn("ValveCoverGasket", gasketRoot);
            Transform ragVisual = null;
            if (gFbx)
            {
                ragVisual = OverhaulPartLibrary.FindDeep(gFbx.transform, "OilWipeRagRoot");
                if (ragVisual) ragVisual.SetParent(null, false);
                gasketRoot.localScale = Vector3.one * .52f;
            }
            else
            {
                var fb = Box(gasketRoot, "Fallback gasket", Vector3.zero, new Vector3(.36f, .012f, .48f), Teal);
                fb.GetComponent<Collider>().enabled = false;
            }
            gasketGrab = Pickable(gasketRoot, gCol, ReleaseGasket);
            gasketGrab.AllowRayGrab = true;
            gasketGrab.MaxRayGrabDistance = 1.85f;
            gasketGrab.CanGrab = () => !gasketFitted;
            gasketGhost = new PartFitGhost(gasketSeat, gasketRoot, 1f);

            var ragRoot = Own(ragRest, "Shop oil wipe rag", Vector3.zero);
            var rCol = ragRoot.gameObject.AddComponent<BoxCollider>();
            rCol.size = new Vector3(.15f, .042f, .15f);
            if (ragVisual)
            {
                ragVisual.SetParent(ragRoot, false);
                ragVisual.localPosition = Vector3.zero;
            }
            else
            {
                var rb = Box(ragRoot, "Fallback rag", Vector3.zero, new Vector3(.14f, .022f, .14f), Amber);
                rb.GetComponent<Collider>().enabled = false;
                rb.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.MicrofiberClothMat;
            }
            ragGrab = Pickable(ragRoot, rCol, g => PartPlacementHelper.ReleaseExtractedPart(shift, g, ragRest));
            ragGrab.AllowRayGrab = true;
            ragGrab.MaxRayGrabDistance = 1.85f;
        }

        WorkshopGrab CreateValveCoverGrab(string title, Transform home, bool oily, System.Action<WorkshopGrab> onRelease)
        {
            var coverSource = car.Part("ValveCover");
            var root = Own(car.Frame, title, Vector3.zero);
            root.SetPositionAndRotation(coverSource.position, car.Frame.rotation);
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(.38f, .12f, .52f);
            var copy = car.CopyVisual("ValveCover", root);
            if (copy)
            {
                Vector3 localCenter = root.InverseTransformPoint(copy.bounds.center);
                copy.transform.localPosition -= localCenter;
                if (oily)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_BaseColor", new Color(.52f, .44f, .36f, 1f));
                    copy.SetPropertyBlock(mpb);
                }
            }
            var grab = Pickable(root, col, onRelease);
            grab.Dock(home, Vector3.zero, Quaternion.identity);
            return grab;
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

        bool AllTrimBolts(int depth)
        {
            for (int i = 0; i < trimBolts.Length; i++)
                if (trimBolts[i] == null || trimBolts[i].Steps != depth) return false;
            return true;
        }

        bool AllValveBolts(int depth)
        {
            for (int i = 0; i < valveBolts.Length; i++)
                if (valveBolts[i] == null || valveBolts[i].Steps != depth) return false;
            return true;
        }

        // =========================================================================
        // Interactions: Ignition, HVAC, Underdash Trim & Blower, Battery, Valve Cover
        // =========================================================================
        void CycleIgnitionKey()
        {
            bool repairsDone = resistorRepaired && batterySecured && coverSecured;
            if (keyPos == KeyPos.Off)
            {
                keyPos = KeyPos.AccOn;
                WorkshopAtmosphere.PlayUiClick();
            }
            else if (keyPos == KeyPos.AccOn)
            {
                if (repairsDone)
                {
                    keyPos = KeyPos.Start;
                    WorkshopAtmosphere.PlayEngineStartHealthy();
                }
                else
                {
                    WorkshopAtmosphere.PlayRatchetClick();
                    shift.Inform(WorkshopLocale.Tr(
                        "Weak battery & oil fault active — disassemble passenger trim, swap battery & valve cover gasket first.",
                        "电瓶亏电且油压灯告警：请先拆下副驾护板换调速模块，并在引擎舱更换蓄电池与气门室盖垫。"));
                    keyPos = KeyPos.AccOn;
                }
            }
            else
            {
                keyPos = KeyPos.Off;
                WorkshopAtmosphere.PlayUiClick();
            }
            speedHoldTimer = 0f;
            Click(keyPivot);
            Refresh();
        }

        void CycleFanSpeed()
        {
            fanSpeed = fanSpeed >= 3 ? 1 : fanSpeed + 1;
            speedHoldTimer = 0f;
            WorkshopAtmosphere.PlayRatchetClick();
            Click(hvacDialPivot);
            Refresh();
        }

        void OnTrimBoltChanged()
        {
            CheckResistorComplete();
            Refresh();
        }

        void ReleaseTrimCover(WorkshopGrab grab)
        {
            if (!trimRemoved)
            {
                if (Distance(grab.transform, trimCoverSeat) > .11f)
                {
                    trimRemoved = true;
                    trimRefitted = false;
                    WorkshopAtmosphere.PlayHoodClunk();
                    PartPlacementHelper.ReleaseExtractedPart(shift, grab, trimCartSlot, Quaternion.Euler(90f, 0f, 0f));
                }
                else grab.Dock(trimCoverSeat, Vector3.zero, Quaternion.identity);
            }
            else
            {
                // Ready to refit once new resistor is seated & harness plugged back in!
                if (newResistorInstalled && blowerPlugged && Distance(grab.transform, trimCoverSeat) <= .24f)
                {
                    trimRefitted = true;
                    grab.Dock(trimCoverSeat, Vector3.zero, Quaternion.identity);
                    WorkshopAtmosphere.PlayHoodClunk();
                    Click(trimCoverSeat);
                }
                else
                {
                    trimRefitted = false;
                    PartPlacementHelper.ReleaseExtractedPart(shift, grab, trimCartSlot, Quaternion.Euler(90f, 0f, 0f));
                }
            }
            CheckResistorComplete();
            Refresh();
        }

        void ToggleBlowerPlug()
        {
            if (!trimRemoved)
            {
                Fail("trim-cover", WorkshopLocale.Tr("Unscrew & remove the lower glovebox trim panel first.", "请先用棘轮拆下副驾手套箱下护板。"));
                return;
            }
            if (oldResistorExtracted && !newResistorInstalled)
            {
                Fail("plug", WorkshopLocale.Tr("Insert the new blower resistor module before plugging in.", "请先装入新鼓风机模块再插回线束。"));
                return;
            }
            blowerPlugged = !blowerPlugged;
            WorkshopAtmosphere.PlayUiClick();
            Click(blowerPlugBtn.transform);
            CheckResistorComplete();
            Refresh();
        }

        void ReleaseOldResistor(WorkshopGrab grab)
        {
            // Once pulled > 13cm out of the duct, the cavity is immediately freed and NEVER snaps back into the car!
            if (!oldResistorExtracted && Distance(grab.transform, resistorSeat) <= .13f)
            {
                grab.Dock(resistorSeat, Vector3.zero, Quaternion.identity);
                Refresh();
                return;
            }
            oldResistorExtracted = true;
            PartPlacementHelper.ReleaseExtractedPart(shift, grab, resistorUsedSlot);
            Refresh();
        }

        void ReleaseNewResistor(WorkshopGrab grab)
        {
            PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, resistorSeat, .21f, resistorNewSlot, Quaternion.identity,
                canInstall: () => trimRemoved && oldResistorExtracted,
                onInstalled: () =>
                {
                    newResistorInstalled = true;
                    WorkshopAtmosphere.PlayRatchetClick();
                },
                onBlocked: () => Fail("resistor-slot", WorkshopLocale.Tr("Pull out the burnt resistor first.", "请先拔出烧蚀的旧调速模块。")));
            CheckResistorComplete();
            Refresh();
        }

        void CheckResistorComplete()
        {
            if (!resistorRepaired && newResistorInstalled && blowerPlugged && trimRefitted && AllTrimBolts(2))
            {
                resistorRepaired = true;
                WorkshopAtmosphere.CelebrateStep(trimCoverSeat.position);
            }
        }

        void OnBatteryBoltChanged()
        {
            bool clamped = clampBolt.Steps == 2;
            bool retained = retainerBolt.Steps == 2;
            car.Visible("BatteryClamps", clamped);
            car.Visible("BatteryClampsLoose", !clamped);
            if (car.HasPart("BatteryRetainer")) car.Visible("BatteryRetainer", retained);
            if (!batterySecured && batterySwapped && clamped && retained)
            {
                batterySecured = true;
                WorkshopAtmosphere.CelebrateStep(batterySeat.position);
            }
            Refresh();
        }

        void ReleaseOldBattery(WorkshopGrab grab)
        {
            if (!oldBatteryExtracted && Distance(grab.transform, batterySeat) <= .15f)
            {
                grab.Dock(batterySeat, Vector3.zero, Quaternion.identity);
                Refresh();
                return;
            }
            oldBatteryExtracted = true;
            PartPlacementHelper.ReleaseExtractedPart(shift, grab, batteryUsedSlot);
            Refresh();
        }

        void ReleaseNewBattery(WorkshopGrab grab)
        {
            PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, batterySeat, .26f, batteryNewSlot, Quaternion.identity,
                canInstall: () => bodyAccess.HoodOpen && oldBatteryExtracted,
                onInstalled: () =>
                {
                    batterySwapped = true;
                    WorkshopAtmosphere.PlayHoodClunk();
                });
            Refresh();
        }

        void OnValveBoltChanged()
        {
            if (!coverSecured && coverSwapped && AllValveBolts(2))
            {
                coverSecured = true;
                WorkshopAtmosphere.CelebrateStep(coverSeat.position);
            }
            Refresh();
        }

        void ReleaseOldCover(WorkshopGrab grab)
        {
            if (!oldCoverExtracted && Distance(grab.transform, coverSeat) <= .16f)
            {
                grab.Dock(coverSeat, Vector3.zero, Quaternion.identity);
                Refresh();
                return;
            }
            oldCoverExtracted = true;
            PartPlacementHelper.ReleaseExtractedPart(shift, grab, coverUsedSlot);
            Refresh();
        }

        void ReleaseGasket(WorkshopGrab grab)
        {
            bool fitted = PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, gasketSeat, .26f, gasketSlot, Quaternion.identity,
                canInstall: () => bodyAccess.HoodOpen && oldCoverExtracted && surfaceWiped,
                onInstalled: () =>
                {
                    gasketFitted = true;
                    grab.transform.localScale = Vector3.one;
                    WorkshopAtmosphere.CelebrateStep(gasketSeat.position);
                },
                onBlocked: () =>
                {
                    if (!surfaceWiped)
                        Fail("wipe", WorkshopLocale.Tr("Wipe the dark oil sludge off the camshaft head rim first.", "请先用擦油布擦净缸盖边缘机油油泥再铺密封垫。"));
                });
            if (!fitted && !gasketFitted) grab.transform.localScale = Vector3.one * .52f;
            Refresh();
        }

        void ReleaseNewCover(WorkshopGrab grab)
        {
            PartPlacementHelper.ReleaseInstallablePart(
                shift, grab, coverSeat, .26f, coverNewSlot, Quaternion.identity,
                canInstall: () => bodyAccess.HoodOpen && oldCoverExtracted && gasketFitted,
                onInstalled: () =>
                {
                    coverSwapped = true;
                    WorkshopAtmosphere.PlayHoodClunk();
                },
                onBlocked: () =>
                {
                    if (!gasketFitted)
                        Fail("gasket", WorkshopLocale.Tr("Lay the new rubber gasket onto the head rim first.", "请先铺上新的橡胶密封垫再装气门室盖。"));
                });
            Refresh();
        }

        void Update()
        {
            if (!car || !shift) return;
            if (shift.Paused)
            {
                if (cabinBlowerAudio) cabinBlowerAudio.volume = 0f;
                if (engineIdleAudio) engineIdleAudio.volume = 0f;
                return;
            }
            if (shift.PanelOpen) return;

            if (trackingEpoch != shift.Player.TrackingEpoch)
            {
                trackingEpoch = shift.Player.TrackingEpoch;
                ragTouching = false;
                SocketFastener.Disengage(ref engagedBolt, pawl);
            }

            // Unified ratchet sampling across under-dash trim screws AND engine-bay bolts!
            if (shift.Player.RatchetHeld && shift.Player.RatchetTip)
                SocketFastener.SamplePose(shift, allFasteners, ref engagedBolt, pawl, boltAudio, null,
                    shift.Player.RatchetTip, shift.Player.Loosen);
            else
                SocketFastener.Disengage(ref engagedBolt, pawl);

            if (bodyAccess.HoodOpen && !IsSeated)
                SampleOilWipe();
            else
                ragTouching = false;

            // Update translucent fit ghosts whenever corresponding parts are held!
            resistorGhost?.Refresh(trimRemoved && oldResistorExtracted && !newResistorInstalled && newResistor && newResistor.Held,
                newResistor ? newResistor.transform.position : Vector3.zero, .21f);
            trimCoverGhost?.Refresh(trimRemoved && !trimRefitted && newResistorInstalled && blowerPlugged && trimCoverGrab && trimCoverGrab.Held,
                trimCoverGrab ? trimCoverGrab.transform.position : Vector3.zero, .24f);
            batteryGhost?.Refresh(oldBatteryExtracted && !batterySwapped && newBattery && newBattery.Held,
                newBattery ? newBattery.transform.position : Vector3.zero, .26f);
            gasketGhost?.Refresh(oldCoverExtracted && surfaceWiped && !gasketFitted && gasketGrab && gasketGrab.Held,
                gasketGrab ? gasketGrab.transform.position : Vector3.zero, .26f);
            coverGhost?.Refresh(oldCoverExtracted && gasketFitted && !coverSwapped && newCover && newCover.Held,
                newCover ? newCover.transform.position : Vector3.zero, .26f);

            // Live blower & engine audio + cabin fault discovery / final verification
            bool blowerRunning = keyPos != KeyPos.Off && (resistorRepaired || fanSpeed != 2);
            float targetBlowerVol = blowerRunning ? (.16f + fanSpeed * .12f) : 0f;
            if (cabinBlowerAudio)
            {
                cabinBlowerAudio.volume = Mathf.MoveTowards(cabinBlowerAudio.volume, targetBlowerVol, Time.deltaTime * 4f);
                cabinBlowerAudio.pitch = .68f + fanSpeed * .22f;
            }
            if (engineIdleAudio)
                engineIdleAudio.volume = Mathf.MoveTowards(engineIdleAudio.volume, keyPos == KeyPos.Start ? .26f : 0f, Time.deltaTime * 3f);

            if (bodyAccess.SeatedDriver && keyPos != KeyPos.Off)
            {
                speedHoldTimer += Time.deltaTime;
                if (!inspectedFaultInCabin && !resistorRepaired && fanSpeed == 2 && speedHoldTimer >= .45f)
                {
                    inspectedFaultInCabin = true;
                    WorkshopAtmosphere.CelebrateStep(hvacDialPivot.position);
                    Refresh();
                }
                if (resistorRepaired && batterySecured && coverSecured && keyPos == KeyPos.Start && speedHoldTimer >= .40f)
                {
                    int prevMask = testedFinalSpeedsMask;
                    testedFinalSpeedsMask |= 1 << (fanSpeed - 1);
                    if (testedFinalSpeedsMask != prevMask)
                    {
                        if (testedFinalSpeedsMask == 7 && !finalVerified)
                        {
                            finalVerified = true;
                            WorkshopAtmosphere.CelebrateStep(dashStatusText.transform.position);
                        }
                        Refresh();
                    }
                }
            }
        }

        void SampleOilWipe()
        {
            if (surfaceWiped || !oldCoverExtracted || !ragGrab || !ragGrab.Held)
            {
                ragTouching = false;
                return;
            }
            Vector3 p = car.Frame.InverseTransformPoint(ragGrab.transform.position);
            bool onRim = Mathf.Abs(p.x) < .30f && Mathf.Abs(p.y - .77f) < .12f && Mathf.Abs(p.z - 1.415f) < .36f;
            if (onRim && ragTouching)
            {
                float d = Vector3.Distance(p, lastRagPos);
                if (d < .07f)
                {
                    wipeProgress += d * (shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 1.8f : 1.15f);
                    float remain = Mathf.Clamp01(1f - wipeProgress / .20f);
                    if (oilResidueGroup) oilResidueGroup.transform.localScale = new Vector3(1f, remain, 1f);
                    if (wipeProgress >= .20f)
                    {
                        surfaceWiped = true;
                        if (oilResidueGroup) oilResidueGroup.SetActive(false);
                        WorkshopAtmosphere.CelebrateStep(coverSeat.position);
                        Click(ragGrab.transform);
                        Refresh();
                    }
                }
            }
            ragTouching = onRim;
            lastRagPos = p;
        }

        void Refresh()
        {
            if (!car) return;

            if (keyPivot)
            {
                float kAngle = keyPos == KeyPos.Off ? 0f : keyPos == KeyPos.AccOn ? 42f : 84f;
                keyPivot.localRotation = Quaternion.Euler(0f, 0f, -kAngle);
            }
            if (hvacDialPivot)
                hvacDialPivot.localRotation = Quaternion.Euler(0f, 0f, 45f - (fanSpeed - 1) * 45f);

            if (blowerPlugBtn)
            {
                blowerPlugBtn.SetActive(trimRemoved);
                blowerPlugBtn.transform.localPosition = new Vector3(.028f, -.010f, blowerPlugged ? .034f : -.004f);
            }

            // Embedded telltale lenses inside the real binnacle (completely dark & stock when OFF!)
            bool keyOn = keyPos != KeyPos.Off;
            if (lampBattery)
                lampBattery.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : batterySecured ? OverhaulPartLibrary.DashGreenGlow : OverhaulPartLibrary.DashRedGlow;
            if (lampOil)
                lampOil.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : coverSecured ? OverhaulPartLibrary.DashGreenGlow : OverhaulPartLibrary.DashRedGlow;
            if (lampHvac)
                lampHvac.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : (resistorRepaired ? OverhaulPartLibrary.DashGreenGlow
                        : (fanSpeed == 2 ? OverhaulPartLibrary.DashRedGlow : OverhaulPartLibrary.DashAmberGlow));

            if (dashStatusText)
            {
                string st = !keyOn ? ""
                    : finalVerified ? WorkshopLocale.Tr("ALL SYSTEMS OK", "全车自检通过")
                    : keyPos == KeyPos.Start ? WorkshopLocale.Tr("IDLE OK · TEST HVAC", "怠速正常 · 复测空调")
                    : (resistorRepaired && batterySecured && coverSecured
                        ? WorkshopLocale.Tr("READY TO CRANK", "检修完毕 · 可点火")
                        : WorkshopLocale.Tr("CHECK FAULTS", "故障灯亮起"));
                SetLocalizedText(dashStatusText, st);
                dashStatusText.color = finalVerified ? Green : Amber;
            }

            if (hvacReadout)
            {
                string h = !keyOn ? "OFF"
                    : (!resistorRepaired && fanSpeed == 2) ? WorkshopLocale.Tr("2 · NO AIR", "2 档·断风")
                    : WorkshopLocale.Tr("FAN " + fanSpeed, fanSpeed + " 档");
                SetLocalizedText(hvacReadout, h);
                hvacReadout.color = (!resistorRepaired && keyOn && fanSpeed == 2) ? Red : (finalVerified ? Green : Alloy);
            }

            // Auto-direction ratchet hints + bolt finish state
            for (int i = 0; i < trimBolts.Length; i++)
            {
                if (trimBolts[i] == null) continue;
                trimBolts[i].SuggestedLoosen = !trimRemoved;
                trimBolts[i].Head.GetComponent<Renderer>().sharedMaterial = trimBolts[i].Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (retainerBolt != null)
            {
                retainerBolt.SuggestedLoosen = !oldBatteryExtracted;
                retainerBolt.Head.GetComponent<Renderer>().sharedMaterial = retainerBolt.Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            if (clampBolt != null)
            {
                clampBolt.SuggestedLoosen = !oldBatteryExtracted;
                clampBolt.Head.GetComponent<Renderer>().sharedMaterial = clampBolt.Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }
            for (int i = 0; i < valveBolts.Length; i++)
            {
                if (valveBolts[i] == null) continue;
                valveBolts[i].SuggestedLoosen = !oldCoverExtracted;
                valveBolts[i].Head.GetComponent<Renderer>().sharedMaterial = valveBolts[i].Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
            }

            shift.SetVerified(finalVerified);
            string goal = NextGoalSummary();
            string hint = WorkshopLocale.Tr(
                "Point ray at seats to sit, pull thumbstick back to step out. Unscrew trim panels & parts freely — removed parts stay wherever you set them down!",
                "射线指座垫即可入座，向后拉摇杆即可下车；先拆护板螺丝才会露出隐藏故障件，拆下的旧件随手放座椅/地面都不会弹回。");
            shift.SetInstruction(goal, hint, BuildEvidence());
        }

        string BuildEvidence()
        {
            var list = new List<string>();
            if (inspectedFaultInCabin) list.Add(WorkshopLocale.Tr("Cabin check: speed 2 dead, battery & oil warnings", "座舱自检：2 档断风、电瓶与油压告警"));
            if (resistorRepaired) list.Add(WorkshopLocale.Tr("Under-dash trim opened & blower module replaced", "卸下副驾护板更换鼓风机模块"));
            if (batterySecured) list.Add(WorkshopLocale.Tr("Battery & hold-down serviced", "蓄电池与压条卡箍已换新"));
            if (coverSecured) list.Add(WorkshopLocale.Tr("Camshaft head wiped, gasket & valve cover torqued", "凸轮轴缸盖擦净换垫紧固"));
            if (finalVerified) list.Add(WorkshopLocale.Tr("Engine started · 1/2/3 HVAC verified", "点火怠速正常 · 空调三档通过"));
            return list.Count == 0 ? WorkshopLocale.Tr("Cabin inspection pending.", "待射线入座通电自检。") : string.Join(" · ", list);
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed -= Refresh;
            if (bodyAccess) bodyAccess.Changed -= Refresh;
            if (shift && shift.Player && IsSeated) shift.Player.ClearSeatImmediate();
            foreach (var p in parkedLiftParts) if (p) p.SetActive(true);
            parkedLiftParts.Clear();
            RestoreLegacyLiftMasts();
            if (cabinBlowerAudio) cabinBlowerAudio.Stop();
            if (engineIdleAudio) engineIdleAudio.Stop();
            if (blowerClip) Destroy(blowerClip);
            if (idleClip) Destroy(idleClip);
            if (boltHexMesh) Destroy(boltHexMesh);
            base.OnDisable();
        }
    }
}
