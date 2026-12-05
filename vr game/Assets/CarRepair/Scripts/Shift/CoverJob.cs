using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopProps;
using static CarRepair.MechanicalHardware;

namespace CarRepair
{
    public sealed class CoverJob : BracketJob
    {
        enum Place { Engine, Lamp, Parts, Cart }
        sealed class CoverPiece
        {
            public WorkshopGrab grab;
            public bool spare;
            public Place place;
            public Transform parkedHeads;
        }

        CoverRepair seal;
        CoverPiece oldCover, spare, installed;
        WorkshopGrab rag, gasket;
        Transform sealSeat, lamp, stock, carrier, gasketRest, clothRest, oil, ignition;
        Transform[] corners, rubberEdges;
        readonly Transform[] gasketPads = new Transform[4];
        Transform gasketTab, seamCheck;
        readonly bool[] pressed = new bool[4];
        readonly List<SocketFastener> coverBolts = new List<SocketFastener>();
        bool on, coverFocus = true, inspectOldAtBench, crackSeen, freshSeen, gasketOn, rubbing, sampledIdle, ready;
        bool removingSpare, coverBoltsWorked;
        bool idleSeamInspected;
        int hintSide;
        Vector3 ragStart;
        int wipeEpoch;
        TextMeshPro ignitionText;
        AudioSource idleSound;
        AudioClip idleLoop;
        protected override bool Combined => true;
        public override bool CanTravel => base.CanTravel && ready && !oldCover.grab.Held && !spare.grab.Held &&
            !rag.Held && !gasket.Held;
        public override Transform HoodTarget => hoodOpen && coverFocus && sealSeat ?
            (seal.Wiped && seal.IdleSeconds == 0 ? hoodLatch : sealSeat) : base.HoodTarget;
        public override Transform InspectTarget => ready && coverFocus ?
            (shop.Station == ServiceStation.Bench ? inspectOldAtBench && oldCover.place == Place.Lamp ? lamp : spare.grab.transform :
            shop.Station == ServiceStation.Cabin ? ignition : hoodOpen ? sealSeat : hoodLatch) : base.InspectTarget;
        int FenderSide
        {
            get
            {
                if (!shop || !shop.Player || !shop.Player.Head || shop.Station!=ServiceStation.Hood) return 0;
                float x=shop.Player.Head.position.x-shop.Bay.position.x;
                return Mathf.Abs(x)<.5f ? 0 : x<0 ? -1 : 1;
            }
        }
        Transform NextCoverBolt(out bool across)
        {
            across=false;
            if (!ready || !coverFocus || !hoodOpen || shop.Station!=ServiceStation.Hood ||
                installed==null || installed.grab.Held || seal.Verified || coverBolts.Count!=4) return null;
            if (!installed.spare && !freshSeen && !coverBoltsWorked) return null;
            bool remove=!installed.spare || removingSpare;
            int level=remove ? 0 : 2;
            foreach (var bolt in seal.Bolts)
                level=remove ? Mathf.Max(level,bolt.Steps) : Mathf.Min(level,bolt.Steps);
            if (level==(remove ? 0 : 2)) return null;
            int side=FenderSide;
            Transform far=null;
            for (int i=0;i<coverBolts.Count;i++)
            {
                if (seal.Bolts[i].Steps!=level) continue;
                var socket=coverBolts[i].Socket;
                if (side*(socket.position.x-shop.Bay.position.x)>=0f) return socket;
                far=socket;
            }
            across=far!=null;
            return far;
        }
        public override bool SuggestOtherFender
        {
            get { NextCoverBolt(out bool across); return across; }
        }
        public override Transform HintAnchor
        {
            get
            {
                if (!ready || !coverFocus || seal.Verified) return base.HintAnchor;
                if (shop.Station == ServiceStation.Cabin) return ignition;
                if (shop.Station == ServiceStation.Bench)
                {
                    if (!gasketOn) return gasketTab;
                    for (int i=0;i<pressed.Length;i++) if (!pressed[i]) return gasketPads[i];
                    return carrier;
                }
                if (!hoodOpen) return hoodLatch;
                var nextBolt=NextCoverBolt(out bool across);
                if (nextBolt) return across ? (shop.Player.RatchetHeld ? shop.Player.RatchetSlot : shop.TravelKey) : nextBolt;
                if (seal.IdleSeconds >= 5 && !freshSeen) return seamCheck;
                if (installed == null) return sealSeat;
                if (!installed.spare && !seal.Wiped && !freshSeen) return rag.transform;
                if (installed.spare && removingSpare) return installed.grab.transform;
                if (!installed.spare && (freshSeen || coverBoltsWorked))
                {
                    return oldCover.grab.transform;
                }
                if (seal.IdleSeconds >= 5) return seamCheck;
                return seal.Wiped ? hoodLatch : rag.transform;
            }
        }
        public override Vector3 HintTravel => ready && coverFocus && HintAnchor == rag.transform ?
            sealSeat.forward*.085f : base.HintTravel;

