using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>Projects grip, motion and fit cues onto the actual tools and receiving fixtures.</summary>
    public sealed class WorkshopVisualGuide : MonoBehaviour
    {
        const float BoreCenter = .102f;
        const float PulseDuration = .75f;
        WorkshopShift shift;
        WorkshopJob previousJob;
        Transform root, sourceFrame, ghost, motion, route, success, lastFocus, lastDestination;
        Transform[] routeDots;
        LineRenderer leftJaw, rightJaw, quietRing, landingRing, handleGuide, path, arrow, travelGrip, pulseRing;
        Material amber, cyan, accepted;
        bool observing, previousValidated, previousGuided;
        BracketLoadRig firstRig;
        float watchedFoot;
        ServiceStation previousStation;
        float pulseStarted = -10f;
        Transform pulseAnchor;
        Vector3 pulsePosition;
        Quaternion pulseRotation;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            if (root) return;
            root = Frame(transform,"Object guidance");
            amber = Ink(new Color32(255,174,68,255));
            cyan = Ink(new Color32(102,216,245,255));
            accepted = Ink(new Color32(130,239,136,255));
            sourceFrame = Frame(root,"Active grip");
            leftJaw = Stroke(sourceFrame,"Left grip edge",amber,.0035f);
            rightJaw = Stroke(sourceFrame,"Right grip edge",amber,.0035f);
            quietRing = Stroke(sourceFrame,"Observation ring",amber,.0024f);
            Circle(quietRing,.034f,false);

            ghost = Frame(root,"Bracket landing outline");
            var ghostStrokes = new[] { Stroke(ghost,"Original part silhouette",cyan,.0028f),
                Stroke(ghost,"First bore",cyan,.0028f),Stroke(ghost,"Second bore",cyan,.0028f) };
            BracketOutline(ghostStrokes[0]);
            for (int i=0;i<2;i++)
            {
                ghostStrokes[i+1].transform.localPosition = Vector3.right*(i==0 ? -BoreCenter : BoreCenter);
                Circle(ghostStrokes[i+1],.015f,true);
            }
            landingRing=Stroke(root,"Next tool socket",cyan,.0024f);
            Circle(landingRing,.026f,true);
            handleGuide=Stroke(root,"Ratchet handle alignment",cyan,.0028f);
            handleGuide.positionCount=2;
            handleGuide.useWorldSpace=true;
            motion=Frame(root,"Suggested movement");
            path=Stroke(motion,"Travel arc",amber,.0027f);
            arrow=Stroke(motion,"Travel direction",amber,.0037f);
            travelGrip=Stroke(motion,"Moving grip silhouette",amber,.0028f);
            route=Frame(root,"Placement direction");
            routeDots=new Transform[3];
            for(int i=0;i<routeDots.Length;i++)
            {
                var dot=Stroke(route,"Route mark",cyan,.0045f);
                dot.positionCount=2;
                dot.SetPosition(0,new Vector3(0,0,-.004f));
                dot.SetPosition(1,new Vector3(0,0,.004f));
                routeDots[i]=dot.transform;
            }
            success=Frame(root,"Accepted fit");
            pulseRing=Stroke(success,"Verified contact",accepted,.0032f);
            Circle(pulseRing,1f,true);
            Hide();
        }

        static Transform Frame(Transform parent,string name) => WorkshopProps.Node(parent,name,Vector3.zero).transform;

        static Material Ink(Color tint)
        {
            var stock=Resources.Load<Material>("WorkshopDisplayInk");
            var ink=stock ? new Material(stock) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            if(ink.HasProperty("_BaseColor")) ink.SetColor("_BaseColor",tint);
            if(ink.HasProperty("_Color")) ink.SetColor("_Color",tint);
            return ink;
        }

        static LineRenderer Stroke(Transform parent,string name,Material ink,float width)
        {
            var line=Frame(parent,name).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace=false;
            line.sharedMaterial=ink;
            line.widthMultiplier=width;
            line.numCapVertices=3;
            line.numCornerVertices=2;
            line.shadowCastingMode=ShadowCastingMode.Off;
            line.receiveShadows=false;
            line.generateLightingData=false;
            return line;
        }

        static void Circle(LineRenderer line,float radius,bool flat)
        {
            line.loop=true;
            line.positionCount=32;
            for(int i=0;i<line.positionCount;i++)
            {
                float a=2f*Mathf.PI*i/line.positionCount;
                float c=Mathf.Cos(a)*radius, s=Mathf.Sin(a)*radius;
                line.SetPosition(i,flat ? new Vector3(c,0,s) : new Vector3(c,s,0));
            }
        }

        static void BracketOutline(LineRenderer line)
        {
            // The waist joins two stamped circular ears, with through-holes at the fixture's real pin spacing.
            const int segments=20;
            line.loop=true;
            line.positionCount=(segments+1)*2;
            for(int end=0;end<2;end++)
                for(int i=0;i<=segments;i++)
                {
                    float a=Mathf.Lerp(150f,-150f,i/(float)segments)*Mathf.Deg2Rad;
                    float sign=end==0 ? 1f : -1f;
                    line.SetPosition(end*(segments+1)+i,
                        new Vector3(sign*(BoreCenter+.027f*Mathf.Cos(a)),0,sign*.027f*Mathf.Sin(a)));
                }
        }

        void LateUpdate()
        {
            if(!root) return;
            if(!shift || shift.View!=WorkshopShift.Page.Work || !shift.Tips || shift.Paused || !shift.ActiveJob)
            {
                if (observing || root.gameObject.activeSelf) Hide();
                return;
            }
            var job=shift.ActiveJob;
            bool guided=job.TryLesson(out var lesson);
            var focus=guided ? lesson.Focus : job.ObservationTarget;
            var destination=guided ? lesson.Destination : null;
            var head=shift.Player ? shift.Player.Head : null;
            bool watchingFault=false;
            if (job is BracketJob bracket && bracket.LoadRig)
            {
                var rig=bracket.LoadRig;
                if (rig!=firstRig) { firstRig=rig; watchedFoot=0; }
                if (bracket.ShowingInitialFault && watchedFoot<.85f && head)
                {
                    focus=rig.MovingFoot;
                    destination=null;
                    watchingFault=true;
                    if (shift.Player.ViewingStation && Vector3.Dot(head.forward,(focus.position-head.position).normalized)>.83f)
                        watchedFoot+=Time.unscaledDeltaTime;
                }
                else if (!bracket.ShowingInitialFault) watchedFoot=.85f;
            }
            bool carrying=focus && focus.TryGetComponent<WorkshopGrab>(out var held) && held.Held;
            // A second bracket superimposed on the one already in the vise reads as another loose part.
            if (lesson.PreviewBracket && !carrying) destination=null;
            bool continuous=observing && previousJob==job && previousStation==shift.Station && previousGuided==guided;
            if(guided && continuous && lesson.Validated && !previousValidated)
            {
                pulseAnchor=lastDestination ? lastDestination : lastFocus;
                if(pulseAnchor)
                {
                    pulsePosition=pulseAnchor.position;
                    pulseRotation=pulseAnchor.rotation;
                    pulseStarted=Time.unscaledTime;
                }
            }
            if(!continuous) pulseStarted=-10f;
            previousJob=job;
            previousStation=shift.Station;
            previousGuided=guided;
            observing=true;
            previousValidated=guided && lesson.Validated;
            lastFocus=focus;
            lastDestination=destination;

            bool pulse=Time.unscaledTime-pulseStarted<PulseDuration;
            Active(root,focus || destination || pulse);
            if(!root.gameObject.activeSelf) return;
            bool footprint=destination && destination.gameObject.activeInHierarchy && lesson.PreviewBracket;
            bool showGrip=focus && focus.gameObject.activeInHierarchy && !footprint;
            bool quiet=watchingFault || !guided || lesson.Tag=="LOAD TEST" || lesson.Tag=="TO CAR" || lesson.Tag=="OPEN HOOD" || lesson.Tag=="TURN";
            Active(sourceFrame,showGrip);
            if(showGrip) MarkSource(focus,head,quiet);
            bool atVise=footprint && job is BracketJob viseJob && viseJob.ShowingViseRelease(destination);
            Active(ghost,footprint && !atVise && Vector3.Distance(focus.position,destination.position)>.042f);
            if(footprint)
                ghost.SetPositionAndRotation(destination.position+destination.up*.010f,destination.rotation);
            bool showSocket=destination && !footprint && destination!=focus && destination.gameObject.activeInHierarchy;
            bool aimRatchet=guided && lesson.Tag=="TURN" && focus && head && shift.Player.RatchetHeld &&
                Vector3.Distance(shift.Player.RatchetTip.position,focus.position+focus.up*.019f)>.06f;
            Active(landingRing.transform,showSocket || aimRatchet);
            if(showSocket) landingRing.transform.SetPositionAndRotation(destination.position+destination.up*.023f,destination.rotation);
            Active(handleGuide.transform,aimRatchet);
            if(aimRatchet)
            {
                var seat=focus.position+focus.up*.053f;
                var axis=SocketFastener.HandleDirection(focus,shift.Bay.position,head.position);
                var handle=Quaternion.AngleAxis(-19f,focus.up)*axis;
                landingRing.transform.SetPositionAndRotation(seat,focus.rotation);
                handleGuide.SetPosition(0,seat+handle*.028f);
                handleGuide.SetPosition(1,seat+handle*.135f);
            }
            ShowMotion(job,lesson,focus,head,guided);
            ShowRoute(focus,atVise ? null : destination,head);
            Active(success,pulse);
            if(pulse) DrawAcceptance();
        }

        void MarkSource(Transform focus,Transform head,bool quiet)
        {
            Vector3 center=focus.position;
            Vector3 half=new Vector3(.04f,.022f,.022f);
            if(focus.TryGetComponent<BoxCollider>(out var box))
            {
                center=focus.TransformPoint(box.center);
                var size=Vector3.Scale(box.size,focus.lossyScale);
                half=new Vector3(Mathf.Abs(size.x),Mathf.Abs(size.y),Mathf.Abs(size.z))*.5f;
            }
            var facing=head ? head.position-center : -focus.forward;
            if(facing.sqrMagnitude<.0001f) facing=-focus.forward;
            facing.Normalize();
            var side=Vector3.ProjectOnPlane(focus.right,facing);
            if(side.sqrMagnitude<.07f) side=Vector3.ProjectOnPlane(head ? head.right : Vector3.right,facing);
            if(side.sqrMagnitude<.0001f) side=Vector3.Cross(facing,Vector3.up);
            if(side.sqrMagnitude<.0001f) side=Vector3.right;
            side.Normalize();
            var up=Vector3.Cross(facing,side);
            float width=Mathf.Clamp(BoxExtent(focus,half,side)+.006f,.026f,.145f);
            float height=Mathf.Clamp(BoxExtent(focus,half,up)+.005f,.018f,.060f);
            float standoff=Mathf.Clamp(BoxExtent(focus,half,facing)+.003f,.007f,.065f);
            sourceFrame.SetPositionAndRotation(center+facing*standoff,Quaternion.LookRotation(facing,up));
            bool nearEye=head && Vector3.Distance(head.position,center)<.24f;
            float ink=nearEye ? .0021f : .0035f;
            leftJaw.widthMultiplier=rightJaw.widthMultiplier=ink;
            quietRing.enabled=quiet;
            leftJaw.enabled=rightJaw.enabled=!quiet;
            if(quiet) return;
            if(!nearEye) width+=.0025f*(1f+Mathf.Cos(Time.unscaledTime*3.4f));
            SetJaw(leftJaw,-1,width,height);
            SetJaw(rightJaw,1,width,height);
        }

        static float BoxExtent(Transform t,Vector3 half,Vector3 worldAxis)
        {
            return Mathf.Abs(Vector3.Dot(t.right,worldAxis))*half.x+
                Mathf.Abs(Vector3.Dot(t.up,worldAxis))*half.y+
                Mathf.Abs(Vector3.Dot(t.forward,worldAxis))*half.z;
        }

        static void SetJaw(LineRenderer jaw,int side,float width,float height)
        {
            float bend=Mathf.Min(.012f,width*.3f);
            jaw.positionCount=4;
            jaw.SetPosition(0,new Vector3(side*(width-bend),height,0));
            jaw.SetPosition(1,new Vector3(side*width,height*.60f,0));
            jaw.SetPosition(2,new Vector3(side*width,-height*.60f,0));
            jaw.SetPosition(3,new Vector3(side*(width-bend),-height,0));
        }

        void ShowMotion(WorkshopJob job,WorkshopLesson lesson,Transform focus,Transform head,bool guided)
        {
            bool pull=guided && focus && lesson.Tag=="GRIP + PULL";
            bool rotate=guided && focus && lesson.Tag=="TURN";
            bool rock=guided && focus && lesson.Tag=="ROCK TO TEST";
            bool tap=guided && focus && (lesson.Tag=="TO CAR" || lesson.Tag=="OPEN HOOD");
            Active(motion,pull||rotate||rock||tap);
            if(!motion.gameObject.activeSelf) return;
            Vector3 d=tap ? -focus.up*.048f : job.HintTravel;
            var center=focus.position;
            bool approaching=false;
            if (rotate && shift.Player.RatchetHeld)
            {
                var tip=shift.Player.RatchetTip;
                var bolt=focus.position + focus.up*.019f;
                if ((tip.position-bolt).sqrMagnitude>.06f*.06f)
                {
                    var body=shift.Sedan.GetComponent<BoxCollider>().bounds;
                    float aboveFender=bolt.y+.34f;
                    bool outside=Mathf.Abs(tip.position.x-body.center.x)>body.extents.x*.72f;
                    bool overBolt=Vector3.ProjectOnPlane(tip.position-bolt,Vector3.up).sqrMagnitude<.065f*.065f;
                    var next=bolt;
                    if (outside && tip.position.y<aboveFender-.025f) next=new Vector3(tip.position.x,aboveFender,tip.position.z);
                    else if (!overBolt && tip.position.y>bolt.y+.15f) next.y=tip.position.y;
                    d=next-tip.position;
                    center=tip.position;
                    approaching=true;
                    rotate=false;
                }
            }
            if(!rotate && d.sqrMagnitude<.0001f) { Active(motion,false); return; }
            float phase=Mathf.PingPong(Time.unscaledTime*.74f,1f);
            float t=Mathf.SmoothStep(0,1,phase);
            var up=focus.up;
            var side=rotate && head ? Quaternion.AngleAxis(-19f,up)*SocketFastener.HandleDirection(focus,shift.Bay.position,head.position) : focus.right;
            motion.SetPositionAndRotation(center,Quaternion.identity);
            Vector3 start,end,tangent,moving;
            if(rotate)
            {
                start=side*.058f+up*.027f;
                path.positionCount=12;
                for(int i=0;i<path.positionCount;i++)
                    path.SetPosition(i,Quaternion.AngleAxis(38f*i/(path.positionCount-1),up)*start);
                end=Quaternion.AngleAxis(38f,up)*start;
                moving=Quaternion.AngleAxis(38f*t,up)*start;
                tangent=Vector3.Cross(up,end).normalized;
            }
            else
            {
                d=Vector3.ClampMagnitude(d,.15f);
                start=approaching ? Vector3.zero : tap ? up*.068f : pull ? up*.038f : Vector3.up*.037f;
                end=start+d;
                path.positionCount=2;
                path.SetPosition(0,start);
                path.SetPosition(1,end);
                tangent=d.normalized;
                moving=Vector3.Lerp(start,end,t);
            }
            var towardsEye=head ? head.position-(center+end) : up;
            var across=Vector3.Cross(tangent,towardsEye).normalized;
            if(across.sqrMagnitude<.1f) across=side;
            arrow.positionCount=3;
            arrow.SetPosition(0,end-tangent*.020f+across*.009f);
            arrow.SetPosition(1,end);
            arrow.SetPosition(2,end-tangent*.020f-across*.009f);
            travelGrip.positionCount=2;
            var gripAxis=pull ? side : across;
            float span=pull ? .036f : .008f;
            travelGrip.SetPosition(0,moving-gripAxis*span);
            travelGrip.SetPosition(1,moving+gripAxis*span);
        }

        void ShowRoute(Transform focus,Transform destination,Transform head)
        {
            var player=shift.Player;
            var piece=focus && destination && focus!=destination && player && player.BusyHands ?
                focus.GetComponentInParent<WorkshopGrab>() : null;
            bool relevant=piece && piece.Held && piece.firstInteractorSelecting!=null &&
                player.HandOperational(piece.firstInteractorSelecting.transform);
            var selected=relevant ? piece.transform : null;
            float distance=relevant ? Vector3.Distance(selected.position,destination.position) : 0;
            Active(route,relevant && distance>.14f && distance<1.65f);
            if(!route.gameObject.activeSelf) return;
            Vector3 start=selected.position, end=destination.position+destination.up*.035f;
            for(int i=0;i<routeDots.Length;i++)
            {
                float t=.12f+.73f*Mathf.Repeat(Time.unscaledTime*.46f+i/(float)routeDots.Length,1f);
                Vector3 p=Vector3.Lerp(start,end,t)+Vector3.up*(.046f*4f*t*(1f-t));
                bool clear=!head || (p-head.position).sqrMagnitude>.15f*.15f;
                Active(routeDots[i],clear);
                if(clear) routeDots[i].SetPositionAndRotation(p,Quaternion.LookRotation(end-start));
            }
        }

        void DrawAcceptance()
        {
            float t=Mathf.Clamp01((Time.unscaledTime-pulseStarted)/PulseDuration);
            var at=pulseAnchor ? pulseAnchor.position : pulsePosition;
            var rotation=pulseAnchor ? pulseAnchor.rotation : pulseRotation;
            success.SetPositionAndRotation(at+rotation*(Vector3.up*.019f),rotation);
            // A single outward wave marks the accepted operation and uncovers the physical contact again.
            Circle(pulseRing,Mathf.Lerp(.046f,.126f,Mathf.SmoothStep(0,1,t)),true);
            pulseRing.widthMultiplier=Mathf.Lerp(.004f,.001f,t);
        }

        static void Active(Transform t,bool value) { if(t.gameObject.activeSelf!=value) t.gameObject.SetActive(value); }
        void Hide()
        {
            observing=false;
            previousValidated=false;
            previousJob=null;
            lastFocus=lastDestination=pulseAnchor=null;
            pulseStarted=-10f;
            Active(root,false);
        }
        void OnDisable() { if(root) Hide(); }
        void OnDestroy()
        {
            if(amber) Destroy(amber);
            if(cyan) Destroy(cyan);
            if(accepted) Destroy(accepted);
            if(root) Destroy(root.gameObject);
        }
    }
}
