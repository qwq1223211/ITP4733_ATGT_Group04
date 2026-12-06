using UnityEngine;

namespace CarRepair
{
    /// <summary>Legacy prefab compatibility stub (preserves serialized GUID on ServiceSedan.prefab).</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class ServiceWheel : MonoBehaviour
    {
        void Awake() => enabled = false;
    }
}
