using UnityEngine;

namespace CarRepair
{
    /// <summary>Repair interactions on the vehicle, using either hand at the front or fenders.</summary>
    public sealed class SedanEngineService : MonoBehaviour
    {
        enum Part { None, Nut, ClipA, ClipB, Used, Spare, Lid, Plug, Cooling, LampRetainer, UsedLamp, SpareLamp }
        enum LampStep { ReleaseRetainer, RemoveCarrier, FitCarrier, SecureRetainer, Connect, Lit }
        const float ExtractLift=.065f, CarrierFitRadius=.075f, PlugFitRadius=.065f,
            FilterFitLateral=.085f, FilterFitBelow=-.035f, FilterFitAbove=.095f,
            FilterDepositRadius=.16f, LampDepositRadius=.11f, DepositAbove=.30f;
        sealed class Hand
        {
            internal WorkshopHandInteractor Input;
            internal LineRenderer Ray;
            internal bool Trigger, Ready;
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
        bool closeGrab, byGrip, clipA, clipB, dirtyRemoved, cleanInserted, lampApproachedSeat, extracted;
        Quaternion carryGrip;
        LampStep lampStep;
        float lampRestoredUntil;
        readonly RatchetStroke wristStroke=new RatchetStroke();
        WorkshopToolContact seatedContact;
        Part seatedPart;
        int seatedFitting=-1, detents;
        bool seatedLoosen, seatedPulse;
        internal bool CanCloseHood => cooling.CanCloseHood;
        internal bool ClipNeedsRelease(int index) => IsOpen && !FilterFitted && !(index==0?clipA:clipB);
        internal bool CarryingFilter(WorkshopHandInteractor hand) => carrying?.Input==hand && carried==Part.Spare;
        internal bool HandOccupied(WorkshopHandInteractor hand) => carrying?.Input==hand;
        internal Transform UsedFilterHandTarget(WorkshopHandInteractor hand) =>
            carrying?.Input==hand && carried==Part.Used && extracted ? bay.UsedTray : null;
        internal Transform CurrentNut => driving!=null && seatedPart==Part.LampRetainer ? bay.SeatedTool :
            TargetingCoolingFastener ? bay.SeatedTool :
            CoolingNeedsRatchet ? cooling.Action : !ShieldTight ? bay.Nut : null;
        public bool IsOpen { get; private set; }
        public bool ShieldTight => detents==2;
        public bool FilterFitted { get; private set; }
        public bool LampTested { get; private set; }
        public bool LampConnected => lampStep==LampStep.Lit;
        public bool RepairsComplete => ShieldTight && FilterFitted && LampTested;
        public bool RadiatorRefitted => cooling!=null && cooling.Complete;
        public bool HoldingRadiator => cooling!=null && cooling.Holding;
        public bool BusyHands => HoldingRadiator || carrying!=null ||
            (driving!=null && seatedContact && seatedContact.IsLocallySeated(bay.SeatedTool));
        public bool Complete => RepairsComplete && RadiatorRefitted;
        bool TargetingCoolingFastener => driving!=null && seatedPart==Part.Cooling;
        public Transform CoolingTarget => TargetingCoolingFastener ? bay.SeatedTool : cooling?.Target;
        internal bool CoolingInProgress => cooling!=null && cooling.InProgress;
        internal Vector3? ReleasedCoolingStayForGuide => cooling?.ReleasedUpperStayForGuide;
        public string CoolingStep => cooling?.Step;
        internal string CoolingInstruction => cooling?.Instruction(TargetingCoolingFastener ? seatedFitting : -1);
        internal bool CoolingGuideNeedsRatchet => TargetingCoolingFastener || CoolingNeedsRatchet;
        bool LampNeedsRatchet => lampStep==LampStep.ReleaseRetainer || lampStep==LampStep.SecureRetainer;
        internal bool HoldingLamp => carried==Part.UsedLamp || carried==Part.SpareLamp || carried==Part.Plug;
        internal Transform RatchetCueTarget => driving!=null && bay.SeatedTool.gameObject.activeSelf ? bay.SeatedTool : null;
        internal bool RatchetCueSeated { get; private set; }
        internal string RatchetCue
        {
            get
            {
                if(!RatchetCueTarget) return null;
                if(!RatchetCueSeated)
                    return seatedContact && seatedContact.RecentPhysicalContact
                        ? WorkshopLocale.Tr("Blocked. Lift and turn the handle.","受阻，稍抬再转手柄")
                        : WorkshopLocale.Tr("Align the socket with the bolt.","把套筒对准螺栓。");
                if(wristStroke.OnReturnStroke) return WorkshopLocale.Tr("Swing back","回摆");
                return seatedLoosen ? WorkshopLocale.Tr("Short swing to loosen","短摆松开")
                    : WorkshopLocale.Tr("Short swing to tighten","短摆拧紧");
            }
        }
        internal bool LampJustRestored => LampTested && Time.unscaledTime<lampRestoredUntil;
        internal Transform LampHandTarget(WorkshopHandInteractor hand) =>
            carrying?.Input!=hand ? null : carried==Part.SpareLamp ? bay.LampSeat : carried==Part.Plug ? bay.Socket :
                carried==Part.UsedLamp && extracted ? bay.UsedLampRest : null;
        internal Transform LampSource => lampStep switch
        {
            LampStep.ReleaseRetainer or LampStep.SecureRetainer => bay.LampRetainer,
            LampStep.RemoveCarrier => bay.UsedLamp,
            LampStep.FitCarrier => bay.SpareLamp,
            LampStep.Connect => bay.Plug,
            _ => null
        };
        internal Transform LampGuideTarget => carried==Part.UsedLamp ? bay.UsedLampRest :
            LampNeedsRatchet && !shop.Player.RatchetHeld ? bay.ToolTray :
            carried==Part.SpareLamp ? bay.LampSeat : carried==Part.Plug ? bay.Socket : LampSource;
        internal bool LampGuideAtCart => LampGuideTarget==bay.ToolTray || LampGuideTarget==bay.SpareLamp || LampGuideTarget==bay.UsedLampRest;
        internal string LampInstruction => lampStep switch
        {
            LampStep.ReleaseRetainer or LampStep.SecureRetainer => !shop.Player.RatchetHeld
                ? WorkshopLocale.Tr("Grip the ratchet on the tool cart.", "用侧握键拿起工具车上的棘轮扳手。")
                : lampStep==LampStep.ReleaseRetainer
                    ? WorkshopLocale.Tr("Seat the socket. Rock to loosen.", "套筒对准压扣螺钉，短摆松开。")
                    : WorkshopLocale.Tr("Seat the socket. Rock to tighten.", "套筒对准压扣螺钉，短摆拧紧。"),
            LampStep.RemoveCarrier => carried==Part.UsedLamp
                ? (extracted
                    ? WorkshopLocale.Tr("Set it on the USED slot on the cart.", "放到工具车的旧件位。")
                    : WorkshopLocale.Tr("Keep lifting it out.", "继续向上提出。"))
                : WorkshopLocale.Tr("Grip the old carrier, lift it out, put it on the cart.", "抓住旧灯座，提出后放到工具车旧件位。"),
            LampStep.FitCarrier => carried==Part.SpareLamp
                ? WorkshopLocale.Tr("Lower it into the seat. Release.", "从上方放入卡座，再松手。")
                : WorkshopLocale.Tr("Pick up the new bulb carrier.", "拿起工具车上的新灯座。"),
            LampStep.Connect => carried==Part.Plug
                ? WorkshopLocale.Tr("Push into the socket. Release.", "把插头推入插座，再松手。")
                : WorkshopLocale.Tr("Grip the loose power plug.", "抓住松开的电源插头。"),
            _ => ""
        };
        internal bool HoldingFilter => carried==Part.Used || carried==Part.Spare;
        internal bool FilterJustFitted => FilterFitted && Time.unscaledTime<filterFittedUntil;
        internal Transform FilterGuideTarget => FilterFitted ? Point("Airbox lid") : carried==Part.Spare ? bay.Seat :
            carried==Part.Used && extracted ? bay.UsedTray :
            !clipA ? bay.Clips[0] : !clipB ? bay.Clips[1] : !dirtyRemoved ? bay.Dirty :
            !cleanInserted ? bay.Spare : Point("Airbox lid");
        internal string FilterLocation => FilterFitted
            ? WorkshopLocale.Tr("Air filter checked off on the ticket.","工单上的空气滤芯已划销。")
            : carried==Part.Spare
                ? WorkshopLocale.Tr("Lower it into the open box from above.","从滤盒上方把滤芯放进去。")
                : dirtyRemoved && !cleanInserted
                    ? WorkshopLocale.Tr("Clean pleats on the tool cart.","新滤芯在工具车上，滤纸颜色较浅。")
                    : WorkshopLocale.Tr("Ribbed airbox at the driver-side fender.","驾驶侧翼子板内，带条纹的滤盒。");
        bool filterApproachedSeat;
        float filterFittedUntil;
        internal string FilterInstruction
        {
            get
            {
                if(FilterFitted) return WorkshopLocale.Tr("Clean element seated. Lid latched.", "新滤芯已入槽，盖子已扣紧。");
                if(!clipA && !clipB) return WorkshopLocale.Tr("Trigger both clips to open the lid.", "用扳机松开两只卡扣，掀开滤盒盖。");
                if(!clipA || !clipB) return WorkshopLocale.Tr("Trigger the other clip to open the lid.", "用扳机松开另一只卡扣，掀开盒盖。");
                if(carried==Part.Used) return extracted
                    ? WorkshopLocale.Tr("Set it on the USED tray on the cart.", "放到工具车的「旧滤芯」位。")
                    : WorkshopLocale.Tr("Lift the dirty filter straight up.", "把旧滤芯向上提出滤盒。");
                if(!dirtyRemoved) return WorkshopLocale.Tr("Grip the dirty filter, lift it out, put it on the cart.", "抓住旧滤芯，提出后放到工具车旧件位。");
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
                sound.release=carSounds.release;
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
            beam.sharedMaterial=WorkshopProps.Finish(WorkshopMenuStyle.Amber);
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
            bay.SetSteam(!cooling.Complete && cooling.Step=="Drain");
            shop.Player.PlaceFirstRatchet(bay.ToolTray);
            Refresh();
        }

        public void Close()
        {
            if(!IsOpen) return;
            ResetInput();
            bay.SetSteam(false);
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
                h.Trigger=h.Input.TriggerHeld;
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
            // A release must not hand the part to an opposite-hand press in the same sample.
            bool toggleCarryAtStart=carrying!=null && carrying.Input.EngineGripLatched;
            Sample(left,toggleCarryAtStart);
            if(IsOpen) Sample(right,toggleCarryAtStart);
            if(IsOpen)
            {
                bay.DrawCable();
            }
        }

        void Sample(Hand h,bool toggleCarryAtStart)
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
                h.Trigger=trigger;
                return;
            }
            bool press=trigger && !h.Trigger, grab=h.Input.GripPressed;
            h.Trigger=trigger;
            bool withTool=shop.Player.RatchetHand==h.Input;
            if(driving==h && !withTool) ReleaseTool();
            if(carrying==h)
            {
                MoveCarried(h);
                bool release=byGrip ? (h.Input.EngineGripLatched ? grab : !grip) : !trigger;
                if(release) FinishCarry(true);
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
            if(p==Part.Used || p==Part.Spare || p==Part.Plug || p==Part.UsedLamp || p==Part.SpareLamp)
            {
                if(!toggleCarryAtStart) BeginCarry(h,p,near,grab);
                return;
            }
            if(p==Part.ClipA) { clipA=true; WorkshopAtmosphere.PlayRatchetClick(); }
            else if(p==Part.ClipB) { clipB=true; WorkshopAtmosphere.PlayRatchetClick(); }
            else if(p==Part.Lid && cleanInserted)
            {
                FilterFitted=true;
                filterFittedUntil=Time.unscaledTime+5f;
                clipA=clipB=false;
                WorkshopAtmosphere.CelebrateStep(bay.Seat.position);
            }
            h.Input.Pulse(.23f,.045f);
            if(p==Part.Lid) sound?.PlaySocketIn(); else sound?.PlayGrab();
            Refresh();
        }

