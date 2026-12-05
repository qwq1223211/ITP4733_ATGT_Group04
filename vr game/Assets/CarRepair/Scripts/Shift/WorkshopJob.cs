using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    public enum ServiceStation { Desk, Bench, Hood, Cabin, Wheel, Lift }

    public abstract class WorkshopJob : MonoBehaviour
    {
        static readonly string[] LegacyLiftMastNames = { "Mast collision -1", "Mast collision 1" };
        readonly List<BoxCollider> hiddenMasts = new List<BoxCollider>(2);

        // The mast boxes are siblings of the lift model, so hiding the model leaves them in physics.
        protected void HideLegacyLiftMasts(Transform lift)
        {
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
