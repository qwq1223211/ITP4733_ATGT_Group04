using TMPro;
using UnityEngine;

namespace CarRepair
{
    public sealed class WheelJob : FleetFixture
    {
        enum Place { Hub, Cart, Rack }
        const float AxleStop=.63f;
        readonly WheelPressureTest test=new WheelPressureTest();
        readonly SocketFastener[] lugs = new SocketFastener[4];
        readonly Transform[] bubbles = new Transform[5];
        SocketFastener engagedLug;
        Mesh lugMesh, fittedShape, lowShape;
        MeshFilter tyreMesh;
        PartAudio lugSounds;
        Transform moving,axle,cart,rack,wheel,stem,visibleCore,spinAxis,crank,control,extractorTip,fluidTip,keyRest,bottleRest,spareRest;
        Transform highStop,lowStop,fillButton,ventButton,crankGrip;
        GameObject legacy,oldCore,coreCarrier,wetSpot,treadFilm,bleedLamp;
        WorkshopGrab tyre,key,bottle,spare;
        FleetTurn spin;
        Transform tyreTag;
        TextMeshPro liftReadout,gauge,mountedReadout,tyreTagText;
        AudioSource escapingAir;
        AudioClip leakSound;
        Transform mountedGauge,readingHandle,pressureNeedle;
        bool mountedReading;
        float sampledPressure;
        bool restoreLegacy,fluidTouch,coreEngaged;
        bool celebratedCore, celebratedSeal, celebratedBubble;
        System.Collections.Generic.List<Material> vehicleMaterials;
        int epoch=-1,lastPressure=-1,observedState=-1;
        float liftHeight,demand,spinAngle,coreTurn,bubbleTime;
        readonly RatchetStroke pawl=new RatchetStroke();
        Vector3 previousKey;
        Place place;
        bool Moving=>Mathf.Abs(liftHeight-demand)>.0001f;
        bool AtAxle=>!Moving && Mathf.Abs(liftHeight-AxleStop)<.005f;
        bool AllLugs(int depth) { for(int i=0;i<lugs.Length;i++) if(lugs[i].Steps!=depth) return false; return true; }
        public override bool CanTravel=>tyre && !Moving && !tyre.Held && !key.Held && !bottle.Held && !spare.Held && !spin.Held;
        public override Transform InspectTarget=>place==Place.Hub?axle:wheel;
        public override ServiceStation? SuggestedStation
        {
            get
            {
                if(!tyre || Moving || tyre.Held) return null;
                if(place==Place.Cart) return shift.Station==ServiceStation.Bench ? ServiceStation.Wheel : shift.Station==ServiceStation.Wheel ? ServiceStation.Bench : (ServiceStation?)null;
                if(shift.Station==ServiceStation.Lift && (AtAxle || ReadyForReading)) return ServiceStation.Wheel;
                if(shift.Station==ServiceStation.Wheel && place==Place.Hub && !AtAxle && !ReadyForReading) return ServiceStation.Lift;
                if(shift.Station==ServiceStation.Wheel && place==Place.Hub && test.Passed && AtAxle && AllLugs(2)) return ServiceStation.Lift;
                return null;
            }
        }
        public override Transform ObservationTarget => shift && shift.Station==ServiceStation.Lift && !AtAxle && !Moving && !test.Replaced ? highStop : null;
        public override Transform HintAnchor
        {
            get
            {
                if(!tyre) return null;
                if(ReadyForReading) return readingHandle;
                if(tyre.Held) return place!=Place.Cart ? cart : shift.Station==ServiceStation.Bench ? rack : axle;
                if(shift.Station==ServiceStation.Lift && AtAxle && place==Place.Hub && !AllLugs(2)) return null;
                if(shift.Station==ServiceStation.Lift && (Moving || !AtAxle || test.Passed)) return test.Passed?lowStop:highStop;
                if(place==Place.Cart || test.Passed && place==Place.Rack) return wheel;
                if(place==Place.Hub)
                {
                    if(!AtAxle) return highStop;
                    for(int i=0;i<lugs.Length;i++) if(lugs[i].Steps!=(test.Passed?2:0)) return lugs[i].Socket;
                    return test.Passed?lowStop:wheel;
                }
                if(test.EmptyStem) return spare.Held?stem:spare.transform;
                if(test.Replaced && test.Pressure<WheelPressureTest.TargetKpa-2) return fillButton;
                if(!ValveVisible()) return crankGrip;
                if(test.Replaced || !test.ValveBubbles) return test.WetValve || bottle.Held?stem:bottle.transform;
                if(test.Pressure>2) return ventButton;
                return key.Held?stem:key.transform;
            }
        }
        protected override string ActionText(Transform target)
        {
            if (Moving) return "Lift moving";
            if (target==readingHandle) return mountedReading ? "240 kPa OK" : "Read pressure";
            if (target==highStop) return "Press WHEEL";
            if (target==lowStop) return "Press LOW";
            if (target==cart) return "Set in cart";
            if (target==rack) return "Seat on stand";
            if (target==axle) return "Refit wheel";
            if (target==wheel)
            {
                if (place==Place.Cart && !test.Passed && shift.Station!=ServiceStation.Bench) return "Go to bench";
                if (place==Place.Cart && test.Passed && shift.Station!=ServiceStation.Wheel) return "Go to wheel";
                return "Lift wheel";
            }
            if (target==crankGrip) return "Turn valve up";
            if (target==fillButton) return "Fill to 240";
            if (target==ventButton) return "Vent to zero";
            if (target==bottle.transform) return "Take leak fluid";
            if (target==spare.transform) return "Take new core";
            if (target==key.transform) return "Take core key";
            if (target==stem)
            {
                if (test.EmptyStem) return "Insert core";
                if (test.WetValve) return test.Replaced ? "Watch seal" : "Watch bubbles";
                if (key.Held && test.Pressure<=2)
                    return WorkshopLocale.Tr("Key: Undo core CCW","拆芯器逆时针卸旧芯");
                return key.Held ? "Turn core out" : "Dab valve";
            }
            return test.Passed ? "Tighten lug" : "Loosen lug";
        }

