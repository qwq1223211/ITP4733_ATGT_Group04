using System;
using UnityEngine;

namespace CarRepair
{
    public interface IDetachableUnit
    {
        void Tick();
        bool AnyHeld { get; }
    }

    /// <summary>
    /// Declarative unit for a removable & refittable cover, inspection assembly (e.g. Radiator), or dual-seat part (e.g. Wheel).
    /// Zero snap-back on release, automatic LockedPrompt generation, and translucent FitGhost alignment feedback.
    /// </summary>
    public sealed class RemovableCoverUnit : IDetachableUnit
    {
        readonly WorkshopShift shift;
        public readonly WorkshopGrab Grab;
        public readonly Transform PrimarySeat;
        public readonly Transform SecondarySeat;
        public readonly Transform CartSlot;
        readonly PartFitGhost primaryGhost;
        readonly PartFitGhost secondaryGhost;
        readonly BoxCollider grabBox;
        readonly Vector3 fullBoxSize;
        readonly bool origAllowRay;
        float autoSnapTimer;
        Transform autoSnapTarget;
        bool previewPulseSent, wasHeld, heldStartedAtPrimary;

        public float PrimarySnapRadius { get; set; } = .38f;
        public float SecondarySnapRadius { get; set; } = .52f;
        public float ExtractRadius { get; set; } = .12f;
        public Quaternion CartLocalRot { get; set; } = Quaternion.identity;

        public bool AtPrimarySeat { get; private set; } = true;
        public bool AtSecondarySeat { get; private set; }
        public bool EverRemoved { get; private set; }
        public bool AnyHeld => Grab && Grab.Held;

        public Func<bool> CanRemoveFromPrimary { get; set; }
        public Func<bool> CanRefitToPrimary { get; set; }
        public Func<bool> CanPlaceOnSecondary { get; set; }
        public Func<string> LockedPromptProvider { get; set; }
        public Action RemovedFromPrimary { get; set; }
        public Action RefittedToPrimary { get; set; }
        public Action PlacedOnSecondary { get; set; }

        public RemovableCoverUnit(WorkshopShift owner, WorkshopGrab grab, Transform primarySeat,
            Transform cartSlot = null, Transform secondarySeat = null, Transform ghostVisualTemplate = null, float ghostScale = 1f)
        {
            shift = owner;
            Grab = grab;
            PrimarySeat = primarySeat;
            CartSlot = cartSlot;
            SecondarySeat = secondarySeat;

            var tmpl = ghostVisualTemplate ? ghostVisualTemplate : grab.transform;
            if (primarySeat) primaryGhost = new PartFitGhost(primarySeat, tmpl, ghostScale);
            if (secondarySeat) secondaryGhost = new PartFitGhost(secondarySeat, tmpl, ghostScale);

            grabBox = grab ? grab.GetComponent<BoxCollider>() : null;
            fullBoxSize = grabBox ? grabBox.size : Vector3.zero;
            origAllowRay = grab && grab.AllowRayGrab;

            grab.CanGrab = EvaluateCanGrab;
            grab.Released = OnGrabReleased;
            grab.selectEntered.AddListener(_ => heldStartedAtPrimary = AtPrimarySeat);
            if (cartSlot)
                grab.ReturnHome = g => { if (cartSlot) g.Dock(cartSlot, Vector3.zero, CartLocalRot); };
            else if (primarySeat || secondarySeat)
                grab.ReturnHome = g =>
                {
                    if (AtPrimarySeat && primarySeat) g.Dock(primarySeat, Vector3.zero, Quaternion.identity);
                    else if (secondarySeat && (CanPlaceOnSecondary == null || CanPlaceOnSecondary()))
                    {
                        AtPrimarySeat = false;
                        AtSecondarySeat = true;
                        g.Dock(secondarySeat, Vector3.zero, Quaternion.identity);
                        PlacedOnSecondary?.Invoke();
                    }
                    else if (primarySeat && (CanRefitToPrimary == null || CanRefitToPrimary()))
                    {
                        AtPrimarySeat = true;
                        AtSecondarySeat = false;
                        g.Dock(primarySeat, Vector3.zero, Quaternion.identity);
                        RefittedToPrimary?.Invoke();
                    }
                    else if (secondarySeat)
                    {
                        AtPrimarySeat = false;
                        AtSecondarySeat = true;
                        g.Dock(secondarySeat, Vector3.zero, Quaternion.identity);
                    }
                    else if (primarySeat)
                    {
                        g.Dock(primarySeat, Vector3.zero, Quaternion.identity);
                    }
                };

            DockToPrimaryImmediate();
        }

