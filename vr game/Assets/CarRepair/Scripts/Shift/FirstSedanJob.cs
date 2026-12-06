using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public sealed class FirstSedanJob : WorkshopJob
    {
        WorkshopShift shop;
        public AshfordServiceCar Car { get; private set; }
        public SedanWash Wash { get; private set; }
        public SedanEngineService Engine { get; private set; }
        public SedanWiperService Wiper { get; private set; }
        public bool HoodOpen => Engine && Engine.IsOpen;
        // The grille contact is unavailable until the cabin lever releases the primary latch.
        internal Transform HoodCue => latch == Latch.Primary
            ? (cabinGrip && cabinGrip.isActiveAndEnabled ? cabinGrip.transform : (guidance ? guidance.DriverDoorContact : null))
            : (catchGrip && catchGrip.isActiveAndEnabled ? Car.Part("HoodRelease") : (latch == Latch.Unlatched && lip && lip.isActiveAndEnabled ? lip.transform : null));
        public override bool CanTravel => !movingHood && !(Wash && Wash.GunHeld) &&
            !(Wiper && Wiper.HoldingBlade) && !(Engine && Engine.BusyHands);
        public override Transform HoodTarget => latch == Latch.Unlatched ? lip.transform : catchGrip.transform;
        public override Transform InspectTarget
        {
            get
            {
                if(!Car) return null;
                if(!HoodOpen) return HoodCue ? HoodCue : HoodTarget;
                if(!Engine.ShieldTight) return Car.Part("ShieldNut");
                if(!Engine.FilterFitted) return Car.Part("AirboxLid");
                if(!Engine.LampTested) return Car.Part("LampFrontLReceiver");
                if(!Engine.Complete) return Car.Part("Radiator");
                return Car.Part("Wiper16Arm");
            }
        }
        public override Transform HintAnchor => !HoodOpen ? (HoodCue ? HoodCue :
            latch == Latch.Primary && guidance ? guidance.DriverDoorContact : HoodTarget) :
            Engine.CoolingTarget ? Engine.CoolingTarget : Engine.Complete && !Wiper.Complete ? Wiper.Target : InspectTarget;
        public override bool ShowBenchInspection => false;
        internal void RequestGuidance() => guidance?.RequestGuidance();
        internal void ReportPartFeedback(Transform anchor,string english,string chinese) =>
            guidance?.Report(anchor,english,chinese);
        internal void ClearPartFeedback(Transform anchor) => guidance?.ClearFeedback(anchor);
        internal const string RepairSummary =
            "Left lamp works. Filter replaced. Cooling system serviced. Wiper tested. Car washed.";
        internal bool IsDoorWalkProxy(Collider shape) => guidance && guidance.IsDoorWalkProxy(shape);
        internal BoxCollider ChassisWalkProxy { get; private set; }
        internal Vector3 AllowWalkEscape(Vector3 lower,Vector3 upper,float radius,Vector3 step)
        {
            if(WorkshopPlayer.TryWalkEscape(ChassisWalkProxy,lower,upper,radius,out var exit) && Vector3.Dot(step,exit)<0)
                step=Vector3.ProjectOnPlane(step,exit);
            return guidance.AllowDoorEscape(lower,upper,radius,step);
        }

        internal enum HoodStep { DriverDoor, CabinRelease, SafetyCatch, Lift }
        internal HoodStep HoodLatchStep => latch switch
        {
            Latch.Primary => guidance.DriverDoorAccessible ? HoodStep.CabinRelease : HoodStep.DriverDoor,
            Latch.Safety => HoodStep.SafetyCatch,
            _ => HoodStep.Lift
        };
        enum Latch { Primary, Safety, Unlatched }
        // With the approved hinge and slide, 1.15 degrees raises the front lift point by 22.45 mm.
        const float PopAngle=1.15f, CabinPull=.020f, CatchPull=.016f, FullOpen=62f;
        MechanicalGrip cabinGrip, catchGrip, lip;
        WorkshopPushButton propRodCloseBtn, hoodRayToggleBtn;
        Transform cabinLever;
        Latch latch;
        PartAudio sound;
        Vector3 gripStart;
        Transform operatingHand;
        float hoodAngle, angleAtGrip, support, lockedRattle;
        bool popping, assisted, closing, verified, lockedTugged;
        AshfordFirstTicketGuidance guidance;
        readonly System.Collections.Generic.List<GameObject> parkedLiftParts=new();
        bool movingHood => popping || assisted || closing || operatingHand || (hoodAngle >= FullOpen && support < 1);

        public override void Begin(WorkshopShift owner,bool guided)
        {
            shop=owner;
            Car=shop.FirstCar;
            ChassisWalkProxy=Car.GetComponent<BoxCollider>();
            // The first car uses the two wheel tracks as its floor. Remove the unused
            // posts and arms from this ticket's walk/work path; the wheel job owns its lift.
            var lift=shop.Cart.parent.Find("VehicleLift");
            if(lift)
            {
                HideLegacyLiftMasts(lift);
                foreach(var piece in lift.GetComponentsInChildren<Transform>())
                {
                    if(IsWheelTrack(piece.name) || (!piece.GetComponent<Renderer>() && !piece.GetComponent<Collider>())) continue;
                    parkedLiftParts.Add(piece.gameObject);
                    piece.gameObject.SetActive(false);
                }
            }
            Car.FitBonnetLip();
            // Hide the protruding grille safety rod and open directly from the front edge like a shop-prepped bay car.
            Car.Visible("HoodRelease",false);
            latch=Latch.Unlatched;
            shop.Player.SetFirstSedanTools(true);
            sound=Car.GetComponent<PartAudio>();
            catchGrip=Handle("Hood safety catch",Car.Point(AshfordServiceCar.CatchTab),new Vector3(.13f,.055f,.085f));
            lip=Handle("Hood leading edge",Car.HoodPoint(AshfordServiceCar.LiftGrip),new Vector3(.48f,.15f,.15f));
            lip.gameObject.SetActive(true);
            BuildErgonomicHoodCloseControls();
            Engine=Node(transform,"On-car engine service",Vector3.zero).AddComponent<SedanEngineService>();
            Engine.Build(shop);
            var wiperRoot=Node(transform,"Windscreen service",Vector3.zero);
            Wiper=wiperRoot.AddComponent<SedanWiperService>();
            Wiper.Build(shop);
            Wash=Node(transform,"Wash bay",Vector3.zero).AddComponent<SedanWash>();
            Wash.Build(shop,Car);
            guidance=gameObject.AddComponent<AshfordFirstTicketGuidance>();
            guidance.Build(this,shop);
            gameObject.AddComponent<WorkshopCartBatches>().Build(shop.Cart);
            ApplyUpgrades(shop.Run);
        }

        internal void ApplyUpgrades(ShiftRun run)
        {
            Wash?.ApplyUpgrades(run);
            Engine?.ApplyUpgrades(run);
        }

        public static bool IsWheelTrack(string item) => item=="Wheel track" ||
            item.StartsWith("Wheel track.",System.StringComparison.Ordinal);

        void BuildErgonomicHoodCloseControls()
        {
            // 1) Chest-height HoodPropRod release (y ≈ 1.12m on right fender) — natural real-car way to close an open hood!
            var propNode = Node(Car.Frame, "Hood prop rod close handle", new Vector3(.62f, 1.12f, 1.42f));
            propNode.SetActive(false);
            var propCol = propNode.AddComponent<BoxCollider>();
            propCol.size = new Vector3(.15f, .38f, .18f);
            propCol.isTrigger = true;
            propRodCloseBtn = Button(propNode, TriggerCloseOrOpenHood);
            propRodCloseBtn.MaxRayDistance = 2.5f;
            propRodCloseBtn.PromptProvider = () => WorkshopLocale.Tr("Trigger · Stow prop rod & close hood", "扳机 · 收起撑杆关上前盖");
            propRodCloseBtn.colliders.Clear();
            propRodCloseBtn.colliders.Add(propCol);

            // 2) Ray + touch quick toggle on the hood front lip so seated/shorter VR players never struggle with 1.88m height!
            var rayNode = Node(lip.transform, "Hood front quick toggle", Vector3.zero);
            rayNode.SetActive(false);
            var rayCol = rayNode.AddComponent<BoxCollider>();
            rayCol.size = new Vector3(.44f, .12f, .13f);
            rayCol.isTrigger = true;
            hoodRayToggleBtn = Button(rayNode, TriggerCloseOrOpenHood);
            hoodRayToggleBtn.MaxRayDistance = 2.5f;
            hoodRayToggleBtn.PromptProvider = () => HoodOpen
                ? WorkshopLocale.Tr("Trigger · Close hood", "扳机 · 合上车前盖")
                : WorkshopLocale.Tr("Trigger · Open hood", "扳机 · 抬起车前盖");
            hoodRayToggleBtn.colliders.Clear();
            hoodRayToggleBtn.colliders.Add(rayCol);
            rayNode.SetActive(true);
        }

        void TriggerCloseOrOpenHood()
        {
            if (shop.PanelOpen || shop.Player.Suspended || Engine.BusyHands) return;
            if (HoodOpen && !closing)
            {
                ClearPartFeedback(lip.transform);
                Engine.Close();
                operatingHand = null;
                closing = true;
            }
            else if (!HoodOpen && latch == Latch.Unlatched && !assisted && !closing)
            {
                assisted = true;
                WorkshopAtmosphere.PlayHoodClunk();
            }
        }

        void FitCabinLever()
        {
            // Sampled on the driver-side lower dash of the installed Ashford64.
            var surface=Car.Point(new Vector3(-.668f,.778f,.56082f));
            var outward=Car.Frame.TransformDirection(new Vector3(-.14073f,-.11156f,-.98374f));
            var rotation=Quaternion.LookRotation(-outward,Car.Frame.up);
            var position=surface+outward*.017f;
            cabinGrip=Handle("Cabin hood release",position,new Vector3(.070f,.052f,.050f));
            cabinGrip.transform.rotation=rotation;

            var mount=Box(transform,"Hood release bezel",Vector3.zero,new Vector3(.018f,.022f,.010f),new Color32(36,33,33,255));
            mount.GetComponent<Collider>().enabled=false;
            mount.transform.SetPositionAndRotation(surface+outward*.004f,rotation);
            cabinLever=Node(transform,"Cabin release lever",Vector3.zero).transform;
            cabinLever.SetPositionAndRotation(position,rotation);
            var paddle=Box(cabinLever,"Finger grip",Vector3.zero,new Vector3(.058f,.026f,.017f),new Color32(90,79,70,255));
            paddle.GetComponent<Collider>().enabled=false;
            var mark=Node(cabinLever,"Bonnet release pictogram",new Vector3(0f,0f,-.009f)).AddComponent<LineRenderer>();
            mark.useWorldSpace=false;
            mark.widthMultiplier=.0015f;
            mark.sharedMaterial=Finish(new Color32(205,194,174,255));
            mark.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            mark.positionCount=7;
            mark.SetPositions(new[]{
                new Vector3(-.012f,-.005f,0),new Vector3(-.012f,-.001f,0),new Vector3(-.007f,0,0),
                new Vector3(-.003f,.005f,0),new Vector3(.005f,.005f,0),new Vector3(.009f,.001f,0),
                new Vector3(.013f,.006f,0)
            });
        }


        MechanicalGrip Handle(string title,Vector3 position,Vector3 size)
        {
            var handle=Node(transform,title,Vector3.zero);
            handle.SetActive(false);
            handle.transform.SetPositionAndRotation(position,Quaternion.LookRotation(-Car.Frame.forward,Car.Frame.up));
            var hit=handle.AddComponent<BoxCollider>();
            hit.size=size;
            hit.isTrigger=true;
            var grip=handle.AddComponent<MechanicalGrip>();
            grip.colliders.Add(hit);
            return grip;
        }

        void ReadCabinRelease()
        {
            if(!cabinGrip.Read(shop.Player,out var palm))
            {
                operatingHand=null;
                cabinLever.position=cabinGrip.transform.position;
                return;
            }
            if(operatingHand!=cabinGrip.Hand)
            { operatingHand=cabinGrip.Hand; gripStart=palm; }
            float pull=Vector3.Dot(gripStart-palm,Car.Frame.forward);
            cabinLever.position=cabinGrip.transform.position-Car.Frame.forward*Mathf.Clamp(pull,0,CabinPull);
            if(pull<CabinPull) return;
            latch=Latch.Safety;
            popping=true;
            operatingHand=null;
            lockedRattle=0;
            lockedTugged=false;
            cabinGrip.gameObject.SetActive(false);
            lip.gameObject.SetActive(false);
            cabinLever.position=cabinGrip.transform.position;
            sound?.PlayRelease();
            shop.SetInstruction("Release the safety catch","At the front, pull the catch below the raised edge.","Primary latch released.");
        }

        void ReadLockedHoodTug()
        {
            if(lockedRattle>0)
            {
                lockedRattle=Mathf.MoveTowards(lockedRattle,0f,Time.deltaTime*2.8f);
                Car.SetHood(Mathf.Sin(lockedRattle*Mathf.PI)*.24f);
            }
            if(operatingHand) { lockedTugged=false; return; }
            if(!lip.Read(shop.Player,out _)) { lockedTugged=false; return; }
            if(lockedTugged) return;
            lockedTugged=true;
            lockedRattle=1f;
            sound?.PlayRelease();
            shop.Player.Pulse(lip.Hand,.16f,.06f);
            guidance?.FlashDriverDoorCue();
            shop.SetInstruction("Hood is latched","Open the driver door and pull the cabin release lever first.","Hood latched — use cabin lever.");
        }

        void WorkHood()
        {
            if(cabinGrip)
            {
                bool cabinReach=latch==Latch.Primary && guidance.DriverDoorAccessible;
                if(cabinReach!=cabinGrip.gameObject.activeSelf) cabinGrip.gameObject.SetActive(cabinReach);
            }
            if(shop.PanelOpen || shop.Player.Suspended)
            {
                operatingHand=null;
                Car.ReleaseCatch(0);
                if(cabinLever && cabinGrip) cabinLever.position=cabinGrip.transform.position;
                return;
            }
            if (propRodCloseBtn && propRodCloseBtn.gameObject.activeSelf != (HoodOpen && !closing))
                propRodCloseBtn.gameObject.SetActive(HoodOpen && !closing);
            if(HoodOpen && !closing)
            {
                if(Engine.BusyHands || !lip.Read(shop.Player,out var palm))
                { operatingHand=null; return; }
                // Allow closing the hood at ANY time (e.g. to reach the windscreen wipers freely and re-open later!).
                if(operatingHand!=lip.Hand)
                { operatingHand=lip.Hand; gripStart=palm; }
                if(Vector3.Dot(palm-gripStart,Car.Frame.up)>-.055f) return;
                ClearPartFeedback(lip.transform);
                Engine.Close();
                operatingHand=null;
                closing=true;
            }
            if(closing)
            {
                support=Mathf.MoveTowards(support,0f,Time.deltaTime*5f);
                Car.SetStay(support);
                if(support>0) return;
                hoodAngle=Mathf.MoveTowards(hoodAngle,0f,Time.deltaTime*85f);
                Car.SetHood(hoodAngle);
                lip.transform.position=Car.HoodPoint(AshfordServiceCar.LiftGrip);
                if(hoodAngle>0) return;
                latch=Latch.Unlatched;
                closing=false;
                lockedRattle=0;
                lockedTugged=false;
                lip.gameObject.SetActive(true);
                catchGrip.gameObject.SetActive(false);
                Car.ReleaseCatch(0);
                WorkshopAtmosphere.PlayHoodClunk();
                if(Engine && Engine.Complete)
                {
                    WorkshopAtmosphere.PlayEngineStartHealthy();
                    WorkshopAtmosphere.CelebrateStep(Car.Point(AshfordServiceCar.LiftGrip));
                }
                return;
            }
            if(hoodAngle>=FullOpen)
            {
                bool wasSupporting = support < 1f;
                support=Mathf.MoveTowards(support,1f,Time.deltaTime*4f);
                Car.SetStay(support);
                if(support>=1f)
                {
                    if(wasSupporting)
                    {
                        WorkshopAtmosphere.PlayHoodClunk();
                        shop.Player.Pulse(Car.Part("HoodPropRod"),.24f,.045f);
                    }
                    Engine.Open();
                    lip.gameObject.SetActive(true);
                }
                return;
            }
            if(latch==Latch.Primary)
            {
                ReadCabinRelease();
                if(latch==Latch.Primary) ReadLockedHoodTug();
                return;
            }
            if(popping)
            {
                hoodAngle=Mathf.MoveTowards(hoodAngle,PopAngle,Time.deltaTime*12f);
                Car.SetHood(hoodAngle);
                lip.transform.position=Car.HoodPoint(AshfordServiceCar.LiftGrip);
                if(hoodAngle>=PopAngle)
                {
                    popping=false;
                    catchGrip.gameObject.SetActive(true);
                }
                return;
            }
            var handle=latch==Latch.Unlatched?lip:catchGrip;
            if(assisted) hoodAngle=Mathf.MoveTowards(hoodAngle,FullOpen,Time.deltaTime*120f);
            else if(handle.Read(shop.Player,out var palm))
            {
                if(operatingHand!=handle.Hand)
                {
                    operatingHand=handle.Hand;
                    gripStart=palm;
                    angleAtGrip=hoodAngle;
                }
                var travel=palm-gripStart;
                if(latch==Latch.Safety)
                {
                    float pull=Vector3.Dot(travel,Car.Frame.forward);
                    Car.ReleaseCatch(pull/CatchPull);
                    if(pull<CatchPull) return;
                    latch=Latch.Unlatched;
                    catchGrip.gameObject.SetActive(false);
                    lip.gameObject.SetActive(true);
                    Car.ReleaseCatch(0);
                    sound?.PlayRelease();
                    operatingHand=null;
                    shop.SetInstruction("Lift the hood","Grip the raised front edge and lift.","Latch released.");
                }
                else
                {
                    hoodAngle=Mathf.Clamp(angleAtGrip+Vector3.Dot(travel,Car.Frame.up)*220f,0f,FullOpen);
                    assisted=hoodAngle>=12f;
                }
            }
            else
            {
                operatingHand=null;
                if(latch==Latch.Safety) { Car.ReleaseCatch(0); return; }
                hoodAngle=Mathf.MoveTowards(hoodAngle,0f,Time.deltaTime*55f);
            }
            Car.SetHood(hoodAngle);
            lip.transform.position=Car.HoodPoint(AshfordServiceCar.LiftGrip);
            if(hoodAngle<FullOpen) return;
            assisted=false;
            operatingHand=null;
            lip.gameObject.SetActive(false);
        }

        internal string NextGoalSummary()
        {
            if (Wash == null || Engine == null || Wiper == null) return "";
            int done = (Wash.Clean ? 1 : 0) + (Wiper.Complete ? 1 : 0) + (Engine.FilterFitted ? 1 : 0) +
                (Engine.LampTested ? 1 : 0) + (Engine.RadiatorRefitted && Engine.ShieldTight ? 1 : 0);
            if (done >= 5)
                return WorkshopLocale.Tr("✓ 5/5 DONE — Press HAND OVER below", "✓ 5/5 全部完成 — 点击下方「交车」结账");
            if (!Wash.Clean)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt(Wash.WashCoverage * 100f), 0, 99);
                return pct == 0
                    ? WorkshopLocale.Tr($"[{done}/5] Wash body (Left stick walks · Gun on right)", $"[{done}/5] 清洗车身 · 左摇杆移动 · 水枪在右侧")
                    : WorkshopLocale.Tr($"[{done}/5] Wash body ({pct}%) — Gun on right", $"[{done}/5] 清洗车身 ({pct}%) · 水枪在右侧");
            }
            if (!HoodOpen && (!Engine.FilterFitted || !Engine.LampTested || !Engine.RadiatorRefitted || !Engine.ShieldTight))
                return WorkshopLocale.Tr($"[{done}/5] Lift front hood edge to open bay", $"[{done}/5] 直接抬起引擎盖前缘");
            if (!Engine.FilterFitted)
                return WorkshopLocale.Tr($"[{done}/5] Air filter: unclip & swap element", $"[{done}/5] 空气滤芯：开卡扣换新滤芯");
            if (!Engine.LampTested)
                return WorkshopLocale.Tr($"[{done}/5] Left headlamp: swap bulb & plug", $"[{done}/5] 左前灯：拆螺母换灯泡并插回");
            if (!Engine.RadiatorRefitted || !Engine.ShieldTight)
                return WorkshopLocale.Tr($"[{done}/5] Cooling: drain, service radiator & refill", $"[{done}/5] 冷却水箱：排液拆装并回注");
            return WorkshopLocale.Tr($"[{done}/5] Wiper: swap worn blade on glass", $"[{done}/5] 雨刷：更换前挡老化雨刷");
        }

        void Update()
        {
            if(!shop || shop.ActiveJob!=this) return;
            if(shop.Paused) { operatingHand=null; return; }
            WorkHood();
            bool complete=Wash.Clean && Engine.Complete && Wiper.Complete;
            if(verified!=complete)
            {
                verified=complete;
                shop.SetVerified(complete);
            }
        }

        void OnDisable()
        {
            foreach(var part in parkedLiftParts) if(part) part.SetActive(true);
            parkedLiftParts.Clear();
            RestoreLegacyLiftMasts();
            if(Car) { Car.SetStay(0); Car.SetHood(0); Car.ReleaseCatch(0); }
            if(shop && shop.Player) shop.Player.SetFirstSedanTools(false);
        }
    }
}




