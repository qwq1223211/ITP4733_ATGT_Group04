using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    public enum ServiceStation { Desk, Bench, Hood, Cabin, Wheel, Lift }

    public abstract class WorkshopJob : MonoBehaviour
    {
        static readonly string[] LegacyLiftMastNames = { "Mast collision -1", "Mast collision 1" };
        readonly List<BoxCollider> hiddenMasts = new List<BoxCollider>(2);

        protected void HideLegacyLiftMasts(Transform lift)
        {
            if (!lift || !lift.parent) return;
            foreach (var name in LegacyLiftMastNames)
            {
                var mast = lift.parent.Find(name);
                if (!mast || !mast.TryGetComponent<BoxCollider>(out var shape) || !shape.enabled) continue;
                hiddenMasts.Add(shape);
                shape.enabled = false;
            }
        }

        protected void RestoreLegacyLiftMasts()
        {
            foreach (var shape in hiddenMasts)
                if (shape) shape.enabled = true;
            hiddenMasts.Clear();
        }

        public abstract void Begin(WorkshopShift shift, bool guided);
        public virtual void OnStationChanged(ServiceStation station) { }
        public virtual void ApplyUpgrades(ShiftRun run) { }

        public virtual ServiceStation PrimaryStation => ServiceStation.Hood;
        public virtual bool SupportsStation(ServiceStation station) => station == PrimaryStation;
        public virtual bool SupportsGuideVideo => false;
        public virtual bool SupportsCartApproach => true;
        public virtual bool SupportsOtherFender => false;
        public virtual bool ShowDockPrimaryShortcut => true;
        public virtual bool AvoidLiftColumnsOnSummon => false;

        public virtual Transform InspectTarget => null;
        public virtual Transform HoodTarget => InspectTarget;
        public virtual ServiceStation? SuggestedStation => null;
        public virtual bool SuggestOtherFender => false;
        public virtual Transform ObservationTarget => null;
        public virtual bool ShowBenchInspection => false;
        public virtual string TravelIssue(ServiceStation destination) => null;
        public virtual Transform HintAnchor => InspectTarget;
        public virtual Vector3 HintTravel => Vector3.zero;
        public virtual bool HintRotate => false;
        public virtual float HintRotationDegrees => 32f;
        public virtual bool CanTravel => true;

        public virtual bool RequestCustomGuidance() => false;
        public virtual string GetGoalSummary() => null;
        public virtual string GetHandoverSummary(string latestEvidence) =>
            string.IsNullOrEmpty(latestEvidence) ? "Installed check passed." : latestEvidence;

        public virtual bool SupportsFlexibleHandover => false;
        public virtual bool ReadyForRecommendedHandover => false;
        public virtual bool ReadyForMasterRank => false;
        public virtual bool CanHandOverSafely(out string safetyBlockReason)
        {
            safetyBlockReason = null;
            return true;
        }
        public virtual ShiftGrade EvaluateHandoverGrade(out int wastedPartsCost, out string detailedReport)
        {
            wastedPartsCost = 0;
            detailedReport = GetHandoverSummary(null);
            return ShiftGrade.A;
        }

        public virtual bool TryGetCartPose(ServiceStation station, Transform bay, AshfordServiceCar car,
            out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            return false;
        }

        public virtual bool TryGetStationPose(ServiceStation station, Transform bay, AshfordServiceCar car,
            out Vector3 floorPos, out Vector3 forward)
        {
            floorPos = default;
            forward = Vector3.forward;
            return false;
        }
    }
}