        bool EvaluateCanGrab()
        {
            if (!shift || shift.Paused || shift.PanelOpen || shift.Player.Suspended) return false;
            if (AtPrimarySeat && CanRemoveFromPrimary != null && !CanRemoveFromPrimary()) return false;
            return true;
        }

        public void DockToPrimaryImmediate()
        {
            AtPrimarySeat = true;
            AtSecondarySeat = false;
            if (PrimarySeat && Grab)
                Grab.Dock(PrimarySeat, Vector3.zero, Quaternion.identity);
        }

        public void DockToSecondaryImmediate()
        {
            if (!SecondarySeat || !Grab) return;
            AtPrimarySeat = false;
            AtSecondarySeat = true;
            EverRemoved = true;
            Grab.Dock(SecondarySeat, Vector3.zero, Quaternion.identity);
        }

        public void DockToCartOrPositionImmediate(Vector3? worldOverride = null)
        {
            AtPrimarySeat = false;
            AtSecondarySeat = false;
            EverRemoved = true;
            if (worldOverride.HasValue && Grab)
            {
                Grab.transform.position = worldOverride.Value;
                PartPlacementHelper.ReleaseExtractedPart(shift, Grab, CartSlot, CartLocalRot, allowScrapBin: false);
            }
            else if (CartSlot && Grab)
            {
                Grab.Dock(CartSlot, Vector3.zero, CartLocalRot);
            }
        }

        void OnGrabReleased(WorkshopGrab g)
        {
            bool removingFromVehicle = AtPrimarySeat || heldStartedAtPrimary;
            heldStartedAtPrimary = false;
            wasHeld = false;

            if (AtPrimarySeat)
            {
                AtPrimarySeat = false;
                EverRemoved = true;
                RemovedFromPrimary?.Invoke();
            }

            if (AtSecondarySeat)
            {
                if (SecondarySeat && Vector3.Distance(g.transform.position, SecondarySeat.position) < ExtractRadius)
                {
                    g.Dock(SecondarySeat, Vector3.zero, Quaternion.identity);
                    return;
                }
                AtSecondarySeat = false;
            }

            // 1) Try secondary inspection/cradle seat first if eligible (using visual center + generous radius)
            float secSnap = Mathf.Max(SecondarySnapRadius, .48f);
            if (SecondarySeat && (CanPlaceOnSecondary == null || CanPlaceOnSecondary()) &&
                PartPlacementHelper.PartDistanceTo(g, SecondarySeat.position) <= secSnap)
            {
                CompletePlaceOnSecondary(g);
                return;
            }

            // 2) Try refitting onto primary vehicle seat ONLY when bringing the part BACK from cart/cradle (never snap right back while removing!)
            float priSnap = Mathf.Max(PrimarySnapRadius, .36f);
            if (!removingFromVehicle && PrimarySeat && (CanRefitToPrimary == null || CanRefitToPrimary()) &&
                PartPlacementHelper.PartDistanceTo(g, PrimarySeat.position) <= priSnap)
            {
                CompleteRefitToPrimary(g);
                return;
            }

            // 3) Zero-crouch auto-rest: if cartSlot exists, settle onto cart; if dual-seat (Radiator/Wheel/Trunk), settle cleanly onto secondary/primary!
            if (CartSlot)
            {
                PartPlacementHelper.ReleaseExtractedPart(shift, g, CartSlot, CartLocalRot, allowScrapBin: false);
            }
            else if (SecondarySeat && (CanPlaceOnSecondary == null || CanPlaceOnSecondary()))
            {
                CompletePlaceOnSecondary(g);
            }
            else if (PrimarySeat && (CanRefitToPrimary == null || CanRefitToPrimary()))
            {
                CompleteRefitToPrimary(g);
            }
            else if (SecondarySeat)
            {
                AtPrimarySeat = false;
                AtSecondarySeat = true;
                g.Dock(SecondarySeat, Vector3.zero, Quaternion.identity);
            }
            else
            {
                PartPlacementHelper.ReleaseExtractedPart(shift, g, CartSlot, CartLocalRot, allowScrapBin: false);
            }
        }

