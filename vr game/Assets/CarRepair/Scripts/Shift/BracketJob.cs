using System;
using System.Collections.Generic;
using UnityEngine;
using static CarRepair.WorkshopProps;
using static CarRepair.MechanicalHardware;

namespace CarRepair
{
    public class BracketJob : WorkshopJob
    {
        enum Rest { Vise, Gauge, Cart, Car, Recovery }
        const float OpenJawZ = -.078f;
        const float ClosedJawZ = -.040f;
        protected WorkshopShift shop;
        protected BracketRepair repair;
        protected Transform bench, tray, engine, housing, hoodLatch, goodModel, badModel, coverMount;
        protected bool hoodOpen, guided;
        protected string symptom;
        protected readonly List<SocketFastener> fasteners = new List<SocketFastener>();
        protected readonly List<GameObject> hoodHardware = new List<GameObject>();
        readonly RatchetStroke stroke = new RatchetStroke();
        readonly Dictionary<GameObject, bool> originalVisibility = new Dictionary<GameObject, bool>();
        Transform hinge, fixture, gauge, bracketSeat, recovery, lug, crank, movingJaw;
        TMPro.TextMeshPro jawIndicator;
        Transform grate, airboxTarget, supportTop;
        public BracketLoadRig LoadRig { get; private set; }
        public bool ShowingInitialFault => guided && Live && shop.Station==ServiceStation.Bench && rest==Rest.Gauge &&
            part && !part.Held && !repair.Flat && !repair.Fit;
        internal BracketRepair GuidedRepair => guided ? repair : null;
        internal bool HoldingOriginal => part && part.Held;
        Quaternion originalHingeRotation, originalBoxRotation;
        Rest rest;
        WorkshopGrab part;
        MechanicalGrip lever, housingGrip, soundBrace, fixedBrace;
        SocketFastener engaged;
        SocketFastener[] mountSockets;
        PartAudio fx;
        bool clamping, rocking, displaced, previousBrace, previousTool, wasActive;
        bool sawRattle, sawSupport, sawWrongSupport;
        float startZ, deepest, lastRockX;
        int epoch = -1;
        protected virtual bool Combined => false;
        public override bool CanTravel => part && !part.Held && !lever.Hand && !housingGrip.Hand && !soundBrace.Hand && !fixedBrace.Hand &&
            (!LoadRig || !LoadRig.GripHeld);
        public override Transform InspectTarget => shop && shop.Station == ServiceStation.Bench ? (rest == Rest.Gauge ? gauge : fixture) : HoodTarget;
        public override Transform HoodTarget => !hoodOpen ? hoodLatch : airboxTarget;
        public override ServiceStation? SuggestedStation
        {
            get
            {
                if(!shop || !part || part.Held || rest!=Rest.Cart) return null;
                if(shop.Station==ServiceStation.Hood && !repair.Fit) return ServiceStation.Bench;
                if(shop.Station==ServiceStation.Bench && repair.Fit) return ServiceStation.Hood;
                return null;
            }
        }
        public override bool FirstGripLesson => guided && rest==Rest.Vise && repair!=null && repair.Bend>=BracketRepair.InitialBend;
        public override bool ShowBenchInspection => !guided || (repair!=null && repair.Bend<BracketRepair.InitialBend);
        public override string TravelIssue(ServiceStation destination)
        {
            if(!guided || !shop.Tips || destination==shop.Station) return null;
            if(shop.Station==ServiceStation.Bench && rest!=Rest.Car && (rest!=Rest.Cart || !repair.Fit))
                return repair.Fit ? "First put the checked bracket in the highlighted cart tray." :
                    "First check the bracket on both pins here at the workbench.";
            return null;
        }

