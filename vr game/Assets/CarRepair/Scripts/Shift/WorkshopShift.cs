using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    [DefaultExecutionOrder(120)]
    public sealed class WorkshopShift : MonoBehaviour
    {
        internal enum Page { Work, Stations, Controls, Settings, Pause, ExitToMenu, RestartJob, RestartShift, Tickets, Receipt, TicketDetails, Inspect, Details, Position, Guide, Intake, Shop }
        internal static readonly string[] Vehicles = { "Ashford64 sedan", "Ashford64 executive", "Ashford64 fleet" };
        internal static readonly string[] Complaints =
        {
            "Wash and service the Ashford64",
            "Seated cabin electrical, battery & valve cover overhaul",
            "Hydraulic lift brake pad & rear tyre valve overhaul"
        };
        internal static readonly string[] CustomerNotesEn =
        {
            "Customer: \"Muddy backroads left the shell filthy—filter's choked, left lamp out, coolant due, wipers streak.\"\nTasks: High-pressure wash · Air filter · Headlamp · Radiator · Wipers",
            "Customer: \"Speed 2 blower cuts out, battery cranks weak, and there's oil weeping around the valve cover.\"\nTasks: Sit in driver cabin · Blower module · 12V battery · Valve cover gasket · Start & verify",
            "Customer: \"Right-rear tyre is losing air, rear brakes squeal heavily, and the right tail light is out.\"\nTasks: Hydraulic lift · 2-bolt brake caliper & pad · Tyre valve & 240 kPa inflator · Open trunk & fix right tail lamp"
        };
        internal static readonly string[] CustomerNotesZh =
        {
            "车主留言：「刚跑完泥路车身满是泥，进气发闷、左前灯不亮、水箱渗液、雨刷刮不净。」\n任务：高压洗车 · 空气滤芯 · 左前灯 · 冷却水箱 · 前挡雨刷",
            "车主留言：「空调 2 档断风、打火无力电瓶灯亮，气门室盖边缘也在渗机油。」\n任务：射线入座驾驶舱排查 · 拆副驾下护板换调速模块 · 更换蓄电池 · 掀盖擦净凸轮轴腔换密封垫 · 点火复测",
            "车主留言：「右后胎总是慢漏气，后轮刹车异响，而且右后尾灯也不亮了。」\n任务：双柱举升拆右后轮 · 双销拆红卡钳换陶瓷片 · 气门芯换新充至 240 kPa · 掀后备箱拆内衬修右尾灯"
        };
        ShiftRun run = new ShiftRun();
        PartAudio vehicleAudio;
        float repairSeconds;
        int initialErrors, reportErrors, installAttempts;
        internal void RecordInstallAttempt() => installAttempts++;

        readonly Dictionary<string,int> failures = new Dictionary<string,int>();
        public Transform Bench { get; private set; }
        public Transform Bay { get; private set; }
        public Transform TravelKey => board ? board.TravelKey : null;
        public Transform Cart { get; private set; }

        Transform legacySedan, legacyContactRoot;
        bool legacyContactsEnabled;
        AshfordServiceCar parkedAshford;
        Vector3 firstSedanHome;
        Quaternion firstSedanHeading;
        public AshfordServiceCar FirstCar { get; private set; }
        public Transform Sedan => FirstCar ? FirstCar.Frame : legacySedan;
        public WorkshopPlayer Player { get; private set; }
        public WorkshopJob ActiveJob { get; private set; }
        public ServiceStation Station { get; private set; }
        public bool Paused { get; private set; }
        public bool PanelOpen => View != Page.Work && View != Page.Inspect;
        public bool AtDeskIntake => Station == ServiceStation.Desk && View == Page.Intake;
        public bool AtToolShop => View == Page.Shop;
        internal bool MenuVisible => board && board.MenuVisible;
        internal ShiftRun Run => run;
        internal Page View { get; private set; }
        internal int LastJob { get; private set; }
        internal int SelectedTicket { get; set; }
        Page deskReturnPage = Page.Intake;
        ServiceStation lastWorkStation = ServiceStation.Hood;
        internal string Objective { get; private set; }
        internal string Hint { get; private set; }
        internal string Evidence { get; private set; }
        internal string Notice { get; private set; }
        internal bool Tips { get; private set; } = true;
        internal bool ShowingHint { get; private set; }
        internal WorkshopInspection Inspection { get; private set; }
        internal string[] Receipts { get; private set; } = new string[ShiftRun.VehicleCount];
        WorkshopBoard board;
        WorkshopDecor decor;
        WorkshopMotionHint motionHint;
        GameObject jobRoot;
        Vector3 landing, facing, bayHome;
        float noticeUntil;
        bool starting, otherFender;
        string lastLessonAction;

        void Start()
        {
            parkedAshford = FindObjectOfType<AshfordServiceCar>();
            var vehicle = parkedAshford ? parkedAshford.transform.parent.GetComponentInChildren<ServiceVehicle>(true) :
                FindObjectOfType<ServiceVehicle>(true);
            if (!vehicle) { Debug.LogError("Workshop shift requires its service sedan in the scene."); enabled = false; return; }
            legacySedan = vehicle.transform;
            legacyContactRoot = legacySedan.parent.Find("Repair contact surfaces");
            legacyContactsEnabled = legacyContactRoot && legacyContactRoot.gameObject.activeSelf;
            firstSedanHome = parkedAshford ? parkedAshford.Frame.position : legacySedan.position - Vector3.up * AshfordServiceCar.TrackOffset;
            firstSedanHeading = parkedAshford ? parkedAshford.Frame.rotation : legacySedan.rotation;
            vehicleAudio = vehicle.GetComponent<PartAudio>();
            var props = Sedan.parent;
            while (props && !props.Find("Repair parts cart")) props = props.parent;
            if (!props) { Debug.LogError("Workshop shift could not find the parts cart."); enabled = false; return; }
            Cart = props.Find("Repair parts cart");
            BuildCartSummonHandle();
            // The original display wrench occupied the same patch of wood as the working vise.
            var displayWrench = props.parent ? props.parent.Find("Wrench") : null;
            if (displayWrench) displayWrench.gameObject.SetActive(false);
            Bay = Anchor("Vehicle bay origin", new Vector3(Sedan.position.x, 0, Sedan.position.z), 0);
            bayHome=Bay.position;
            Bench = Anchor("Worktop origin",new Vector3(-5.9f,.94f,.8f),-90);
            DisableLegacyValveCoverTask();
            Player = gameObject.AddComponent<WorkshopPlayer>();
            Player.Initialize(this);
            Inspection = gameObject.AddComponent<WorkshopInspection>();
            board = gameObject.AddComponent<WorkshopBoard>();
            board.Initialize(this);
            gameObject.AddComponent<WorkshopAtmosphere>();
            decor = gameObject.AddComponent<WorkshopDecor>();
            decor.Build(this);
            motionHint=gameObject.AddComponent<WorkshopMotionHint>();
            gameObject.AddComponent<WorkshopVisualGuide>().Initialize(this);
            legacySedan.gameObject.SetActive(false);
            if (legacyContactRoot) legacyContactRoot.gameObject.SetActive(false);
            SelectedTicket = 0;
            OpenDeskComputer(Page.Intake, true);
            WorkshopFieldCheck.Attach(this);
            Debug.Log("Workshop shift ready | Garage OS | Desk | "+(UnityEngine.XR.XRSettings.isDeviceActive?"XR active":"Desktop view"));
        }

        internal void OpenDeskComputer(Page page = Page.Intake, bool playChime = false)
        {
            if (page == Page.Intake) SelectedTicket = Mathf.Clamp(SelectedTicket, 0, ShiftRun.VehicleCount - 1);
            deskReturnPage = page == Page.Receipt ? Page.Receipt : Page.Intake;
            Station = ServiceStation.Desk;
            motionHint.Stop();
            Inspection.Close();
            ParkCart(ServiceStation.Desk);
            PoseFor(ServiceStation.Desk, out landing, out facing);
            Player.Travel(landing, facing, () =>
            {
                Open(page);
                if (playChime) WorkshopAtmosphere.PlayNewOrder();
            });
            Inspection.FrameStation(Station, Bench, Bay);
        }

        public void AcceptSelectedJob()
        {
            int index = Mathf.Clamp(SelectedTicket, 0, ShiftRun.VehicleCount - 1);
            BeginJob(index, index == 0);
        }

        public void SelectTicket(int index)
        {
            SelectedTicket = Mathf.Clamp(index, 0, ShiftRun.VehicleCount - 1);
            Notice = null;
            board.Refresh();
        }

        public bool BuyToolUpgrade(ToolUpgrade upgrade)
        {
            if (run.HasUpgrade(upgrade))
            {
                Inform(WorkshopLocale.Tr("Upgrade already equipped.", "该工具升级已装备。"));
                return false;
            }
            if (!run.BuyUpgrade(upgrade))
            {
                int price = ShiftRun.UpgradePrices[(int)upgrade];
                Inform(WorkshopLocale.Tr($"Need ${price} (balance ${run.Balance}).", $"需要 ${price}（当前余额 ${run.Balance}）。"));
                return false;
            }
            var origin = Player && Player.Head ? Player.Head.position + Player.Head.forward * .72f : transform.position;
            WorkshopAtmosphere.PlayPurchase(origin);
            int goalBonus = run.ClaimGoalBonuses();
            ApplyUpgradesToEquipment();
            decor?.RefreshProgress();
            Inform(goalBonus > 0
                ? WorkshopLocale.Tr($"Upgrade equipped! +${goalBonus} shift goal bonus!", $"升级已生效！达成班次目标额外奖励 +${goalBonus}！")
                : WorkshopLocale.Tr("Upgrade installed and ready.", "升级已安装生效！"));
            return true;
        }

        internal void ApplyUpgradesToEquipment()
        {
            Player?.ApplyUpgrades(run);
            if (ActiveJob is FirstSedanJob first) first.ApplyUpgrades(run);
        }

        internal void ReturnToActiveBay()
        {
            if (!ActiveJob) { Open(Page.Intake); return; }
            var target = Available(lastWorkStation) ? lastWorkStation :
                run.Job == 1 ? ServiceStation.Cabin : run.Job == 2 ? ServiceStation.Lift : ServiceStation.Hood;
            Land(target);
        }

        void BuildCartSummonHandle()
        {
            if (!Cart || Cart.Find("Cart summon bar")) return;
            var barRoot = WorkshopProps.Node(Cart, "Cart summon bar", new Vector3(0f, .86f, -.63f)).transform;
            var grip = WorkshopProps.Box(barRoot, "Summon cart handle", Vector3.zero, new Vector3(.38f, .036f, .042f), WorkshopMenuStyle.TealAccent);
            grip.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            grip.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            grip.GetComponent<BoxCollider>().isTrigger = true;
            var btn = WorkshopProps.Button(grip, SummonCartNearPlayer);
            btn.MaxRayDistance = 4.2f;
            btn.PromptProvider = () => WorkshopLocale.Tr("Trigger · Pull cart here", "扳机 · 把工具车拉到身边");
        }

        public void SummonCartNearPlayer()
        {
            if (!Cart || !Player || !Player.Head || Paused || PanelOpen || Player.IsSeatedInCabin) return;
            Vector3 headFloor = new Vector3(Player.Head.position.x, 0f, Player.Head.position.z);
            Vector3 lookFlat = Vector3.ProjectOnPlane(Player.Head.forward, Vector3.up).normalized;
            if (lookFlat.sqrMagnitude < .01f) lookFlat = Vector3.forward;
            Vector3 rightFlat = Vector3.Cross(Vector3.up, lookFlat).normalized;

            // Try placing ~0.92m to the player's side/front-side while staying safely outside the car chassis & lift columns!
            Vector3 chosen = headFloor + rightFlat * .92f + lookFlat * .22f;
            if (FirstCar)
            {
                Vector3 localP = FirstCar.Frame.InverseTransformPoint(headFloor);
                float side = localP.x >= 0f ? 1f : -1f;
                float safeX = side * Mathf.Max(Mathf.Abs(localP.x) + .68f, 1.82f);
                float safeZ = Mathf.Clamp(localP.z, -2.35f, 2.15f);
                // Keep clear of two-post hydraulic lift columns around z ∈ [-0.55, +0.55] on Ticket #3
                if (ActiveJob is WheelJob && Mathf.Abs(safeZ) < .78f)
                    safeZ = localP.z < 0f ? -.98f : .98f;
                chosen = FirstCar.Point(new Vector3(Mathf.Clamp(safeX, -3.1f, 3.1f), 0f, safeZ));
                chosen.y = 0f;
            }
            Vector3 toPlayer = headFloor - chosen;
            Quaternion rot = toPlayer.sqrMagnitude > .01f
                ? Quaternion.LookRotation(Vector3.Cross(toPlayer.normalized, Vector3.up), Vector3.up)
                : Cart.rotation;
            // Face the -Z front side of the cart toward the player!
            if (Vector3.Dot(rot * Vector3.back, toPlayer.normalized) < 0f)
                rot = Quaternion.Euler(0f, 180f, 0f) * rot;

            Cart.SetPositionAndRotation(chosen, rot);
            Physics.SyncTransforms();
            WorkshopAtmosphere.PlayHoodClunk();
            Player.Pulse(Cart, .26f, .045f);
        }

        Transform Anchor(string title, Vector3 world, float yaw)
        {
            var point = WorkshopProps.Node(transform, title, Vector3.zero).transform;
            point.SetPositionAndRotation(world,Quaternion.Euler(0,yaw,0));
            return point;
        }

        void DisableLegacyValveCoverTask()
        {
            foreach (var panel in FindObjectsOfType<RepairTaskPanel>(true))
            {
                panel.HideMarker();
                panel.gameObject.SetActive(false);
            }
            foreach (var old in FindObjectsOfType<RepairWorkstation>(true)) old.enabled = false;
            foreach (var old in Sedan.GetComponentsInChildren<MonoBehaviour>(true))
                if (old is RepairTask || old is PartSocket || old is RepairPart || old is HoodLatch || old is ServiceWheel) old.enabled = false;
            foreach (var old in FindObjectsOfType<RepairPart>(true))
                if (old.Kind == RepairPart.PartKind.ServiceableCover && !old.transform.IsChildOf(Sedan)) old.gameObject.SetActive(false);
            foreach (var name in new[]{"Old cover tray","New cover tray"}) { var tray = Cart.Find(name); if (tray) tray.gameObject.SetActive(false); }
        }

        internal void BeginJob(int index, bool guided = false)
        {
            if (!run.CanBegin(index)) return;
            starting = true;
            ClearJob();
            ReplaceFirstCar(index);
            run.Begin(index);
            repairSeconds=0;
            initialErrors=vehicleAudio ? vehicleAudio.ErrorCount : 0;
            reportErrors=0;
            installAttempts=0;
            LastJob = index;
            Bay.position=bayHome;
            otherFender = false;
            SetPause(false);
            View = Page.Work;
            Objective = Complaints[index];
            Hint = Evidence = Notice = null;
            failures.Clear();
            ShowingHint = false;

            jobRoot = WorkshopProps.Node(transform,Vehicles[index] + " work order",Vector3.zero);
            Type[] jobs = { typeof(FirstSedanJob), typeof(CabinJob), typeof(WheelJob) };
            ActiveJob = (WorkshopJob)jobRoot.AddComponent(jobs[index]);
            Station = index == 1 ? ServiceStation.Cabin :
                index == 2 ? ServiceStation.Wheel : ServiceStation.Hood;
            lastWorkStation = Station;
            ParkCart(Station);
            ActiveJob.Begin(this,guided);
            ApplyUpgradesToEquipment();
            WorkshopAtmosphere.PlayShutterTransition();
            WorkshopAtmosphere.PlayEngineArrival();
            starting = false;
            Land(Station,firstArrival:index==0);
        }

        void ReplaceFirstCar(int ticket)
        {
            if (FirstCar)
            {
                FirstCar.gameObject.SetActive(false);
                Destroy(FirstCar.gameObject);
                FirstCar = null;
            }
            bool usesStudioAshford = ticket >= 0 && ticket <= 2;
            if (parkedAshford) parkedAshford.gameObject.SetActive(false);
            legacySedan.gameObject.SetActive(false);
            if (legacyContactRoot) legacyContactRoot.gameObject.SetActive(!usesStudioAshford && legacyContactsEnabled);
            vehicleAudio = legacySedan.GetComponent<PartAudio>();
            if (!usesStudioAshford) return;

            if (ticket == 0 && parkedAshford)
            {
                parkedAshford.gameObject.SetActive(true);
                FirstCar = parkedAshford;
                parkedAshford = null;
            }
            else
            {
                var instance = Instantiate(FleetVehicleLibrary.Load().firstSedan, firstSedanHome, firstSedanHeading);
                instance.name = ticket == 0 ? "Ashford64 - First ticket" :
                    ticket == 1 ? "Ashford64 - Executive cabin ticket" : "Ashford64 - Fleet wheel & brake ticket";
                instance.transform.SetParent(legacySedan.parent, true);
                FirstCar = instance.AddComponent<AshfordServiceCar>();
            }
            FirstCar.Bind(vehicleAudio);
            vehicleAudio = FirstCar.GetComponent<PartAudio>();
            Player?.UpdateSedanFootprint(Sedan);
            Physics.SyncTransforms();
        }

        void ClearJob()
        {
            if(motionHint) motionHint.Stop();
            Inspection?.Close();
            if(Player) Player.ClearSeatImmediate();
            foreach (var hand in FindObjectsOfType<WorkshopHandInteractor>())
                if (hand && hand.hasSelection && hand.interactionManager) hand.interactionManager.CancelInteractorSelection((IXRSelectInteractor)hand);
            Player.ResetTools();
            if (jobRoot) { jobRoot.SetActive(false); Destroy(jobRoot); }
            ActiveJob = null;
            jobRoot = null;
        }

        public void SetInstruction(string objective,string hint,string evidence = null)
        {
            bool changed = Objective != objective;
            if (!changed && Hint == hint && (evidence == null || Evidence == evidence)) return;
            Objective = objective;
            Hint = hint;
            if (evidence != null) Evidence = evidence;
            if (changed) { ShowingHint = false; Notice = null; failures.Clear(); }
            if (!starting) board?.Refresh();
        }

        public void SetVerified(bool value)
        {
            if (run.Verified == value) return;
            run.Verify(run.Ticket,value);
            if (value && !starting && Player && Player.Head)
                WorkshopAtmosphere.CelebrateStep(Player.Head.position + Player.Head.forward * .65f);
            if (!starting) board?.Refresh();
        }

        public void ReportAttempt(string key,string explanation)
        {
            if (string.IsNullOrEmpty(key)) return;
            failures.TryGetValue(key,out int count);
            failures[key] = count + 1;
            reportErrors++;
            if (count == 1 && Tips)
            {
                ShowingHint = true;
                motionHint.Play(ActiveJob);
                Inform(explanation);
            }
        }

        internal void Inform(string message)
        {
            Notice = message;
            noticeUntil = Time.unscaledTime + 9f;
            board?.Refresh();
        }

        void Update()
        {
            if(ActiveJob && !Paused && !Player.Suspended) repairSeconds+=Time.unscaledDeltaTime;
            if(ActiveJob && ActiveJob.TryLesson(out var lesson) && lastLessonAction!=lesson.Action)
            {
                lastLessonAction=lesson.Action;
                board.Refresh();
            }
            if (Notice != null && Time.unscaledTime >= noticeUntil)
            { Notice = null; board.Refresh(); }
        }

        public void ShowHint()
        {
            if (Paused || !ActiveJob) return;
            if (View != Page.Work) Open(Page.Work);
            if (ActiveJob is FirstSedanJob first) { first.RequestGuidance(); return; }
            ShowingHint = true;
            if (ActiveJob is SedanMountJob sedan) sedan.RequestHelp();
            motionHint.Play(ActiveJob);
            board.Refresh();
        }

        internal void ToggleTips() { Tips = !Tips; ShowingHint = false; motionHint.Stop(); board.Refresh(); }
        public void ToggleMenu()
        {
            if (Paused) { Open(Page.Pause); return; }
            if (!ActiveJob) { Open(View == Page.Shop ? deskReturnPage : Page.Shop); return; }
            if (Station == ServiceStation.Desk) { ReturnToActiveBay(); return; }
            Open(PanelOpen && View != Page.Receipt ? Page.Work : Page.Stations);
        }

        public void TogglePause()
        {
            SetPause(!Paused);
            Open(Paused ? Page.Pause : ActiveJob ? Page.Work : deskReturnPage);
        }

        internal void ExitToMenu()
        {
            UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(WorkshopMainMenu.ScenePath);
        }

        void SetPause(bool value)
        {
            Paused = value;
            Time.timeScale = value ? 0f : 1f;
        }

        void OnDestroy()
        {
            if (FirstCar) Destroy(FirstCar.gameObject);
            if (Paused) Time.timeScale = 1f;
        }

        internal void Open(Page page)
        {
            if (page == Page.Pause && !Paused) SetPause(true);
            if (page != Page.Inspect) Inspection.Close();
            else if (!ActiveJob || !ActiveJob.InspectTarget) { Inform("Place a workpiece in view first."); return; }
            if(View!=page) Notice=null;
            bool wasOverlay = PanelOpen;
            View = page;
            if(PanelOpen) motionHint.Stop();
            if (page == Page.Inspect) Inspection.Show(ActiveJob.InspectTarget);
            board.PositionForView(landing,facing,PanelOpen, !wasOverlay || page==Page.Pause);
            Player.GateInputs();
            board.Refresh();
        }

        internal void Back()
        {
            if (Paused) { Open(Page.Pause); return; }
            if (ActiveJob)
            {
                if (Station == ServiceStation.Desk)
                {
                    if (View == Page.Shop) { Open(Page.Intake); return; }
                    if (View == Page.Controls || View == Page.Settings || View == Page.Guide) { Open(Page.Intake); return; }
                    ReturnToActiveBay();
                    return;
                }
                Open(Page.Work);
                return;
            }
            if (View == Page.Shop || View == Page.Guide || View == Page.Controls || View == Page.Settings || View == Page.Tickets)
                Open(deskReturnPage);
            else
                Open(Page.Intake);
        }

        public bool CloseInspect()
        {
            if (View != Page.Inspect) return false;
            Back();
            return true;
        }

        public WorkshopBoard Board => board;
        public WorkshopGuideVideo GuideVideo => board ? board.Guide : null;
        public bool GuideOpen => View == Page.Guide;
        public void OpenGuide() { if (ActiveJob is FirstSedanJob || !ActiveJob) Open(Page.Guide); }
        public void CloseGuide() { if (View == Page.Guide) Back(); }

        public bool IsPanelControl(Transform control) => board && control && board.Owns(control);

        internal bool Available(ServiceStation station)
        {
            if (station == ServiceStation.Desk) return true;
            if (!ActiveJob) return false;
            if (ActiveJob is FirstSedanJob || ActiveJob is SedanMountJob) return station == ServiceStation.Hood;
            // Car #2 and Car #3 are full walk-around bay repairs matching Car #1 — zero forced bench teleports!
            if (ActiveJob is CabinJob) return station == ServiceStation.Cabin;
            if (ActiveJob is WheelJob) return station == ServiceStation.Wheel;
            return station == ServiceStation.Bench || station == ServiceStation.Hood;
        }

        bool TravelBlocked => Player.BusyHands || !Player.ToolsStowed || (ActiveJob && !ActiveJob.CanTravel);

        public void GoTo(ServiceStation station)
        {
            if (Paused || !Available(station)) return;
            string issue=ActiveJob ? ActiveJob.TravelIssue(station) : null;
            if(issue!=null) { Back(); Inform(issue); motionHint.Play(ActiveJob); return; }
            if (TravelBlocked)
            { Inform("Put the part on its carrier and return your tools before moving."); return; }
            if (station == ServiceStation.Desk)
            {
                OpenDeskComputer(ActiveJob ? Page.Shop : Page.Intake, false);
                return;
            }
            lastWorkStation = station;
            Land(station);
        }

        internal void Recenter()
        {
            if (TravelBlocked) { Inform("Free both hands and wait for the equipment to stop before resetting your stance."); return; }
            Land(Station);
        }

        void Land(ServiceStation station,bool firstArrival=false)
        {
            Station = station;
            motionHint.Stop();
            Inspection.Close();
            View = Page.Work;
            ParkCart(station);
            ActiveJob?.OnStationChanged(station);
            PoseFor(station,out landing,out facing);
            if(firstArrival) facing=Quaternion.AngleAxis(-13f,Vector3.up)*facing;
            if (!ActiveJob)
            {
                // Open the receipt from the actual desk eye pose while the curtain is opaque.
                Player.Travel(landing,facing,()=>Open(Page.Receipt));
                Inspection.FrameStation(Station,Bench,Bay);
                return;
            }
            ApplyStationPose();
        }

        void ApplyStationPose()
        {
            Player.Travel(landing,facing);
            board.PositionForView(landing,facing,false,true);
            Inspection.FrameStation(Station,Bench,Bay);
            board.Refresh();
        }

        void ParkCart(ServiceStation station)
        {
            Vector3 position;
            Quaternion rotation = Quaternion.identity;
            if (station == ServiceStation.Bench)
                position = new Vector3(-5.03f,0,run.Job == 2 ? -.32f : -.10f);
            else if(station==ServiceStation.Hood && ActiveJob is FirstSedanJob)
            {
                position=Bay.position+new Vector3(-1.80f,0,-1.08f);
                rotation=Quaternion.Euler(0,90,0);
            }
            else if (station == ServiceStation.Hood && ActiveJob && ActiveJob.HoodTarget)
            {
                PoseFor(station,out var floor,out var forward);
                Bounds chassis = Sedan.GetComponent<BoxCollider>().bounds;
                if (Mathf.Abs(forward.z) > .8f)
                {
                    // At the nose, park across the car, with the tray facing the mechanic.
                    var across = Vector3.Cross(Vector3.up,forward);
                    position = floor + across * .88f - forward * .16f;
                    rotation = Quaternion.LookRotation(-across);
                }
                else
                {
                    float side = Mathf.Sign(floor.x - chassis.center.x);
                    float end = Mathf.Sign(floor.z - chassis.center.z);
                    position = new Vector3(chassis.center.x + side * (chassis.extents.x + .43f),0,floor.z + end * .98f);
                    rotation = Quaternion.LookRotation(Vector3.back * end);
                }
            }
            else if (station == ServiceStation.Cabin && FirstCar)
            {
                // Place parts cart beside front-left (driver side nose, clear of open DoorFL and hood!)
                position = FirstCar.Point(new Vector3(-1.82f, 0f, 1.38f));
                position.y = 0f;
                rotation = Quaternion.LookRotation(FirstCar.Frame.right, Vector3.up);
            }
            else if ((station == ServiceStation.Lift || station == ServiceStation.Wheel) && FirstCar)
            {
                // Place parts cart cleanly behind the lift post on the WheelRR side (zero post clipping, 1 step from hub & cradle!)
                position = FirstCar.Point(new Vector3(2.62f, 0f, -1.05f));
                position.y = 0f;
                rotation = Quaternion.LookRotation(-FirstCar.Frame.right, Vector3.up);
            }
            else
                position = Bay.position + new Vector3(-1.44f,0,-2.55f);
            Cart.SetPositionAndRotation(position,rotation);
        }

        void PoseFor(ServiceStation station,out Vector3 p,out Vector3 forward)
        {
            p = Bay.position;
            forward = Vector3.left;
            switch (station)
            {
                case ServiceStation.Bench: p = Bench.position + Vector3.right*.64f; break;
                case ServiceStation.Cabin:
                    if (FirstCar)
                    {
                        // Stand cleanly outside the DRIVER door (DoorFL) facing the car & tool cart!
                        p = FirstCar.Point(new Vector3(-1.82f, 0f, -.18f));
                        forward = FirstCar.Point(new Vector3(-.35f, 0f, .05f)) - p;
                    }
                    else { p += new Vector3(1.78f, 0, .12f); forward = Vector3.left; }
                    break;
                case ServiceStation.Wheel:
                    if (FirstCar)
                    {
                        // Stand cleanly outside the WheelRR & rear flank, well clear of the lift column, viewing wheel + lift + cradle + cart!
                        p = FirstCar.Point(new Vector3(2.75f, 0f, -2.05f));
                        forward = FirstCar.Point(new Vector3(.55f, 0f, -.85f)) - p;
                    }
                    else { p += new Vector3(-2.75f, 0, 2.05f); forward = new Vector3(.65f, 0, -.75f); }
                    break;
                case ServiceStation.Lift:
                    if (FirstCar)
                    {
                        p = FirstCar.Point(new Vector3(-2.15f, 0f, .10f));
                        forward = FirstCar.Frame.right;
                    }
                    else { p += new Vector3(2.15f, 0, -.10f); forward = Vector3.left; }
                    break;
                case ServiceStation.Desk: p = new Vector3(-2.85f,0,-3.7f); forward = Vector3.forward; break;
                case ServiceStation.Hood:
                    if(ActiveJob is FirstSedanJob first)
                    {
                        p=first.Car.Point(new Vector3(-.12f,0,3.75f));
                        forward=-first.Car.Frame.forward;
                        break;
                    }
                    var latch = Sedan.GetComponentInChildren<HoodLatch>(true);
                    var target = ActiveJob ? ActiveJob.HoodTarget : null;
                    var point = target ? target.position : latch ? latch.transform.position : Bay.position + Vector3.back*2f;
                    if (latch && Vector3.Distance(point,latch.transform.position) < .40f)
                    {
                        forward = Vector3.ProjectOnPlane(Bay.position - latch.transform.position,Vector3.up).normalized;
                        p = point - forward*.47f;
                    }
                    else
                    {
                        float side = point.x < Bay.position.x ? -1f : 1f;
                        if (Mathf.Abs(point.x-Bay.position.x)<.12f) side = -1f;
                        if (otherFender) side = -side;
                        var chassis=Sedan.GetComponent<BoxCollider>().bounds;
                        p = new Vector3(chassis.center.x+side*(chassis.extents.x+.13f),0,point.z);
                        forward = point-p;
                    }
                    break;
            }
            p.y = 0;
            forward.y = 0;
            forward.Normalize();
        }

        public void OtherFender()
        {
            if (Station != ServiceStation.Hood || Paused) return;
            if (TravelBlocked) { Inform("Stow loose parts on the cart and return both tools to the belt."); return; }
            otherFender = !otherFender;
            Land(Station);
        }

        internal void ApproachCart()
        {
            if (!ActiveJob || Paused) return;
            if (TravelBlocked) { Inform("Stow loose parts on the cart and return both tools to the belt."); return; }
            Inspection.Close();
            View = Page.Work;
            PoseFor(Station,out var floor,out _);
            // Stand outside the nearest side of the full rectangular counter, including its long ends.
            var local = Cart.InverseTransformPoint(floor);
            bool longSide = Mathf.Abs(local.x) / .36f > Mathf.Abs(local.z) / .60f;
            if (Station == ServiceStation.Hood || Station == ServiceStation.Bench) longSide = false;
            if (Station == ServiceStation.Bench && run.Job == 2) { longSide = true; local.x = .36f; }
            var outward = longSide ? Vector3.right * (local.x < 0 ? -1 : 1) : Vector3.forward * (local.z < 0 ? -1 : 1);
            var edge = new Vector3(Mathf.Clamp(local.x,-.36f,.36f),0,Mathf.Clamp(local.z,-.60f,.60f));
            if (longSide) edge.x = outward.x * .36f;
            else { edge.z = outward.z * .60f; edge.x = Mathf.Clamp(edge.x,-.16f,.16f); }
            landing = Cart.TransformPoint(edge + outward * .25f);
            facing = -Cart.TransformDirection(outward);
            ApplyStationPose();
        }

        internal void ReplayReceipt()
        {
            if (!Paused && !ActiveJob && View==Page.Receipt && run.HasDelivered(LastJob))
                BeginJob(LastJob,LastJob==0);
        }

        internal void HandOver()
        {
            if (Paused || !ActiveJob || !run.Verified) { Inform("Run the installed part's final check first."); return; }
            if (TravelBlocked) { Inform("Return tools and secure the part before handover."); return; }
            if (!run.Deliver(run.Ticket)) return;
            string outcome=ActiveJob is FirstSedanJob ? FirstSedanJob.RepairSummary :
                string.IsNullOrEmpty(Evidence) ? "Installed check passed." : Evidence;
            int errors=Mathf.Max(0,(vehicleAudio ? vehicleAudio.ErrorCount : 0)-initialErrors)+reportErrors;
            int payout=run.RecordPayout(LastJob,errors,run.LastDeliveryWasFirst);
            int goalBonus=run.ClaimGoalBonuses();
            string tag=run.LastDeliveryWasFirst ? "" : WorkshopLocale.Tr(" (Replay)"," (重修练习)");
            string bonusTag=goalBonus>0 ? WorkshopLocale.Tr($"  Goal +${goalBonus}",$"  目标奖励 +${goalBonus}") : "";
            Receipts[LastJob]=outcome+"\n"+RepairTask.FormatResult(repairSeconds,errors,installAttempts)+
                $"\nInvoice +${payout}{tag}{bonusTag}    Balance ${run.Balance}    Rating {run.LastStars}/3";
            WorkshopAtmosphere.CelebrateHandover(Player.Head.position+Player.Head.forward*.75f);
            WorkshopAtmosphere.PlayEngineStartHealthy();
            decor?.RefreshProgress();
            SelectedTicket = run.NextRecommendedJob;
            ClearJob();
            deskReturnPage = Page.Receipt;
            Land(ServiceStation.Desk);
        }

        internal void RestartShift()
        {
            run.Reset();
            Array.Clear(Receipts,0,Receipts.Length);
            Tips = true;
            SelectedTicket = 0;
            ClearJob();
            ApplyUpgradesToEquipment();
            decor?.RefreshProgress();
            OpenDeskComputer(Page.Intake, true);
        }
    }
}







