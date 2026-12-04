using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    // Fit the formed edges to the actual sheet metal once, in the Editor.
    // The player only loads a single mesh with three existing vehicle finishes.
    internal sealed class FirstSedanBodyworkBake
    {
        const string MeshPath="Assets/CarRepair/Models/FirstSedanMouldings.asset";
        const string PrefabPath="Assets/CarRepair/Resources/FirstSedanBodywork.prefab";
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<int>[] faces={new List<int>(),new List<int>(),new List<int>()};
        readonly List<Mesh> snapshots=new List<Mesh>();
        Transform car;
        Vector3 across,along;

        [MenuItem("Tools/CarRepair/Bake first sedan bodywork")]
        public static void Run()
        {
            var template=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CarRepair/Prefabs/ServiceSedan.prefab");
            var model=Object.Instantiate(template);
            var bake=new FirstSedanBodyworkBake { car=model.transform };
            try { bake.Build(); }
            finally
            {
                Object.DestroyImmediate(model);
                foreach(var mesh in bake.snapshots) Object.DestroyImmediate(mesh);
            }
        }

        Renderer Part(string name) => car.GetComponentsInChildren<Renderer>(true).First(r=>r.name==name);
        MeshCollider Contact(SkinnedMeshRenderer part)
        {
            var mesh=new Mesh();
            part.BakeMesh(mesh,false);
            snapshots.Add(mesh);
            var collider=part.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh=mesh;
            Physics.SyncTransforms();
            return collider;
        }
        bool Sample(MeshCollider panel,Vector3 at,Vector3 outwards,out RaycastHit hit)
            => panel.Raycast(new Ray(at+outwards*1.6f,-outwards),out hit,2.3f);

        void Build()
        {
            var body=(SkinnedMeshRenderer)Part("BodyShell");
            var skin=Contact(body);
            Vector3 fl=Part("Wheel_FL").bounds.center;
            across=Vector3.ProjectOnPlane(fl-Part("Wheel_FR").bounds.center,Vector3.up).normalized;
            along=Vector3.ProjectOnPlane(Part("Wheel_RL").bounds.center-fl,Vector3.up).normalized;
            foreach(var corner in new[]{"FL","FR","RL","RR"})
            {
                var wheel=Part("Wheel_"+corner).bounds;
                var side=corner[1]=='L' ? across : -across;
                Arch(skin,wheel,side);
                var door=(SkinnedMeshRenderer)Part("Door_"+corner);
                Door(Contact(door),door.bounds,side);
            }
            var axle=(fl+Part("Wheel_FR").bounds.center)*.5f;
            Chin(skin,axle);
            Grille(axle);
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            bool create=!mesh;
            if(create) mesh=new Mesh();
            else mesh.Clear();
            mesh.name="Rolled arches, door mouldings, bumper lip and inset grille";
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.subMeshCount=faces.Length;
            for(int i=0;i<faces.Length;i++) mesh.SetTriangles(faces[i],i);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            if(create) AssetDatabase.CreateAsset(mesh,MeshPath);
            EditorUtility.SetDirty(mesh);
            var asset=new GameObject("Formed exterior trim");
            try
            {
                asset.AddComponent<MeshFilter>().sharedMesh=mesh;
                Material Finish(string name)=>body.sharedMaterials.First(m=>m.name==name);
                asset.AddComponent<MeshRenderer>().sharedMaterials=new[]{Finish("SedanExterior"),Finish("Intake graphite"),Finish("Satin aluminium")};
                PrefabUtility.SaveAsPrefabAsset(asset,PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log($"Baked sedan mouldings: {vertices.Count} vertices and {faces.Sum(f=>f.Count)/3} triangles.");
            }
            finally { Object.DestroyImmediate(asset); }
        }

        void Arch(MeshCollider skin,Bounds wheel,Vector3 side)
        {
            int previous=-1,sections=0;
            for(int i=0;i<=66;i++)
            {
                float a=Mathf.Lerp(-12,192,i/66f)*Mathf.Deg2Rad;
                var radial=along*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                RaycastHit edge=default;
                bool found=false;
                for(float r=wheel.extents.y+.002f;r<wheel.extents.y+.14f;r+=.003f)
                {
                    if(!Sample(skin,wheel.center+radial*r,side,out edge)) continue;
                    if(Vector3.Dot(edge.point-wheel.center,side)<wheel.extents.x*.45f || Vector3.Dot(edge.normal,side)<.4f) continue;
                    found=true; break;
                }
                if(!found) {previous=-1;continue;}
                int row=vertices.Count;
                float taper=Mathf.SmoothStep(0,1,Mathf.Min(i,66-i)/5f);
                foreach(var q in new[]{new Vector2(-.004f,.001f),new Vector2(0,.009f),new Vector2(.008f,.012f),new Vector2(.027f,.0008f)})
                {
                    var start=edge.point+radial*q.x;
                    if(q.x>0 && Sample(skin,start,side,out var outside) && Vector3.Distance(outside.point,start)<.035f) start=outside.point;
                    Vertex(start+side*(.0007f+q.y*taper),edge.textureCoord);
                }
                Connect(previous,row,side,1,0,0);
                previous=row; sections++;
            }
            if(sections<44) throw new InvalidOperationException("Could not fit the rolled arch to "+wheel.center+" ("+sections+" sections)");
        }

        void Door(MeshCollider skin,Bounds bounds,Vector3 side)
        {
            int previous=-1,sections=0;
            for(int i=0;i<=42;i++)
            {
                float t=i/42f;
                float taper=Mathf.SmoothStep(0,1,Mathf.Min(t,1-t)/.10f);
                float halfLength=Mathf.Abs(along.x)*bounds.extents.x+Mathf.Abs(along.z)*bounds.extents.z;
                var centre=bounds.center+along*(Mathf.Lerp(-.91f,.88f,t)*halfLength)
                    +Vector3.up*(-bounds.extents.y*.60f+.035f*(t-.5f));
                int row=vertices.Count;
                foreach(var q in new[]{new Vector2(-.019f,.001f),new Vector2(-.012f,.010f),new Vector2(.006f,.010f),
                    new Vector2(.009f,.009f),new Vector2(.017f,.001f)})
                {
                    var at=centre+Vector3.up*(q.x*(.25f+.75f*taper));
                    if(!Sample(skin,at,side,out var hit) || Vector3.Dot(hit.normal,side)<.55f) break;
                    Vertex(hit.point+side*(.0008f+q.y*taper),hit.textureCoord);
                }
                if(vertices.Count-row!=5) {Discard(row);previous=-1;continue;}
                Connect(previous,row,side,1,0,2,0);
                previous=row; sections++;
            }
            if(sections<30) throw new InvalidOperationException("Insufficient lower door surface to fit moulding.");
        }

        void Chin(MeshCollider skin,Vector3 axle)
        {
            int previous=-1,sections=0;
            for(int i=0;i<=72;i++)
            {
                float x=Mathf.Lerp(-.82f,.82f,i/72f);
                var at=axle+across*x-along*.6f+Vector3.up*(-.095f+.038f*Mathf.Pow(Mathf.Abs(x)/.82f,3));
                int row=vertices.Count;
                float taper=Mathf.SmoothStep(0,1,Mathf.Min(i,72-i)/6f);
                foreach(var q in new[]{new Vector2(-.015f,.005f),new Vector2(-.011f,.031f),
                    new Vector2(.002f,.031f),new Vector2(.012f,.002f)})
                {
                    if(!Sample(skin,at+Vector3.up*q.x,-along,out var h) || Vector3.Dot(axle-h.point,along)<.48f) break;
                    Vertex(h.point-along*(.0008f+q.y*taper),h.textureCoord);
                }
                if(vertices.Count-row!=4) {Discard(row);previous=-1;continue;}
                Connect(previous,row,-along,1,1,0);
                previous=row;sections++;
            }
            if(sections<40) throw new InvalidOperationException("Insufficient front apron surface to fit lip.");
        }

        void Vertex(Vector3 point,Vector2 tex) { vertices.Add(car.InverseTransformPoint(point)); uv.Add(tex); }
        void Grille(Vector3 axle)
        {
            // Recess the cell walls behind the existing slats, plate carrier and bright surround.
            const float radius=.0235f;
            float pitch=Mathf.Sqrt(3)*radius;
            for(int row=0;row<12;row++)
            {
                float y=-.055f+row*1.5f*radius;
                for(int col=-12;col<=12;col++)
                {
                    float x=(col+(row%2)*.5f)*pitch;
                    float limit=Mathf.Lerp(.407f,.477f,Mathf.Clamp01((y+.055f)/.19f));
                    if(Mathf.Abs(x)>limit) continue;
                    int first=vertices.Count,previous=-1;
                    for(int corner=0;corner<6;corner++)
                    {
                        float a=(30+corner*60)*Mathf.Deg2Rad;
                        int section=vertices.Count;
                        foreach(var profile in new[]{new Vector2(radius,0), new Vector2(radius-.0014f,.001f),new Vector2(radius-.0029f,-.0065f)})
                        {
                            float px=x+profile.x*Mathf.Cos(a),py=y+profile.x*Mathf.Sin(a);
                            float depth=.806f-.025f*(px*px)/(.46f*.46f)+profile.y;
                            Vertex(axle+across*px+Vector3.up*py-along*depth,new Vector2(px,py));
                        }
                        Connect(previous,section,-along,1,1);
                        previous=section;
                    }
                    Connect(previous,first,-along,1,1);
                }
            }
        }
        void Discard(int start) { vertices.RemoveRange(start,vertices.Count-start); uv.RemoveRange(start,uv.Count-start); }
        void Connect(int previous,int current,Vector3 outward,params int[] finishes)
        {
            if(previous<0) return;
            for(int j=0;j<finishes.Length;j++)
            {
                int a=previous+j,b=current+j,c=b+1,d=a+1;
                var dest=faces[finishes[j]];
                bool flip=Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[d]-vertices[a]),car.InverseTransformDirection(outward))<0;
                if(flip) {dest.AddRange(new[]{a,d,b,d,c,b});}
                else {dest.AddRange(new[]{a,b,d,d,b,c});}
            }
        }
    }
}