        public override bool TryLesson(out WorkshopLesson lesson)
        {
            lesson=default;
            if(!guided || !shop || !shop.Tips || !part || shop.Station==ServiceStation.Desk) return false;
            bool held=part.Held;
            if(repair.Verified)
                lesson=new WorkshopLesson("Hand over the quiet sedan.","The housing stayed quiet with neither mounting pad held.","Service desk  /  Hand over",null,"",validated:true);
            else if(shop.Station==ServiceStation.Bench)
            {
                if(rest==Rest.Cart && repair.Fit)
                    lesson=new WorkshopLesson("Take the cart to the car.","The bracket fits the gauge. The noise still needs a test on the car.","Engine bay  /  Return to car",shop.TravelKey,"TO CAR",true,validated:true);
                else if(repair.Fit)
                    lesson=new WorkshopLesson(held?"Place the bracket in the cart tray.":"Lift the bracket from the gauge.","Both holes fit. Carry this same bracket back to the car.","Rubber tray on the cart beside this bench",part.transform,held?"PLACE HERE":"TAKE BRACKET",destination:grate,previewBracket:true,validated:true);
                else if(rest==Rest.Vise && (!repair.Flat || lever.Hand) && !held)
                    lesson=new WorkshopLesson("Pull the handle, then release.","Straighten the bracket so its tab can carry the free mounting foot.","Back to the loaded air-cleaner mount",lever.transform,"GRIP + PULL",destination:fixture,previewBracket:true);
                else if(rest==Rest.Vise && held && !repair.Flat)
                    lesson=new WorkshopLesson("Set the bracket back in the vise.","The raised end still needs another pull.",
                        "Straightening vise on this bench",part.transform,"BACK IN VISE",destination:fixture,previewBracket:true);
                else if(rest==Rest.Gauge && repair.Flat)
                    lesson=held ? new WorkshopLesson("Place the bracket back on the pins.","Leave the mounting foot on the tab for one turn.",
                        "Loaded air-cleaner mount",part.transform,"FIT BOTH HOLES",destination:gauge,previewBracket:true) :
                        new WorkshopLesson("Watch one turn with your hand clear.","The eccentric still moves. The tab should keep the mounting foot off its stop.",
                        "Unbraced load test",LoadRig.MovingFoot,"LOAD TEST");
                else if(rest==Rest.Gauge || rest==Rest.Recovery || (rest==Rest.Cart && !repair.Fit))
                    lesson=new WorkshopLesson(held?"Set the bent bracket into the vise.":"Lift the bent bracket from the two pins.",
                        "Its raised tab misses the air-cleaner foot. Each turn knocks the foot against its stop.",
                        "Straightening vise on this bench",part.transform,held?"BACK IN VISE":"PICK UP",destination:fixture,previewBracket:true);
                else
                    lesson=new WorkshopLesson(held?"Lower both holes onto the two pins.":"Lift the silver bracket from the vise.",
                        "Place its tab beneath the foot. The same eccentric will load it again.","Loaded air-cleaner mount",part.transform,held?"FIT BOTH HOLES":"TAKE BRACKET",destination:gauge,previewBracket:true);
            }
            else if(!hoodOpen)
                lesson=new WorkshopLesson("Open the hood with the amber latch.","The repaired bracket supports the air cleaner underneath.","Front edge of the hood",hoodLatch,"OPEN HOOD");
            else if(rest==Rest.Cart)
                lesson=new WorkshopLesson(held?"Fit the bracket across the two bolt holes.":"Take the bracket from the cart.","It supports the air cleaner in the spot that was knocking.","Two mounting holes beside the black housing",part.transform,held?"FIT HERE":"TAKE BRACKET",destination:bracketSeat,previewBracket:true);
            else if(rest!=Rest.Car)
                lesson=new WorkshopLesson("Return to the workbench.","The original bracket is still in the bench fixtures.","Workbench  /  take the same bracket back",null,"");
            else if(!repair.Mounts[0].Tight || !repair.Mounts[1].Tight)
            {
                bool usingRatchet=shop.Player.RatchetHeld;
                lesson=new WorkshopLesson(usingRatchet?"Turn the ratchet on the marked bolt.":"Take the ratchet from your belt.",
                    "Both ends must be tight before you can test the rattle.",
                    usingRatchet?"Under the hood  /  turn, return, repeat":"Your belt  /  then the marked bolt",
                    usingRatchet ? mountSockets[repair.Mounts[0].Tight?1:0].Socket : shop.Player.RatchetSlot,usingRatchet?"TURN":"RATCHET",destination:usingRatchet?null:mountSockets[repair.Mounts[0].Tight?1:0].Socket);
            }
            else if(shop.Player.RatchetHeld)
                lesson=new WorkshopLesson("Hang the ratchet back on your belt.","A free hand can shake the housing without holding it in place.","Your original ratchet pocket",shop.Player.RatchetSlot,"STOW TOOL");
            else
                lesson=new WorkshopLesson("Rock the black housing with one hand.","If it stays quiet without extra support, the repair holds.","Air cleaner under this hood",housingGrip.transform,"ROCK TO TEST");
            return true;
        }

