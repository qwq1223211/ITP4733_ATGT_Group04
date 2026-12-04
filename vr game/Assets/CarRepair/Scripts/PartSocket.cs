using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class PartSocket : XRSocketInteractor
    {
        [SerializeField] RepairPart damaged;
        [SerializeField] RepairPart replacement;
        BoxCollider zone;
        BoxCollider discardTray;
        RepairTask task;
        ServiceVehicle vehicle;
        PartAudio sounds;
        bool offer, installed;

        public bool DamagedCoverCleared { get; private set; }
        public bool HasReplacement => installed;
        public RepairPart SeatedPart => installed ? replacement : (DamagedCoverCleared ? null : damaged);
        public RepairPart DamagedPart => damaged;
        public RepairPart ReplacementPart => replacement;

        protected override void Awake()
        {
            base.Awake();
            zone = GetComponent<BoxCollider>();
            task = GetComponentInParent<RepairTask>();
            vehicle = GetComponentInParent<ServiceVehicle>();
            sounds = GetComponentInParent<PartAudio>();
            if (task == null || vehicle == null) enabled = false;
        }

        bool MayInstall => task != null && vehicle != null && vehicle.IsHoodOpen &&
            DamagedCoverCleared && task.Current == RepairTask.Step.InstallCover;

        internal bool AllowsHandSelection(RepairPart part)
        {
            if (part == damaged)
                return !DamagedCoverCleared && task != null && vehicle.IsHoodOpen && task.Current == RepairTask.Step.RemoveCover;
            if (part == replacement && installed)
                return task != null && vehicle.IsHoodOpen && !task.IsComplete;
            return true;
        }

        internal bool AllowsSocketSelection(RepairPart part) =>
            part == replacement && (installed || (offer && MayInstall));

        public override bool CanSelect(IXRSelectInteractable interactable) =>
            interactable is RepairPart part && AllowsSocketSelection(part) && base.CanSelect(interactable);

        public override bool CanHover(IXRHoverInteractable interactable) =>
            interactable is RepairPart part && part == replacement && (MayInstall || installed) && base.CanHover(interactable);

        static bool Overlaps(RepairPart part, BoxCollider target)
        {
            if (target == null) return false;
            var shape = part.Shape;
            return Physics.ComputePenetration(shape, shape.transform.position, shape.transform.rotation,
                target, target.transform.position, target.transform.rotation, out _, out _);
        }

        public void ResetState()
        {
            // Clear ownership before XRI dispatches the canceled exit from this socket.
            installed=false;
            offer=false;
            DamagedCoverCleared=false;
            if (damaged) damaged.ResetForJob();
            if (replacement) replacement.ResetForJob();
        }

        internal void SetDiscardTray(BoxCollider tray) => discardTray = tray;

        internal bool HandleHandRelease(RepairPart part)
        {
            if (part == damaged)
            {
                if (!AllowsHandSelection(part)) return DamagedCoverCleared;
                if (!Overlaps(part, discardTray)) return false;
                part.PlaceAtRest(discardTray.transform);
                DamagedCoverCleared = true;
                sounds?.PlaySocketOut();
                task.TryRemoveCover();
                return true;
            }
            if (part != replacement || !MayInstall) return false;
            task.RecordInstallAttempt();
            if (!Overlaps(part, zone)) return false;

            offer = true;
            try
            {
                // XRI also handles release before the next fixed trigger update.
                // Only a deliberate release inside this vehicle's socket is offered.
                if (interactionManager != null && CanSelect((IXRSelectInteractable)part))
                    interactionManager.SelectEnter((IXRSelectInteractor)this, (IXRSelectInteractable)part);
            }
            finally { offer = false; }
            return installed;
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (args.interactableObject != (IXRSelectInteractable)replacement || installed) return;
            installed = true;
            replacement.transform.SetParent(transform, true);
            replacement.SetWorldPose(new Pose(transform.position, transform.rotation));
            sounds?.PlaySocketIn();
            vehicle.SetCoverDamage(false);
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (args.interactableObject != (IXRSelectInteractable)replacement || !installed) return;
            installed = false;
            if (args.isCanceled || !isActiveAndEnabled) return;
            sounds?.PlaySocketOut();
            task?.ReplacementRemoved();
        }
    }
}
