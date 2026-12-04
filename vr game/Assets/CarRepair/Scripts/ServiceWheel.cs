using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ServiceWheel : XRGrabInteractable
    {
        [SerializeField] Transform mount;
        [SerializeField] Collider chassis;
        Rigidbody wheelBody;

        public bool IsMounted => mount != null && transform.parent == mount;

        protected override void Awake()
        {
            base.Awake();
            wheelBody = GetComponent<Rigidbody>();
            movementType = MovementType.VelocityTracking;
            wheelBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (chassis != null)
                foreach (var wheelCollider in colliders)
                    Physics.IgnoreCollision(wheelCollider, chassis);
        }

        protected override void Drop()
        {
            base.Drop();
            if (!isActiveAndEnabled || mount == null) return;

            if (!wheelBody.isKinematic)
            {
                wheelBody.velocity = Vector3.zero;
                wheelBody.angularVelocity = Vector3.zero;
            }
            wheelBody.isKinematic = true;
            wheelBody.useGravity = false;
            transform.SetParent(mount, false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            wheelBody.position = transform.position;
            wheelBody.rotation = transform.rotation;
        }
    }
}
