using UnityEngine;

namespace CarRepair
{
    /// <summary>Legacy prefab compatibility stub (preserves serialized GUID and hides obsolete loose ShopShell spares).</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class RepairPart : MonoBehaviour
    {
        public enum PartKind { Accessory, DamagedCover, ServiceableCover }
        [SerializeField] PartKind kind;
        public PartKind Kind => kind;

        void Awake() => enabled = false;
    }
}