        public override Transform HintAnchor
        {
            get
            {
                if (!part) return null;
                if (shop.Station == ServiceStation.Bench)
                {
                    if (rest == Rest.Cart) return repair.Fit ? shop.TravelKey : part.transform;
                    if (rest == Rest.Vise && (!repair.Flat || lever.Hand)) return lever.transform;
                    if (rest == Rest.Gauge) return repair.Fit ? grate : part.transform;
                    return rest == Rest.Vise ? gauge : part.transform;
                }
                if (!hoodOpen) return hoodLatch;
                if (rest == Rest.Cart) return repair.Fit ? bracketSeat : shop.TravelKey;
                if (rest != Rest.Car) return grate;
                bool remove = !repair.Fit;
                if (!repair.Flat && repair.Mounts[0].Tight && repair.Mounts[1].Tight)
                {
                    if (!sawRattle) return housingGrip.transform;
                    if (!sawSupport) return soundBrace.transform;
                }
                for (int i=0;i<2;i++)
                    if (remove ? repair.Mounts[i].Steps>0 : !repair.Mounts[i].Tight) return mountSockets[i].Socket;
                return remove ? part.transform : housingGrip.transform;
            }
        }
        public override Vector3 HintTravel
        {
            get
            {
                var target = HintAnchor;
                if (!target) return Vector3.zero;
                if (lever && target == lever.transform) return -fixture.forward*.13f;
                if (housingGrip && target == housingGrip.transform) return airboxTarget.right*.065f;
                if (target == gauge || target == bracketSeat || target == grate) return -target.up*.065f;
                return Vector3.zero;
            }
        }
        public override bool HintRotate
        {
            get
            {
                var target = HintAnchor;
                foreach (var bolt in fasteners) if (target == bolt.Socket) return true;
                return false;
            }
        }

        public override void Begin(WorkshopShift shift, bool firstRepair)
        {
            shop = shift;
            guided = firstRepair && !Combined;
            repair = new BracketRepair(guided);
            var sedan = shop.Sedan;
            fx = sedan.GetComponentInChildren<PartAudio>(true);
            hinge = Find(sedan, "HoodHinge");
            housing = Find(sedan, "Air cleaner housing");
            coverMount = Find(sedan, "Mount_ValveCover");
            goodModel = Find(sedan, "ValveCover_Serviceable");
            badModel = Find(sedan, "ValveCover_Damaged");
            originalHingeRotation = hinge.localRotation;
            originalBoxRotation = housing.localRotation;

            bench = WorldAnchor("Bracket workbench", shift.Bench);
            tray = WorldAnchor("Mechanical parts cart", shift.Cart);
            engine = WorldAnchor("Sedan service assembly", shift.Bay);
            // A car may have a rotated or scaled FBX root. All hardware is built in metres.
            engine.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(shift.Bay.forward,Vector3.up),Vector3.up);
            var authoredLatch = Find(sedan, "HoodLatch");
            hoodLatch = Anchor(engine,"Bonnet release",Vector3.zero);
            hoodLatch.position = authoredLatch ? authoredLatch.position : coverMount.position + Vector3.forward * .65f;
            var latchButton = Box(hoodLatch, "Bonnet latch", Vector3.up * .025f, new Vector3(.13f,.047f,.075f), Orange);
            Button(latchButton, ToggleHood);
            HideOriginal(goodModel.gameObject);
            HideOriginal(badModel.gameObject);
            if (!Combined) ShowIntactCover();

            BuildBench();
            BuildCart();
            BuildAirbox();
            BuildPart();
            MountHardware();
            DockBracket(guided ? Rest.Gauge : Rest.Car);
            wasActive = true;
            SetHood(guided);
            SetGoal();
        }

        protected Transform WorldAnchor(string name, Transform reference)
        {
            var result = Anchor(transform,name,Vector3.zero);
            result.SetPositionAndRotation(reference.position,reference.rotation);
            return result;
        }

        protected void HideOriginal(GameObject go)
        {
            if (!originalVisibility.ContainsKey(go)) originalVisibility.Add(go, go.activeSelf);
            go.SetActive(false);
        }

        void ShowIntactCover()
        {
            var copy = Anchor(transform, "Sedan valve cover", Vector3.zero);
            copy.SetPositionAndRotation(goodModel.position,goodModel.rotation);
            CopyVisuals(goodModel, copy);
            copy.SetPositionAndRotation(coverMount.position,coverMount.rotation);
        }

