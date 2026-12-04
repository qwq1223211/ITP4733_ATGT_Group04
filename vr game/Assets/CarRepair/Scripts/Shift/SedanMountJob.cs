using UnityEngine;
using TMPro;
using static CarRepair.WorkshopProps;
using static CarRepair.MechanicalHardware;

namespace CarRepair
{
    // The first customer brings a complete car. Both mounting feet remain on the vehicle.
    public sealed class SedanMountJob : WorkshopJob
    {
        WorkshopShift shop;
        Transform hinge, latch, bay, pivot, foot, seat, engineView, originalCase, goodCover, badCover, oldLever;
        Quaternion initialHinge;
        bool caseVisible, goodVisible, badVisible, leverVisible;
        MechanicalGrip lip, housingGrip, fixedPad, loosePad;
        MechanicalBolt looseBolt;
        SocketFastener[] sockets;
        SocketFastener engaged;
        readonly RatchetStroke stroke=new RatchetStroke();
        AudioSource impact;
        AudioClip knock;
        PartAudio sounds;
        Transform stepPoint;
        TextMeshPro customerNote, requestedHint;
        float helpEnds, charge, resultUntil;
        bool wasTrigger, charging;
        Transform torqueGauge, torqueFill;
        TextMeshPro torqueCaption;
        public bool ShakeConfirmed { get; private set; }
        Vector3 gripStart;
        Quaternion gripOrientation;
        float footGap;
        Mesh hexHead;
        Transform drivingHand;
        float angle, liftStart, angleAtGrip;
        bool released, lifting, assisted, atFender, raised, wasBraced, leftSeat;
        int epoch=-1, help;
        public bool Opened { get; private set; }
        public int Knocks { get; private set; }
        public bool Compared { get; private set; }
        public bool Supported { get; private set; }
        public bool Corrected => looseBolt!=null && looseBolt.Steps>0;
        public bool RatchetSeated => engaged != null && stroke.HasAngleSample && shop.Player.RatchetHeld;
        public bool MountTight => looseBolt != null && looseBolt.Tight;
        public int HelpRequests { get; private set; }
        public bool Verified { get; private set; }
        internal bool HelpVisible => requestedHint && requestedHint.gameObject.activeSelf;
        public override Transform InspectTarget => Opened ? bay : latch;
        public override Transform HoodTarget => InspectTarget;
        // The same observation drives the world hint and the optional inspection panel.
        readonly struct InspectionHint
        {
            public readonly string Text;
            public readonly Transform Target;
            public readonly Vector3 Motion;
            public InspectionHint(string text, Transform target, Vector3 motion = default)
            {
                Text = text;
                Target = target;
                Motion = motion;
            }
        }

        InspectionHint CurrentHint()
        {
            if (!released) return new InspectionHint("Find the hood release.", latch);
            if (!Opened) return new InspectionHint("Lift the hood edge.", lip.transform, Vector3.up * .12f);
            if (!atFender) return new InspectionHint("Step to the fender.", stepPoint);
            var housing = housingGrip.transform;
            if (Verified) return new InspectionHint("Mount repaired. Rock it to hear the difference.", housing);
            if (looseBolt?.Tight == true)
                return shop.Player.ToolsStowed
                    ? new InspectionHint("Rock the housing again. It should stay quiet.", housing, housing.right * .055f)
                    : new InspectionHint("Release your tool before testing the mount.", shop.Player.RatchetHeld ? shop.Player.RatchetSlot : shop.Player.LampSlot);
            if (shop.Player.RatchetHeld && sockets != null)
            {
                var bolt = sockets[1].Socket;
                if (shop.Player.Loosen) return new InspectionHint("Touch the orange lever with your free hand.", shop.Player.RatchetLever);
                if (engaged == null) return new InspectionHint("Seat the socket on the hex bolt at the moving foot.", bolt);
                return new InspectionHint("Hold the trigger until the pointer reaches green, then release.", bolt);
            }
            if (Compared || Supported || Corrected)
                return new InspectionHint("The foot is loose. Take the ratchet from your belt.", shop.Player.RatchetSlot);
            if (Knocks > 0)
                return new InspectionHint("Feel which mounting foot lifts when the housing knocks.", loosePad.transform);
            return new InspectionHint("Rock the filter housing. Listen for the knock.", housing, housing.right * .055f);
        }