        public override float HintRotationDegrees => place == Place.Hub && !test.Passed ? -32f : base.HintRotationDegrees;
        public override bool HintRotate
        {
            get
            {
                var point=HintAnchor;
                if (!point) return false;
                if(point==crankGrip || (point==stem && key.Held)) return true;
                for(int i=0;i<lugs.Length;i++) if(point==lugs[i].Socket) return true;
                return false;
            }
        }

        public override void Begin(WorkshopShift owner,bool guided)
        {
            shift=owner;
            var old=shift.Cart.parent ? shift.Cart.parent.Find("VehicleLift") : null;
            if(old)
            {
                legacy=old.gameObject;
                restoreLegacy=legacy.activeSelf;
                HideLegacyLiftMasts(old);
                legacy.SetActive(false);
            }
            var lift=Own(shift.Bay,"Two post wheel lift",Vector3.zero);
            moving=Node(lift,"Sliding carriages and vehicle",Vector3.zero);
            BuildLift(lift);
            var van=Node(moving,"Courier service van",Vector3.zero);
            var vanVisual=Instantiate(FleetVehicleLibrary.Load().van,van,false);
            vehicleMaterials=WorkshopToolModels.UpgradeFleetVehicleMaterials(van);
            var shell=van.gameObject.AddComponent<BoxCollider>();
            shell.center=V(0,.92f,-.03f); shell.size=V(1.61f,1.24f,4.08f);
            axle=Node(van,"Right rear axle",V(.88f,.36f,-1.25f));
            var rotor=Disc(axle,"Rear brake drum",V(-.050f,0,0),.33f,.14f,Iron);
            rotor.transform.localRotation=Quaternion.Euler(0,0,90);
            rotor.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            lugMesh = MechanicalHardware.MakeHexHead();
            lugSounds = axle.gameObject.AddComponent<PartAudio>();
            var samples = shift.Sedan.GetComponentInChildren<PartAudio>(true);
            if (samples)
            {
                lugSounds.grab = samples.grab;
                lugSounds.release = samples.release;
                lugSounds.socketIn = samples.socketIn;
            }
            var lugSource = axle.GetComponent<AudioSource>();
            lugSource.spatialBlend = 1f;
            lugSource.minDistance = .25f;
            for (int i = 0; i < lugs.Length; ++i)
            {
                float angle = (i * 90 + 45) * Mathf.Deg2Rad;
                var position = V(.127f, .092f * Mathf.Cos(angle), .092f * Mathf.Sin(angle));
                var lug = new SocketFastener(axle,"Captive lug " + (i + 1),position,new MechanicalBolt(true,Refresh));
                lug.Socket.localRotation = Quaternion.Euler(0,0,-90);
                lug.Head.GetComponent<MeshFilter>().sharedMesh = lugMesh;
                lugs[i] = lug;
            }
            var sled=Own(shift.Cart,"Low wheel carrier",V(.04f,0,.78f));
            BuildCradle(sled,.71f);
            cart=Node(sled,"Transit axle",V(0,.71f,0));
            cart.localRotation=Quaternion.Euler(0,90,0);
            var stand=Own(shift.Bench,"Tyre service stand",V(.42f,-.94f,-.90f));
            stand.localRotation=Quaternion.Euler(0,122,0);
            BuildCradle(stand,.73f);
            rack=Node(stand,"Inspection spindle",V(0,.73f,-.039f));
            rack.localRotation=Quaternion.Euler(0,90,0);
            BuildBench(stand);
            BuildTyre(vanVisual.transform.Find("Right rear wheel"));
            tyreTag=Node(axle,"Tyre condition tag",V(.147f,.38f,0));
            tyreTag.localRotation=Quaternion.Euler(0,-90,0);
            Box(tyreTag,"Tag backing",Vector3.zero,V(.155f,.034f,.002f),Iron).GetComponent<Collider>().enabled=false;
            tyreTagText=Text(tyreTag,WorkshopLocale.Tr("LOW TYRE","胎压过低"),V(0,0,-.002f),.022f);
            tyreTagText.color=Amber;
            WorkshopLocale.Apply(tyreTagText);
            mountedGauge=Node(axle,"Long-reach delivery gauge",V(.30f,.48f,.09f));
            mountedGauge.localRotation=Quaternion.Euler(0,-90,0);
            Vector3 valve=mountedGauge.InverseTransformPoint(visibleCore.position);
            Rod(mountedGauge,"Gauge extension",valve,Vector3.zero,.014f,.014f,Alloy).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.ChromeSteel;
            var gBox=Box(mountedGauge,"Pressure gauge housing",Vector3.zero,V(.14f,.079f,.044f),Iron);
            gBox.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            gBox.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            mountedReadout=Text(mountedGauge,"-- kPa",V(0,.009f,-.026f),.022f);
            var readBtn=Key(mountedGauge,"Read installed pressure",V(0,-.063f,-.012f),V(.085f,.040f,.042f),Amber,ReadInstalledPressure);
            readBtn.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            readBtn.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.SafetyOrange;
            readingHandle=readBtn.transform;
            Refresh();
        }