        void BuildBench()
        {
            fixture = Anchor(bench, "Straightening vise", new Vector3(-.19f,.128f,-.11f));
            Box(fixture, "Cast pedestal", new Vector3(0,-.091f,0), new Vector3(.35f,.068f,.22f),Enamel);
            Box(fixture,"Fixed jaw",new Vector3(-.07f,-.034f,.042f),new Vector3(.15f,.058f,.044f),Iron);
            Box(fixture,"Fixed clamping face",new Vector3(-.052f,.003f,.024f),new Vector3(.054f,.016f,.008f),Steel);
            movingJaw=Anchor(fixture,"Traveling jaw",new Vector3(0,0,OpenJawZ));
            Box(movingJaw,"Sliding jaw body",new Vector3(-.07f,-.032f,0),new Vector3(.15f,.058f,.040f),Steel);
            Box(movingJaw,"Sliding clamping face",new Vector3(-.052f,.004f,.016f),new Vector3(.054f,.014f,.008f),Iron);
            Box(fixture,"Reference edge",new Vector3(.07f,-.006f,.042f),new Vector3(.16f,.006f,.008f),Aqua);
            if(guided)
            {
                var plate=Anchor(fixture,"Jaw indicator",new Vector3(.073f,-.059f,-.095f));
                plate.localRotation=Quaternion.Euler(48f,0,0);
                Box(plate,"Indicator face",Vector3.zero,new Vector3(.166f,.040f,.007f),Iron).GetComponent<Collider>().enabled=false;
                jawIndicator=Label(plate,"",new Vector3(0,0,-.0045f),.018f);
            }
            crank = Anchor(fixture, "Vise lever pivot", new Vector3(-.095f,-.057f,-.097f));
            var pivot = Cylinder(fixture,"Lever pivot boss",crank.localPosition,
                new Vector3(.047f,.026f,.047f),Iron);
            pivot.transform.localRotation = Quaternion.Euler(0,0,90);
            var shaft = Cylinder(crank, "Lever arm", new Vector3(0,.074f,0),new Vector3(.015f,.075f,.015f),Steel);
            shaft.GetComponent<Collider>().enabled = false;
            var knob = Anchor(crank,"Pull handle",new Vector3(0,.15f,0));
            knob.gameObject.AddComponent<BoxCollider>().size = new Vector3(.114f,.048f,.048f);
            var grip = Cylinder(knob,"Moulded lever grip",Vector3.zero,new Vector3(.043f,.056f,.043f),Orange);
            grip.transform.localRotation = Quaternion.Euler(0,0,90);
            grip.GetComponent<Collider>().enabled = false;
            foreach (float x in new[] {-.044f,-.036f,.036f,.044f})
            {
                var ring = Cylinder(knob,"Grip ridge",new Vector3(x,0,0),new Vector3(.047f,.002f,.047f),Iron);
                ring.transform.localRotation = Quaternion.Euler(0,0,90);
                ring.GetComponent<Collider>().enabled = false;
            }
            lever = knob.gameObject.AddComponent<MechanicalGrip>();
            for (int i = 0; i < 4; i++)
                Cylinder(fixture,"Base mounting bolt",new Vector3((i%2==0 ? -1:1)*.15f,-.052f,
                    (i<2 ? -1:1)*.08f),new Vector3(.018f,.005f,.018f),Steel);
            gauge = Anchor(bench,"Twin-pin gauge",new Vector3(.22f,.040f,guided ? -.18f : -.09f));
            Box(gauge,"Ground datum plate",new Vector3(0,-.019f,0),new Vector3(.32f,.037f,.14f),Iron);
            foreach (float x in new[] {-.102f,.102f})
                Cylinder(gauge,"Gauge pin",new Vector3(x,.013f,0),new Vector3(.018f,.016f,.018f),Aqua);
            if (guided)
            {
                LoadRig = Anchor(gauge,"Air cleaner load stand",Vector3.zero).gameObject.AddComponent<BracketLoadRig>();
                LoadRig.Build();
            }
            else Label(gauge,"TWIN-PIN GAUGE",new Vector3(0,-.018f,-.073f),.014f);
            recovery = Anchor(bench,"Parts recovery shelf", new Vector3(-.07f,.034f,-.307f));
            Box(recovery,"Recovery mat",new Vector3(0,-.015f,0),new Vector3(.282f,.027f,.083f),Rubber);
        }

        void BuildCart()
        {
            var trolley = Anchor(tray,"Original bracket tray",new Vector3(0,.851f,.37f));
            Box(trolley,"Rubber bed",new Vector3(0,-.014f,0),new Vector3(.30f,.025f,.17f),Rubber);
            foreach (float z in new[] { -.082f,.082f })
                Box(trolley,"Tray lip",new Vector3(0,.002f,z),new Vector3(.30f,.023f,.012f),Enamel);
            grate = trolley;
        }

