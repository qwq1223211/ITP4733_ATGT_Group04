using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    // Constrained handles measure the selecting controller while their fixtures stay in place.
    public sealed class MechanicalGrip : XRSimpleInteractable
    {
        public Transform Hand => isSelected ? firstInteractorSelecting.transform : null;
        public bool Read(WorkshopPlayer player, out Vector3 position)
        {
            var hand = Hand;
            if (hand && player.HandOperational(hand))
            {
                position = hand.position;
                return true;
            }
            position = Vector3.zero;
            return false;
        }
    }
}
