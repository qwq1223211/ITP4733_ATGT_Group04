#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    internal static class AshfordCoolingStorageChecks
    {
        [Serializable] sealed class PartSeat {public string group; public float deckGapMm, edgeMarginMm;}
        [Serializable] sealed class Report
        {
            public List<PartSeat> cartParts=new List<PartSeat>();
            public float nearestPartSeparationMm,standToCartMm,standToTrackMm,standToDrainMm;
            public List<float> lowerTankToPadMm=new List<float>();
        }

        static float Gap(Bounds a,Bounds b)
        {
            return new Vector3(Mathf.Max(0,Mathf.Max(a.min.x-b.max.x,b.min.x-a.max.x)),
                Mathf.Max(0,Mathf.Max(a.min.y-b.max.y,b.min.y-a.max.y)),
                Mathf.Max(0,Mathf.Max(a.min.z-b.max.z,b.min.z-a.max.z))).magnitude;
        }

        static float Nearest(Bounds[] a,Bounds[] b) => a.Min(first=>b.Min(second=>Gap(first,second)))*1000;

        static float TankGap(MeshFilter filter,Vector3 point,Vector3 up)
        {
            var start=point-up*.06f;
            float nearest=float.PositiveInfinity;
            using(var read=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh)) {
                var mesh=read[0];
                using(var positions=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp)){
                    mesh.GetVertices(positions);
                    var verts=positions.ToArray();
                    for(int i=0;i<verts.Length;i++)verts[i]=filter.transform.TransformPoint(verts[i]);
                    for(int sub=0;sub<mesh.subMeshCount;sub++){
                        using(var index=new NativeArray<int>(mesh.GetSubMesh(sub).indexCount,Allocator.Temp)){
                            mesh.GetIndices(index,sub);
                            for(int i=0;i<index.Length;i+=3) {
                                Vector3 a=verts[index[i]],e=verts[index[i+1]]-a,f=verts[index[i+2]]-a;
                                var h=Vector3.Cross(up,f);
                                float det=Vector3.Dot(e,h);
                                if(Mathf.Abs(det)<1e-10f)continue;
                                var t=start-a;
                                float u=Vector3.Dot(t,h)/det,v=Vector3.Dot(up,Vector3.Cross(t,e))/det;
                                if(u<0 || v<0 || u+v>1)continue;
                                float d=Vector3.Dot(f,Vector3.Cross(t,e))/det;
                                if(d>=0)nearest=Mathf.Min(nearest,d);
                            }
                        }
                    }
                }
            }
            return (nearest-.06f)*1000;
        }

        internal static void Check(WorkshopShift shop,SedanEngineService service)
        {
            var car=((FirstSedanJob)shop.ActiveJob).Car;
            var deck=shop.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
            var report=new Report();
            var parts=new List<Bounds>();
            foreach(string name in new[]{"RadiatorCap","RadiatorUpperHose","RadiatorLowerHose","RadiatorOverflowHose","RadiatorUpperStays","ShieldNut","HeatShield"}){
                var b=car.Part(name).GetComponent<MeshRenderer>().bounds;
                report.cartParts.Add(new PartSeat{group=name,deckGapMm=(b.min.y-deck.max.y)*1000,
                    edgeMarginMm=Mathf.Min(Mathf.Min(b.min.x-deck.min.x,deck.max.x-b.max.x),
                                           Mathf.Min(b.min.z-deck.min.z,deck.max.z-b.max.z))*1000});
                parts.Add(b);
            }
            report.nearestPartSeparationMm=1000*parts.SelectMany((a,i)=>parts.Skip(i+1).Select(b=>Gap(a,b))).Min();
            var stand=service.Point("Radiator inspection stand");
            var stands=stand.GetComponentsInChildren<MeshRenderer>().Select(r=>r.bounds).ToArray();
            var cart=shop.Cart.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).Select(r=>r.bounds).ToArray();
            var tracks=UnityEngine.Object.FindObjectsOfType<MeshRenderer>().Where(r=>r.name.StartsWith("Wheel track",StringComparison.OrdinalIgnoreCase)).Select(r=>r.bounds).ToArray();
            if(tracks.Length==0)throw new InvalidDataException("No installed wheel tracks to verify against the radiator stand.");
            report.standToTrackMm=Nearest(stands,tracks);report.standToCartMm=Nearest(stands,cart);
            report.standToDrainMm=Nearest(stands,new[]{new Bounds(car.Point(new Vector3(.345f,.755f,1.825f)),Vector3.one*.032f)});
            foreach(var pad in stand.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Rubber saddle")){
                var b=pad.bounds;var p=new Vector3(b.center.x,b.max.y,b.center.z);
                report.lowerTankToPadMm.Add(TankGap(car.Part("Radiator").GetComponent<MeshFilter>(),p,car.Frame.up));
            }
            string json=JsonUtility.ToJson(report,true);
            var dest=Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE");
            if(!string.IsNullOrEmpty(dest))File.WriteAllText(Path.Combine(dest,"Cooling-staging.json"),json);
            if(report.cartParts.Any(p=>Mathf.Abs(p.deckGapMm)>1.5f || p.edgeMarginMm<2) ||
               report.nearestPartSeparationMm<1 || report.standToTrackMm<10 || report.standToCartMm<10 ||
               report.standToDrainMm<100 || report.lowerTankToPadMm.Count!=2 ||
               report.lowerTankToPadMm.Any(mm=>Mathf.Abs(mm)>1.5f))
                throw new InvalidDataException("Cooling storage or stand clearance failed: "+json);
            Debug.Log("Radiator support / cart parking: "+json);
        }
    }
}
#endif