        void BuildAirbox()
        {
            var bounds = VisualBounds(housing);
            airboxTarget = Anchor(engine,"Air cleaner service point",Vector3.zero);
            airboxTarget.position = new Vector3(bounds.center.x,bounds.max.y+.018f,bounds.center.z);
            var front = Vector3.ProjectOnPlane(hoodLatch.position - airboxTarget.position,Vector3.up).normalized;
            var forward = Mathf.Abs(Vector3.Dot(front,shop.Bay.forward)) >= .35f
                ? shop.Bay.forward * Mathf.Sign(Vector3.Dot(front,shop.Bay.forward)) : front;
            airboxTarget.rotation = Quaternion.LookRotation(-forward,Vector3.up);
            var originalHousing = housing;
            housing = Anchor(airboxTarget,"Air cleaner casting",Vector3.zero);
            housing.SetPositionAndRotation(originalHousing.position,originalHousing.rotation);
            CopyVisuals(originalHousing,housing);
            HideOriginal(originalHousing.gameObject);
            originalBoxRotation = housing.localRotation;
            var grip = Box(airboxTarget,"Rock filter housing",new Vector3(0,.014f,.032f),new Vector3(.105f,.028f,.054f),Rubber);
            housingGrip = grip.AddComponent<MechanicalGrip>();
            // The mounting foot is on the inboard flange, clear of the wheelhouse during a ratchet stroke.
            var inboard=airboxTarget.right*Mathf.Sign(Vector3.Dot(coverMount.position-airboxTarget.position,airboxTarget.right));
            bracketSeat = Anchor(airboxTarget,"Original filter bracket seat",Vector3.down*.020f);
            bracketSeat.position+=inboard*(bounds.extents.x+.009f);
            bracketSeat.rotation=Quaternion.LookRotation(-inboard,Vector3.up);
            Box(bracketSeat,"Mounting flange",new Vector3(0,-.017f,0),new Vector3(.263f,.025f,.075f),Iron);
            var receiver=Box(bracketSeat,"Air cleaner mounting foot",new Vector3(.126f,.059f,.032f),new Vector3(.015f,.014f,.063f),Steel);
            receiver.GetComponent<Collider>().enabled=false;
            receiver.transform.SetParent(housing,true);
            soundBrace = Brace("Lifted mount support", .10f);
            fixedBrace = Brace("Fixed mount support",-.10f);
            hoodHardware.Add(airboxTarget.gameObject);
        }

        MechanicalGrip Brace(string name,float x)
        {
            var button = Box(bracketSeat,name,new Vector3(x,.009f,.050f),new Vector3(.047f,.043f,.041f),Enamel);
            return button.AddComponent<MechanicalGrip>();
        }

        void BuildPart()
        {
            var root = Anchor(transform,"Original filter bracket",Vector3.zero);
            var shape = root.gameObject.AddComponent<BoxCollider>();
            shape.center = new Vector3(0,.011f,0);
            shape.size = new Vector3(.264f,.05f,.057f);
            Box(root,"Fixed bracket web",new Vector3(-.039f,.006f,0),new Vector3(.084f,.012f,.040f),Steel);
            OutlineHole(root,new Vector3(-.102f,.006f,0));
            lug = Anchor(root,"Deformable bracket end",Vector3.zero);
            Box(lug,"Cold-formed steel arm",new Vector3(.042f,.006f,0),new Vector3(.085f,.012f,.040f),Steel);
            OutlineHole(lug,new Vector3(.102f,.006f,0));
            Box(lug,"Folded mounting tab",new Vector3(.126f,.029f,.007f),new Vector3(.012f,.046f,.026f),Steel);
            supportTop=Anchor(lug,"Load-bearing tab face",BracketLoadRig.TabTop);
            foreach (var collider in root.GetComponentsInChildren<Collider>())
                if (collider != shape) collider.enabled = false;
            part = Grab(root.gameObject,ReleasePart);
            part.CanGrab = () => Live && !lever.Hand && (rest != Rest.Car ||
                (hoodOpen && repair.Mounts[0].Steps == 0 && repair.Mounts[1].Steps == 0));
            lug.localRotation = Quaternion.Euler(0,0,repair.Bend);
        }

        void MountHardware()
        {
            mountSockets = new SocketFastener[2];
            for (int i=0;i<2;i++)
            {
                mountSockets[i] = new SocketFastener(bracketSeat,"Bracket bolt " + (i+1),
                    new Vector3(i == 0 ? -.102f : .102f,.013f,0),repair.Mounts[i]);
                mountSockets[i].AllowsTurn = loosen => !part.Held;
                fasteners.Add(mountSockets[i]);
            }
        }

        protected bool Live => shop && this == shop.ActiveJob && !shop.Paused && isActiveAndEnabled;
        protected void Tell(string objective,string hint)
        {
            if (shop && shop.ActiveJob == this) shop.SetInstruction(objective,hint,Evidence());
        }
        protected virtual string Evidence()
        {
            var observation = sawRattle ? "Observed: housing knocks." : guided ? "Previous shift: bracket removed for a front rattle." : "Before repair: not observed.";
            if (sawWrongSupport) observation += " Fixed pad: knock remains.";
            if (sawSupport) observation += " Right pad: knock stops.";
            if (repair.Fit) observation += LoadRig ? " Bench fit verified: the tab carried the unbraced air-cleaner foot." : " Bench fit verified.";
            if (repair.Verified) observation += " Unbraced filter test passed.";
            return observation;
        }

