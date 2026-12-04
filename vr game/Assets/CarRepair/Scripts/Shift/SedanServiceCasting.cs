using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    internal static class SedanServiceCasting
    {
        // Convex perimeter seen from the nose. The three rings give each stamping a rolled
        // rim, an angled shoulder and a brushed crown under changing view angles.
        internal static Transform Cast(Transform parent,string name,Vector3 pos,Vector2[] edge,
            float depth,float bevel,Color finish,List<Mesh> owned)
        {
            var go=WorkshopProps.Node(parent,name,pos);
            Vector2 center=Vector2.zero;
            foreach(var point in edge) center+=point;
            center/=edge.Length;
            var vertices=new List<Vector3>();
            var indices=new List<int>();
            for(int ring=0;ring<3;ring++)
            {
                for(int i=0;i<edge.Length;i++)
                {
                    var xy=Vector2.Lerp(edge[i],center,ring==2?bevel:ring==1?.02f:0);
                    float z=ring==0?depth*.5f:ring==1?-depth*.14f:-depth*.5f;
                    vertices.Add(new Vector3(xy.x,xy.y,z));
                }
            }
            int n=edge.Length;
            for(int ring=0;ring<2;ring++)
            {
                for(int i=0;i<n;i++)
                {
                    int a=ring*n+i,b=ring*n+(i+1)%n;
                    indices.Add(a); indices.Add(b); indices.Add(b+n);
                    indices.Add(a); indices.Add(b+n); indices.Add(a+n);
                }
            }
            int v=vertices.Count;
            vertices.Add(new Vector3(center.x,center.y,-depth*.5f));
            for(int i=0;i<n;i++) {indices.Add(v); indices.Add(2*n+i); indices.Add(2*n+(i+1)%n);}
            // Ring ordering is clockwise as seen by the player (local X right, Y up).
            var mesh=new Mesh {name=name};
            mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=WorkshopProps.Finish(finish);
            owned.Add(mesh);
            return go.transform;
        }

        internal static Vector2[] RoundedRect(float w,float h,float r)
        {
            var points=new List<Vector2>(20);
            for(int i=0;i<4;i++)
            {
                Vector2 c=new Vector2((i<2?1:-1)*(w*.5f-r),(i==0 || i==3?1:-1)*(h*.5f-r));
                for(int k=0;k<=4;k++)
                {
                    float a=(90f-i*90f-k*22.5f)*Mathf.Deg2Rad;
                    points.Add(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r);
                }
            }
            return points.ToArray();
        }
    }
}

