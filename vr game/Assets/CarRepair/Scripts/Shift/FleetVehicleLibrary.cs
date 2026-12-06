using UnityEngine;

namespace CarRepair
{
    public sealed class FleetVehicleLibrary : ScriptableObject
    {
        public GameObject firstSedan;
        public GameObject hatchback;
        public GameObject van;
        public Mesh loadedTyre, roundTyre;

        public static FleetVehicleLibrary Load()
        {
            var library = Resources.Load<FleetVehicleLibrary>("WorkshopFleet");
            if (!library || !library.firstSedan)
                throw new System.InvalidOperationException("WorkshopFleet asset is missing its studio Ashford64 vehicle prefab.");
            return library;
        }
    }
}
