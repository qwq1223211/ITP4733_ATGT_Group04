using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    internal sealed class AshfordFirstTicketGuidance : MonoBehaviour
    {
        const float HintDelay=4f, TagWidth=.37f, TagHeight=.089f;
        static readonly Color RedInk=new Color32(142,49,37,255);
        static readonly string[] CardEnglish={"Left headlamp","Air filter","Cooling circuit","Wiper blade","Body wash"};
        static readonly string[] CardChinese={"左前灯","空气滤芯","冷却系统","雨刷片","车身清洗"};
        static readonly string[] HoodActions={"Grip the driver's door handle.","Pull the lever above the pedals.",
            "Pull the safety catch toward you.","Grip the front edge and lift."};
        static readonly string[] HoodActionsZh={"抓住驾驶侧门把手。","向后拉踏板上方的拉手。",
            "朝自己拉前盖下保险扣","抓住前盖边缘，向上抬。"};
        static readonly Vector2[] PlateSamples={Vector2.zero,new Vector2(-1,-1),new Vector2(1,-1),
            new Vector2(-1,1),new Vector2(1,1)};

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
        readonly RaycastHit[] cueOcclusionHits=new RaycastHit[24];
        readonly LineRenderer[] edges=new LineRenderer[2], checks=new LineRenderer[5];
        readonly GameObject[] warnings=new GameObject[4];
        readonly Door[] doors=new Door[4];
        readonly TextMeshPro[] cardLines=new TextMeshPro[5];
        readonly float[] checkPop=new float[5];
        readonly Vector3[] checkBaseScale=new Vector3[5];
        Transform card, serviceTag, beacon, hidden, lastTarget, feedbackTarget;
        TextMeshPro header, ticketTitle, ticketFoot, tagText;
        LineRenderer pin;
        Topic lastTopic, lastWorkTopic;
        Cue displayed;
        float requestedUntil, forceCueUntil, stalled, dwell, opacity, tagDepth=.77f, feedbackUntil;
        string feedbackEnglish, feedbackChinese;
        bool tagOnRight;
        AudioSource cardSound;
        Material lightInk, tagInk;
        Mesh cardCheckboxes;

        internal void Build(FirstSedanJob owner, WorkshopShift workshop)
        {
            job=owner;
            shop=workshop;
            hands=new[]{shop.Player.LeftHand.GetComponent<WorkshopHandInteractor>(),shop.Player.RightHand.GetComponent<WorkshopHandInteractor>()};
            var inkShader=Shader.Find("Universal Render Pipeline/Unlit");
            lightInk=new Material(inkShader) {name="Ashford cue ink",color=WorkshopMenuStyle.Amber};
            for(int i=0;i<edges.Length;i++)
            {
                edges[i]=Stroke(transform,"Proximity edge",lightInk,.0018f,true);
                edges[i].useWorldSpace=true;
                edges[i].positionCount=16;
                edges[i].enabled=false;
            }
            for(int i=0;i<doors.Length;i++) BuildDoor(i,new[]{"DoorFL","DoorFR","DoorRL","DoorRR"}[i]);
            var dot=Cylinder(transform,"Delayed catch cue",Vector3.zero,Vector3.one*.006f,WorkshopMenuStyle.Amber);
            dot.GetComponent<Collider>().enabled=false;
            var dotRenderer=dot.GetComponent<Renderer>();
            dotRenderer.sharedMaterial=lightInk;
            dotRenderer.shadowCastingMode=ShadowCastingMode.Off;
            beacon=dot.transform;
            dot.SetActive(false);
            BuildCard();
            BuildServiceTag();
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
            var counter=shop.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
            var at=shop.Cart.InverseTransformPoint(new Vector3(counter.center.x,counter.max.y,counter.center.z));
            card=Node(shop.Cart,"Handwritten service note",at+new Vector3(.359f,.155f,-.196f)).transform;
            card.localRotation=Quaternion.Euler(52f,-90f,2f);
            CardBox("Clipboard",new Vector3(0,0,.006f),new Vector3(.355f,.246f,.010f),WorkshopMenuStyle.Charcoal);
            CardBox("Duplicate sheet",new Vector3(.002f,-.0015f,.0008f),new Vector3(.336f,.230f,.003f),new Color32(174,155,121,255));
            CardBox("Work order paper",Vector3.zero,new Vector3(.333f,.226f,.002f),WorkshopMenuStyle.Paper);
            CardBox("Steel clamp",new Vector3(.075f,.111f,-.003f),new Vector3(.113f,.018f,.007f),new Color32(85,82,74,255));
            CardBox("Clamp lip",new Vector3(.075f,.104f,-.007f),new Vector3(.095f,.004f,.003f),new Color32(130,120,100,255));
            var mount=Box(shop.Cart,"Ticket clip mount",at+new Vector3(.371f,.042f,-.196f),
                new Vector3(.055f,.086f,.122f),WorkshopMenuStyle.Charcoal);
            mount.GetComponent<Collider>().enabled=false;
            mount.transform.SetParent(card,true);

            header=Print("Station",-.145f,.092f,.014f);
            ticketTitle=Print("Work order title",-.145f,.061f,.027f,FontStyles.Bold);
            var pressInk=WorkshopMenuStyle.Ink(WorkshopMenuStyle.InkDark);
            for(int i=0;i<cardLines.Length;i++)
            {
                float y=.027f-i*.024f;
                cardLines[i]=Print(CardEnglish[i],-.112f,y,.020f);
                var check=Stroke(card,"Completed check",WorkshopMenuStyle.Ink(RedInk),.0038f,false);
                check.positionCount=3;
                check.SetPosition(0,new Vector3(-.147f,y+.001f,-.0032f));
                check.SetPosition(1,new Vector3(-.141f,y-.007f,-.0032f));
                check.SetPosition(2,new Vector3(-.126f,y+.011f,-.0032f));
                check.enabled=false;
                checks[i]=check;
            }
            BuildCheckboxes(pressInk);
            ticketFoot=Print("Repair order notice",-.145f,-.095f,.0135f);
            cardSound=card.gameObject.AddComponent<AudioSource>();
            cardSound.playOnAwake=false;
            cardSound.spatialBlend=1f;
            cardSound.minDistance=1.2f;
            cardSound.maxDistance=6f;
        }

        void BuildCheckboxes(Material ink)
        {
            var vertices=new System.Collections.Generic.List<Vector3>();
            var triangles=new System.Collections.Generic.List<int>();
            const float stroke=.00075f;
            Quad(-.145f,.04225f,.145f,.04375f);
            for(int i=0;i<cardLines.Length;i++)
            {
                float y=.027f-i*.024f;
                float left=-.146f, right=-.131f, bottom=y-.008f, top=y+.007f;
                Quad(left-stroke,bottom-stroke,right+stroke,bottom+stroke);
                Quad(left-stroke,top-stroke,right+stroke,top+stroke);
                Quad(left-stroke,bottom+stroke,left+stroke,top-stroke);
                Quad(right-stroke,bottom+stroke,right+stroke,top-stroke);
            }
            cardCheckboxes=new Mesh {name="Work order form printing"};
            cardCheckboxes.SetVertices(vertices);
            cardCheckboxes.SetTriangles(triangles,0);
            var print=Node(card,"Job checkboxes",Vector3.zero);
            print.AddComponent<MeshFilter>().sharedMesh=cardCheckboxes;
            var renderer=print.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=ink;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;

            void Quad(float left,float bottom,float right,float top)
            {
                const float depth=-.0026f;
                int first=vertices.Count;
                vertices.Add(new Vector3(left,bottom,depth));
                vertices.Add(new Vector3(left,top,depth));
                vertices.Add(new Vector3(right,top,depth));
                vertices.Add(new Vector3(right,bottom,depth));
                triangles.Add(first);
                triangles.Add(first+1);
                triangles.Add(first+2);
                triangles.Add(first);
                triangles.Add(first+2);
                triangles.Add(first+3);
            }
        }

        void CardBox(string name,Vector3 at,Vector3 size,Color color)
        {
            var item=Box(card,name,at,size,color);
            item.GetComponent<Collider>().enabled=false;
            var renderer=item.GetComponent<Renderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            if(name=="Work order paper") renderer.sharedMaterial=WorkshopMenuStyle.Ink(color);
        }

        TextMeshPro Print(string title,float x,float y,float size,FontStyles style=FontStyles.Normal)
        {
            var text=Label(card,"",new Vector3(x,y,-.0035f),size);
            text.name=title;
            text.alignment=TextAlignmentOptions.MidlineLeft;
            text.rectTransform.pivot=new Vector2(0,.5f);
            text.color=((Color)WorkshopMenuStyle.InkDark).linear;
            text.fontStyle=style;
            WorkshopLocale.Apply(text);
            return text;
        }

        void RefreshCardLanguage()
        {
            header.text=WorkshopLocale.Tr("ASHFORD MOTOR SERVICE   /   BAY 01","阿什福德汽车维修站  /  01 号工位");
            ticketTitle.text=WorkshopLocale.Tr("Ashford 64 work order","Ashford 64 维修工单");
            for(int i=0;i<cardLines.Length;i++) cardLines[i].text=WorkshopLocale.Tr(CardEnglish[i],CardChinese[i]);
            RefreshFooter();
        }

        void RefreshFooter()
        {
            bool ready=job.Wash.Clean && job.Engine.Complete && job.Wiper.Complete;
            ticketFoot.text=ready
                ? WorkshopLocale.Tr("READY FOR HANDOVER","维修完成，可交车")
                : WorkshopLocale.Tr("Repairs in any order","维修顺序不限");
        }

        void BuildServiceTag()
        {
            serviceTag=Node(transform,"Contextual service tag",Vector3.zero).transform;
            var panel=Box(serviceTag,"Charcoal tag",Vector3.zero,new Vector3(TagWidth,TagHeight,.004f),WorkshopMenuStyle.Charcoal);
            panel.GetComponent<Collider>().enabled=false;
            var renderer=panel.GetComponent<Renderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            tagInk=new Material(Shader.Find("Universal Render Pipeline/Unlit")) {name="Service tag ink"};
            tagInk.renderQueue=(int)RenderQueue.Transparent-10;
            tagInk.SetFloat("_Surface",1f);
            tagInk.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            tagInk.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            tagInk.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            tagInk.SetInt("_SrcBlendAlpha",(int)BlendMode.One);
            tagInk.SetInt("_DstBlendAlpha",(int)BlendMode.OneMinusSrcAlpha);
            tagInk.SetInt("_ZWrite",0);
            renderer.sharedMaterial=tagInk;

            tagText=Label(serviceTag,"",new Vector3(0,0,-.0038f),.034f);
            tagText.name="Service action";
            tagText.enableWordWrapping=true;
            tagText.overflowMode=TextOverflowModes.Truncate;
            tagText.enableAutoSizing=true;
            tagText.fontSizeMin=3.35f;
            tagText.fontSizeMax=4f;
            tagText.rectTransform.sizeDelta=new Vector2(.335f,.073f)/tagText.transform.localScale.x;
            WorkshopLocale.Apply(tagText);
            pin=Stroke(serviceTag,"Contact marker",lightInk,.0024f,false);
            pin.useWorldSpace=true;
            pin.positionCount=3;
            serviceTag.gameObject.SetActive(false);
        }

        internal void Report(Transform anchor,string english,string chinese)
        {
            feedbackTarget=anchor;
            feedbackEnglish=english;
            feedbackChinese=chinese;
            feedbackUntil=Time.unscaledTime+2.25f;
        }

        internal void ClearFeedback(Transform anchor)
        {
            if(anchor==feedbackTarget) feedbackUntil=0;
        }

        enum Topic { None, Hood, Lamp, Filter, Cooling, Ratchet, Wiper, Wash, Cart, Feedback }
        struct Cue
        {
            internal Topic Topic;
            internal Transform Target;
            internal string Copy;
            internal float Score;
            internal bool Compact;
        }

        void UpdateServiceTag(bool working)
        {
            var head=shop.Player.Head;
            var cue=working ? ChooseCue(head) : default;
            bool same=cue.Topic==lastTopic && cue.Target==lastTarget;
            if(!same) dwell=0;
            lastTopic=cue.Topic;
            lastTarget=cue.Target;
            if(cue.Score>0) dwell+=Time.unscaledDeltaTime;
            bool show=working && cue.Score>0 && (cue.Score>=2f || dwell>.23f);
            opacity=working ? Mathf.MoveTowards(opacity,show?1f:0f,Time.unscaledDeltaTime*(show?8f:4f)) : 0;
            serviceTag.gameObject.SetActive(opacity>.001f);
            if(opacity<=.001f) return;

            if(show)
            {
                displayed=cue;
                if(cue.Topic==Topic.Lamp && !job.Engine.LampTested ||
                   cue.Topic==Topic.Filter && !job.Engine.FilterFitted ||
                   cue.Topic==Topic.Cooling && !job.Engine.RadiatorRefitted ||
                   cue.Topic==Topic.Wiper && !job.Wiper.Complete)
                    lastWorkTopic=cue.Topic;
                tagText.text=cue.Copy;
            }
            PlaceTag(head,displayed);
            var fill=(Color)WorkshopMenuStyle.Charcoal;
            fill.a=.96f*opacity;
            tagInk.color=fill;
            var text=(Color)(displayed.Topic==Topic.Feedback ? WorkshopMenuStyle.Down : WorkshopMenuStyle.Paper);
            text.a=opacity;
            tagText.color=text;
            pin.enabled=show && opacity>.65f && PointToTarget(head,displayed);
        }

        Cue ChooseCue(Transform head)
        {
            var engine=job.Engine;
            var wiper=job.Wiper;
            bool requested=Time.unscaledTime<requestedUntil;
            bool tips=shop.Tips || requested;
            var best=new Cue();
            void Offer(Topic topic,Transform target,string copy,float score,bool compact=false)
            {
                if(!target || string.IsNullOrEmpty(copy) || score<=best.Score) return;
                best=new Cue {Topic=topic,Target=target,Copy=copy,Score=score,Compact=compact};
            }
            float FocusPoint(Vector3 point,float limit,float alignment)
            {
                var offset=point-head.position;
                float dot=Vector3.Dot(head.forward,offset.normalized);
                return offset.sqrMagnitude<limit*limit && dot>alignment ? dot : 0;
            }
            float Focus(Transform target,float limit=1.36f,float alignment=.89f) =>
                target ? FocusPoint(target.position,limit,alignment) : 0;
            float Near(Transform target,float range=.17f)
            {
                if(!target || (target.position-head.position).sqrMagnitude>1.65f*1.65f) return 0;
                foreach(var hand in hands)
                    if(shop.Player.HandOperational(hand.transform) &&
                        (hand.transform.position-target.position).sqrMagnitude<range*range)
                        return 1.7f;
                return 0;
            }
            // A centered, visible contact outranks passive proximity to another repair.
            // Keep it below seated tools, held parts, and feedback, with the existing dwell.
            float DirectContact(Transform target)
            {
                float focus=Focus(target,1.65f,.99f);
                return focus>0 && ClearServiceContact(head,target.position) ? .9f+focus : 0;
            }
            float RecallCooling(Transform target)
            {
                float direct=DirectContact(target);
                if(direct>0 || !target || !(engine.ReleasedCoolingStayForGuide is Vector3 released)) return direct;
                if((target.position-head.position).sqrMagnitude>=1.65f*1.65f) return 0;

                // Help can continue from the stay just released. Keep a deliberate lamp gaze available.
                float previous=FocusPoint(released,1.36f,.99f);
                if(previous<=Focus(engine.LampSource,1.36f,.99f)) return 0;
                return ClearServiceContact(head,released) && ClearServiceContact(head,target.position)
                    ? .9f+previous : 0;
            }
            float Local(Transform target) => Mathf.Max(Focus(target),Near(target));
            float Holding(bool held) => held ? 3f : 0f;
            float Highest(float a,float b,float c,float d) => Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d));
            float Recall(Topic topic) => requested && lastWorkTopic==topic ? .55f : 0f;

            if(Time.unscaledTime<feedbackUntil)
                Offer(Topic.Feedback,feedbackTarget,WorkshopLocale.Tr(feedbackEnglish,feedbackChinese),2.9f);
            if(!job.HoodOpen && tips)
            {
                var step=job.HoodLatchStep;
                var target=step==FirstSedanJob.HoodStep.DriverDoor ? DriverDoorContact : job.HoodCue;
                var copy=WorkshopLocale.Tr(HoodActions[(int)step],HoodActionsZh[(int)step]);
                if(step==FirstSedanJob.HoodStep.DriverDoor && Time.unscaledTime<forceCueUntil)
                    copy=WorkshopLocale.Tr("Open driver's door. Pull hood lever.","开驾驶门，拉车内开盖杆");
                Offer(Topic.Hood,target,copy,
                    Mathf.Max(Local(target),Time.unscaledTime<forceCueUntil?2.8f:requested?.3f:0f));
            }
            if(job.HoodOpen)
            {
                var socket=engine.RatchetCueTarget;
                // The fitted socket keeps the stroke arrow. The tag shrinks once it seats.
                Offer(Topic.Ratchet,socket,engine.RatchetCue,4f,engine.RatchetCueSeated);
                if(engine.LampJustRestored)
                    Offer(Topic.Lamp,engine.Point("Left energized reflector"),
                        WorkshopLocale.Tr("Left lamp works.","左前灯已恢复。"),2.6f,true);
                else if(tips && !engine.LampTested)
                    Offer(Topic.Lamp,engine.LampGuideTarget,engine.LampInstruction,
                        Highest(Local(engine.LampGuideTarget),Local(engine.LampSource),Holding(engine.HoldingLamp),Recall(Topic.Lamp)));
                if(engine.FilterJustFitted)
                    Offer(Topic.Filter,engine.FilterGuideTarget,
                        WorkshopLocale.Tr("Air filter fitted.","新空气滤芯已装好。"),2.5f,true);
                else if(tips && !engine.FilterFitted)
                {
                    var filter=engine.FilterGuideTarget;
                    Offer(Topic.Filter,filter,engine.FilterInstruction,
                        Highest(Local(filter),Focus(engine.Point("Airbox seat")),Holding(engine.HoldingFilter),Recall(Topic.Filter)));
                    if(engine.ClipNeedsRelease(0))
                    {
                        var clip=engine.Point("Left airbox clip");
                        Offer(Topic.Filter,clip,engine.FilterInstruction,DirectContact(clip));
                    }
                    if(engine.ClipNeedsRelease(1))
                    {
                        var clip=engine.Point("Right airbox clip");
                        Offer(Topic.Filter,clip,engine.FilterInstruction,DirectContact(clip));
                    }
                }
                if(tips || engine.HoldingRadiator)
                {
                    var cooling=engine.CoolingTarget;
                    var ratchet=engine.CoolingGuideNeedsRatchet ? shop.Player.RatchetTip.GetComponentInParent<WorkshopGrab>() : null;
                    bool ratchetOnCart=ratchet && ratchet.transform.parent==engine.Point("Ratchet pickup tray");
                    string instruction=ratchetOnCart
                        ? WorkshopLocale.Tr("Take the ratchet from the cart.","到工具车拿棘轮扳手。") : engine.CoolingInstruction;
                    float ongoing=requested && engine.CoolingInProgress
                        ? Mathf.Max(.44f,RecallCooling(cooling)) : 0f;
                    Offer(Topic.Cooling,cooling,instruction,
                        Highest(Local(cooling),Holding(engine.HoldingRadiator),Recall(Topic.Cooling),ongoing));
                }
            }
            var wiperTarget=wiper.GuideTarget;
            if(tips || wiper.HoldingBlade || wiper.TestRunning)
                Offer(Topic.Wiper,wiperTarget,wiper.Instruction,
                    Highest(Local(wiperTarget),Focus(wiper.ServicePoint),Holding(wiper.HoldingBlade || wiper.TestRunning),
                        wiper.Complete?0f:Recall(Topic.Wiper)),
                    wiper.Complete);
            if(tips && !job.Wash.Clean)
            {
                float washScore=Local(job.Wash.Hook);
                if(job.Engine.Complete && job.Wiper.Complete)
                    washScore=Mathf.Max(washScore,requested?1.5f:.6f);
                Offer(Topic.Wash,job.Wash.Hook,WorkshopLocale.Tr("Grip the gun. Hold trigger to spray.","拿起水枪，按住扳机喷水。"),
                    washScore);
            }
            if(requested && best.Score<1f)
            {
                if(best.Topic==Topic.None)
                {
                    if(!job.Wash.Clean)
                        return new Cue {Topic=Topic.Wash,Target=job.Wash.Hook,Score=2.3f,
                            Copy=WorkshopLocale.Tr("Wash the car: gun is on your right.","清洗车身：水枪在右侧支架上。")};
                    if(!job.HoodOpen && !engine.Complete && job.HoodCue)
                        return new Cue {Topic=Topic.Hood,Target=job.HoodCue,Score=2.3f,
                            Copy=WorkshopLocale.Tr("Grip the front edge and lift.","抓住引擎盖前缘直接向上抬。")};
                    if(!wiper.Complete && wiper.GuideTarget)
                        return new Cue {Topic=Topic.Wiper,Target=wiper.GuideTarget,Score=2.3f,Copy=wiper.Instruction};
                    return new Cue {Topic=Topic.Cart,Target=card,Score=2.3f,
                        Copy=job.Wash.Clean && engine.Complete && wiper.Complete
                            ? WorkshopLocale.Tr("All done! Press HAND OVER on the cart.","全部完成！点击工具车「交车」结账。")
                            : WorkshopLocale.Tr("See the work order on the cart.","查看工具车上的工单。")};
                }
                best.Score=2.4f;
            }
            return best;
        }

        bool ClearServiceContact(Transform head,Vector3 target)
        {
            var delta=target-head.position;
            // Check the baked contact surfaces, not the navigation box around the whole car.
            bool backfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                int count=Physics.RaycastNonAlloc(head.position,delta.normalized,cueOcclusionHits,
                    Mathf.Max(0,delta.magnitude-.03f),WorkshopToolSurface.Mask,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                    if(WorkshopToolSurface.Contains(cueOcclusionHits[i].collider)) return false;
                return true;
            }
            finally { Physics.queriesHitBackfaces=backfaces; }
        }

        void PlaceTag(Transform head,Cue cue)
        {
            var camera=head.GetComponent<Camera>();
            var target=camera.WorldToViewportPoint(cue.Target ? cue.Target.position : head.position+head.forward);
            // A position at the upper edge opposite the contact leaves the grip and socket clear.
            if(target.z<=0 || target.x>.52f) tagOnRight=false;
            else if(target.x<.44f) tagOnRight=true;
            if(target.y>.72f && target.y<.91f)
            {
                float center=tagOnRight?.77f:.23f;
                if(Mathf.Abs(center-target.x)<.23f) tagOnRight=!tagOnRight;
            }
            float x=tagOnRight?.77f:.23f, y=.83f;
            const float preferred=.77f;
            float halfWidth=cue.Compact?.12f:.175f;
            float depth=preferred;
            foreach(var corner in PlateSamples)
            {
                var point=camera.ViewportToWorldPoint(new Vector3(x+corner.x*halfWidth,y+corner.y*.048f,preferred));
                var ray=point-head.position;
                if(Physics.Raycast(head.position,ray.normalized,out var hit,ray.magnitude,
                    Physics.DefaultRaycastLayers | WorkshopToolSurface.Mask,QueryTriggerInteraction.Ignore))
                    depth=Mathf.Min(depth,preferred*hit.distance/ray.magnitude-.033f);
            }
            depth=Mathf.Max(camera.nearClipPlane+.08f,depth);
            tagDepth=Mathf.Min(depth,Mathf.MoveTowards(tagDepth,depth,Time.unscaledDeltaTime*1.4f));
            float width=Vector3.Distance(camera.ViewportToWorldPoint(new Vector3(0,y,tagDepth)),
                camera.ViewportToWorldPoint(new Vector3(1,y,tagDepth)));
            float height=Vector3.Distance(camera.ViewportToWorldPoint(new Vector3(x,0,tagDepth)),
                camera.ViewportToWorldPoint(new Vector3(x,1,tagDepth)));
            serviceTag.localScale=Vector3.one*Mathf.Min(width*halfWidth*2/TagWidth,height*.096f/TagHeight);
            serviceTag.SetPositionAndRotation(camera.ViewportToWorldPoint(new Vector3(x,y,tagDepth)),head.rotation);
        }

        bool PointToTarget(Transform head,Cue cue)
        {
            if(!cue.Target || cue.Compact || cue.Topic==Topic.Feedback || cue.Topic==Topic.Cart) return false;
            var delta=cue.Target.position-head.position;
            if(delta.sqrMagnitude>1.4f*1.4f || Vector3.Dot(head.forward,delta.normalized)<.84f) return false;
            var tip=cue.Target.position+Vector3.up*.029f;
            pin.SetPosition(0,tip+Vector3.up*.022f-head.right*.011f);
            pin.SetPosition(1,tip);
            pin.SetPosition(2,tip+Vector3.up*.022f+head.right*.011f);
            return true;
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
            Mark(0,job.Engine.LampTested);
            Mark(1,job.Engine.FilterFitted);
            Mark(2,job.Engine.RadiatorRefitted && job.Engine.ShieldTight);
            Mark(3,job.Wiper.Complete);
            Mark(4,job.Wash.Clean);
            for(int i=0;i<checkPop.Length;i++)
            {
                if(checkPop[i]<=0f || !checks[i]) continue;
                checkPop[i]=Mathf.MoveTowards(checkPop[i],0f,Time.unscaledDeltaTime*3.8f);
                checks[i].transform.localScale=checkBaseScale[i]*(1f+.32f*Mathf.Sin(checkPop[i]*Mathf.PI));
            }
            RefreshFooter();
            warnings[0].SetActive(!job.Engine.LampTested);
            warnings[1].SetActive(!job.Engine.FilterFitted);
            warnings[2].SetActive(!job.Engine.RadiatorRefitted || !job.Engine.ShieldTight);
            warnings[3].SetActive(!job.Wiper.Complete);

            bool working=!shop.Paused && !shop.PanelOpen && !shop.Player.Suspended;
            for(int i=0;i<hands.Length;i++) UpdateHand(i,working);
            UpdateServiceTag(working);
            UpdateBeacon(working);
        }

        void Mark(int index,bool complete)
        {
            if(complete==checks[index].enabled) return;
            checks[index].enabled=complete;
            if(complete)
            {
                if(checkBaseScale[index]==Vector3.zero) checkBaseScale[index]=checks[index].transform.localScale;
                checkPop[index]=1f;
                var fxTarget=index switch
                {
                    0 => job.Car.Part("LampFrontLReceiver"),
                    1 => job.Engine.Point("Airbox seat"),
                    2 => job.Car.Part("Radiator"),
                    3 => job.Car.Part("Wiper16Arm"),
                    _ => null
                };
                Vector3 fxPos=fxTarget ? fxTarget.position+Vector3.up*.06f : job.Car.Frame.position+Vector3.up*1.1f;
                WorkshopAtmosphere.CelebrateStep(fxPos);
                if(hands!=null)
                    foreach(var hand in hands)
                        if(hand && shop.Player.HandOperational(hand.transform)) hand.Pulse(.16f,.05f);
            }
            var audio=job.Car.GetComponent<PartAudio>();
            if(complete && audio && audio.complete) cardSound.PlayOneShot(audio.complete,.40f);
        }

        void UpdateHand(int index,bool working)
        {
            var hand=hands[index];
            Transform target=null;
            Vector3 palm=hand.transform.position;
            if(working && shop.Player.HandOperational(hand.transform))
            {
                if(job.HoodOpen) target=job.Engine.LampHandTarget(hand);
                if(!target && job.HoodOpen) target=job.Engine.UsedFilterHandTarget(hand);
                if(!target && job.HoodOpen && job.Engine.CarryingFilter(hand)) target=job.Engine.Point("Airbox seat");
                else if(job.HoodOpen && shop.Player.RatchetHand==hand) target=job.Engine.CurrentNut;
                else if(!target && !hand.HoldsPart && !job.Engine.HandOccupied(hand)) target=NearTarget(palm);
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
                if(job.Engine.LampSource) Consider(job.Engine.LampSource);
            }
            return nearest;
        }

        void UpdateBeacon(bool working)
        {
            var target=job.HoodOpen ? null : job.HoodCue;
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
            bool show=forced || (looking && !handNear && stalled>=HintDelay && shop.Tips);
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
            if(tagInk) Destroy(tagInk);
            if(cardCheckboxes) Destroy(cardCheckboxes);
        }
    }
}
