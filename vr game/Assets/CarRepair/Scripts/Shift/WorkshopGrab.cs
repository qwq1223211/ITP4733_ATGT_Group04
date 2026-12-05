using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class WorkshopGrab : XRGrabInteractable
    {
        public Func<bool> CanGrab { get; set; }
        public Action<WorkshopGrab> Released { get; set; }
        public bool Held => isSelected;
        internal Transform SprayGrip { get; set; }
        bool pendingRelease;
        Pose releasedPose;
        WorkshopHandInteractor releasingHand;
        Rigidbody partBody;

        protected override void Awake()
        {
            base.Awake();
            partBody = GetComponent<Rigidbody>();
            movementType = MovementType.Kinematic;
            useDynamicAttach = true;
            trackScale = false;
            throwOnDetach = false;
            retainTransformParent = true;
            selectMode = InteractableSelectMode.Single;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            (interactorsSelecting.Contains(interactor) || CanGrab == null || CanGrab()) && base.IsSelectableBy(interactor);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            pendingRelease = false;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (args.isCanceled || !isActiveAndEnabled || isSelected) return;
            releasingHand = args.interactorObject as WorkshopHandInteractor;
            releasedPose = new Pose(transform.position, transform.rotation);
            pendingRelease = true;
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
        {
            base.ProcessInteractable(phase);
            if (phase != XRInteractionUpdateOrder.UpdatePhase.Late || !pendingRelease || isSelected) return;
            pendingRelease = false;
            MoveTo(releasedPose);
            Released?.Invoke(this);
            if (releasingHand && isActiveAndEnabled && transform.parent && partBody.isKinematic &&
                (transform.position-releasedPose.position).sqrMagnitude > .19f*.19f)
                releasingHand.ShowReturn(this);
            releasingHand=null;
        }

        public void Dock(Transform parent, Vector3 localPos, Quaternion localRotation)
        {
            pendingRelease = false;
            transform.SetParent(parent,true);
            transform.SetLocalPositionAndRotation(localPos,localRotation);
            MoveTo(new Pose(transform.position,transform.rotation));
        }

        void MoveTo(Pose pose)
        {
            if (!partBody) partBody = GetComponent<Rigidbody>();
            if (!partBody.isKinematic)
            {
                partBody.velocity = Vector3.zero;
                partBody.angularVelocity = Vector3.zero;
            }
            partBody.isKinematic = true;
            partBody.useGravity = false;
            transform.SetPositionAndRotation(pose.position,pose.rotation);
            partBody.position = pose.position;
            partBody.rotation = pose.rotation;
            SetTargetPose(pose);
        }
    }
}