        public override Transform HintAnchor => help == 0 || (help == 1 && !(atFender && (Compared || Supported || Corrected || shop.Player.RatchetHeld)))
            ? null : CurrentHint().Target;
        public override Vector3 HintTravel => help < 3 ? Vector3.zero : CurrentHint().Motion;
        public override bool CanTravel => !lifting && !assisted && (!housingGrip || !housingGrip.Hand) &&
            (!loosePad || !loosePad.Hand) && (!fixedPad || !fixedPad.Hand) && (!lip || !lip.Hand);

        public override void Begin(WorkshopShift owner,bool guided)
        {
            shop=owner;
            var car=owner.Sedan;
            hinge=Find(car,"HoodHinge");
            initialHinge=hinge.localRotation;
            hinge.localRotation=Quaternion.identity;
            originalCase=Find(car,"Air cleaner housing");
            goodCover=Find(car,"ValveCover_Serviceable");
            badCover=Find(car,"ValveCover_Damaged");
            goodVisible=goodCover.gameObject.activeSelf;
            badVisible=badCover.gameObject.activeSelf;
            caseVisible=originalCase.gameObject.activeSelf;
            var cover=Anchor(transform,"Installed valve cover",Vector3.zero);
            CopyVisuals(goodCover,cover);
            cover.position+=Find(car,"Mount_ValveCover").position-goodCover.position;
            goodCover.gameObject.SetActive(false);
            badCover.gameObject.SetActive(false);
            sounds=car.GetComponentInChildren<PartAudio>(true);
            var existing=Find(car,"HoodLatch");
            var nose=Anchor(transform,"Front grille",Vector3.zero);
            nose.position=existing.position;
            nose.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(owner.Bay.position-existing.position,Vector3.up));
            latch=Box(nose,"Release hood latch",new Vector3(0,-.018f,-.027f),new Vector3(.13f,.032f,.049f),Orange).transform;
            oldLever=existing.Find("Release lever");
            if(oldLever) { leverVisible=oldLever.gameObject.activeSelf; oldLever.gameObject.SetActive(false); }
            latch.GetComponent<MeshRenderer>().enabled=false;
            var tab=Anchor(nose,"Secondary latch paddle",latch.localPosition);
            // The hit area is generous; only the thin paddle and its return spring show in the grille.
            Box(tab,"Stamped latch tongue",new Vector3(0,0,.001f),new Vector3(.085f,.012f,.048f),Orange);
            Box(tab,"Bent thumb edge",new Vector3(0,-.005f,-.021f),new Vector3(.085f,.021f,.009f),Orange);
            for(int i=-1;i<=1;i++)
                Box(tab,"Thumb rib",new Vector3(.015f*i,.007f,-.005f),new Vector3(.002f,.003f,.022f),Iron);
            tab.SetParent(latch,true);
            Button(latch.gameObject,Unlatch);
            lip=Grip(nose,"Lift hood edge",new Vector3(0,.045f,-.008f),new Vector3(.18f,.044f,.052f),Rubber);
            lipOnHood=hinge.InverseTransformPoint(lip.transform.position);
            lip.gameObject.SetActive(false);
            stepPoint=Pad(nose,"Approach fender",new Vector3(.18f,-.036f,-.050f),new Vector3(.171f,.033f,.064f),Enamel,Approach).transform;
            stepPoint.gameObject.SetActive(false);
            var tag=Anchor(nose,"Driver note",new Vector3(-.21f,.028f,-.043f));
            tag.localRotation=Quaternion.Euler(48f,0,0);
            Box(tag,"Clipped card",Vector3.zero,new Vector3(.235f,.077f,.005f),Iron).GetComponent<Collider>().enabled=false;
            Box(tag,"Card clip",new Vector3(0,.034f,-.003f),new Vector3(.040f,.012f,.008f),Steel).GetComponent<Collider>().enabled=false;
            customerNote=Label(tag,"A knock up front\non rough roads.",new Vector3(0,0,-.004f),.019f);
            customerNote.rectTransform.sizeDelta=new Vector2(8,2);
            requestedHint=Label(transform,"",Vector3.zero,.017f);
            requestedHint.name="Requested inspection hint";
            requestedHint.rectTransform.sizeDelta=new Vector2(9f,2f);
            requestedHint.enableWordWrapping=true;
            requestedHint.gameObject.SetActive(false);
            BuildMount();
            EnableServiceGrips(false);
            Explain();
        }