        bool ReadyForReading => test.Passed && place==Place.Hub && AllLugs(2) && !Moving && liftHeight<.005f;

        void ReadInstalledPressure()
        {
            if(shift.Paused || shift.Station!=ServiceStation.Wheel || !ReadyForReading) return;
            sampledPressure=test.Pressure;
            mountedReading=Mathf.Abs(sampledPressure-WheelPressureTest.TargetKpa)<=2;
            Click(readingHandle);
            Refresh();
        }

        void BuildLift(Transform lift)
        {
            foreach(int sign in new[]{-1,1})
            {
                float x=1.55f*sign;
                Box(lift,"Bolted column base",V(x,.052f,0),V(.47f,.104f,.48f),Iron).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
                Box(lift,"Column foot seam",V(x,.111f,0),V(.235f,.017f,.310f),Iron).GetComponent<Collider>().enabled=false;
                Box(lift,"Stationary post",V(x,1.47f,0),V(.214f,2.84f,.29f),Teal).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;
                Box(lift,"Guide rail",V(x-sign*.12f,1.39f,0),V(.04f,2.62f,.116f),Alloy).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.ChromeSteel;
                for(int j=0;j<6;j++) Box(lift,"Safety lock notch",V(x+sign*.108f,.42f+j*.32f,.07f),V(.014f,.032f,.062f),Recess);
                Box(moving,"Sliding carriage",V(x-sign*.095f,.32f,0),V(.20f,.39f,.33f),Iron).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
                foreach(int end in new[]{-1,1})
                {
                    var pivot=V(x-sign*.12f,.198f,end*.091f);
                    var elbow=V(sign*1.06f,.198f,end*.32f);
                    var pad=V(sign*.67f,.201f,end*.89f);
                    Rod(moving,"Swing arm sleeve",pivot,elbow,.17f,.098f,Amber).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.SafetyOrange;
                    Rod(moving,"Telescopic support arm",elbow,pad,.104f,.073f,Alloy).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.BrushedAlloy;
                    WorkshopProps.Cylinder(moving,"Load pad",pad+Vector3.up*.050f,V(.16f,.027f,.16f),Recess).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.MatteRubber;
                    foreach (int side in new[]{-1,1})
                    {
                        var anchor=V(x+side*.167f,.108f,end*.163f);
                        WorkshopProps.Cylinder(lift,"Anchor washer",anchor,V(.059f,.004f,.059f),Iron).GetComponent<Collider>().enabled=false;
                        WorkshopProps.Cylinder(lift,"Base anchor",anchor+Vector3.up*.014f,V(.037f,.010f,.037f),Alloy).GetComponent<Collider>().enabled=false;
                    }
                }
            }
            control=Node(lift,"Lift pendant",V(1.70f,1.12f,0));
            control.localRotation=Quaternion.Euler(0,-90,0);
            var enc=Box(control,"Control enclosure",Vector3.zero,V(.32f,.36f,.084f),Iron);
            enc.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            enc.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            WorkshopProps.Cylinder(control,"Cable gland",V(.086f,-.19f,0),V(.035f,.013f,.035f),Recess).GetComponent<Collider>().enabled=false;
            Rod(control,"Control loom",V(.086f,-.198f,0),V(.086f,-.27f,.07f),.015f,.015f,Recess).GetComponent<Collider>().enabled=false;
            liftReadout=Text(control,"DELIVERY",V(0,.117f,-.048f),.021f);
            WorkshopLocale.Apply(liftReadout);
            for(int i=0;i<3;i++)
            {
                if(i==1) continue; // Van wheel service only uses LOW and WHEEL stops; omit unused HOOD stop.
                int stop=i;
                string label=i==0?"LOW":"WHEEL";
                float x=i==0 ? -.068f : .068f;
                var button=Key(control,label+" lift stop",V(x,-.018f,-.060f),V(.082f,.062f,.038f),i==2?Amber:Teal,()=>SetHeight(stop));
                button.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                button.GetComponent<Renderer>().sharedMaterial=i==2 ? WorkshopToolModels.SafetyOrange : WorkshopToolModels.AnodizedTeal;
                if(i==0) lowStop=button.transform;
                if(i==2) highStop=button.transform;
                Text(control,label,V(x,-.084f,-.048f),.014f);
            }
        }
        void SetHeight(int setting)
        {
            if(shift.Station!=ServiceStation.Lift) { shift.Inform("Operate the pendant from the lift landing."); return; }
            if(Moving || tyre.Held || shift.Player.BusyHands || place!=Place.Hub || !AllLugs(2))
            { shift.Inform("Lift interlock: seat the wheel, secure all four lugs and free both hands."); return; }
            demand=setting==0?0:setting==1?.22f:AxleStop;
            Click(control); Refresh();
        }
        static void BuildCradle(Transform p,float centre)
        {
            Box(p,"Cradle foot",V(0,.065f,0),V(.57f,.09f,.31f),Iron);
            foreach(int s in new[]{-1,1})
            {
                Box(p,"End upright",V(s*.255f,centre*.42f,0),V(.045f,centre*.69f,.23f),Teal);
                var roller=Disc(p,"Tyre roller",V(s*.177f,centre-.333f,0),.095f,.245f,Alloy);
                roller.GetComponent<Collider>().enabled=false;
            }
            Box(p,"Wheel stop",V(0,centre-.10f,.146f),V(.39f,.24f,.033f),Iron);
        }
        void BuildBench(Transform stand)
        {
            spinAxis=Node(stand,"Crank axis",V(0,.73f,-.226f));
            crank=Node(spinAxis,"Inspection crank",Vector3.zero);
            var armGo=Box(crank,"Crank arm",V(.096f,0,0),V(.201f,.025f,.023f),Alloy);
            armGo.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            armGo.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.ChromeSteel;
            var handle=Disc(crank,"Turn wheel handle",V(.189f,0,-.034f),.047f,.093f,Amber);
            handle.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.BuildKnurledKnobMesh(1f,2f);
            handle.transform.localRotation=Quaternion.identity;
            handle.transform.localScale=V(.047f,.047f,.0465f);
            if (handle.TryGetComponent<CapsuleCollider>(out var handleCap)) handleCap.direction=2;
            handle.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.SafetyOrange;
            crankGrip=handle.transform;
            spin=new FleetTurn(handle,spinAxis);
            // Quick-step spin button on the stand base so seated players can either crank physically OR tap to bring the valve up.
            var spinBtn=Key(stand,"Step wheel rotation",V(.18f,.50f,-.18f),V(.068f,.044f,.032f),Teal,()=>
            {
                if (place!=Place.Rack) return;
                TurnSpindle(60f);
                WorkshopAtmosphere.PlayRatchetClick();
                Click(crankGrip);
            });
            spinBtn.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            spinBtn.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;
            var baseplate=Own(shift.Bench,"Pressure and leak station",V(-.17f,.03f,-.22f));
            var pConsole=Box(baseplate,"Pressure console",V(0,.052f,0),V(.48f,.11f,.23f),Iron);
            pConsole.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            pConsole.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            var pBack=Box(baseplate,"Instrument back",V(0,.14f,.073f),V(.46f,.14f,.052f),Teal);
            pBack.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            pBack.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;
            gauge=Text(baseplate,"196 kPa",V(-.068f,.152f,.041f),.026f);
            var scale=Node(baseplate,"Tyre pressure dial",V(.100f,.141f,.039f));
            Disc(scale,"Gauge face",Vector3.zero,.109f,.008f,Recess).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DarkGunmetal;
            for(int i=0;i<=10;i++)
            {
                float rad=Mathf.Deg2Rad*Mathf.Lerp(205,-25,i/10f);
                Box(scale,i==8?"Specified pressure":"Graduation",V(Mathf.Cos(rad)*.044f,Mathf.Sin(rad)*.044f,-.008f),
                    i==8?V(.008f,.012f,.005f):V(.004f,.007f,.005f),i==8?Green:Alloy);
            }
            pressureNeedle=Node(scale,"Live pressure needle",V(0,0,-.012f));
            Box(pressureNeedle,"Pointer",V(.018f,0,0),V(.040f,.004f,.003f),Amber).GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.DialNeedle;
            Text(baseplate,"TEST PRESSURE   240 kPa",V(0,.202f,.042f),.015f);
            var ventGo=Key(baseplate,"Bleed pressure",V(-.126f,.117f,-.041f),V(.119f,.034f,.069f),Red,()=>Pressure(false));
            ventGo.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            ventButton=ventGo.transform;
            var fillGo=Key(baseplate,"Regulated fill",V(.126f,.117f,-.041f),V(.119f,.034f,.069f),Teal,()=>Pressure(true));
            fillGo.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            fillGo.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;
            fillButton=fillGo.transform;
            bleedLamp=Box(baseplate,"Pressure pilot",V(0,.114f,-.039f),V(.025f,.012f,.024f),Amber);
            Text(baseplate,"VENT       240 kPa FILL",V(0,.063f,-.120f),.017f);
            keyRest=Node(baseplate,"Core driver rest",V(.172f,.114f,.014f));
            var wrench=Own(keyRest,"Valve core driver",Vector3.zero);
            var keyGripCol=wrench.gameObject.AddComponent<BoxCollider>();
            keyGripCol.size=V(.036f,.036f,.112f);
            WorkshopToolModels.BuildValveCoreDriverVisuals(wrench);
            extractorTip=Node(wrench,"Fork working end",V(0,0,.106f));
            key=Pickable(wrench,keyGripCol,g=>g.Dock(keyRest,Vector3.zero,Quaternion.identity));
            bottleRest=Node(baseplate,"Leak fluid rest",V(-.19f,.197f,.017f));
            var applicator=Own(bottleRest,"Leak fluid applicator",Vector3.zero);
            var bottleGripCol=applicator.gameObject.AddComponent<BoxCollider>();
            bottleGripCol.size=V(.058f,.112f,.048f);
            WorkshopToolModels.BuildLeakBottleVisuals(applicator);
            fluidTip=Node(applicator,"Wick tip",V(0,.080f,.069f));
            bottle=Pickable(applicator,bottleGripCol,g=>g.Dock(bottleRest,Vector3.zero,Quaternion.identity));
            spareRest=Node(baseplate,"Replacement core nest",V(-.063f,.145f,.022f));
            var replacement=Own(spareRest,"New core and insertion sleeve",Vector3.zero);
            var sleeveGripCol=replacement.gameObject.AddComponent<BoxCollider>();
            sleeveGripCol.size=V(.040f,.038f,.072f);
            WorkshopToolModels.BuildCoreSleeveVisuals(replacement);
            coreCarrier=replacement.gameObject;
            spare=Pickable(replacement,sleeveGripCol,ReleaseSpare);
            spare.CanGrab=()=>test.EmptyStem;
            oldCore=WorkshopToolModels.BuildRemovedCoreVisuals(baseplate,V(.065f,.125f,.012f));
            oldCore.SetActive(false);
        }
        void BuildTyre(Transform wheelModel)
        {
            wheel=Own(axle,"Original rear wheel",Vector3.zero);
            wheelModel.SetParent(wheel,false);
            wheelModel.localPosition=Vector3.zero;
            tyreMesh=wheelModel.GetComponentInChildren<MeshFilter>();
            fittedShape=FleetVehicleLibrary.Load().roundTyre;
            lowShape=FleetVehicleLibrary.Load().loadedTyre;
            var grip=wheel.gameObject.AddComponent<BoxCollider>();
            grip.size=V(.216f,.63f,.63f);
            stem=Node(wheel,"Valve stem",V(.128f,-.214f,.091f));
            BuildLeakSound();
            WorkshopToolModels.BuildValveStemVisuals(stem,out visibleCore);
            wetSpot=Disc(stem,"Valve test film",V(.026f,0,0),.058f,.004f,Teal);
            wetSpot.transform.localRotation=Quaternion.Euler(0,0,90);
            wetSpot.SetActive(false);
            treadFilm=Box(wheel,"Tread test film",V(0,.360f,0),V(.092f,.004f,.050f),Teal);
            treadFilm.SetActive(false);
            for(int i=0;i<bubbles.Length;i++)
            {
                var bubble=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bubble.name="Growing leak bubble";
                bubble.GetComponent<Collider>().enabled=false;
                bubble.GetComponent<Renderer>().sharedMaterial=WorkshopProps.Finish(new Color32(171,226,202,255));
                bubble.transform.SetParent(stem,false); bubbles[i]=bubble.transform; bubble.SetActive(false);
            }
            tyre=Pickable(wheel,grip,ReleaseWheel);
            tyre.CanGrab=()=>!Moving && (place!=Place.Hub || AtAxle && AllLugs(0));
        }
        void BuildLeakSound()
        {
            const int rate=22050;
            var random=new System.Random(619);
            var samples=new float[rate];
            float low=0;
            for(int i=0;i<samples.Length;i++)
            {
                float white=(float)random.NextDouble()*2f-1f;
                low+=.34f*(white-low);
                float fade=Mathf.Clamp01(Mathf.Min(i,samples.Length-1-i)/115f);
                samples[i]=(white-low)*.31f*fade;
            }
            leakSound=AudioClip.Create("Slow valve leak",samples.Length,1,rate,false);
            leakSound.SetData(samples,0);
            escapingAir=stem.gameObject.AddComponent<AudioSource>();
            escapingAir.clip=leakSound;
            escapingAir.playOnAwake=false;
            escapingAir.loop=true;
            escapingAir.spatialBlend=1;
            escapingAir.dopplerLevel=0;
            escapingAir.rolloffMode=AudioRolloffMode.Linear;
            escapingAir.minDistance=.12f;
            escapingAir.maxDistance=.93f;
            escapingAir.volume=0;
            escapingAir.Play();
        }

