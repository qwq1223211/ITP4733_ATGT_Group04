using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    internal sealed class AshfordFirstTicketGuidance : MonoBehaviour
    {
        const float HintDelay=20f;
        static readonly Color BlueInk=new Color32(34,51,69,255), RedInk=new Color32(166,44,47,255);
        static TMP_FontAsset handwriting;

        sealed class Door
        {
            internal string Name;
            internal Transform Contact;
            internal Renderer Handle;
            internal BoxCollider WalkProxy;
            internal bool Open;
            internal float Angle;
        }

        FirstSedanJob job;
        WorkshopShift shop;
        WorkshopHandInteractor[] hands;
        readonly Transform[] lastNear=new Transform[2];
        readonly LineRenderer[] edges=new LineRenderer[2];
        readonly LineRenderer[] strikes=new LineRenderer[4];
        readonly GameObject[] warnings=new GameObject[4];
        readonly Door[] doors=new Door[4];
        Transform card, hidden, beacon;
        TextMeshPro handoverNote, hoodNote, hoodPrompt, hoodAction, hoodLocation;
        readonly TextMeshPro[] cardLines=new TextMeshPro[4];
        LineRenderer hoodLeader, coolingPin;
        float requestedUntil, coolingDepth=.74f;
        static readonly Vector2[] CoolingPlateSamples =
        {
            Vector2.zero, new Vector2(-.14f,-.056f), new Vector2(.14f,-.056f),
            new Vector2(-.14f,.056f), new Vector2(.14f,.056f)
        };
        bool guideInView;
        static readonly string[] CardEnglish={"Wash body","Fix left lamp","Replace filter","Cooling + wipers"};
        static readonly string[] CardChinese={"清洗车身","修理左前灯","换空气滤芯","冷却系统和雨刷"};
        static readonly string[] HoodTitles={"1 / 4   DRIVER DOOR","2 / 4   HOOD RELEASE","3 / 4   SAFETY CATCH","4 / 4   LIFT THE HOOD"};
        static readonly string[] HoodTitlesZh={"1 / 4   找到驾驶门","2 / 4   拉开车内锁","3 / 4   拨动车头保险扣","4 / 4   抬起前盖"};
        static readonly string[] HoodActions={"Grip the driver door handle","Grip the lever and pull back","Grip the catch and pull toward you","Grip the front edge and lift"};
        static readonly string[] HoodActionsZh={"用侧握键抓驾驶侧门把手。","用侧握键抓踏板上方的拉手，向后拉。","抓住前盖下的小扣，朝自己拉。","抓前盖边缘，向上抬。"};
        float stalled, forceCueUntil;
        AudioSource cardSound;
        Material lightInk, strikeInk;

        internal void Build(FirstSedanJob owner, WorkshopShift workshop)
        {
            job=owner;
            shop=workshop;
            hands=new[]{shop.Player.LeftHand.GetComponent<WorkshopHandInteractor>(),shop.Player.RightHand.GetComponent<WorkshopHandInteractor>()};
            var inkShader=Shader.Find("Universal Render Pipeline/Unlit");
            lightInk=new Material(inkShader) {name="Ashford cue ink",color=new Color32(157,224,211,255)};
            strikeInk=new Material(inkShader) {name="Red pencil",color=RedInk};
            for(int i=0;i<edges.Length;i++)
            {
                edges[i]=Stroke(transform,"Proximity edge",lightInk,.0018f,true);
                edges[i].useWorldSpace=true;
                edges[i].positionCount=16;
                edges[i].enabled=false;
            }
            for(int i=0;i<doors.Length;i++) BuildDoor(i,new[]{"DoorFL","DoorFR","DoorRL","DoorRR"}[i]);
            var dot=Cylinder(transform,"Delayed catch cue",Vector3.zero,Vector3.one*.006f,BlueInk);
            dot.GetComponent<Collider>().enabled=false;
            var dotRenderer=dot.GetComponent<Renderer>();
            dotRenderer.sharedMaterial=lightInk;
            dotRenderer.shadowCastingMode=ShadowCastingMode.Off;
            beacon=dot.transform;
            dot.SetActive(false);
            BuildCard();
            BuildHoodPrompt();
            BuildWarnings();
            WorkshopLocale.Changed+=RefreshCardLanguage;
            RefreshCardLanguage();
        }

        internal Transform DriverDoorContact => doors[0].Contact;
        internal bool DriverDoorAccessible => doors[0].Angle>.55f;
        internal void FlashDriverDoorCue() { forceCueUntil=Time.unscaledTime+12f; RequestGuidance(); }
        internal void RequestGuidance() { requestedUntil=Time.unscaledTime+12f; }

        internal bool IsDoorWalkProxy(Collider shape)
        {
            foreach(var door in doors)
                if(door!=null && door.WalkProxy==shape) return true;
            return false;
        }

        internal Vector3 AllowDoorEscape(Vector3 lower,Vector3 upper,float radius,Vector3 step)
        {
            foreach(var door in doors)
                if(WorkshopPlayer.TryWalkEscape(door.WalkProxy,lower,upper,radius,out var exit) && Vector3.Dot(step,exit)<0)
                    step=Vector3.ProjectOnPlane(step,exit);
            return step;
        }

        void BuildDoor(int index,string name)
        {
            var handle=job.Car.Part(name+"_OuterHandle");
            var touch=Node(transform,name+" door pull",Vector3.zero);
            touch.SetActive(false);
            var handleMesh=handle.GetComponent<Renderer>();
            touch.transform.SetPositionAndRotation(handleMesh.bounds.center,job.Car.Frame.rotation);
            var door=new Door{Name=name,Contact=touch.transform,Handle=handleMesh};
            doors[index]=door;
            // A query-only door volume keeps stick movement from crossing the swung panel.
            // Ignore Raycast isolates it from hand selection, and a trigger never pushes the rig.
            var proxy=Node(job.Car.Frame,name+" walk clearance",Vector3.zero);
            proxy.layer=WorkshopToolSurface.Layer;
            door.WalkProxy=proxy.AddComponent<BoxCollider>();
            door.WalkProxy.isTrigger=true;
            door.WalkProxy.size=new Vector3(.105f,.70f,name[4]=='F'?.99f:.90f);
            door.WalkProxy.enabled=false;
            var shape=touch.AddComponent<BoxCollider>();
            shape.isTrigger=true;
            shape.size=new Vector3(.11f,.079f,.19f);
            var grip=touch.AddComponent<MechanicalGrip>();
            grip.colliders.Clear();
            grip.colliders.Add(shape);
            grip.selectEntered.AddListener(args=>
            {
                if(!shop.Player.HandOperational(args.interactorObject.transform)) return;
                door.Open=!door.Open;
                job.Car.GetComponent<PartAudio>()?.PlayRelease();
            });
            touch.SetActive(true);
        }

        void BuildCard()
        {
            if(!handwriting)
            {
                var font=Resources.Load<Font>("Kalam-Regular");
                if(font) handwriting=TMP_FontAsset.CreateFontAsset(font,64,7,
                    UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,512,512,AtlasPopulationMode.Dynamic,false);
            }
            var counter=shop.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
            var at=shop.Cart.InverseTransformPoint(new Vector3(counter.center.x,counter.max.y,counter.center.z));
            card=Node(shop.Cart,"Handwritten service note",at+new Vector3(-.079f,.002f,.470f)).transform;
            card.localRotation=Quaternion.Euler(90f,0,2f);
            var paper=Box(card,"Ivory paper",Vector3.zero,new Vector3(.332f,.213f,.002f),new Color32(239,229,195,255));
            paper.GetComponent<Collider>().enabled=false;
            paper.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
            var tape=Box(card,"Masking tape",new Vector3(0,.101f,-.0014f),new Vector3(.089f,.022f,.001f),new Color32(215,195,138,255));
            tape.transform.localRotation=Quaternion.Euler(0,0,-8f);
            tape.GetComponent<Collider>().enabled=false;
            tape.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
            Vector2[][] symbols={
                new[]{new Vector2(0,.012f),new Vector2(-.009f,-.002f),new Vector2(-.007f,-.009f),new Vector2(0,-.012f),new Vector2(.007f,-.009f),new Vector2(.009f,-.002f),new Vector2(0,.012f)},
                new[]{new Vector2(-.011f,.009f),new Vector2(.003f,.009f),new Vector2(.008f,.004f),new Vector2(.008f,-.004f),new Vector2(.003f,-.009f),new Vector2(-.011f,-.009f),new Vector2(-.011f,.009f)},
                new[]{new Vector2(-.011f,-.008f),new Vector2(-.011f,.008f),new Vector2(-.006f,-.008f),new Vector2(0,.008f),new Vector2(.006f,-.008f),new Vector2(.011f,.008f)},
                new[]{new Vector2(-.011f,-.006f),new Vector2(-.008f,.006f),new Vector2(0,.010f),new Vector2(.008f,.006f),new Vector2(.011f,-.006f),new Vector2(0,-.002f),new Vector2(-.011f,-.006f)}
            };
            for(int i=0;i<cardLines.Length;i++)
            {
                float y=.061f-i*.042f;
                var text=Label(card,CardEnglish[i],new Vector3(-.103f,y,-.0018f),.033f);
                text.name=CardEnglish[i];
                cardLines[i]=text;
                text.alignment=TextAlignmentOptions.MidlineLeft;
                text.rectTransform.pivot=new Vector2(0,.5f);
                text.rectTransform.sizeDelta=new Vector2(3.3f,1f);
                text.color=BlueInk;
                if(handwriting) text.font=handwriting;
                else text.fontStyle=FontStyles.Italic;
                text.transform.localRotation=Quaternion.Euler(0,0,i%2==0 ? 2f : -2f);
                var icon=Stroke(card,"Ink icon",Finish(BlueInk),.0021f,false);
                icon.positionCount=symbols[i].Length;
                for(int p=0;p<symbols[i].Length;p++)
                    icon.SetPosition(p,new Vector3(-.135f+symbols[i][p].x,y+symbols[i][p].y,-.0022f));
                var strike=Stroke(card,"Red ink strike",strikeInk,.0033f,false);
                strike.positionCount=3;
                strike.SetPosition(0,new Vector3(-.11f,y-.009f,-.0028f));
                strike.SetPosition(1,new Vector3(.012f,y+.001f,-.0028f));
                strike.SetPosition(2,new Vector3(i==3?.145f:.111f,y+.008f,-.0028f));
                strike.enabled=false;
                strikes[i]=strike;
            }
            hoodNote=Label(card,"",new Vector3(0,.088f,-.0021f),.023f);
            hoodNote.color=BlueInk;
            handoverNote=Label(card,"Stations  /  Hand over",new Vector3(0,-.087f,-.0021f),.024f);
            handoverNote.color=BlueInk;
            handoverNote.gameObject.SetActive(false);
            cardSound=card.gameObject.AddComponent<AudioSource>();
            cardSound.playOnAwake=false;
            cardSound.spatialBlend=1f;
            cardSound.minDistance=1.2f;
            cardSound.maxDistance=6f;
        }

        void RefreshCardLanguage()
        {
            for(int i=0;i<cardLines.Length;i++)
            {
                var text=cardLines[i];
                if(!text) continue;
                text.text=WorkshopLocale.Tr(CardEnglish[i],CardChinese[i]);
                WorkshopLocale.Apply(text);
            }
            hoodNote.text=WorkshopLocale.Tr("Engine work starts at the driver door.","发动机维修从驾驶门开始。");
            handoverNote.text=WorkshopLocale.Tr("Stations  /  Hand over","到工具车交车");
            WorkshopLocale.Apply(hoodNote);
            WorkshopLocale.Apply(handoverNote);
        }

        void BuildHoodPrompt()
        {
            var marker=Node(transform,"First hood walkthrough",Vector3.zero).transform;
            var panel=Box(marker,"Workshop instruction plate",Vector3.zero,new Vector3(.64f,.185f,.007f),BlueInk);
            panel.GetComponent<Collider>().enabled=false;
            var plate=panel.GetComponent<Renderer>();
            plate.shadowCastingMode=ShadowCastingMode.Off;
            plate.receiveShadows=false;
            hoodPrompt=Label(marker,"",new Vector3(0,.054f,-.005f),.050f);
            hoodPrompt.color=new Color32(157,224,211,255);
            hoodAction=Label(marker,"",new Vector3(0,0,-.005f),.039f);
            hoodLocation=Label(marker,"",new Vector3(0,-.054f,-.005f),.033f);
            hoodLocation.color=new Color32(255,207,147,255);
            WorkshopLocale.Apply(hoodPrompt);
            WorkshopLocale.Apply(hoodAction);
            WorkshopLocale.Apply(hoodLocation);
            hoodLeader=Stroke(marker,"Next grip pointer",lightInk,.006f,false);
            hoodLeader.useWorldSpace=true;
            hoodLeader.positionCount=3;
            coolingPin=Stroke(marker,"Cooling fitting tip",lightInk,.0025f,false);
            coolingPin.useWorldSpace=true;
            coolingPin.positionCount=3;
            coolingPin.enabled=false;
            marker.gameObject.SetActive(false);
        }

        void UpdateHoodPrompt(bool working)
        {
            var step=job.CurrentHoodStep;
            var marker=hoodPrompt.transform.parent;
            bool show=working && (shop.Tips || Time.unscaledTime<requestedUntil);
            marker.gameObject.SetActive(show);
            if(!show) { coolingDepth=.74f; return; }

            var head=shop.Player.Head;
            var frame=job.Car.Frame;
            var side=frame.forward;
            Transform anchor;
            string title, action, location;
            var engine=job.Engine;
            var coolingTarget=engine.CoolingTarget;
            // Free-form repair: after operating the recovery valve, do not let the lamp
            // or filter take over the instructions while the cooling circuit is apart.
            bool cooling=job.HoodOpen && coolingTarget && (engine.CoolingInProgress ||
                (engine.LampTested && engine.FilterFitted) ||
                LookingAtCoolingValve(head,coolingTarget.position));
            if(step!=FirstSedanJob.HoodStep.Done)
            {
                anchor=step==FirstSedanJob.HoodStep.DriverDoor ? DriverDoorContact : job.HoodCue;
                title=WorkshopLocale.Tr(HoodTitles[(int)step],HoodTitlesZh[(int)step]);
                action=WorkshopLocale.Tr(HoodActions[(int)step],HoodActionsZh[(int)step]);
                location=step==FirstSedanJob.HoodStep.DriverDoor
                    ? WorkshopLocale.Tr("Left lamp out. Open hood.","左前灯不亮，先打开前盖检查。")
                    : WorkshopLocale.Tr("Follow the marked grip","找指线末端标出的握点。");
                if((int)step<=(int)FirstSedanJob.HoodStep.CabinRelease) side=-frame.right;
            }
            else if(!job.HoodOpen && !engine.Complete)
            {
                anchor=job.HoodCue ? job.HoodCue : DriverDoorContact;
                title=WorkshopLocale.Tr("REOPEN HOOD","重新打开前盖");
                action=anchor==DriverDoorContact ? WorkshopLocale.Tr(HoodActions[0],HoodActionsZh[0]) :
                    WorkshopLocale.Tr("Follow the same latch sequence.","按车内拉手、车头保险扣、抬盖的顺序操作。");
                location=WorkshopLocale.Tr("Engine work is not finished.","发动机舱的工单还没做完。");
            }
            else if(!cooling && !engine.LampTested)
            {
                anchor=engine.LampGuideTarget;
                title=WorkshopLocale.Tr("LEFT HEADLAMP IS OUT","左前灯不亮");
                action=engine.LampInstruction;
                location=WorkshopLocale.Tr("Confirm the left lamp lights.","左前灯亮起后，这项才算完成。");
            }
            else if(!cooling && !engine.FilterFitted)
            {
                anchor=engine.FilterGuideTarget;
                title=WorkshopLocale.Tr("AIR FILTER IS DIRTY","空气滤芯积灰");
                action=engine.FilterInstruction;
                location=WorkshopLocale.Tr("Open the clips, swap the element, refit the lid.","开卡扣、换滤芯、扣回盖子。");
            }
            else if(cooling)
            {
                anchor=coolingTarget;
                title=WorkshopLocale.Tr("COOLING SYSTEM SERVICE","检修冷却系统");
                action=engine.CoolingInstruction;
                location=engine.CoolingNeedsRatchet
                    ? shop.Player.RatchetHeld
                        ? WorkshopLocale.Tr("Seat the socket, then rock your wrist.","套筒对准标记后，来回转手腕。")
                        : WorkshopLocale.Tr("Get the ratchet from the tool cart.","去工具车拿棘轮扳手。")
                    : WorkshopLocale.Tr("Follow the mark on the current part.","按当前部件的标记操作。");
                if(engine.HoldingRadiator)
                    location=WorkshopLocale.Tr("Follow the guide rails by the radiator.","沿散热器旁的导轨移动。");
            }
            else if(!job.Wiper.Complete)
            {
                anchor=job.Wiper.GuideTarget;
                title=WorkshopLocale.Tr("WIPER LEAVES STREAKS","雨刷刮不干净");
                action=job.Wiper.Instruction;
                location=WorkshopLocale.Tr("Replace the blade and run one sweep.","更换雨刷片后做一次刮扫测试。");
            }
            else if(!job.Wash.Clean)
            {
                anchor=job.Wash.Hook;
                title=WorkshopLocale.Tr("WASH THE SEDAN","清洗车身");
                action=WorkshopLocale.Tr("Grip the gun. Hold trigger to spray.","侧握键拿水枪，按住扳机喷水。");
                location=WorkshopLocale.Tr("Rinse both sides, front, rear and top.","冲洗车身两侧、前后和顶部。");
            }
            else
            {
                anchor=shop.TravelKey;
                title=WorkshopLocale.Tr("REPAIR CHECKS PASSED","维修检查已通过");
                action=WorkshopLocale.Tr("Use Hand over at the service cart.","到工具车按「交车」。");
                location=WorkshopLocale.Tr("Lamp, filter, cooling, wiper and wash done.","前灯、滤芯、冷却系统、雨刷及清洗均已完成。");
            }
            if(!anchor) { marker.gameObject.SetActive(false); return; }

            var target=anchor.position;
            if(cooling && job.HoodOpen)
            {
                ShowCoolingGuide(marker,head,target,title,action,location);
                return;
            }
            coolingDepth=.74f;
            coolingPin.enabled=false;
            var look=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            look=look.sqrMagnitude<.01f ? frame.forward : look.normalized;
            var offset=target-head.position;
            var relative=Vector3.ProjectOnPlane(offset,Vector3.up);
            var worldSpot=target+Vector3.up*.35f+side*.17f;
            float aim=Vector3.Dot(look,relative.normalized);
            bool far=offset.sqrMagnitude>(guideInView?1.95f:2.20f)*(guideInView?1.95f:2.20f);
            guideInView=far || (relative.magnitude>.32f && aim<(guideInView?.86f:.72f)) ||
                Time.unscaledTime<requestedUntil && offset.sqrMagnitude>1.10f*1.10f;
            var at=worldSpot;
            float guideScale=1f;
            if(guideInView)
            {
                // In the opening pose the wash rack fills much of the lower view.
                // Reserve clear space above it, and keep the sign in front of solid scenery.
                var reach=look*.69f+Vector3.up*.17f;
                float range=reach.magnitude;
                if(Physics.Raycast(head.position,reach/range,out var obstruction,range,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    range=Mathf.Max(.25f,obstruction.distance-.055f);
                at=head.position+reach.normalized*range;
                guideScale=.76f*range/.71f;
            }
            marker.localScale=Vector3.one*guideScale;
            var facing=at-head.position;
            if(facing.sqrMagnitude<.01f) facing=look;
            marker.SetPositionAndRotation(at,Quaternion.LookRotation(facing));

            if(guideInView && relative.magnitude>.5f && (aim<.95f || far))
            {
                float heading=Vector3.SignedAngle(look,relative,Vector3.up);
                location=(Mathf.Abs(heading)>28f ? heading>0 ?
                    WorkshopLocale.Tr("Turn right", "向右转") : WorkshopLocale.Tr("Turn left", "向左转") :
                    WorkshopLocale.Tr("Walk ahead", "往前走")) + "   /   " + location;
            }
            FitLine(hoodPrompt,title,.050f);
            FitLine(hoodAction,action,.039f);
            FitLine(hoodLocation,location,.033f);
            hoodLeader.enabled=!guideInView;
            if(guideInView) return;
            hoodLeader.SetPosition(0,at-marker.up*.094f);
            hoodLeader.SetPosition(1,target+side*.075f+Vector3.up*.09f);
            hoodLeader.SetPosition(2,target+side*.023f);
        }

        static bool LookingAtCoolingValve(Transform head,Vector3 target)
        {
            var offset=target-head.position;
            return offset.sqrMagnitude<1.35f*1.35f &&
                Vector3.Dot(head.forward,offset.normalized)>.96f;
        }

        void ShowCoolingGuide(Transform marker,Transform head,Vector3 target,string title,string action,string location)
        {
            // No large panel or leader over the hood, even when the player leans in.
            // Lock the text to the edge of the view; only a tiny pointing mark lives by the fitting.
            var camera=head.GetComponent<Camera>();
            const float preferredDepth=.74f;
            var targetOnScreen=camera.WorldToViewportPoint(target);
            float x=targetOnScreen.z>0f && targetOnScreen.x<.38f ? .80f : .20f;
            // A fixed 74 cm placement can end up behind nearby workshop geometry.
            // Size in view space so pulling the plate forward does not cover the work.
            float clearDepth=preferredDepth;
            foreach(var sample in CoolingPlateSamples)
            {
                var point=camera.ViewportToWorldPoint(new Vector3(x+sample.x,.82f+sample.y,preferredDepth));
                var ray=point-head.position;
                if(Physics.Raycast(head.position,ray.normalized,out var hit,ray.magnitude,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    clearDepth=Mathf.Min(clearDepth,preferredDepth*hit.distance/ray.magnitude-.045f);
            }
            clearDepth=Mathf.Max(camera.nearClipPlane+.08f,clearDepth);
            coolingDepth=Mathf.Min(clearDepth,Mathf.MoveTowards(coolingDepth,clearDepth,Time.unscaledDeltaTime*.8f));
            float depth=coolingDepth;
            var at=camera.ViewportToWorldPoint(new Vector3(x,.82f,depth));
            float width=Vector3.Distance(camera.ViewportToWorldPoint(new Vector3(0,.82f,depth)),
                camera.ViewportToWorldPoint(new Vector3(1,.82f,depth)));
            float height=Vector3.Distance(camera.ViewportToWorldPoint(new Vector3(x,0,depth)),
                camera.ViewportToWorldPoint(new Vector3(x,1,depth)));
            marker.localScale=Vector3.one*Mathf.Min(width*.32f/.64f,height*.145f/.185f);
            marker.SetPositionAndRotation(at,head.rotation);
            FitLine(hoodPrompt,title,.050f);
            FitLine(hoodAction,action,.039f);
            FitLine(hoodLocation,location,.033f);
            hoodLeader.enabled=false;
            coolingPin.enabled=!job.Engine.HoldingRadiator;
            if(!coolingPin.enabled) return;
            var tip=target+Vector3.up*.025f;
            coolingPin.SetPosition(0,tip+Vector3.up*.032f-head.right*.017f);
            coolingPin.SetPosition(1,tip);
            coolingPin.SetPosition(2,tip+Vector3.up*.032f+head.right*.017f);
        }

        static void FitLine(TextMeshPro label,string value,float nominal)
        {
            value=value ?? "";
            if(label.text==value) return;
            label.text=value;
            float scale=nominal/.4f;
            float width=label.GetPreferredValues(value).x*scale;
            label.transform.localScale=Vector3.one*(scale*Mathf.Min(1f,.59f/Mathf.Max(.01f,width)));
        }

        void BuildWarnings()
        {
            var cluster=Node(transform,"Dashboard warning indicators",Vector3.zero).transform;
            cluster.SetPositionAndRotation(job.Car.Point(new Vector3(-.392f,1.073f,.497f)),job.Car.Frame.rotation);
            for(int i=0;i<warnings.Length;i++)
            {
                var light=Box(cluster,new[]{"Lamp fault","Air filter fault","Cooling fault","Wiper fault"}[i],
                    new Vector3((i-1.5f)*.018f,0,0),new Vector3(.011f,.006f,.002f),RedInk);
                light.GetComponent<Collider>().enabled=false;
                var renderer=light.GetComponent<Renderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.sharedMaterial=lightInk;
                var tint=new MaterialPropertyBlock();
                tint.SetColor("_BaseColor",new Color(1,.30f,.045f,1));
                renderer.SetPropertyBlock(tint);
                warnings[i]=light;
            }
        }

        static LineRenderer Stroke(Transform parent,string title,Material material,float width,bool loop)
        {
            var line=Node(parent,title,Vector3.zero).AddComponent<LineRenderer>();
            line.useWorldSpace=false;
            line.loop=loop;
            line.widthMultiplier=width;
            line.sharedMaterial=material;
            line.shadowCastingMode=ShadowCastingMode.Off;
            line.receiveShadows=false;
            line.numCapVertices=2;
            return line;
        }

        void LateUpdate()
        {
            if(!shop || shop.ActiveJob!=job) return;
            foreach(var door in doors)
            {
                float next=Mathf.MoveTowards(door.Angle,door.Open?1f:0f,Time.deltaTime*2.9f);
                if(Mathf.Approximately(next,door.Angle)) continue;
                door.Angle=next;
                job.Car.SetDoor(door.Name,next);
                bool left=door.Name[5]=='L', front=door.Name[4]=='F';
                var spin=Quaternion.AngleAxis(AshfordServiceCar.DoorAngle(door.Name,next),Vector3.up);
                door.Contact.SetPositionAndRotation(door.Handle.bounds.center,job.Car.Frame.rotation*spin);
                var pivot=AshfordServiceCar.DoorPivot(door.Name);
                var center=new Vector3(left?-.82f:.82f,.69f,front?.222f:-.814f);
                door.WalkProxy.transform.SetLocalPositionAndRotation(pivot+spin*(center-pivot),spin);
                door.WalkProxy.enabled=next>.10f;
            }
            Mark(0,job.Wash.Clean);
            Mark(1,job.Engine.LampTested);
            Mark(2,job.Engine.FilterFitted);
            Mark(3,job.Engine.RadiatorRefitted && job.Wiper.Complete && job.Engine.ShieldTight);
            handoverNote.gameObject.SetActive(job.Wash.Clean && job.Engine.Complete && job.Wiper.Complete);
            warnings[0].SetActive(!job.Engine.LampTested);
            warnings[1].SetActive(!job.Engine.FilterFitted);
            warnings[2].SetActive(!job.Engine.RadiatorRefitted || !job.Engine.ShieldTight);
            warnings[3].SetActive(!job.Wiper.Complete);

            bool working=!shop.Paused && !shop.PanelOpen && !shop.Player.Suspended;
            for(int i=0;i<hands.Length;i++) UpdateHand(i,working);
            UpdateHoodPrompt(working);
            UpdateBeacon(working);
        }

        void Mark(int index,bool complete)
        {
            if(complete==strikes[index].enabled) return;
            strikes[index].enabled=complete;
            var audio=job.Car.GetComponent<PartAudio>();
            if(complete && audio && audio.complete) cardSound.PlayOneShot(audio.complete,.55f);
        }

        void UpdateHand(int index,bool working)
        {
            var hand=hands[index];
            Transform target=null;
            Vector3 palm=hand.transform.position;
            if(working && shop.Player.HandOperational(hand.transform))
            {
                if(job.HoodOpen && job.Engine.CarryingFilter(hand)) target=job.Engine.Point("Airbox seat");
                else if(job.HoodOpen && shop.Player.RatchetHand==hand) target=job.Engine.CurrentNut;
                else if(!hand.HoldsPart && !job.Engine.HandOccupied(hand)) target=NearTarget(palm);
            }
            if(target && target!=lastNear[index] && !hand.HoldsPart && !job.Engine.HandOccupied(hand)) hand.Pulse(.08f,.035f);
            lastNear[index]=target;
            var edge=edges[index];
            edge.enabled=target;
            if(!target) return;
            Vector3 center=target.position;
            var toward=(palm-center).normalized;
            if(toward.sqrMagnitude<.1f) toward=job.Car.Frame.up;
            var rotation=Quaternion.LookRotation(toward);
            float radius=target==job.Engine.Point("Airbox seat")?.086f:.023f;
            if(target.name.EndsWith("door pull",StringComparison.Ordinal)) radius=.046f;
            for(int i=0;i<edge.positionCount;i++)
            {
                float angle=2*Mathf.PI*i/edge.positionCount;
                edge.SetPosition(i,center+rotation*new Vector3(radius*Mathf.Cos(angle),radius*.62f*Mathf.Sin(angle),.006f));
            }
        }

        Transform NearTarget(Vector3 palm)
        {
            Transform nearest=null;
            float distance=.125f*.125f;
            void Consider(Transform target)
            {
                float squared=(target.position-palm).sqrMagnitude;
                if(squared>=distance) return;
                nearest=target;
                distance=squared;
            }
            foreach(var door in doors) Consider(door.Contact);
            if(job.HoodCue) Consider(job.HoodCue);
            if(job.HoodOpen)
            {
                if(job.Engine.ClipNeedsRelease(0)) Consider(job.Engine.Point("Left airbox clip"));
                if(job.Engine.ClipNeedsRelease(1)) Consider(job.Engine.Point("Right airbox clip"));
                if(!job.Engine.LampConnected) Consider(job.Car.Part("LampPlugLatch"));
            }
            return nearest;
        }

        void UpdateBeacon(bool working)
        {
            var target=job.HoodCue ? job.HoodCue : job.HoodOpen && !job.Engine.LampConnected ? job.Car.Part("LampPlugLatch") : null;
            if(target!=hidden) { hidden=target; stalled=0; }
            var head=shop.Player.Head;
            var delta=target ? target.position-head.position : Vector3.zero;
            bool looking=working && target && delta.sqrMagnitude<1.85f*1.85f && Vector3.Dot(head.forward,delta.normalized)>.84f;
            bool handNear=false;
            foreach(var hand in hands)
                if(working && target && shop.Player.HandOperational(hand.transform) && (hand.transform.position-target.position).sqrMagnitude<.062f*.062f)
                    handNear=true;
            // Hide when reached. If the player only brushed past without progressing, allow a new prompt.
            if(handNear) forceCueUntil=0;
            stalled=looking && !handNear ? stalled+Time.unscaledDeltaTime : 0;
            bool forced=working && target && !handNear && Time.unscaledTime<forceCueUntil;
            bool show=forced || (looking && !handNear && stalled>=HintDelay && (!shop.Tips || job.CurrentHoodStep==FirstSedanJob.HoodStep.Done));
            beacon.gameObject.SetActive(show);
            if(show)
            {
                var offset=delta.sqrMagnitude>.0001f ? delta.normalized*.035f : Vector3.zero;
                beacon.position=target.position-offset;
                beacon.localScale=Vector3.one*Mathf.Lerp(.005f,.013f,.5f+.5f*Mathf.Sin(Time.unscaledTime*2.2f));
            }
        }

        void OnDisable()
        {
            if(card) card.gameObject.SetActive(false);
            if(!job || !job.Car) return;
            foreach(var door in doors)
                if(door!=null) { door.Contact.gameObject.SetActive(false); door.WalkProxy.enabled=false; job.Car.SetDoor(door.Name,0); }
        }

        void OnDestroy()
        {
            WorkshopLocale.Changed-=RefreshCardLanguage;
            if(card) Destroy(card.gameObject);
            if(lightInk) Destroy(lightInk);
            if(strikeInk) Destroy(strikeInk);
        }
    }
}
