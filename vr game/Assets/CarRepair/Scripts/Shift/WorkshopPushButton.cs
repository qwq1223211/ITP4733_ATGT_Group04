using System;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    /// <summary>Dedicated push target, separate from levers selected with a grip.</summary>
    public sealed class WorkshopPushButton : XRSimpleInteractable
    {
        public Action Pressed { get; set; }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (isActiveAndEnabled) Pressed?.Invoke();
        }
    }
}
