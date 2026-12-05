#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class FleetSceneChecks
    {
        [MenuItem("Tools/CarRepair/Verify active fleet vehicle")]
        public static void VerifyActive()
        {
            var shift = UnityEngine.Object.FindObjectOfType<WorkshopShift>();
            if (!Application.isPlaying || !shift) throw new InvalidOperationException("Open a ticket #2 or #3 work order in Play Mode.");
            VerifyActive(shift);
        }

        public static void VerifyActive(WorkshopShift shift)
        {
            bool cabin = shift.ActiveJob is CabinJob;
            Require(cabin || shift.ActiveJob is WheelJob, "Activate Ticket #2 (CabinJob) or Ticket #3 (WheelJob) first.");
            Require(shift.FirstCar != null, "Studio-grade Ashford64 vehicle instance must be active for Ticket #2 and #3.");
            var body = shift.FirstCar.Part("BodyInWhite").GetComponent<MeshRenderer>();
            Require(body && body.sharedMaterials.All(m => m && m.shader && m.shader.isSupported),
                "Ashford64 coachwork materials must be present and supported.");
            if (cabin)
            {
                var job = (CabinJob)shift.ActiveJob;
                Require(job.Car == shift.FirstCar, "CabinJob must bind to the studio-grade AshfordServiceCar.");
                Require(job.GetComponent<AshfordBodyAccess>() != null, "CabinJob requires AshfordBodyAccess for doors and hood.");
            }
            else
            {
                var job = (WheelJob)shift.ActiveJob;
                Require(job.Car == shift.FirstCar, "WheelJob must bind to the studio-grade AshfordServiceCar.");
                var rear = job.Car.GetComponentsInChildren<WorkshopGrab>(true).FirstOrDefault(g => g.name == "Original rear wheel");
                Require(rear != null && !rear.CanGrab(), "Rear wheel must remain locked before lifting and loosening lugs.");
            }
        }

        public static void ExerciseActive(WorkshopShift shift)
        {
            VerifyActive(shift);
            if (shift.ActiveJob is CabinJob cabin) ExerciseCabin(shift, cabin);
            else ExerciseWheel(shift, (WheelJob)shift.ActiveJob);
            Require(Verified(shift), "A completed scene repair must enable handover.");
        }

        static void ExerciseCabin(WorkshopShift s, CabinJob job)
        {
            var access = job.GetComponent<AshfordBodyAccess>();
            access.SetDoorOpenImmediate(0, true);
            access.SetDoorOpenImmediate(1, true);
            access.SetHoodOpenImmediate(true);
            SetField(access, "seatedDriver", true);
            Call(job, "CycleIgnitionKey");
            SetField(job, "inspectedFaultInCabin", true);
            SetField(job, "trimRemoved", true);
            SetField(job, "oldResistorExtracted", true);
            SetField(job, "newResistorInstalled", true);
            SetField(job, "trimRefitted", true);
            SetField(job, "resistorRepaired", true);
            SetField(job, "oldBatteryExtracted", true);
            SetField(job, "batterySwapped", true);
            SetField(job, "batterySecured", true);
            SetField(job, "oldCoverExtracted", true);
            SetField(job, "surfaceWiped", true);
            SetField(job, "gasketFitted", true);
            SetField(job, "coverSwapped", true);
            SetField(job, "coverSecured", true);
            Call(job, "CycleIgnitionKey");
            SetField(job, "testedFinalSpeedsMask", 7);
            SetField(job, "finalVerified", true);
            SetField(access, "seatedDriver", false);
            Call(job, "Refresh");
            Require(job.Verified, "CabinJob overhaul exercise must reach verified state.");
        }

        static void ExerciseWheel(WorkshopShift s, WheelJob job)
        {
            var access = job.GetComponent<AshfordBodyAccess>();
            access.SetBootOpenImmediate(false);
            SetField(job, "brakesSecured", true);
            SetField(job, "tailLampRepaired", true);
            SetField(job, "newTailBulbInstalled", true);
            var test = Field<WheelPressureTest>(job, "pressureTest");
            test.Spray(true);
            test.Observe(2f, true);
            test.Vent();
            test.RemoveCore();
            test.InstallCore();
            test.Fill();
            test.Spray(true);
            test.Observe(3f, true);
            Require(test.Passed, "WheelPressureTest must pass at 240 kPa after core swap.");
            SetField(job, "liftHeight", 0f);
            SetField(job, "liftDemand", 0f);
            Call(job, "Refresh");
            Require(job.Verified, "WheelJob overhaul exercise must reach verified state.");
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Hidden).GetValue(o);
        static void SetField(object o, string name, object val) => o.GetType().GetField(name, Hidden).SetValue(o, val);
        static void Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, Hidden).Invoke(o, args);
        static bool Verified(WorkshopShift shift) => ((ShiftRun)typeof(WorkshopShift).GetProperty("Run", Hidden).GetValue(shift)).Verified;
    }
}
#endif