        void CompletePlaceOnSecondary(WorkshopGrab g)
        {
            AtPrimarySeat = false;
            AtSecondarySeat = true;
            EverRemoved = true;
            autoSnapTimer = 0f;
            autoSnapTarget = null;
            g.AutoReleaseAndDock(SecondarySeat, Quaternion.identity);
            if (shift && shift.Player) shift.Player.Pulse(SecondarySeat, .32f, .05f);
            WorkshopAtmosphere.PlayHoodClunk();
            PlacedOnSecondary?.Invoke();
        }

        void CompleteRefitToPrimary(WorkshopGrab g)
        {
            shift?.RecordInstallAttempt();
            AtPrimarySeat = true;
            AtSecondarySeat = false;
            autoSnapTimer = 0f;
            autoSnapTarget = null;
            g.AutoReleaseAndDock(PrimarySeat, Quaternion.identity);
            if (shift && shift.Player) shift.Player.Pulse(PrimarySeat, .32f, .05f);
            WorkshopAtmosphere.PlayHoodClunk();
            RefittedToPrimary?.Invoke();
        }

        void CompletePlaceOnCart(WorkshopGrab g)
        {
            AtPrimarySeat = false;
            AtSecondarySeat = false;
            EverRemoved = true;
            autoSnapTimer = 0f;
            autoSnapTarget = null;
            g.AutoReleaseAndDock(CartSlot, CartLocalRot);
            if (shift && shift.Player) shift.Player.Pulse(CartSlot, .24f, .04f);
            WorkshopAtmosphere.PlayUiClick();
        }

