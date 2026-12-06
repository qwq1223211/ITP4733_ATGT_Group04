using UnityEngine;

namespace CarRepair
{
    /// <summary>Scene bay anchor marker preserved on ShopShell/ServiceSedan prefab for bay origin & PartAudio template lookup.</summary>
    [AddComponentMenu(""), DisallowMultipleComponent]
    public sealed class ServiceVehicle : MonoBehaviour
    {
        void Awake() => enabled = false;
    }
}
