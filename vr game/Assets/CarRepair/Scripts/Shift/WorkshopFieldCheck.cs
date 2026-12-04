using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace CarRepair
{
    /// <summary>Opt-in workshop measurements for PC XR or Android. No pose coordinates or device IDs are logged.</summary>
    public sealed class WorkshopFieldCheck : MonoBehaviour
    {
        readonly WorkshopXrTimings timing=new WorkshopXrTimings();
        WorkshopShift shift;
        string last;
        bool contactCheck;
        float nextStatus;
        FirstSedanJob trialRepair;
        int attempt, milestones;
        bool wasViewing;
        double previousTime, activeSeconds;

        public static void Attach(WorkshopShift owner)
        {
            var args=Environment.GetCommandLineArgs();
            bool check=Array.IndexOf(args,"-workshop-contact-check")>=0;
            bool record=Array.IndexOf(args,"-workshop-playtest")>=0;
#if UNITY_EDITOR
            record|=UnityEditor.SessionState.GetBool("CarRepair.RecordWorkshopXr",false);
#endif
            if(!check && !record) return;
            var field=owner.gameObject.AddComponent<WorkshopFieldCheck>();
            field.shift=owner;
            field.contactCheck=check;
        }

        IEnumerator Start()
        {
            // The Windows player strips render data differently from Play Mode. Probe its actual cooked colliders.
            yield return null;
            if(!contactCheck) yield break;
            bool pass=true;
            if (shift.ActiveJob is FirstSedanJob first)
            {
                var car=first.Car.Frame;
                bool Check(string pane,Vector3 anchor,Vector3 outward) {
                    var target=car.TransformPoint(anchor);var axis=car.TransformDirection(outward);
                    bool hit=first.Wash.TraceSpray(new Ray(target+axis*.70f,-axis),out var contact) && first.Wash.PaintContact(contact) &&
                        contact.collider.name=="Ashford wash paint: "+pane && Vector3.Distance(target,contact.point)<.15f;
                    Debug.Log($"Workshop standalone wash | {pane} | {hit}");
                    return hit;
                }
                pass &= Check("HoodMoving",new Vector3(-.20f,.92f,1.42f),Vector3.up);
                pass &= Check("Fixed",new Vector3(0,1.50f,-.4f),Vector3.up);
                pass &= Check("BootMoving",new Vector3(0,1.00f,-1.98f),Vector3.up);
                foreach(int side in new[]{-1,1})
                    foreach(bool front in new[]{true,false})
                        pass &= Check("Door"+(front?"F":"R")+(side<0?"L":"R")+"_Panel",
                            new Vector3(side*.84f,.70f,front?.26f:-.76f),Vector3.right*side);
            }
            else pass=false;
            foreach (int next in new[]{1,2})
            {
                shift.SetVerified(true);
                shift.HandOver();
                shift.BeginJob(next);
                yield return null;
                yield return null;
                pass=Probe(shift.Bay,next==1 ? "MarlinHatch bodywork":"CourierVan bodywork",Vector3.right) && pass;
            }
            Debug.Log("Workshop standalone contact check | "+(pass?"PASS":"FAIL"));
            Application.Quit(pass?0:2);
        }

        void LateUpdate()
        {
            if(contactCheck || !shift || !shift.Player) return;
            bool viewing=XRSettings.isDeviceActive && shift.Player.ViewingStation && !shift.Paused;
            SampleTrial(viewing,Time.realtimeSinceStartupAsDouble);
        }

        void SampleTrial(bool viewing,double now)
        {
            var current=shift.ActiveJob as FirstSedanJob;
            if(!ReferenceEquals(current,trialRepair))
            {
                trialRepair=current;
                milestones=0;
                activeSeconds=0;
                wasViewing=false;
                if(current!=null) attempt++;
            }
            if(current==null) return;
            if(viewing && wasViewing) activeSeconds+=now-previousTime;
            previousTime=now;
            wasViewing=viewing;
            if(!viewing) return;
            Milestone(0,true,"station in view");
            Milestone(1,current.Wash.GunHeld,"wash gun picked up");
            Milestone(2,current.Wash.WashCoverage>0,"first rinse");
            Milestone(3,current.Wash.Clean,"body washed");
            Milestone(4,current.HoodOpen,"hood lifted at car");
            Milestone(7,shift.Player.RatchetHeld,"ratchet picked up");
            Milestone(8,current.Engine.ShieldTight,"heat shield tightened");
            Milestone(9,current.Engine.FilterFitted,"air filter fitted");
            Milestone(10,current.Engine.LampTested,"headlamps tested");
            Milestone(5,current.Wiper.Complete,"installed wiper passed");
            Milestone(6,activeSeconds>=60,"first active minute elapsed");
        }

        void Milestone(int index,bool reached,string description)
        {
            int bit=1<<index;
            if(!reached || (milestones & bit)!=0) return;
            milestones|=bit;
            Debug.LogFormat("Workshop first repair | attempt {0} | {1:F2} active s | {2}",attempt,activeSeconds,description);
        }

        void OnApplicationPause(bool paused) { if(paused) wasViewing=false; }
        void OnApplicationFocus(bool focused) { if(!focused) wasViewing=false; }

        static bool Probe(Transform root,string panel,Vector3 axis)
        {
            Physics.SyncTransforms();
            int near=0,far=0;
            MeshCollider primary=null;
            var panels=new List<MeshCollider>();
            foreach(var surface in root.GetComponentsInChildren<WorkshopToolSurface>())
            {
                if(!surface.TryGetComponent<MeshCollider>(out var skin)) continue;
                string owner=surface.transform.parent.name;
                if(owner==panel) { primary=skin; panels.Add(skin); }
                // The sedan's closed side skin is shared by the fixed shell and four separately mounted doors.
                else if(panel=="BodyShell" && (owner=="Door_FL" || owner=="Door_FR" || owner=="Door_RL" || owner=="Door_RR"))
                    panels.Add(skin);
            }
            if(primary)
            {
                var b=primary.bounds;
                var offset=axis*(Vector3.Dot(axis,b.extents)+.5f);
                float range=2f*offset.magnitude;
                foreach(float t in new[]{-.16f,0,.16f})
                {
                    var middle=b.center+Vector3.forward*(b.size.z*t);
                    var fromNear=new Ray(middle+offset,-axis);
                    var fromFar=new Ray(middle-offset,axis);
                    if(panels.Exists(skin=>skin.Raycast(fromNear,out _,range))) near++;
                    if(panels.Exists(skin=>skin.Raycast(fromFar,out _,range))) far++;
                }
            }
            Debug.Log($"Workshop field | {panel} tool contact | positive {near}/3 | negative {far}/3");
            return near>0 && (axis==Vector3.up || far>0);
        }

        void Update()
        {
            if(!shift || !shift.Player) return;
            var player=shift.Player;
            if(Time.unscaledTime>=nextStatus)
            {
                nextStatus=Time.unscaledTime+.4f;
                string state=shift.Station+" | "+shift.Objective+" | XR "+XRSettings.isDeviceActive+
                    " | left "+player.HandOperational(player.LeftHand)+" | right "+player.HandOperational(player.RightHand)+
                    " | paused "+shift.Paused+" | "+shift.View;
                if(last!=state) { Debug.Log("Workshop field | "+state); last=state; }
            }
            if(!contactCheck) timing.Sample(shift);
        }
    }
}
