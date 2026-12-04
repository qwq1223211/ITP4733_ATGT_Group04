using UnityEngine;

namespace CarRepair
{
    public sealed class FleetVehicleLibrary : ScriptableObject
    {
        public GameObject firstSedan;
        public GameObject hatchback;
        public GameObject van;
        public Mesh loadedTyre,roundTyre;

        public static FleetVehicleLibrary Load()
        {
            var library=Resources.Load<FleetVehicleLibrary>("WorkshopFleet");
            if(!library || !library.firstSedan || !library.hatchback || !library.van || !library.loadedTyre || !library.roundTyre)
                throw new System.InvalidOperationException("Incomplete WorkshopFleet vehicle library.");
            return library;
        }
    }
}

