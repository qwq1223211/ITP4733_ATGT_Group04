using UnityEngine;

namespace CarRepair
{
    /// <summary>Legacy prefab compatibility stub (preserves serialized GUID on ShopShell.prefab).</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class PartSocket : MonoBehaviour
    {
        void Awake() => enabled = false;
    }
}