        protected virtual void ToggleHood()
        {
            if (!Live || shop.Station != ServiceStation.Hood) return;
            if (hoodOpen && (!CanTravel || shop.Player.RatchetHeld))
            {
                Tell("Clear the engine bay.","Release the housing and stow the part or tool before closing the bonnet.");
                return;
            }
            SetHood(!hoodOpen);
            SetGoal();
        }

        protected void SetHood(bool open)
        {
            hoodOpen = open;
            hinge.localRotation = open ? Quaternion.Euler(-62f,0,0) : Quaternion.identity;
            foreach (var go in hoodHardware) go.SetActive(open);
            if (rest == Rest.Car) part.gameObject.SetActive(open);
            OnHoodPosition(open);
        }

        protected virtual void OnHoodPosition(bool open) {}

        protected virtual void Update()
        {
            if (!shop) return;
            if (!Live) { EndGestures(); return; }
            if (LoadRig)
            {
                bool onPins=rest==Rest.Gauge && !part.Held && part.transform.parent==gauge;
                LoadRig.Advance(shop.Player,Time.deltaTime,onPins,supportTop);
                if (shop.Station==ServiceStation.Bench && LoadRig.UnbracedTestPassed && !repair.Fit && repair.PinTest(true))
                {
                    Confirm(gauge);
                    SetGoal();
                }
            }
            if (epoch != shop.Player.TrackingEpoch) { EndGestures(); epoch = shop.Player.TrackingEpoch; }
            if (shop.Station == ServiceStation.Bench) PullHandle();
            if (shop.Station == ServiceStation.Hood && hoodOpen)
            {
                ShakeHousing();
                WorkSocket();
            }
            else SocketFastener.Disengage(ref engaged,stroke);
        }

        void EndGestures()
        {
            clamping = rocking = displaced = false;
            if (crank) crank.localRotation = Quaternion.identity;
            if (housing) housing.localRotation = originalBoxRotation;
            SocketFastener.Disengage(ref engaged,stroke);
        }

        void PullHandle()
        {
            if (!lever.Read(shop.Player,out var hand))
            {
                if (clamping)
                {
                    bool hadWork = deepest > .008f;
                    EndGestures();
                    if (hadWork) SetGoal();
                }
                return;
            }
            float z = fixture.InverseTransformPoint(hand).z;
            if (!clamping) { startZ = z; deepest = 0; clamping = true; }
            float pull = Mathf.Clamp(startZ-z,0,.225f);
            crank.localRotation = Quaternion.Euler(-pull*310f,0,0);
            if (pull <= deepest) return;
            float delta = pull-deepest;
            if (deepest < .012f && pull >= .012f)
            {
                fx?.PlayGrab(); shop.Player.Pulse(lever.transform,.17f,.05f);
                if (rest != Rest.Vise || part.Held)
                    Tell("Seat the bracket between the jaws.","Let go inside the vise before pulling the handle.");
            }
            deepest = pull;
            repair.Pull(delta,rest == Rest.Vise && !part.Held);
            lug.localRotation = Quaternion.Euler(0,0,repair.Bend);
        }

        void ReleasePart(WorkshopGrab dropped)
        {
            if (!Live) return;
            if (shop.Station == ServiceStation.Bench && InsideVise(dropped.transform.position))
            {
                DockBracket(Rest.Vise); SetGoal(); return;
            }
            if (shop.Station == ServiceStation.Bench && Near(dropped,gauge,.17f))
            {
                bool aligned = Fits(dropped,gauge) && (!LoadRig || Vector3.Dot(dropped.transform.right,gauge.right)>.85f);
                if (aligned) DockBracket(Rest.Gauge);
                else { DockBracket(Rest.Recovery); }
                if (LoadRig && aligned && repair.Flat) SetGoal();
                else if (!LoadRig && repair.PinTest(aligned)) { Confirm(gauge); SetGoal(); }
                else
                {
                    Tell(aligned ? "One ear sits above the gauge." : "Line up both holes with the pins.",
                        aligned ? "Lift the bracket back into the jaws and pull again." : "Keep the ground edge flat and the two holes over the pins.");
                    shop.ReportAttempt("gauge fit","Keep the bracket flat. A raised hole needs another pull in the vise.");
                }
                return;
            }
            if (Near(dropped,grate,.205f))
            {
                DockBracket(Rest.Cart); SetGoal(); return;
            }
            if (shop.Station == ServiceStation.Hood && hoodOpen && Near(dropped,bracketSeat,.17f))
            {
                if (Fits(dropped,bracketSeat) && Vector3.Dot(dropped.transform.right,bracketSeat.right) > .85f)
                {
                    DockBracket(Rest.Car); Confirm(bracketSeat); SetGoal(); return;
                }
                DockBracket(Rest.Cart);
                Tell("Align the mounting eyes.","Hold the bracket flat across the two mounting bolts."); return;
            }
            DockBracket(shop.Station==ServiceStation.Bench ? Rest.Recovery : Rest.Cart);
            Tell(shop.Station==ServiceStation.Bench ? "Bracket on the recovery mat." : "Bracket in the cart tray.",
                "Pick up the same bracket to continue.");
        }

