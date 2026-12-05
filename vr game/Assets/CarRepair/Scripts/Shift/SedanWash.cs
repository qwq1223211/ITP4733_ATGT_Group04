using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    public sealed class SedanWash : MonoBehaviour
    {
        static readonly Color Deep = new Color32(34,51,55,255);
        static readonly Color Brass = new Color32(176,136,68,255);
        static readonly Color Aqua = new Color32(58,179,165,255);
        static readonly Color Light = new Color32(200,212,208,255);
        static readonly Quaternion ParkedRotation = Quaternion.Euler(0,-90,-9);
        static readonly Vector3 TriggerRest = new Vector3(0,.019f,.048f);
        static readonly Vector3 TriggerPressed = new Vector3(0,.019f,.043f);
        const float SprayRange = 4.7f;
        WorkshopShift shop;
        BoxCollider cartCounter;
        MeshRenderer cartCounterRenderer;
        SedanMud mud;
        Transform rack, handleTail, feed, sprayTrigger;
        WorkshopGrab gun;
        LineRenderer jet, hose;
        ParticleSystem mist;
        Material water,mistMaterial;
        AudioSource spraySound;
        AudioClip hiss;
        TextMeshPro label, hoodSign;
        float nextRinse;
        bool available = true;
        Bounds chassis;
        readonly Vector3[] corners = new Vector3[4];
        readonly Vector3[] hosePath = new Vector3[9];
        readonly List<Mesh> packedDetails = new List<Mesh>();

        public bool Clean => mud != null && mud.Clean;
        public float WashCoverage => mud == null ? 0 : mud.Coverage;
        public bool GunHeld => gun && gun.Held;
        public Transform Hook { get; private set; }
        public Transform Nozzle { get; private set; }
        public bool TraceSpray(Ray ray,out RaycastHit contact)
        {
            bool hitVehicle = mud.Raycast(ray,SprayRange,out contact);
            float range = hitVehicle ? contact.distance : SprayRange;
            if (cartCounter && cartCounter.enabled && !cartCounter.isTrigger &&
                cartCounterRenderer && cartCounterRenderer.enabled && !cartCounterRenderer.forceRenderingOff &&
                cartCounter.gameObject.activeInHierarchy &&
                cartCounter.Raycast(ray,out var blocker,range) &&
                (!hitVehicle || blocker.distance < range))
            {
                contact = blocker;
                return true;
            }
            return hitVehicle;
        }

        public bool PaintContact(RaycastHit contact) => mud.PaintContact(contact);

        public void Build(WorkshopShift owner,AshfordServiceCar car)
        {
            shop = owner;
            // Reuse the rendered parts-cart tabletop as a spray blocker.
            var counter = owner.Cart.Find("Counter");
            if (counter)
            {
                cartCounter = counter.GetComponent<BoxCollider>();
                cartCounterRenderer = counter.GetComponent<MeshRenderer>();
            }
            mud = new SedanMud(car);
            chassis = mud.Volume;
            chassis.Expand(new Vector3(.3f,0,.3f));
            var min=chassis.min;
            var max=chassis.max;
            corners[0]=new Vector3(min.x,.035f,min.z);
            corners[1]=new Vector3(max.x,.035f,min.z);
            corners[2]=new Vector3(max.x,.035f,max.z);
            corners[3]=new Vector3(min.x,.035f,max.z);
            MakeRack();
            MakeGun();
            MakeSpray();
            DrawHose();
        }

        static GameObject Detail(Transform parent,string name,Vector3 at,Vector3 size,Color color)
        {
            var go=WorkshopProps.Box(parent,name,at,size,color);
            go.GetComponent<Collider>().enabled=false;
            return go;
        }

        static Transform Tube(Transform parent,string name,Vector3 from,Vector3 to,float width,Color color)
        {
            var direction=to-from;
            var go=WorkshopProps.Cylinder(parent,name,(from+to)*.5f,
                new Vector3(width,direction.magnitude*.5f,width),color);
            go.GetComponent<Collider>().enabled=false;
            go.transform.localRotation=Quaternion.FromToRotation(Vector3.up,direction);
            return go.transform;
        }

        static Transform Anchor(Transform parent,string name,Vector3 local) => WorkshopProps.Node(parent,name,local).transform;

        static LineRenderer Line(Transform parent,string name,Material material,float width,bool world)
        {
            var line=Anchor(parent,name,Vector3.zero).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace=world;
            line.sharedMaterial=material;
            line.widthMultiplier=1;
            line.startWidth=line.endWidth=width;
            line.numCornerVertices=3;
            line.numCapVertices=2;
            line.shadowCastingMode=ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        void MakeRack()
        {
            rack=Anchor(transform,"Wash station",Vector3.zero);
            rack.position=new Vector3(4.18f,1.05f,-5.01f);
            rack.rotation=Quaternion.Euler(0,105f,0);
            Detail(rack,"Enamel backplate",Vector3.zero,new Vector3(.88f,.54f,.038f),Deep);
            foreach(float side in new[]{-.33f,.33f})
            {
                Detail(rack,"Wash station upright",new Vector3(side,-.450f,-.050f),new Vector3(.057f,1.15f,.055f),Deep);
                Detail(rack,"Wash station foot",new Vector3(side,-1.025f,-.065f),new Vector3(.14f,.045f,.320f),Deep);
            }
            Detail(rack,"Reel side stripe",new Vector3(-.37f,0,.025f),new Vector3(.025f,.46f,.012f),Aqua);
            var middle=new Vector3(-.17f,.015f,.04f);
            Tube(rack,"Reel hub",middle,middle+Vector3.forward*.17f,.22f,Deep);
            for (int i=0;i<2;i++)
            {
                var axle=middle+Vector3.forward*(i*.17f);
                Tube(rack,"Reel flange",axle,axle+Vector3.forward*.012f,.32f,Aqua);
            }
            var coil=Line(rack,"Wound pressure hose",WorkshopProps.Finish(Deep),.017f,false);
            coil.positionCount=145;
            for (int i=0;i<coil.positionCount;i++)
            {
                float t=(float)i/(coil.positionCount-1);
                float angle=t*Mathf.PI*12;
                coil.SetPosition(i,middle+new Vector3(.137f*Mathf.Cos(angle),.137f*Mathf.Sin(angle),.016f+t*.14f));
            }
            feed=Anchor(rack,"Hose guide",middle+new Vector3(-.125f,-.08f,.18f));
            Hook=Anchor(rack,"Spray gun hook",new Vector3(.18f,-.005f,.195f));
            for (int i=0;i<2;i++)
                Detail(rack,"Cradle fork",new Vector3(.16f+i*.06f,-.045f,.112f),new Vector3(.019f,.034f,.17f),Light);
            label=WorkshopProps.Label(rack,WorkshopLocale.Tr("WASH","清洗"),new Vector3(.18f,.18f,.028f),.039f);
            WorkshopLocale.Apply(label);
            label.transform.localRotation=Quaternion.Euler(0,180,0);
            Detail(rack,"Hood service enamel placard",new Vector3(0,.335f,.006f),new Vector3(.83f,.127f,.036f),Deep);
            var next=WorkshopProps.Label(rack,WorkshopLocale.Tr("OPEN HOOD: DRIVER DOOR","打开前盖：先到驾驶门"),new Vector3(.018f,.335f,.026f),.043f);
            next.transform.localRotation=label.transform.localRotation;
            next.color=new Color32(158,228,213,255);
            WorkshopLocale.Apply(next);
            hoodSign=next;
            PackFixedMeshes(rack);
        }

        void MakeGun()
        {
            var item=Anchor(Hook,"Wash gun",Vector3.zero).gameObject;
            item.SetActive(false);
            var grip=item.AddComponent<BoxCollider>();
            grip.size=new Vector3(.085f,.135f,.10f);
            var frame=item.transform;
            var handle=Detail(frame,"Rubber palm grip",Vector3.zero,new Vector3(.037f,.099f,.051f),Deep);
            handle.transform.localRotation=Quaternion.Euler(-12,0,0);
            Tube(frame,"Teal washer housing",new Vector3(0,.056f,-.039f),new Vector3(0,.056f,.100f),.046f,Aqua);
            Tube(frame,"Pressure union",new Vector3(0,.056f,.077f),new Vector3(0,.056f,.110f),.038f,Brass);
            sprayTrigger=Detail(frame,"Trigger",TriggerRest,new Vector3(.014f,.034f,.014f),Brass).transform;
            Tube(frame,"Guard",new Vector3(0,-.024f,.012f),new Vector3(0,-.024f,.074f),.012f,Deep);
            Tube(frame,"Guard upright",new Vector3(0,-.024f,.074f),new Vector3(0,.042f,.085f),.012f,Deep);
            Tube(frame,"Barrel",new Vector3(0,.057f,.09f),new Vector3(0,.057f,.265f),.020f,Light);
            Tube(frame,"Fan nozzle",new Vector3(0,.057f,.253f),new Vector3(0,.057f,.285f),.034f,Brass);
            Nozzle=Anchor(frame,"Jet origin",new Vector3(0,.057f,.289f));
            handleTail=Tube(frame,"Hose coupling",new Vector3(0,-.049f,-.012f),new Vector3(0,-.069f,-.016f),.029f,Brass);
            PackFixedMeshes(frame,sprayTrigger);
            gun=WorkshopProps.Grab(item,ReturnGun);
            gun.attachTransform=Anchor(frame,"Gun grip",Vector3.zero);
            gun.SprayGrip=Anchor(frame,"Glove grip on the wash handle",new Vector3(0,-.009f,.004f));
            gun.colliders.Clear();
            gun.colliders.Add(grip);
            item.SetActive(true);
            gun.useDynamicAttach=false;
            WorkshopToolContact.InstallSprayer(gun,shop.Player);
            ReturnGun(gun);
            hose=Line(rack,"Working hose",WorkshopProps.Finish(Deep),.013f,true);
        }

        void PackFixedMeshes(Transform parent,Transform moving=null)
        {
            // This station is generated at runtime. Combine only its fixed colour
            // groups; the trigger, hose, labels, XRI handles and colliders stay separate.
            var groups=new Dictionary<Material,List<MeshRenderer>>();
            foreach(var renderer in parent.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(renderer.transform==label.transform || renderer.transform==hoodSign.transform) continue;
                if(renderer.transform==moving || !renderer.TryGetComponent<MeshFilter>(out var filter) ||
                    !filter.sharedMesh || !filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount!=1) continue;
                var material=renderer.sharedMaterial;
                if(!material) continue;
                if(!groups.TryGetValue(material,out var group)) groups[material]=group=new List<MeshRenderer>();
                group.Add(renderer);
            }
            foreach(var group in groups)
            {
                if(group.Value.Count<2) continue;
                var items=new CombineInstance[group.Value.Count];
                for(int i=0;i<items.Length;i++)
                {
                    var renderer=group.Value[i];
                    items[i]=new CombineInstance{mesh=renderer.GetComponent<MeshFilter>().sharedMesh,
                        transform=parent.worldToLocalMatrix*renderer.transform.localToWorldMatrix};
                }
                var mesh=new Mesh{name=parent.name+" / "+group.Key.name};
                mesh.CombineMeshes(items,true,true,false);
                var visuals=WorkshopProps.Node(parent,"Packed wash station detail",Vector3.zero);
                visuals.AddComponent<MeshFilter>().sharedMesh=mesh;
                visuals.AddComponent<MeshRenderer>().sharedMaterial=group.Key;
                packedDetails.Add(mesh);
                foreach(var renderer in group.Value) renderer.enabled=false;
            }
        }

        void ReturnGun(WorkshopGrab item) => item.Dock(Hook,Vector3.zero,ParkedRotation);

        void MakeSpray()
        {
            water=new Material(Resources.Load<Shader>("WashJet")) { name="Pressurized water" };
            jet=Line(transform,"Water fan",water,.018f,true);
            jet.startColor=new Color(.84f,.94f,1,.9f);
            jet.endColor=new Color(.71f,.87f,.96f,.54f);
            jet.positionCount=2;
            jet.enabled=false;
            mist=Anchor(transform,"Impact mist",Vector3.zero).gameObject.AddComponent<ParticleSystem>();
            mist.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=mist.main;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.13f,.26f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(.3f,1.1f);
            main.startSize=new ParticleSystem.MinMaxCurve(.012f,.043f);
            main.startColor=new Color(.78f,.9f,1,.50f);
            main.gravityModifier=.6f;
            main.maxParticles=90;
            var emission=mist.emission;
            emission.rateOverTime=100;
            var shape=mist.shape;
            shape.shapeType=ParticleSystemShapeType.Cone;
            shape.radius=.07f;
            shape.angle=62;
            mistMaterial=new Material(water) { name="Impact droplets" };
            mistMaterial.SetFloat("_ImpactMist",1f);
            mist.GetComponent<ParticleSystemRenderer>().sharedMaterial=mistMaterial;
            const int rate=22050;
            var pcm=new float[rate];
            uint seed=27631;
            float previous=0;
            for(int i=0;i<pcm.Length;i++)
            {
                seed=unchecked(seed*1664525u+1013904223u);
                float noise=(seed>>8)/8388608f-1f;
                pcm[i]=(noise-previous)*.14f;
                previous=noise;
            }
            hiss=AudioClip.Create("Spray hiss",pcm.Length,1,rate,false);
            hiss.SetData(pcm,0);
            spraySound=Nozzle.gameObject.AddComponent<AudioSource>();
            spraySound.clip=hiss;
            spraySound.playOnAwake=false;
            spraySound.loop=true;
            spraySound.spatialBlend=1;
            spraySound.volume=.34f;
        }

        void LateUpdate()
        {
            if (mud==null) return;
            if(!shop.Paused) mud.DryPaint(Time.deltaTime);
            if(!available) return;
            if(!shop.Paused) mud.UpdateRunoff(Time.deltaTime);
            if (!GunHeld && gun.transform.parent!=Hook) ReturnGun(gun);
            DrawHose();
            label.enabled=!GunHeld && !Clean;
            string washName=WorkshopLocale.Tr("WASH","清洗");
            if(label.text!=washName) label.text=washName;
            string hoodName=WorkshopLocale.Tr("OPEN HOOD: DRIVER DOOR","打开前盖：先到驾驶门");
            if(hoodSign.text!=hoodName) hoodSign.text=hoodName;
            var hand=GunHeld ? gun.firstInteractorSelecting as WorkshopHandInteractor : null;
            bool triggerHeld=hand && hand.TriggerHeld;
            sprayTrigger.localPosition=triggerHeld ? TriggerPressed : TriggerRest;
            bool spraying=triggerHeld && shop.Player.HandOperational(hand.transform) && !shop.Paused && !shop.PanelOpen;
            if (!spraying)
            {
                StopSpray();
                return;
            }
            var ray=new Ray(Nozzle.position,Nozzle.forward);
            bool hit=TraceSpray(ray,out var contact);
            float reach=hit ? contact.distance : SprayRange;
            jet.enabled=true;
            jet.startWidth=.016f;
            jet.endWidth=.024f+.065f*reach;
            jet.SetPosition(0,ray.origin);
            jet.SetPosition(1,ray.GetPoint(reach));
            if (!spraySound.isPlaying) spraySound.Play();
            if (!hit)
            {
                if (mist.isPlaying) mist.Stop();
                return;
            }
            mist.transform.SetPositionAndRotation(contact.point+contact.normal*.015f,Quaternion.LookRotation(contact.normal));
            if (!mist.isPlaying) mist.Play();
            if (Time.unscaledTime<nextRinse) return;
            nextRinse=Time.unscaledTime+.048f;
            if (mud.PaintContact(contact)) mud.Rinse(contact,Mathf.Clamp(.225f+.095f*reach,.225f,.52f));
        }

        void StopSpray()
        {
            if (jet) jet.enabled=false;
            if (mist && mist.isPlaying) mist.Stop();
            if (spraySound && spraySound.isPlaying) spraySound.Stop();
        }

        // Keep the hose on the floor around the body as the player circles it.
        bool CrossesCar(Vector3 a,Vector3 b)
        {
            a.y=b.y=chassis.center.y;
            var delta=b-a;
            var inside=chassis;
            inside.Expand(-.03f);
            return inside.IntersectRay(new Ray(a,delta.normalized),out float d) && d<delta.magnitude;
        }

        void DrawHose()
        {
            Vector3 start=feed.position, end=handleTail.position;
            int n=0;
            hosePath[n++]=start;
            if ((start-end).sqrMagnitude<.85f)
            {
                hosePath[n++]=Vector3.Lerp(start,end,.30f)+Vector3.down*.23f;
                hosePath[n++]=Vector3.Lerp(start,end,.68f)+Vector3.down*.23f;
            }
            else
            {
                var a=new Vector3(start.x,.035f,start.z+.20f);
                var b=new Vector3(end.x,.035f,end.z);
                hosePath[n++]=a;
                if (CrossesCar(a,b))
                {
                    float best=float.PositiveInfinity;
                    int first=-1,last=-1,step=0;
                    for (int i=0;i<4;i++)
                    {
                        if (CrossesCar(a,corners[i])) continue;
                        for(int dir=-1;dir<=1;dir+=2)
                        {
                            float length=Vector3.Distance(a,corners[i]);
                            int j=i;
                            for(int k=0;k<4;k++)
                            {
                                float total=length+Vector3.Distance(corners[j],b);
                                if (total<best && !CrossesCar(corners[j],b)) { best=total; first=i; last=j; step=dir; }
                                int next=(j+dir+4)%4;
                                length+=Vector3.Distance(corners[j],corners[next]); j=next;
                            }
                        }
                    }
                    if (first>=0)
                        for(int j=first;;j=(j+step+4)%4) { hosePath[n++]=corners[j]; if(j==last) break; }
                }
                hosePath[n++]=b;
            }
            hosePath[n++]=end;
            hose.positionCount=n;
            for(int i=0;i<n;i++) hose.SetPosition(i,hosePath[i]);
        }

        public void SetAvailable(bool value)
        {
            available=value;
            if (mud==null) return;
            if (!value)
            {
                StopSpray();
                if (GunHeld && gun.interactionManager)
                    gun.interactionManager.CancelInteractableSelection((IXRSelectInteractable)gun);
                ReturnGun(gun);
            }
            rack.gameObject.SetActive(value);
            mud.Show(value);
        }

        void OnDisable()
        {
            if (mud!=null) mud.Show(false);
            StopSpray();
        }
        void OnEnable() { if (mud!=null) mud.Show(available); }
        void OnDestroy()
        {
            mud?.Dispose();
            foreach(var mesh in packedDetails) if(mesh) Destroy(mesh);
            if (water) Destroy(water);
            if (mistMaterial) Destroy(mistMaterial);
            if (hiss) Destroy(hiss);
        }
    }
}