        static MechanicalGrip Grip(Transform parent,string name,Vector3 pos,Vector3 size,Color color)
        {
            return Box(parent,name,pos,size,color).AddComponent<MechanicalGrip>();
        }

        void EnableServiceGrips(bool enabled)
        {
            housingGrip.enabled=fixedPad.enabled=loosePad.enabled=enabled;
        }

        void BuildMount()
        {
            var bounds=VisualBounds(originalCase);
            engineView=Anchor(transform,"Installed air cleaner",Vector3.zero);
            bay=Anchor(engineView,"Air cleaner mounting rail",Vector3.zero);
            // Mount the cleaner on the front airbox shelf. The long row of fixing points
            // runs fore and aft, so both feet are visible side by side from the wing.
            var hood=Find(shop.Sedan,"HoodPanel").GetComponentInChildren<MeshCollider>(true);
            var lid=new Vector3(bounds.center.x-.045f,bounds.max.y+.16f,bounds.center.z-.31f);
            foreach(float dx in new[]{-.13f,.13f})
                foreach(float dz in new[]{-.17f,.17f})
                {
                    var from=new Vector3(lid.x+dx,2f,lid.z+dz);
                    if(hood && hood.Raycast(new Ray(from,Vector3.down),out var hit,3f))
                        lid.y=Mathf.Min(lid.y,hit.point.y-.058f);
                }
            bay.position=lid+new Vector3(-.092f,.007f,0);
            bay.rotation=Quaternion.Euler(0,90f,0);
            var offset=lid-new Vector3(bounds.center.x,bounds.max.y,bounds.center.z);
            var inlet=new Vector3(bounds.center.x,bounds.center.y+.035f,bounds.max.z);
            var newInlet=inlet+offset;
            var elbow=new Vector3(inlet.x,newInlet.y,inlet.z+.010f);
            Duct(engineView,inlet,elbow);
            Duct(engineView,elbow,newInlet);

            Box(bay,"Fixed cross rail",new Vector3(0,-.016f,0),new Vector3(.27f,.021f,.055f),Iron);
            for(int i=0;i<2;i++)
                Box(bay,"Rail support",new Vector3(i==0?-.102f:.102f,-.050f,.039f),new Vector3(.035f,.075f,.090f),Iron);
            pivot=Anchor(bay,"Fixed side pivot",Vector3.left*.102f);
            var casting=Anchor(pivot,"Filter case casting",Vector3.zero);
            CopyVisuals(originalCase,casting);
            casting.position+=offset;
            originalCase.gameObject.SetActive(false);
            Box(pivot,"Straight mounting strap",new Vector3(.102f,.006f,.012f),new Vector3(.25f,.012f,.050f),Steel);
            Box(pivot,"Housing flange",new Vector3(.102f,.006f,.048f),new Vector3(.16f,.012f,.070f),Steel);
            foot=Anchor(pivot,"Moving foot",Vector3.right*.204f);
            seat=Anchor(bay,"Loose foot rest",Vector3.right*.102f);
            for(int end=0;end<2;end++)
            {
                var bottom=end==0 ? pivot : seat;
                var top=end==0 ? pivot : foot;
                Box(bottom,"Painted edge of saddle",new Vector3(0,-.003f,.027f),new Vector3(.047f,.005f,.007f),Orange);
                Box(top,"Rolled edge of foot",new Vector3(0,.003f,.028f),new Vector3(.047f,.005f,.007f),Steel);
            }
            housingGrip=Grip(bay,"Rock filter housing",new Vector3(0,.012f,.094f),new Vector3(.094f,.039f,.057f),Rubber);
            housingGrip.GetComponent<MeshRenderer>().enabled=false;
            housingGrip.transform.SetParent(pivot,true);
            // Press against the real mounting ears. The touch volumes add no fake handles to the car.
            fixedPad=Grip(bay,"Fixed mounting pad",new Vector3(-.102f,.013f,.018f),new Vector3(.058f,.025f,.049f),Rubber);
            loosePad=Grip(bay,"Loose mounting pad",new Vector3(.102f,.013f,.018f),new Vector3(.058f,.025f,.049f),Rubber);
            fixedPad.GetComponent<MeshRenderer>().enabled=false;
            loosePad.GetComponent<MeshRenderer>().enabled=false;
            loosePad.transform.SetParent(foot,true);
            looseBolt=new MechanicalBolt(false,Invalidate);
            sockets=new[]{new SocketFastener(bay,"Fixed mounting stud",new Vector3(-.102f,.012f,0),new MechanicalBolt(true,Invalidate)),
                new SocketFastener(bay,"Loose mounting bolt",new Vector3(.102f,.012f,0),looseBolt)};
            hexHead=MakeHexHead();
            foreach(var bolt in sockets)
            {
                var head=bolt.Socket.Find("Socket head");
                if (bolt==sockets[1]) head.GetComponent<MeshFilter>().sharedMesh=hexHead;
                else
                {
                    // The permanent locating stud has a smooth cap and no rotating witness mark.
                    head.Find("Witness stripe").gameObject.SetActive(false);
                    bolt.Socket.Find("Witness reference").gameObject.SetActive(false);
                }
                var washer=bolt.Socket.Find("Captive washer");
                washer.position=head.position-head.up*.011f;
                washer.SetParent(head,true);
                Cylinder(bolt.Socket,"Bolt shank",new Vector3(0,.008f,0),new Vector3(.014f,.014f,.014f),Iron);
            }
            sockets[0].FixedStud=true;
            sockets[1].SuggestedLoosen=false;
            sockets[1].HasTorqueGauge=true;
            impact=BracketLoadRig.AddKnock(seat,out knock);
        }