        public override void Begin(WorkshopShift shift,bool firstRepair)
        {
            seal = new CoverRepair();
            base.Begin(shift,false);
            BuildCoverStation();
            oldCover = MakeCover(badModel,false);
            spare = MakeCover(goodModel,true);
            DockCover(oldCover,Place.Engine);
            DockCover(spare,Place.Parts);
            BuildGasket();
            BuildCloth();
            BuildBolts();
            BuildIgnition();
            ready = true;
            SetHood(hoodOpen);
            SetGoal();
        }

        void BuildCoverStation()
        {
            sealSeat = Anchor(engine,"Cylinder head sealing face",Vector3.zero);
            sealSeat.position = coverMount.position;
            sealSeat.rotation = engine.rotation;

            // The CAD part has its own FBX basis. Derive bolt spacing from its four real mount points.
            corners = new Transform[4];
            for (int i=0;i<4;i++)
            {
                var mount = Find(coverMount,"Mount_Bolt_0"+(i+1));
                corners[i] = Anchor(sealSeat,"Cover seat "+(i+1),Vector3.zero);
                corners[i].position = mount ? mount.position : sealSeat.TransformPoint(
                    new Vector3((i % 2 == 0 ? -1 : 1)*.194f,.095f,(i < 2 ? -1 : 1)*.254f));
                var originalHead = mount ? Find(mount,"Bolt_0"+(i+1)) : null;
                if (originalHead) HideOriginal(originalHead.gameObject);
            }
            lamp = Anchor(bench,"Crack inspection tray",new Vector3(-.74f,.034f,-.04f));
            stock = Anchor(bench,"Replacement cover rack",new Vector3(.79f,.034f,.02f));
            carrier = Anchor(tray,"Cover carrier",new Vector3(0,.85f,-.08f));
            Box(lamp,"Old parts mat",new Vector3(0,-.018f,0),new Vector3(.50f,.030f,.62f),Rubber);
            Box(stock,"Fresh parts mat",new Vector3(0,-.017f,0),new Vector3(.49f,.028f,.60f),Enamel);
            Label(lamp,"OLD PARTS",new Vector3(0,-.01f,-.317f),.017f);
            Label(stock,"NEW COVER",new Vector3(0,-.01f,-.31f),.017f);
            Box(lamp,"Lamp stem",new Vector3(-.18f,.19f,.18f),new Vector3(.017f,.38f,.017f),Iron);
            var hood = Box(lamp,"Inspection lamp",new Vector3(-.16f,.39f,.11f),new Vector3(.19f,.037f,.14f),Orange);
            var lampLight = hood.AddComponent<Light>();
            lampLight.type = LightType.Point; lampLight.color = new Color(1,.92f,.75f); lampLight.intensity = .9f; lampLight.range=.85f;
            Box(carrier,"Cover tray",new Vector3(0,-.017f,0),new Vector3(.49f,.028f,.58f),Iron);
            oil = Anchor(sealSeat,"Oil on valve cover seam",Vector3.zero);
            var first = Corner(0);
            float edge = Mathf.Sign(first.x)*.228f;
            for (int i=0;i<5;i++)
                Box(oil,"Oil bead",new Vector3(edge,.020f,(i-2)*.035f),
                    new Vector3(.034f+i*.002f,.009f,.048f),new Color32(113,66,24,255));
            hoodHardware.Add(oil.gameObject);

            Pad(tray,"FILTER",new Vector3(-.16f,.84f,-.493f),new Vector3(.125f,.035f,.078f),Enamel,
                () => Focus(false));
            Pad(tray,"OIL SEAM",new Vector3(.035f,.84f,-.493f),new Vector3(.15f,.035f,.078f),Enamel,
                () => Focus(true));
        }

