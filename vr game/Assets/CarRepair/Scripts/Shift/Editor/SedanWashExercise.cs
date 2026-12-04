#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace CarRepair.Editor
{
    public static class SedanWashExercise
    {
        public static IEnumerator Run(WorkshopShift shop)
        {
            var wash=shop.ActiveJob.GetComponentInChildren<SedanWash>();
            Require(wash && !wash.Clean && wash.WashCoverage==0,"A fresh car must start dirty.");
            Require(XRController.leftHand==null,"Detach the left controller before simulated wash.");
            var hand=shop.Player.LeftHand;
            var space=hand.parent;
            var controller=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(controller,CommonUsages.LeftHand);
            bool toggle=shop.Player.ToggleGrab;
            try
            {
                shop.Player.ToggleGrab=false;
                var gun=wash.Hook.GetComponentInChildren<WorkshopGrab>();
                Require(gun && wash.Nozzle && !wash.GunHeld,"Gun should be on its wall hook.");
                var hookPosition=gun.transform.position;
                var hookRotation=gun.transform.rotation;
                yield return Pose(controller,space,hookPosition,hookRotation,false,false,.32f);
                yield return Pose(controller,space,hookPosition,hookRotation,true,false,.20f);
                Require(wash.GunHeld && gun.firstInteractorSelecting.transform==hand,"Left grip must select the wash gun.");

                // Sample separate accessible swaths with a real nozzle and squeeze. Body bounds
                // are independent of the dirt mask's completion samples.
                var car=((FirstSedanJob)shop.ActiveJob).Car;
                var vehicle=car.Frame;
                var bake=Resources.Load<AshfordWashGeometry>("AshfordWash");
                int tested=0;
                foreach (var zone in bake.zones)
                    for(int i=0;i<zone.points.Length;i++)
                    {
                        var world=vehicle.TransformPoint(zone.points[i]);
                        var n=vehicle.TransformDirection(zone.outward[i]);
                        bool found=wash.TraceSpray(new Ray(world+n*.42f,-n),out var actual);
                        Require(found && wash.PaintContact(actual) && Vector3.Distance(actual.point,world)<.003f,
                            $"Wash bake ray at {zone.points[i]:F3} expected paint, found {actual.collider?.name} / {Vector3.Distance(actual.point,world):F4} m.");
                        tested++;
                    }
                Require(tested==85,"Expected all 85 independently baked surface samples.");
                var glassNormal=vehicle.TransformDirection(new Vector3(0,.75f,.66f).normalized);
                var clearPane=vehicle.TransformPoint(new Vector3(0,1.23f,.58f));
                var glassRay=new Ray(clearPane+glassNormal*.65f,-glassNormal);
                Require(wash.TraceSpray(glassRay,out var glass) && !wash.PaintContact(glass),
                    "The windscreen must stop the jet before it reaches paint behind the glass.");
                var nozzleOffset=gun.transform.InverseTransformPoint(wash.Nozzle.position);
                var glassAim=Quaternion.LookRotation(glassRay.direction);
                var glassHand=glassRay.origin-glassAim*nozzleOffset;
                yield return Pose(controller,space,glassHand,glassAim,true,false,.12f);
                yield return Pose(controller,space,glassHand,glassAim,true,true,.14f);
                yield return Pose(controller,space,glassHand,glassAim,true,false,.08f);
                Require(wash.WashCoverage==0,"Glass spray credited painted-body coverage.");
                float sign=vehicle.right.x>=0 ? 1 : -1;
                var outward=vehicle.right*sign;
                var sideEye=vehicle.TransformPoint(new Vector3(sign*1.78f,1.14f,1.09f));
                var target=vehicle.TransformPoint(new Vector3(sign*.84f,.73f,.25f));
                var aimLeft=Quaternion.LookRotation(-outward,Vector3.up);
                WorkshopShiftSceneAudit.Render("rinse-before.png",sideEye,target,59);
                for(int i=0;i<8;i++)
                {
                    var origin=target+outward*.64f+vehicle.forward*Mathf.Lerp(-.27f,.26f,i/7f);
                    origin.y=target.y+.04f+.06f*i/7;
                    yield return Pose(controller,space,origin-aimLeft*nozzleOffset,aimLeft,true,true,.071f);
                    if(i==0 || i==3 || i==7)
                        WorkshopShiftSceneAudit.Render($"door-spray-{i}.png",sideEye,target,59);
                }
                yield return Pose(controller,space,hand.position+Vector3.up*.20f,aimLeft,true,false,.045f);
                WorkshopShiftSceneAudit.Render("rinse-stripe.png",sideEye,target,59);
                float partial=wash.WashCoverage;
                string doorName=sign>0?"DoorFR_Panel":"DoorFL_Panel";
                var door=car.Part(doorName).Find("Ashford wash paint: "+doorName).GetComponent<Renderer>();
                var runoff=(Texture2D)door.sharedMaterial.GetTexture("_DoorRunoff");
                var initialFlow=ReadRunoff(runoff);
                Require(initialFlow.x>0 && initialFlow.z==0,"A sweep must loosen mud on the sprayed side only.");
                for(int frame=0;frame<16;frame++)
                {
                    WorkshopShiftSceneAudit.Render($"door-flow-{frame:D2}.png",sideEye,target,59);
                    yield return new WaitForSeconds(.065f);
                    if(frame==3)
                    {
                        var later=ReadRunoff(runoff);
                        Require(later.x>0 && later.x<initialFlow.x && later.y<initialFlow.y-1 && later.z==0,
                            "Released slurry must descend, thin and remain on the sprayed flank.");
                    }
                }
                Require(wash.WashCoverage==partial,"Mud running down the door must not advance the wash objective.");
                var washMap=(Texture3D)door.sharedMaterial.GetTexture("_Rinse");
                var first=ReadWater(washMap);
                yield return new WaitForSeconds(8);
                var settled=ReadWater(washMap);
                Require(first.x>0 && settled.x>0 && settled.x<first.x && settled.y==0 && settled.z==first.z,
                    "Stopped spray must leave slowly drying paint only on the rinsed flank.");
                // Stay between the lift column and the door so the panel remains in view.
                var frontAngle=new Vector3(.47f,.15f,-.56f);
                var backAngle=new Vector3(.47f,.18f,-.12f);
                for(int frame=0;frame<=12;frame++)
                {
                    var offset=Vector3.Lerp(frontAngle,backAngle,frame/12f);
                    WorkshopShiftSceneAudit.Render($"wet-angle-{frame:D2}.png",target+offset,target,75);
                }
                float scale=Time.timeScale;
                try { Time.timeScale=8; yield return new WaitForSeconds(50); }
                finally { Time.timeScale=scale; }
                var dried=ReadWater(washMap);
                Require(dried.x==0 && dried.z==first.z,"Water must dry without restoring any mud.");
                WorkshopShiftSceneAudit.Render("dry-angle-00.png",target+frontAngle,target,75);
                WorkshopShiftSceneAudit.Render("dry-angle-12.png",target+backAngle,target,75);
                var repeat=target+outward*.64f+vehicle.forward*.26f;
                repeat.y=target.y+.10f;
                yield return Pose(controller,space,repeat-aimLeft*nozzleOffset,aimLeft,true,true,.16f);
                var refreshed=ReadWater(washMap);
                Require(refreshed.x>0 && refreshed.y==0 && wash.WashCoverage==partial,
                    "Rewetting an already clean spot must restore the film locally.");
                Debug.Log("Wet paint passed: retained after eight seconds, opposite flank dry, returned to dry paint and rewetted locally.");
                Require(!wash.Clean,"A single stripe must leave mud on the rest of the car.");
                // Sweep independently specified lanes across visible external stampings.
                // Rubber bumpers, wheels, lamps and glass stop the jet without credit.
                foreach (int side in new[]{2,1,3,0})
                {
                    bool flank=side<2;
                    float direction=side==0 || side==3 ? -1 : 1;
                    Vector3 normal=vehicle.TransformDirection(flank?Vector3.right*direction:Vector3.forward*direction);
                    var aim=Quaternion.LookRotation(-normal,Vector3.up);
                    float[] heights=flank?new[]{.39f,.72f,.95f}:side==2?new[]{.608f,.807f,.825f}:new[]{.40f,.72f,.97f};
                    foreach(float height in heights)
                        for(int col=0;col<11;col++)
                        {
                            float along=flank?Mathf.Lerp(-2.06f,1.90f,col/10f):Mathf.Lerp(-.78f,.78f,col/10f);
                            var pos=flank?new Vector3(direction*1.65f,height,along):new Vector3(along,height,direction*2.94f);
                            var palm=vehicle.TransformPoint(pos)-aim*nozzleOffset;
                            if(side==2 && height==heights[0] && col==0)
                            {
                                yield return Pose(controller,space,palm,aim,true,false,.14f);
                                Require(wash.WashCoverage==partial,"Aiming alone washed the body.");
                            }
                            yield return Pose(controller,space,palm,aim,true,true,.077f);
                        }
                    if(side==2) Require(wash.WashCoverage>partial && !wash.Clean,
                        "The front painted header must rinse independently of the rest of the car.");
                }
                Require(!wash.Clean,"The four vertical washes must leave the roof to clean.");
                foreach(var patch in new[]{new Vector3(1.44f,.43f,.95f),new Vector3(-.43f,.55f,1.52f),new Vector3(-1.99f,.19f,1.04f)})
                {
                    int topHits=0;
                    for(int row=-1;row<=1;row++)
                        for(int col=-2;col<=2;col++)
                        {
                            float x=col*.255f;
                            var above=vehicle.TransformPoint(new Vector3(x,patch.z+.45f,patch.x+row*patch.y));
                            if(!wash.TraceSpray(new Ray(above,Vector3.down),out var top) || !wash.PaintContact(top)) continue;
                            var origin=top.point+vehicle.right*((col<0?-1:1)*1.33f-x)+Vector3.up*.56f;
                            var rotation=Quaternion.LookRotation(top.point-origin,Vector3.up);
                            yield return Pose(controller,space,origin-rotation*nozzleOffset,rotation,true,true,.079f);
                            topHits++;
                        }
                    Require(topHits>=12,"Insufficient coverage of the upper Ashford panel at "+patch.x);
                }
                Require(wash.Clean,"Rinsing both sides, bumpers, bonnet, roof and boot did not complete the wash (coverage="+wash.WashCoverage+").");
                yield return Pose(controller,space,hand.position,hand.rotation,false,false,.22f);
                Require(!wash.GunHeld && gun.transform.parent==wash.Hook &&
                    Vector3.Distance(wash.Hook.position,gun.transform.position)<.005f,
                    "Releasing the gun did not return it to the wall hook.");
                yield return new WaitForSeconds(1.4f);
                WorkshopShiftSceneAudit.Render("rinse-finished.png",sideEye,target,59);
                var renderer=car.Part("HoodMoving").Find("Ashford wash paint: HoodMoving").GetComponent<MeshRenderer>();
                Require(renderer.GetComponent<MeshCollider>().sharedMesh==renderer.GetComponent<MeshFilter>().sharedMesh &&
                    renderer.GetComponent<WorkshopToolSurface>(),"Hood road film and tool contact must share the source geometry.");
                WorkshopShiftSceneAudit.Render("clean-sedan.png",vehicle.TransformPoint(new Vector3(-3.4f,2.2f,4.3f)),
                    vehicle.TransformPoint(new Vector3(0,.75f,0)),55);
                Debug.Log("Ashford wash source "+bake.sourceSHA256+": "+tested+" registered painted hits, glass occlusion, seven completed zones.");
                Debug.Log("First sedan wash passed: physical left-hand pickup, local rinse, all four sides, bonnet, roof, boot and wall hook return.");
            }
            finally
            {
                shop.Player.ToggleGrab=toggle;
                if (controller.added) InputSystem.RemoveDevice(controller);
            }
            yield return null;
        }

        static IEnumerator Pose(XRSimulatedController controller,Transform space,Vector3 position,Quaternion rotation,
            bool grip,bool spray,float duration)
        {
            int frames=0;
            float until=Time.realtimeSinceStartup+duration;
            do
            {
                var state=new XRSimulatedControllerState {
                    isTracked=true,trackingState=3,devicePosition=space.InverseTransformPoint(position),
                    deviceRotation=Quaternion.Inverse(space.rotation)*rotation,
                    grip=grip?1:0,trigger=spray?1:0,
                    buttons=(ushort)(grip ? 1 << (int)ControllerButton.GripButton : 0)
                };
                InputSystem.QueueStateEvent(controller,state);
                frames++;
                yield return null;
            } while(frames<4 || Time.realtimeSinceStartup<until);
        }

        // Total sediment, its vertical centroid, and sediment on the opposite flank.
        static Vector3 ReadRunoff(Texture2D texture)
        {
            var data=texture.GetPixelData<Color32>(0);
            int face=data.Length/2;
            float total=0, moment=0, other=0;
            for(int i=0;i<face;i++)
            {
                float amount=data[face+i].r;
                total+=amount;
                moment+=amount*(i/texture.width);
                other+=data[i].r;
            }
            return new Vector3(total,moment/Mathf.Max(1,total),other);
        }

        // Accumulated wetness on either flank, then the number of cleaned mask units.
        static Vector3Int ReadWater(Texture3D map)
        {
            var data=map.GetPixelData<byte>(0);
            var totals=Vector3Int.zero;
            for(int voxel=0;voxel<data.Length/2;voxel++)
            {
                int water=data[voxel*2+1];
                if(voxel%map.width>=map.width/2) totals.x+=water;
                else totals.y+=water;
                totals.z+=data[voxel*2];
            }
            return totals;
        }

        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
#endif
