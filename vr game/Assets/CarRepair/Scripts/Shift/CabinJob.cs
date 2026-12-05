using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    public sealed class CabinJob : FleetFixture
    {
        enum Place { Fascia, Tray, Rig }
        readonly CabinCircuit circuit = new CabinCircuit();
        readonly Transform[] ribbons = new Transform[4];
        readonly GameObject[] track = new GameObject[3], lamps = new GameObject[3], tabs = new GameObject[2];
        Transform fascia, tray, rig, module, dial, lid, brushTip, brushRest, connector, accControl, supplyControl;
        WorkshopGrab pack, brush;
        FleetTurn dialGrip;
        GameObject accLamp, rigLamp;
        TextMeshPro rigDisplay, dialNumber, ventState;
        AudioSource blower, testBlower;
        AudioClip motorSound;
        Transform impeller;
        Mesh bladeMesh, guardMesh;
        Transform corrosion;
        float impellerSpeed;
        Place place;
        bool acc=true, rigPower, plug=true, open, brushOnTrack;
        bool celebratedClean, celebratedCircuit;
        FleetWashStation wash;
        int tabMask, detent=2, epoch, observedState=-1, drawnLamps=-1;
        float dialMotion, wipe, windTime;
        Vector3 lastTip;
        public override Transform InspectTarget => place==Place.Fascia && fascia ? fascia.parent : module;
        public override ServiceStation? SuggestedStation => place==Place.Tray && !pack.Held ?
            (shift.Station==ServiceStation.Cabin ? ServiceStation.Bench : shift.Station==ServiceStation.Bench ? ServiceStation.Cabin : (ServiceStation?)null) : null;
        public override Transform ObservationTarget => shift && shift.Station==ServiceStation.Cabin && place==Place.Fascia && !circuit.CarDropout && !circuit.Repaired ? dial : null;
        public override Transform HintAnchor
        {
            get
            {
                if (!pack) return null;
                if (pack.Held) return place!=Place.Tray ? tray : shift.Station==ServiceStation.Bench ? rig : fascia;
                if (place==Place.Tray) return module;
                if (circuit.Verified && place==Place.Fascia && acc && plug)
                {
                    if (wash && !wash.Clean) return wash.GunHeld ? wash.ActiveMudTarget : wash.Hook;
                    if (wash && !wash.WiperDone) return wash.WiperTarget;
                    return ribbons[0];
                }
                if (place==Place.Fascia && acc && plug && !circuit.CarDropout && detent==2) return ribbons[0];
                if (place==Place.Rig)
                {
                    if (open)
                    {
                        if (circuit.Repaired) return lid;
                        return brush.Held?track[1].transform:brush.transform;
                    }
                    if (circuit.Repaired) return circuit.BenchPassed ? (rigPower?supplyControl:module) : (rigPower?dial:supplyControl);
                    if (circuit.BenchDropout) return rigPower?supplyControl:lid;
                    return rigPower?dial:supplyControl;
                }
                if (circuit.Repaired && (circuit.VerifiedBenchDetents&2)!=0)
                    return !plug?connector:!acc?accControl:dial;
                if (acc) return circuit.CarDropout || circuit.Repaired?accControl:dial;
                if ((tabMask&1)==0) return tabs[0].transform;
                if ((tabMask&2)==0) return tabs[1].transform;
                return plug?connector:module;
            }
        }
        protected override string ActionText(Transform target)
        {
            if (wash && target==wash.Hook) return WorkshopLocale.Tr("Take wash gun","拿起高压水枪");
            if (wash && target==wash.ActiveMudTarget) return WorkshopLocale.Tr("Spray mud","扣扳机冲泥");
            if (wash && target==wash.WiperTarget) return WorkshopLocale.Tr("Swap wiper","点击换雨刷");
            if (target==ribbons[0]) return circuit.Verified ? "Airflow OK" : "Watch airflow";
            if (target==tray) return "Set in cart";
            if (target==rig) return "Seat switch";
            if (target==fascia) return "Refit switch";
            if (target==module)
            {
                if (place!=Place.Tray) return "Lift switch";
                bool atBench=shift.Station==ServiceStation.Bench;
                if (circuit.BenchPassed) return atBench ? "Go to cabin" : "Lift switch";
                return atBench ? "Lift switch" : "Go to bench";
            }
            if (target==accControl) return acc ? "Turn ACC off" : "Turn ACC on";
            if (target==connector) return plug ? "Unplug" : "Reconnect";
            if (target==tabs[0].transform || target==tabs[1].transform) return "Press clip";
            if (target==supplyControl) return rigPower ? "Power off" : "Power on";
            if (target==lid) return open ? "Close cover" : "Open cover";
            if (target==brush.transform) return "Take brush";
            if (target==track[1].transform) return "Brush contact";
            if (!circuit.Repaired) return "Try speed 2";
            int mask=place==Place.Rig ? circuit.VerifiedBenchDetents : circuit.VerifiedCarDetents;
            int nextSpeed=(mask&1)==0 ? 1 : (mask&2)==0 ? 2 : 3;
            if (place==Place.Fascia && acc && plug && !circuit.Verified)
                return WorkshopLocale.Tr($"{nextSpeed}: Wait, watch ribbon",
                    $"{(nextSpeed==1 ? "一" : nextSpeed==2 ? "二" : "三")}档：等飘带动");
            return $"Test speed {nextSpeed}";
        }

        public override bool HintRotate => dial && HintAnchor==dial;
        public override Vector3 HintTravel => open && brush && brush.Held && !circuit.Repaired ? module.forward*.048f : Vector3.zero;
        public override bool CanTravel => pack && !pack.Held && !brush.Held && !dialGrip.Held && (!wash || !wash.GunHeld);

        public override void Begin(WorkshopShift owner,bool guided)
        {
            shift=owner;
            var body=Own(shift.Bay,"Marlin hatchback",Vector3.up*.10f);
            Instantiate(FleetVehicleLibrary.Load().hatchback,body,false);
            var washRoot=Node(transform,"Hatchback shared service",Vector3.zero);
            wash=washRoot.gameObject.AddComponent<FleetWashStation>();
            wash.Build(shift,ServiceStation.Cabin,shift.Bay.position+V(1.18f,.96f,-.48f),Quaternion.Euler(0,-75f,0),
                body,new[]{ V(.79f,.64f,.36f), V(.79f,.80f,.52f), V(.78f,.68f,-.26f), V(.78f,.86f,-.40f), V(.76f,.58f,.05f) },
                Vector3.right,Refresh);
            wash.AddQuickWiper(body,V(.74f,1.24f,.44f),Quaternion.Euler(0,0,12f));
            var panel=Node(body,"Passenger service fascia",V(.76f,1.03f,.075f));
            panel.localRotation=Quaternion.Euler(0,-90,0);
            Box(panel,"Fascia surround",V(0,0,.025f),V(.40f,.26f,.10f),Iron);
            Box(panel,"Module cavity",V(0,-.025f,-.029f),V(.219f,.126f,.014f),Recess);
            fascia=Node(panel,"Car socket",V(0,-.032f,-.083f));
            BuildVent(panel);
            accControl=Key(panel,"Accessory power",V(-.152f,-.023f,-.075f),V(.047f,.067f,.032f),Amber,ToggleAccessory).transform;
            Text(panel,"ACC",V(-.152f,.031f,-.083f),.015f);
            accLamp=Box(panel,"Accessory pilot",V(-.152f,-.078f,-.070f),V(.023f,.011f,.013f),Green);
            for (int i=0;i<2;i++)
            {
                int index=i; float x=i==0?-.114f:.114f;
                tabs[i]=Key(panel,"Panel release "+(i+1),V(x,-.024f,-.082f),V(.031f,.047f,.032f),Amber,()=>PressTab(index));
            }
            connector=Node(panel,"Harness plug",V(.153f,-.041f,-.066f));
            Key(connector,"Connector latch",Vector3.zero,V(.053f,.042f,.057f),Teal,TogglePlug);
            Rod(panel,"Wiring loom",V(.172f,-.045f,-.041f),V(.182f,-.110f,.012f),.012f,.012f,Recess);

            var carrier=Own(shift.Cart,"Switch transit tray",V(-.19f,.866f,.50f));
            Box(carrier,"Rubber tray",Vector3.zero,V(.32f,.023f,.235f),Recess);
            for (int s=-1;s<=1;s+=2) Box(carrier,"Tray lip",V(s*.153f,.025f,0),V(.016f,.052f,.23f),Teal);
            tray=Node(carrier,"Transit position",V(0,.057f,0));
            Text(carrier,"SWITCH",V(0,.027f,-.122f),.021f);

            var station=Own(shift.Bench,"Blower test station",V(.01f,0,-.14f));
            Box(station,"Test base",V(0,.021f,0),V(.65f,.042f,.31f),Iron);
            Box(station,"Known load housing",V(0,.13f,.111f),V(.61f,.24f,.075f),Teal);
            Text(station,"BLOWER LOAD   /   12 V",V(-.121f,.213f,.066f),.021f);
            rigDisplay=Text(station,WorkshopLocale.Tr("LOAD OFF","负载已断开"),V(-.121f,.148f,.064f),.024f);
            WorkshopLocale.Apply(rigDisplay);
            for (int i=0;i<3;i++) lamps[i]=Box(station,"Output "+(i+1),V(-.195f+i*.074f,.093f,.065f),V(.049f,.014f,.019f),Recess);
            BuildLoadFan(station);
            rig=Node(station,"Keyed rig socket",V(0,.095f,-.081f));
            Box(station,"Female shoe",V(0,.057f,-.073f),V(.208f,.030f,.11f),Recess);
            for (int i=0;i<3;i++) Box(station,"Copper pin",V(-.052f+i*.050f,.076f,-.02f),V(.011f,.019f,.042f),Amber);
            supplyControl=Key(station,"Test supply",V(-.231f,.069f,-.067f),V(.082f,.050f,.082f),Amber,ToggleRig).transform;
            rigLamp=Box(station,"Bench power pilot",V(-.232f,.091f,.015f),V(.023f,.014f,.024f),Recess);
            Text(station,"SUPPLY",V(-.231f,.027f,-.156f),.014f);
            brushRest=Node(station,"Cleaning pencil rest",V(.235f,.072f,-.041f));
            var pencil=Own(brushRest,"Fibreglass cleaning pencil",Vector3.zero);
            var gripCollider=pencil.gameObject.AddComponent<BoxCollider>();
            gripCollider.size=V(.030f,.030f,.122f);
            WorkshopToolModels.BuildCleaningPencilVisuals(pencil);
            brushTip=Node(pencil,"Pencil working tip",V(0,0,.091f));
            brush=Pickable(pencil,gripCollider,g=>g.Dock(brushRest,Vector3.zero,Quaternion.identity));
            BuildModule();
            WorkshopLocale.Changed+=RefreshReadoutLanguage;
            Refresh();
        }

        void BuildModule()
        {
            module=Own(fascia,"Original blower switch",Vector3.zero);
            var housing=Box(module,"Switch grip",Vector3.zero,V(.171f,.092f,.103f),Iron);
            Box(module,"Keying rail",V(-.055f,-.050f,.01f),V(.023f,.013f,.092f),Amber);
            for (int i=0;i<3;i++)
            {
                float x=-.052f+i*.052f;
                track[i]=Box(module,"Contact track "+(i+1),V(x,.052f,0),V(.026f,.009f,.077f),i==1?Recess:Amber);
            }
            corrosion=Node(module,"Oxidised centre contact",track[1].transform.localPosition+Vector3.up*.005f);
            for (int i=0;i<4;i++)
            {
                var pit=Box(corrosion,"Oxide patch",V((i%2-.5f)*.008f,0,(i-1.5f)*.015f),
                    V(.015f,.0025f,.022f),new Color32(87,117,96,255));
                pit.transform.localRotation=Quaternion.Euler(0,11*i-15,0);
                pit.GetComponent<Collider>().enabled=false;
            }
            lid=Node(module,"Contact cover hinge",V(0,.060f,.048f));
            Key(lid,"Inspection cover",V(0,.005f,-.049f),V(.176f,.017f,.102f),Alloy,ToggleLid);
            var selector=Node(module,"Selector bearing",V(0,-.002f,-.061f));
            dial=Node(selector,"Selector detent",Vector3.zero);
            var knob=Disc(dial,"Rotary blower selector",Vector3.zero,.070f,.036f,Recess);
            dialGrip=new FleetTurn(knob,selector);
            Box(dial,"Ivory index",V(0,.019f,-.022f),V(.006f,.024f,.006f),Alloy);
            dialNumber=Text(module,"1",V(.055f,.010f,-.058f),.022f);
            Text(module,"FAN",V(-.059f,.013f,-.058f),.012f);
            pack=Pickable(module,housing.GetComponent<Collider>(),ReleasePack);
            pack.CanGrab=()=>place==Place.Tray || (place==Place.Fascia ? !acc && !plug && tabMask==3 : !rigPower && !open);
        }

        void BuildVent(Transform panel)
        {
            Box(panel,"Vent recess",V(0,.085f,-.051f),V(.19f,.063f,.028f),Recess);
            for (int i=0;i<4;i++) Box(panel,"Vent louvre",V(0,.064f+i*.014f,-.070f),V(.18f,.004f,.016f),Alloy);
            ventState=Text(panel,"FAN 2",V(-.026f,.136f,-.078f),.022f);
            WorkshopLocale.Apply(ventState);
            var pin=Node(panel,"Airflow ribbon pin",V(.072f,.109f,-.081f));
            for (int i=0;i<ribbons.Length;i++)
            {
                ribbons[i]=Node(pin,"Airflow ribbon joint",i==0?Vector3.zero:Vector3.down*.026f);
                var strip=Box(ribbons[i],"Strip",V(0,-.013f,0),V(.017f,.027f,.0028f),Amber);
                strip.GetComponent<Collider>().enabled=false;
                pin=ribbons[i];
            }
            const int rate=22050;
            float noise=0; var random=new System.Random(109); var data=new float[rate];
            for(int i=0;i<rate;i++) { noise=noise*.89f+((float)random.NextDouble()-.5f)*.18f; data[i]=noise+.027f*Mathf.Sin(2*Mathf.PI*76*i/rate); }
            motorSound=AudioClip.Create("Cabin blower under load",rate,1,rate,false);
            motorSound.SetData(data,0);
            blower=MotorAudio(panel);
        }
        AudioSource MotorAudio(Transform at)
        {
            var source=at.gameObject.AddComponent<AudioSource>();
            source.clip=motorSound; source.loop=true; source.playOnAwake=false; source.spatialBlend=1;
            source.minDistance=.42f; source.maxDistance=3f; source.volume=0; source.dopplerLevel=0; source.Play();
            return source;
        }

        void BuildLoadFan(Transform station)
        {
            var shroud=Node(station,"Known-good blower",V(.195f,.173f,.064f));
            shroud.localRotation=Quaternion.Euler(12,0,0);
            var housing=Disc(shroud,"Enamel fan shroud",Vector3.zero,.196f,.065f,Iron);
            housing.GetComponent<Collider>().enabled=false;
            var inlet=Disc(shroud,"Recessed motor housing",V(0,0,-.035f),.177f,.008f,Recess);
            inlet.GetComponent<Collider>().enabled=false;
            impeller=Node(shroud,"Bench blower impeller",V(0,0,-.052f));
            bladeMesh=BuildBlades();
            impeller.gameObject.AddComponent<MeshFilter>().sharedMesh=bladeMesh;
            impeller.gameObject.AddComponent<MeshRenderer>().sharedMaterials=new[]{WorkshopProps.Finish(Alloy),WorkshopProps.Finish(Amber)};
            var hub=Disc(impeller,"Motor hub",V(0,0,-.005f),.040f,.024f,Teal);
            hub.GetComponent<Collider>().enabled=false;
            var guard=Node(shroud,"Fixed intake guard",V(0,0,-.076f));
            guardMesh=BuildGuard();
            guard.gameObject.AddComponent<MeshFilter>().sharedMesh=guardMesh;
            guard.gameObject.AddComponent<MeshRenderer>().sharedMaterial=WorkshopProps.Finish(Iron);
            for(int i=0;i<3;i++)
            {
                var arm=Box(guard,"Guard brace",Vector3.zero,V(.184f,.0028f,.004f),Iron);
                arm.transform.localRotation=Quaternion.Euler(0,0,15+60*i);
                arm.GetComponent<Collider>().enabled=false;
            }
            // The tool can only contact the stationary guard. Moving blades have no interactors or colliders.
            var cover=guard.gameObject.AddComponent<BoxCollider>();
            cover.size=V(.18f,.18f,.006f);
            testBlower=MotorAudio(shroud);
        }

        static Mesh BuildBlades()
        {
            const int count=5, sections=6;
            var vertices=new List<Vector3>();
            var metal=new List<int>(); var paint=new List<int>();
            for(int b=0;b<count;b++)
            {
                int start=vertices.Count;
                for(int i=0;i<=sections;i++)
                {
                    float span=i/(float)sections;
                    float r=Mathf.Lerp(.012f,.082f,span);
                    float edge=b*360f/count-13f+32f*span*span;
                    float chord=Mathf.Lerp(41f,24f,span);
                    vertices.Add(Polar(r,edge,Mathf.Lerp(.006f,-.006f,span)));
                    vertices.Add(Polar(r,edge+chord,Mathf.Lerp(.010f,.002f,span)));
                    if(i==0) continue;
                    int a=start+2*(i-1);
                    var triangles=b==0 && i==sections?paint:metal;
                    triangles.AddRange(new[]{a,a+1,a+2,a+2,a+1,a+3});
                }
            }
            var mesh=new Mesh { name="Five swept blower blades" };
            mesh.SetVertices(vertices); mesh.subMeshCount=2;
            mesh.SetTriangles(metal,0); mesh.SetTriangles(paint,1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
        static Vector3 Polar(float radius,float degrees,float z)
        {
            float a=degrees*Mathf.Deg2Rad;
            return V(radius*Mathf.Cos(a),radius*Mathf.Sin(a),z);
        }
        static Mesh BuildGuard()
        {
            const int segments=48;
            var vertices=new List<Vector3>(); var indices=new List<int>();
            foreach(float r in new[]{.032f,.059f,.089f})
            {
                int start=vertices.Count;
                for(int i=0;i<=segments;i++)
                {
                    float a=i*360f/segments;
                    vertices.Add(Polar(r-.0015f,a,0)); vertices.Add(Polar(r+.0015f,a,0));
                    if(i==0) continue;
                    int j=start+(i-1)*2;
                    indices.AddRange(new[]{j,j+2,j+1,j+1,j+2,j+3});
                }
            }
            var mesh=new Mesh { name="Fixed blower intake wires" };
            mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        void ToggleAccessory()
        {
            if (place!=Place.Fascia || !plug) { Fail("harness","Connect the switch before applying accessory power."); return; }
            acc=!acc;
            if (acc) tabMask=0;
            if (!acc) circuit.Interrupt();
            Click(fascia); Refresh();
        }
        void PressTab(int index)
        {
            if (acc || place!=Place.Fascia) { Fail("release","Switch ACC off before releasing the two amber tabs."); return; }
            tabMask|=1<<index; Click(tabs[index].transform); Refresh();
        }
        void TogglePlug()
        {
            if (acc || place!=Place.Fascia || (plug && tabMask!=3))
            { Fail("plug","Isolate accessory power and depress both side tabs."); return; }
            plug=!plug;
            if (plug) tabMask=0;
            else circuit.DisconnectCar();
            Click(connector); Refresh();
        }
        void ToggleRig()
        {
            if (place!=Place.Rig || open)
            { Fail("load","Seat the keyed switch and close its inspection cover."); return; }
            rigPower=!rigPower; circuit.Interrupt(); Click(rig); Refresh();
        }
        void ToggleLid()
        {
            if (place!=Place.Rig || rigPower || pack.Held)
            { Fail("cover","Secure the switch in the rig and turn off its supply before opening."); return; }
            open=!open; Click(lid); Refresh();
        }

        void ReleasePack(WorkshopGrab part)
        {
            if (place!=Place.Fascia && shift.Station==ServiceStation.Cabin && Distance(module,tray)>=.20f)
                shift.RecordInstallAttempt();
            Place next=Place.Tray;
            if (Distance(module,tray)<.20f) next=Place.Tray;
            else if (shift.Station==ServiceStation.Bench && Distance(module,rig)<.16f)
            {
                if (Vector3.Dot(module.forward,rig.forward)>.55f && Vector3.Dot(module.up,rig.up)>.55f) next=Place.Rig;
                else Fail("key","Align the selector toward you and the cover upward.");
            }
            else if (shift.Station==ServiceStation.Cabin && Distance(module,fascia)<.16f && !open)
                next=Place.Fascia;
            else Fail("carry","Put the switch in the cart tray, fascia or keyed test shoe.");
            if (place==Place.Fascia && next!=Place.Fascia) circuit.DisconnectCar();
            if (next!=place) { rigPower=false; circuit.Interrupt(); }
            place=next;
            part.Dock(place==Place.Tray?tray:place==Place.Rig?rig:fascia,Vector3.zero,Quaternion.identity);
            Refresh();
        }
        void Update()
        {
            if (!pack) return;
            if (shift.Paused) { blower.volume=testBlower.volume=0; return; }
            if (shift.PanelOpen) { TickCircuit(Time.deltaTime); return; }
            if (dialGrip.Held && !pack.Held)
            {
                if (epoch!=shift.Player.TrackingEpoch) dialMotion=0;
                TurnSelector(dialGrip.Read(shift.Player));
            }
            else { dialGrip.Read(shift.Player); dialMotion=0; }
            epoch=shift.Player.TrackingEpoch;
            TickCircuit(Time.deltaTime);
            ReadBrush();
        }
        void TurnSelector(float degrees)
        {
            dialMotion+=degrees;
            if (Mathf.Abs(dialMotion)<23) return;
            detent=Mathf.Clamp(detent+(dialMotion>0?-1:1),1,3);
            dialMotion=0; Click(dial); Refresh();
        }
        void TickCircuit(float dt)
        {
            bool bench=place==Place.Rig;
            bool connected=!pack.Held && (bench ? rigPower && !open : place==Place.Fascia && acc && plug);
            bool observing = bench ? shift.Station==ServiceStation.Bench : shift.Station==ServiceStation.Cabin;
            circuit.Sample(detent,connected,bench,dt,observing && !shift.PanelOpen);
            bool airflow=connected && !bench && circuit.Output;
            float targetSpeed=bench && connected && circuit.Output ? (detent==1?150f:detent==2?295f:465f) : 0;
            float priorSpeed=impellerSpeed;
            float acceleration=targetSpeed>priorSpeed?1050f:740f;
            impellerSpeed=Mathf.MoveTowards(priorSpeed,targetSpeed,acceleration*dt);
            // Integrate the portion of the frame spent accelerating, including the final coast to rest.
            float rampTime=Mathf.Min(dt,Mathf.Abs(targetSpeed-priorSpeed)/acceleration);
            float angle=(priorSpeed+impellerSpeed)*.5f*rampTime + impellerSpeed*(dt-rampTime);
            impeller.Rotate(0,0,-angle,Space.Self);
            float fanSpeed=impellerSpeed/465f;
            testBlower.volume=fanSpeed*.65f; testBlower.pitch=.57f+fanSpeed*.73f;
            windTime+=dt;
            for (int i=0;i<ribbons.Length;i++)
            {
                float bend=airflow ? (i==0?24+detent*12:4)+Mathf.Sin(windTime*(7+detent*3)-i*.65f)*(2+detent) : 0;
                ribbons[i].localRotation=Quaternion.Slerp(ribbons[i].localRotation,Quaternion.Euler(bend,0,0),dt*12);
            }
            blower.volume=Mathf.MoveTowards(blower.volume,airflow?.27f+detent*.16f:0,dt*4);
            blower.pitch=.65f+detent*.22f;
            if (StateBits()!=observedState) Refresh();
            int output=bench && rigPower ? detent*(circuit.Output?1:-1) : 0;
            if (output!=drawnLamps)
            {
                drawnLamps=output;
                RefreshRigReadout(output);
                for (int i=0;i<3;i++) Tint(lamps[i],output==i+1?Green:Recess);
            }
        }
        void ReadBrush()
        {
            if (!brush.Held || !shift.Player.HandOperational(brush.interactorsSelecting[0].transform))
            { brushOnTrack=false; return; }
            ApplyBrushTip(brushTip.position);
        }
        void ApplyBrushTip(Vector3 world)
        {
            if(place!=Place.Rig || rigPower || !open) { brushOnTrack=false; return; }
            var tip=module.InverseTransformPoint(world);
            var p=track[1].transform.localPosition;
            bool touching=Mathf.Abs(tip.x-p.x)<.028f && Mathf.Abs(tip.y-p.y)<.027f && Mathf.Abs(tip.z)<.064f;
            if (touching && brushOnTrack)
            {
                float stroke=(tip-lastTip).magnitude;
                if (stroke<.035f)
                {
                    wipe+=stroke*(shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 1.8f : 1f);
                    corrosion.localScale=new Vector3(1,1,Mathf.Clamp01(1-wipe/.085f));
                }
                if (wipe>=.085f && circuit.Clean(2,rigPower,open))
                {
                    Click(brushTip);
                    if (!celebratedClean) { celebratedClean=true; WorkshopAtmosphere.CelebrateStep(track[1].transform.position); }
                    Refresh();
                }
            }
            brushOnTrack=touching; lastTip=tip;
        }

        string Evidence()
        {
            string before=circuit.CarDropout?"Speed 2 cut out in the car. ":"";
            if (circuit.BenchDropout) before+="Known load reproduced dropout. ";
            if (circuit.Repaired) before+="Centre contact cleaned. ";
            if (circuit.BenchPassed) before+="Three bench loads stable. ";
            else if ((circuit.VerifiedBenchDetents&2)!=0) before+="Repaired second load stable. ";
            if (circuit.VerifiedCarDetents!=0) before+="Car outputs "+Mask(circuit.VerifiedCarDetents)+".";
            return before.Length==0?"Pre-repair observation pending.":before.TrimEnd();
        }
        int StateBits() => (circuit.CarDropout?1:0) | (circuit.BenchDropout?2:0) | (circuit.Repaired?4:0)
            | (circuit.VerifiedBenchDetents<<3) | (circuit.VerifiedCarDetents<<6);
        static string Mask(int bits) => ((bits&1)!=0?"1":"–")+" / "+((bits&2)!=0?"2":"–")+" / "+((bits&4)!=0?"3":"–");
        void Refresh()
        {
            observedState=StateBits();
            drawnLamps=int.MinValue;
            Tint(accLamp,acc?Green:Recess); Tint(rigLamp,rigPower?Green:Recess);
            for (int i=0;i<2;i++) Tint(tabs[i],(tabMask&(1<<i))!=0?Teal:Amber);
            connector.localPosition=V(.153f,-.041f,plug?-.066f:-.110f);
            lid.localRotation=Quaternion.Euler(open?86:0,0,0);
            dial.localRotation=Quaternion.Euler(0,0,45-(detent-1)*45);
            dialNumber.text=detent.ToString();
            RefreshVentReadout();
            ventState.color=circuit.Verified ? Green : Alloy;
            corrosion.gameObject.SetActive(open && !circuit.Repaired);
            Tint(track[1],circuit.Repaired?Amber:Recess);
            bool sharedDone=wash==null || wash.AllDone;
            bool blowerDone=circuit.Verified && place==Place.Fascia && plug && acc;
            if (blowerDone && !celebratedCircuit) { celebratedCircuit=true; WorkshopAtmosphere.CelebrateStep(ribbons[0].position); }
            bool verified=blowerDone && sharedDone;
            shift.SetVerified(verified);
            string goal,hint;
            if (verified)
            {
                goal=WorkshopLocale.Tr("Hatchback service complete","两厢车检修全部完成");
                hint=WorkshopLocale.Tr("Exterior washed, wiper swapped, and speeds 1, 2 and 3 verified. Return to the desk to hand over.",
                    "车身已冲洗、雨刷已更换，空调 1/2/3 档出风正常。点击交车回前台结账。");
            }
            else if (blowerDone && !sharedDone)
            {
                goal=WorkshopLocale.Tr(
                    !wash.Clean ? "Rinse the exterior mud" : "Replace the worn front wiper",
                    !wash.Clean ? "用高压水枪冲洗车身泥斑" : "更换前挡老化雨刷");
                hint=WorkshopLocale.Tr(
                    !wash.Clean ? "Grab the wash gun on your left and spray off the mud patches along the side." : "Point or reach at the worn amber wiper blade at the windscreen base to snap in a fresh blade.",
                    !wash.Clean ? "拿起左侧挂架的高压水枪，扣扳机冲净车身侧面的泥斑。" : "瞄准或伸手点击前挡下沿的旧雨刷，即可换上新雨刷。");
            }
            else if (place==Place.Tray)
            {
                goal=circuit.Repaired
                    ? WorkshopLocale.Tr("Return the switch to the hatchback","把开关装回两厢车")
                    : WorkshopLocale.Tr("Take the switch to the test bench","把开关带到工作台测试");
                hint=WorkshopLocale.Tr("Move using Stations. Lift the original module from the cart and seat it in the keyed opening.",
                    "用工位键切换位置。从工具车拿起原开关模块并装入定位槽。");
            }
            else if (place==Place.Rig)
            {
                goal=circuit.Repaired
                    ? (circuit.BenchPassed
                        ? WorkshopLocale.Tr("Return the switch to the vehicle","将开关带回车辆装车")
                        : WorkshopLocale.Tr("Retest the switch on the known load","在台架复测 1/2/3 档"))
                    : WorkshopLocale.Tr("Find the failing circuit","排查二档断风触点");
                hint=circuit.Repaired
                    ? WorkshopLocale.Tr("Close the lid, power the rig and pause at each detent. Turn supply off before returning the module to the tray.",
                        "合上盖板并打开台架电源，逐档停顿测试 1/2/3 档。测完后先断电，再放回工具车托盘。")
                    : WorkshopLocale.Tr("Power the rig and hold speed 2. Isolate the supply, lift the cover, then rub the dark centre track with the pencil tip.",
                        "打开台架电源停在 2 档复现断风；然后切断电源、掀开盖板，用清洁笔擦净发黑的中间铜触点。");
            }
            else if (circuit.Repaired && (circuit.VerifiedBenchDetents&2)==0)
            {
                goal=WorkshopLocale.Tr("Prove speed 2 on the known load","在工作台验证二档恢复");
                hint=WorkshopLocale.Tr("Isolate and transfer the switch to the rig. Power up and hold speed 2.",
                    "先断电并将开关放上工作台测试座，通电后停在 2 档确认负载稳定。");
            }
            else if (circuit.Repaired)
            {
                goal=WorkshopLocale.Tr("Check all three speeds in the car","在车内逐档测试 1/2/3 档");
                hint=WorkshopLocale.Tr("Latch the harness, turn ACC on and twist the selector. Pause at each detent and watch the vent ribbon.",
                    "插回线束插头、打开 ACC 电源，依次拧动旋钮在 1/2/3 档停顿观察出风飘带。");
            }
            else
            {
                goal=acc
                    ? WorkshopLocale.Tr("Investigate blower dropout (plus exterior wash & wiper)","排查鼓风机二档断风（兼做冲泥与雨刷）")
                    : WorkshopLocale.Tr("Remove the isolated switch","拆下已断电的鼓风机开关");
                hint=acc
                    ? WorkshopLocale.Tr("Twist the FAN knob through 1, 2 and 3, then press ACC off. You can also rinse the mud patches and swap the worn wiper.",
                        "抓握旋钮测试 1/2/3 档观察二档断风，然后按 ACC 断电。也可顺手拿左侧水枪冲泥、点击换雨刷。")
                    : WorkshopLocale.Tr("Press both amber tabs and the green plug latch. Grip the switch housing and put it in the cart tray.",
                        "按下两侧琥珀色卡扣和绿色插头锁扣，抓起开关放入工具车托盘。");
            }
            string ev=Evidence();
            if(wash!=null)
                ev+=(wash.Clean ? WorkshopLocale.Tr(" Mud rinsed."," 车身泥斑已冲净。") : "")+
                    (wash.WiperDone ? WorkshopLocale.Tr(" Wiper replaced."," 雨刷已更换。") : "");
            shift.SetInstruction(goal,hint,ev);
        }
        void RefreshReadoutLanguage()
        {
            RefreshVentReadout();
            RefreshRigReadout(place==Place.Rig && rigPower ? detent*(circuit.Output?1:-1) : 0);
        }

        void RefreshVentReadout()
        {
            SetLocalizedText(ventState,circuit.Verified ? WorkshopLocale.Tr("AIRFLOW OK","出风正常") :
                !acc || !plug ? WorkshopLocale.Tr("FAN OFF","风扇已关") :
                circuit.CarDropout && !circuit.Repaired && detent==2 ? WorkshopLocale.Tr("FAN 2  /  CUTOUT","二档  /  断风") :
                WorkshopLocale.Tr("FAN "+detent,"风扇 "+detent+" 档"));
        }

        void RefreshRigReadout(int output)
        {
            SetLocalizedText(rigDisplay,output==0 ? WorkshopLocale.Tr("ISOLATED","电源已隔离") :
                WorkshopLocale.Tr("DETENT "+detent+"    "+(output>0?"LOAD ON":"OPEN"),
                    detent+" 档    "+(output>0?"负载运行":"断路")));
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed-=RefreshReadoutLanguage;
            if (blower) blower.Stop();
            if (testBlower) testBlower.Stop();
            if (motorSound) Destroy(motorSound);
            if (bladeMesh) Destroy(bladeMesh);
            if (guardMesh) Destroy(guardMesh);
            base.OnDisable();
        }
    }
}