        void Focus(bool oilWork)
        {
            if (!Live) return;
            coverFocus = oilWork;
            SetGoal();
            if (shop.Station == ServiceStation.Hood && CanTravel) shop.GoTo(ServiceStation.Hood);
        }

        Vector3 Corner(int i)
        {
            if (corners != null && corners[i]) return new Vector3(corners[i].localPosition.x,0,corners[i].localPosition.z);
            return new Vector3((i % 2 == 0 ? -1 : 1)*.194f,0,(i < 2 ? -1 : 1)*.254f);
        }

        CoverPiece MakeCover(Transform model,bool replacement)
        {
            var root = Anchor(transform,replacement ? "Replacement valve cover" : "Cracked valve cover",Vector3.zero);
            // Both source covers share a mount pivot; the healthy cover may already be displayed on a tray.
            root.SetPositionAndRotation(model.position,engine.rotation);
            var visual = Anchor(root,"Casting",Vector3.zero);
            visual.rotation = model.rotation;
            CopyVisuals(model,visual);
            visual.rotation = coverMount.rotation;
            var body = root.gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0,.062f,0);
            body.size = new Vector3(.48f,.13f,.64f);
            var piece = new CoverPiece {spare = replacement};
            piece.grab = Grab(root.gameObject,g=>ReleaseCover(piece));
            piece.grab.CanGrab = () => Live && !on && (!piece.spare || !gasket || !gasket.Held) && (piece.place != Place.Engine ||
                (hoodOpen && Array.TrueForAll(seal.Bolts,b=>b.Steps==0)));
            piece.parkedHeads = Anchor(root,"Four captive bolts",Vector3.zero);
            for (int i=0;i<4;i++)
            {
                var local = Corner(i)+Vector3.up*.12f;
                Cylinder(piece.parkedHeads,"Captive head "+(i+1),local,new Vector3(.031f,.009f,.031f),Steel);
            }
            return piece;
        }

        void DockCover(CoverPiece piece,Place place)
        {
            if (installed == piece && place != Place.Engine) installed=null;
            var rest = place == Place.Engine ? sealSeat : place == Place.Lamp ? lamp : place == Place.Cart ? carrier : stock;
            piece.grab.Dock(rest,Vector3.zero,Quaternion.identity);
            piece.place = place;
            piece.parkedHeads.gameObject.SetActive(place != Place.Engine);
            if (place == Place.Engine)
            {
                installed=piece;
                removingSpare=false;
                coverBoltsWorked=false;
            }
            seal.Replacement = installed != null && installed.spare;
            foreach (var bolt in coverBolts) { bolt.Enabled = installed != null; bolt.Socket.gameObject.SetActive(hoodOpen && installed != null); }
        }

        void ReleaseCover(CoverPiece piece)
        {
            if (!Live) return;
            coverFocus = true;
            inspectOldAtBench = !piece.spare;
            var other = piece.spare ? oldCover : spare;
            if (shop.Station == ServiceStation.Hood && hoodOpen && Near(piece.grab,sealSeat,.22f) && (installed == null || installed == piece))
            {
                if(piece.spare) shop.RecordInstallAttempt();
                if (Fits(piece.grab,sealSeat) && Vector3.Dot(piece.grab.transform.right,sealSeat.right) > .85f)
                {
                    DockCover(piece,Place.Engine); Confirm(sealSeat);
                }
                else
                {
                    RecoverCover(piece);
                    shop.ReportAttempt("cover seating","Hold the casting flat with all four holes above the posts.");
                }
            }
            else if (shop.Station == ServiceStation.Bench && Near(piece.grab,lamp,.29f) && other.place != Place.Lamp)
            {
                DockCover(piece,Place.Lamp);
                if (!piece.spare) { crackSeen=true; Confirm(lamp); }
            }
            else if (Near(piece.grab,carrier,.31f) && other.place != Place.Cart) DockCover(piece,Place.Cart);
            else if (shop.Station == ServiceStation.Bench && Near(piece.grab,stock,.28f) && other.place != Place.Parts)
                DockCover(piece,Place.Parts);
            else RecoverCover(piece);
            RefreshVerification();
            SetGoal();
        }

        void RecoverCover(CoverPiece piece)
        {
            var other = piece.spare ? oldCover : spare;
            if (shop.Station == ServiceStation.Bench)
                DockCover(piece,other.place != Place.Lamp && !piece.spare ? Place.Lamp :
                    other.place != Place.Parts ? Place.Parts : Place.Lamp);
            else if (other.place != Place.Cart) DockCover(piece,Place.Cart);
            else if (piece.place == Place.Engine) DockCover(piece,Place.Engine);
            else DockCover(piece,piece.spare ? Place.Parts : Place.Lamp);
        }