        public void Tick()
        {
            if (!Grab) return;
            Grab.LockedPrompt = LockedPromptProvider != null ? LockedPromptProvider() : null;
            bool held = Grab.Held;
            wasHeld = held;

            // Never let a locked bulky part (Radiator 64cm, Wheel 62cm, HeatShield) swallow adjacent valve/bolt rays!
            if (grabBox)
            {
                bool lockedOnVehicle = !held && AtPrimarySeat && CanRemoveFromPrimary != null && !CanRemoveFromPrimary();
                Vector3 targetSize = lockedOnVehicle
                    ? Vector3.Min(fullBoxSize * .28f, new Vector3(.12f, .09f, .08f))
                    : fullBoxSize;
                if ((grabBox.size - targetSize).sqrMagnitude > 1e-6f) grabBox.size = targetSize;
                bool wantRay = !lockedOnVehicle && origAllowRay;
                if (Grab.AllowRayGrab != wantRay) Grab.AllowRayGrab = wantRay;
            }
            if (held && AtPrimarySeat && PrimarySeat && PartPlacementHelper.PartDistanceTo(Grab, PrimarySeat.position) > ExtractRadius * 1.15f)
            {
                AtPrimarySeat = false;
                EverRemoved = true;
                RemovedFromPrimary?.Invoke();
            }
            if (held && AtSecondarySeat && SecondarySeat && PartPlacementHelper.PartDistanceTo(Grab, SecondarySeat.position) > ExtractRadius * 1.15f)
            {
                AtSecondarySeat = false;
            }

            float secSnap = Mathf.Max(SecondarySnapRadius, .48f);
            float priSnap = Mathf.Max(PrimarySnapRadius, .36f);
            Vector3 visualPos = held ? PartPlacementHelper.GetVisualCenter(Grab) : Grab.transform.position;
            bool showSecondary = held && SecondarySeat && !AtSecondarySeat && (CanPlaceOnSecondary == null || CanPlaceOnSecondary());
            bool showPrimary = held && !heldStartedAtPrimary && PrimarySeat && !AtPrimarySeat && (CanRefitToPrimary == null || CanRefitToPrimary());
            // Allow cart rest slot even when primary refit is also legal (e.g., Car #1 heat shield & Car #2 glovebox cover):
            // whichever target is closer to the held part naturally wins magnetic preview & 0.35s auto-snap!
            bool showCart = held && CartSlot && !AtPrimarySeat && !AtSecondarySeat && !showSecondary;

            secondaryGhost?.Refresh(showSecondary, visualPos, secSnap);
            primaryGhost?.Refresh(showPrimary && !showSecondary, visualPos, priSnap);
            WorkshopCartController.SetSlotGuideActive(CartSlot, showCart, visualPos);

            if (!held)
            {
                autoSnapTimer = 0f;
                autoSnapTarget = null;
                previewPulseSent = false;
                Grab.ClearMagneticPreview();
                return;
            }

            // Gentle magnetic preview + crisp 0.35s adaptive-core auto-snap (scales with bulky wheels/radiators; release stays instant).
            Transform candidate = null;
            Quaternion candRot = Quaternion.identity;
            float candDist = float.MaxValue, previewRange = .34f, coreRange = .16f;
            int candKind = 0; // 1=secondary, 2=primary, 3=cart

            if (showSecondary)
            {
                float d = PartPlacementHelper.PartDistanceTo(Grab, SecondarySeat.position);
                if (d < secSnap) { candidate = SecondarySeat; candRot = Quaternion.identity; candDist = d; previewRange = secSnap; coreRange = Mathf.Max(.18f, secSnap * .54f); candKind = 1; }
            }
            if (showPrimary)
            {
                float d = PartPlacementHelper.PartDistanceTo(Grab, PrimarySeat.position);
                if (d < priSnap && d < candDist) { candidate = PrimarySeat; candRot = Quaternion.identity; candDist = d; previewRange = priSnap; coreRange = Mathf.Max(.16f, priSnap * .62f); candKind = 2; }
            }
            if (showCart)
            {
                float d = PartPlacementHelper.PartDistanceTo(Grab, CartSlot.position);
                if (d < .38f && d < candDist) { candidate = CartSlot; candRot = CartLocalRot; candDist = d; previewRange = .38f; coreRange = .16f; candKind = 3; }
            }

            if (candidate && Grab.HeldElapsed >= .40f)
            {
                float strength = Mathf.Clamp01(1f - candDist / Mathf.Max(.05f, previewRange));
                Grab.SetMagneticPreview(candidate, candRot, Mathf.Lerp(.20f, .60f, strength));
                if (!previewPulseSent)
                {
                    previewPulseSent = true;
                    if (shift && shift.Player) shift.Player.Pulse(candidate, .14f, .025f);
                }
                if (candDist <= coreRange)
                {
                    if (autoSnapTarget != candidate) { autoSnapTarget = candidate; autoSnapTimer = 0f; }
                    autoSnapTimer += Time.unscaledDeltaTime;
                    if (autoSnapTimer >= .35f)
                    {
                        if (candKind == 1) CompletePlaceOnSecondary(Grab);
                        else if (candKind == 2) CompleteRefitToPrimary(Grab);
                        else if (candKind == 3) CompletePlaceOnCart(Grab);
                    }
                }
                else autoSnapTimer = 0f;
            }
            else
            {
                autoSnapTimer = 0f;
                autoSnapTarget = null;
                previewPulseSent = false;
                Grab.ClearMagneticPreview();
            }
        }
    }

    /// <summary>
    /// Declarative unit for an old-for-new replaceable component:
    /// Old part sits on TargetSeat until unlocked & extracted -> settles on Cart UsedSlot, ScrapBin, or floor;
    /// New part waits on Cart NewSlot -> illuminates green FitGhost when held -> snaps cleanly onto TargetSeat!
    /// </summary>
    public sealed class ReplaceablePartUnit : IDetachableUnit
    {
        readonly WorkshopShift shift;
        public readonly WorkshopGrab OldGrab;
        public readonly WorkshopGrab NewGrab;
        public readonly Transform TargetSeat;
        public readonly Transform NewCartSlot;
        public readonly Transform UsedCartSlot;
        readonly PartFitGhost fitGhost;
        readonly BoxCollider oldGrabBox;
        readonly Vector3 oldFullBoxSize;
        readonly bool oldOrigAllowRay;
        float newAutoSnapTimer, oldAutoSnapTimer;
        bool newPreviewPulse, oldPreviewPulse;

