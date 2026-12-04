using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class RepairPart : XRGrabInteractable
    {
        public enum PartKind { Accessory, DamagedCover, ServiceableCover }

        [SerializeField] PartKind kind;
        [SerializeField] PartSocket socket;
        [SerializeField] Transform homeParent;
        [SerializeField] Vector3 homePosition;
        [SerializeField] Quaternion homeRotation = Quaternion.identity;
        [SerializeField] Transform[] attachedDetails;
        Rigidbody body;
        BoxCollider shape;
        PartAudio sounds;
        Transform stagingPoint;
        bool pendingHandRelease;
        bool canceledRelease;
        Pose releasePose;

        public PartKind Kind => kind;
        public bool IsHeldByHand => isSelected && !(firstInteractorSelecting is XRSocketInteractor);
        public BoxCollider Shape => shape != null ? shape : (shape = GetComponent<BoxCollider>());
        public bool IsAtHome => homeParent != null &&
            (transform.position - homeParent.TransformPoint(homePosition)).sqrMagnitude < .000001f &&
            Quaternion.Angle(transform.rotation, homeParent.rotation * homeRotation) < .1f;

        protected override void Awake()
        {
            base.Awake();
            body = GetComponent<Rigidbody>();
            // A display copy of the engine can retain model components without
            // the service vehicle that owns the interaction and task state.
            var vehicle = GetComponentInParent<ServiceVehicle>();
            if (socket == null || vehicle == null)
            {
                enabled = false;
                return;
            }
            movementType = MovementType.VelocityTracking;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // The navigation collider encloses the entire bay, including the working area.
            if (vehicle.TryGetComponent<BoxCollider>(out var chassis))
                Physics.IgnoreCollision(Shape, chassis);
            sounds = socket.GetComponentInParent<PartAudio>();
            if (attachedDetails != null)
                foreach (var detail in attachedDetails)
                    if (detail != null && detail.parent != transform) detail.SetParent(transform, true);
        }

        public override Transform GetAttachTransform(IXRInteractor interactor) =>
            interactor is PartSocket ? transform : base.GetAttachTransform(interactor);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && (interactor is XRSocketInteractor xrSocket
                ? xrSocket == socket && socket.AllowsSocketSelection(this)
                : socket != null && socket.AllowsHandSelection(this));

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            pendingHandRelease = false;
            if (!(args.interactorObject is XRSocketInteractor))
            {
                body.interpolation=RigidbodyInterpolation.Interpolate;
                sounds?.PlayGrab();
            }
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (!isActiveAndEnabled || args.interactorObject is XRSocketInteractor || isSelected) return;
            // XRI first exits the old selection during a hand-to-hand transfer.
            // Resolve a drop once all select events for the frame have settled.
            releasePose = new Pose(body.position, body.rotation);
            canceledRelease = args.isCanceled;
            pendingHandRelease = true;
        }

        void ReleaseFromHand()
        {
            if (!canceledRelease)
            {
                SetWorldPose(releasePose);
                if (socket != null && socket.HandleHandRelease(this)) return;
                if (kind == PartKind.Accessory) sounds?.PlayRelease();
                else sounds?.PlayError();
            }
            ReturnHome();
        }

        internal void ResetForJob()
        {
            if (isSelected && interactionManager)
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            pendingHandRelease=false;
            // Discard the previous physics sample when teleporting from the scrap tray.
            // Otherwise the rendered mesh can interpolate back to the previous repair.
            if (!body) body=GetComponent<Rigidbody>();
            body.interpolation=RigidbodyInterpolation.None;
            ReturnHome();
        }

        internal void ReturnHome()
        {
            if (homeParent == null) return;
            transform.SetParent(homeParent, true);
            if (stagingPoint != null) PlaceAtRest(stagingPoint);
            else SetWorldPose(new Pose(homeParent.TransformPoint(homePosition), homeParent.rotation * homeRotation));
        }

        // The anchor marks the support surface. Some FBX pivots lie outside
        // their visible geometry, so use the fitted box's footprint and bottom.
        public Pose GetRestPose(Transform anchor)
        {
            var rotation = homeParent != null ? homeParent.rotation * homeRotation : transform.rotation;
            var bounds = WorldBox(new Pose(Vector3.zero, rotation));
            var position = anchor.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return new Pose(position, rotation);
        }

        public void PlaceAtRest(Transform anchor) => SetWorldPose(GetRestPose(anchor));

        internal void StageAt(Transform anchor)
        {
            stagingPoint = anchor;
            ReturnHome();
        }

        internal void SetWorldPose(Pose pose)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (!body.isKinematic)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.position = pose.position;
            body.rotation = pose.rotation;
            SetTargetPose(pose);
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
        {
            base.ProcessInteractable(phase);
            if (pendingHandRelease && phase == XRInteractionUpdateOrder.UpdatePhase.Late)
            {
                pendingHandRelease = false;
                if (!isSelected && isActiveAndEnabled) ReleaseFromHand();
            }
        }

        Bounds WorldBox(Pose pose)
        {
            var scale = transform.lossyScale;
            var center = pose.position + pose.rotation * Vector3.Scale(Shape.center, scale);
            var size = Vector3.Scale(Shape.size, scale);
            var x = pose.rotation * new Vector3(size.x, 0, 0);
            var y = pose.rotation * new Vector3(0, size.y, 0);
            var z = pose.rotation * new Vector3(0, 0, size.z);
            return new Bounds(center, Abs(x) + Abs(y) + Abs(z));
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