        static void Duct(Transform parent,Vector3 from,Vector3 to)
        {
            var delta=to-from;
            if(delta.sqrMagnitude<.0001f) return;
            var duct=Cylinder(parent,"Intake boot",Vector3.zero,new Vector3(.072f,delta.magnitude*.5f,.072f),Rubber);
            duct.transform.SetPositionAndRotation((from+to)*.5f,Quaternion.FromToRotation(Vector3.up,delta));
            duct.GetComponent<Collider>().enabled=false;
        }

        void LateUpdate()
        {
            if(!requestedHint || !shop || shop.ActiveJob != this) return;
            bool working = !shop.Paused && shop.View == WorkshopShift.Page.Work;
            var hint = CurrentHint();
            if (working && shop.Hint != hint.Text) Explain();
            if (!requestedHint.gameObject.activeSelf) return;
            requestedHint.enabled=!(torqueGauge && torqueGauge.gameObject.activeSelf);
            if (!working || Time.unscaledTime > helpEnds)
            {
                requestedHint.gameObject.SetActive(false);
                return;
            }
            if (requestedHint.text != hint.Text) requestedHint.text = hint.Text;
            var point = hint.Target;
            if (!point) return;
            // Keep the words in view when the location ring is down on the belt.
            if (point == shop.Player.RatchetSlot || point == shop.Player.LampSlot) point = bay;
            requestedHint.transform.position=point.position+Vector3.up*.18f;
            var away=requestedHint.transform.position-shop.Player.Head.position;
            if(away.sqrMagnitude>.001f) requestedHint.transform.rotation=Quaternion.LookRotation(away);
        }

        void Unlatch()
        {
            if(released || shop.Paused || shop.Station!=ServiceStation.Hood) return;
            released=true;
            angle=5;
            ApplyAngle();
            latch.gameObject.SetActive(false);
            lip.gameObject.SetActive(true);
            sounds?.PlayRelease();
            help=0;
            requestedHint.gameObject.SetActive(false);
            Explain();
        }

        void ApplyAngle()
        {
            hinge.localRotation=initialHinge*Quaternion.Euler(-angle,0,0);
            // The lip is positioned on the moving hood without inheriting the imported mesh scale.
            if(lip) lip.transform.position=hinge.TransformPoint(lipOnHood);
        }

        Vector3 lipOnHood;

        void Approach()
        {
            if(!Opened || shop.Player.BusyHands || !shop.Player.ToolsStowed) return;
            shop.GoTo(ServiceStation.Hood);
        }

        public override void OnStationChanged(ServiceStation station)
        {
            if(!stepPoint) return;
            atFender=Opened && station==ServiceStation.Hood;
            stepPoint.gameObject.SetActive(Opened && !atFender);
            ClearStroke();
        }

