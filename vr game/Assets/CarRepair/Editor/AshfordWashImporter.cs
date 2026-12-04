using System;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair.Editor
{
    // Blender writes vehicle-frame floats directly. Unity imports immutable native
    // meshes, including their Physics cooking inputs, for Editor and built players.
    [ScriptedImporter(2, "ashfordwash")]
    public sealed class AshfordWashImporter : ScriptedImporter
    {
        static Vector3 Vector(BinaryReader reader) =>
            new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());

        public override void OnImportAsset(AssetImportContext context)
        {
            using var reader = new BinaryReader(File.OpenRead(context.assetPath));
            if (Encoding.ASCII.GetString(reader.ReadBytes(4))!="AW01")
                throw new InvalidDataException("Unrecognized Ashford wash geometry.");
            var data=ScriptableObject.CreateInstance<AshfordWashGeometry>();
            data.name="AshfordWash";
            data.sourceSHA256=BitConverter.ToString(reader.ReadBytes(32)).Replace("-","").ToLowerInvariant();
            data.panels=new AshfordWashGeometry.Panel[reader.ReadInt32()];
            for (int i=0;i<data.panels.Length;i++)
            {
                string key=Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                bool washOnly=key.StartsWith("!",StringComparison.Ordinal);
                bool painted=!washOnly && !key.StartsWith("#",StringComparison.Ordinal);
                string owner=painted?key:key.Substring(1);
                var positions=new Vector3[reader.ReadInt32()];
                var normals=new Vector3[positions.Length];
                for (int j=0;j<positions.Length;j++)
                {
                    positions[j]=Vector(reader);
                    normals[j]=Vector(reader);
                }
                var indices=new int[reader.ReadInt32()];
                for (int j=0;j<indices.Length;j++) indices[j]=reader.ReadInt32();
                string name=(painted?"Paint":washOnly?"Wash blocker":"Tool shell")+" "+(owner.Length==0?"Fixed":owner);
                var mesh=new Mesh {name=name,indexFormat=positions.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.vertices=positions;
                mesh.normals=normals;
                mesh.triangles=indices;
                mesh.RecalculateBounds();
                data.panels[i]=new AshfordWashGeometry.Panel {owner=owner,painted=painted,washOnly=washOnly,mesh=mesh};
                context.AddObjectToAsset(name,mesh);
            }
            data.zones=new AshfordWashGeometry.Zone[7];
            for (int i=0;i<data.zones.Length;i++)
            {
                int count=reader.ReadInt32();
                if (count<1) throw new InvalidDataException("Missing wash targets in zone "+i);
                var zone=new AshfordWashGeometry.Zone {points=new Vector3[count],outward=new Vector3[count]};
                for (int j=0;j<count;j++)
                {
                    zone.points[j]=Vector(reader);
                    zone.outward[j]=Vector(reader);
                }
                data.zones[i]=zone;
            }
            if (reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidDataException("Unexpected wash payload.");
            context.AddObjectToAsset("AshfordWash",data);
            context.SetMainObject(data);
        }
    }
}
