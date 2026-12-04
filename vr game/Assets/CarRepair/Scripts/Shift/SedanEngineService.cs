using UnityEngine;

namespace CarRepair
{
    /// <summary>Repair interactions on the vehicle, using either hand at the front or fenders.</summary>
    public sealed class SedanEngineService : MonoBehaviour
    {
        enum Part { None, Nut, ClipA, ClipB, Used, Spare, Lid, Plug, Cooling }
        sealed class Hand
        {
            internal WorkshopHandInteractor Input;
            internal LineRenderer Ray;
            internal bool Trigger, Grip, Ready;
            internal Hand(WorkshopHandInteractor input,LineRenderer ray) { Input=input; Ray=ray; }
        }

        WorkshopShift shop;
        SedanEngineView bay;
        AshfordRadiatorService cooling;
        PartAudio sound;
        Hand left, right, carrying, driving;
        Part carried;
        Transform carriedPiece;
        Vector3 gripOffset, carryHome, carryOrigin;
        Quaternion carryRotation;
        float carryDistance;
        bool closeGrab, byGrip, clipA, clipB, dirtyRemoved, cleanInserted, plugSeated;
        readonly RatchetStroke wristStroke=new RatchetStroke();
        WorkshopToolContact seatedContact;
        Part seatedPart;
        int seatedFitting=-1, detents;
        bool seatedLoosen, seatedPulse;
        internal bool CanCloseHood => cooling.CanCloseHood;
        internal bool ClipNeedsRelease(int index) => IsOpen && !FilterFitted && !(index==0?clipA:clipB);
        internal bool CarryingFilter(WorkshopHandInteractor hand) => carrying?.Input==hand && carried==Part.Spare;
        internal bool HandOccupied(WorkshopHandInteractor hand) => carrying?.Input==hand;
        internal Transform CurrentNut => CoolingNeedsRatchet ? cooling.Action : !ShieldTight ? bay.Nut : null;
        public bool IsOpen { get; private set; }
        public bool ShieldTight => detents==2;
        public bool FilterFitted { get; private set; }
        public bool LampTested { get; private set; }
        public bool LampConnected => plugSeated;
        public bool RepairsComplete => ShieldTight && FilterFitted && LampTested;
        public bool RadiatorRefitted => cooling!=null && cooling.Complete;
        public bool HoldingRadiator => cooling!=null && cooling.Holding;
        public bool BusyHands => HoldingRadiator || carrying!=null ||
            (driving!=null && seatedContact && seatedContact.IsLocallySeated(bay.SeatedTool));
        public bool Complete => RepairsComplete && RadiatorRefitted;
        public Transform CoolingTarget => cooling?.Target;
        internal bool CoolingInProgress => cooling!=null && cooling.InProgress;
        public string CoolingStep => cooling?.Step;
        internal string CoolingInstruction => cooling?.Instruction();
        internal Transform LampGuideTarget => carried==Part.Plug ? bay.Socket : bay.Car.Part("LampPlugLatch");
        internal string LampInstruction => carried==Part.Plug
            ? WorkshopLocale.Tr("Seat the plug, then release.", "把插头推入插座，再松手。")
            : WorkshopLocale.Tr("Grip the loose plug behind the left lamp.", "抓住左前灯后方松开的插头。");
        internal Transform FilterGuideTarget => carried==Part.Spare ? bay.Seat :
            !clipA ? bay.Clips[0] : !clipB ? bay.Clips[1] : !dirtyRemoved ? bay.Dirty :
            !cleanInserted ? bay.Spare : Point("Airbox lid");
        internal string FilterInstruction
        {
            get
            {
                if(!clipA) return WorkshopLocale.Tr("Trigger the left airbox clip.", "用扳机打开空气滤盒左卡扣。");
                if(!clipB) return WorkshopLocale.Tr("Trigger the right airbox clip.", "用扳机打开空气滤盒右卡扣。");
                if(carried==Part.Used) return WorkshopLocale.Tr("Lift the dirty filter and let go.", "提起旧滤芯，再松手。");
                if(!dirtyRemoved) return WorkshopLocale.Tr("Grip and lift the dirty filter.", "抓住并提起脏滤芯。");
                if(carried==Part.Spare) return WorkshopLocale.Tr("Seat the new filter and release.", "把新滤芯放进滤盒，再松手。");
                if(!cleanInserted) return WorkshopLocale.Tr("Take the clean filter from the cart.", "从工具车拿起新滤芯。");
                return WorkshopLocale.Tr("Trigger the lid to snap it shut.", "用扳机合上滤盒盖。");
            }
        }
        public bool CoolingNeedsRatchet => cooling!=null && cooling.NeedsTool;
        public Vector3 RadiatorTravel => cooling!=null ? cooling.Displacement : Vector3.zero;
        public Transform Point(string name) => bay!=null && bay.Points.TryGetValue(name,out var t) ? t : null;