        void ReleaseWheel(WorkshopGrab part)
        {
            Place next=Place.Cart;
            if(Distance(wheel,cart)<.35f) next=Place.Cart;
            else if(shift.Station==ServiceStation.Bench && Distance(wheel,rack)<.32f) next=Place.Rack;
            else if(shift.Station==ServiceStation.Wheel && AtAxle && Distance(wheel,axle)<.23f &&
                    Vector3.Dot(wheel.right,axle.right)>.46f) next=Place.Hub;
            else Fail("wheel-seat","Align the outward wheel face with its original rear hub, cart trough or inspection spindle.");
            place=next;
            spinAngle=0;
            part.Dock(place==Place.Cart?cart:place==Place.Rack?rack:axle,Vector3.zero,Quaternion.identity);
            Refresh();
        }
        void Pressure(bool fill)
        {
            if(place!=Place.Rack || tyre.Held || shift.Station!=ServiceStation.Bench)
            { Fail("gauge","Seat the wheel in the pressure stand."); return; }
            if(fill && test.EmptyStem) { shift.Inform("The stem is empty. Fit the replacement core first."); return; }
            if(fill) test.Fill(); else test.Vent();
            Click(bleedLamp.transform); Refresh();
        }
        void ReleaseSpare(WorkshopGrab part)
        {
            shift.RecordInstallAttempt();
            Vector3 nose=part.transform.TransformPoint(V(0,0,.068f));
            if(place==Place.Rack && !tyre.Held && Vector3.Distance(nose,visibleCore.position)<.075f &&
                Vector3.Dot(part.transform.forward,-stem.right)>.45f && test.InstallCore())
            {
                Click(stem); coreCarrier.SetActive(false);
                if(!celebratedCore) { celebratedCore=true; WorkshopAtmosphere.CelebrateStep(stem.position); }
            }
            else
            { part.Dock(spareRest,Vector3.zero,Quaternion.identity); Fail("fresh-core","Insert the brass tip into the empty, vented stem."); }
            Refresh();
        }
        bool ValveVisible()
        {
            if(place!=Place.Rack || tyre.Held || shift.Station!=ServiceStation.Bench) return false;
            return stem.position.y-wheel.position.y>.105f;
        }
        void Update()
        {
            if(!tyre) return;
            if(shift.Paused) { escapingAir.volume=0; return; }
            MoveLift(Time.deltaTime);
            if(!Moving) RefreshLiftReadout();
            if(tyreTag)
            {
                bool showTyreTag=place==Place.Hub && !test.Replaced && shift.ShowingHint;
                if(tyreTag.gameObject.activeSelf!=showTyreTag) tyreTag.gameObject.SetActive(showTyreTag);
            }
            if(shift.PanelOpen) return;
            if(epoch!=shift.Player.TrackingEpoch)
            { epoch=shift.Player.TrackingEpoch; coreEngaged=fluidTouch=false; coreTurn=0; SocketFastener.Disengage(ref engagedLug,pawl); }
            ReadLugs();
            float delta=spin.Read(shift.Player);
            if(place==Place.Rack && !tyre.Held)
            {
                TurnSpindle(delta);
                ReadFluid(); ReadDriver();
            }
            else { coreEngaged=fluidTouch=false; }
            TickPressure(Time.deltaTime);
        }
        void MoveLift(float dt)
        {
            if(!Moving) return;
            float speed=shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? .52f : .32f;
            liftHeight=Mathf.MoveTowards(liftHeight,demand,speed*dt);
            moving.localPosition=Vector3.up*liftHeight;
            liftReadout.text=Mathf.RoundToInt(100*liftHeight)+" cm";
            if(!Moving) Refresh();
        }
        void TurnSpindle(float degrees)
        {
            if(place!=Place.Rack || tyre.Held) return;
            spinAngle+=degrees;
            crank.localRotation=Quaternion.Euler(0,0,spinAngle);
            wheel.localRotation=Quaternion.AngleAxis(-spinAngle,Vector3.right);
        }
        void TickPressure(float dt)
        {
            float pace=shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 2.2f : 1f;
            test.Observe(dt*pace,ValveVisible());
            var shape=place==Place.Hub && liftHeight<.035f && test.Pressure<WheelPressureTest.TargetKpa-8 ? lowShape : fittedShape;
            if(tyreMesh.sharedMesh!=shape) tyreMesh.sharedMesh=shape;
            bool leaking=!test.EmptyStem && !test.Replaced && test.Pressure>=20;
            escapingAir.volume=leaking?.21f*Mathf.Clamp01(test.Pressure/WheelPressureTest.TargetKpa):0;
            ShowBubbles(dt);
            int kpa=Mathf.RoundToInt(test.Pressure);
            if(kpa!=lastPressure) { gauge.text=kpa+" kPa"; pressureNeedle.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(205,-25,Mathf.Clamp01(kpa/300f))); lastPressure=kpa; }
            if(observedState!=StateBits()) Refresh();
        }

