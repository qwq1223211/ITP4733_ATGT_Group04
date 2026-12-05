using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    // The radiator slides independently of the saddle-mounted fan. All distances
    // are in the vehicle frame used for the two clearance sweeps in the art source.
    internal sealed class AshfordRadiatorService
    {
        enum Phase { Waiting, Drain, Disconnect, Lift, SlideOut, SlideBack, Lower, Reconnect, Fill, Done }
        struct Fitting
        {
            internal string group, remove, install;
            internal Vector3 point;
            internal Vector2 cartSlot;
            internal bool wrench, moves;
            internal Fitting(string g,Vector3 point,Vector2 cartSlot,string remove,string install,bool wrench=false,bool moves=true)
            {
                group=g;this.point=point;this.cartSlot=cartSlot;this.remove=remove;this.install=install;
                this.wrench=wrench;this.moves=moves;
            }
        }
        static readonly Vector3 Header=new Vector3(.035f,.722f,1.850f);
        static readonly Vector3 StandShift=new Vector3(1.22f,0,.030f);
        const float Lift=.600f, Snap=.34f, VerticalSideTolerance=.65f, HorizontalSideTolerance=.72f;
        static readonly Fitting[] fittings={
            new Fitting("RadiatorCap",new Vector3(.255f,.763f,1.850f),new Vector2(-.032f,-.175f),"Remove the pressure cap.","Fit the pressure cap."),
            new Fitting("RadiatorUpperHose",new Vector3(-.289f,.714f,1.799f),new Vector2(-.155f,-.395f),"Disconnect the upper and recovery hoses.","Reconnect the upper and recovery hoses."),
            new Fitting("RadiatorLowerHose",new Vector3(.268f,.585f,1.755f),new Vector2(.098f,-.395f),"Disconnect the lower hose at the water pump.","Reconnect the lower hose."),
            new Fitting("RadiatorOverflowHose",new Vector3(.341f,.744f,1.840f),new Vector2(.114f,-.181f),"Disconnect the recovery hose.","Reconnect the recovery hose."),
            new Fitting("RadiatorUpperStays",new Vector3(-.343f,.7667f,1.897f),Vector2.zero,"Release the left upper stay with the ratchet.","Secure the left upper stay.",true,false),
            new Fitting("RadiatorUpperStays",new Vector3(.343f,.7667f,1.897f),new Vector2(.267f,-.084f),"Release the right stay and lift the pair.","Fit and secure the right upper stay.",true),
            new Fitting("ShieldNut",new Vector3(-.022f,.853f,1.758f),new Vector2(.047f,-.068f),"Undo the shield nut; the shield lifts off with it.","Refit the shield and secure its nut.",true),
            new Fitting("HeatShield",new Vector3(.065f,.822f,1.786f),new Vector2(-.202f,-.068f),"Lift the heat shield off its studs.","Fit the shield onto its studs.")
        };

        readonly SedanEngineView bay;
        readonly WorkshopShift shop;
        readonly WorkshopGrab grab;
        readonly LineRenderer lane;
        readonly Transform marker,drain,fill,stand,markerArrow,bayTargetFrame,standTargetFrame;
        readonly Renderer cue,arrowRenderer;
        readonly TMPro.TextMeshPro markerTag,radGuideTag;
        readonly BoxCollider counter;
        readonly Vector3 originalCartForward;
        readonly Vector3[] restCentres=new Vector3[fittings.Length];
        readonly float[] partHalfHeights=new float[fittings.Length];
        readonly bool[] stored=new bool[fittings.Length];
        readonly bool[] disconnected=new bool[fittings.Length];
        Vector3 lastCartPosition;
        Quaternion lastCartRotation;
        bool nutRemoved;
        Phase phase;
        int fitting;
        WorkshopHandInteractor hand;
        Vector3 stable,shift,startPalm,startShift,raw;
        Quaternion startRotation;
        bool aligned,releasePending;
        internal bool CanCloseHood => phase==Phase.Waiting || phase==Phase.Drain || phase==Phase.Done;
        internal bool IsShieldNut(int index) => index>=0 && fittings[index].group=="ShieldNut";
        internal bool Refitting => phase==Phase.Reconnect;
        internal bool Holding => grab && grab.Held;
        internal bool Complete => phase==Phase.Done;
        const int LeftUpperStay=4, RightUpperStay=5;
        internal bool Started => phase!=Phase.Waiting;
        internal bool InProgress => phase>Phase.Drain && !Complete;
        internal bool Guiding => phase==Phase.Lift || phase==Phase.SlideOut || phase==Phase.SlideBack || phase==Phase.Lower;
        internal bool NeedsTool => (phase==Phase.Disconnect || phase==Phase.Reconnect) && fittings[fitting].wrench;
        internal int FittingCount => fittings.Length;
        internal Transform Action => Started && !Guiding && !Complete ? marker : null;
        internal Transform Target => Guiding ? grab.transform : Action;
        internal Vector3? ReleasedUpperStayForGuide => phase==Phase.Disconnect && fitting==RightUpperStay
            ? Contact(LeftUpperStay) : null;
        internal WorkshopGrab Grip => grab;
        internal Vector3 Displacement => shift;
        internal string Step => phase.ToString();
        internal bool OwnsShieldNut => nutRemoved;

        internal AshfordRadiatorService(SedanEngineView bay,WorkshopShift shop)
        {
            this.bay=bay;this.shop=shop;
            counter=shop.Cart.Find("Counter").GetComponent<BoxCollider>();
            originalCartForward=shop.Cart.forward;
            lastCartPosition=shop.Cart.position;lastCartRotation=shop.Cart.rotation;
            for(int i=0;i<fittings.Length;i++){
                var b=bay.Car.Part(fittings[i].group).GetComponent<Renderer>().bounds;
                restCentres[i]=bay.Car.Frame.InverseTransformPoint(b.center);
                partHalfHeights[i]=b.extents.y;
            }
            marker=bay.At("Cooling service contact",Header);
            var ring=WorkshopProps.Cylinder(marker,"Active fitting marker",Vector3.zero,new Vector3(.036f,.0022f,.036f),SedanEngineView.Amber);
            ring.GetComponent<Collider>().enabled=false;
            cue=ring.GetComponent<Renderer>();
            cue.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            cue.enabled=true;
            markerArrow=WorkshopProps.Node(marker,"Active fitting chevron",new Vector3(0,.095f,0)).transform;
            var pin=WorkshopProps.Box(markerArrow,"Beacon diamond",Vector3.zero,new Vector3(.018f,.018f,.018f),SedanEngineView.Amber);
            pin.GetComponent<Collider>().enabled=false;
            pin.transform.localRotation=Quaternion.Euler(45f,0,45f);
            arrowRenderer=pin.GetComponent<Renderer>();
            arrowRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            markerTag=WorkshopProps.Label(markerArrow,"",new Vector3(0,.034f,0),.016f);
            markerTag.fontStyle=TMPro.FontStyles.Bold;
            markerTag.color=WorkshopMenuStyle.Paper;
            WorkshopLocale.Apply(markerTag);
            marker.rotation=bay.Car.Frame.rotation;
            // Tuck the radiator drain/fill petcock neatly inside the engine bay beside the header tank
            // instead of floating outside the front bumper.
            drain=bay.At("Coolant recovery valve",new Vector3(.345f,.755f,1.825f));
            fill=bay.At("Coolant refill connection",new Vector3(.345f,.760f,1.825f));
            WorkshopToolModels.BuildCoolantPetcockVisuals(drain);
            var hose=bay.Line("Drain line to lower radiator union",.006f,SedanEngineView.Dark,4);
            hose.SetPosition(0,bay.Car.Point(new Vector3(.286f,.354f,1.830f)));
            hose.SetPosition(1,bay.Car.Point(new Vector3(.332f,.420f,1.832f)));
            hose.SetPosition(2,bay.Car.Point(new Vector3(.345f,.590f,1.828f)));hose.SetPosition(3,drain.position+Vector3.down*.014f);
            hose.transform.SetParent(drain,true);hose.enabled=true;
            stand=bay.At("Radiator inspection stand",new Vector3(1.22f,.942f,1.880f));
            stand.rotation=bay.Car.Frame.rotation;
            float standHeight=Mathf.Max(.15f,(stand.position.y-shop.transform.position.y)/bay.Car.Frame.lossyScale.y);
            foreach(float x in new[]{-.220f,.220f}){
                var pad=WorkshopProps.Box(stand,"Rubber saddle",new Vector3(x,-.013f,0),new Vector3(.052f,.026f,.078f),SedanEngineView.Dark);
                pad.GetComponent<Collider>().enabled=false;
                pad.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.MatteRubber;
                var leg=WorkshopProps.Box(stand,"Stand upright",new Vector3(x,-standHeight*.5f,0),new Vector3(.033f,standHeight-.026f,.035f),SedanEngineView.Steel);
                leg.GetComponent<Collider>().enabled=false;
                leg.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.BrushedAlloy;
                var foot=WorkshopProps.Box(stand,"Stand foot",new Vector3(x,-standHeight+.013f,0),new Vector3(.065f,.026f,.32f),SedanEngineView.Dark);
                foot.GetComponent<Collider>().enabled=false;
                foot.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            }
            var cross=WorkshopProps.Box(stand,"Cross rail",new Vector3(0,-.052f,0),new Vector3(.62f,.031f,.036f),SedanEngineView.Steel);
            cross.GetComponent<Collider>().enabled=false;
            cross.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;

            // Translucent emerald target frames + floating guide banner so players NEVER confuse inspect-and-refit with searching the cart!
            standTargetFrame=BuildTargetFrame(stand,"Stand radiator target frame",new Vector3(0f,.26f,0f),new Vector3(.64f,.52f,.10f));
            bayTargetFrame=BuildTargetFrame(bay.At("Bay radiator target host",Header),"Bay radiator target frame",new Vector3(0f,-.18f,0f),new Vector3(.64f,.46f,.10f));
            bayTargetFrame.parent.rotation=bay.Car.Frame.rotation;
            radGuideTag=WorkshopProps.Label(bay.Frame,"",Vector3.zero,.026f);
            radGuideTag.fontStyle=TMPro.FontStyles.Bold;
            radGuideTag.color=SedanEngineView.Green;
            WorkshopLocale.Apply(radGuideTag);
            radGuideTag.gameObject.SetActive(false);

            lane=bay.Line("Radiator lift and alignment guide",.004f,SedanEngineView.Amber,3);
            var t=bay.At("Radiator top tank grip",Header);
            t.rotation=bay.Car.Frame.rotation;
            t.gameObject.SetActive(false);
            var shape=t.gameObject.AddComponent<BoxCollider>();
            shape.isTrigger=true;shape.size=new Vector3(.64f,.24f,.20f);
            grab=WorkshopProps.Grab(t.gameObject,Dropped);
            // XRBaseInteractable removes triggers from its auto-discovered list.
            // Register the dedicated trigger before the first OnEnable.
            grab.colliders.Clear();grab.colliders.Add(shape);
            grab.AllowRayGrab=true;grab.MaxRayGrabDistance=2.25f;
            grab.trackPosition=false;grab.trackRotation=false;grab.attachEaseInTime=0;
            grab.CanGrab=()=>Guiding && bay.Car.HoodDegrees>=61.9f && bay.Frame.gameObject.activeInHierarchy && !shop.Paused && !shop.PanelOpen;
            grab.selectEntered.AddListener(Selected);
            grab.selectExited.AddListener(Exited);
            bay.Points.Add("Radiator grip",grab.transform);
            bay.Points.Add("Cooling action",marker);
            bay.Points.Add("Radiator inspection stand",stand);
            Refresh();
        }

        static Transform BuildTargetFrame(Transform parent,string name,Vector3 localCenter,Vector3 size)
        {
            var host=WorkshopProps.Node(parent,name,localCenter).transform;
            host.gameObject.layer=2;
            var mat=new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
            mat.color=new Color(.16f,.92f,.56f,.36f);
            if(mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",new Color(.16f,.92f,.56f,.36f));
            if(mat.HasProperty("_Surface")) mat.SetFloat("_Surface",1f);
            mat.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite",0);
            mat.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
            var box=WorkshopProps.Box(host,"Ghost volume",Vector3.zero,size,SedanEngineView.Green);
            box.layer=2;
            box.GetComponent<Collider>().enabled=false;
            var r=box.GetComponent<Renderer>();
            r.sharedMaterial=mat;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
            host.gameObject.SetActive(false);
            return host;
        }

        internal void Begin()
        {
            if(phase!=Phase.Waiting)return;
            phase=Phase.Drain;Refresh();Announce();
        }

        static readonly string[] fittingNamesZh={"散热器压力盖","上水管","下水管","溢流管","左上支架","右上支架","隔热罩螺母","隔热罩"};
        static readonly string[] fittingNamesEn={"Pressure cap","Upper hose","Lower hose","Recovery hose","Left stay","Right stay","Shield nut","Heat shield"};

        const int Cap=0, UpperHose=1, OverflowHose=3, ShieldNutIndex=6, HeatShieldIndex=7;
        // The cap, recovery hose and heat shield come off together with their neighbouring main action.
        static bool Companion(int i) => i==Cap || i==OverflowHose || i==HeatShieldIndex;
        static int CompanionOf(int i) => i==UpperHose ? OverflowHose : i==ShieldNutIndex ? HeatShieldIndex : -1;
        int NextDisconnect(){ for(int i=0;i<fittings.Length;i++) if(!disconnected[i] && !Companion(i)) return i; return -1; }
        int NextReconnect(){ for(int i=fittings.Length-1;i>=0;i--) if(disconnected[i] && !Companion(i)) return i; return -1; }
        void SetFitting(int i,bool removing)
        {
            disconnected[i]=removing;
            if(!fittings[i].moves) return;
            stored[i]=removing;
            PoseFitting(i);
            if(fittings[i].group=="ShieldNut") nutRemoved=removing;
        }

        internal string Instruction(int selectedFitting=-1)
        {
            int index=selectedFitting>=0 ? selectedFitting : fitting;
            switch(phase)
            {
                case Phase.Drain: return WorkshopLocale.Tr("Trigger the radiator drain valve: cap off, then drain.", "用扳机按水箱旁排液阀排液（压力盖随之取下）");
                case Phase.Disconnect: return WorkshopLocale.Tr(fittings[index].remove,
                    (fittings[index].wrench?"松开":"用扳机拆")+fittingNamesZh[index]+"。");
                case Phase.Reconnect: return WorkshopLocale.Tr(fittings[index].install,
                    (fittings[index].wrench?"固定":"用扳机装回")+fittingNamesZh[index]+"。");
                case Phase.Lift: return WorkshopLocale.Tr("Grip the top tank. Lift straight to green.", "抓散热器顶部直抬至绿标");
                case Phase.SlideOut: return WorkshopLocale.Tr("Grip and slide the radiator onto the stand.", "抓散热器沿轨滑至侧架");
                case Phase.SlideBack: return WorkshopLocale.Tr("Inspect, then slide back to the green guide.", "检查芯体后滑回绿色导轨");
                case Phase.Lower: return WorkshopLocale.Tr("Lower onto the green saddles, then let go.", "放到绿色底座，然后松手。");
                case Phase.Fill: return WorkshopLocale.Tr("Trigger the radiator refill valve; the cap goes back on.", "用扳机按水箱旁加注阀补冷却液，压力盖随之装回");
                case Phase.Done: return WorkshopLocale.Tr("Cooling circuit refilled.", "冷却回路已重新加注。");
                default: return null;
            }
        }

        void Announce()
        {
            var text=Instruction();
            if(text!=null) shop.SetInstruction(Complete?"Radiator refitted":"Service the radiator",text);
        }

        internal bool Available(int index,bool withTool)
        {
            if(index<0) return !withTool && (phase==Phase.Drain || phase==Phase.Fill);
            if(fittings[index].wrench!=withTool) return false;
            if(Companion(index)) return false;
            if(phase==Phase.Disconnect)
                return !disconnected[index] && (index!=RightUpperStay || disconnected[LeftUpperStay]);
            if(phase==Phase.Reconnect)
                return disconnected[index] && (index!=LeftUpperStay || !disconnected[RightUpperStay]);
            return false;
        }

        internal Vector3 Contact(int index)
        {
            if(index<0) return phase==Phase.Drain ? drain.position : fill.position;
            var f=fittings[index];
            return bay.Car.Point(f.point+(phase==Phase.Reconnect && f.moves?CartShift(index,out _):Vector3.zero));
        }

        internal void Act(int index,bool withTool)
        {
            if(!Available(index,withTool)) return;
            if(phase==Phase.Drain)
            {
                SetFitting(Cap,true);
                bay.SetSteam(false);
                bay.SplashCoolant(drain.position,false);
                WorkshopAtmosphere.PlayCoolantFlow();
                phase=Phase.Disconnect;
                fitting=NextDisconnect();
            }
            else if(phase==Phase.Fill)
            {
                SetFitting(Cap,false);
                bay.SplashCoolant(fill.position,true);
                WorkshopAtmosphere.PlayCoolantFlow();
                WorkshopAtmosphere.CelebrateStep(fill.position);
                phase=Phase.Done;
            }
            else{
                bool removing=phase==Phase.Disconnect;
                int companion=CompanionOf(index);
                if(removing){
                    SetFitting(index,true);if(companion>=0)SetFitting(companion,true);
                    fitting=NextDisconnect();
                    if(fitting<0){fitting=fittings.Length-1;phase=Phase.Lift;}
                }else{
                    if(companion>=0)SetFitting(companion,false);SetFitting(index,false);
                    fitting=NextReconnect();
                    if(fitting<0){fitting=0;phase=Phase.Fill;}
                }
            }
            Refresh();Announce();
        }

        // Park the signed-off meshes on the existing cart using their real
        // bounds. The cart can rotate or relocate when the player changes station.
        Vector3 CartShift(int index,out float yaw)
        {
            var f=fittings[index];
            yaw=Vector3.SignedAngle(originalCartForward,shop.Cart.forward,bay.Car.Frame.up);
            var slot=shop.Cart.TransformPoint(new Vector3(f.cartSlot.x,0,f.cartSlot.y));
            slot.y=counter.bounds.max.y+partHalfHeights[index];
            Vector3 spun=f.point+Quaternion.AngleAxis(yaw,Vector3.up)*(restCentres[index]-f.point);
            return bay.Car.Frame.InverseTransformPoint(slot)-spun;
        }

        void PoseFitting(int index)
        {
            var f=fittings[index];
            float yaw=0;
            var delta=stored[index]?CartShift(index,out yaw):Vector3.zero;
            bay.Car.Pose(f.group,f.point,Vector3.up,yaw,delta);
        }

        void FollowCart()
        {
            if(shop.Cart.position==lastCartPosition && shop.Cart.rotation==lastCartRotation)return;
            lastCartPosition=shop.Cart.position;lastCartRotation=shop.Cart.rotation;
            for(int i=0;i<stored.Length;i++)if(stored[i])PoseFitting(i);
            if(phase==Phase.Reconnect && fittings[fitting].moves)
                marker.position=bay.Car.Point(fittings[fitting].point+CartShift(fitting,out _));
            bay.PlaceToolMat(shop);
        }

        void Selected(SelectEnterEventArgs args)
        {
            hand=args.interactorObject as WorkshopHandInteractor;
            if(!hand)return;
            if(shop.ActiveJob is FirstSedanJob job) job.ClearPartFeedback(grab.transform);
            startPalm=bay.Car.Frame.InverseTransformPoint(hand.transform.position);
            startRotation=hand.transform.rotation;
            raw=startShift=shift;aligned=true;releasePending=false;
        }

        void Exited(SelectExitEventArgs args)
        {
            releasePending=!args.isCanceled && hand && shop.Player.HandOperational(hand.transform) && !shop.Paused && !shop.PanelOpen;
            if(releasePending)SampleHand();
            else Rollback();
            hand=null;
        }

        void SampleHand()
        {
            raw=startShift+bay.Car.Frame.InverseTransformPoint(hand.transform.position)-startPalm;
            float alongRaw=Vector3.Dot(raw-Vector3.up*Lift,StandShift)/StandShift.sqrMagnitude;
            // Smooth single-motion carry: lift straight to stand OR carry from stand straight down into engine bay!
            if(phase==Phase.Lift && (raw.y>=.24f && alongRaw>.14f || (raw-(Vector3.up*Lift+StandShift)).magnitude<=Snap*1.4f))
            {
                phase=Phase.SlideOut;
                stable=Vector3.up*Lift;
            }
            else if(phase==Phase.SlideBack && (alongRaw<.28f && raw.y<.52f || raw.magnitude<=Snap*1.4f))
            {
                phase=Phase.Lower;
                stable=Vector3.up*Lift;
            }
            bool vertical=phase==Phase.Lift || phase==Phase.Lower;
            if(vertical)shift=Vector3.up*Mathf.Clamp(raw.y,0,Lift);
            else {
                shift=Vector3.up*Lift+StandShift*Mathf.Clamp01(alongRaw);
            }
            float tol=vertical ? VerticalSideTolerance : HorizontalSideTolerance;
            aligned=(raw-shift).magnitude<tol && Quaternion.Angle(startRotation,hand.transform.rotation)<155f;
            if(aligned) stable=shift;
            Apply();
        }

        internal void Tick()
        {
            FollowCart();
            if(Action && marker && marker.gameObject.activeInHierarchy)
            {
                float t=Time.unscaledTime;
                float pulse=1f+Mathf.Sin(t*6f)*.18f;
                marker.localScale=new Vector3(pulse,1f,pulse);
                if(markerArrow)
                {
                    markerArrow.localPosition=new Vector3(0,.092f+Mathf.Sin(t*5f)*.014f,0);
                    if(shop && shop.Player && shop.Player.Head && markerTag)
                    {
                        var away=markerTag.transform.position-shop.Player.Head.position;
                        if(away.sqrMagnitude>.001f) markerTag.transform.rotation=Quaternion.LookRotation(away,Vector3.up);
                    }
                }
            }
            if(radGuideTag && radGuideTag.gameObject.activeInHierarchy && shop && shop.Player && shop.Player.Head)
            {
                var away=radGuideTag.transform.position-shop.Player.Head.position;
                if(away.sqrMagnitude>.001f) radGuideTag.transform.rotation=Quaternion.LookRotation(away,Vector3.up);
            }
            if(!Guiding)return;
            if(hand && grab.Held){
                if(!shop.Player.HandOperational(hand.transform)){Interrupt();return;}
                SampleHand();
            }
        }

        void Dropped(WorkshopGrab item)
        {
            if(!Guiding || !releasePending){Rollback();return;}
            releasePending=false;
            Vector3 standGoal=Vector3.up*Lift+StandShift;
            Vector3 topGoal=Vector3.up*Lift;
            // Allow single-motion drop directly onto the stand (skipping mid-air release at Lift)
            // OR directly into the engine-bay seat (skipping mid-air release at SlideBack)!
            if((phase==Phase.Lift || phase==Phase.SlideOut) && ((raw-standGoal).magnitude<=Snap*1.35f || (shift-standGoal).magnitude<=Snap))
            {
                stable=shift=standGoal;
                phase=Phase.SlideBack;
                WorkshopAtmosphere.PlayHoodClunk();
                WorkshopAtmosphere.CelebrateStep(grab.transform.position);
                shop.Inform(WorkshopLocale.Tr("Radiator core inspected — fins clear! Carry it back into the green bay slot.", "水箱芯体检查完毕，散热片畅通！请抓起装回车头绿框。"));
                shop.Player.Pulse(grab.transform,.26f,.045f);
                Refresh();Announce();
                return;
            }
            if((phase==Phase.SlideBack || phase==Phase.Lower) && (raw.magnitude<=Snap*1.35f || shift.magnitude<=Snap))
            {
                stable=shift=Vector3.zero;
                phase=Phase.Reconnect;
                fitting=NextReconnect();
                WorkshopAtmosphere.PlayHoodClunk();
                shop.Player.Pulse(grab.transform,.28f,.05f);
                Refresh();Announce();
                return;
            }
            bool vertical=phase==Phase.Lift || phase==Phase.Lower;
            Vector3 end=phase==Phase.Lift || phase==Phase.SlideBack?topGoal:
                        phase==Phase.SlideOut?standGoal:Vector3.zero;
            if((raw-end).magnitude<=Snap || (aligned && (shift-end).magnitude<=Snap*.75f)){
                stable=shift=end;
                bool inspectedOnStand=phase==Phase.SlideOut;
                switch(phase){
                    case Phase.Lift:phase=Phase.SlideOut;break;
                    case Phase.SlideOut:phase=Phase.SlideBack;break;
                    case Phase.SlideBack:phase=Phase.Lower;break;
                    case Phase.Lower:phase=Phase.Reconnect;fitting=NextReconnect();break;
                }
                WorkshopAtmosphere.PlayHoodClunk();
                if(inspectedOnStand)
                {
                    WorkshopAtmosphere.CelebrateStep(grab.transform.position);
                    shop.Inform(WorkshopLocale.Tr("Radiator core inspected — fins clear! Carry it back into the green bay slot.", "水箱芯体检查完毕，散热片畅通！请抓起装回车头绿框。"));
                }
                shop.Player.Pulse(grab.transform,.26f,.045f);
                Refresh();Announce();
            }else{
                if(!vertical && (raw-shift).magnitude<HorizontalSideTolerance*1.5f) stable=shift;
                Rollback();
                if(!aligned)
                {
                    shop.SetInstruction("Align the radiator","Carry the radiator to the green target frame and release.");
                    if(shop.ActiveJob is FirstSedanJob job)
                        job.ReportPartFeedback(grab.transform,"Carry to the green frame.","移至绿色目标框后松手");
                }
            }
        }

        internal void Interrupt()
        {
            if(grab && grab.Held && grab.interactionManager)
                grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            hand=null;releasePending=false;Rollback();
        }

        void Rollback(){shift=stable;Apply();}

        void Apply()
        {
            if(!grab || !bay.Car)return;
            bay.Car.Pose("Radiator",Header,Vector3.up,0,shift);
            grab.transform.SetPositionAndRotation(bay.Car.Point(Header+shift),bay.Car.Frame.rotation);
            if(grab.TryGetComponent<Rigidbody>(out var body))body.position=grab.transform.position;
            lane.enabled=Guiding && Holding;
            if(lane.enabled){
                bool vertical=phase==Phase.Lift || phase==Phase.Lower;
                var a=vertical?Vector3.zero:Vector3.up*Lift;
                var b=vertical?Vector3.up*Lift:Vector3.up*Lift+StandShift;
                lane.SetPosition(0,bay.Car.Point(Header+a));lane.SetPosition(1,bay.Car.Point(Header+(a+b)*.5f));lane.SetPosition(2,bay.Car.Point(Header+b));
                var goal=phase==Phase.Lift || phase==Phase.SlideBack?Vector3.up*Lift:phase==Phase.SlideOut?Vector3.up*Lift+StandShift:Vector3.zero;
                lane.sharedMaterial=WorkshopProps.Finish(aligned && (raw-goal).magnitude<Snap?SedanEngineView.Green:SedanEngineView.Amber);
            }
        }

        internal void Resume(){FollowCart();Refresh();if(Started)Announce();}

        void Refresh()
        {
            drain.gameObject.SetActive(phase==Phase.Drain || phase==Phase.Fill);
            stand.gameObject.SetActive(Started && !Complete);
            marker.gameObject.SetActive(Action!=null);
            grab.gameObject.SetActive(Guiding);
            lane.enabled=Guiding && Holding;
            bool toStand=phase==Phase.Lift || phase==Phase.SlideOut;
            bool toBay=phase==Phase.SlideBack || phase==Phase.Lower;
            if(standTargetFrame) standTargetFrame.gameObject.SetActive(toStand);
            if(bayTargetFrame) bayTargetFrame.gameObject.SetActive(toBay);
            if(radGuideTag)
            {
                radGuideTag.gameObject.SetActive(Guiding);
                if(toStand)
                {
                    radGuideTag.transform.SetPositionAndRotation(stand.position+Vector3.up*.64f,
                        Quaternion.LookRotation(-bay.Car.Frame.forward,Vector3.up));
                    radGuideTag.text=WorkshopLocale.Tr("▼ Place radiator on inspection stand","▼ 抓水箱放到侧边检视架");
                }
                else if(toBay)
                {
                    radGuideTag.transform.SetPositionAndRotation(bay.Car.Point(Header)+Vector3.up*.54f,
                        Quaternion.LookRotation(-bay.Car.Frame.forward,Vector3.up));
                    radGuideTag.text=WorkshopLocale.Tr("✓ Core clear! Refit radiator into green slot","✓ 散热芯完好！抓起装回车头绿框");
                }
            }
            if(Action){
                if(phase==Phase.Drain || phase==Phase.Fill)marker.position=phase==Phase.Drain?drain.position:fill.position;
                else {
                    var f=fittings[fitting];
                    marker.position=bay.Car.Point(f.point+(phase==Phase.Reconnect && f.moves?CartShift(fitting,out _):Vector3.zero));
                }
                var cueMat=WorkshopProps.Finish(NeedsTool?SedanEngineView.Amber:SedanEngineView.Green);
                cue.sharedMaterial=cueMat;
                if(arrowRenderer) arrowRenderer.sharedMaterial=cueMat;
                if(markerTag)
                {
                    string tag=phase==Phase.Drain
                        ? WorkshopLocale.Tr("▼ Drain valve (Trigger)","▼ 排液阀（扳机）")
                        : phase==Phase.Fill
                            ? WorkshopLocale.Tr("▼ Refill valve (Trigger)","▼ 加注阀（扳机）")
                            : NeedsTool
                                ? WorkshopLocale.Tr($"▼ {fittingNamesEn[fitting]} (Ratchet)",$"▼ {fittingNamesZh[fitting]}（棘轮）")
                                : WorkshopLocale.Tr($"▼ {fittingNamesEn[fitting]} (Trigger)",$"▼ {fittingNamesZh[fitting]}（扳机）");
                    if(markerTag.text!=tag) markerTag.text=tag;
                    markerTag.color=NeedsTool ? SedanEngineView.Amber : SedanEngineView.Green;
                }
            }
            Apply();
        }

        internal void Dispose()
        {
            Interrupt();
            foreach(var f in fittings)if(f.moves)bay.Car.Pose(f.group,f.point,Vector3.right,0,Vector3.zero);
            bay.Car.Pose("Radiator",Header,Vector3.up,0,Vector3.zero);
        }
    }
}