        protected static bool Near(WorkshopGrab piece,Transform target,float range)
            => Vector3.Distance(piece.transform.position,target.position) <= range;
        bool InsideVise(Vector3 center)
        {
            var local=fixture.InverseTransformPoint(center);
            return local.sqrMagnitude<=.165f*.165f && local.y>=-.018f;
        }

        internal bool ShowingViseRelease(Transform destination) =>
            destination==fixture && part && part.Held && InsideVise(part.transform.position);
        protected static bool Fits(WorkshopGrab piece,Transform target)
        {
            Vector3 offset = target.InverseTransformPoint(piece.transform.position);
            return Mathf.Abs(offset.x) < .067f && Mathf.Abs(offset.z) < .065f && Mathf.Abs(offset.y) < .095f &&
                Vector3.Dot(piece.transform.up,target.up) > .83f &&
                Mathf.Abs(Vector3.Dot(piece.transform.right,target.right)) > .85f;
        }

        void DockBracket(Rest place)
        {
            rest = place;
            repair.Installed = place == Rest.Car;
            Transform anchor = place == Rest.Car ? bracketSeat : place == Rest.Vise ? fixture :
                place == Rest.Gauge ? gauge : place == Rest.Cart ? grate :
                shop.Station == ServiceStation.Bench ? recovery : grate;
            part.Dock(anchor,Vector3.zero,Quaternion.identity);
            foreach (var bolt in mountSockets) { bolt.Enabled = place == Rest.Car; bolt.Socket.gameObject.SetActive(bolt.Enabled); }
        }

        void ShakeHousing()
        {
            if (!housingGrip.Read(shop.Player,out var hand))
            {
                rocking = displaced = false;
                housing.localRotation = originalBoxRotation;
                return;
            }
            bool supported = soundBrace.Read(shop.Player,out _);
            bool holdingTool = shop.Player.RatchetHeld;
            float x = airboxTarget.InverseTransformPoint(hand).x;
            if (!rocking || supported != previousBrace || holdingTool != previousTool)
            {
                lastRockX = x; displaced = false; rocking = true;
                previousBrace = supported; previousTool = holdingTool;
            }
            float offset = x-lastRockX;
            float amplitude = supported || repair.Secure ? 1.3f : 9f;
            housing.localRotation = originalBoxRotation * Quaternion.AngleAxis(Mathf.Clamp(offset/.05f,-1,1)*amplitude,
                Quaternion.Inverse(housing.rotation) * airboxTarget.forward);
            if (!displaced && Mathf.Abs(offset) > .037f)
            {
                if (!supported && !repair.Secure) { fx?.PlaySocketOut(); shop.Player.Pulse(housingGrip.transform,.26f,.07f); }
                displaced = true;
                return;
            }
            if (!displaced || Mathf.Abs(offset) > .017f) return;
            displaced = false;
            if (supported && !repair.Secure) sawSupport = true;
            if (!supported && !repair.Secure)
            {
                sawRattle = true;
                if (fixedBrace.Read(shop.Player,out _)) sawWrongSupport = true;
            }
            if (repair.Rock(supported || fixedBrace.Read(shop.Player,out _),holdingTool)) Confirm(airboxTarget);
            RefreshVerification();
            if (supported) Tell("Support suppresses the knock.","Release the support hand and rock again for an independent check.");
            else if (holdingTool) Tell("Stow the ratchet.","Shake the housing again with the other hand clear.");
            else SetGoal();
        }

        protected virtual void RefreshVerification() => shop.SetVerified(repair.Verified);
        protected void Confirm(Transform at) { fx?.PlaySocketIn(); shop.Player.Pulse(at,.40f,.085f); }
        protected virtual void FastenerChanged(SocketFastener bolt)
        {
            RefreshVerification();
            SetGoal();
        }

        void WorkSocket()
        {
            SocketFastener.SampleTool(shop,fasteners,ref engaged,stroke,fx,FastenerChanged);
        }

