using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    public static class FleetVehiclePrefabBake
    {
        const string Folder="Assets/CarRepair/Prefabs/Vehicles";
        const string Finishes=Folder+"/Materials";
        const string ResourceFolder="Assets/CarRepair/Resources/";

        [MenuItem("Tools/CarRepair/Bake showroom vehicle prefabs")]
        public static void Bake()
        {
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/CarRepair/Prefabs","Vehicles");
            if(!AssetDatabase.IsValidFolder(Finishes)) AssetDatabase.CreateFolder(Folder,"Materials");
            var library=AssetDatabase.LoadAssetAtPath<FleetVehicleLibrary>(ResourceFolder+"WorkshopFleet.asset");
            if(!library) {library=ScriptableObject.CreateInstance<FleetVehicleLibrary>();AssetDatabase.CreateAsset(library,ResourceFolder+"WorkshopFleet.asset");}
            library.firstSedan=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AshfordStageFour/Ashford64-Stage4.prefab");
            if(!library.firstSedan) throw new InvalidOperationException("The sealed Ashford64 prefab is missing.");
            var wheel=Model("CourierServiceWheel");
            try
            {
                library.loadedTyre=LoadedShape(wheel);
                library.roundTyre=wheel.GetComponentInChildren<MeshFilter>().sharedMesh;
                var wheelPrefab=Save(wheel);
                var van=Model("CourierVan");
                try
                {
                    var rear=(GameObject)PrefabUtility.InstantiatePrefab(wheelPrefab,van.transform);
                    rear.name="Right rear wheel";
                    rear.transform.localPosition=new Vector3(.88f,.36f,-1.25f);
                    library.van=Salvage(Save(van),library);
                }
                finally {Object.DestroyImmediate(van);}
            }
            finally {Object.DestroyImmediate(wheel);}
            var hatch=Model("MarlinHatch");
            try {library.hatchback=Salvage(Save(hatch),library);}
            finally {Object.DestroyImmediate(hatch);}
            var currentSedan=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"/ServiceSedan_Salvage.prefab");
            if(currentSedan && currentSedan.transform.Find("Workshop Body mouldings")) InstallSedan(currentSedan);
            else BakeSedan();
            WorkshopFleetArt.Install();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            foreach(string model in new[]{"ServiceSedan","MarlinHatch","CourierVan"})
            {
                var path=Folder+"/"+model+"_Salvage.prefab";
                var variant=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var source=PrefabUtility.GetCorrespondingObjectFromSource(variant);
                if(PrefabUtility.GetPrefabAssetType(variant)!=PrefabAssetType.Variant || !source || source.name!=model)
                    throw new InvalidOperationException("Wrong vehicle variant source: "+path);
            }
            var installed=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CarRepair/Prefabs/Shop/ShopShell.prefab")
                .GetComponentInChildren<ServiceVehicle>(true);
            if(!installed.transform.Find("Formed exterior trim")) throw new InvalidOperationException("Missing sedan arrival trim in the workshop.");
        }

        static void BakeSedan()
        {
            var sedan=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CarRepair/Prefabs/ServiceSedan.prefab");
            var arrival=(GameObject)PrefabUtility.InstantiatePrefab(sedan);
            try
            {
                arrival.name="ServiceSedan_Salvage";
                var trim=AssetDatabase.LoadAssetAtPath<GameObject>(ResourceFolder+"FirstSedanBodywork.prefab");
                var moulding=(GameObject)PrefabUtility.InstantiatePrefab(trim,arrival.transform);
                moulding.name="Formed exterior trim";
                PrefabUtility.RecordPrefabInstancePropertyModifications(moulding);
                var condition=new SerializedObject(arrival.GetComponent<ServiceVehicle>());
                condition.FindProperty("hoodDent").floatValue=28f;
                condition.ApplyModifiedPropertiesWithoutUndo();
                var hood=arrival.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r=>r.name=="HoodPanel");
                for(int i=0;i<hood.sharedMesh.blendShapeCount;i++)
                    if(hood.sharedMesh.GetBlendShapeName(i).EndsWith("SalvageDamage",StringComparison.Ordinal))
                        hood.SetBlendShapeWeight(i,28f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(hood);
                InstallSedan(Save(arrival));
            }
            finally {Object.DestroyImmediate(arrival);}
        }

        static void InstallSedan(GameObject variant)
        {
            const string path="Assets/CarRepair/Prefabs/Shop/ShopShell.prefab";
            using(var contents=new PrefabUtility.EditPrefabContentsScope(path))
            {
                var vehicle=contents.prefabContentsRoot.GetComponentInChildren<ServiceVehicle>(true).gameObject;
                if(PrefabUtility.GetCorrespondingObjectFromSource(vehicle)==variant) return;
                PrefabUtility.ReplacePrefabAssetOfPrefabInstance(vehicle,variant,
                    new PrefabReplacingSettings { objectMatchMode=ObjectMatchMode.ByHierarchy },
                    InteractionMode.AutomatedAction);
            }
        }

        static GameObject Save(GameObject root)
        {
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Folder+"/"+root.name+".prefab",out bool ok);
            if(!ok) throw new IOException("Could not save "+root.name);
            return prefab;
        }
        static GameObject Salvage(GameObject original,FleetVehicleLibrary library)
        {
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(original);
            try
            {
                bool van=original.name=="CourierVan";
                instance.name=original.name+"_Salvage";
                var filter=instance.GetComponentsInChildren<MeshFilter>().First(f=>f.name==original.name+" bodywork");
                var mesh=Object.Instantiate(filter.sharedMesh);
                var vertices=mesh.vertices;
                var local=instance.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var inverse=local.inverse;
                Vector3 centre=van ? new Vector3(.875f,.87f,-.71f) : new Vector3(.79f,.76f,1.10f);
                for(int i=0;i<vertices.Length;i++)
                {
                    var v=local.MultiplyPoint3x4(vertices[i]);var d=v-centre;
                    if(v.x<centre.x-.095f) continue;
                    float yz=d.y+(van?.15f:-.20f)*d.z;
                    float envelope=d.z*d.z/(van?.30f:.16f)+yz*yz/.043f;
                    if(envelope>=1) continue;
                    v.x-=(van?.050f:.037f)*(1-envelope)*(1-envelope)*Mathf.InverseLerp(centre.x-.095f,centre.x-.035f,v.x);
                    vertices[i]=inverse.MultiplyPoint3x4(v);
                }
                ApplyDonorPanel(mesh,filter.GetComponent<MeshRenderer>(),local,van);
                mesh.vertices=vertices;mesh.RecalculateBounds();
                string path=Folder+"/"+instance.name+".asset";
                var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(old){EditorUtility.CopySerialized(mesh,old);Object.DestroyImmediate(mesh);mesh=old;}
                else AssetDatabase.CreateAsset(mesh,path);
                filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                Scrapes(instance,filter,centre,van);
                if(van)
                {
                    var tyre=instance.transform.Find("Right rear wheel").GetComponentInChildren<MeshFilter>();
                    tyre.sharedMesh=library.loadedTyre;PrefabUtility.RecordPrefabInstancePropertyModifications(tyre);
                }
                return Save(instance);
            }
            finally {Object.DestroyImmediate(instance);}
        }

        // Trace connected painted faces so that the donor finish stops at a real panel seam.
        static void ApplyDonorPanel(Mesh mesh,MeshRenderer renderer,Matrix4x4 toCar,bool van)
        {
            var materials=renderer.sharedMaterials.ToList();
            int paint=materials.FindIndex(m=>m.name.StartsWith(van?"cream_":"lagoon_",StringComparison.Ordinal));
            var triangles=mesh.GetTriangles(paint);
            var points=mesh.vertices.Select(toCar.MultiplyPoint3x4).ToArray();
            var facesAt=new Dictionary<Vector3Int,List<int>>();
            var keys=points.Select(v=>Vector3Int.RoundToInt(v*10000f)).ToArray();
            for(int t=0;t<triangles.Length;t++)
            {
                var k=keys[triangles[t]];
                if(!facesAt.TryGetValue(k,out var faces)) facesAt[k]=faces=new List<int>();
                faces.Add(t/3);
            }
            var seen=new bool[triangles.Length/3];
            var retained=new List<int>(); var replaced=new List<int>();
            var queue=new Queue<int>(); var island=new List<int>();
            for(int face=0;face<seen.Length;face++)
            {
                if(seen[face]) continue;
                seen[face]=true; queue.Enqueue(face); island.Clear();
                var bounds=new Bounds(points[triangles[face*3]],Vector3.zero);
                while(queue.Count>0)
                {
                    int next=queue.Dequeue();
                    for(int j=0;j<3;j++)
                    {
                        int vertex=triangles[next*3+j];
                        island.Add(vertex); bounds.Encapsulate(points[vertex]);
                        foreach(int other in facesAt[keys[vertex]])
                            if(!seen[other]) {seen[other]=true;queue.Enqueue(other);}
                    }
                }
                bool donor=van ? bounds.min.x>=-.001f && bounds.max.z<-2.05f && bounds.size.y>.95f :
                    bounds.min.z>.82f && bounds.max.z>1.72f && bounds.size.x>1.30f;
                (donor ? replaced : retained).AddRange(island);
            }
            if(replaced.Count==0) throw new InvalidOperationException("Could not locate donor panel on "+renderer.name);
            mesh.SetTriangles(retained,paint);
            int slot=mesh.subMeshCount++;
            mesh.SetTriangles(replaced,slot);
            string path=Finishes+"/"+(van?"Faded slate door":"Grey primer bonnet")+".mat";
            var finish=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!finish)
            {
                finish=new Material(materials[paint]);
                finish.color=van ? new Color32(110,132,135,255) : new Color32(101,104,103,255);
                finish.SetFloat("_Smoothness",.17f);
                AssetDatabase.CreateAsset(finish,path);
            }
            materials.Add(finish); renderer.sharedMaterials=materials.ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        static void Scrapes(GameObject car,MeshFilter filter,Vector3 centre,bool van)
        {
            // Sample the actual deformed panel, with a world-space collider to handle the mirrored FBX basis.
            var holder=new GameObject("Panel fitting surface");
            var surface=Object.Instantiate(filter.sharedMesh);
            bool previousBackfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                var points=surface.vertices;
                for(int i=0;i<points.Length;i++) points[i]=filter.transform.TransformPoint(points[i]);
                surface.vertices=points;surface.RecalculateBounds();
                var contact=holder.AddComponent<MeshCollider>();contact.sharedMesh=surface;
                Physics.SyncTransforms();
                var v=new System.Collections.Generic.List<Vector3>();
                var indices=new System.Collections.Generic.List<int>();
                for(int stripe=0;stripe<4;stripe++)
                {
                    int prev=-1;
                    for(int j=0;j<=16;j++)
                    {
                        float t=j/16f;
                        float length=(van?.69f:.37f)*(1-.14f*stripe);
                        var at=centre+Vector3.forward*((t-.5f)*length+stripe*.018f)+Vector3.up*
                            ((t-.5f)*(van?.07f:-.11f)+stripe*.016f+.003f*Mathf.Sin(t*9+stripe));
                        if(!contact.Raycast(new Ray(at+Vector3.right,Vector3.left),out var h,1.35f) || Mathf.Abs(h.point.x-centre.x)>.12f){prev=-1;continue;}
                        float width=(.0014f+.0045f*Mathf.Sin(t*Mathf.PI))*(stripe==0?1:.48f);
                        var point=h.point+Vector3.right*.0028f;
                        int k=v.Count;
                        v.Add(point-Vector3.up*width);v.Add(point+Vector3.up*width);
                        if(prev>=0) indices.AddRange(new[]{prev,prev+1,k,k,prev+1,k+1});
                        prev=k;
                    }
                }
                if(indices.Count<30) throw new InvalidOperationException("No exterior surface for "+car.name+" scuffs");
                var scratches=new Mesh {name=car.name+" exposed primer"};
                scratches.SetVertices(v);scratches.SetTriangles(indices,0);scratches.RecalculateNormals();
                var path=Folder+"/"+car.name+"Scuffs.asset";
                var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(old){EditorUtility.CopySerialized(scratches,old);Object.DestroyImmediate(scratches);scratches=old;}
                else AssetDatabase.CreateAsset(scratches,path);
                var part=WorkshopProps.Node(car.transform,"Exposed primer",Vector3.zero);
                part.AddComponent<MeshFilter>().sharedMesh=scratches;
                const string finishPath=Finishes+"/Exposed primer.mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(finishPath);
                if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Lit")) {color=new Color32(160,146,125,255)};mat.SetFloat("_Smoothness",.19f);AssetDatabase.CreateAsset(mat,finishPath);}
                part.AddComponent<MeshRenderer>().sharedMaterial=mat;
            }
            finally {Physics.queriesHitBackfaces=previousBackfaces;Object.DestroyImmediate(holder);Object.DestroyImmediate(surface);}
        }
        static GameObject Model(string name)
        {
            var root=new GameObject(name);
            var frame=WorkshopProps.Node(root.transform,"Vehicle metre frame",Vector3.zero).transform;
            var basis=WorkshopProps.Node(frame,"Imported vehicle basis",Vector3.zero).transform;
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(ResourceFolder+"ShiftVehicles/"+name+".fbx");
            var model=((GameObject)PrefabUtility.InstantiatePrefab(source,basis)).transform;
            var nose=basis.InverseTransformPoint(model.Find("DatumNose").position);
            var up=basis.InverseTransformPoint(model.Find("DatumUp").position);
            basis.localRotation=Quaternion.Inverse(Quaternion.LookRotation(nose,up));
            float metre=1/nose.magnitude;
            float side=frame.InverseTransformPoint(model.Find("DatumSide").position).x;
            frame.localScale=new Vector3(Mathf.Sign(side)*metre,metre,metre);
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterials=renderer.sharedMaterials.Select(Finish).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            return root;
        }
        static Material Finish(Material original)
        {
            var name=original.name;
            int split=name.LastIndexOf('_');
            if(split<0 || split+7>name.Length || !ColorUtility.TryParseHtmlString("#"+name.Substring(split+1,6),out var color)) return original;
            string path=Finishes+"/"+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat) return mat;
            mat=new Material(Shader.Find("Universal Render Pipeline/Lit")) {name=name,color=color};
            mat.SetFloat("_Smoothness",.34f);
            AssetDatabase.CreateAsset(mat,path);
            return mat;
        }

        static Mesh LoadedShape(GameObject wheel)
        {
            var filter=wheel.GetComponentInChildren<MeshFilter>();
            var source=filter.sharedMesh;
            var mesh=Object.Instantiate(source);
            mesh.name="Loaded low pressure tyre";
            var vertices=mesh.vertices;
            var toWheel=wheel.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var toMesh=toWheel.inverse;
            for(int i=0;i<vertices.Length;i++)
            {
                var v=toWheel.MultiplyPoint3x4(vertices[i]);
                float radial=Mathf.Sqrt(v.y*v.y+v.z*v.z);
                float sidewall=Mathf.InverseLerp(.235f,.305f,radial);
                float load=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.17f,-.32f,v.y))*sidewall;
                if(load<=0) continue;
                v.x+=Mathf.Clamp(v.x/.085f,-1,1)*.033f*load;
                v.y=Mathf.Max(-.362f,v.y-.041f*load);
                vertices[i]=toMesh.MultiplyPoint3x4(v);
            }
            mesh.vertices=vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var path=Folder+"/LoadedTyre.asset";
            var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!old) {AssetDatabase.CreateAsset(mesh,path);return mesh;}
            EditorUtility.CopySerialized(mesh,old);EditorUtility.SetDirty(old);Object.DestroyImmediate(mesh);return old;
        }
    }
}