        public void Build(WorkshopShift owner)
        {
            shop=owner;
            var car=GetComponentInParent<FirstSedanJob>().Car;
            bay=new SedanEngineView(transform,owner,car);
            cooling=new AshfordRadiatorService(bay,owner);
            var carSounds=car.GetComponent<PartAudio>();
            if(carSounds)
            {
                sound=bay.Frame.gameObject.AddComponent<PartAudio>();
                sound.grab=carSounds.grab; sound.socketIn=carSounds.socketIn;
                var source=sound.GetComponent<AudioSource>();
                source.playOnAwake=false;
                source.spatialBlend=1;
                source.minDistance=.65f;
                source.maxDistance=3f;
                source.dopplerLevel=0;
            }
            left=MakeHand(shop.Player.LeftHand);
            right=MakeHand(shop.Player.RightHand);
            shop.Player.PlaceFirstRatchet(bay.ToolTray);
            Refresh();
        }

        Hand MakeHand(Transform hand)
        {
            var beam=WorkshopProps.Node(bay.Frame,"Service pointer",Vector3.zero).AddComponent<LineRenderer>();
            beam.useWorldSpace=true;
            beam.positionCount=2;
            beam.sharedMaterial=WorkshopProps.Finish(new Color32(100,211,191,255));
            beam.widthMultiplier=.0023f;
            beam.enabled=false;
            return new Hand(hand.GetComponent<WorkshopHandInteractor>(),beam);
        }

        public void Open()
        {
            if(IsOpen || bay==null) return;
            bay.SetAvailable(true);
            IsOpen=true;
            ResetInput();
            cooling.Begin();
            cooling.Resume();
            shop.Player.PlaceFirstRatchet(bay.ToolTray);
            Refresh();
        }

        public void Close()
        {
            if(!IsOpen) return;
            ResetInput();
            bay.SetAvailable(false);
            IsOpen=false;
        }

        void ResetInput()
        {
            cooling?.Interrupt();
            FinishCarry(false);
            ReleaseTool();
            foreach(var h in new[]{left,right})
            {
                h.Ray.enabled=false; h.Ready=false;
                h.Trigger=h.Input.TriggerHeld; h.Grip=h.Input.GripHeld;
            }
        }

        bool disabledInput;
        void LateUpdate()
        {
            if(!cleanInserted && carried!=Part.Spare) bay.FitElement(bay.Spare,bay.CleanTray.position);
            if(dirtyRemoved) bay.FitElement(bay.Dirty,bay.UsedTray.position);
            if(!IsOpen) return;
            if(shop.Paused || shop.PanelOpen || shop.Player.Suspended)
            {
                if(!disabledInput) {ResetInput(); Refresh();}
                disabledInput=true;
                return;
            }
            disabledInput=false;
            cooling.Tick();
            Sample(left);
            if(IsOpen) Sample(right);
            if(IsOpen)
            {
                bay.DrawCable();
            }
        }

        void Sample(Hand h)
        {
            bool trigger=h.Input.TriggerHeld, grip=h.Input.GripHeld;
            if(!shop.Player.HandOperational(h.Input.transform) || h.Input.Gated)
            {
                h.Ready=false; h.Ray.enabled=false;
                if(carrying==h) FinishCarry(false);
                if(driving==h) ReleaseTool();
                return;
            }
            if(!h.Ready)
            {
                h.Ready=!trigger && !grip;
                h.Trigger=trigger; h.Grip=grip;
                return;
            }
            bool press=trigger && !h.Trigger, grab=grip && !h.Grip;
            h.Trigger=trigger; h.Grip=grip;
            bool withTool=shop.Player.RatchetHand==h.Input;
            if(driving==h && !withTool) ReleaseTool();
            if(carrying==h)
            {
                MoveCarried(h);
                if(!(byGrip?grip:trigger)) FinishCarry(true);
                return;
            }
            bool near;
            Vector3 aim;
            Part p=Hit(h,withTool,out aim,out near,out int fitting);
            DrawRay(h,p,aim,near);
            if(withTool)
            {
                SampleWrench(h,p,fitting,aim);
                return;
            }
            if(!(press || grab) || p==Part.None) return;
            if(p==Part.Cooling)
            {
                cooling.Act(fitting,false);
                Refresh();
                h.Input.Pulse(.26f,.05f);
                sound?.PlaySocketIn();
                return;
            }
            if(h.Input.HoldsPart || carrying!=null) return;
            if(p==Part.Used || p==Part.Spare || p==Part.Plug)
            {
                BeginCarry(h,p,near,grab);
                return;
            }
            if(p==Part.ClipA) clipA=true;
            else if(p==Part.ClipB) clipB=true;
            else if(p==Part.Lid && cleanInserted)
            {
                FilterFitted=true;
                clipA=clipB=false;
            }
            h.Input.Pulse(.23f,.045f);
            if(p==Part.Lid) sound?.PlaySocketIn(); else sound?.PlayGrab();
            Refresh();
        }