        protected virtual void SetGoal()
        {
            if (!shop || shop.ActiveJob != this) return;
            if (repair.Verified) Tell("Hand over the sedan.","The original bracket is flat and the unbraced filter stays quiet.");
            else if (shop.Station == ServiceStation.Hood && !hoodOpen)
                Tell("Open the bonnet.","Touch the amber release at the front of the sedan.");
            else if (rest == Rest.Car)
            {
                if (!repair.Flat)
                    Tell(repair.Mounts[0].Steps + repair.Mounts[1].Steps == 0 ? "Remove the original bracket." :
                        sawSupport ? "Loosen both bracket bolts." : sawRattle ? "Support each filter mount." : "Find the filter rattle.",
                        "Rock the black grip sideways and back. Try supporting each green pad. Loosen both bolts to remove the bracket.");
                else if (!repair.Fit)
                    Tell("Check the bracket on the twin-pin gauge.","Loosen both mounts and take the bracket to the gauge before the final vehicle test.");
                else if (!repair.Mounts[0].Tight || !repair.Mounts[1].Tight)
                {
                    if (guided && shop.Tips) shop.Player.CueRatchet();
                    Tell("Tighten both bracket bolts.","Take the belt ratchet. Seat its socket upright and turn 30 degrees, return, then repeat.");
                }
                else Tell("Rock the filter housing.","Stow the ratchet, release both support pads, and rock the black grip sideways and back.");
            }
            else if (rest == Rest.Cart && shop.Station==ServiceStation.Bench && !repair.Fit)
                Tell("Check the bracket at the workbench.","Take it from the tray and use the straightening vise and twin pins.");
            else if (rest == Rest.Cart) Tell(shop.Station == ServiceStation.Bench ? "Return the bracket to the car." :
                    repair.Fit ? "Fit the original bracket." : "Take the bracket to the bench.",
                shop.Station == ServiceStation.Bench ? "Touch the travel key on the service cart." :
                    repair.Fit ? "Release the bracket flat across the two mounting points." : "Use the travel key on the service cart.");
            else if (repair.Fit) Tell("Stow the original bracket.","Release the checked part in the cart's small tray.");
            else if (rest == Rest.Gauge && LoadRig && repair.Flat)
                Tell("Watch the loaded mounting foot.","Release the housing. The eccentric should turn once with the foot steady above the stop.");
            else if (rest == Rest.Gauge && LoadRig) Tell("Straighten the bracket that supports the air cleaner.",
                "Watch the right foot knock against its stop. The bent tab misses it. Take this bracket to the vise.");
            else if (rest == Rest.Gauge) Tell("Correct the raised ear.","Put the original bracket back into the vise and pull the handle.");
            else if (rest == Rest.Vise && !repair.Flat)
                Tell(repair.Bend < BracketRepair.InitialBend ? "Pull again to level the bracket." : "Pull the handle.",
                    "Pull the amber handle toward you. Watch the raised end come level with the reference edge.");
            else Tell("Check the bracket on both pins.","Lift the bracket out and release it flat over the test pins. Correct it further if a gap remains.");
        }

        public override void OnStationChanged(ServiceStation station)
        {
            if (!tray) return;
            tray.SetPositionAndRotation(shop.Cart.position,shop.Cart.rotation);
            EndGestures();
            SetGoal();
        }

        protected virtual void LateUpdate()
        {
            if (tray && shop) tray.SetPositionAndRotation(shop.Cart.position,shop.Cart.rotation);
            if (!movingJaw || !part || !shop || shop.Station!=ServiceStation.Bench) return;
            bool seated=rest==Rest.Vise && !part.Held;
            float target=seated ? ClosedJawZ : OpenJawZ;
            float jawZ=Mathf.MoveTowards(movingJaw.localPosition.z,target,.34f*Time.deltaTime);
            movingJaw.localPosition=new Vector3(0,0,jawZ);
            if (!jawIndicator) return;
            string status="";
            if (shop.Tips && shop.View==WorkshopShift.Page.Work && !shop.Paused)
            {
                if (seated) status=jawZ>=ClosedJawZ ? "CLAMPED" : "SEATING";
                else if (part.Held && !repair.Flat)
                    status=ShowingViseRelease(fixture) ? (shop.Player.ToggleGrab ? "TAP GRIP" : "LET GO") : "JAWS OPEN";
            }
            if (jawIndicator.text!=status) jawIndicator.text=status;
        }

        protected virtual void OnDisable()
        {
            if (!wasActive) return;
            EndGestures();
            if (hinge) hinge.localRotation = originalHingeRotation;
            foreach (var pair in originalVisibility) if (pair.Key) pair.Key.SetActive(pair.Value);
            wasActive = false;
        }
    }
}
