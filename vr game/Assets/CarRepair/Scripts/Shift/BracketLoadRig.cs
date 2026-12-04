using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using static CarRepair.WorkshopProps;
using static CarRepair.MechanicalHardware;

namespace CarRepair
{
    /// <summary>A cutaway air cleaner on a fixed pivot. Its free foot needs the outer tab of the original bracket.</summary>
    public sealed class BracketLoadRig : MonoBehaviour
    {
        const float TurnsPerSecond=1.55f;
        const float FreeAngle=-8.5f;
        static readonly Vector3 PivotPosition=new Vector3(-.104f,.057f,.085f);
        public static readonly Vector3 TabTop=new Vector3(.126f,.052f,.007f);
        static readonly Vector3 HeelBottom=new Vector3(.153f,.052f,.045f);

        Transform rocker, crankPin, springEye, expectedSupport;
        MechanicalGrip handSupport;
        LineRenderer spring;
        readonly Vector3[] springPoints=new Vector3[34];
        readonly Vector2[] coil=new Vector2[34];
        AudioSource impact;
        AudioClip knock;
        TextMeshPro sightCaption;
        bool touchingStop;
        bool witnessedStrike;
        float proofStart=-1f;

        public Transform FixedFoot { get; private set; }
        public Transform MovingFoot { get; private set; }
        public Transform StrikeStop { get; private set; }
        public Transform Driver { get; private set; }
        public Transform BracePoint => handSupport.transform;
        public bool Braced { get; private set; }
        public bool SeatedFlat { get; private set; }
        public bool UnbracedTestPassed { get; private set; }
        public int KnockCount { get; private set; }
        public float DriveTurns { get; private set; }
        public float FootGap => Vector3.Dot(MovingFoot.position-StrikeStop.position,transform.up);
        public bool GripHeld => handSupport && handSupport.Hand;

        public void Build()
        {
            // Both working bores lie on z=0. The case and drive stay behind them; only the narrow toe meets the outer tab.
            Skin(transform,"Enamel stand bed",new Vector3(.042f,-.021f,.122f),new Vector3(.39f,.033f,.17f),Enamel);
            Skin(transform,"Left bearing pedestal",new Vector3(PivotPosition.x,.025f,PivotPosition.z),
                new Vector3(.044f,.062f,.047f),Iron);
            FixedFoot=Anchor(transform,"Stationary left bearing",PivotPosition);
            Spindle(FixedFoot,"Pivot bushing",Vector3.zero,.038f,.054f,Steel);
            rocker=Anchor(transform,"Air cleaner loaded cradle",PivotPosition);
            BuildHousing();
            expectedSupport=Anchor(transform,"Seated tab contact",TabTop);
            MovingFoot=Anchor(rocker,"Load foot strike face",HeelBottom-PivotPosition);
            var stop=PivotPosition+Quaternion.Euler(0,0,FreeAngle)*(HeelBottom-PivotPosition);
            StrikeStop=Anchor(transform,"Hardened knock stop",stop);
            Skin(StrikeStop,"Fixed steel anvil",new Vector3(0,-.006f,0),new Vector3(.023f,.012f,.029f),Steel);
            Skin(StrikeStop,"Anvil socket",new Vector3(0,-.016f,0),new Vector3(.039f,.010f,.039f),Iron);
            // Two bright edges leave an actual opening between the moving heel and its hard stop.
            Skin(StrikeStop,"Fixed witness edge",new Vector3(0,-.003f,-.015f),new Vector3(.022f,.004f,.003f),Orange);
            Skin(MovingFoot,"Moving witness edge",new Vector3(0,.003f,-.015f),new Vector3(.020f,.004f,.003f),Orange);
            BuildDriver();
            BuildImpact();
            BuildWitnessPlate();
            UpdateSpring();
        }

        void BuildWitnessPlate()
        {
            var plate=Anchor(transform,"Load witness plate",new Vector3(.005f,-.003f,-.089f));
            plate.localRotation=Quaternion.Euler(39f,0,0);
            Skin(plate,"Enamel instrument face",Vector3.zero,new Vector3(.289f,.054f,.006f),Iron);
            Label(plate,"AIR CLEANER MOUNT",new Vector3(0,.015f,-.004f),.012f);
            sightCaption=Label(plate,"WATCH THE FOOT",new Vector3(0,-.006f,-.004f),.019f);
            Beam(transform,"Contact pointer",new Vector3(.145f,.002f,-.064f),new Vector3(.156f,.005f,.022f),.004f,Orange);
        }