        void Update()
        {
            if(!shop || shop.ActiveJob!=this) return;
            if(shop.Player.TrackingEpoch!=epoch || shop.Paused || shop.View!=WorkshopShift.Page.Work || shop.Station!=ServiceStation.Hood)
            {
                ClearStroke();
                epoch=shop.Player.TrackingEpoch;
                if(shop.Paused || shop.View!=WorkshopShift.Page.Work || shop.Station!=ServiceStation.Hood) return;
            }
            if(!Opened)
            {
                if(released) LiftHood();
                return;
            }
            CheckFoot();
            if (!Verified) SocketFastener.SampleTool(shop,sockets,ref engaged,stroke,sounds,FastenerChanged);
            UpdateTorqueGame();
        }

        void LiftHood()
        {
            if(assisted) angle=Mathf.MoveTowards(angle,62f,Time.deltaTime*125f);
            else if(lip.Read(shop.Player,out var pos))
            {
                if(!lifting){ lifting=true; liftStart=pos.y; angleAtGrip=angle; }
                angle=Mathf.Clamp(angleAtGrip+(pos.y-liftStart)*220f,5,62);
                assisted=angle>=32;
            }
            else
            {
                lifting=false;
                angle=Mathf.MoveTowards(angle,5,Time.deltaTime*55f);
            }
            ApplyAngle();
            if(angle<62) return;
            Opened=true; lifting=assisted=false;
            lip.gameObject.SetActive(false);
            EnableServiceGrips(true);
            stepPoint.gameObject.SetActive(true);
            help=0;
            requestedHint.gameObject.SetActive(false);
            Explain();
        }

        void ClearStroke()
        {
            charging = wasTrigger = false;
            charge = 0;
            if (torqueGauge) torqueGauge.gameObject.SetActive(false);
            drivingHand=null;
            lifting=raised=leftSeat=false;
            footGap=0;
            if(pivot) pivot.localRotation=Quaternion.identity;
            SocketFastener.Disengage(ref engaged,stroke);
        }

        void CheckFoot()
        {
            bool rocking=housingGrip.Read(shop.Player,out var palm);
            bool looseContact=loosePad.Read(shop.Player,out var loosePalm);
            bool fixedContact=fixedPad.Read(shop.Player,out _);
            bool braced=rocking && looseContact;
            var hand=rocking ? housingGrip.Hand : looseContact ? loosePad.Hand : null;
            if(!hand)
            {
                drivingHand=null; raised=false;
                if(housingGrip.Hand || loosePad.Hand) { ClearStroke(); return; }
                MoveFoot(Mathf.MoveTowards(footGap,0,Time.deltaTime*.35f),false,null);
                return;
            }
            if(!rocking) palm=loosePalm;
            if(hand!=drivingHand || braced!=wasBraced)
            {
                drivingHand=hand; gripStart=palm; gripOrientation=hand.rotation; raised=false; wasBraced=braced;
                if(braced) leftSeat=false;
            }
            var d=palm-gripStart;
            float travel=Mathf.Max(d.magnitude,Quaternion.Angle(gripOrientation,hand.rotation)*Mathf.Deg2Rad*.12f);
            float fraction=Mathf.Clamp01(travel/.054f);
            float play=(2-looseBolt.Steps)*.0068f;
            float gap=braced ? 0f : fraction*play;
            MoveFoot(gap,braced,hand);
            if(travel>.036f) raised=true;
            if(!raised || travel>.005f) return;
            raised=false;
            if(!rocking && !looseBolt.Tight) Compared=true;
            if(braced && !looseBolt.Tight) Supported=true;
            if(rocking && !braced && !fixedContact && looseBolt.Tight && shop.Player.ToolsStowed)
            {
                ShakeConfirmed=true;
            }
            Explain();
        }

        void MoveFoot(float gap,bool braced,Transform hand)
        {
            footGap=gap;
            pivot.localRotation=Quaternion.AngleAxis(Mathf.Asin(gap/.204f)*Mathf.Rad2Deg,Vector3.forward);
            if(gap>.0035f) leftSeat=true;
            if(!leftSeat || gap>.0005f || braced) return;
            leftSeat=false;
            Knocks++;
            impact.PlayOneShot(knock,.7f);
            if(hand) shop.Player.Pulse(hand,.22f,.055f);
            Explain();
        }

