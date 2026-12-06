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

        internal static readonly string[] Vehicles =
        {
            TicketCatalog.Get(0).VehicleName,
            TicketCatalog.Get(1).VehicleName,
            TicketCatalog.Get(2).VehicleName,
        };
        internal static readonly string[] Complaints =
        {
            TicketCatalog.Get(0).Complaint,
            TicketCatalog.Get(1).Complaint,
            TicketCatalog.Get(2).Complaint,
        };
        internal static readonly string[] CustomerNotesEn =
        {
            TicketCatalog.Get(0).CustomerNoteEn,
            TicketCatalog.Get(1).CustomerNoteEn,
            TicketCatalog.Get(2).CustomerNoteEn,
        };
        internal static readonly string[] CustomerNotesZh =
        {
            TicketCatalog.Get(0).CustomerNoteZh,
            TicketCatalog.Get(1).CustomerNoteZh,
            TicketCatalog.Get(2).CustomerNoteZh,
        };

        ShiftRun run = new ShiftRun();
        PartAudio vehicleAudio;
        float repairSeconds;
        int initialErrors, reportErrors, installAttempts, installMisses;
        bool exitingToMenu;
        internal void RecordInstallAttempt() => installAttempts++;
        internal void RecordInstallMiss() { installAttempts++; installMisses++; }

        readonly Dictionary<string, int> failures = new Dictionary<string, int>();
        public Transform Bench { get; private set; }
        public Transform Bay { get; private set; }
        public Transform TravelKey => board ? board.TravelKey : null;
        public Transform Cart { get; private set; }

        Transform legacySedan, legacyContactRoot;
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
        readonly string[] receiptsEn = new string[ShiftRun.VehicleCount];
        readonly string[] receiptsZh = new string[ShiftRun.VehicleCount];

        internal string GetReceipt(int job)
        {
            if (job < 0 || job >= ShiftRun.VehicleCount) return "";
            string localized = WorkshopLocale.Chinese ? receiptsZh[job] : receiptsEn[job];
            return !string.IsNullOrEmpty(localized) ? localized : (Receipts[job] ?? "");
        }

        WorkshopBoard board;
        WorkshopDecor decor;
        WorkshopMotionHint motionHint;
        GameObject jobRoot;
        Vector3 landing, facing, bayHome;
        float noticeUntil;
        bool starting, otherFender;

        void Start()
        {
            parkedAshford = FindObjectOfType<AshfordServiceCar>();
            var vehicle = parkedAshford ? parkedAshford.transform.parent.GetComponentInChildren<ServiceVehicle>(true) :
                FindObjectOfType<ServiceVehicle>(true);
            if (!vehicle) { Debug.LogError("Workshop shift requires its service sedan in the scene."); enabled = false; return; }
            legacySedan = vehicle.transform;
            legacyContactRoot = legacySedan.parent.Find("Repair contact surfaces");
            firstSedanHome = parkedAshford ? parkedAshford.Frame.position : legacySedan.position - Vector3.up * AshfordServiceCar.TrackOffset;
            firstSedanHeading = parkedAshford ? parkedAshford.Frame.rotation : legacySedan.rotation;
            vehicleAudio = vehicle.GetComponent<PartAudio>();

            var props = Sedan.parent;
            while (props && !props.Find("Repair parts cart")) props = props.parent;
            if (!props) { Debug.LogError("Workshop shift could not find the parts cart."); enabled = false; return; }
            Cart = props.Find("Repair parts cart");
            BuildCartSummonHandle();

            var displayWrench = props.parent ? props.parent.Find("Wrench") : null;
            if (displayWrench) displayWrench.gameObject.SetActive(false);

            Bay = Anchor("Vehicle bay origin", new Vector3(Sedan.position.x, 0, Sedan.position.z), 0);
            bayHome = Bay.position;
            Bench = Anchor("Worktop origin", new Vector3(-5.9f, .94f, .8f), -90);
            HideLegacySceneProps();

            Player = gameObject.AddComponent<WorkshopPlayer>();
            Player.Initialize(this);
            Tips = WorkshopSettings.Tips;
            Inspection = gameObject.AddComponent<WorkshopInspection>();
            board = gameObject.AddComponent<WorkshopBoard>();
            board.Initialize(this);
            gameObject.AddComponent<WorkshopAtmosphere>();
            decor = gameObject.AddComponent<WorkshopDecor>();
            decor.Build(this);
            motionHint = gameObject.AddComponent<WorkshopMotionHint>();

            legacySedan.gameObject.SetActive(false);
            if (legacyContactRoot) legacyContactRoot.gameObject.SetActive(false);
            SelectedTicket = 0;
            OpenDeskComputer(Page.Intake, true);
            WorkshopFieldCheck.Attach(this);
            Debug.Log("Workshop shift V2 ready | Garage OS | Desk | " + (UnityEngine.XR.XRSettings.isDeviceActive ? "XR active" : "Desktop view"));
        }

        void HideLegacySceneProps()
        {
            foreach (var panel in FindObjectsOfType<RepairTaskPanel>(true))
                panel.gameObject.SetActive(false);
            foreach (var old in FindObjectsOfType<RepairPart>(true))
                if (old.Kind == RepairPart.PartKind.ServiceableCover && !old.transform.IsChildOf(Sedan))
                    old.gameObject.SetActive(false);
            foreach (var name in new[] { "Old cover tray", "New cover tray" })
            {
                var tray = Cart.Find(name);
                if (tray) tray.gameObject.SetActive(false);
            }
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
            ActiveJob?.ApplyUpgrades(run);
        }

        internal void ReturnToActiveBay()
        {
            if (!ActiveJob) { Open(Page.Intake); return; }
            var target = Available(lastWorkStation) ? lastWorkStation : ActiveJob.PrimaryStation;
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

            Vector3 chosen = headFloor + rightFlat * .92f + lookFlat * .22f;
            if (FirstCar)
            {
                Vector3 localP = FirstCar.Frame.InverseTransformPoint(headFloor);
                float side = localP.x >= 0f ? 1f : -1f;
                float safeX = side * Mathf.Max(Mathf.Abs(localP.x) + .68f, 1.82f);
                float safeZ = Mathf.Clamp(localP.z, -2.35f, 2.15f);
                if (ActiveJob && ActiveJob.AvoidLiftColumnsOnSummon && Mathf.Abs(safeZ) < .78f)
                    safeZ = localP.z < 0f ? -.98f : .98f;
                chosen = FirstCar.Point(new Vector3(Mathf.Clamp(safeX, -3.1f, 3.1f), 0f, safeZ));
                chosen.y = 0f;
            }
            Vector3 toPlayer = headFloor - chosen;
            // Orient the 1.2m long side of the rolling cart parallel to the player so every tabletop slot is within easy arm's reach.
            Vector3 broadside = toPlayer.sqrMagnitude > .01f
                ? Vector3.Cross(Vector3.up, toPlayer.normalized)
                : Vector3.zero;
            Quaternion rot = broadside.sqrMagnitude > .01f
                ? Quaternion.LookRotation(broadside.normalized, Vector3.up)
                : Cart.rotation;

            Cart.SetPositionAndRotation(chosen, rot);
            Physics.SyncTransforms();
            board?.SyncCartDock(headFloor, lookFlat);
            WorkshopAtmosphere.PlayHoodClunk();
            Player.Pulse(Cart, .26f, .045f);
        }

        Transform Anchor(string title, Vector3 world, float yaw)
        {
            var point = WorkshopProps.Node(transform, title, Vector3.zero).transform;
            point.SetPositionAndRotation(world, Quaternion.Euler(0, yaw, 0));
            return point;
        }

        internal void BeginJob(int index, bool guided = false)
        {
            if (!run.CanBegin(index)) return;
            var spec = TicketCatalog.Get(index);
            starting = true;
            board?.EnsureWorkshopSceneActive();
            ClearJob();
            ReplaceFirstCar(index);
            run.Begin(index);
            repairSeconds = 0;
            initialErrors = vehicleAudio ? vehicleAudio.ErrorCount : 0;
            reportErrors = 0;
            installAttempts = 0;
            installMisses = 0;
            LastJob = index;
            Bay.position = bayHome;
            otherFender = false;
            SetPause(false);
            View = Page.Work;
            Objective = spec.Complaint;
            Hint = Evidence = Notice = null;
            failures.Clear();
            ShowingHint = false;

            jobRoot = WorkshopProps.Node(transform, spec.VehicleName + " work order", Vector3.zero);
            ActiveJob = (WorkshopJob)jobRoot.AddComponent(spec.JobType);
            Station = ActiveJob.PrimaryStation;
            lastWorkStation = Station;
            ParkCart(Station);
            ActiveJob.Begin(this, guided);
            ApplyUpgradesToEquipment();
            WorkshopAtmosphere.PlayShutterTransition();
            WorkshopAtmosphere.PlayEngineArrival();
            starting = false;
            Land(Station, firstArrival: index == 0);
        }

        void ReplaceFirstCar(int ticket)
        {
            if (FirstCar)
            {
                FirstCar.gameObject.SetActive(false);
                Destroy(FirstCar.gameObject);
                FirstCar = null;
            }
            if (parkedAshford) parkedAshford.gameObject.SetActive(false);
            legacySedan.gameObject.SetActive(false);
            if (legacyContactRoot) legacyContactRoot.gameObject.SetActive(false);
            vehicleAudio = legacySedan.GetComponent<PartAudio>();

            if (ticket == 0 && parkedAshford)
            {
                parkedAshford.gameObject.SetActive(true);
                FirstCar = parkedAshford;
                parkedAshford = null;
            }
            else
            {
                var instance = Instantiate(FleetVehicleLibrary.Load().firstSedan, firstSedanHome, firstSedanHeading);
                instance.name = TicketCatalog.Get(ticket).VehicleName + " (Bay Instance)";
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
            if (motionHint) motionHint.Stop();
            Inspection?.Close();
            if (Player) Player.ClearSeatImmediate();
            foreach (var hand in FindObjectsOfType<WorkshopHandInteractor>())
                if (hand && hand.hasSelection && hand.interactionManager)
                    hand.interactionManager.CancelInteractorSelection((IXRSelectInteractor)hand);
            Player.ResetTools();
            if (jobRoot) { jobRoot.SetActive(false); Destroy(jobRoot); }
            ActiveJob = null;
            jobRoot = null;
        }

        public void SetInstruction(string objective, string hint, string evidence = null)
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
            run.Verify(run.Ticket, value);
            if (value && !starting && Player && Player.Head)
                WorkshopAtmosphere.CelebrateStep(Player.Head.position + Player.Head.forward * .65f);
            if (!starting) board?.Refresh();
        }

        public void ReportAttempt(string key, string explanation)
        {
            if (string.IsNullOrEmpty(key)) return;
            failures.TryGetValue(key, out int count);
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
            if (ActiveJob && !Paused && !Player.Suspended) repairSeconds += Time.unscaledDeltaTime;
            if (Notice != null && Time.unscaledTime >= noticeUntil)
            {
                Notice = null;
                board.Refresh();
            }
        }

        internal void OnHeadAligned()
        {
            if (board) board.PositionForView(landing, facing, PanelOpen, true);
        }

        public void ShowHint()
        {
            if (Paused || !ActiveJob) return;
            if (View != Page.Work) Open(Page.Work);
            if (ActiveJob.RequestCustomGuidance()) return;
            ShowingHint = true;
            motionHint.Play(ActiveJob);
            board.Refresh();
        }

        internal void ToggleTips() { Tips = !Tips; WorkshopSettings.Tips = Tips; ShowingHint = false; motionHint.Stop(); board.Refresh(); }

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
            if (exitingToMenu) return;
            exitingToMenu = true;
            SetPause(false);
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
            if (View != page) Notice = null;
            bool wasOverlay = PanelOpen;
            View = page;
            if (PanelOpen) motionHint.Stop();
            if (page == Page.Inspect) Inspection.Show(ActiveJob.InspectTarget);
            board.PositionForView(landing, facing, PanelOpen, !wasOverlay || page == Page.Pause);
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
                    if (View == Page.Shop || View == Page.Controls || View == Page.Settings || View == Page.Guide)
                    {
                        Open(Page.Intake);
                        return;
                    }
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
        public void OpenGuide() { if (!ActiveJob || ActiveJob.SupportsGuideVideo) Open(Page.Guide); }
        public void CloseGuide() { if (View == Page.Guide) Back(); }
        public bool IsPanelControl(Transform control) => board && control && board.Owns(control);

        internal bool Available(ServiceStation station)
        {
            if (station == ServiceStation.Desk) return true;
            return ActiveJob && ActiveJob.SupportsStation(station);
        }

        bool TravelBlocked => Player.BusyHands || !Player.ToolsStowed || (ActiveJob && !ActiveJob.CanTravel);

        public void GoTo(ServiceStation station)
        {
            if (Paused || !Available(station)) return;
            string issue = ActiveJob ? ActiveJob.TravelIssue(station) : null;
            if (issue != null) { Back(); Inform(issue); motionHint.Play(ActiveJob); return; }
            if (TravelBlocked)
            {
                Inform("Put the part on its carrier and return your tools before moving.");
                return;
            }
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

        void Land(ServiceStation station, bool firstArrival = false)
        {
            Station = station;
            motionHint.Stop();
            Inspection.Close();
            View = Page.Work;
            ParkCart(station);
            ActiveJob?.OnStationChanged(station);
            PoseFor(station, out landing, out facing);
            if (firstArrival) facing = Quaternion.AngleAxis(-13f, Vector3.up) * facing;
            if (!ActiveJob)
            {
                Player.Travel(landing, facing, () => Open(Page.Receipt));
                Inspection.FrameStation(Station, Bench, Bay);
                return;
            }
            ApplyStationPose();
        }

        void ApplyStationPose()
        {
            Player.Travel(landing, facing);
            board.PositionForView(landing, facing, false, true);
            Inspection.FrameStation(Station, Bench, Bay);
            board.Refresh();
        }

        void ParkCart(ServiceStation station)
        {
            if (ActiveJob && ActiveJob.TryGetCartPose(station, Bay, FirstCar, out var customPos, out var customRot))
            {
                Cart.SetPositionAndRotation(customPos, customRot);
                return;
            }

            Vector3 position;
            Quaternion rotation = Quaternion.identity;
            if (station == ServiceStation.Bench)
            {
                position = new Vector3(-5.03f, 0, run.Job == 2 ? -.32f : -.10f);
            }
            else if (station == ServiceStation.Cabin && FirstCar)
            {
                position = FirstCar.Point(new Vector3(-1.82f, 0f, 1.38f));
                position.y = 0f;
                rotation = Quaternion.LookRotation(FirstCar.Frame.right, Vector3.up);
            }
            else if ((station == ServiceStation.Lift || station == ServiceStation.Wheel) && FirstCar)
            {
                position = FirstCar.Point(new Vector3(2.62f, 0f, -1.05f));
                position.y = 0f;
                rotation = Quaternion.LookRotation(-FirstCar.Frame.right, Vector3.up);
            }
            else if (station == ServiceStation.Hood)
            {
                position = Bay.position + new Vector3(-1.80f, 0, -1.08f);
                rotation = Quaternion.Euler(0, 90, 0);
            }
            else
            {
                position = Bay.position + new Vector3(-1.44f, 0, -2.55f);
            }
            Cart.SetPositionAndRotation(position, rotation);
        }

        void PoseFor(ServiceStation station, out Vector3 p, out Vector3 forward)
        {
            if (ActiveJob && ActiveJob.TryGetStationPose(station, Bay, FirstCar, out p, out forward))
            {
                p.y = 0f;
                forward.y = 0f;
                if (forward.sqrMagnitude > 1e-4f) forward.Normalize();
                else forward = Vector3.forward;
                return;
            }

            p = Bay.position;
            forward = Vector3.left;
            switch (station)
            {
                case ServiceStation.Bench:
                    p = Bench.position + Vector3.right * .64f;
                    break;
                case ServiceStation.Cabin:
                    if (FirstCar)
                    {
                        p = FirstCar.Point(new Vector3(-1.82f, 0f, -.18f));
                        forward = FirstCar.Point(new Vector3(-.35f, 0f, .05f)) - p;
                    }
                    else { p += new Vector3(1.78f, 0, .12f); forward = Vector3.left; }
                    break;
                case ServiceStation.Wheel:
                    if (FirstCar)
                    {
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
                case ServiceStation.Desk:
                    p = new Vector3(-2.85f, 0, -3.7f);
                    forward = Vector3.forward;
                    break;
                case ServiceStation.Hood:
                    if (FirstCar)
                    {
                        float sideX = otherFender ? .85f : -.12f;
                        p = FirstCar.Point(new Vector3(sideX, 0f, 3.75f));
                        forward = -FirstCar.Frame.forward;
                    }
                    else
                    {
                        p = Bay.position + Vector3.back * 2.4f;
                        forward = Vector3.forward;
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
            PoseFor(Station, out var floor, out _);
            var local = Cart.InverseTransformPoint(floor);
            bool longSide = Mathf.Abs(local.x) / .36f > Mathf.Abs(local.z) / .60f;
            if (Station == ServiceStation.Hood || Station == ServiceStation.Bench) longSide = false;
            var outward = longSide ? Vector3.right * (local.x < 0 ? -1 : 1) : Vector3.forward * (local.z < 0 ? -1 : 1);
            var edge = new Vector3(Mathf.Clamp(local.x, -.36f, .36f), 0, Mathf.Clamp(local.z, -.60f, .60f));
            if (longSide) edge.x = outward.x * .36f;
            else { edge.z = outward.z * .60f; edge.x = Mathf.Clamp(edge.x, -.16f, .16f); }
            landing = Cart.TransformPoint(edge + outward * .25f);
            facing = -Cart.TransformDirection(outward);
            ApplyStationPose();
        }

        internal void ReplayReceipt()
        {
            if (!Paused && !ActiveJob && View == Page.Receipt && run.CanBegin(LastJob))
                BeginJob(LastJob, LastJob == 0);
        }

        internal void HandOver()
        {
            if (Paused || !ActiveJob) return;
            if (TravelBlocked)
            {
                Inform(WorkshopLocale.Tr("Return tools to your belt and put held parts down before handover.",
                    "交车前请先将工具挂回腰带，并放下手中持握的零件。"));
                return;
            }

            if (ActiveJob.SupportsFlexibleHandover)
            {
                if (!ActiveJob.CanHandOverSafely(out string safetyBlock))
                {
                    Inform(safetyBlock);
                    return;
                }
                ShiftGrade grade = ActiveJob.EvaluateHandoverGrade(out int wastedCost, out string _);
                if (!run.DeliverWithGrade(run.Ticket, grade)) return;

                int errors = Mathf.Max(0, (vehicleAudio ? vehicleAudio.ErrorCount : 0) - initialErrors) + reportErrors;
                int payout = run.RecordGradedPayout(LastJob, grade, errors, run.LastDeliveryWasFirst, wastedCost);
                int goalBonus = run.ClaimGoalBonuses();
                int fitMetric = installAttempts == 0 ? 0 : (installMisses == 0 ? 1 : 2);
                string paySign = payout >= 0 ? $"+${payout}" : $"-${Mathf.Abs(payout)}";

                string BuildGradedReceipt(bool zh) => WorkshopLocale.WithLanguage(zh, () =>
                {
                    ActiveJob.EvaluateHandoverGrade(out _, out string detailedReport);
                    string gradeLine = grade == ShiftGrade.S
                        ? WorkshopLocale.Tr("RANK S · MASTER MECHANIC (★★★)", "S 级 · 王牌技师 (★★★)")
                        : grade == ShiftGrade.A
                            ? WorkshopLocale.Tr("RANK A · STANDARD PASS (★★☆)", "A 级 · 合格交车 (★★☆)")
                            : WorkshopLocale.Tr("RANK C · INCOMPLETE REPAIR (★☆☆)", "C 级 · 漏修待返工 (★☆☆)");
                    string hiddenTag = run.LastHiddenBonus > 0
                        ? WorkshopLocale.Tr($"  Hidden +${run.LastHiddenBonus}", $"  隐患奖 +${run.LastHiddenBonus}")
                        : "";
                    string wasteTag = run.LastWastePenalty > 0
                        ? WorkshopLocale.Tr($"  Unused -${run.LastWastePenalty}", $"  损耗 -${run.LastWastePenalty}")
                        : "";
                    string goalTag = goalBonus > 0
                        ? WorkshopLocale.Tr($"  Goal +${goalBonus}", $"  目标奖 +${goalBonus}")
                        : "";
                    return gradeLine + "\n" + detailedReport + "\n" +
                        ShiftRun.FormatResultSummary(repairSeconds, errors, fitMetric) + "\n" +
                        WorkshopLocale.Tr(
                            $"Net {paySign}{hiddenTag}{wasteTag}{goalTag}  ·  Balance ${run.Balance}",
                            $"本单实结 {paySign}{hiddenTag}{wasteTag}{goalTag}  ·  当前余额 ${run.Balance}");
                });

                receiptsEn[LastJob] = BuildGradedReceipt(false);
                receiptsZh[LastJob] = BuildGradedReceipt(true);
                Receipts[LastJob] = GetReceipt(LastJob);

                if (grade >= ShiftGrade.A)
                {
                    WorkshopAtmosphere.CelebrateHandover(Player.Head.position + Player.Head.forward * .75f);
                    WorkshopAtmosphere.PlayEngineStartHealthy();
                }
                else
                {
                    WorkshopAtmosphere.PlayRatchetClick();
                }
                decor?.RefreshProgress();
                SelectedTicket = grade == ShiftGrade.C ? LastJob : run.NextRecommendedJob;
                ClearJob();
                deskReturnPage = Page.Receipt;
                Land(ServiceStation.Desk);
                return;
            }

            if (!run.Verified) { Inform("Run the installed part's final check first."); return; }
            if (!run.Deliver(run.Ticket)) return;
            int legacyErrors = Mathf.Max(0, (vehicleAudio ? vehicleAudio.ErrorCount : 0) - initialErrors) + reportErrors;
            int legacyPayout = run.RecordPayout(LastJob, legacyErrors, run.LastDeliveryWasFirst);
            int legacyGoalBonus = run.ClaimGoalBonuses();
            int fitSummaryMetric = installAttempts == 0 ? 0 : (installMisses == 0 ? 1 : 2);
            string BuildLegacyReceipt(bool zh) => WorkshopLocale.WithLanguage(zh, () =>
            {
                string outcome = ActiveJob.GetHandoverSummary(Evidence);
                string tag = run.LastDeliveryWasFirst ? "" : WorkshopLocale.Tr(" (Replay)", " (重修练习)");
                string bonusTag = legacyGoalBonus > 0 ? WorkshopLocale.Tr($"  Goal +${legacyGoalBonus}", $"  目标奖励 +${legacyGoalBonus}") : "";
                return outcome + "\n" + ShiftRun.FormatResultSummary(repairSeconds, legacyErrors, fitSummaryMetric) +
                    WorkshopLocale.Tr(
                        $"\nInvoice +${legacyPayout}{tag}{bonusTag}    Balance ${run.Balance}    Rating {run.LastStars}/3",
                        $"\n实结 +${legacyPayout}{tag}{bonusTag}    余额 ${run.Balance}    评分 {run.LastStars}/3");
            });
            receiptsEn[LastJob] = BuildLegacyReceipt(false);
            receiptsZh[LastJob] = BuildLegacyReceipt(true);
            Receipts[LastJob] = GetReceipt(LastJob);
            WorkshopAtmosphere.CelebrateHandover(Player.Head.position + Player.Head.forward * .75f);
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
            Array.Clear(Receipts, 0, Receipts.Length);
            Array.Clear(receiptsEn, 0, receiptsEn.Length);
            Array.Clear(receiptsZh, 0, receiptsZh.Length);
            Tips = true;
            SelectedTicket = 0;
            ClearJob();
            ApplyUpgradesToEquipment();
            decor?.RefreshProgress();
            OpenDeskComputer(Page.Intake, true);
        }
    }
}