        void ReadLugs()
        {
            if (!shift.Player.RatchetHeld)
            {
                SocketFastener.Disengage(ref engagedLug,pawl);
                return;
            }
            SampleLugs(shift.Player.RatchetTip,shift.Player.Loosen);
        }

        void SampleLugs(Transform tip,bool loosen)
        {
            if (shift.Station != ServiceStation.Wheel || !AtAxle || place != Place.Hub || tyre.Held)
            {
                SocketFastener.Disengage(ref engagedLug,pawl);
                return;
            }
            SocketFastener.SamplePose(shift,lugs,ref engagedLug,pawl,lugSounds,null,tip,loosen);
        }
        void ReadFluid()
        {
            if(!bottle.Held || !shift.Player.HandOperational(bottle.interactorsSelecting[0].transform))
            { fluidTouch=false; return; }
            ApplyFluid(fluidTip.position);
        }
        void ApplyFluid(Vector3 world)
        {
            if(place!=Place.Rack || tyre.Held) return;
            var point=wheel.InverseTransformPoint(world);
            float radius=Mathf.Sqrt(point.y*point.y+point.z*point.z);
            bool valve=Vector3.Distance(world,visibleCore.position)<.057f;
            bool tread=Mathf.Abs(point.x)<.13f && Mathf.Abs(radius-.36f)<.039f;
            if(!fluidTouch && (valve || tread))
            {
                test.Spray(valve); Click(fluidTip);
                if(!valve) treadFilm.transform.localPosition=V(Mathf.Clamp(point.x,-.07f,.07f),point.y/radius*.361f,point.z/radius*.361f);
                Refresh();
            }
            fluidTouch=valve || tread;
        }
        void ReadDriver()
        {
            if(!key.Held || !shift.Player.HandOperational(key.interactorsSelecting[0].transform))
            { coreEngaged=false; coreTurn=0; return; }
            ApplyDriverPose(extractorTip.position,extractorTip.forward,extractorTip.up);
        }
        void ApplyDriverPose(Vector3 position,Vector3 forward,Vector3 up)
        {
            if(place!=Place.Rack || tyre.Held || test.EmptyStem || test.Replaced ||
                Vector3.Distance(position,visibleCore.position)>.060f || Vector3.Dot(forward,-stem.right)<.50f)
            { coreEngaged=false; coreTurn=0; return; }
            var radial=Vector3.ProjectOnPlane(up,stem.right);
            if(!coreEngaged) { coreEngaged=true; previousKey=radial; return; }
            float step=Vector3.SignedAngle(previousKey,radial,stem.right); previousKey=radial;
            if(Mathf.Abs(step)>55) { coreTurn=0; return; }
            coreTurn=Mathf.Max(0,coreTurn-step);
            if(coreTurn<35) return;
            coreTurn=0;
            if(!test.RemoveCore()) { shift.Inform("Core under pressure. Use VENT and check the gauge first."); return; }
            Click(extractorTip); Refresh();
        }
        void ShowBubbles(float dt)
        {
            bubbleTime+=dt;
            for(int i=0;i<bubbles.Length;i++)
            {
                bool active=test.ProducesBubbles && place==Place.Rack;
                if(bubbles[i].gameObject.activeSelf!=active) bubbles[i].gameObject.SetActive(active);
                if(!active) continue;
                float age=Mathf.Repeat(bubbleTime*.71f+i*.213f,1f);
                bubbles[i].localPosition=V(.031f+age*.020f,.012f*Mathf.Sin(i*2.4f)+age*.010f,.012f*Mathf.Cos(i*2.4f));
                bubbles[i].localScale=Vector3.one*(.006f+age*.023f);
            }
        }
        string Evidence()
        {
            string e=test.ValveBubbles?"Fresh bubbles formed at the core. ":"";
            if(test.EmptyStem) e+="Stem vented; old core out. ";
            if(test.Replaced) e+="New core installed. ";
            if(test.Passed) e+="Wet valve held 240 kPa with no fresh bubbles.";
            if(mountedReading) e+=" Installed gauge: "+Mathf.RoundToInt(sampledPressure)+" kPa.";
            return e.Length>0?e.TrimEnd():"Leak source unobserved.";
        }
        void RefreshLiftReadout()
        {
            if(AtAxle && shift.Station==ServiceStation.Lift)
            {
                if(place!=Place.Hub)
                {
                    SetLocalizedText(liftReadout,WorkshopLocale.Tr("Refit rear wheel","先装回后轮"));
                    return;
                }
                if(!AllLugs(2))
                {
                    SetLocalizedText(liftReadout,WorkshopLocale.Tr("Tighten 4 lugs","拧紧四颗螺母"));
                    return;
                }
            }
            SetLocalizedText(liftReadout,Moving
                ? WorkshopLocale.Tr("MOVING","升降中")
                : AtAxle
                    ? WorkshopLocale.Tr("WHEEL  •  LOCKED","后轮位  •  已锁")
                    : liftHeight>.01f
                        ? WorkshopLocale.Tr("MID  •  LOCKED","中位  •  已锁")
                        : WorkshopLocale.Tr("DELIVERY","落地交付位"));
        }

