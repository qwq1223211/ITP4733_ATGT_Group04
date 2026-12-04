using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    [DisallowMultipleComponent]
    public sealed class HoodLatch : XRSimpleInteractable
    {
        [SerializeField] ServiceVehicle vehicle;

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (vehicle != null) vehicle.SetHoodOpen(!vehicle.IsHoodOpen);
        }
    }
}