        void BuildBolts()
        {
            for (int i=0;i<4;i++)
            {
                var state = seal.Bolts[i];
                var bolt = new SocketFastener(sealSeat,"Captive cover bolt "+(i+1),corners[i].localPosition,state);
                bolt.AllowsTurn = loosen => {
                    if (!installed.grab.Held && (loosen || state.Steps == 0 || Array.TrueForAll(seal.Bolts,b=>b.Steps>=1))) return true;
                    if (!loosen) shop.ReportAttempt("cover sequence","Start each of the four threads before the final tightening pass.");
                    return false;
                };
                fasteners.Add(bolt); coverBolts.Add(bolt); hoodHardware.Add(bolt.Socket.gameObject);
            }
        }

        void BuildGasket()
        {
            gasketRest = Anchor(stock,"Gasket supply hook",new Vector3(-.23f,.36f,.15f));
            gasketRest.localRotation = Quaternion.Euler(-72f,0,0);
            Box(stock,"Seal rack upright",new Vector3(-.23f,.18f,.18f),new Vector3(.022f,.36f,.022f),Steel);
            var root = Anchor(transform,"Fresh valve cover gasket",Vector3.zero);
            var grip = root.gameObject.AddComponent<BoxCollider>();
            // Only the small pull tab is a grip. The open centre stays clear for hands.
            grip.center = new Vector3(-.214f,.012f,-.14f); grip.size = new Vector3(.068f,.043f,.12f);
            gasketTab = Anchor(root,"Gasket handling tab",grip.center);
            rubberEdges = new Transform[4];
            Vector3[] positions = {new Vector3(-.232f,0,0),new Vector3(.232f,0,0),
                new Vector3(0,0,-.306f),new Vector3(0,0,.306f)};
            for (int i=0;i<4;i++)
            {
                var edge = Box(root,"Gasket bead "+(i+1),positions[i]+Vector3.up*.034f,
                    i<2 ? new Vector3(.014f,.011f,.62f) : new Vector3(.47f,.011f,.014f),Aqua);
                edge.GetComponent<Collider>().enabled=false;
                rubberEdges[i]=edge.transform;
            }
            gasket = Grab(root.gameObject,ReleaseGasket);
            gasket.CanGrab = () => Live && !on && (!gasketOn || (spare.place!=Place.Engine && !spare.grab.Held));
            gasket.Dock(gasketRest,Vector3.zero,Quaternion.identity);
            DrawGasket();
            for (int i=0;i<4;i++)
            {
                int side=i;
                var target = Box(spare.grab.transform,"Press gasket "+(i+1),positions[i]+Vector3.up*.040f,
                    new Vector3(.044f,.024f,.044f),Orange);
                gasketPads[i]=target.transform;
                Button(target,()=>PressGasket(side));
            }
        }

        void ReleaseGasket(WorkshopGrab piece)
        {
            if (!Live) return;
            coverFocus=true;
            inspectOldAtBench=false;
            if (spare.place != Place.Engine && Near(piece,spare.grab.transform,.18f) && Fits(piece,spare.grab.transform))
            {
                Array.Clear(pressed,0,pressed.Length);
                seal.Gasket=false; gasketOn=true;
                gasket.Dock(spare.grab.transform,Vector3.zero,Quaternion.identity);
                Confirm(spare.grab.transform);
            }
            else
            {
                Array.Clear(pressed,0,pressed.Length);
                seal.Gasket=false; gasketOn=false;
                gasket.Dock(gasketRest,Vector3.zero,Quaternion.identity);
                shop.ReportAttempt("gasket","Align the gasket with the new casting on the parts rack.");
            }
            DrawGasket(); RefreshVerification(); SetGoal();
        }

        void PressGasket(int side)
        {
            if (!Live || !gasketOn || gasket.Held || spare.grab.Held || spare.place == Place.Engine || pressed[side]) return;
            pressed[side]=true;
            inspectOldAtBench=false;
            seal.Gasket=Array.TrueForAll(pressed,p=>p);
            coverFocus=true;
            DrawGasket(); Confirm(rubberEdges[side]); SetGoal();
        }

