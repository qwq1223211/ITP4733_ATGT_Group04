using System;
using System.Linq;
using UnityEngine;

namespace CarRepair.Models
{
    [RequireComponent(typeof(StageThreeDisplay))]
    public sealed class StageFourDisplay : MonoBehaviour
    {
        public enum Pose { Closed, Open, Removed }
        [SerializeField] Pose currentPose;
        [SerializeField] StageThreeDisplay service;
        [SerializeField] Transform[] doors;
        [SerializeField] Transform boot;
        public Pose CurrentPose => currentPose;

        public void Bind(Transform geometry)
        {
            service = GetComponent<StageThreeDisplay>();
            service.Bind(geometry);
            service.hideFlags = HideFlags.HideInInspector;
            doors = geometry.GetComponentsInChildren<MeshRenderer>().Select(r => r.transform)
                .Where(t => t.name.StartsWith("Door",StringComparison.Ordinal) && t.name.Length > 7 && t.name[6]=='_').ToArray();
            boot=geometry.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="BootMoving").transform;
            Show(Pose.Closed);
        }

        public void Show(Pose next)
        {
            currentPose = next;
            service.Show(next == Pose.Open ? StageThreeDisplay.Pose.Supported :
                         next == Pose.Removed ? StageThreeDisplay.Pose.Removed : StageThreeDisplay.Pose.Closed);
            if (next == Pose.Closed) return;
            var bootAxis=boot.parent.InverseTransformVector(transform.right).normalized*Mathf.Sign(boot.parent.localToWorldMatrix.determinant);
            boot.localRotation=Quaternion.AngleAxis(65,bootAxis)*boot.localRotation;
            boot.position+=transform.TransformVector(new Vector3(0,.012f,-.100f));
            foreach (var t in doors) {
                bool front=t.name[4]=='F', left=t.name[5]=='L';
                var pivot=transform.TransformPoint(new Vector3(left?-.798f:.798f,.65f,front?.752f:-.347f));
                var axis=transform.up;
                float degrees=(left?1:-1)*(front?64:61);
                var parent=t.parent;
                t.position=pivot+Quaternion.AngleAxis(degrees,axis)*(t.position-pivot);
                var local=parent.InverseTransformVector(axis).normalized*Mathf.Sign(parent.localToWorldMatrix.determinant);
                t.localRotation=Quaternion.AngleAxis(degrees,local)*t.localRotation;
            }
        }
    }
}
