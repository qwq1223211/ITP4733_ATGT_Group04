using System.Collections.Generic;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    internal sealed class SedanEngineView
    {
        internal readonly AshfordServiceCar Car;
        internal readonly Transform Frame, Shield, Nut, Lid, Dirty, Spare, Seat, Plug, Socket, ToolTray, UsedTray, CleanTray;
        internal readonly Transform Gauge, Pointer, SeatedTool;
        internal readonly Transform[] Clips = new Transform[2];
        internal readonly Dictionary<string, Transform> Points = new Dictionary<string, Transform>();
        internal static readonly Color Steel = new Color32(151,163,165,255);
        internal static readonly Color Amber = new Color32(247,161,49,255);
        internal static readonly Color Green = new Color32(62,196,148,255);
        internal static readonly Color Dark = new Color32(25,29,29,255);
        readonly LineRenderer cable,fit;
        readonly Renderer[] glows=new Renderer[2];
        readonly Mesh glowMesh;
        readonly Material glowFinish;
        readonly Light[] beams=new Light[2];
        static readonly Vector3 socketPoint=new Vector3(-.457f,.791f,1.897f);
        static readonly Vector3 looseOffset=new Vector3(.093f,0,-.013f);
        readonly Quaternion elementRotation;
        bool draggingPlug;
        bool lampLeft, lampRight;

        internal Transform AtWorld(string name,Vector3 world)
        {
            var t=Node(Frame,name,Vector3.zero).transform;
            t.position=world;
            return t;
        }

        internal Transform At(string name,Vector3 vehicle) => AtWorld(name,Car.Point(vehicle));

        static Transform Block(Transform parent,string name,Vector3 pos,Vector3 size,Color color)
        {
            var g=Box(parent,name,pos,size,color);
            g.GetComponent<Collider>().enabled=false;
            return g.transform;
        }

        internal LineRenderer Line(string name,float width,Color color,int vertices)
        {
            var l=Node(Frame,name,Vector3.zero).AddComponent<LineRenderer>();
            l.useWorldSpace=true; l.sharedMaterial=Finish(color); l.widthMultiplier=width;
            l.positionCount=vertices; l.enabled=false;
            return l;
        }

        internal SedanEngineView(Transform host,WorkshopShift shop,AshfordServiceCar car)
        {
            Car=car;
            Frame=Node(host,"Ashford service controls",Vector3.zero).transform;
            Frame.SetPositionAndRotation(car.Point(new Vector3(0,.730f,1.61f)),Quaternion.LookRotation(-car.Frame.up,-car.Frame.forward));
            Shield=car.Part("HeatShield"); Nut=car.Part("ShieldNut"); Points.Add("Shield nut",Nut);
            Clips[0]=car.Part("AirboxClipLeft"); Clips[1]=car.Part("AirboxClipRight");
            Points.Add("Left airbox clip",Clips[0]); Points.Add("Right airbox clip",Clips[1]);
            Lid=car.Part("AirboxLid");
            var lidHandle=Node(Lid,"Airbox lid front lip",Vector3.zero).transform;
            lidHandle.position=car.Point(new Vector3(-.420f,.723f,1.391f));
            Points.Add("Airbox lid",lidHandle);
            Dirty=car.Part("AirFilter");
            elementRotation=Dirty.rotation;
            Seat=AtWorld("Filter gasket seat",Dirty.position);
            Points.Add("Airbox seat",Seat); Points.Add("Used air filter",Dirty);
            Plug=car.Part("LampPlug"); Socket=car.Part("LampFrontLReceiver");
            Points.Add("Headlamp plug",Plug); Points.Add("Headlamp socket",Socket);
            Gauge=At("Torque gauge",new Vector3(.092f,.843f,1.937f));
            Block(Gauge,"Torque rail",Vector3.zero,new Vector3(.148f,.012f,.004f),Dark);
            Block(Gauge,"Release zone",new Vector3(.055f,0,-.003f),new Vector3(.036f,.012f,.003f),Green);
            Pointer=Block(Gauge,"Torque needle",new Vector3(-.072f,0,-.009f),new Vector3(.004f,.022f,.003f),Amber);
            Gauge.gameObject.SetActive(false);
            var socketAxis=AtWorld("Vertical socket approach",Nut.position);
            socketAxis.rotation=car.Frame.rotation;
            SeatedTool=Node(socketAxis,"Nut contact ring",Vector3.zero).transform;
            SeatedTool.rotation=Frame.rotation;
            var ring=SeatedTool.gameObject.AddComponent<LineRenderer>();
            ring.useWorldSpace=false;ring.loop=true;ring.positionCount=18;ring.sharedMaterial=Finish(Green);ring.widthMultiplier=.0016f;
            for(int i=0;i<18;i++){float a=i*2*Mathf.PI/18;ring.SetPosition(i,new Vector3(.014f*Mathf.Cos(a),.014f*Mathf.Sin(a),0));}
            SeatedTool.gameObject.SetActive(false);
            UsedTray=Node(shop.Cart,"Used filter rest",Vector3.zero).transform;
            CleanTray=Node(shop.Cart,"New filter rest",Vector3.zero).transform;
            Spare=Node(car.Frame,"Clean replacement air filter",Vector3.zero).transform;
            Spare.SetPositionAndRotation(Dirty.position,car.Frame.rotation);
            var spareVisual=car.CopyVisual("AirFilter",Spare);
            float bottom=spareVisual.bounds.min.y-Spare.position.y;
            var counter=shop.Cart.Find("Counter");
            float surface=shop.Cart.InverseTransformPoint(new Vector3(counter.position.x,counter.GetComponent<BoxCollider>().bounds.max.y,counter.position.z)).y;
            UsedTray.localPosition=new Vector3(-.156f,surface-bottom,.130f);
            CleanTray.localPosition=new Vector3(.149f,surface-bottom,.130f);
            Spare.position=CleanTray.position;Points.Add("New air filter",Spare);
            var grime=new MaterialPropertyBlock();grime.SetColor("_BaseColor",new Color(.54f,.43f,.34f));
            Dirty.GetComponent<Renderer>().SetPropertyBlock(grime);
            ToolTray=Node(host,"Ratchet pickup tray",Vector3.zero).transform;
            PlaceToolMat(shop);
            Block(ToolTray,"Tool mat",new Vector3(0,-.052f,0),new Vector3(.18f,.016f,.117f),Dark);
            cable=Line("Flexible lamp lead",.004f,Dark,4);
            fit=Line("Part seating guide",.0025f,Amber,4);fit.loop=true;
            glowMesh=ReflectorInsert();
            glowFinish=new Material(Finish(new Color32(255,231,169,255))) {name="Energized dipped reflector"};
            glowFinish.EnableKeyword("_EMISSION");
            glowFinish.SetColor("_EmissionColor",new Color(2.8f,2.22f,1.42f));
            for(int i=0;i<2;i++)
            {
                string name=i==0?"Left energized reflector":"Right energized reflector";
                var insert=Node(host,name,Vector3.zero).transform;
                insert.position=car.Point(new Vector3(i==0?-.457f:.457f,.7305f,1.969f));
                insert.rotation=car.Frame.rotation;
                insert.gameObject.AddComponent<MeshFilter>().sharedMesh=glowMesh;
                glows[i]=insert.gameObject.AddComponent<MeshRenderer>();
                glows[i].sharedMaterial=glowFinish;glows[i].enabled=false;
                glows[i].shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                Points.Add(name,insert);
                var go=Node(host,"Dipped beam",Vector3.zero).transform;
                go.position=car.Point(new Vector3(i==0?-.457f:.457f,.731f,2.010f));
                go.rotation=Quaternion.LookRotation(car.Frame.forward-car.Frame.up*.13f);
                beams[i]=go.gameObject.AddComponent<Light>();beams[i].type=LightType.Spot;
                beams[i].range=5;beams[i].intensity=4;beams[i].spotAngle=54;beams[i].color=new Color(1,.945f,.82f);
                beams[i].enabled=false;
            }
            MovePlug(car.Point(socketPoint+looseOffset),false,false);
            SetAvailable(false);
        }

        internal void PlaceToolMat(WorkshopShift shop)
        {
            var counter=shop.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
            ToolTray.SetPositionAndRotation(new Vector3(counter.center.x,counter.max.y+.060f,counter.center.z)+shop.Cart.forward*.230f,
                Quaternion.LookRotation(Frame.up,Car.Frame.up));
        }

        static Mesh ReflectorInsert()
        {
            // This shallow reflector sits inside the original ribbed lens, behind
            // its glass and bezel. Both sealed optical renderers retain their atlas.
            var outline=new[]{new Vector2(-.062f,-.042f),new Vector2(.062f,-.042f),
                new Vector2(.073f,-.030f),new Vector2(.073f,.029f),new Vector2(.059f,.042f),
                new Vector2(-.059f,.042f),new Vector2(-.073f,.029f),new Vector2(-.073f,-.030f)};
            var vertices=new Vector3[9];
            var indices=new int[24];
            for(int i=0;i<8;i++){
                vertices[i+1]=new Vector3(outline[i].x,outline[i].y,.016f);
                indices[3*i]=0;indices[3*i+1]=1+i;indices[3*i+2]=1+(i+1)%8;
            }
            var m=new Mesh{name="Dipped beam reflector illumination"};
            m.vertices=vertices;m.triangles=indices;m.RecalculateNormals();m.RecalculateBounds();
            return m;
        }

        internal void PoseRepairs(int detents,bool clipA,bool clipB,bool filterFitted,bool updateNut)
        {
            if(updateNut)Car.Pose("ShieldNut",new Vector3(-.022f,.853f,1.758f),Vector3.up,detents*30f,Vector3.up*(.002f*(2-detents)));
            Car.Pose("AirboxClipLeft",new Vector3(-.324f,.700f,1.398f),Vector3.right,clipA?65:0,Vector3.zero);
            Car.Pose("AirboxClipRight",new Vector3(-.516f,.700f,1.398f),Vector3.right,clipB?65:0,Vector3.zero);
            Car.Pose("AirboxLid",new Vector3(-.420f,.716f,1.189f),Vector3.right,clipA && clipB && !filterFitted?-105:0,Vector3.zero);
        }

        internal void MovePlug(Vector3 world,bool seated,bool moving)
        {
            var shift=Car.Frame.InverseTransformPoint(world)-socketPoint;
            var axis=Vector3.Cross(Vector3.up,looseOffset.normalized);
            Car.Pose("LampPlug",socketPoint,axis,0,shift);
            Car.Pose("LampPlugLatch",socketPoint+Vector3.up*.012f+looseOffset.normalized*.022f,axis,seated?0:8,shift);
            Car.Visible("HarnessConnected",seated);
            Car.Visible("HarnessLoose",!seated && !moving);
            draggingPlug=moving;
            if(cable)cable.enabled=moving;
            DrawCable();
        }

        internal void DrawCable()
        {
            if(!draggingPlug)return;
            var p=Plug.position+Car.Frame.TransformVector(looseOffset.normalized*.029f);
            var end=Car.Point(new Vector3(-.357f,.751f,1.817f));
            cable.SetPosition(0,p);cable.SetPosition(1,p+Car.Frame.TransformVector(looseOffset.normalized*.016f));
            cable.SetPosition(2,Vector3.Lerp(p,end,.59f)-Car.Frame.up*.016f);cable.SetPosition(3,end);
        }

        internal void SetAvailable(bool available)
        {
            Frame.gameObject.SetActive(available);
        }

        internal void TestLamps(bool left,bool right)
        {
            if(left==lampLeft && right==lampRight)return;
            lampLeft=left;lampRight=right;
            for(int i=0;i<2;i++){
                bool on=i==0?left:right;
                glows[i].enabled=on;beams[i].enabled=on;
            }
        }

        internal void FitElement(Transform piece,Vector3 at) => piece.SetPositionAndRotation(at,piece==Spare?Car.Frame.rotation:elementRotation);

        internal void ShowFit(Transform target,bool plug,bool aligned)
        {
            fit.enabled=target;
            if(!target)return;
            Vector3 axis=plug?looseOffset.normalized:Vector3.up;
            Vector3 across=plug?Vector3.Cross(Vector3.up,axis):Vector3.right;
            Vector3 other=plug?Vector3.up:Vector3.forward;
            float w=plug?.019f:.121f,h=plug?.014f:.080f;
            for(int i=0;i<4;i++){
                Vector3 offset=axis*.006f+across*((i==0 || i==3)?-w:w)+other*(i<2?-h:h);
                fit.SetPosition(i,target.position+Car.Frame.TransformVector(offset));
            }
            fit.sharedMaterial=Finish(aligned?Green:Amber);
        }

        internal void Dispose()
        {
            if(glowMesh)Object.Destroy(glowMesh);
            if(glowFinish)Object.Destroy(glowFinish);
            if(Car && Dirty) {
                Dirty.GetComponent<Renderer>().SetPropertyBlock(null);
                Car.Pose("AirFilter",Vector3.zero,Vector3.up,0,Vector3.zero);
                Car.Visible("AirFilter",true);
                PoseRepairs(2,false,false,false,true);
                Car.Pose("ShieldNut",Vector3.zero,Vector3.up,0,Vector3.zero);
                MovePlug(Car.Point(socketPoint),true,false);
            }
            if(Spare)Object.Destroy(Spare.gameObject);
            if(UsedTray)Object.Destroy(UsedTray.gameObject);
            if(CleanTray)Object.Destroy(CleanTray.gameObject);
            if(Frame)Object.Destroy(Frame.gameObject);
        }
    }
}
