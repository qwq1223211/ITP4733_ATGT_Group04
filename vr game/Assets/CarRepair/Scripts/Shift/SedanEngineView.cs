using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    internal sealed class SedanEngineView
    {
        internal readonly AshfordServiceCar Car;
        internal readonly Transform Frame, Shield, Nut, Lid, Dirty, Spare, Seat, Plug, Socket, ToolTray, UsedTray, CleanTray;
        internal readonly Transform Gauge, Pointer, SeatedTool;
        internal readonly Transform LampSeat, LampRetainer, UsedLamp, SpareLamp;
        internal readonly Transform UsedFilterZone, UsedLampRest, UsedLampZone;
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
        Light bayLight;
        ParticleSystem steamFx, burstFx;
        Material fxMat;
        Texture2D fxTex;
        static readonly Vector3 socketPoint=new Vector3(-.457f,.791f,1.897f);
        static readonly Vector3 looseOffset=new Vector3(.093f,0,-.013f);
        readonly Quaternion elementRotation;
        readonly Transform lampClamp, usedLampTray, lampStock, filterStock;
        readonly TextMeshPro lampStockLabel, newFilterLabel, usedFilterLabel, ratchetLabel;
        readonly TMP_FontAsset lampStockFont;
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
            UsedTray.localPosition=new Vector3(-.256f,surface-bottom,.130f);
            CleanTray.localPosition=new Vector3(.149f,surface-bottom,.130f);
            Spare.position=CleanTray.position;Points.Add("New air filter",Spare);
            filterStock=Node(shop.Cart,"Air filter stock",Vector3.zero).transform;
            WorkshopMenuStyle.StockSlot(filterStock,new Vector3(CleanTray.localPosition.x,surface+.001f,.130f),.247f,.171f);
            WorkshopMenuStyle.StockSlot(filterStock,new Vector3(UsedTray.localPosition.x,surface+.001f,.130f),.247f,.171f);
            UsedFilterZone=Node(filterStock,"Used filter drop zone",new Vector3(UsedTray.localPosition.x,surface+.002f,.130f)).transform;
            Points.Add("Used filter rest",UsedTray);
            newFilterLabel=WorkshopMenuStyle.StockLabel(filterStock,new Vector3(.3615f,surface-.023f,.109f),.019f,-90f,0f);
            usedFilterLabel=WorkshopMenuStyle.StockLabel(filterStock,new Vector3(-.256f,surface+.0022f,-.040f),.019f,-90f);
            var grime=new MaterialPropertyBlock();grime.SetColor("_BaseColor",new Color(.54f,.43f,.34f));
            Dirty.GetComponent<Renderer>().SetPropertyBlock(grime);
            ToolTray=Node(host,"Ratchet pickup tray",Vector3.zero).transform;
            PlaceToolMat(shop);
            Block(ToolTray,"Tool mat",new Vector3(0,-.052f,0),new Vector3(.18f,.016f,.117f),Dark);
            ratchetLabel=WorkshopProps.Label(ToolTray,WorkshopLocale.Tr("RATCHET","棘轮扳手"),new Vector3(0,-.032f,.072f),.016f);
            ratchetLabel.transform.localRotation=Quaternion.Euler(65f,180f,0);
            ratchetLabel.color=Amber;
            WorkshopLocale.Apply(ratchetLabel);
            cable=Line("Flexible lamp lead",.004f,Dark,4);
            fit=Line("Part seating guide",.0025f,Amber,4);fit.loop=true;
            LampSeat=At("Left bulb carrier seat",new Vector3(-.498f,.883f,1.915f));
            LampSeat.rotation=car.Frame.rotation;
            Block(LampSeat,"Lamp service housing",new Vector3(0,-.061f,0),new Vector3(.066f,.071f,.048f),Dark);
            Block(LampSeat,"Carrier flange",new Vector3(0,-.019f,0),new Vector3(.080f,.016f,.063f),Dark);
            Block(LampSeat,"Carrier opening",new Vector3(0,-.010f,0),new Vector3(.050f,.001f,.038f),new Color32(13,17,17,255));
            LampRetainer=At("Lamp retaining screw",new Vector3(-.559f,.908f,1.921f));
            LampRetainer.rotation=car.Frame.rotation;
            WorkshopToolModels.BuildHexRetainerHardware(LampRetainer,out lampClamp);
            UsedLamp=BulbCarrier(LampSeat,"Old bulb carrier",true);
            lampStock=Node(shop.Cart,"Left headlamp parts tray",new Vector3(.379f,surface+.138f,-.460f)).transform;
            Block(lampStock,"Cart lip mount",new Vector3(-.031f,-.071f,0),new Vector3(.117f,.148f,.077f),Dark);
            Block(lampStock,"Parts tray",new Vector3(0,.008f,0),new Vector3(.179f,.016f,.156f),Dark);
            WorkshopMenuStyle.StockSlot(lampStock,new Vector3(.018f,.018f,.039f),.076f,.066f);
            WorkshopMenuStyle.StockSlot(lampStock,new Vector3(.018f,.018f,-.039f),.076f,.066f);
            SpareLamp=BulbCarrier(lampStock,"New bulb carrier",false);
            SpareLamp.localPosition=new Vector3(.018f,.048f,.039f);
            SpareLamp.rotation=LampSeat.rotation;
            usedLampTray=Node(lampStock,"Used bulb carrier rest",new Vector3(.018f,.048f,-.039f)).transform;
            UsedLampRest=usedLampTray;
            UsedLampZone=Node(lampStock,"Used bulb drop zone",new Vector3(.018f,.017f,-.039f)).transform;
            Points.Add(usedLampTray.name,usedLampTray);
            var stockSign=Block(lampStock,"Bulb tray sign",new Vector3(-.077f,.052f,0),new Vector3(.152f,.065f,.009f),Dark);
            stockSign.localRotation=Quaternion.Euler(24f,-90f,0);
            var stockCopy=Node(lampStock,"Bulb tray label",
                stockSign.localPosition+stockSign.localRotation*Vector3.back*.006f).transform;
            stockCopy.localRotation=stockSign.localRotation;
            lampStockLabel=Label(stockCopy,"",Vector3.zero,.018f);
            lampStockLabel.color=WorkshopMenuStyle.Paper;
            lampStockFont=lampStockLabel.font;
            WorkshopLocale.Apply(lampStockLabel);
            WorkshopLocale.Changed+=RefreshLampStock;
            RefreshLampStock();
            Points.Add(LampSeat.name,LampSeat);
            Points.Add(LampRetainer.name,LampRetainer);
            Points.Add(UsedLamp.name,UsedLamp);
            Points.Add(SpareLamp.name,SpareLamp);
            Points.Add(ToolTray.name,ToolTray);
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
            var workLamp=Node(Frame,"Hood work lamp",Vector3.zero).transform;
            var lampPos=car.Point(new Vector3(-.04f,1.36f,1.62f));
            workLamp.SetPositionAndRotation(lampPos,Quaternion.LookRotation(car.Point(new Vector3(-.08f,.72f,1.66f))-lampPos));
            bayLight=workLamp.gameObject.AddComponent<Light>();
            bayLight.type=LightType.Spot;
            bayLight.color=new Color(1f,.90f,.72f);
            bayLight.range=2.6f;
            bayLight.spotAngle=84f;
            bayLight.intensity=2.3f;
            bayLight.shadows=LightShadows.None;
            BuildDiagnosticFx();
            MovePlug(car.Point(socketPoint+looseOffset),false,false);
            SetAvailable(false);
        }

        void BuildDiagnosticFx()
        {
            // Build a smooth radial soft-circle alpha sprite so steam & dust render as wispy puffs, never solid squares.
            const int size = 64;
            fxTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Soft diagnostic puff", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y + .5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + .5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.15f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            fxTex.SetPixels32(pixels);
            fxTex.Apply(false, true);

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader)
            {
                fxMat = new Material(shader) { name = "Engine bay diagnostic particle" };
                if (fxMat.HasProperty("_BaseColor")) fxMat.SetColor("_BaseColor", Color.white);
                if (fxMat.HasProperty("_Color")) fxMat.SetColor("_Color", Color.white);
                if (fxMat.HasProperty("_BaseMap")) fxMat.SetTexture("_BaseMap", fxTex);
                if (fxMat.HasProperty("_MainTex")) fxMat.SetTexture("_MainTex", fxTex);
                if (fxMat.HasProperty("_Surface")) fxMat.SetFloat("_Surface", 1f);
                if (fxMat.HasProperty("_Blend")) fxMat.SetFloat("_Blend", 0f);
                if (fxMat.HasProperty("_SrcBlend")) fxMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (fxMat.HasProperty("_DstBlend")) fxMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (fxMat.HasProperty("_ZWrite")) fxMat.SetFloat("_ZWrite", 0f);
                fxMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                fxMat.renderQueue = 3000;
            }
            var steamNode = At("Radiator overheat steam", new Vector3(.255f, .795f, 1.850f));
            steamFx = steamNode.gameObject.AddComponent<ParticleSystem>();
            steamFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = steamFx.main;
            sm.playOnAwake = false;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(.75f, 1.25f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .24f);
            sm.startSize = new ParticleSystem.MinMaxCurve(.036f, .072f);
            sm.startColor = new Color(.94f, .97f, 1f, .24f);
            sm.gravityModifier = -.05f;
            sm.maxParticles = 24;
            var se = steamFx.emission; se.rateOverTime = 10f;
            var ss = steamFx.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.radius = .018f; ss.angle = 20f;
            var sSize = steamFx.sizeOverLifetime; sSize.enabled = true;
            sSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.55f));
            var sCol = steamFx.colorOverLifetime; sCol.enabled = true;
            var steamGrad = new Gradient();
            steamGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .22f), new GradientAlphaKey(0f, 1f) });
            sCol.color = new ParticleSystem.MinMaxGradient(steamGrad);
            steamNode.rotation = Quaternion.LookRotation(Vector3.up);
            var sr = steamFx.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = fxMat ? fxMat : Finish(Color.white);
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var burstNode = At("Engine bay diagnostic burst", new Vector3(0, .80f, 1.60f));
            burstFx = burstNode.gameObject.AddComponent<ParticleSystem>();
            burstFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var bm = burstFx.main;
            bm.playOnAwake = false;
            bm.loop = false;
            bm.simulationSpace = ParticleSystemSimulationSpace.World;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(.30f, .58f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(.24f, .68f);
            bm.startSize = new ParticleSystem.MinMaxCurve(.020f, .042f);
            bm.gravityModifier = .42f;
            bm.maxParticles = 40;
            var be = burstFx.emission; be.enabled = false;
            var bs = burstFx.shape; bs.shapeType = ParticleSystemShapeType.Sphere; bs.radius = .035f;
            var bCol = burstFx.colorOverLifetime; bCol.enabled = true;
            var burstGrad = new Gradient();
            burstGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            bCol.color = new ParticleSystem.MinMaxGradient(burstGrad);
            var br = burstFx.GetComponent<ParticleSystemRenderer>();
            br.sharedMaterial = fxMat ? fxMat : Finish(Color.white);
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        internal void SetSteam(bool active)
        {
            if (!steamFx) return;
            if (active && !steamFx.isPlaying) steamFx.Play();
            else if (!active && steamFx.isPlaying) steamFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        internal void PuffDust(Vector3 worldPos)
        {
            if (!burstFx) return;
            burstFx.transform.position = worldPos;
            var m = burstFx.main;
            m.gravityModifier = -.05f;
            m.startColor = new Color(.58f, .50f, .40f, .55f);
            burstFx.Emit(16);
        }

        internal void SplashCoolant(Vector3 worldPos, bool fresh)
        {
            if (!burstFx) return;
            burstFx.transform.position = worldPos;
            var m = burstFx.main;
            m.gravityModifier = .65f;
            m.startColor = fresh ? new Color(.28f, .92f, .62f, .85f) : new Color(.64f, .44f, .24f, .80f);
            burstFx.Emit(20);
        }

        static Transform BulbCarrier(Transform parent,string name,bool worn)
        {
            var carrier=Node(parent,name,Vector3.zero).transform;
            WorkshopToolModels.BuildBulbCarrierVisuals(carrier,worn);
            return carrier;
        }

        void RefreshLampStock()
        {
            lampStockLabel.font=WorkshopLocale.Chinese && WorkshopLocale.ChineseFont ? WorkshopLocale.ChineseFont : lampStockFont;
            lampStockLabel.text=WorkshopLocale.Tr("HEADLAMP\nUSED       NEW","左前灯灯座\n旧件      新件");
            newFilterLabel.text=WorkshopLocale.Tr("NEW FILTER","新滤芯");
            usedFilterLabel.text=WorkshopLocale.Tr("USED FILTER","旧滤芯");
            if(ratchetLabel) ratchetLabel.text=WorkshopLocale.Tr("RATCHET","棘轮扳手");
        }

        internal void PoseLampRetainer(bool loose)
        {
            var rotation=Quaternion.Euler(0,loose?105:0,0);
            lampClamp.SetLocalPositionAndRotation(rotation*new Vector3(.020f,-.013f,0),rotation);
        }

        internal void DockUsedLamp()
        {
            UsedLamp.SetParent(usedLampTray,false);
            UsedLamp.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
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

        internal void ShowLampFit(bool aligned)
        {
            fit.enabled=true;
            for(int i=0;i<4;i++)
            {
                var corner=new Vector3(i==0 || i==3 ? -.032f : .032f,.006f,i<2 ? -.025f : .025f);
                fit.SetPosition(i,LampSeat.TransformPoint(corner));
            }
            fit.sharedMaterial=Finish(aligned?Green:Amber);
        }

        internal void ShowFitAt(Transform zone,float halfWidth,float halfDepth,bool aligned)
        {
            fit.enabled=true;
            for(int i=0;i<4;i++)
            {
                var corner=new Vector3(i==0 || i==3 ? -halfWidth : halfWidth,.004f,i<2 ? -halfDepth : halfDepth);
                fit.SetPosition(i,zone.position+zone.rotation*corner);
            }
            fit.sharedMaterial=Finish(aligned?Green:Amber);
        }

        internal void ApplyUpgrades(ShiftRun run)
        {
            if(!bayLight || run==null) return;
            bool led=run.HasUpgrade(ToolUpgrade.LedLamp);
            bayLight.color=led ? new Color(.92f,.97f,1f) : new Color(1f,.90f,.72f);
            bayLight.intensity=led ? 3.5f : 2.3f;
            bayLight.spotAngle=led ? 96f : 84f;
        }

        internal void Dispose()
        {
            WorkshopLocale.Changed-=RefreshLampStock;
            if(glowMesh)Object.Destroy(glowMesh);
            if(glowFinish)Object.Destroy(glowFinish);
            if(fxMat)Object.Destroy(fxMat);
            if(fxTex)Object.Destroy(fxTex);
            if(Car && Dirty) {
                Dirty.GetComponent<Renderer>().SetPropertyBlock(null);
                Car.Pose("AirFilter",Vector3.zero,Vector3.up,0,Vector3.zero);
                Car.Visible("AirFilter",true);
                PoseRepairs(2,false,false,false,true);
                Car.Pose("ShieldNut",Vector3.zero,Vector3.up,0,Vector3.zero);
                MovePlug(Car.Point(socketPoint),true,false);
            }
            if(Spare)Object.Destroy(Spare.gameObject);
            if(filterStock)Object.Destroy(filterStock.gameObject);
            if(UsedTray)Object.Destroy(UsedTray.gameObject);
            if(CleanTray)Object.Destroy(CleanTray.gameObject);
            if(lampStock)Object.Destroy(lampStock.gameObject);
            if(Frame)Object.Destroy(Frame.gameObject);
        }
    }
}
