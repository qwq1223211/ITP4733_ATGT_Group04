using System;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Unified vehicle body articulation & VR cabin entry/exit controller for Ashford64:
    /// - Hinged doors (DoorFL / DoorFR) with outer & inner chrome handles + walk proxies;
    /// - Ray-point directly on the real CabinSeats cushion to sit comfortably (zero floating 3D UI boxes!);
    /// - Exit cabin via thumbstick-back flick, ray-click on inner door release / open doorway floor, or hand touch;
    /// - Ergonomic hood opening & chest-height HoodPropRod / ray closing;
    /// - Hinged rear trunk lid (BootMoving) with telescopic gas strut for rear compartment access.
    /// </summary>
    public sealed class AshfordBodyAccess : MonoBehaviour
    {
        const float FullHood = 78f;
        const float FullBoot = 56f;

        sealed class HingedDoor
        {
            public string Name;
            public WorkshopPushButton OuterButton;
            public WorkshopPushButton InnerButton;
            public BoxCollider WalkProxy;
            public bool Open;
            public float Fraction;
        }

        AshfordServiceCar car;
        WorkshopShift shop;
        readonly HingedDoor[] doors = new HingedDoor[4];

        // Ray-targetable real seat cushions + doorway step-out floor mats (zero floating 3D buttons!)
        GameObject driverSeatTarget, passengerSeatTarget, driverExitMat, passengerExitMat;
        LineRenderer driverSeatRing, passengerSeatRing;
        bool enableSeats, seatedDriver, seatedPassenger;
        Action onSeatChanged;

        // Hood & prop-rod controls
        MechanicalGrip hoodLip;
        WorkshopPushButton hoodTapButton, propRodCloseBtn;
        Transform operatingHand;
        Vector3 gripStart;
        float hoodAngle, angleAtGrip, stayFraction;
        bool assistedOpen, closingHood, allowHood;

        // Rear trunk / boot lid controls
        WorkshopPushButton bootHandleBtn;
        Transform bootStrutVisual;
        float bootAngle;
        bool bootTargetOpen, allowBoot;

        public bool DriverDoorOpen => doors[0] != null && doors[0].Fraction > .35f;
        public bool PassengerDoorOpen => doors[1] != null && doors[1].Fraction > .35f;
        public bool IsSeated => seatedDriver || seatedPassenger;
        public bool SeatedDriver => seatedDriver;
        public bool SeatedPassenger => seatedPassenger;
        public bool HoodOpen => hoodAngle >= FullHood - .5f && stayFraction >= .98f;
        public bool MovingHood => assistedOpen || closingHood || operatingHand;
        public bool BootOpen => bootAngle >= FullBoot - 1f;
        public Transform DriverHandle => doors[0]?.OuterButton ? doors[0].OuterButton.transform : null;
        public Transform PassengerHandle => doors[1]?.OuterButton ? doors[1].OuterButton.transform : null;
        public Transform DriverSeatCue => driverSeatTarget ? driverSeatTarget.transform : null;
        public Transform PassengerSeatCue => passengerSeatTarget ? passengerSeatTarget.transform : null;
        public Transform ExitCue => seatedDriver
            ? (doors[0]?.InnerButton ? doors[0].InnerButton.transform : null)
            : (doors[1]?.InnerButton ? doors[1].InnerButton.transform : null);
        public Transform HoodHandle => hoodLip ? hoodLip.transform : null;
        public Transform BootHandle => bootHandleBtn ? bootHandleBtn.transform : null;
        public BoxCollider ChassisWalkProxy { get; private set; }
        public Action Changed;

        public void Build(AshfordServiceCar vehicle, WorkshopShift shift, bool enableHood,
            bool enableCabinSeats = false, bool enableBoot = false, Action seatChangedCallback = null,
            bool enableRearDoors = false)
        {
            car = vehicle;
            shop = shift;
            allowHood = enableHood;
            enableSeats = enableCabinSeats;
            allowBoot = enableBoot;
            onSeatChanged = seatChangedCallback;

            ChassisWalkProxy = car.GetComponent<BoxCollider>();
            car.FitBonnetLip();
            if (car.HasPart("HoodRelease")) car.Visible("HoodRelease", false);
            BuildDoor(0, "DoorFL");
            BuildDoor(1, "DoorFR");
            if (enableRearDoors)
            {
                BuildDoor(2, "DoorRL");
                BuildDoor(3, "DoorRR");
            }
            if (enableSeats) BuildRaySeatAndExitTargets();
            if (allowHood) BuildHoodControls();
            if (allowBoot) BuildBootControls();
        }

        void BuildDoor(int index, string doorName)
        {
            if (!car.HasPart(doorName + "_OuterHandle")) return;
            var outerPart = car.Part(doorName + "_OuterHandle");
            var outerBounds = outerPart.GetComponent<Renderer>().bounds;
            var hit = Node(transform, doorName + " outer handle", Vector3.zero);
            hit.transform.SetPositionAndRotation(outerBounds.center, car.Frame.rotation);
            var col = hit.AddComponent<BoxCollider>();
            col.size = new Vector3(.15f, .13f, .24f);
            col.isTrigger = true;
            hit.SetActive(false);
            var outerBtn = Button(hit, () => ToggleDoor(index));
            outerBtn.MaxRayDistance = 2.4f;
            outerBtn.AllowGripActivate = true;
            outerBtn.AllowTouchActivate = false;
            outerBtn.PromptProvider = () => doors[index].Open
                ? WorkshopLocale.Tr("Grip / Trigger · Close door", "侧握 / 扳机 · 关上车门")
                : WorkshopLocale.Tr("Grip / Trigger · Open door", "侧握 / 扳机 · 拉开车门");
            outerBtn.colliders.Clear();
            outerBtn.colliders.Add(col);
            hit.SetActive(true);

            // Real chrome inner door release handle (for natural ray or hand cabin exit / door open!)
            WorkshopPushButton innerBtn = null;
            string innerName = doorName + "_InsideRelease";
            if (car.HasPart(innerName))
            {
                var innerPart = car.Part(innerName);
                var innerBounds = innerPart.GetComponent<Renderer>().bounds;
                var inHit = Node(transform, doorName + " inner release", Vector3.zero);
                inHit.transform.SetPositionAndRotation(innerBounds.center, car.Frame.rotation);
                var inCol = inHit.AddComponent<BoxCollider>();
                inCol.size = new Vector3(.15f, .14f, .22f);
                inCol.isTrigger = true;
                inHit.SetActive(false);
                innerBtn = Button(inHit, () =>
                {
                    if (IsSeated) ExitCabin();
                    else ToggleDoor(index);
                });
                innerBtn.MaxRayDistance = 2.6f;
                innerBtn.AllowGripActivate = true;
                innerBtn.AllowTouchActivate = false;
                innerBtn.PromptProvider = () => IsSeated
                    ? WorkshopLocale.Tr("Grip / Trigger · Exit car (or hold stick back)", "侧握 / 扳机 · 拉门把手下车（或按住摇杆后拉）")
                    : WorkshopLocale.Tr("Grip / Trigger · Door handle", "侧握 / 扳机 · 车门内拉手");
                innerBtn.colliders.Clear();
                innerBtn.colliders.Add(inCol);
                inHit.SetActive(true);
            }

            var proxy = Node(car.Frame, doorName + " walk clearance", Vector3.zero);
            proxy.layer = WorkshopToolSurface.Layer;
            var proxyCol = proxy.AddComponent<BoxCollider>();
            proxyCol.isTrigger = true;
            proxyCol.size = new Vector3(.105f, .70f, .99f);
            proxyCol.enabled = false;

            doors[index] = new HingedDoor
            {
                Name = doorName,
                OuterButton = outerBtn,
                InnerButton = innerBtn,
                WalkProxy = proxyCol
            };
        }

        void BuildRaySeatAndExitTargets()
        {
            if (shop && shop.Player)
                shop.Player.StickBackExitSeat = OnStickBackExit;

            // Invisible ray-collider fitted directly onto the real CabinSeats driver & passenger cushions!
            driverSeatTarget = BuildSeatCushionTarget("Driver seat ray target", new Vector3(-.38f, .55f, -.16f),
                () => WorkshopLocale.Tr("Trigger · Sit in driver seat", "扳机 · 坐进驾驶座"), EnterDriverSeat, out driverSeatRing);
            passengerSeatTarget = BuildSeatCushionTarget("Passenger seat ray target", new Vector3(.38f, .55f, -.16f),
                () => WorkshopLocale.Tr("Trigger · Sit in passenger seat", "扳机 · 坐进副驾驶"), EnterPassengerSeat, out passengerSeatRing);

            // Exterior doorway floor ray targets so pointing out the open door at the ground & clicking Trigger also exits cleanly!
            driverExitMat = BuildDoorwayExitTarget("Driver doorway exit zone", new Vector3(-1.25f, .04f, -.18f));
            passengerExitMat = BuildDoorwayExitTarget("Passenger doorway exit zone", new Vector3(1.25f, .04f, -.18f));
            RefreshSeatTargets();
        }

        GameObject BuildSeatCushionTarget(string title, Vector3 localPos, Func<string> promptProvider, Action onSelect, out LineRenderer rim)
        {
            var node = Node(car.Frame, title, localPos);
            node.SetActive(false);
            var col = node.AddComponent<BoxCollider>();
            col.size = new Vector3(.44f, .16f, .46f);
            col.isTrigger = true;

            // Subtle diegetic cushion rim outline (only brightens when door is open / hovered — zero solid 3D boxes!)
            var rimGo = Node(node.transform, "Seat cushion rim", new Vector3(0f, .045f, 0f));
            rim = rimGo.AddComponent<LineRenderer>();
            rim.useWorldSpace = false;
            rim.loop = true;
            rim.positionCount = 4;
            rim.startWidth = rim.endWidth = .0035f;
            rim.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rim.receiveShadows = false;
            rim.sharedMaterial = WorkshopToolModels.AnodizedTeal;
            rim.SetPositions(new[]
            {
                new Vector3(-.19f, 0f, -.19f),
                new Vector3( .19f, 0f, -.19f),
                new Vector3( .19f, 0f,  .19f),
                new Vector3(-.19f, 0f,  .19f)
            });
            // Keep completely invisible at rest so no stray floating outline ever sits on the seat cushions;
            // only illuminates when the player actively aims a hand ray at the cushion!
            rim.enabled = false;

            var localRim = rim;
            var btn = Button(node, onSelect);
            btn.MaxRayDistance = 3.4f;
            btn.AllowTouchActivate = false;
            btn.PromptProvider = promptProvider;
            btn.RayHovered = hovered =>
            {
                if (localRim)
                {
                    localRim.enabled = hovered;
                    localRim.startWidth = localRim.endWidth = .0060f;
                    localRim.sharedMaterial = OverhaulPartLibrary.DashGreenGlow;
                }
            };
            btn.colliders.Clear();
            btn.colliders.Add(col);
            return node;
        }

        GameObject BuildDoorwayExitTarget(string title, Vector3 localPos)
        {
            var node = Node(car.Frame, title, localPos);
            node.SetActive(false);
            var col = node.AddComponent<BoxCollider>();
            col.size = new Vector3(.75f, .12f, .95f);
            col.isTrigger = true;
            var btn = Button(node, ExitCabin);
            btn.MaxRayDistance = 3.2f;
            btn.AllowTouchActivate = false;
            btn.PromptProvider = () => WorkshopLocale.Tr("Trigger · Step out of car (or hold stick back)", "扳机 · 迈步下车（或按住摇杆后拉）");
            btn.colliders.Clear();
            btn.colliders.Add(col);
            return node;
        }

        void OnStickBackExit()
        {
            if (IsSeated) ExitCabin();
        }

        public void EnterDriverSeat()
        {
            if (!enableSeats || seatedDriver || !car) return;
            if (!DriverDoorOpen) SetDoorOpenImmediate(0, true);
            seatedDriver = true;
            seatedPassenger = false;
            RefreshSeatTargets();
            Vector3 eyeTarget = car.Point(new Vector3(-.393f, 1.155f, -.25f));
            shop.Player.EnterSeat(eyeTarget, car.Frame.forward, () =>
            {
                RefreshSeatTargets();
                onSeatChanged?.Invoke();
                Changed?.Invoke();
            });
        }

        public void EnterPassengerSeat()
        {
            if (!enableSeats || seatedPassenger || !car) return;
            if (!PassengerDoorOpen) SetDoorOpenImmediate(1, true);
            seatedPassenger = true;
            seatedDriver = false;
            RefreshSeatTargets();
            Vector3 eyeTarget = car.Point(new Vector3(.393f, 1.135f, -.18f));
            shop.Player.EnterSeat(eyeTarget, car.Frame.forward, () =>
            {
                RefreshSeatTargets();
                onSeatChanged?.Invoke();
                Changed?.Invoke();
            });
        }

        public void ExitCabin()
        {
            if (!IsSeated || !car) return;
            bool wasDriver = seatedDriver;
            if (wasDriver && !DriverDoorOpen) SetDoorOpenImmediate(0, true);
            if (!wasDriver && !PassengerDoorOpen) SetDoorOpenImmediate(1, true);
            seatedDriver = false;
            seatedPassenger = false;
            RefreshSeatTargets();
            Vector3 standFloor = car.Point(wasDriver ? new Vector3(-1.38f, 0f, -.24f) : new Vector3(1.38f, 0f, -.24f));
            standFloor.y = 0f;
            Vector3 look = car.Point(new Vector3(0f, 0f, .15f)) - standFloor;
            shop.Player.ExitSeat(standFloor, look, () =>
            {
                RefreshSeatTargets();
                onSeatChanged?.Invoke();
                Changed?.Invoke();
            });
        }

        public void RefreshSeatTargets()
        {
            if (!enableSeats) return;
            if (driverSeatTarget) driverSeatTarget.SetActive(!IsSeated && DriverDoorOpen);
            if (passengerSeatTarget) passengerSeatTarget.SetActive(!IsSeated && PassengerDoorOpen);
            if (driverExitMat) driverExitMat.SetActive(seatedDriver);
            if (passengerExitMat) passengerExitMat.SetActive(seatedPassenger);
        }

        void BuildHoodControls()
        {
            var lipNode = Node(transform, "Hood leading edge", Vector3.zero);
            lipNode.SetActive(false);
            lipNode.transform.SetPositionAndRotation(car.HoodPoint(AshfordServiceCar.LiftGrip),
                Quaternion.LookRotation(-car.Frame.forward, car.Frame.up));
            var col = lipNode.AddComponent<BoxCollider>();
            col.size = new Vector3(.48f, .16f, .16f);
            col.isTrigger = true;
            hoodLip = lipNode.AddComponent<MechanicalGrip>();
            hoodLip.colliders.Add(col);
            lipNode.SetActive(true);

            // Ray + touch quick toggle along the hood lip (2.4m ray reach so shorter/seated VR players never struggle!)
            // Slightly larger than the inner grip collider so external rays hit the quick-toggle button cleanly.
            var tapNode = Node(lipNode.transform, "Hood quick toggle", Vector3.zero);
            tapNode.SetActive(false);
            var tapCol = tapNode.AddComponent<BoxCollider>();
            tapCol.size = new Vector3(.52f, .18f, .20f);
            tapCol.isTrigger = true;
            hoodTapButton = Button(tapNode, ToggleHood);
            hoodTapButton.MaxRayDistance = 2.4f;
            hoodTapButton.AllowGripActivate = true;
            hoodTapButton.AllowTouchActivate = false;
            hoodTapButton.PromptProvider = () => HoodOpen
                ? WorkshopLocale.Tr("Grip / Trigger · Close hood", "侧握 / 扳机 · 合上引擎盖")
                : WorkshopLocale.Tr("Grip / Trigger · Lift hood", "侧握 / 扳机 · 抬起引擎盖");
            hoodTapButton.colliders.Clear();
            hoodTapButton.colliders.Add(tapCol);
            tapNode.SetActive(true);

            // Chest-height ergonomic prop-rod release ("收起撑杆关盖") at y ≈ 1.12m on the right fender!
            var propNode = Node(car.Frame, "Hood prop rod release", new Vector3(.62f, 1.12f, 1.42f));
            propNode.SetActive(false);
            var propCol = propNode.AddComponent<BoxCollider>();
            propCol.size = new Vector3(.16f, .38f, .18f);
            propCol.isTrigger = true;
            propRodCloseBtn = Button(propNode, () => { if (HoodOpen) ToggleHood(); });
            propRodCloseBtn.MaxRayDistance = 2.4f;
            propRodCloseBtn.AllowGripActivate = true;
            propRodCloseBtn.AllowTouchActivate = false;
            propRodCloseBtn.PromptProvider = () => WorkshopLocale.Tr("Grip / Trigger · Stow prop rod & close hood", "侧握 / 扳机 · 收起撑杆关前盖");
            propRodCloseBtn.colliders.Clear();
            propRodCloseBtn.colliders.Add(propCol);
            propNode.SetActive(false);
        }

        void BuildBootControls()
        {
            if (!car.HasPart("BootMoving")) return;
            var bootNode = Node(transform, "Rear trunk lid handle", Vector3.zero);
            bootNode.SetActive(false);
            bootNode.transform.SetPositionAndRotation(car.BootPoint(AshfordServiceCar.BootGrip),
                Quaternion.LookRotation(car.Frame.forward, car.Frame.up));
            var col = bootNode.AddComponent<BoxCollider>();
            col.size = new Vector3(.48f, .16f, .18f);
            col.isTrigger = true;
            bootHandleBtn = Button(bootNode, ToggleBoot);
            bootHandleBtn.MaxRayDistance = 2.5f;
            bootHandleBtn.AllowGripActivate = true;
            bootHandleBtn.AllowTouchActivate = false;
            bootHandleBtn.PromptProvider = () => BootOpen
                ? WorkshopLocale.Tr("Grip / Trigger · Close trunk lid", "侧握 / 扳机 · 关上后备箱盖")
                : WorkshopLocale.Tr("Grip / Trigger · Open trunk lid", "侧握 / 扳机 · 掀开后备箱盖");
            bootHandleBtn.colliders.Clear();
            bootHandleBtn.colliders.Add(col);
            bootNode.SetActive(true);

            // Subtle telescopic gas strut rod on the left side of the trunk cavity
            var strutGo = Cylinder(car.Frame, "Boot gas strut", new Vector3(-.63f, .92f, -1.86f), new Vector3(.014f, .18f, .014f), new Color32(40, 44, 48, 255));
            strutGo.GetComponent<Collider>().enabled = false;
            strutGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            bootStrutVisual = strutGo.transform;
            bootStrutVisual.gameObject.SetActive(false);
        }

        public void ToggleBoot()
        {
            if (!allowBoot) return;
            bootTargetOpen = !bootTargetOpen;
            WorkshopAtmosphere.PlayHoodClunk();
            if (shop && shop.Player && bootHandleBtn)
                shop.Player.Pulse(bootHandleBtn.transform, .24f, .04f);
            Changed?.Invoke();
        }

        public void SetBootOpenImmediate(bool open)
        {
            if (!allowBoot || !car) return;
            bootTargetOpen = open;
            bootAngle = open ? FullBoot : 0f;
            car.SetBoot(bootAngle);
            UpdateBootAttachments();
            Changed?.Invoke();
        }

        void UpdateBootAttachments()
        {
            if (bootHandleBtn)
                bootHandleBtn.transform.position = car.BootPoint(AshfordServiceCar.BootGrip);
            if (bootStrutVisual)
            {
                bool vis = bootAngle > 3f;
                if (bootStrutVisual.gameObject.activeSelf != vis) bootStrutVisual.gameObject.SetActive(vis);
                if (vis)
                {
                    Vector3 basePt = car.Point(new Vector3(-.635f, .82f, -1.92f));
                    Vector3 lidPt = car.BootPoint(new Vector3(-.635f, .96f, -1.96f));
                    Vector3 mid = (basePt + lidPt) * .5f;
                    Vector3 dir = lidPt - basePt;
                    float len = dir.magnitude;
                    if (len > .02f)
                    {
                        bootStrutVisual.position = mid;
                        bootStrutVisual.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                        bootStrutVisual.localScale = new Vector3(.014f, len * .5f, .014f);
                    }
                }
            }
        }

        public void ToggleDoor(int index)
        {
            if (index < 0 || index >= doors.Length || doors[index] == null) return;
            doors[index].Open = !doors[index].Open;
            WorkshopAtmosphere.PlayHoodClunk();
            if (shop && shop.Player && doors[index].OuterButton)
                shop.Player.Pulse(doors[index].OuterButton.transform, .22f, .04f);
            RefreshSeatTargets();
            Changed?.Invoke();
        }

        public void SetDoorOpen(int index, bool open)
        {
            if (index < 0 || index >= doors.Length || doors[index] == null) return;
            if (doors[index].Open == open) return;
            doors[index].Open = open;
            WorkshopAtmosphere.PlayHoodClunk();
            RefreshSeatTargets();
            Changed?.Invoke();
        }

        public void SetDoorOpenImmediate(int index, bool open)
        {
            if (index < 0 || index >= doors.Length || doors[index] == null || !car) return;
            var d = doors[index];
            d.Open = open;
            d.Fraction = open ? 1f : 0f;
            car.SetDoor(d.Name, d.Fraction);
            SyncDoorHandles(d);
            RefreshSeatTargets();
            Changed?.Invoke();
        }

        void SyncDoorHandles(HingedDoor d)
        {
            var outerPart = car.Part(d.Name + "_OuterHandle");
            if (outerPart && d.OuterButton)
                d.OuterButton.transform.position = outerPart.GetComponent<Renderer>().bounds.center;
            string innerName = d.Name + "_InsideRelease";
            if (d.InnerButton && car.HasPart(innerName))
                d.InnerButton.transform.position = car.Part(innerName).GetComponent<Renderer>().bounds.center;
        }

        public void ToggleHood()
        {
            if (!allowHood) return;
            if (HoodOpen || assistedOpen)
            {
                assistedOpen = false;
                closingHood = true;
            }
            else
            {
                closingHood = false;
                assistedOpen = true;
            }
            WorkshopAtmosphere.PlayHoodClunk();
            Changed?.Invoke();
        }

        public void SetHoodOpenImmediate(bool open)
        {
            if (!allowHood || !car) return;
            assistedOpen = false;
            closingHood = false;
            hoodAngle = open ? FullHood : 0f;
            stayFraction = open ? 1f : 0f;
            car.SetHood(hoodAngle);
            car.SetStay(stayFraction);
            if (hoodLip) hoodLip.transform.position = car.HoodPoint(AshfordServiceCar.LiftGrip);
            if (propRodCloseBtn) propRodCloseBtn.gameObject.SetActive(open);
            Changed?.Invoke();
        }

        public bool IsDoorWalkProxy(Collider shape)
        {
            for (int i = 0; i < doors.Length; i++)
                if (doors[i] != null && doors[i].WalkProxy == shape) return true;
            return false;
        }

        public Vector3 AllowWalkEscape(Vector3 lower, Vector3 upper, float radius, Vector3 step)
        {
            if (WorkshopPlayer.TryWalkEscape(ChassisWalkProxy, lower, upper, radius, out var exit) && Vector3.Dot(step, exit) < 0)
                step = Vector3.ProjectOnPlane(step, exit);
            for (int i = 0; i < doors.Length; i++)
                if (doors[i] != null && WorkshopPlayer.TryWalkEscape(doors[i].WalkProxy, lower, upper, radius, out var dexit) && Vector3.Dot(step, dexit) < 0)
                    step = Vector3.ProjectOnPlane(step, dexit);
            return step;
        }

        void Update()
        {
            if (!car || !shop || shop.Paused) return;
            float dt = Time.deltaTime;

            for (int i = 0; i < doors.Length; i++)
            {
                var d = doors[i];
                if (d == null) continue;
                float target = d.Open ? 1f : 0f;
                if (Mathf.Abs(d.Fraction - target) > .0005f)
                {
                    float prev = d.Fraction;
                    d.Fraction = Mathf.MoveTowards(d.Fraction, target, dt * 3.6f);
                    car.SetDoor(d.Name, d.Fraction);
                    if ((prev <= .35f && d.Fraction > .35f) || (prev > .35f && d.Fraction <= .35f))
                    {
                        RefreshSeatTargets();
                        Changed?.Invoke();
                    }
                }
                SyncDoorHandles(d);
                if (d.WalkProxy)
                {
                    bool active = d.Fraction > .05f;
                    d.WalkProxy.enabled = active;
                    if (active)
                    {
                        var pivot = AshfordServiceCar.DoorPivot(d.Name);
                        float angle = AshfordServiceCar.DoorAngle(d.Name, d.Fraction);
                        var rot = Quaternion.AngleAxis(angle, Vector3.up);
                        var localPos = pivot + rot * new Vector3(0f, .10f, -.48f);
                        d.WalkProxy.transform.SetLocalPositionAndRotation(localPos, rot);
                    }
                }
            }

            if (allowBoot)
            {
                float bTarget = bootTargetOpen ? FullBoot : 0f;
                if (Mathf.Abs(bootAngle - bTarget) > .01f)
                {
                    float prev = bootAngle;
                    bootAngle = Mathf.MoveTowards(bootAngle, bTarget, dt * 110f);
                    car.SetBoot(bootAngle);
                    UpdateBootAttachments();
                    if ((prev < FullBoot - 1f && bootAngle >= FullBoot - 1f) || (prev >= FullBoot - 1f && bootAngle < FullBoot - 1f))
                        Changed?.Invoke();
                }
                else UpdateBootAttachments();
            }

            if (allowHood && hoodLip) UpdateHood(dt);
        }

        void UpdateHood(float dt)
        {
            if (propRodCloseBtn && propRodCloseBtn.gameObject.activeSelf != HoodOpen)
                propRodCloseBtn.gameObject.SetActive(HoodOpen);

            if (shop.PanelOpen || shop.Player.Suspended)
            {
                operatingHand = null;
                return;
            }
            if (closingHood)
            {
                stayFraction = Mathf.MoveTowards(stayFraction, 0f, dt * 5f);
                car.SetStay(stayFraction);
                if (stayFraction > 0f) return;
                hoodAngle = Mathf.MoveTowards(hoodAngle, 0f, dt * 95f);
                car.SetHood(hoodAngle);
                hoodLip.transform.position = car.HoodPoint(AshfordServiceCar.LiftGrip);
                if (hoodAngle > 0f) return;
                closingHood = false;
                WorkshopAtmosphere.PlayHoodClunk();
                Changed?.Invoke();
                return;
            }
            if (hoodAngle >= FullHood)
            {
                bool wasSupporting = stayFraction < 1f;
                stayFraction = Mathf.MoveTowards(stayFraction, 1f, dt * 4.5f);
                car.SetStay(stayFraction);
                if (wasSupporting && stayFraction >= 1f)
                {
                    WorkshopAtmosphere.PlayHoodClunk();
                    shop.Player.Pulse(car.Part("HoodPropRod"), .24f, .045f);
                    Changed?.Invoke();
                }
                hoodLip.transform.position = car.HoodPoint(AshfordServiceCar.LiftGrip);
                // Also allow pulling down on the front lip directly to close!
                if (hoodLip.Read(shop.Player, out var closePalm))
                {
                    if (operatingHand != hoodLip.Hand) { operatingHand = hoodLip.Hand; gripStart = closePalm; }
                    if (Vector3.Dot(closePalm - gripStart, car.Frame.up) <= -.055f)
                    {
                        operatingHand = null;
                        closingHood = true;
                    }
                }
                else operatingHand = null;
                return;
            }
            if (assistedOpen)
            {
                hoodAngle = Mathf.MoveTowards(hoodAngle, FullHood, dt * 115f);
            }
            else if (hoodLip.Read(shop.Player, out var palm))
            {
                if (operatingHand != hoodLip.Hand)
                {
                    operatingHand = hoodLip.Hand;
                    gripStart = palm;
                    angleAtGrip = hoodAngle;
                }
                hoodAngle = Mathf.Clamp(angleAtGrip + Vector3.Dot(palm - gripStart, car.Frame.up) * 220f, 0f, FullHood);
                if (hoodAngle >= 10f) assistedOpen = true;
            }
            else
            {
                operatingHand = null;
                hoodAngle = Mathf.MoveTowards(hoodAngle, 0f, dt * 55f);
            }
            car.SetHood(hoodAngle);
            hoodLip.transform.position = car.HoodPoint(AshfordServiceCar.LiftGrip);
            if (hoodAngle >= FullHood)
            {
                assistedOpen = false;
                operatingHand = null;
            }
        }

        void OnDisable()
        {
            if (shop && shop.Player && shop.Player.StickBackExitSeat == OnStickBackExit)
                shop.Player.StickBackExitSeat = null;
            if (shop && shop.Player && IsSeated)
                shop.Player.ClearSeatImmediate();
            if (!car) return;
            car.SetStay(0);
            car.SetHood(0);
            car.SetBoot(0);
            for (int i = 0; i < doors.Length; i++)
                if (doors[i] != null) car.SetDoor(doors[i].Name, 0);
        }
    }
}