        Quaternion newCartRot = Quaternion.identity;
        public float SnapRadius { get; set; } = .34f;
        public float ExtractRadius { get; set; } = .12f;
        public Quaternion NewCartRot
        {
            get => newCartRot;
            set
            {
                newCartRot = value;
                if (!NewInstalled && NewGrab && NewCartSlot && NewGrab.transform.parent == NewCartSlot)
                    NewGrab.transform.localRotation = value;
            }
        }
        public Quaternion UsedCartRot { get; set; } = Quaternion.identity;
        public bool AllowRemountingNewBeforeLock { get; set; } = true;

        public bool OldExtracted { get; private set; }
        public bool NewInstalled { get; private set; }
        public bool StockDispensed { get; private set; } = true;
        public bool CanReturnStock => StockDispensed && !NewInstalled && !(NewGrab && NewGrab.Held);
        public bool AnyHeld => (OldGrab && OldGrab.Held) || (NewGrab && NewGrab.Held);

        public Func<bool> CanExtractOld { get; set; }
        public Func<string> OldLockedReason { get; set; }
        public Func<bool> CanInstallNew { get; set; }
        public Func<string> NewLockedReason { get; set; }
        public Func<bool> CanRemoveInstalledNew { get; set; }
        public Action OldPartRemoved { get; set; }
        public Action NewPartInstalled { get; set; }
        public Action NewPartUnseated { get; set; }
        public Action InstallBlocked { get; set; }

        public ReplaceablePartUnit(WorkshopShift owner, Transform targetSeat, WorkshopGrab oldGrab, WorkshopGrab newGrab,
            Transform newCartSlot, Transform usedCartSlot, float snapRadius = .24f, float ghostScale = 1f)
        {
            shift = owner;
            TargetSeat = targetSeat;
            OldGrab = oldGrab;
            NewGrab = newGrab;
            NewCartSlot = newCartSlot;
            UsedCartSlot = usedCartSlot;
            SnapRadius = snapRadius;

            if (targetSeat && newGrab)
                fitGhost = new PartFitGhost(targetSeat, newGrab.transform, ghostScale);

            if (oldGrab)
            {
                oldGrabBox = oldGrab.GetComponent<BoxCollider>();
                oldFullBoxSize = oldGrabBox ? oldGrabBox.size : Vector3.zero;
                oldOrigAllowRay = oldGrab.AllowRayGrab;
                OldExtracted = false;
                if (targetSeat) oldGrab.Dock(targetSeat, Vector3.zero, Quaternion.identity);
                oldGrab.CanGrab = EvaluateCanGrabOld;
                oldGrab.Released = OnOldReleased;
                if (usedCartSlot)
                    oldGrab.ReturnHome = g => { if (usedCartSlot && OldExtracted) g.Dock(usedCartSlot, Vector3.zero, UsedCartRot); };
            }
            else
            {
                OldExtracted = true;
            }

            if (newGrab)
            {
                if (newCartSlot) newGrab.Dock(newCartSlot, Vector3.zero, NewCartRot);
                newGrab.CanGrab = EvaluateCanGrabNew;
                newGrab.Released = OnNewReleased;
                if (newCartSlot)
                    newGrab.ReturnHome = g => { if (newCartSlot && !NewInstalled) g.Dock(newCartSlot, Vector3.zero, NewCartRot); };
            }
        }

        bool Working => shift && !shift.Paused && !shift.PanelOpen && shift.Player && !shift.Player.Suspended;

        bool EvaluateCanGrabOld()
        {
            if (!Working) return false;
            if (OldExtracted) return true;
            return CanExtractOld == null || CanExtractOld();
        }

        bool EvaluateCanGrabNew()
        {
            if (!Working || !StockDispensed) return false;
            if (NewInstalled)
                return AllowRemountingNewBeforeLock && (CanRemoveInstalledNew == null || CanRemoveInstalledNew());
            return OldExtracted && (CanInstallNew == null || CanInstallNew());
        }

        public void SetStockDispensed(bool dispensed)
        {
            if (!NewGrab)
            {
                StockDispensed = dispensed;
                return;
            }
            if (!dispensed && NewInstalled) return;
            StockDispensed = dispensed;
            if (!NewInstalled)
            {
                if (NewCartSlot) NewGrab.Dock(NewCartSlot, Vector3.zero, NewCartRot);
                NewGrab.gameObject.SetActive(dispensed);
            }
        }

