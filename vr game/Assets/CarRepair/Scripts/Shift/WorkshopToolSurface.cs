using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    // Tool casts use only these surfaces. The vehicle's navigation box encloses the entire engine bay.
    public sealed class WorkshopToolSurface : MonoBehaviour
    {
        internal const int Layer = 2; // Built-in Ignore Raycast keeps the surface out of hand and UI picking.
        internal const int Mask = 1 << Layer;
        const string SurfaceName = "Tool contact surface";
        static readonly HashSet<Collider> registered = new HashSet<Collider>();
        static WorkshopCollisionLibrary library;
        Collider shape;
        ServiceVehicle vehicle;
        WorkshopCollisionLibrary.Panel panel;
        bool damaged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { registered.Clear(); library = null; }
        void OnEnable() { shape = GetComponent<Collider>(); if (shape) registered.Add(shape); }
        void OnDisable() { if (shape) registered.Remove(shape); }
        internal static bool Contains(Collider other) => registered.Contains(other);

        void LateUpdate()
        {
            if (vehicle && damaged != vehicle.IsSalvage)
            {
                damaged = vehicle.IsSalvage;
                ((MeshCollider)shape).sharedMesh = panel.Geometry(damaged);
            }
        }

        static void AddPanel(Transform source, ServiceVehicle owner)
        {
            if (source.Find(SurfaceName)) return;
            if (!library) library = Resources.Load<WorkshopCollisionLibrary>(WorkshopCollisionLibrary.ResourceName);
            if (!library) throw new System.InvalidOperationException("Missing baked workshop tool contact library");
            var data = library.Find(source.name);
            var go = Child(source);
            var collider = go.AddComponent<MeshCollider>();
            bool damaged = owner && owner.IsSalvage;
            collider.sharedMesh = data.Geometry(damaged);
            var surface = go.AddComponent<WorkshopToolSurface>();
            if (data.ChangesWithDamage)
            {
                surface.vehicle = owner;
                surface.panel = data;
                surface.damaged = damaged;
            }
        }

        static GameObject Child(Transform parent)
        {
            var go = WorkshopProps.Node(parent,SurfaceName,Vector3.zero);
            go.layer = Layer;
            return go;
        }

        public static void Box(Transform parent,Vector3 center,Vector3 size)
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
            return name=="BodyShell" || name=="HoodPanel" || name=="TrunkPanel" || name=="Roof panel" ||
                name.StartsWith("A pillar ") || name.StartsWith("B pillar ") || name.StartsWith("Sail panel ") ||
                name.StartsWith("Front door glass ") || name.StartsWith("Rear door glass ") ||
                name.StartsWith("Quarterlight ") || name.StartsWith("Window surround ") ||
                name.StartsWith("Windscreen ") || name.StartsWith("Backlight ");
        }

        public static void Sedan(Transform sedan)
        {
            // Keep the actual front opening, wheel arches and the independently hinged bonnet.
            var owner = sedan.GetComponentInParent<ServiceVehicle>();
            foreach (var renderer in sedan.GetComponentsInChildren<Renderer>(true))
                if (IsSedanPanel(renderer.name)) AddPanel(renderer.transform,owner);
        }

        internal static void Stationary(WorkshopShift shift)
        {
            // Beech board from Workbench.fbx is 2.83 x .075 x .85 m, centered at .89 m above floor.
            Box(shift.Bench,new Vector3(0,-.050f,0),new Vector3(2.83f,.075f,.85f));
            var counter = shift.Cart.Find("Counter");
            if (counter && counter.TryGetComponent<BoxCollider>(out var deck)) Box(counter,deck.center,deck.size);
            Sedan(shift.Sedan);
        }

        internal static void Fleet(WorkshopShift shift)
        {
            if (!(shift.ActiveJob is FleetFixture)) return;
            foreach (var mesh in shift.Bay.GetComponentsInChildren<MeshFilter>())
                if (mesh.name == "MarlinHatch bodywork" || mesh.name == "CourierVan bodywork" ||
                    mesh.name == "CourierServiceWheel bodywork") AddPanel(mesh.transform,null);
        }
    }
}
