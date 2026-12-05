using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace CarRepair
{
    /// <summary>Clips the final XRI grip pose. Each probe sweeps continuously, including the arc of a wrist turn.</summary>
    public sealed class WorkshopToolContact : XRBaseGrabTransformer
    {
        struct Probe
        {
            public Vector3 center;
            public float radius;
            public Probe(float x,float y,float z,float r) { center=new Vector3(x,y,z); radius=r; }
        }

        // Rounded grip, square drive shaft, gear housing, reversing pawl and socket face.
        // Interrupted strokes read the stopped tool transform, even if the real hand keeps moving.
        static readonly Probe[] ratchet =
        {
            new Probe(0,0,-.044f,.0188f),new Probe(0,0,-.026f,.019f),new Probe(0,0,-.009f,.019f),
            new Probe(0,0,.009f,.019f),new Probe(0,0,.026f,.019f),new Probe(0,0,.046f,.019f),
            new Probe(0,0,.062f,.012f),new Probe(0,0,.077f,.012f),new Probe(0,0,.092f,.012f),
            new Probe(0,0,.107f,.012f),new Probe(0,0,.121f,.013f),
            new Probe(-.015f,0,.133f,.014f),new Probe(.015f,0,.133f,.014f),
            new Probe(0,0,.148f,.014f),new Probe(0,.018f,.123f,.014f),
            new Probe(0,-.015f,.133f,.016f),new Probe(0,-.029f,.133f,.0165f),
            new Probe(-.010f,-.036f,.133f,.010f),new Probe(.010f,-.036f,.133f,.010f),
            new Probe(0,-.036f,.143f,.010f),new Probe(0,-.036f,.123f,.010f)
        };
        static readonly Probe[] lamp =
        {
            new Probe(0,0,-.044f,.021f),new Probe(0,0,-.024f,.023f),new Probe(0,0,0,.023f),
            new Probe(0,0,.023f,.023f),new Probe(0,0,.045f,.024f),new Probe(0,0,.061f,.029f),
            new Probe(0,0,.073f,.025f)
        };
        // Wash gun grip, housing, guard, barrel and fan nozzle, in the original grip space.
        static readonly Probe[] sprayer =
        {
            new Probe(0,-.037f,0,.044f),new Probe(0,0,0,.045f),
            new Probe(0,.056f,-.028f,.024f),new Probe(0,.056f,-.005f,.024f),
            new Probe(0,.056f,.018f,.024f),new Probe(0,.056f,.041f,.024f),
            new Probe(0,.056f,.064f,.024f),new Probe(0,.056f,.087f,.024f),
            new Probe(0,-.024f,.037f,.013f),new Probe(0,-.024f,.061f,.013f),
            new Probe(0,.007f,.079f,.015f),new Probe(0,.032f,.083f,.015f),
            new Probe(0,.057f,.104f,.013f),new Probe(0,.057f,.124f,.013f),
            new Probe(0,.057f,.144f,.013f),new Probe(0,.057f,.164f,.013f),
            new Probe(0,.057f,.184f,.013f),new Probe(0,.057f,.204f,.013f),
            new Probe(0,.057f,.224f,.013f),new Probe(0,.057f,.244f,.013f),
            new Probe(0,.057f,.260f,.019f),new Probe(0,.057f,.279f,.019f)
        };
        const float Skin=.0015f;
        static readonly HashSet<WorkshopToolContact> active = new HashSet<WorkshopToolContact>();
        readonly RaycastHit[] hits=new RaycastHit[24];
        readonly Collider[] neighbours=new Collider[32];
        SphereCollider penetrationProbe;
        Probe[] probes;
        float contactReach=.21f;
        Pose last;
        Vector3 lastBlockedNormal;
        float nextPulse, stuckTime, lastPhysicalBlock=float.NegativeInfinity;
        XRGrabInteractable ownerGrab;
        internal bool RecentPhysicalContact => Time.unscaledTime-lastPhysicalBlock<.14f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActive() => active.Clear();
        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        internal static void OnRigRotated(Vector3 pivot, float yawDegrees)
        {
            var delta = Quaternion.AngleAxis(yawDegrees, Vector3.up);
            foreach (var item in active)
            {
                if (!item || !item.ownerGrab || !item.ownerGrab.isSelected) continue;
                item.last.position = pivot + delta * (item.last.position - pivot);
                item.last.rotation = delta * item.last.rotation;
                item.stuckTime = 0f;
                if (Mathf.Abs(yawDegrees) >= 15f) item.ReleaseLocalSeat();
                // Keep the physical transform synced with the rotated frame so sprayers sweep cleanly.
                item.ownerGrab.transform.SetPositionAndRotation(item.last.position, item.last.rotation);
            }
        }
        WorkshopPlayer player;
        Transform localRequest,localHead;
        int localFrame=-10;
        bool localLoosen;
        float retryLocalAt,localRawYaw,localAppliedYaw;
        Vector3 localSeat,localClearanceCenter;
        Quaternion localBasis;
        static readonly float[] SeatHeights={.008f,.016f,.024f,.032f};
        static readonly float[] SeatYaws={0f,15f,-15f,30f,-30f,45f,-45f,60f,-60f};
        internal const float LocalCapture=.082f;

        internal bool IsLocallySeated(Transform head) => localHead && localHead==head &&
            localRequest==head && Time.frameCount-localFrame<=1;

        internal void RequestLocalSeat(Transform head,bool loosen)
        {
            if(localRequest!=head || localLoosen!=loosen)
            {
                localHead=null;
                retryLocalAt=0;
            }
            localRequest=head;
            localLoosen=loosen;
            localFrame=Time.frameCount;
        }

        internal void ReleaseLocalSeat()
        {
            localRequest=localHead=null;
            retryLocalAt=0;
        }
        protected override RegistrationMode registrationMode => RegistrationMode.None;

        public static void Install(WorkshopGrab grab,WorkshopPlayer player,bool isRatchet)
        {
            grab.attachEaseInTime=0;
            grab.movementType=XRBaseInteractable.MovementType.Instantaneous;
            Install(grab,player,isRatchet ? ratchet : lamp);
        }

        internal static void InstallSprayer(WorkshopGrab grab,WorkshopPlayer player) =>
            Install(grab,player,sprayer);

        static void Install(WorkshopGrab grab,WorkshopPlayer player,Probe[] shape)
        {
            grab.addDefaultGrabTransformers=false;
            var native=grab.gameObject.AddComponent<XRGeneralGrabTransformer>();
            var contact=grab.gameObject.AddComponent<WorkshopToolContact>();
            contact.ownerGrab=grab;
            contact.player=player;
            contact.probes=shape;
            if (shape==sprayer)
                foreach (var probe in shape)
                    contact.contactReach=Mathf.Max(contact.contactReach,probe.center.magnitude+probe.radius);
            var query=WorkshopProps.Node(grab.transform,"Tool clearance query",Vector3.zero);
            query.layer=2;
            contact.penetrationProbe=query.AddComponent<SphereCollider>();
            // ComputePenetration needs a live PhysX shape. A trigger on Ignore Raycast exerts no force
            // and never becomes a grip target. Only registered workshop surfaces enter the solver.
            contact.penetrationProbe.isTrigger=true;
            grab.AddSingleGrabTransformer(native);
            grab.AddSingleGrabTransformer(contact);
        }

        public override void OnGrab(XRGrabInteractable grab)
        {
            ownerGrab=grab;
            last=new Pose(grab.transform.position,grab.transform.rotation);
            nextPulse=0;
            stuckTime=0;
            lastBlockedNormal=Vector3.zero;
            lastPhysicalBlock=float.NegativeInfinity;
            ReleaseLocalSeat();
        }

        public override void Process(XRGrabInteractable grab,XRInteractionUpdateOrder.UpdatePhase phase,
            ref Pose targetPose,ref Vector3 localScale)
        {
            if (!grab.isSelected || probes==null) return;
            var desired=targetPose;
            // The washer stays kinematic. Sweep from its applied pose, since several
            // controller samples can arrive before the next physics step moves it.
            if (probes==sprayer) last=new Pose(grab.transform.position,grab.transform.rotation);
            bool local=probes==ratchet && localRequest && Time.frameCount-localFrame<=1;
            if(!local) ReleaseLocalSeat();
            if(local && !player.PanelOpen && !player.Suspended)
            {
                var tip=grab.transform.InverseTransformPoint(player.RatchetTip.position);
                if(TryLocalSocket(desired,tip,out var constrained))
                {
                    last=constrained;
                    targetPose=last;
                    return;
                }
            }
            else if (probes==ratchet && player.SeatedHead) SeatSocket(grab,player.SeatedHead,ref desired);
            // A belt or moving hood may already overlap a held tool by a few millimeters. Clear that
            // contact on its shortest exit before sweeping; a zero-distance cast has no usable normal.
            SeparateInitialContact(ref last);
            float angle=Quaternion.Angle(last.rotation,desired.rotation);
            if ((last.position-desired.position).sqrMagnitude<1e-12f && angle<.001f) { targetPose=last; return; }
            // Some imported body panels are thin sheets. Use both sides, including the inside of an opened bonnet.
            bool previous=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                bool blocked=Advance(ref last,desired,out var normal);
                if (blocked)
                {
                    lastPhysicalBlock=Time.unscaledTime;
                    if (normal.sqrMagnitude>.01f) lastBlockedNormal=normal;
                    // Slide along the struck panel while the controller moves laterally over its edge.
                    Vector3 along=Vector3.ProjectOnPlane(desired.position-last.position,normal);
                    if (along.sqrMagnitude>Skin*Skin)
                        Advance(ref last,new Pose(last.position+along,last.rotation),out _);
                    // Allow pure wrist rotation when clear so twisting near a panel does not lock the tool.
                    if (Quaternion.Angle(last.rotation,desired.rotation)>.25f)
                        Advance(ref last,new Pose(last.position,desired.rotation),out _);

                    // Anti-stuck escape: if a thin panel/lip wedges a held tool while the real hand has
                    // pulled away into clear open space visible from the headset, recover smoothly instead
                    // of trapping the tool forever. Real pushes through solid benches/doors stay blocked
                    // because the head-to-hand line crosses the WorkshopToolSurface.
                    float gap=Vector3.Distance(last.position,desired.position);
                    if (gap>.24f)
                    {
                        stuckTime+=Time.unscaledDeltaTime;
                        bool pullingAway=lastBlockedNormal.sqrMagnitude>.01f &&
                            Vector3.Dot(desired.position-last.position,lastBlockedNormal)>.08f;
                        if ((pullingAway && stuckTime>=.14f) || stuckTime>=.28f)
                        {
                            if (IsDesiredSafeOpenSpace(desired))
                            {
                                last=desired;
                                stuckTime=0f;
                            }
                        }
                    }
                    else stuckTime=0f;

                    if (Time.unscaledTime>=nextPulse)
                    {
                        player.Pulse(grab.firstInteractorSelecting.transform,.13f,.024f);
                        nextPulse=Time.unscaledTime+.30f;
                    }
                }
                else stuckTime=0f;
                targetPose=last;
            }
            finally { Physics.queriesHitBackfaces=previous; }
        }

        bool TryLocalSocket(Pose raw,Vector3 tip,out Pose constrained)
        {
            constrained=last;
            var head=localRequest;
            var up=head.parent.up;
            var face=head.position;
            var delta=raw.position+raw.rotation*tip-(face+up*.008f);
            if(delta.sqrMagnitude>LocalCapture*LocalCapture || Vector3.Dot(delta,up)<-.021f ||
                Vector3.Dot(raw.rotation*Vector3.up,up)<.77f)
            {
                localHead=null;
                return false;
            }
            var straight=Quaternion.FromToRotation(raw.rotation*Vector3.up,up)*raw.rotation;
            var f=Vector3.ProjectOnPlane(head.parent.forward,up).normalized;
            if(f.sqrMagnitude<.5f) f=Vector3.ProjectOnPlane(head.forward,up).normalized;
            float rawYaw=Vector3.SignedAngle(f,straight*Vector3.forward,up);
            if(localHead!=head || (localClearanceCenter-face).sqrMagnitude>.000025f)
            {
                localHead=null;
                if(Time.unscaledTime<retryLocalAt) return false;
                retryLocalAt=Time.unscaledTime+.10f;
                if((last.position+last.rotation*tip-face).sqrMagnitude>.11f*.11f) return false;
                return TryCapture(head,face,up,straight,rawYaw,tip,out constrained);
            }

            // While docked, every rendered step pivots around the socket itself.
            // Never apply the free-tool depenetration/slide a second time.
            float goal=Mathf.Clamp(Mathf.DeltaAngle(localRawYaw,rawYaw),-72f,72f);
            float change=goal-localAppliedYaw;
            int increments=Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(change)/2.5f));
            float from=localAppliedYaw;
            int count=SeatObstacles(localSeat);
            if(!PoseClear(last,count))
            {
                localHead=null;
                return false;
            }
            for(int i=1;i<=increments;i++)
            {
                float yaw=from+change*i/increments;
                var test=SeatPose(localSeat,Quaternion.AngleAxis(yaw,up)*localBasis,tip);
                if(!PoseClear(test,count)) { lastPhysicalBlock=Time.unscaledTime; break; }
                localAppliedYaw=yaw;
                constrained=test;
            }
            return true;
        }

        bool TryCapture(Transform head,Vector3 face,Vector3 up,Quaternion straight,float rawYaw,Vector3 tip,out Pose chosen)
        {
            chosen=last;
            bool old=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                int count=SeatObstacles(face);
                float direction=localLoosen?-1f:1f;
                foreach(float height in SeatHeights)
                    foreach(float yaw in SeatYaws)
                    {
                        var basis=Quaternion.AngleAxis(yaw,up)*straight;
                        var center=face+up*height;
                        var candidate=SeatPose(center,basis,tip);
                        if(!PoseClear(candidate,count) ||
                            !ArcClear(center,basis,tip,up,12f*direction,count)) continue;
                        var path=last;
                        if(Advance(ref path,candidate,out _))
                        {
                            // A straight chord can strike a fender. Only accept an
                            // alternate if both legs plus the final down-step are clear.
                            path=last;
                            var liftAtLast=new Pose(last.position+up*.06f,last.rotation);
                            var overSeat=new Pose(candidate.position+up*.06f,candidate.rotation);
                            if(Advance(ref path,liftAtLast,out _) ||
                                Advance(ref path,overSeat,out _) ||
                                Advance(ref path,candidate,out _)) continue;
                        }
                        localHead=head;
                        localClearanceCenter=face;
                        localSeat=center;
                        localBasis=basis;
                        localRawYaw=rawYaw;
                        localAppliedYaw=0;
                        chosen=candidate;
                        return true;
                    }
                return false;
            }
            finally { Physics.queriesHitBackfaces=old; }
        }

        int SeatObstacles(Vector3 center) => Physics.OverlapSphereNonAlloc(center,.25f,neighbours,
            WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);

        bool IsDesiredSafeOpenSpace(Pose desired)
        {
            if (!player || !player.Head) return false;
            // Ensure the player's actual hand target is not buried inside any workshop surface.
            int nearCount = Physics.OverlapSphereNonAlloc(desired.position, contactReach, neighbours,
                WorkshopToolSurface.Mask, QueryTriggerInteraction.Collide);
            if (nearCount > 0 && !PoseClear(desired, nearCount)) return false;
            // Ensure unobstructed line-of-sight from the player's head to the desired hand pose,
            // so intentional pushes through a tabletop, hood, or car door remain physically stopped.
            Vector3 eye = player.Head.position;
            Vector3 delta = desired.position - eye;
            float dist = delta.magnitude;
            if (dist > .04f)
            {
                int hitCount = Physics.RaycastNonAlloc(eye, delta / dist, hits, dist,
                    WorkshopToolSurface.Mask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < hitCount; i++)
                    if (WorkshopToolSurface.Contains(hits[i].collider)) return false;
            }
            return true;
        }

        bool PoseClear(Pose pose,int count)
        {
            for(int i=0;i<count;i++)
            {
                var obstacle=neighbours[i];
                if(!WorkshopToolSurface.Contains(obstacle)) continue;
                var bounds=obstacle.bounds;
                foreach(var probe in probes)
                {
                    var center=pose.position+pose.rotation*probe.center;
                    if(bounds.SqrDistance(center)>=probe.radius*probe.radius) continue;
                    if(Separation(center,probe.radius,obstacle,out _,out var depth) && depth>.00025f)
                        return false;
                }
            }
            return true;
        }

        bool ArcClear(Vector3 center,Quaternion basis,Vector3 tip,Vector3 up,float arc,int count)
        {
            for(int i=1;i<=5;i++)
                if(!PoseClear(SeatPose(center,Quaternion.AngleAxis(arc*i/5f,up)*basis,tip),count)) return false;
            return true;
        }

        static Pose SeatPose(Vector3 center,Quaternion rotation,Vector3 tip) =>
            new Pose(center-rotation*tip,rotation);

        void SeatSocket(XRGrabInteractable grab,Transform head,ref Pose desired)
        {
            // Use the raw controller target for withdrawal. The constrained transform stays on the bolt.
            Vector3 localTip=grab.transform.InverseTransformPoint(player.RatchetTip.position);
            Vector3 up=head.parent.up;
            Vector3 seat=head.position+up*.008f;
            Vector3 offset=desired.position+desired.rotation*localTip-seat;
            if (offset.sqrMagnitude>.059f*.059f || Vector3.Dot(offset,up)<-.025f ||
                Vector3.Dot(desired.rotation*Vector3.up,up)<.77f) return;
            desired.rotation=Quaternion.FromToRotation(desired.rotation*Vector3.up,up)*desired.rotation;
            desired.position=seat-desired.rotation*localTip;
            // The regular tool sweep still resolves body and tabletop contact after this adjustment.
        }

        void SeparateInitialContact(ref Pose pose)
        {
            int count=Physics.OverlapSphereNonAlloc(pose.position,contactReach,neighbours,WorkshopToolSurface.Mask,
                QueryTriggerInteraction.Collide);
            if (count==0) return;
            for (int pass=0;pass<6;pass++)
            {
                float deepest=.00005f;
                Vector3 correction=Vector3.zero;
                for (int i=0;i<count;i++)
                {
                    Collider obstacle=neighbours[i];
                    if (!WorkshopToolSurface.Contains(obstacle)) continue;
                    var bounds=obstacle.bounds;
                    foreach (var p in probes)
                    {
                        Vector3 center=pose.position+pose.rotation*p.center;
                        if (bounds.SqrDistance(center)>p.radius*p.radius) continue;
                        if (!Separation(center,p.radius,obstacle,out var outward,out float depth) || depth<=deepest) continue;
                        deepest=depth;
                        correction=outward*(depth+Skin);
                    }
                }
                if (correction==Vector3.zero) return;
                pose.position+=correction;
            }
        }

        bool Separation(Vector3 center,float radius,Collider obstacle,out Vector3 outward,out float depth)
        {
            if (obstacle is BoxCollider box)
            {
                Vector3 offset=center-box.ClosestPoint(center);
                float distance=offset.magnitude;
                if (distance>.000001f)
                {
                    outward=offset/distance;
                    depth=radius-distance;
                    return depth>0;
                }
                // Inside the prism, ClosestPoint returns the query point. Pick the nearer actual face.
                Vector3 local=box.transform.InverseTransformPoint(center)-box.center;
                Vector3 scale=box.transform.lossyScale;
                int axis=0;
                float min=float.PositiveInfinity;
                for(int i=0;i<3;i++)
                {
                    float gap=(box.size[i]*.5f-Mathf.Abs(local[i]))*Mathf.Abs(scale[i]);
                    if(gap<min){ min=gap; axis=i; }
                }
                Vector3 direction=Vector3.zero;
                direction[axis]=Mathf.Sign(local[axis]*scale[axis]);
                outward=box.transform.TransformDirection(direction).normalized;
                depth=radius+min;
                return true;
            }
            penetrationProbe.radius=radius;
            return Physics.ComputePenetration(penetrationProbe,center,Quaternion.identity,obstacle,
                obstacle.transform.position,obstacle.transform.rotation,out outward,out depth);
        }

        bool Advance(ref Pose safe,Pose goal,out Vector3 normal)
        {
            normal=Vector3.zero;
            Pose start=safe;
            // At a 16 cm tip radius a 7-degree chord misses the arc by less than .3 mm.
            int steps=Mathf.Max(1,Mathf.CeilToInt(Quaternion.Angle(start.rotation,goal.rotation)/7f));
            for (int n=1;n<=steps;n++)
            {
                var end=Interpolate(start,goal,(float)n/steps);
                float fraction=1;
                foreach (var p in probes)
                {
                    Vector3 origin=safe.position+safe.rotation*p.center;
                    Vector3 delta=end.position+end.rotation*p.center-origin;
                    float length=delta.magnitude;
                    if(length<.000002f) continue;
                    Vector3 direction=delta/length;
                    int count=Physics.SphereCastNonAlloc(origin,p.radius,direction,hits,length+Skin,
                        WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                    for(int i=0;i<count;i++)
                    {
                        var h=hits[i];
                        if(!WorkshopToolSurface.Contains(h.collider)) continue;
                        float facing=Vector3.Dot(direction,h.normal);
                        // A double-sided baked door can report its inward normal even
                        // on an exterior sweep. Keep the washer on the approach side.
                        if(probes==sprayer ? Mathf.Abs(facing)<.0001f : facing>=-.0001f) continue;
                        float f=Mathf.Clamp01((h.distance-Skin)/length);
                        if(f>=fraction) continue;
                        fraction=f;
                        normal=probes==sprayer && facing>0f ? -h.normal : h.normal;
                    }
                }
                safe=Interpolate(safe,end,fraction);
                if(fraction<1f) return true;
            }
            return false;
        }

        static Pose Interpolate(Pose a,Pose b,float t) =>
            new Pose(Vector3.LerpUnclamped(a.position,b.position,t),Quaternion.SlerpUnclamped(a.rotation,b.rotation,t));
    }
}
