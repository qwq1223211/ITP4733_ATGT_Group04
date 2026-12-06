using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    /// <summary>Physical tool-blocking surfaces on Layer 2 (Ignore Raycast) so handheld tools glide cleanly along benches and carts.</summary>
    public sealed class WorkshopToolSurface : MonoBehaviour
    {
        internal const int Layer = 2;
        internal const int Mask = 1 << Layer;
        const string SurfaceName = "Tool contact surface";
        static readonly HashSet<Collider> registered = new HashSet<Collider>();
        static WorkshopCollisionLibrary library;
        Collider shape;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { registered.Clear(); library = null; }
        void OnEnable() { shape = GetComponent<Collider>(); if (shape) registered.Add(shape); }
        void OnDisable() { if (shape) registered.Remove(shape); }
        internal static bool Contains(Collider other) => registered.Contains(other);

        static GameObject Child(Transform parent)
        {
            var go = WorkshopProps.Node(parent, SurfaceName, Vector3.zero);
            go.layer = Layer;
            return go;
        }

        static void AddPanel(Transform source)
        {
            if (source.Find(SurfaceName)) return;
            if (!library) library = Resources.Load<WorkshopCollisionLibrary>(WorkshopCollisionLibrary.ResourceName);
            if (!library || !library.TryFind(source.name, out var data)) return;
            var go = Child(source);
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = data.Geometry(false);
            go.AddComponent<WorkshopToolSurface>();
        }

        public static void Box(Transform parent, Vector3 center, Vector3 size)
        {
            if (!parent || parent.Find(SurfaceName)) return;
            var go = Child(parent);
            var box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            go.AddComponent<WorkshopToolSurface>();
        }

        public static bool IsSedanPanel(string name)
        {
            return name == "BodyShell" || name == "HoodPanel" || name == "TrunkPanel" || name == "Roof panel" ||
                name.StartsWith("A pillar ") || name.StartsWith("B pillar ") || name.StartsWith("Sail panel ") ||
                name.StartsWith("Front door glass ") || name.StartsWith("Rear door glass ") ||
                name.StartsWith("Quarterlight ") || name.StartsWith("Window surround ") ||
                name.StartsWith("Windscreen ") || name.StartsWith("Backlight ");
        }

        public static void Sedan(Transform sedan)
        {
            if (!sedan) return;
            foreach (var renderer in sedan.GetComponentsInChildren<Renderer>(true))
                if (IsSedanPanel(renderer.name)) AddPanel(renderer.transform);
        }

        internal static void Stationary(WorkshopShift shift)
        {
            Box(shift.Bench, new Vector3(0, -.050f, 0), new Vector3(2.83f, .075f, .85f));
            var counter = shift.Cart.Find("Counter");
            if (counter && counter.TryGetComponent<BoxCollider>(out var deck)) Box(counter, deck.center, deck.size);
        }
    }
}
