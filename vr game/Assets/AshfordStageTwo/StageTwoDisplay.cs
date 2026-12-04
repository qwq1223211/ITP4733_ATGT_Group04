using System;
using System.Linq;
using UnityEngine;

namespace CarRepair.Models
{
    // Inspection poses for the export. All positions below are metres in the vehicle frame.
    public sealed class StageTwoDisplay : MonoBehaviour
    {
        public enum Pose { Closed, Open, Removed }
        [Serializable] struct Part { public Transform node; public Vector3 rest; public Quaternion rotation; }
        [SerializeField] Part[] parts;
        [SerializeField] Vector3 hoodPivot, bootPivot;
        [SerializeField] Pose pose;
        [SerializeField,Range(0,1)] float travel;
        [SerializeField,Range(0,1)] float release;
        public Pose CurrentPose => pose;
        public float Travel => travel;
        public void Bind(Transform geometry, Vector3 bonnet, Vector3 boot)
        {
            hoodPivot=bonnet;bootPivot=boot;
            parts=geometry.GetComponentsInChildren<MeshRenderer>(true).Select(r=>new Part{
                node=r.transform,rest=r.transform.localPosition,rotation=r.transform.localRotation}).ToArray();
            Show(Pose.Closed);
        }
        public void Show(Pose next) { pose=next;travel=next==Pose.Closed?0:1;release=travel;Apply(); }
        public void ShowTravel(float value) { travel=Mathf.Clamp01(value);release=travel==0?0:1;pose=travel==0?Pose.Closed:Pose.Open;Apply(); }
        public void ShowRelease(float value) { pose=Pose.Closed;travel=0;release=Mathf.Clamp01(value);Apply(); }
        void Motion(string n,out Vector3 pivot,out Vector3 axis,out float angle,out Vector3 shift)
        {
            pivot=Vector3.zero;axis=Vector3.right;angle=0;shift=Vector3.zero;
            if(n=="HoodMoving"){
                pivot=hoodPivot;angle=-62*travel;shift=new Vector3(0,.008f,.100f)*travel;
            } else if(n=="BootMoving"){
                pivot=bootPivot;angle=65*travel;shift=new Vector3(0,.012f,-.100f)*travel;
            } else if(n=="HoodRelease"){
                shift=Vector3.forward*(.025f*release);
            } else if(n.StartsWith("Door",StringComparison.Ordinal) && n.Length>6 && n[6]=='_'){
                bool left=n[5]=='L',front=n[4]=='F';float side=left?-1:1;
                pivot=new Vector3(side*.798f,.65f,front?.752f:-.347f);
                axis=Vector3.up;angle=-side*(front?64:61)*travel;
                if(pose==Pose.Removed && left){
                    pivot=new Vector3(-.80f,.75f,front?.24f:-.83f);
                    angle=171;shift=new Vector3(-1.32f,.08f,front?.29f:-.34f);
                }
            } else if(pose==Pose.Removed && n.StartsWith("LampFrontLInner",StringComparison.Ordinal)){
                pivot=new Vector3(-.457f,.731f,2.0f);
                axis=Vector3.up;angle=142;shift=new Vector3(-.19f,.08f,.44f);
            }
        }
        public Vector3 PosedPoint(string group,Vector3 rest)
        {
            Motion(group,out var pivot,out var axis,out var angle,out var shift);
            return pivot+Quaternion.AngleAxis(angle,axis)*(rest-pivot)+shift;
        }
        void Apply()
        {
            if(parts==null)return;
            foreach(var part in parts){
                var t=part.node;var parent=t.parent;
                Motion(t.name,out var pivot,out var axis,out var angle,out var shift);
                if(angle==0 && shift==Vector3.zero){t.SetLocalPositionAndRotation(part.rest,part.rotation);continue;}
                var rest=transform.InverseTransformPoint(parent.TransformPoint(part.rest));
                t.position=transform.TransformPoint(pivot+Quaternion.AngleAxis(angle,axis)*(rest-pivot)+shift);
                var spin=parent.worldToLocalMatrix.MultiplyVector(transform.TransformDirection(axis)).normalized*
                         Mathf.Sign(parent.localToWorldMatrix.determinant);
                t.localRotation=Quaternion.AngleAxis(angle,spin)*part.rotation;
            }
        }
    }
}
