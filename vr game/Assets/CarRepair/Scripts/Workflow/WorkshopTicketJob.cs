using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// V2 unified base class for all vehicle repair tickets (Car #1, Car #2, Car #3):
    /// - Owns WorkshopCartController (zero leaked cart slots on ticket exit),
    /// - Owns FastenerHost (smart auto-direction & trigger-assist ratchet sampling),
    /// - Owns AshfordBodyAccess (4 doors, anytime hood + prop rod, rear trunk, ray seats & stick-back exit),
    /// - Automatically aggregates CanTravel across seated state, lift motion, and all registered WorkshopGrabs,
    /// - Drives UnifiedRepairGuidance (diegetic on-demand target callout that yields when hands approach).
    /// </summary>
    public abstract class WorkshopTicketJob : WorkshopJob
    {
        protected WorkshopShift shift;
        protected AshfordServiceCar car;
        protected AshfordBodyAccess bodyAccess;
        protected WorkshopCartController cartRepo;
        protected FastenerHost fasteners;
        protected DiagnosticTabletController diagTablet;
        protected BayPartsKiosk partsKiosk;

        readonly List<WorkshopGrab> trackedGrabs = new List<WorkshopGrab>();
        readonly List<IDetachableUnit> detachableUnits = new List<IDetachableUnit>();
        readonly List<GameObject> parkedFlatLift = new List<GameObject>();
        readonly HashSet<string> discoveredFaults = new HashSet<string>();

        // Unified diegetic hint callout + anti-C-grade unresolved complaint beacon
        Transform actionSign, missedSign;
        TextMeshPro actionText, missedText;

        public AshfordServiceCar Car => car;
        public AshfordBodyAccess BodyAccess => bodyAccess;
        public DiagnosticTabletController DiagnosticTablet => diagTablet;
        public BayPartsKiosk PartsKiosk => partsKiosk;
        public bool IsSeated => bodyAccess && bodyAccess.IsSeated;
        public int DiscoveredFaultCount => discoveredFaults.Count;
        protected virtual bool AdditionalTravelBlock => false;

        public override bool SupportsFlexibleHandover => true;
        public override bool ShowBenchInspection => false;
        public override bool CanTravel =>
            !IsSeated &&
            !(bodyAccess && bodyAccess.MovingHood) &&
            !AdditionalTravelBlock &&
            !AnyTrackedGrabHeld();

        protected void InitializeTicketBase(WorkshopShift owner, int trimVariant, bool enableHood,
            bool enableCabinSeats = false, bool enableBoot = false, bool enableRearDoors = false,
            bool parkFlatBayLift = true, Action onSeatChanged = null)
        {
            shift = owner;
            car = owner.FirstCar;
            car.ApplyTrimVariant(trimVariant);
            cartRepo = new WorkshopCartController(owner);
            fasteners = new FastenerHost(owner, car.GetComponent<PartAudio>());

            if (parkFlatBayLift)
                HydraulicLiftController.ParkFlatBayLift(owner, parkedFlatLift, HideLegacyLiftMasts);

            bodyAccess = gameObject.AddComponent<AshfordBodyAccess>();
            bodyAccess.Build(car, owner, enableHood: enableHood, enableCabinSeats: enableCabinSeats,
                enableBoot: enableBoot, seatChangedCallback: onSeatChanged, enableRearDoors: enableRearDoors);
        }

        protected void SetupNonLinearTerminals(Vector3 kioskCarLocalPos, Vector3 kioskLookCarLocalPos,
            Func<string> tabletOverviewProvider, Action onTerminalStateChanged)
        {
            diagTablet = new DiagnosticTabletController(shift, cartRepo,
                (r, sz, rel) => MakeGrabbable(r, sz, rayDistance: 2.25f, onReleased: rel),
                tabletOverviewProvider);
            partsKiosk = new BayPartsKiosk(shift, cartRepo,
                car.Point(kioskCarLocalPos), car.Point(kioskLookCarLocalPos), onTerminalStateChanged);
        }

        protected bool MarkFaultDiscovered(string faultId)
        {
            if (string.IsNullOrEmpty(faultId) || !discoveredFaults.Add(faultId)) return false;
            diagTablet?.RefreshScreenText();
            return true;
        }

        public bool IsFaultDiscovered(string faultId) => !string.IsNullOrEmpty(faultId) && discoveredFaults.Contains(faultId);

        protected WorkshopGrab TrackGrab(WorkshopGrab grab)
        {
            if (grab && !trackedGrabs.Contains(grab))
                trackedGrabs.Add(grab);
            return grab;
        }

        protected T TrackUnit<T>(T unit) where T : IDetachableUnit
        {
            if (unit != null && !detachableUnits.Contains(unit))
                detachableUnits.Add(unit);
            if (unit is RemovableCoverUnit cov) TrackGrab(cov.Grab);
            else if (unit is ReplaceablePartUnit rep) { TrackGrab(rep.OldGrab); TrackGrab(rep.NewGrab); }
            return unit;
        }

        protected WorkshopGrab MakeGrabbable(Transform visualRoot, Vector3 triggerSize, Vector3 triggerCenter = default,
            float rayDistance = 1.95f, Action<WorkshopGrab> onReleased = null)
        {
            visualRoot.gameObject.SetActive(false);
            var col = visualRoot.gameObject.GetComponent<BoxCollider>();
            if (!col) col = visualRoot.gameObject.AddComponent<BoxCollider>();
            col.center = triggerCenter;
            col.size = triggerSize;
            col.isTrigger = true;
            var grab = Grab(visualRoot.gameObject, onReleased);
            grab.AllowRayGrab = rayDistance > 0f;
            grab.MaxRayGrabDistance = Mathf.Max(.5f, rayDistance);
            grab.colliders.Clear();
            grab.colliders.Add(col);
            visualRoot.gameObject.SetActive(true);
            cartRepo?.RegisterOwned(visualRoot.gameObject);
            return TrackGrab(grab);
        }

        bool AnyTrackedGrabHeld()
        {
            for (int i = 0; i < trackedGrabs.Count; i++)
                if (trackedGrabs[i] && trackedGrabs[i].Held) return true;
            return false;
        }

        protected abstract string DescribeHintTarget(Transform target);
        protected virtual void OnTicketUpdate(float dt) { }
        protected virtual (Transform anchor, string warningText) GetUnresolvedComplaintBeacon() => (null, null);

        protected virtual void Update()
        {
            if (!shift || shift.ActiveJob != this || shift.Paused) return;
            fasteners?.Tick();
            for (int i = 0; i < detachableUnits.Count; i++)
                detachableUnits[i].Tick();
            if (!shift.PanelOpen) diagTablet?.Tick(Time.deltaTime);
            OnTicketUpdate(Time.deltaTime);
        }

        protected virtual void LateUpdate()
        {
            UpdateUnifiedGuidanceSign();
            UpdateUnresolvedComplaintBeacon();
        }

        void UpdateUnresolvedComplaintBeacon()
        {
            var head = shift && !shift.Paused && shift.Player ? shift.Player.Head : null;
            var (anchor, warn) = head ? GetUnresolvedComplaintBeacon() : (null, null);
            if (!anchor || string.IsNullOrEmpty(warn) || shift.ShowingHint)
            {
                if (missedSign && missedSign.gameObject.activeSelf) missedSign.gameObject.SetActive(false);
                return;
            }
            bool handNear = (shift.Player.LeftHand && Vector3.Distance(shift.Player.LeftHand.position, anchor.position) < .16f) ||
                (shift.Player.RightHand && Vector3.Distance(shift.Player.RightHand.position, anchor.position) < .16f);
            if (handNear)
            {
                if (missedSign && missedSign.gameObject.activeSelf) missedSign.gameObject.SetActive(false);
                return;
            }
            if (!missedSign)
            {
                missedSign = cartRepo.Own(transform, "Unresolved complaint guardrail", Vector3.zero);
                var plate = Box(missedSign, "Warn plate", Vector3.zero, new Vector3(.345f, .042f, .003f), new Color32(42, 24, 12, 248));
                plate.layer = 2;
                plate.GetComponent<Collider>().enabled = false;
                plate.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var border = Box(missedSign, "Warn top bar", new Vector3(0f, .020f, -.001f), new Vector3(.345f, .004f, .003f), WorkshopMenuStyle.Amber);
                border.layer = 2;
                border.GetComponent<Collider>().enabled = false;
                border.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                missedText = Label(missedSign, "", new Vector3(0f, -.001f, -.0025f), .0165f);
                missedText.fontStyle = FontStyles.Bold;
                missedText.color = new Color32(255, 206, 102, 255);
                WorkshopLocale.Apply(missedText);
            }
            if (!missedSign.gameObject.activeSelf) missedSign.gameObject.SetActive(true);
            float bob = .008f * Mathf.Sin(Time.unscaledTime * 3.8f);
            Vector3 pos = anchor.position;
            pos.y = Mathf.Max(pos.y + .28f, 1.18f) + bob; // Always floats cleanly above closed hood/roofline (zero sheetmetal clip!)
            missedSign.position = pos;
            Vector3 toHead = missedSign.position - head.position;
            if (toHead.sqrMagnitude > .0001f)
                missedSign.rotation = Quaternion.LookRotation(toHead.normalized, Vector3.up);
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont
                ? WorkshopLocale.ChineseFont
                : TMP_Settings.defaultFontAsset;
            if (font && missedText.font != font) missedText.font = font;
            if (missedText.text != warn) missedText.text = warn;
        }

        void UpdateUnifiedGuidanceSign()
        {
            var target = shift && !shift.Paused && !shift.PanelOpen && shift.ShowingHint ? HintAnchor : null;
            var head = shift && shift.Player ? shift.Player.Head : null;
            if (!target || !head)
            {
                if (actionSign) actionSign.gameObject.SetActive(false);
                return;
            }
            bool handNear = (shift.Player.LeftHand && Vector3.Distance(shift.Player.LeftHand.position, target.position) < .11f) ||
                (shift.Player.RightHand && Vector3.Distance(shift.Player.RightHand.position, target.position) < .11f);
            if (handNear)
            {
                if (actionSign) actionSign.gameObject.SetActive(false);
                return;
            }
            if (!actionSign)
            {
                actionSign = cartRepo.Own(transform, "Unified step callout", Vector3.zero);
                var plate = Box(actionSign, "Callout plate", Vector3.zero, new Vector3(.188f, .034f, .003f), WorkshopMenuStyle.Inset);
                plate.layer = 2;
                plate.GetComponent<Collider>().enabled = false;
                plate.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var accent = Box(actionSign, "Callout bar", new Vector3(0f, .016f, -.001f), new Vector3(.188f, .003f, .003f), WorkshopMenuStyle.TealAccent);
                accent.layer = 2;
                accent.GetComponent<Collider>().enabled = false;
                accent.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var marker = Box(actionSign, "Target diamond", new Vector3(0f, -.020f, 0f), new Vector3(.009f, .009f, .003f), WorkshopMenuStyle.Amber);
                marker.layer = 2;
                marker.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                marker.GetComponent<Collider>().enabled = false;
                marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                actionText = Label(actionSign, "", new Vector3(0f, -.001f, -.0025f), .017f);
                actionText.fontStyle = FontStyles.Bold;
                actionText.color = WorkshopMenuStyle.Paper;
                WorkshopLocale.Apply(actionText);
            }
            actionSign.gameObject.SetActive(true);
            var forward = target.position - head.position;
            if (forward.sqrMagnitude < .0001f) return;
            actionSign.position = target.position + Vector3.up * .112f - forward.normalized * .012f;
            actionSign.rotation = Quaternion.LookRotation(actionSign.position - head.position, Vector3.up);

            string desc = DescribeHintTarget(target);
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont
                ? WorkshopLocale.ChineseFont
                : TMP_Settings.defaultFontAsset;
            if (font && actionText.font != font) actionText.font = font;
            string disp = WorkshopMenuText.Display(desc ?? "");
            if (actionText.text != disp) actionText.text = disp;
        }

        protected virtual void OnDisable()
        {
            fasteners?.Disengage();
            diagTablet?.Dispose();
            partsKiosk?.Dispose();
            cartRepo?.Dispose();
            HydraulicLiftController.RestoreFlatBayLift(parkedFlatLift, RestoreLegacyLiftMasts);
        }
    }
}