        void DrawGasket()
        {
            for (int i=0;i<4;i++)
            {
                var p=rubberEdges[i].localPosition;
                p.y = pressed[i] ? .024f : .042f;
                rubberEdges[i].localPosition=p;
                rubberEdges[i].localRotation = Quaternion.Euler(i<2 && !pressed[i] ? 4f:0,0,i>=2 && !pressed[i] ? 4f:0);
                if (gasketPads[i]) gasketPads[i].GetComponent<Renderer>().sharedMaterial = Finish(pressed[i] ? Aqua : Orange);
            }
        }

        void BuildCloth()
        {
            clothRest = Anchor(engine,"Wipe cloth hanger",Vector3.zero);
            clothRest.SetPositionAndRotation(sealSeat.TransformPoint(new Vector3(-.28f,.16f,-.22f)),engine.rotation);
            var group=Anchor(transform,"Shop cloth",Vector3.zero);
            Box(group,"Folded cloth",Vector3.zero,new Vector3(.11f,.030f,.081f),new Color32(74,137,173,255));
            rag = Grab(group.gameObject,g=>{ rag.Dock(clothRest,Vector3.zero,Quaternion.identity); rubbing=false; });
            rag.CanGrab=()=>Live && hoodOpen && !on;
            rag.Dock(clothRest,Vector3.zero,Quaternion.identity);
            hoodHardware.Add(group.gameObject);
            var test=Pad(sealSeat,"INSPECT SEAM",new Vector3(-.30f,.06f,.17f),new Vector3(.15f,.026f,.075f),Enamel,InspectSeam);
            seamCheck=test.transform;
            hoodHardware.Add(test);
        }

        void BuildIgnition()
        {
            ignition = Anchor(engine,"Cabin ignition",new Vector3(.64f,1.04f,.48f));
            ignition.rotation=Quaternion.LookRotation(Vector3.left);
            var head=Box(ignition,"Ignition key",Vector3.zero,new Vector3(.16f,.075f,.055f),Orange);
            Button(head,ToggleIgnition);
            ignitionText=Label(ignition,"IGNITION OFF",new Vector3(0,.075f,0),.022f);
            idleSound=ignition.gameObject.AddComponent<AudioSource>();
            idleSound.spatialBlend=.80f; idleSound.volume=.16f; idleSound.loop=true;
            const int rate=16000;
            float[] samples=new float[rate];
            for (int i=0;i<samples.Length;i++)
            {
                float t=i/(float)rate;
                samples[i]=.35f*Mathf.Sin(2*Mathf.PI*52*t)+.15f*Mathf.Sin(2*Mathf.PI*104*t)+
                    .12f*Mathf.Sin(2*Mathf.PI*78*t);
            }
            idleLoop=AudioClip.Create("Sedan idle",rate,1,rate,false);
            idleLoop.SetData(samples,0);
            idleSound.clip=idleLoop;
        }

        protected override void ToggleHood()
        {
            if (on) { shop.ReportAttempt("running engine","Switch the ignition off in the cabin before opening the bonnet."); return; }
            base.ToggleHood();
        }

        protected override void OnHoodPosition(bool open)
        {
            if (!ready) return;
            if (installed != null) installed.grab.gameObject.SetActive(open);
            foreach (var bolt in coverBolts) bolt.Socket.gameObject.SetActive(open && installed!=null);
            oil.gameObject.SetActive(open && seal.Wet);
        }

        void ToggleIgnition()
        {
            if (!Live || shop.Station != ServiceStation.Cabin) return;
            if (!on && (hoodOpen || installed==null))
            {
                Tell("Close the bonnet for ignition.","Fit a cover, then close the bonnet at the front latch.");
                shop.ReportAttempt("ignition","Fit a cover and close the bonnet before starting the engine.");
                return;
            }
            on=!on; coverFocus=true;
            if (on)
            {
                sampledIdle=false;
                idleSeamInspected=false;
                seal.BeginIdle(); idleSound.Play(); RefreshVerification();
            }
            else idleSound.Stop();
            ignitionText.text=on?"IDLING":"IGNITION OFF";
            SetGoal();
        }

        void InspectSeam()
        {
            if (!Live || shop.Station!=ServiceStation.Hood || !hoodOpen || on) return;
            coverFocus=true;
            bool dry=seal.Inspect();
            idleSeamInspected=true;
            freshSeen |= seal.Wiped && seal.Wet && seal.IdleSeconds>=5;
            if (dry) Confirm(sealSeat);
            RefreshVerification();
            if (!dry && seal.IdleSeconds<5)
                Tell("Run the five-second idle test.","Wipe the seam, close the bonnet, start in the cabin, then switch off and inspect.");
            else SetGoal();
        }