        void BuildHousing()
        {
            // An open-front section exposes the folded filter element and the mechanical connection to its feet.
            var shell=Anchor(rocker,"Cutaway filter housing",new Vector3(.102f,.070f,.070f));
            Skin(shell,"Lower airbox pan",new Vector3(0,-.036f,0),new Vector3(.235f,.018f,.113f),Rubber);
            Skin(shell,"Rear airbox wall",new Vector3(0,.004f,.046f),new Vector3(.235f,.080f,.018f),Iron);
            Skin(shell,"Filter gasket",new Vector3(0,-.023f,0),new Vector3(.212f,.012f,.085f),new Color32(161,83,46,255));
            var paper=new Color32(230,180,106,255);
            for(int i=0;i<14;i++)
            {
                float x=(i-6.5f)*.014f;
                var fold=Skin(shell,"Pleated filter media",new Vector3(x,.002f,.003f),new Vector3(.008f,.052f,.076f),paper);
                fold.localRotation=Quaternion.Euler(0,0,(i&1)==0 ? 7f : -7f);
            }
            Skin(shell,"Lid rear half",new Vector3(0,.037f,.024f),new Vector3(.24f,.013f,.068f),Rubber);
            Skin(shell,"Lid front lip",new Vector3(0,.035f,-.038f),new Vector3(.24f,.012f,.013f),Iron);
            for(int i=0;i<4;i++)
                Skin(shell,"Moulded airbox rib",new Vector3((i-1.5f)*.042f,.047f,.024f),new Vector3(.012f,.008f,.062f),Rubber);
            Beam(rocker,"Rigid hinge arm",Vector3.zero,new Vector3(.031f,.036f,.044f),.023f,Steel);
            Beam(rocker,"Load arm",new Vector3(.176f,.035f,.053f),new Vector3(.232f,.012f,-.024f),.020f,Steel);
            Skin(rocker,"Outboard heel",HeelBottom-PivotPosition+Vector3.up*.006f,new Vector3(.022f,.012f,.032f),Steel);
            Skin(rocker,"Mounting foot",new Vector3(.139f,.064f,.046f)-PivotPosition,new Vector3(.049f,.016f,.041f),Iron);
            Skin(rocker,"Keeper toe",new Vector3(TabTop.x,TabTop.y+.005f,.022f)-PivotPosition,
                new Vector3(.012f,.010f,.042f),Steel);

            // This is the one deliberate hand contact. The upper pad is separated from both pin holes.
            var grip=Box(shell,"Brace the air cleaner",new Vector3(.057f,.050f,-.016f),
                new Vector3(.089f,.023f,.065f),Enamel);
            handSupport=grip.AddComponent<MechanicalGrip>();
        }

        void BuildDriver()
        {
            var axle=Anchor(transform,"Eccentric drive bearing",new Vector3(.202f,.105f,.139f));
            Skin(axle,"Motor pedestal",new Vector3(0,-.058f,.010f),new Vector3(.045f,.096f,.055f),Iron);
            Spindle(axle,"Geared motor",new Vector3(0,0,.022f),.065f,.063f,Enamel);
            Driver=Anchor(axle,"Input eccentric",new Vector3(0,0,-.021f));
            Spindle(Driver,"Drive wheel",Vector3.zero,.060f,.011f,Iron);
            Spindle(Driver,"Hub",new Vector3(0,0,-.009f),.013f,.012f,Steel);
            Skin(Driver,"Rotating witness stripe",new Vector3(.013f,0,-.008f),new Vector3(.022f,.004f,.004f),Orange);
            crankPin=Anchor(Driver,"Offset crank pin",new Vector3(.018f,0,-.012f));
            Spindle(crankPin,"Brass crank follower",Vector3.zero,.012f,.014f,Orange);
            springEye=Anchor(rocker,"Spring eye",new Vector3(.238f,.049f,.032f));
            spring=Anchor(transform,"Compliant drive spring",Vector3.zero).gameObject.AddComponent<LineRenderer>();
            spring.useWorldSpace=false;
            spring.sharedMaterial=Finish(Steel);
            spring.widthMultiplier=.0028f;
            spring.positionCount=springPoints.Length;
            for(int i=1;i<coil.Length-1;i++)
            {
                float turn=2f*Mathf.PI*5f*i/(coil.Length-1);
                coil[i]=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*.005f;
            }
            spring.numCornerVertices=1;
            spring.shadowCastingMode=ShadowCastingMode.Off;
            spring.receiveShadows=false;
        }

        void BuildImpact()
        {
            impact=AddKnock(StrikeStop,out knock);
        }