        void SampleWrench(Hand h,Part part,int fitting,Vector3 target)
        {
            if(part!=Part.Nut && part!=Part.Cooling)
            {
                if(driving!=null) ReleaseTool();
                return;
            }

            // This ticket does not expose the direction lever: disassembly loosens,
            // refit and the initial heat shield repair tighten.
            bool loosen=part==Part.Cooling && !cooling.Refitting;
            var tip=shop.Player.RatchetTip;
            if(driving!=h || seatedPart!=part || seatedFitting!=fitting || seatedLoosen!=loosen)
            {
                ReleaseTool();
                driving=h;
                seatedPart=part;
                seatedFitting=fitting;
                seatedLoosen=loosen;
                bay.SeatedTool.gameObject.SetActive(true);
                seatedContact=tip.GetComponentInParent<WorkshopGrab>().GetComponent<WorkshopToolContact>();
            }

            bay.SeatedTool.position=target;
            if(!seatedContact) return;
            seatedContact.RequestLocalSeat(bay.SeatedTool,loosen);
            var up=bay.Car.Frame.up;
            bool aligned=seatedContact.IsLocallySeated(bay.SeatedTool) &&
                Vector3.Dot(tip.up,up)>.77f;
            if(!aligned) wristStroke.Reset();
            var axis=bay.Car.Frame.InverseTransformDirection(tip.right);
            if(axis.x*axis.x+axis.z*axis.z<.2f) { aligned=false; wristStroke.Reset(); }
            if(aligned && !seatedPulse) { seatedPulse=true; h.Input.Pulse(.20f,.035f); }
            bool drive=aligned && wristStroke.Sample(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,loosen);
            var feedback=shop.Player.SocketFeedback;
            if(feedback)
            {
                bool back=wristStroke.OnReturnStroke;
                string caption=!aligned ? WorkshopLocale.Tr("Align the socket","对准套筒") :
                    back ? WorkshopLocale.Tr("Swing back","扳手回摆") :
                    loosen ? WorkshopLocale.Tr("Swing to loosen","摆动扳手松开") :
                    WorkshopLocale.Tr("Swing to tighten","摆动扳手拧紧");
                float sweep=aligned ? (loosen?-1f:1f)*(back?-RatchetStroke.ReturnAngle:RatchetStroke.DriveAngle) : 0;
                feedback.Show(bay.SeatedTool,tip,shop.Player.Head,caption,sweep);
            }
            if(wristStroke.Returned) sound?.PlayRelease();
            if(!drive) return;
            if(part==Part.Cooling)
            {
                bool isShield=cooling.IsShieldNut(fitting);
                cooling.Act(fitting,true);
                if(isShield && !loosen) detents=2;
                ReleaseTool();
            }
            else
            {
                detents=Mathf.Min(2,detents+1);
                if(ShieldTight) ReleaseTool();
            }
            sound?.PlaySocketIn();
            h.Input.Pulse(.36f,.055f);
            Refresh();
        }

        void ReleaseTool()
        {
            driving=null;
            seatedPart=Part.None;
            seatedFitting=-1;
            seatedPulse=false;
            wristStroke.Reset();
            if(seatedContact) seatedContact.ReleaseLocalSeat();
            seatedContact=null;
            bay.SeatedTool.gameObject.SetActive(false);
        }

