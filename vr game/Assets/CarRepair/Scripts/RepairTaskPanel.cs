using UnityEngine;

namespace CarRepair
{
    /// <summary>Legacy prefab compatibility stub (preserves serialized GUID on ShopShell.prefab).</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class RepairTaskPanel : MonoBehaviour
    {
        void Awake() => gameObject.SetActive(false);
    }
}