        protected override void Update()
        {
            base.Update();
            if (!ready || !Live) { rubbing=false; if (on && idleSound && idleSound.isPlaying) idleSound.Pause(); return; }
            if (coverFocus && coverBoltsWorked && installed!=null && installed.spare && shop.Player.RatchetHeld &&
                removingSpare!=shop.Player.Loosen)
            {
                removingSpare=shop.Player.Loosen;
                SetGoal();
            }
            if (on)
            {
                if (!idleSound.isPlaying) idleSound.UnPause();
                seal.Idle(Time.deltaTime);
                if (!sampledIdle && seal.IdleSeconds>=5) { sampledIdle=true; ignitionText.text="5 SEC • SWITCH OFF"; SetGoal(); }
            }
            bool wiping = shop.Station==ServiceStation.Hood && hoodOpen && rag.Held && !on &&
                rag.firstInteractorSelecting!=null && shop.Player.HandOperational(rag.firstInteractorSelecting.transform);
            if (!wiping || wipeEpoch!=shop.Player.TrackingEpoch) { rubbing=false; wipeEpoch=shop.Player.TrackingEpoch; }
            if (!wiping) return;
            var local=sealSeat.InverseTransformPoint(rag.transform.position);
            bool atSeam = Mathf.Abs(local.y-.035f)<.11f &&
                ((Mathf.Abs(Mathf.Abs(local.x)-.222f)<.105f && Mathf.Abs(local.z)<.35f) ||
                 (Mathf.Abs(Mathf.Abs(local.z)-.29f)<.085f && Mathf.Abs(local.x)<.29f));
            if (!atSeam) { rubbing=false;return; }
            if (!rubbing) { rubbing=true; ragStart=local; return; }
            if (Vector3.ProjectOnPlane(local-ragStart,Vector3.up).sqrMagnitude < .065f*.065f) return;
            ragStart=local;
            if (!seal.Wet && seal.IdleSeconds==0 && !seal.Verified && seal.Wiped) return;
            coverFocus=true; seal.Wipe(); oil.gameObject.SetActive(false);
            Confirm(sealSeat); RefreshVerification(); SetGoal();
        }

        protected override void FastenerChanged(SocketFastener bolt)
        {
            coverFocus=coverBolts.Contains(bolt);
            if (coverFocus)
            {
                coverBoltsWorked=true;
                removingSpare=installed!=null && installed.spare && shop.Player.Loosen;
            }
            base.FastenerChanged(bolt);
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            // The headset reaches its new side halfway through the travel fade.
            int side=FenderSide;
            if (side==hintSide) return;
            hintSide=side;
            SetGoal();
        }
        protected override void RefreshVerification() => shop.SetVerified(repair.Verified && seal.Verified);

        protected override string Evidence()
        {
            string evidence=base.Evidence();
            if (crackSeen) evidence+=" Split seen at the bench.";
            if (freshSeen) evidence+=" Fresh oil observed after idle.";
            if (seal!=null && seal.Verified) evidence+=" Dry seam after five-second idle.";
            return evidence;
        }

        internal bool AtReturningEntrance => ready && coverFocus && !on && !hoodOpen && !sampledIdle &&
            shop.Station==ServiceStation.Hood && !seal.Wiped && !freshSeen && !coverBoltsWorked;