        void BeginCarry(Hand h,Part p,bool near,bool grip)
        {
            carrying=h; carried=p;
            carriedPiece=p==Part.Used?bay.Dirty:p==Part.Spare?bay.Spare:bay.Plug;
            var ray=h.Input.AimRay;
            carryDistance=Mathf.Clamp(Vector3.Dot(carriedPiece.position-ray.origin,ray.direction),.05f,1.5f);
            gripOffset=carriedPiece.position-(near?h.Input.transform.position:ray.GetPoint(carryDistance));
            carryOrigin=carriedPiece.position;
            carryHome=carriedPiece.localPosition;
            carryRotation=carriedPiece.localRotation;
            closeGrab=near; byGrip=grip;
            if(p==Part.Plug) bay.MovePlug(carryOrigin,false,true);
            if(p==Part.Plug || p==Part.Spare) bay.ShowFit(p==Part.Plug?bay.Socket:bay.Seat,p==Part.Plug,false);
            h.Input.Pulse(.17f,.03f);
            sound?.PlayGrab();
            Refresh();
        }

        void MoveCarried(Hand h)
        {
            var ray=h.Input.AimRay;
            Vector3 want=(closeGrab?h.Input.transform.position:ray.GetPoint(carryDistance))+gripOffset;
            if(carried==Part.Used) {
                float lift=Mathf.Clamp(Vector3.Dot(want-carryOrigin,bay.Car.Frame.up),0,.26f);
                want=carryOrigin+bay.Car.Frame.TransformVector(new Vector3(0,lift,lift*(.014f/.190f)));
            }
            if(carried==Part.Plug)
                want=carryOrigin+Vector3.ClampMagnitude(want-carryOrigin,.13f);
            if(carried==Part.Plug) bay.MovePlug(want,false,true);
            else carriedPiece.position=want;
            if(carried==Part.Plug || carried==Part.Spare)
            {
                Transform destination=carried==Part.Plug?bay.Socket:bay.Seat;
                bool aligned=Vector3.Distance(want,destination.position)<(carried==Part.Plug?.028f:.045f);
                bay.ShowFit(destination,carried==Part.Plug,aligned);

            }
            DrawRay(h,carried,carriedPiece.position,closeGrab);
        }

        void FinishCarry(bool released)
        {
            if(carrying==null) return;
            bool done=false;
            if(released && carried==Part.Used)
            {
                done=Vector3.Dot(carriedPiece.position-carryOrigin,bay.Car.Frame.up)>.065f;
                if(done)
                {
                    dirtyRemoved=true;
                    bay.FitElement(bay.Dirty,bay.UsedTray.position);
                }
            }
            else if(released)
            {
                Transform target=carried==Part.Spare?bay.Seat:bay.Socket;
                done=Vector3.Distance(carriedPiece.position,target.position)<(carried==Part.Plug?.028f:.045f);
                if(done && carried==Part.Spare) {
                    cleanInserted=true;bay.FitElement(bay.Spare,bay.Seat.position);
                }else if(done){
                    plugSeated=true;bay.MovePlug(target.position,true,false);
                }
            }
            if(!done) {
                if(carried==Part.Plug)bay.MovePlug(carryOrigin,false,false);
                else carriedPiece.SetLocalPositionAndRotation(carryHome,carryRotation);
            }
            if(done) { carrying.Input.Pulse(.31f,.045f); sound?.PlaySocketIn(); }
            carrying.Ray.enabled=false;
            bay.ShowFit(null,false,false);
            carrying=null; carried=Part.None; carriedPiece=null;
            Refresh();
        }