        void Invalidate() { ShakeConfirmed=false; }
        void FastenerChanged(SocketFastener socket)
        {
            raised=leftSeat=false;
            drivingHand=null;
            if (MountTight && !Verified)
            {
                Verified=true;
                shop.SetVerified(true);
                sounds?.PlayComplete();
                resultUntil=Time.unscaledTime+2.5f;
            }
            Explain();
        }

        void UpdateTorqueGame()
        {
            bool trigger = shop.Player.RatchetTrigger;
            bool seated = RatchetSeated && !shop.Player.Loosen && !Verified;
            if (seated && trigger && !wasTrigger) charging=true;
            if (!seated) { charging=false; charge=0; }
            if (charging && trigger) charge=Mathf.Min(1f,charge+Time.deltaTime*1.6f);
            if (charging && !trigger)
            {
                if (charge>=.75f && sockets[1].Turn(false))
                {
                    sounds?.PlaySocketIn();
                    shop.Player.Pulse(sockets[1].Socket,.35f,.05f);
                    FastenerChanged(sockets[1]);
                    stroke.Reset();
                }
                charging=false;
                charge=0;
            }
            wasTrigger=trigger;
            bool show=seated || Time.unscaledTime<resultUntil;
            if (!show) { if (torqueGauge) torqueGauge.gameObject.SetActive(false); return; }
            if (!torqueGauge)
            {
                torqueGauge=Anchor(transform,"Mount torque gauge",Vector3.zero);
                var rail=Box(torqueGauge,"Torque scale",Vector3.zero,new Vector3(.16f,.012f,.004f),Iron);
                rail.GetComponent<Collider>().enabled=false;
                var band=Box(torqueGauge,"Release zone",new Vector3(.060f,0,-.003f),new Vector3(.04f,.012f,.002f),Aqua);
                band.GetComponent<Collider>().enabled=false;
                torqueFill=Box(torqueGauge,"Torque pointer",Vector3.zero,new Vector3(.005f,.025f,.004f),Orange).transform;
                torqueFill.GetComponent<Collider>().enabled=false;
                torqueCaption=Label(torqueGauge,"",Vector3.up*.034f,.015f);
                torqueCaption.rectTransform.sizeDelta=new Vector2(16f,3f);
            }
            torqueGauge.gameObject.SetActive(true);
            var eye=shop.Player.Head;
            torqueGauge.position=sockets[1].Socket.position+Vector3.up*.19f;
            torqueGauge.rotation=Quaternion.LookRotation(torqueGauge.position-eye.position,Vector3.up);
            torqueFill.localPosition=new Vector3(Mathf.Lerp(-.08f,.08f,Verified ? 1f : charge),0,-.006f);
            torqueCaption.text=Verified ? "Mount repaired" : charge>=.75f ? "Release trigger" :
                looseBolt.Steps==0 ? "1/2   Hold trigger to green" : "2/2   Hold trigger to green";
        }
        public void RequestHelp()
        {
            ++HelpRequests;
            help=Mathf.Min(help+1,3);
            Explain();
            var hint = CurrentHint();
            requestedHint.text = hint.Text;
            if (hint.Target == shop.Player.RatchetSlot && !shop.Player.RatchetHeld) shop.Player.CueRatchet();
            helpEnds=Time.unscaledTime+4f;
            requestedHint.gameObject.SetActive(true);
        }

        void Explain()
        {
            string hint = CurrentHint().Text;
            string evidence=Knocks>0 ? "Observed a knock on the car." : "Driver reports a knock on rough roads.";
            if(Supported) evidence+=" Holding one side quieted it.";
            if(Verified) evidence+=" Mount tightened.";
            if(ShakeConfirmed) evidence+=" Quiet when rocked.";
            shop.SetInstruction(Verified ? "The housing stays seated." : "A knock up front on rough roads.",hint,evidence);
        }

        void OnDisable()
        {
            if(!hinge) return;
            hinge.localRotation=initialHinge;
            originalCase.gameObject.SetActive(caseVisible);
            if(oldLever) oldLever.gameObject.SetActive(leverVisible);
            goodCover.gameObject.SetActive(goodVisible);
            badCover.gameObject.SetActive(badVisible);
        }
        void OnDestroy() { if(knock) Destroy(knock); if(hexHead) Destroy(hexHead); }
    }
}
