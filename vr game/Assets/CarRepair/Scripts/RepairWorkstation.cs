using UnityEngine;

namespace CarRepair
{
    /// <summary>Connects the working vehicle to the trays in the repair bay.</summary>
    public sealed class RepairWorkstation : MonoBehaviour
    {
        [SerializeField] RepairPart spare;
        [SerializeField] Transform partsBench;
        [SerializeField] PartSocket coverSocket;
        [SerializeField] BoxCollider discardTray;

        void Start()
        {
            if (spare != null && partsBench != null) spare.StageAt(partsBench);
            if (coverSocket != null) coverSocket.SetDiscardTray(discardTray);
        }
    }
}
