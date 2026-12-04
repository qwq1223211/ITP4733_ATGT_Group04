using UnityEngine;

namespace CarRepair
{
    // Visual hardware only. Both steel links retain their lengths as the existing bonnet rotates.
    [ExecuteAlways]
    public sealed class BonnetHingeLinkage : MonoBehaviour
    {
        [SerializeField] Transform bonnetPivot, upperLink;
        [SerializeField] Vector3 bonnetEye, restElbow, restEye;
        Vector3 previousEye;
        bool posed;

        public void Configure(Transform pivot, Transform upper, Vector3 eyeInCar)
        {
            bonnetPivot=pivot;
            upperLink=upper;
            var frame=transform.parent;
            bonnetEye=pivot.InverseTransformPoint(frame.TransformPoint(eyeInCar));
            restElbow=upper.localPosition-transform.localPosition;
            restEye=eyeInCar-transform.localPosition;
            posed=false;
        }

        void OnEnable() { posed=false; }
        void LateUpdate() { Pose(); }

        static Quaternion PinRotation(Vector3 from,Vector3 to)
        {
            float angle=Mathf.Atan2(from.y*to.z-from.z*to.y,Vector3.Dot(from,to));
            return Quaternion.Euler(angle*Mathf.Rad2Deg,0,0);
        }

        public void Pose()
        {
            if(!bonnetPivot || !upperLink) return;
            var frame=transform.parent;
            var eye=frame.InverseTransformPoint(bonnetPivot.TransformPoint(bonnetEye))-transform.localPosition;
            if(posed && (eye-previousEye).sqrMagnitude<1e-14f) return;
            previousEye=eye;
            posed=true;
            // The two plates sit side by side on transverse pins. Solve in the YZ plane.
            Vector3 end=new Vector3(0,eye.y,eye.z);
            Vector3 closedEnd=new Vector3(0,restEye.y,restEye.z);
            Vector3 closedElbow=new Vector3(0,restElbow.y,restElbow.z);
            float length=closedElbow.magnitude;
            Vector3 perpendicular=new Vector3(0,-end.z,end.y).normalized;
            Vector3 elbow=end*.5f+perpendicular*Mathf.Sqrt(Mathf.Max(0,length*length-end.sqrMagnitude*.25f));
            transform.localRotation=PinRotation(closedElbow,elbow);
            upperLink.localPosition=transform.localPosition+elbow+Vector3.right*restElbow.x;
            upperLink.localRotation=PinRotation(closedEnd-closedElbow,end-elbow);
        }
    }
}