        public void ExtractOldImmediate()
        {
            if (!OldGrab || OldExtracted) return;
            OldExtracted = true;
            if (UsedCartSlot)
                OldGrab.Dock(UsedCartSlot, Vector3.zero, UsedCartRot);
            OldPartRemoved?.Invoke();
        }

        public void InstallNewImmediate()
        {
            if (!NewGrab) return;
            if (!StockDispensed) SetStockDispensed(true);
            if (!OldExtracted) ExtractOldImmediate();
            NewInstalled = true;
            if (TargetSeat)
                NewGrab.Dock(TargetSeat, Vector3.zero, Quaternion.identity);
            NewPartInstalled?.Invoke();
        }

        void OnOldReleased(WorkshopGrab g)
        {
            if (!OldExtracted)
            {
                OldExtracted = true;
                OldPartRemoved?.Invoke();
            }
            PartPlacementHelper.ReleaseExtractedPart(shift, g, UsedCartSlot, UsedCartRot, allowScrapBin: true);
        }

        void OnNewReleased(WorkshopGrab g)
        {
            if (NewInstalled)
            {
                if (TargetSeat && Vector3.Distance(g.transform.position, TargetSeat.position) < ExtractRadius)
                {
                    g.Dock(TargetSeat, Vector3.zero, Quaternion.identity);
                    return;
                }
                NewInstalled = false;
                NewPartUnseated?.Invoke();
            }

            float effSnap = Mathf.Max(SnapRadius, .34f);
            bool nearSeat = TargetSeat && PartPlacementHelper.PartDistanceTo(g, TargetSeat.position) <= effSnap;
            if (nearSeat) shift?.RecordInstallAttempt();
            bool installed = PartPlacementHelper.ReleaseInstallablePart(
                shift, g, TargetSeat, effSnap, NewCartSlot, NewCartRot,
                canInstall: () => OldExtracted && (CanInstallNew == null || CanInstallNew()),
                onInstalled: () =>
                {
                    NewInstalled = true;
                    WorkshopAtmosphere.PlayHoodClunk();
                    NewPartInstalled?.Invoke();
                },
                onBlocked: () => { shift?.RecordInstallMiss(); InstallBlocked?.Invoke(); });
            if (installed) NewInstalled = true;
        }