        void SampleWrench(Hand h,Part part,int fitting,Vector3 target)
        {
            if(part!=Part.Nut && part!=Part.Cooling && part!=Part.LampRetainer)
            {
                if(driving!=null) ReleaseTool();
                return;
            }

            // This ticket does not expose the direction lever: disassembly loosens,
            // refit and the initial heat shield repair tighten.
            bool loosen=part==Part.Cooling && !cooling.Refitting ||
                part==Part.LampRetainer && lampStep==LampStep.ReleaseRetainer;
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
                Vector3.Dot(tip.up,up)>.30f;
            if(!aligned) wristStroke.Reset();
            var axis=bay.Car.Frame.InverseTransformDirection(tip.right);
            if(axis.x*axis.x+axis.z*axis.z<.12f) { aligned=false; wristStroke.Reset(); }
            bay.SeatedTool.GetComponent<LineRenderer>().sharedMaterial=
                WorkshopProps.Finish(part!=Part.Nut && !aligned ? SedanEngineView.Amber : SedanEngineView.Green);
            if(aligned && !seatedPulse) { seatedPulse=true; h.Input.Pulse(.20f,.035f); }
            bool drive=aligned && wristStroke.Sample(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,loosen);
            RatchetCueSeated=aligned;
            var feedback=shop.Player.SocketFeedback;
            if(feedback)
            {
                bool back=wristStroke.OnReturnStroke;
                float sweep=aligned ? (loosen?-1f:1f)*(back?-RatchetStroke.ReturnAngle:RatchetStroke.DriveAngle) : 0;
                feedback.Show(bay.SeatedTool,tip,shop.Player.Head,RatchetCue,sweep,sweepAxis:up,showLabel:false);
            }
            if(wristStroke.Returned) { sound?.PlayRelease(); WorkshopAtmosphere.PlayRatchetClick(); }
            if(!drive) return;
            WorkshopAtmosphere.PlayRatchetClick();
            if(part==Part.Cooling)
            {
                bool isShield=cooling.IsShieldNut(fitting);
                cooling.Act(fitting,true);
                ((FirstSedanJob)shop.ActiveJob).ReportPartFeedback(bay.SeatedTool,
                    loosen ? "Fastener loosened." : "Fastener tightened.",loosen ? "紧固件已松开。" : "紧固件已拧紧。");
                if(isShield && !loosen) detents=2;
                ReleaseTool();
            }
            else if(part==Part.LampRetainer)
            {
                lampStep=loosen ? LampStep.RemoveCarrier : LampStep.Connect;
                bay.PoseLampRetainer(loosen);
                ReleaseTool();
            }
            else
            {
                detents=Mathf.Min(2,detents+(shop.Run.HasUpgrade(ToolUpgrade.SpeedRatchet) ? 2 : 1));
                if(ShieldTight) { ReleaseTool(); WorkshopAtmosphere.CelebrateStep(bay.Nut.position); }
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
            carriedPiece=p switch
            {
                Part.Used => bay.Dirty,
                Part.Spare => bay.Spare,
                Part.UsedLamp => bay.UsedLamp,
                Part.SpareLamp => bay.SpareLamp,
                _ => bay.Plug
            };
            var ray=h.Input.AimRay;
            carryDistance=Mathf.Clamp(Vector3.Dot(carriedPiece.position-ray.origin,ray.direction),.05f,1.5f);
            gripOffset=carriedPiece.position-(near?h.Input.transform.position:ray.GetPoint(carryDistance));
            carryOrigin=carriedPiece.position;
            carryHome=carriedPiece.localPosition;
            carryRotation=carriedPiece.localRotation;
            closeGrab=near; byGrip=grip;
            h.Input.EngineGripLatched=grip && shop.Player.ToggleGrab;
            lampApproachedSeat=false;
            filterApproachedSeat=false;
            extracted=false;
            carryGrip=Quaternion.Inverse(h.Input.transform.rotation)*carriedPiece.rotation;
            if(p==Part.Plug) bay.MovePlug(carryOrigin,false,true);
            if(p==Part.Plug || p==Part.Spare) bay.ShowFit(p==Part.Plug?bay.Socket:bay.Seat,p==Part.Plug,false);
            if(p==Part.SpareLamp) bay.ShowLampFit(false);
            if(p==Part.Used) bay.ShowFitAt(bay.UsedFilterZone,.124f,.086f,false);
            if(p==Part.UsedLamp) bay.ShowFitAt(bay.UsedLampZone,.038f,.033f,false);
            var alignment=AlignmentTarget(p);
            if(alignment) ((FirstSedanJob)shop.ActiveJob).ClearPartFeedback(alignment);
            h.Input.Pulse(.17f,.03f);
            sound?.PlayGrab();
            Refresh();
        }

        void MoveCarried(Hand h)
        {
            var ray=h.Input.AimRay;
            Vector3 want=(closeGrab?h.Input.transform.position:ray.GetPoint(carryDistance))+gripOffset;
            if(carried==Part.Used || carried==Part.UsedLamp)
            {
                var railUp=bay.Car.Frame.up;
                if(!extracted)
                {
                    float lift=Mathf.Clamp(Vector3.Dot(want-carryOrigin,railUp),0,ExtractLift);
                    Vector3 rail=carried==Part.Used
                        ? carryOrigin+bay.Car.Frame.TransformVector(new Vector3(0,lift,lift*(.014f/.190f)))
                        : carryOrigin+railUp*lift;
                    if(lift>=ExtractLift-.0005f)
                    {
                        extracted=true; gripOffset+=rail-want; h.Input.Pulse(.18f,.03f);
                        if(carried==Part.Used) bay.PuffDust(bay.Seat.position);
                    }
                    want=rail;
                }
                else carriedPiece.rotation=h.Input.transform.rotation*carryGrip;
                bool inZone=extracted && InDeposit(want);
                if(carried==Part.Used) bay.ShowFitAt(bay.UsedFilterZone,.124f,.086f,inZone);
                else bay.ShowFitAt(bay.UsedLampZone,.038f,.033f,inZone);
            }
            if(carried==Part.Plug)
                want=carryOrigin+Vector3.ClampMagnitude(want-carryOrigin,.13f);
            if(carried==Part.Spare)
            {
                var delta=bay.Car.Frame.InverseTransformVector(want-bay.Seat.position);
                float lateral=new Vector2(delta.x,delta.z).sqrMagnitude;
                if(delta.y>=-.015f && delta.y<=.32f && lateral<.12f*.12f)
                    filterApproachedSeat=true;
                else if(delta.y<-.06f || lateral>.18f*.18f)
                    filterApproachedSeat=false;
            }
            if(carried==Part.SpareLamp)
            {
                var delta=bay.Car.Frame.InverseTransformVector(want-bay.LampSeat.position);
                if(delta.y>=-.015f && delta.y<=.28f && new Vector2(delta.x,delta.z).sqrMagnitude<.095f*.095f)
                    lampApproachedSeat=true;
                else if(delta.y<-.05f || new Vector2(delta.x,delta.z).sqrMagnitude>.15f*.15f)
                    lampApproachedSeat=false;
                bay.ShowLampFit(lampApproachedSeat && delta.sqrMagnitude<CarrierFitRadius*CarrierFitRadius);
            }
            if(carried==Part.Spare || carried==Part.SpareLamp) carriedPiece.rotation=h.Input.transform.rotation*carryGrip;
            if(carried==Part.Plug) bay.MovePlug(want,false,true);
            else carriedPiece.position=want;
            if(carried==Part.Plug || carried==Part.Spare)
            {
                Transform destination=carried==Part.Plug?bay.Socket:bay.Seat;
                bool aligned=carried==Part.Spare ? FilterCanSeat(want) : Vector3.Distance(want,destination.position)<PlugFitRadius;
                bay.ShowFit(destination,carried==Part.Plug,aligned);

            }
            DrawRay(h,carried,carriedPiece.position,closeGrab);
        }

        void FinishCarry(bool released)
        {
            if(carrying==null) return;
            bool done=false;
            if(released && carried==Part.UsedLamp)
            {
                done=extracted && InDeposit(carriedPiece.position);
                if(done)
                {
                    lampStep=LampStep.FitCarrier;
                    bay.DockUsedLamp();
                }
            }
            else if(released && carried==Part.SpareLamp)
            {
                shop.RecordInstallAttempt();
                done=lampApproachedSeat && Vector3.Distance(carriedPiece.position,bay.LampSeat.position)<CarrierFitRadius;
                if(done)
                {
                    lampStep=LampStep.SecureRetainer;
                    carriedPiece.SetParent(bay.LampSeat,false);
                    carriedPiece.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                }
            }
            else if(released && carried==Part.Used)
            {
                done=extracted && (InDeposit(carriedPiece.position) || PartPlacementHelper.IsNearCartOrBin(shop,carriedPiece.position));
                if(done)
                {
                    dirtyRemoved=true;
                    bay.FitElement(bay.Dirty,bay.UsedTray.position);
                }
            }
            else if(released)
            {
                Transform target=carried==Part.Spare?bay.Seat:bay.Socket;
                done=carried==Part.Spare ? FilterCanSeat(carriedPiece.position) :
                    Vector3.Distance(carriedPiece.position,target.position)<PlugFitRadius;
                if(done && carried==Part.Spare) {
                    cleanInserted=true;bay.FitElement(bay.Spare,bay.Seat.position);
                }else if(done){
                    lampStep=LampStep.Lit;
                    lampRestoredUntil=Time.unscaledTime+4f;
                    bay.MovePlug(target.position,true,false);
                    WorkshopAtmosphere.CelebrateStep(bay.Socket.position);
                }
            }
            if(!done) {
                if(released)
                {
                    var job=(FirstSedanJob)shop.ActiveJob;
                    if(carried==Part.UsedLamp && extracted)
                        job.ReportPartFeedback(bay.LampSeat,"Old carrier put back. Set it on the USED slot.","旧灯座已放回。请放到工具车的旧件位。");
                    else if(carried==Part.Used && extracted)
                        job.ReportPartFeedback(bay.Seat,"Old filter put back. Set it on the USED tray.","旧滤芯已放回滤盒。请放到工具车的旧件位。");
                    else if(carried==Part.SpareLamp)
                        job.ReportPartFeedback(bay.LampSeat,"Carrier returned. Lower it from above.","灯座已归位。请从上方放入。");
                    else if(carried==Part.Spare)
                        job.ReportPartFeedback(bay.Seat,"Filter returned. Lower it into the slot.","滤芯已归位。请从上方放入槽内。");
                    else if(carried==Part.Plug)
                        job.ReportPartFeedback(bay.Socket,"Plug returned. Line it up with the socket.","插头已退回。请对准插座。");
                }
                if(carried==Part.Plug)bay.MovePlug(carryOrigin,false,false);
                else carriedPiece.SetLocalPositionAndRotation(carryHome,carryRotation);
            }
            if(done) { carrying.Input.Pulse(.31f,.045f); sound?.PlaySocketIn(); }
            carrying.Input.EngineGripLatched=false;
            carrying.Ray.enabled=false;
            bay.ShowFit(null,false,false);
            extracted=false;
            carrying=null; carried=Part.None; carriedPiece=null;
            Refresh();
        }

        Transform AlignmentTarget(Part part) => part switch
        {
            Part.SpareLamp => bay.LampSeat,
            Part.Spare => bay.Seat,
            Part.Plug => bay.Socket,
            _ => null
        };

        bool FilterCanSeat(Vector3 position)
        {
            var delta=bay.Car.Frame.InverseTransformVector(position-bay.Seat.position);
            return filterApproachedSeat && delta.y>=FilterFitBelow && delta.y<FilterFitAbove &&
                new Vector2(delta.x,delta.z).sqrMagnitude<FilterFitLateral*FilterFitLateral;
        }

        bool InDeposit(Vector3 p)
        {
            var rest=carried==Part.Used ? bay.UsedTray : bay.UsedLampRest;
            float radius=carried==Part.Used ? FilterDepositRadius : LampDepositRadius;
            var d=p-rest.position;
            float rise=Vector3.Dot(d,Vector3.up);
            return Vector3.ProjectOnPlane(d,Vector3.up).magnitude<radius && rise>-.03f && rise<DepositAbove;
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
                // Do not let body/fender tool-surface proxies self-occlude recessed cooling hoses or drain/fill valves!
                if(part!=Part.Cooling && clearance>0 && Physics.Raycast(from,path.normalized,out var obstruction,clearance,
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
                if(Vector3.Dot(aimRotation*Vector3.up,bay.Car.Frame.up)>.30f)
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
                    { point=bay.Nut.position; best=Part.Nut; closest=shieldDelta.sqrMagnitude; }
                    var lampDelta=tip-bay.LampRetainer.position-restOffset;
                    if(LampNeedsRatchet && Vector3.Dot(lampDelta,bay.Car.Frame.up)>=-.021f && lampDelta.sqrMagnitude<closest)
                    { point=bay.LampRetainer.position; best=Part.LampRetainer; bestFitting=-1; }
                }
                impact=point;near=best!=Part.None;fitting=bestFitting;return best;
            }
            if(!withTool && !hand.Input.HoldsPart)
            {
                if(!FilterFitted)
                {
                    if(!clipA) Test(Part.ClipA,bay.Clips[0].position,.048f);
                    if(!clipB) Test(Part.ClipB,bay.Clips[1].position,.048f);
                    if(clipA && clipB && !dirtyRemoved) Test(Part.Used,bay.Dirty.position,.068f);
                    if(dirtyRemoved && !cleanInserted) Test(Part.Spare,bay.Spare.position,.064f);
                    if(cleanInserted) Test(Part.Lid,Point("Airbox lid").position,.072f);
                }
                if(lampStep==LampStep.RemoveCarrier) Test(Part.UsedLamp,bay.UsedLamp.position,.048f);
                if(lampStep==LampStep.FitCarrier) Test(Part.SpareLamp,bay.SpareLamp.position,.050f);
                if(lampStep==LampStep.Connect) Test(Part.Plug,bay.Plug.position,.050f);
                for(int index=-1;index<cooling.FittingCount;index++)
                    if(cooling.Available(index,false)) Test(Part.Cooling,cooling.Contact(index),.066f,index);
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
            bay.TestLamps(LampConnected,true);
            LampTested=LampConnected;
            bay.DrawCable();
        }

        void OnDisable()
        {
            if(IsOpen && bay.Frame && shop && shop.Player) Close();
        }

        internal void ApplyUpgrades(ShiftRun run) => bay?.ApplyUpgrades(run);

        void OnDestroy()
        {
            if(bay!=null && bay.Car)cooling?.Dispose();
            bay?.Dispose();
        }
    }
}