        int StateBits() => (test.ValveBubbles?1:0) | (test.EmptyStem?2:0) | (test.Replaced?4:0) | (test.Passed?8:0);
        void Refresh()
        {
            observedState=StateBits();
            bool ready=ReadyForReading;
            if(!ready || Mathf.Abs(sampledPressure-test.Pressure)>.01f) mountedReading=false;
            if(test.ValveBubbles && !celebratedBubble) { celebratedBubble=true; WorkshopAtmosphere.CelebrateStep(stem.position); }
            if(test.Passed && !celebratedSeal) { celebratedSeal=true; WorkshopAtmosphere.CelebrateStep(stem.position); }
            bool verified=ready && mountedReading;
            // Hide floating "LOW TYRE" tag during normal exploration (the flattened sidewall mesh shows it physically);
            // surface only when player requests a hint (X/A or Show me).
            tyreTag.gameObject.SetActive(place==Place.Hub && !test.Replaced && shift.ShowingHint);
            if(tyreTagText) SetLocalizedText(tyreTagText,WorkshopLocale.Tr("LOW TYRE","胎压过低"));
            mountedGauge.gameObject.SetActive(ready);
            mountedReadout.text=verified?Mathf.RoundToInt(sampledPressure)+" kPa":"-- kPa";
            shift.SetVerified(verified);
            RefreshLiftReadout();
            for(int i=0;i<lugs.Length;i++)
            {
                var lug = lugs[i];
                lug.SuggestedLoosen = !test.Passed;
                lug.Head.GetComponent<Renderer>().sharedMaterial = lug.Steps == 2 ? WorkshopToolModels.ChromeSteel : WorkshopToolModels.MachinedBrass;
                lug.Socket.gameObject.SetActive(place == Place.Hub);
            }
            visibleCore.gameObject.SetActive(!test.EmptyStem);
            oldCore.SetActive(test.EmptyStem || test.Replaced);
            wetSpot.SetActive(test.WetValve); treadFilm.SetActive(test.WetTread);
            Tint(bleedLamp,test.Passed?Green:test.Pressure<2?Recess:Amber);
            string goal,hint;
            if(verified)
            {
                goal=WorkshopLocale.Tr("Van wheel service complete","厢式货车后轮检修完成");
                hint=WorkshopLocale.Tr("Valve core replaced, 240 kPa verified on the hub, and lift lowered. Press Hand over below to invoice.",
                    "气门芯已更换、装车实测 240 kPa 正常且举升台已降落。点击下方「交车」回前台结账。");
            }
            else if(ready)
            {
                goal=WorkshopLocale.Tr("Read the installed tyre pressure","读取装车后的实测胎压");
                hint=WorkshopLocale.Tr("At Rear wheel, press the amber key on the long-reach gauge to verify 240 kPa.",
                    "在「后轮」工位按下长杆胎压表的琥珀色按键，确认读数达到 240 kPa。");
            }
            else if(Moving)
            {
                goal=WorkshopLocale.Tr("Wait for the lift to lock","等待举升台锁定到位");
                hint=WorkshopLocale.Tr("The van, four support pads and both carriages travel together.",
                    "货车与举升台正在平稳移动，请等待锁定。");
            }
            else if(place==Place.Hub && test.Passed)
            {
                goal=AllLugs(2)
                    ? WorkshopLocale.Tr("Lower the van to delivery height","降下举升台至交付高度")
                    : WorkshopLocale.Tr("Secure all four wheel lugs","用棘轮扳手拧紧四颗轮毂螺母");
                hint=AllLugs(2)
                    ? WorkshopLocale.Tr("At the lift pendant press LOW.","在举升台控制盒按下 LOW 降到底。")
                    : WorkshopLocale.Tr("Set ratchet to TIGHTEN. Seat the socket on each lug and swing until seated.",
                        "将棘轮扳手切到拧紧（TIGHTEN），逐一拧紧 4 颗轮毂螺母。");
            }
            else if(place==Place.Hub)
            {
                goal=AtAxle
                    ? WorkshopLocale.Tr("Remove the right rear wheel","拆下右后车轮")
                    : WorkshopLocale.Tr("Raise the van to wheel height","将货车举升至拆轮高度");
                hint=AtAxle
                    ? WorkshopLocale.Tr("Take the ratchet from your hip, flip pawl to LOOSEN, undo all 4 lugs and set the wheel in the cart.",
                        "从腰间拿起棘轮扳手并拨到「松开」，依次卸下 4 颗螺母后将车轮抱上低位工具车。")
                    : WorkshopLocale.Tr("At the lift pendant press WHEEL and wait for its lock.",
                        "在举升台控制盒按下 WHEEL 升至后轮高度并等待锁定。");
            }
            else if(place==Place.Cart)
            {
                goal=test.Passed
                    ? WorkshopLocale.Tr("Return the wheel to its original hub","把修好的车轮装回后轮毂")
                    : WorkshopLocale.Tr("Take the wheel to the pressure stand","把车轮搬到工作台检测架");
                hint=WorkshopLocale.Tr("Switch station with empty hands. Lift the wheel from the low cart trough and seat it on the spindle.",
                    "空手点击下方工位按钮切换。从低位工具车抱起车轮装到对应转轴上。");
            }
            else if(test.Passed)
            {
                goal=WorkshopLocale.Tr("Return the tested wheel","将检测通过的车轮放回工具车");
                hint=WorkshopLocale.Tr("Place it in the cart trough. At Wheel fit it to the right rear hub with the valve facing out.",
                    "将车轮放回工具车托槽，回到「后轮」工位对准右后轮毂装回（气门嘴朝外）。");
            }
            else if(test.Replaced)
            {
                goal=WorkshopLocale.Tr("Prove the repair at 240 kPa","充气至 240 kPa 并复查密封");
                hint=WorkshopLocale.Tr("Press regulated FILL, reapply fluid to the valve, then hold it in the upper inspection area.",
                    "按 FILL 充气至 240 kPa，给气门嘴补涂检漏液并保持在上方观察无新气泡。");
            }
            else if(test.EmptyStem)
            {
                goal=WorkshopLocale.Tr("Fit a new valve core","装入新气门芯");
                hint=WorkshopLocale.Tr("Lift the teal insertion sleeve. Align its brass tip with the empty stem and release.",
                    "拿起青色新气门芯套筒，将黄铜端头对准已放气的气门嘴松手装入。");
            }
            else
            {
                goal=WorkshopLocale.Tr("Locate the slow leak","排查慢漏气位置");
                hint=WorkshopLocale.Tr("Turn the crank (or tap teal spin button) to bring the valve up. Dab tread and valve with leak fluid, VENT to zero, then unscrew the old core.",
                    "摇动曲柄（或点青色旋转键）把气门嘴转到上方，用检漏液点涂胎面与气门嘴；发现冒泡后按 VENT 放气至零，再用拆芯起子逆时针旋出旧芯。");
            }
            shift.SetInstruction(goal,hint,Evidence());
        }
        protected override void OnDisable()
        {
            if(escapingAir) escapingAir.Stop();
            if(leakSound) Destroy(leakSound);
            if(lugMesh) Destroy(lugMesh);
            if(vehicleMaterials!=null)
                for(int i=0;i<vehicleMaterials.Count;i++) if(vehicleMaterials[i]) Destroy(vehicleMaterials[i]);
            base.OnDisable();
            if(legacy) legacy.SetActive(restoreLegacy);
            RestoreLegacyLiftMasts();
        }
    }
}
