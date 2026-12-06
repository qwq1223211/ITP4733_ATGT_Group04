using UnityEngine;

namespace CarRepair
{
    /// <summary>Legacy prefab compatibility stub (preserves serialized GUID on ServiceSedan.prefab without runtime overhead).</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class HoodLatch : MonoBehaviour
    {
        void Awake() => enabled = false;
    }
}
