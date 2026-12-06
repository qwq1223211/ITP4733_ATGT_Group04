using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    // Road film and tool colliders come from exactly the same exterior stampings.
    internal sealed class SedanMud
    {
        const int Width=40, Height=32, Depth=84;
        const float DryingSeconds=48f;
        internal struct SurfaceSample { public byte clean, water; }
        readonly SurfaceSample[] surface=new SurfaceSample[Width*Height*Depth];
        readonly List<GameObject> contacts=new List<GameObject>();
        readonly List<MeshRenderer> films=new List<MeshRenderer>();
        readonly List<MeshCollider> surfaces=new List<MeshCollider>();
        readonly List<Collider> washOnly=new List<Collider>();
        readonly HashSet<Collider> paint=new HashSet<Collider>();
        readonly Dictionary<Collider,Matrix4x4> closedPanel=new Dictionary<Collider,Matrix4x4>();
        readonly List<(MeshRenderer film,Matrix4x4 closed)> movingFilms=new List<(MeshRenderer,Matrix4x4)>();
        readonly MaterialPropertyBlock filmProperties=new MaterialPropertyBlock();
        readonly List<Vector3>[] samples=new List<Vector3>[7];
        readonly List<bool>[] washed=new List<bool>[7];
        readonly int[] counts=new int[7];
        readonly string[] zoneNamesEn=new string[7];
        readonly string[] zoneNamesZh=new string[7];
        readonly Bounds volume;
        readonly Vector3 cell;
        readonly Texture3D texture;
        readonly DoorMudRunoff runoff;
        readonly Material mud;
        float residue=1, dryingRemainder;
        bool hasWater;
        internal bool Clean { get; private set; }
        internal float Coverage { get; private set; }
        internal Bounds Volume => volume;

        internal SedanMud(AshfordServiceCar car)
        {
            var data=Resources.Load<AshfordWashGeometry>("AshfordWash");
            if (!data || data.zones.Length!=7)
                throw new System.InvalidOperationException("The first Ashford requires its seven-zone wash bake.");
            var frame=car.Frame;
            // Keep the world-space runoff volume down to the tyre contact patch.
            var bounds=new Bounds(frame.position,Vector3.zero);
            mud=new Material(Resources.Load<Shader>("SedanWashMud")) {name="Ashford washable road mud"};
            foreach (var panel in data.panels)
            {
                var obj=WorkshopProps.Node(frame,(panel.painted?"Ashford wash paint: ":"Ashford contact: ")+
                    (panel.owner.Length==0?"Fixed":panel.owner),Vector3.zero);
                // Frame-local vertices and car-local pivots are separate. Preserve the
                // closed world transform when binding the actual imported moving part.
                if (panel.owner.Length!=0) obj.transform.SetParent(car.Part(panel.owner),true);
                obj.layer=WorkshopToolSurface.Layer;
                var collider=obj.AddComponent<MeshCollider>();
                collider.sharedMesh=panel.mesh;
                if (panel.washOnly) washOnly.Add(collider);
                else obj.AddComponent<WorkshopToolSurface>();
                contacts.Add(obj);
                surfaces.Add(collider);
                if (!panel.painted) continue;
                paint.Add(collider);
                obj.AddComponent<MeshFilter>().sharedMesh=panel.mesh;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=mud;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                films.Add(renderer);
                filmProperties.SetMatrix("_WorldToClosedPanel",Matrix4x4.identity);
                renderer.SetPropertyBlock(filmProperties);
                if(panel.owner.Length!=0)
                {
                    var closed=obj.transform.localToWorldMatrix;
                    closedPanel.Add(collider,closed);
                    movingFilms.Add((renderer,closed));
                }
                bounds.Encapsulate(renderer.bounds);
            }
            bounds.Expand(.16f);
            volume=bounds;
            cell=new Vector3(bounds.size.x/Width,bounds.size.y/Height,bounds.size.z/Depth);
            texture=new Texture3D(Width,Height,Depth,TextureFormat.RG16,false) {
                name="Ashford rinsed paint",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            SyncTexture();
            runoff=new DoorMudRunoff(bounds);
            mud.SetTexture("_DoorRunoff",runoff.Map);
            mud.SetTexture("_Rinse",texture);
            mud.SetVector("_VolumeMin",bounds.min);
            mud.SetVector("_VolumeInvSize",new Vector3(1/bounds.size.x,1/bounds.size.y,1/bounds.size.z));
            mud.SetTexture("_Deposits",Resources.Load<Texture2D>("WashDeposits"));
            foreach (var name in new[]{"WheelFL","WheelRL"})
            {
                var wheel=car.Part(name).GetComponent<Renderer>().bounds;
                mud.SetVector(name=="WheelFL"?"_FrontArch":"_RearArch",
                    new Vector4(wheel.center.z-volume.min.z,wheel.center.y-volume.min.y,wheel.extents.z,wheel.extents.y));
            }
            Physics.SyncTransforms();
            for (int zone=0;zone<samples.Length;zone++)
            {
                var baked=data.zones[zone];
                samples[zone]=new List<Vector3>(baked.points.Length);
                washed[zone]=new List<bool>(baked.points.Length);
                Vector3 avgPos=Vector3.zero, avgOut=Vector3.zero;
                for (int j=0;j<baked.points.Length;j++)
                {
                    samples[zone].Add(frame.TransformPoint(baked.points[j]));
                    washed[zone].Add(false);
                    avgPos+=baked.points[j];
                    avgOut+=baked.outward[j];
                }
                if(baked.points.Length>0) { avgPos/=baked.points.Length; avgOut/=baked.points.Length; }
                ClassifyZone(avgPos,avgOut,out zoneNamesEn[zone],out zoneNamesZh[zone]);
            }
        }

        static void ClassifyZone(Vector3 localPos,Vector3 localOut,out string en,out string zh)
        {
            if (localOut.y > .55f)
            {
                if (localPos.z > .85f) { en="Hood"; zh="前盖"; return; }
                if (localPos.z < -.90f) { en="Trunk"; zh="车尾盖"; return; }
                en="Roof"; zh="车顶"; return;
            }
            if (localOut.z > .55f) { en="Front"; zh="车头"; return; }
            if (localOut.z < -.55f) { en="Rear"; zh="车尾"; return; }
            if (localOut.x < 0f) { en="Left side"; zh="左侧"; return; }
            en="Right side"; zh="右侧";
        }

        internal string RemainingZonesSummary()
        {
            if (Clean) return "";
            var list = new List<string>(3);
            for (int face = 0; face < samples.Length; face++)
            {
                int needed = NeededFor(face);
                if (counts[face] >= needed) continue;
                string name = WorkshopLocale.Chinese ? zoneNamesZh[face] : zoneNamesEn[face];
                if (!list.Contains(name)) list.Add(name);
                if (list.Count >= 2) break;
            }
            return string.Join(WorkshopLocale.Chinese ? "、" : ", ", list);
        }

        int NeededFor(int face) => Mathf.Max(1, Mathf.CeilToInt(samples[face].Count * .36f));

        internal bool PaintContact(RaycastHit hit) => paint.Contains(hit.collider);

        internal bool Raycast(Ray ray,float range,out RaycastHit hit)
        {
            hit=default;
            bool found=false;
            foreach (var surface in surfaces)
            {
                if (!surface || !surface.enabled || !surface.Raycast(ray,out var candidate,range)) continue;
                if (found && candidate.distance>=hit.distance) continue;
                hit=candidate;
                range=candidate.distance;
                found=true;
            }
            return found;
        }

        internal void Rinse(RaycastHit contact,float radius)
        {
            Vector3 point=contact.point, normal=contact.normal;
            if(closedPanel.TryGetValue(contact.collider,out var closed))
            {
                var toClosed=closed*contact.collider.transform.worldToLocalMatrix;
                point=toClosed.MultiplyPoint3x4(point);
                normal=toClosed.MultiplyVector(normal).normalized;
            }
            if(!Clean && Mathf.Abs(normal.x)>.63f && Mathf.Abs(point.x-volume.center.x)>volume.extents.x*.68f)
                runoff.Loosen(point,radius,surface,Width,Height,Depth,cell);
            Vector3 p = point - volume.min;
            int Axis(float distance,float spacing,int size) => Mathf.Clamp(Mathf.FloorToInt(distance/spacing),0,size-1);
            int x0 = Axis(p.x-radius,cell.x,Width), x1 = Axis(p.x+radius,cell.x,Width);
            int y0 = Axis(p.y-radius,cell.y,Height), y1 = Axis(p.y+radius,cell.y,Height);
            int z0 = Axis(p.z-radius,cell.z,Depth), z1 = Axis(p.z+radius,cell.z,Depth);
            float radiusSquared=radius*radius;
            bool changed = false;
            for (int z=z0; z<=z1; z++)
                for (int y=y0; y<=y1; y++)
                    for (int x=x0; x<=x1; x++)
                    {
                        var center = new Vector3((x+.5f)*cell.x,(y+.5f)*cell.y,(z+.5f)*cell.z);
                        byte value = RinseValue(p-center,radiusSquared);
                        int index = x + Width*(y + Height*z);
                        if (value <= surface[index].water) continue;
                        surface[index].water = value;
                        if(value>surface[index].clean) surface[index].clean=value;
                        changed = true;
                    }
            if (changed) { hasWater=true; SyncTexture(); }
            if (Clean) return;
            float covered = 0;
            int completedFaces = 0;
            for (int face=0; face<samples.Length; face++)
            {
                var targets = samples[face];
                for (int i=0; i<targets.Count; i++)
                    if (!washed[face][i] && (point-targets[i]).sqrMagnitude < radiusSquared*1.22f)
                    {
                        washed[face][i] = true;
                        counts[face]++;
                    }
                int needed = NeededFor(face);
                covered += Mathf.Clamp01((float)counts[face]/needed);
                if (counts[face]>=needed) completedFaces++;
            }
            Coverage = covered / samples.Length;
            Clean = completedFaces == samples.Length || (completedFaces >= 6 && Coverage >= .86f);
            if (Clean)
            {
                Coverage = 1f;
                // Flush any tiny unhit mud specks so the completed car gleams spotless.
                for (int i = 0; i < surface.Length; i++) surface[i].clean = 255;
                SyncTexture();
            }
        }

        internal static byte RinseValue(Vector3 offset,float radiusSquared)
        {
            float fade=Mathf.Clamp01((1-offset.sqrMagnitude/radiusSquared)*3.4f);
            return (byte)Mathf.RoundToInt(255*fade);
        }

        void SyncTexture()
        {
            texture.SetPixelData(surface,0);
            texture.Apply(false,false);
        }

        internal void DryPaint(float dt)
        {
            if(!hasWater) return;
            dryingRemainder+=dt*255f/DryingSeconds;
            if(dryingRemainder<2) return;
            int loss=Mathf.FloorToInt(dryingRemainder);
            dryingRemainder-=loss;
            hasWater=false;
            for(int i=0;i<surface.Length;i++)
            {
                int left=surface[i].water-loss;
                surface[i].water=(byte)Mathf.Max(0,left);
                hasWater|=left>0;
            }
            SyncTexture();
        }

        internal void UpdateRunoff(float dt)
        {
            foreach(var panel in movingFilms)
                if(panel.film.transform.hasChanged)
                {
                    filmProperties.SetMatrix("_WorldToClosedPanel",panel.closed*panel.film.transform.worldToLocalMatrix);
                    panel.film.SetPropertyBlock(filmProperties);
                    panel.film.transform.hasChanged=false;
                }
            runoff.Advance(dt);
            if (!Clean || residue<=.035f) return;
            // Once all large deposits have been rinsed, thin slurry drains away.
            // Paint still hit by the jet stays immediately and locally clean.
            residue=Mathf.MoveTowards(residue,.035f,dt*.78f);
            mud.SetFloat("_Residue",residue);
        }

        internal void Show(bool visible)
        {
            foreach (var film in films) if (film) film.enabled=visible;
            foreach (var collider in washOnly) if (collider) collider.enabled=visible;
        }

        internal void Dispose()
        {
            Show(false);
            foreach (var contact in contacts) if (contact) { contact.SetActive(false); Object.Destroy(contact); }
            Object.Destroy(texture);
            Object.Destroy(runoff.Map);
            Object.Destroy(mud);
        }
    }
}
