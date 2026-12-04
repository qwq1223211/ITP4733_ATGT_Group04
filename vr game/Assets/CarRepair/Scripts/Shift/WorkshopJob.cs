using UnityEngine;

namespace CarRepair
{
    public enum ServiceStation { Desk, Bench, Hood, Cabin, Wheel, Lift }

    public abstract class WorkshopJob : MonoBehaviour
    {
        public abstract void Begin(WorkshopShift shift, bool guided);
        public virtual void OnStationChanged(ServiceStation station) {}
        public virtual Transform InspectTarget => null;
        public virtual Transform HoodTarget => InspectTarget;
        public virtual ServiceStation? SuggestedStation => null;
        public virtual bool SuggestOtherFender => false;
        public virtual Transform ObservationTarget => null;
        public virtual bool FirstGripLesson => false;
        public virtual bool ShowBenchInspection => true;
        public virtual bool TryLesson(out WorkshopLesson lesson) { lesson=default; return false; }
        public virtual string TravelIssue(ServiceStation destination) => null;
        public virtual Transform HintAnchor => InspectTarget;
        public virtual Vector3 HintTravel => Vector3.zero;
        public virtual bool HintRotate => false;
        public virtual float HintRotationDegrees => 32f;
        public virtual bool CanTravel => true;
    }
}