        public void Tick()
        {
            if (OldGrab)
            {
                bool lockedOld = !OldExtracted && !OldGrab.Held && CanExtractOld != null && !CanExtractOld();
                OldGrab.LockedPrompt = lockedOld && OldLockedReason != null ? OldLockedReason() : null;
                if (oldGrabBox)
                {
                    Vector3 targetSize = lockedOld
                        ? Vector3.Min(oldFullBoxSize * .28f, new Vector3(.11f, .09f, .08f))
                        : oldFullBoxSize;
                    if ((oldGrabBox.size - targetSize).sqrMagnitude > 1e-6f) oldGrabBox.size = targetSize;
                    bool wantRay = !lockedOld && oldOrigAllowRay;
                    if (OldGrab.AllowRayGrab != wantRay) OldGrab.AllowRayGrab = wantRay;
                }
                if (OldGrab.Held && !OldExtracted && TargetSeat && PartPlacementHelper.PartDistanceTo(OldGrab, TargetSeat.position) > ExtractRadius * 1.15f)
                {
                    OldExtracted = true;
                    OldPartRemoved?.Invoke();
                }
            }
            if (NewGrab)
            {
                if (!NewInstalled && (!OldExtracted || (CanInstallNew != null && !CanInstallNew())))
                {
                    NewGrab.LockedPrompt = NewLockedReason != null
                        ? NewLockedReason()
                        : (!OldExtracted ? WorkshopLocale.Tr("Remove the old part from the vehicle first", "请先拆下车上的旧件") : null);
                }
                else if (NewInstalled && (!AllowRemountingNewBeforeLock || (CanRemoveInstalledNew != null && !CanRemoveInstalledNew())))
                {
                    NewGrab.LockedPrompt = NewLockedReason != null ? NewLockedReason() : null;
                }
                else
                {
                    NewGrab.LockedPrompt = null;
                }
            }

            float effSnap = Mathf.Max(SnapRadius, .34f);
            bool newHeld = NewGrab && NewGrab.Held;
            bool oldHeld = OldGrab && OldGrab.Held;
            Vector3 newVis = newHeld ? PartPlacementHelper.GetVisualCenter(NewGrab) : Vector3.zero;
            Vector3 oldVis = oldHeld ? PartPlacementHelper.GetVisualCenter(OldGrab) : Vector3.zero;

            bool showGhost = newHeld && !NewInstalled && OldExtracted && (CanInstallNew == null || CanInstallNew());
            fitGhost?.Refresh(showGhost, newVis, effSnap);
            WorkshopCartController.SetSlotGuideActive(UsedCartSlot, oldHeld && OldExtracted, oldVis);
            WorkshopCartController.SetSlotGuideActive(NewCartSlot, newHeld && !NewInstalled && !showGhost, newVis);

            // Gentle magnetic preview + crisp 0.35s auto-snap for NEW part onto vehicle TargetSeat.
            if (showGhost && TargetSeat && NewGrab.HeldElapsed >= .38f)
            {
                float d = PartPlacementHelper.PartDistanceTo(NewGrab, TargetSeat.position);
                if (d <= effSnap)
                {
                    float strength = Mathf.Clamp01(1f - d / effSnap);
                    NewGrab.SetMagneticPreview(TargetSeat, Quaternion.identity, Mathf.Lerp(.20f, .60f, strength));
                    if (!newPreviewPulse) { newPreviewPulse = true; if (shift && shift.Player) shift.Player.Pulse(TargetSeat, .14f, .025f); }
                    if (d <= Mathf.Max(.16f, effSnap * .48f))
                    {
                        newAutoSnapTimer += Time.unscaledDeltaTime;
                        if (newAutoSnapTimer >= .35f)
                        {
                            newAutoSnapTimer = 0f;
                            newPreviewPulse = false;
                            shift?.RecordInstallAttempt();
                            NewInstalled = true;
                            NewGrab.AutoReleaseAndDock(TargetSeat, Quaternion.identity);
                            if (shift && shift.Player) shift.Player.Pulse(TargetSeat, .32f, .05f);
                            WorkshopAtmosphere.PlayHoodClunk();
                            NewPartInstalled?.Invoke();
                        }
                    }
                    else newAutoSnapTimer = 0f;
                }
                else
                {
                    newAutoSnapTimer = 0f;
                    newPreviewPulse = false;
                    NewGrab.ClearMagneticPreview();
                }
            }
            else
            {
                newAutoSnapTimer = 0f;
                newPreviewPulse = false;
                if (NewGrab) NewGrab.ClearMagneticPreview();
            }

            // Gentle magnetic preview + crisp 0.35s auto-snap for OLD part onto cart UsedCartSlot.
            if (oldHeld && OldExtracted && UsedCartSlot && OldGrab.HeldElapsed >= .38f)
            {
                float d = PartPlacementHelper.PartDistanceTo(OldGrab, UsedCartSlot.position);
                if (d <= .38f)
                {
                    float strength = Mathf.Clamp01(1f - d / .38f);
                    OldGrab.SetMagneticPreview(UsedCartSlot, UsedCartRot, Mathf.Lerp(.20f, .56f, strength));
                    if (!oldPreviewPulse) { oldPreviewPulse = true; if (shift && shift.Player) shift.Player.Pulse(UsedCartSlot, .12f, .022f); }
                    if (d <= .16f)
                    {
                        oldAutoSnapTimer += Time.unscaledDeltaTime;
                        if (oldAutoSnapTimer >= .35f)
                        {
                            oldAutoSnapTimer = 0f;
                            oldPreviewPulse = false;
                            OldGrab.AutoReleaseAndDock(UsedCartSlot, UsedCartRot);
                            if (shift && shift.Player) shift.Player.Pulse(UsedCartSlot, .24f, .04f);
                            WorkshopAtmosphere.PlayUiClick();
                        }
                    }
                    else oldAutoSnapTimer = 0f;
                }
                else
                {
                    oldAutoSnapTimer = 0f;
                    oldPreviewPulse = false;
                    OldGrab.ClearMagneticPreview();
                }
            }
            else
            {
                oldAutoSnapTimer = 0f;
                oldPreviewPulse = false;
                if (OldGrab) OldGrab.ClearMagneticPreview();
            }
        }
    }
}