        Part Hit(Hand hand,bool withTool,out Vector3 impact,out bool near,out int fitting)
        {
            var ray=hand.Input.AimRay;
            var palm=hand.Input.transform.position;
            Part best=Part.None;
            float score=float.MaxValue;
            Vector3 point=ray.GetPoint(.6f);
            bool isNear=false;
            int bestFitting=-1;
            void Test(Part part,Vector3 center,float radius,int candidate=-1)
            {
                float d=Vector3.Distance(palm,center);
                bool close=d<radius+.036f;
                float along=Vector3.Dot(center-ray.origin,ray.direction);
                float miss=Vector3.Distance(center,ray.GetPoint(along));
                if(!close && (along<0 || along>1.7f || miss>radius)) return;
                float s=close ? d-radius-1f : miss/radius+along*.018f;
                if(s>=score) return;
                Vector3 from=close ? palm : ray.origin;
                Vector3 path=center-from;
                float clearance=path.magnitude-radius;
                if(clearance>0 && Physics.Raycast(from,path.normalized,out var obstruction,clearance,
                    WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide) && WorkshopToolSurface.Contains(obstruction.collider)) return;
                score=s; best=part; point=center; isNear=close; bestFitting=candidate;
            }
            if(withTool) {
                // The visual tool may be held on a seat or stopped by a body panel.
                // Select/withdraw using the raw tracked palm instead, so the seat never
                // traps the hand. Use the constrained tool only to credit wrist travel.
                var socket=shop.Player.RatchetTip;
                var tool=socket.GetComponentInParent<WorkshopGrab>();
                var attach=tool.GetAttachTransform(hand.Input);
                var palmAttach=hand.Input.GetAttachTransform(tool);
                var attachRotation=Quaternion.Inverse(tool.transform.rotation)*attach.rotation;
                var aimRotation=palmAttach.rotation*Quaternion.Inverse(attachRotation);
                if(Vector3.Dot(aimRotation*Vector3.up,bay.Car.Frame.up)>.77f)
                {
                    Vector3 tip=palmAttach.position+aimRotation*tool.transform.InverseTransformVector(socket.position-attach.position);
                    Vector3 restOffset=bay.Car.Frame.up*.008f;
                    float closest=WorkshopToolContact.LocalCapture*WorkshopToolContact.LocalCapture;
                    for(int index=0;index<cooling.FittingCount;index++)
                        if(cooling.Available(index,true))
                        {
                            var contact=cooling.Contact(index);
                            var delta=tip-contact-restOffset;
                            if(Vector3.Dot(delta,bay.Car.Frame.up)<-.021f) continue;
                            float distance=delta.sqrMagnitude;
                            if(distance>=closest) continue;
                            closest=distance;
                            point=contact; best=Part.Cooling; bestFitting=index;
                        }
                    var shieldDelta=tip-bay.Nut.position-restOffset;
                    if(!ShieldTight && !cooling.OwnsShieldNut && best!=Part.Cooling &&
                        Vector3.Dot(shieldDelta,bay.Car.Frame.up)>=-.021f && shieldDelta.sqrMagnitude<closest)
                    { point=bay.Nut.position; best=Part.Nut; }
                }
                impact=point;near=best!=Part.None;fitting=bestFitting;return best;
            }
            if(!withTool && !hand.Input.HoldsPart)
            {
                if(!FilterFitted)
                {
                    if(!clipA) Test(Part.ClipA,bay.Clips[0].position,.036f);
                    if(!clipB) Test(Part.ClipB,bay.Clips[1].position,.036f);
                    if(clipA && clipB && !dirtyRemoved) Test(Part.Used,bay.Dirty.position,.060f);
                    if(dirtyRemoved && !cleanInserted) Test(Part.Spare,bay.Spare.position,.055f);
                    if(cleanInserted) Test(Part.Lid,Point("Airbox lid").position,.065f);
                }
                if(!plugSeated) Test(Part.Plug,bay.Plug.position,.039f);
                for(int index=-1;index<cooling.FittingCount;index++)
                    if(cooling.Available(index,false)) Test(Part.Cooling,cooling.Contact(index),.052f,index);
            }
            impact=point; near=isNear; fitting=bestFitting;
            return best;
        }

        void DrawRay(Hand h,Part p,Vector3 aim,bool near)
        {
            var ray=h.Input.AimRay;
            if(p==Part.None && shop.Player.RatchetHand==h.Input && driving==null && !ShieldTight)
            {
                var plane=new Plane(bay.Frame.forward,bay.Frame.position);
                if(plane.Raycast(ray,out float distance))
                {
                    var local=bay.Frame.InverseTransformPoint(ray.GetPoint(distance));
                    if(Mathf.Abs(local.x)<.50f && Mathf.Abs(local.y)<.34f)
                    {
                        aim=ray.GetPoint(distance);
                        h.Ray.enabled=true;
                        h.Ray.SetPosition(0,ray.origin);
                        h.Ray.SetPosition(1,aim);
                        return;
                    }
                }
            }
            h.Ray.enabled=p!=Part.None && !near;
            if(h.Ray.enabled)
            {
                h.Ray.SetPosition(0,h.Input.AimRay.origin);
                h.Ray.SetPosition(1,aim);
            }
        }

        void Refresh()
        {
            if(bay==null) return;
            bay.PoseRepairs(detents,clipA,clipB,FilterFitted,!cooling.OwnsShieldNut);
            LampTested=plugSeated;
            bay.TestLamps(plugSeated,true);
            bay.DrawCable();
        }

        void OnDisable()
        {
            if(IsOpen && bay.Frame && shop && shop.Player) Close();
        }

        void OnDestroy()
        {
            if(bay!=null && bay.Car)cooling?.Dispose();
            bay?.Dispose();
        }
    }
}