        internal string ValveCoverPrompt
        {
            get
            {
                if (!ready || !coverFocus || seal.Verified) return null;
                bool checkSeam=sampledIdle && seal.IdleSeconds>=5f && !idleSeamInspected;
                if (shop.Station==ServiceStation.Cabin)
                {
                    if (on)
                        return sampledIdle ? WorkshopLocale.Tr("5 s. Switch off","已满五秒，请熄火") :
                            WorkshopLocale.Tr("Idling. Wait","怠速中，请等候");
                    if (checkSeam) return WorkshopLocale.Tr("Check seam at hood","到车头查接缝");
                    if (sampledIdle && seal.IdleSeconds>=5f) return null;
                    return !hoodOpen && installed!=null ? WorkshopLocale.Tr("Start. Idle 5 s","点火怠速五秒") : null;
                }
                if (on || shop.Station!=ServiceStation.Hood) return null;
                if (checkSeam)
                    return hoodOpen ? WorkshopLocale.Tr("Check cover seam","检查阀盖接缝") :
                        WorkshopLocale.Tr("Open hood for seam","开盖查接缝");
                if (!hoodOpen)
                    return !seal.Wiped && !freshSeen && !coverBoltsWorked ?
                        WorkshopLocale.Tr("Rattle + fresh oil","异响和新油迹") : null;
                if (installed==null)
                    return seal.Gasket && spare.place==Place.Cart ?
                        WorkshopLocale.Tr("Align new cover","对齐新阀盖") : null;
                if (installed.spare || (!freshSeen && !coverBoltsWorked)) return null;
                return Array.TrueForAll(seal.Bolts,b=>b.Steps==0) ?
                    WorkshopLocale.Tr("Lift old cover","拿走旧阀盖") :
                    WorkshopLocale.Tr("Loosen 4 cover bolts","松开阀盖四颗螺栓");
            }
        }

        protected override void SetGoal()
        {
            if (!ready || !shop || shop.ActiveJob!=this) return;
            if (seal.Verified && repair.Verified) { Tell("Hand over the returning sedan.","Both independent vehicle tests passed."); return; }
            if (repair.Verified && !seal.Verified) coverFocus=true;
            if (!coverFocus || seal.Verified) { base.SetGoal(); return; }
            if (on) Tell(sampledIdle ? "Switch off and inspect the seam." : "Let the engine idle for five seconds.",
                "Use the ignition key to stop. Return to the front, open the bonnet, and inspect the seam.");
            else if (shop.Station==ServiceStation.Cabin)
                Tell(sampledIdle ? "Inspect the seam under the bonnet." : "Start the engine for a timed oil test.","Touch the amber ignition key. Switch off after five seconds.");
            else if (shop.Station==ServiceStation.Bench && !seal.Gasket)
                Tell("Fit the new cover gasket.","Set the rubber seal onto the new casting and press the four marked edges flat. Put the cleaned casting on the cart.");
            else if (hoodOpen && installed==oldCover && (freshSeen || coverBoltsWorked) && !SuggestOtherFender)
            {
                if (Array.TrueForAll(seal.Bolts,b=>b.Steps==0))
                    Tell("Lift the old valve cover.","Carry it to the bench.");
                else
                    Tell("Loosen the four valve cover bolts.","Release every captive bolt before lifting the old cover.");
            }
            else if (hoodOpen && seal.IdleSeconds>=5 && seal.Wet)
                Tell("Inspect the fresh oil.","Touch Inspect seam, check the cover for a crack, check the gasket lies flat, and torque every bolt.");
            else if (hoodOpen && seal.IdleSeconds>=5)
                Tell("Inspect the seam.","Touch Inspect seam after the full idle cycle.");
            else if (!hoodOpen)
                Tell(seal.Wiped ? "Run the engine in the cabin." : "Open the bonnet.","The amber bonnet latch is at the nose. Use the cabin ignition for the oil test.");
            else if (installed == null)
                Tell("Fit the replacement cover.","Bring the new casting in the cart, align the flange with the head, and release.");
            else if (SuggestOtherFender)
                Tell("Work from the other fender.","Stow the ratchet and touch Other fender on the cart to reach the opposite row.");
            else if (!installed.spare)
                Tell("Trace the oil at the valve cover.","Wipe the seam with the blue cloth. To remove the cracked casting, loosen all four bolts and carry it to the bench.");
            else if (removingSpare)
            {
                if (Array.Exists(seal.Bolts,b=>b.Steps>0))
                    Tell("Loosen the cover to inspect the seal.","Release the captive bolts with the ratchet set to loosen.");
                else Tell("Lift the cover and inspect the seal.","Rest it on the cart and press any raised gasket edge into its groove.");
            }
            else if (!Array.TrueForAll(seal.Bolts,b=>b.Tight))
                Tell("Tighten the four captive bolts.","Start all four first, then make a second pass. The amber witness stripes turn with each stroke.");
            else Tell(seal.Wiped ? "Close the bonnet for the idle test." : "Wipe the valve cover seam.",
                "Swipe the blue cloth along the edge, close the bonnet, then test in the cabin.");
        }

        protected override void OnDisable()
        {
            if (idleSound) idleSound.Stop();
            if (idleLoop) Destroy(idleLoop);
            base.OnDisable();
        }
    }
}