        internal static AudioSource AddKnock(Transform point,out AudioClip knock)
        {
            var impact=point.gameObject.AddComponent<AudioSource>();
            impact.playOnAwake=false;
            impact.loop=false;
            impact.spatialBlend=1f;
            impact.rolloffMode=AudioRolloffMode.Linear;
            impact.minDistance=.40f;
            impact.maxDistance=2.4f;
            impact.dopplerLevel=0;
            const int rate=22050;
            var samples=new float[rate/8];
            for(int i=0;i<samples.Length;i++)
            {
                float t=i/(float)rate;
                samples[i]=.44f*Mathf.Exp(-42f*t)*Mathf.Sin(2*Mathf.PI*293f*t)+
                    .30f*Mathf.Exp(-61f*t)*Mathf.Sin(2*Mathf.PI*912f*t)+
                    .16f*Mathf.Exp(-85f*t)*Mathf.Sin(2*Mathf.PI*1423f*t);
            }
            knock=AudioClip.Create("Loaded filter foot knock",samples.Length,1,rate,false);
            knock.SetData(samples,0);
            return impact;
        }

        public void Advance(WorkshopPlayer player,float elapsed,bool originalOnPins,Transform tab)
        {
            if(!player || !tab || elapsed<=0) return;
            bool handTracked=handSupport.Read(player,out var position);
            if(handSupport.Hand && !handTracked) return;
            bool wasHeld=Braced || SeatedFlat;
            Braced=handTracked && Vector3.Distance(position,BracePoint.position)<.115f;
            var fit=transform.InverseTransformVector(tab.position-expectedSupport.position);
            SeatedFlat=originalOnPins && Vector3.Angle(tab.up,transform.up)<=BracketRepair.FlatTolerance &&
                Mathf.Abs(fit.x)<.0045f && Mathf.Abs(fit.z)<.005f && Mathf.Abs(fit.y)<.0065f;
            if(wasHeld && !Braced && !SeatedFlat) witnessedStrike=false;
            DriveTurns+=elapsed*TurnsPerSecond;
            float angle=Mathf.Repeat(DriveTurns+.5f,1f)*360f;
            Driver.localRotation=Quaternion.Euler(0,0,-angle);
            // The spring on the same eccentric keeps loading the cradle after it meets a solid support.
            float pull=Vector3.Dot(crankPin.position-Driver.position,transform.right);
            float excursion=Mathf.InverseLerp(-.018f,.018f,pull)*1.26f;
            float travel=SeatedFlat || Braced ? 0f : Mathf.Clamp01(excursion);
            rocker.localRotation=Quaternion.Euler(0,0,FreeAngle*travel);
            bool contactsAnvil=travel>=.9995f;
            if(contactsAnvil && !touchingStop)
            {
                KnockCount++;
                witnessedStrike=true;
                impact.PlayOneShot(knock,.68f);
            }
            touchingStop=contactsAnvil;
            if(Braced || SeatedFlat) { if(impact.isPlaying) impact.Stop(); }
            if(SeatedFlat && !Braced)
            {
                if(proofStart<0) proofStart=DriveTurns;
                UnbracedTestPassed=DriveTurns-proofStart>=1f;
            }
            else { proofStart=-1f; UnbracedTestPassed=false; }
            string label=Braced ? "HELD BY HAND" : SeatedFlat ? "BRACKET SUPPORTS FOOT" :
                witnessedStrike ? "FOOT KNOCKS" : "WATCH THE FOOT";
            if(sightCaption.text!=label) sightCaption.text=label;
            UpdateSpring();
        }

        void UpdateSpring()
        {
            Vector3 a=transform.InverseTransformPoint(crankPin.position);
            Vector3 b=transform.InverseTransformPoint(springEye.position);
            Vector3 axis=(b-a).normalized;
            Vector3 radial=Vector3.Cross(axis,Vector3.forward).normalized;
            Vector3 other=Vector3.Cross(axis,radial);
            for(int i=0;i<springPoints.Length;i++)
            {
                float t=i/(float)(springPoints.Length-1);
                springPoints[i]=Vector3.Lerp(a,b,t)+radial*coil[i].x+other*coil[i].y;
            }
            spring.SetPositions(springPoints);
        }

        static Transform Skin(Transform parent,string name,Vector3 local,Vector3 size,Color color)
        {
            var item=Box(parent,name,local,size,color);
            item.GetComponent<Collider>().enabled=false;
            return item.transform;
        }

        static void Spindle(Transform parent,string name,Vector3 local,float diameter,float length,Color color)
        {
            var item=Cylinder(parent,name,local,new Vector3(diameter,length*.5f,diameter),color);
            item.transform.localRotation=Quaternion.Euler(90,0,0);
            item.GetComponent<Collider>().enabled=false;
        }

        static void Beam(Transform parent,string name,Vector3 start,Vector3 end,float width,Color color)
        {
            var span=end-start;
            var beam=Skin(parent,name,(start+end)*.5f,new Vector3(width,width,span.magnitude),color);
            beam.localRotation=Quaternion.LookRotation(span,Vector3.up);
        }

        void OnDestroy() { if(knock) Destroy(knock); }
    }
}
