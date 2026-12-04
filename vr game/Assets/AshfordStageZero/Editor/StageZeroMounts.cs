using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CarRepair;
using CarRepair.Models;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Compare a closed Stage 0 shell to the assembled modular car and the actual first ticket.</summary>
public static class StageZeroMounts
{
    const string ShopScene = "Assets/Scenes/VR game.unity";
    const string LegacyPrefab = "Assets/ModularFleet/Ashford64.prefab";
    const string WashFolder = "Assets/CarRepair/Resources/FirstSedanWashPanels/";
    const string OverlayName = "FirstSedanJob reference markers";
    const string ProposalName = "Stage 0 proposed service mounts";
    static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

    static string Number(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
    static string XYZ(Vector3 v) => Number(v.x) + ", " + Number(v.y) + ", " + Number(v.z);
    static string Mm(float metres) => (metres * 1000).ToString("0.0", CultureInfo.InvariantCulture);
    static Transform Named(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

    public static void Measure(GameObject review, string outputDir)
    {
        var destination = SceneManager.GetActiveScene();
        var source = SceneManager.GetSceneByPath(ShopScene);
        bool opened = !source.isLoaded;
        GameObject gameCar = null;
        GameObject legacy = null;
        try
        {
            if (opened) source = EditorSceneManager.OpenScene(ShopScene, OpenSceneMode.Additive);
            var installed = source.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<ServiceVehicle>(true))
                .First(c => c.gameObject.activeInHierarchy);
            SceneManager.SetActiveScene(destination);
            gameCar = Object.Instantiate(installed.gameObject);
            gameCar.transform.SetPositionAndRotation(installed.transform.position, installed.transform.rotation);
            gameCar.transform.localScale = installed.transform.lossyScale;
            Named(gameCar.transform, "HoodHinge").localRotation = Quaternion.identity;
            legacy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(LegacyPrefab));
            legacy.GetComponent<FleetAssembly>().Show(FleetAssembly.Display.Assembled);
            var oldMarkers = review.transform.Find(OverlayName);
            if (oldMarkers) Object.DestroyImmediate(oldMarkers.gameObject);
            var markers = new GameObject(OverlayName).transform;
            markers.SetParent(review.transform, false);
            var text = new StringBuilder();
            text.AppendLine("# Ashford64 Stage 0 gameplay registration").AppendLine();
            text.AppendLine("Measurements use metres in each vehicle root frame, with +X right, +Y up and +Z toward the grille. The source is the active ServiceVehicle in `" + ShopScene + "`, including nested prefab and scene overrides. The opening ticket's closed hinge pose is applied to a temporary copy. The legacy model is `" + LegacyPrefab + "` in its assembled display. The roots are aligned directly without translating or scaling the car to fit.").AppendLine();
            var model = Surfaces(review.transform);
            var oldModel = Surfaces(legacy.transform);
            WriteHardpoints(text, gameCar.transform, review.transform, legacy.transform, markers, model, oldModel);
            WriteService(text, gameCar.transform, markers, model);
            WriteProposal(text, review.transform, markers, model);
            WriteWash(text, gameCar.transform, model, oldModel);
            Directory.CreateDirectory(outputDir);
            File.WriteAllText(Path.Combine(outputDir, "Gameplay-registration.md"), text.ToString(), new UTF8Encoding(false));
        }
        finally
        {
            if (gameCar) Object.DestroyImmediate(gameCar);
            if (legacy) Object.DestroyImmediate(legacy);
            if (opened && source.isLoaded) EditorSceneManager.CloseScene(source, true);
            if (destination.isLoaded) SceneManager.SetActiveScene(destination);
        }
    }

    static Transform Mark(Transform parent, string name, Vector3 position)
    {
        var mark = new GameObject(name).transform;
        mark.SetParent(parent, false);
        mark.localPosition = position;
        return mark;
    }

    static void WriteHardpoints(StringBuilder text, Transform game, Transform review, Transform legacy,
                                Transform markers, List<Skin> model, List<Skin> oldModel)
    {
        Vector3 G(Transform t) => game.InverseTransformPoint(t.position);
        Vector3 R(string name) => review.InverseTransformPoint(Named(review, "Ref_" + name).position);
        Vector3 O(string path) => legacy.InverseTransformPoint(legacy.GetComponent<FleetAssembly>().Part(path).position);
        var assembly = legacy.GetComponent<FleetAssembly>();
        text.AppendLine("## Wheels and bonnet").AppendLine();
        text.AppendLine("| Point | Gameplay XYZ | Legacy XYZ | Stage 0 XYZ | Stage − gameplay XYZ | Gap to game (mm) | Gap to legacy (mm) |");
        text.AppendLine("|---|---|---|---|---|---:|---:|");
        void Row(string label, Vector3 gamePoint, Vector3 stage, Vector3? old)
        {
            Mark(markers, label, gamePoint);
            text.AppendLine("| " + label + " | " + XYZ(gamePoint) + " | " + (old.HasValue ? XYZ(old.Value) : "No matching datum") +
                " | " + XYZ(stage) + " | " + XYZ(stage-gamePoint) + " | " + Mm(Vector3.Distance(stage,gamePoint)) +
                " | " + (old.HasValue ? Mm(Vector3.Distance(stage,old.Value)) : "—") + " |");
        }
        var wheels = new Vector3[3,4];
        for (int i=0; i<Corners.Length; i++)
        {
            string corner = Corners[i];
            wheels[0,i] = G(Named(game, "WheelSeat_" + corner));
            // The legacy importer reverses L/R part labels relative to the Unity root's X.
            // Select the actual tyre on the same side of the car, as seen in its geometry.
            var legacyTyres = Corners.Select(c=>assembly.Part("Running gear/Wheel "+c+"/Tyre"));
            var tyre = legacyTyres.Select(t=>oldModel.First(s=>s.node==t))
                .Single(s=>Mathf.Sign(s.box.center.x)==Mathf.Sign(wheels[0,i].x) && Mathf.Sign(s.box.center.z)==Mathf.Sign(wheels[0,i].z));
            wheels[1,i] = tyre.box.center;
            wheels[2,i] = R("Wheel" + corner);
            Row("Axle " + corner, wheels[0,i], wheels[2,i], wheels[1,i]);
        }
        var hinge = Named(game, "HoodHinge");
        var latch = game.GetComponentInChildren<HoodLatch>(true).transform;
        Vector3 lip = G(hinge.Find("HoodPanel/Bonnet lift point"));
        Row("Hood hinge pivot", G(hinge), R("HoodHinge"), O("Nose/Bonnet"));

        var oldSkin = oldModel.First(s => s.node == assembly.Part("Nose/Bonnet/Skin"));
        // The old part combines the entire inner pressing into one mesh. The striker runs
        // across the centreline at station t=.905 between the two central bonnet edges.
        var centreline=oldSkin.points.Where(p=>Mathf.Abs(p.x)<.005f).ToArray();
        var strikerStation=Mathf.Lerp(centreline.Min(p=>p.z),centreline.Max(p=>p.z),.905f);
        var inner=oldModel.First(s=>s.node==assembly.Part("Nose/Bonnet/Reinforcements"));
        var feet=inner.points.Where(p=>Mathf.Abs(p.z-strikerStation)<.006f && Mathf.Abs(Mathf.Abs(p.x)-.023f)<.006f).ToArray();
        Vector3? striker=feet.Length==0?(Vector3?)null:new Vector3(0,feet.Min(p=>p.y)+.005f,strikerStation);
        Row("HoodLatch origin vs moving striker", G(latch), R("HoodLatch"), striker);
        var frontVertices = oldSkin.points.Where(p => Mathf.Abs(p.x) < .09f).OrderByDescending(p => p.z);
        Vector3? oldTip = frontVertices.Any() ? (Vector3?)frontVertices.First() : null;
        Row("Central leading-edge lift", lip, R("HoodLift"), oldTip);
        var forward = Vector3.ProjectOnPlane(game.position - latch.position, Vector3.up).normalized;
        var catchBasis = Quaternion.LookRotation(forward);
        var catchWorld = latch.Find("Release lever").GetComponent<Renderer>().bounds.center +
                         catchBasis * new Vector3(-.036f, -.009f, -.009f);
        Mark(markers,"Safety catch finger target",game.InverseTransformPoint(catchWorld));
        text.AppendLine().AppendLine("The gameplay axle locations are WheelSeat origins. The legacy points use tyre mesh bounds centres paired by physical X/Z quadrant. Its serialized Wheel FL/RL labels lie on +X and FR/RR on −X in this Unity prefab. Stage 0 uses its authored hub references. The scene latch origin and physical moving striker are different parts. Proposed fixed latch and player finger targets appear in the service mount table. The legacy latch proxy is the transverse moving striker centre recovered from the inner pressing, at 90.5% of central bonnet length. The legacy lift point is the most forward bonnet skin vertex within 90 mm of the centreline, an edge proxy.").AppendLine();
        text.AppendLine("| Dimension (m) | Gameplay | Legacy | Stage 0 | Stage − gameplay | Stage − legacy |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|");
        void Dimension(string label, Func<int,float> measure)
        {
            float g=measure(0), o=measure(1), s=measure(2);
            text.AppendLine("| "+label+" | "+Number(g)+" | "+Number(o)+" | "+Number(s)+" | "+Number(s-g)+" | "+Number(s-o)+" |");
        }
        Dimension("Wheelbase, axle midpoint Z separation", a => (wheels[a,0].z+wheels[a,1].z-wheels[a,2].z-wheels[a,3].z)*.5f);
        Dimension("Front track", a => wheels[a,1].x-wheels[a,0].x);
        Dimension("Rear track", a => wheels[a,3].x-wheels[a,2].x);
        for (int i=0; i<Corners.Length; i++)
        {
            string prefix="Wheel"+Corners[i]+"_";
            var parts=model.Where(s=>s.node.name.Equals(prefix+"Tire",StringComparison.OrdinalIgnoreCase)).ToArray();
            if (parts.Length==0) continue;
            Bounds total=parts[0].box;
            foreach(var part in parts) total.Encapsulate(part.box);
            text.AppendLine();
            text.AppendLine("Stage 0 "+Corners[i]+" tyre geometry bounds centre ("+XYZ(total.center)+"), centre minus authored hub ("+XYZ(total.center-wheels[2,i])+").");
        }
        Vector3 axis = game.InverseTransformDirection(hinge.parent.TransformDirection(Vector3.right)).normalized;
        Vector3 candidate = (model.First(s=>s.node.name=="Hood_HingeAxisR").box.center-
                             model.First(s=>s.node.name=="Hood_HingeAxisL").box.center).normalized;
        // FleetAssembly.Show applies the vehicle's own world-right direction on the imported bonnet.
        var legacyAxis=legacy.InverseTransformDirection(legacy.right).normalized;
        float LineAngle(Vector3 a,Vector3 b)=>Mathf.Acos(Mathf.Clamp01(Mathf.Abs(Vector3.Dot(a,b))))*Mathf.Rad2Deg;
        var axisMark=Mark(markers,"Hinge axis end 250 mm",G(hinge)+axis*.25f);
        axisMark.localRotation=Quaternion.FromToRotation(Vector3.right,axis);
        float angle=LineAngle(candidate,axis);
        text.AppendLine().AppendLine("FirstSedanJob rotates the closed hinge about its parent's local X. Gameplay axis ("+XYZ(axis)+"), legacy rotation axis ("+XYZ(legacyAxis)+"), Stage 0 line through the two physical pins ("+XYZ(candidate)+"). The unsigned Stage 0 axis difference is "+Number(angle)+"° to gameplay and "+Number(LineAngle(candidate,legacyAxis))+"° to legacy. The ticket releases at 5° and supports the bonnet at 62°.").AppendLine();
        var sourceOpen=Quaternion.AngleAxis(-62,axis)*(lip-G(hinge))+G(hinge);
        // Use vehicle +X for the intended opening sense even when an imported marker frame is reversed.
        if(Vector3.Dot(candidate,axis)<0) candidate=-candidate;
        var stageOpen=Quaternion.AngleAxis(-62,candidate)*(R("HoodLift")-R("HoodHinge"))+R("HoodHinge");
        text.AppendLine("At 62°, the expected gameplay lift is ("+XYZ(sourceOpen)+") and the corresponding rigid Stage 0 lift is ("+XYZ(stageOpen)+"), a "+Mm(Vector3.Distance(stageOpen,sourceOpen))+" mm difference. This evaluates pivot travel only.").AppendLine();
    }

    static void WriteService(StringBuilder text, Transform game, Transform markers, List<Skin> model)
    {
        Bounds B(string name) => Named(game,name).GetComponent<Renderer>().bounds;
        var hood=model.Where(s=>s.node.name.StartsWith("Hood_",StringComparison.OrdinalIgnoreCase)).ToList();
        text.AppendLine("## Repair service targets").AppendLine();
        text.AppendLine("The first ticket builds the listed service points at runtime. The calculations use its actual world-space renderer bounds and vehicle orientation before converting to the vehicle frame. The vertical gap is the upper Stage 0 bonnet surface Y minus target Y at identical X/Z. Positive values put the target beneath the closed bonnet.").AppendLine();
        text.AppendLine("| Gameplay point | Vehicle XYZ (m) | Closed bonnet gap (mm) |").AppendLine("|---|---|---:|");
        void Datum(string label,Vector3 world)
        {
            var p=game.InverseTransformPoint(world);
            Mark(markers,label,p);
            var y=FirstHit(hood,new Vector3(p.x,4,p.z),Vector3.down);
            text.AppendLine("| "+label+" | "+XYZ(p)+" | "+(y.HasValue?Mm(4-y.Value-p.y):"Outside sampled bonnet")+" |");
        }
        var engine=B("CylinderHead");
        var air=B("Air cleaner housing");
        var latch=game.GetComponentInChildren<HoodLatch>(true).transform;
        var inward=Vector3.ProjectOnPlane(engine.center-latch.position,Vector3.up).normalized;
        var frame=Quaternion.LookRotation(Vector3.down,inward);
        var origin=new Vector3(engine.center.x,engine.max.y,engine.min.z);
        var shield=origin+frame*new Vector3(-.065f,-.052f,-.075f);
        Datum("Heat shield seat",shield);
        Datum("Heat shield service nut",shield+frame*(Quaternion.Euler(0,8,0)*(1.35f*new Vector3(.070f,.021f,-.034f))));
        var airSeat=air.center+Vector3.up*(air.extents.y+.014f);
        Datum("Air filter seat",airSeat);
        foreach(var side in new[]{-1,1}) Datum("Airbox clip "+(side<0?"left":"right"),airSeat+frame*(1.68f*new Vector3(side*.057f,-.058f,-.032f)));
        var lamp=B("Headlamp upper tie panel left");
        var socket=game.Find("Engine bay inner panels")?game.TransformPoint(new Vector3(-.465f,.927f,1.956f)):
            lamp.center+frame*new Vector3(-.073f,.094f,0)+Vector3.up*(lamp.extents.y+.013f);
        Datum("Headlamp electrical socket",socket);
        Datum("Loose headlamp plug",socket+frame*new Vector3(-.093f,.013f,0));
        var arm=B("Wiper arm right");
        Datum("Wiper spindle",arm.center+Vector3.right*arm.extents.x*.88f);
        Datum("Wiper blade clip",B("Wiper blade right").center);
        var cover=Named(game,"Mount_ValveCover");
        Datum("Return ticket valve cover seat",cover.position);
        for(int i=1;i<=4;i++) Datum("Return ticket bolt "+i,Named(cover,"Mount_Bolt_0"+i).position);
        text.AppendLine().AppendLine("Stage 0 carries reference empties for these gameplay positions. Seating, wrench clearance, plug travel and wiper sweep require functional parts in the integration stage.").AppendLine();
    }

    static void WriteProposal(StringBuilder text,Transform review,Transform gameplay,List<Skin> model)
    {
        var existing=review.Find(ProposalName);
        if(existing) Object.DestroyImmediate(existing.gameObject);
        var group=Mark(review,ProposalName,Vector3.zero);
        Skin Mesh(string name)=>model.First(s=>s.node.name==name);
        Vector3 Ref(string name)=>review.InverseTransformPoint(Named(review,"Ref_"+name).position);
        Vector3 Game(string name)=>gameplay.Find(name).localPosition;
        text.AppendLine("## Proposed Stage 0 service mounts").AppendLine();
        text.AppendLine("These review empties locate a future mechanism in the new body. Parentage below specifies the intended host when building the mechanism. Offsets and movement envelopes are design proposals in vehicle axes, measured against the current skin.").AppendLine();
        text.AppendLine("| Proposed point | Host / basis | Stage 0 XYZ (m) | Matching gameplay XYZ (m) | Stage − game XYZ (m) | Gap (mm) |");
        text.AppendLine("|---|---|---|---|---|---:|");
        void Place(string name,string basis,Vector3 point,string oldName=null)
        {
            Mark(group,name,point);
            Vector3? old=oldName==null?(Vector3?)null:Game(oldName);
            text.AppendLine("| "+name+" | "+basis+" | "+XYZ(point)+" | "+(old.HasValue?XYZ(old.Value):"—")+" | "+(old.HasValue?XYZ(point-old.Value):"—")+" | "+(old.HasValue?Mm((point-old.Value).magnitude):"—")+" |");
        }

        var striker=Ref("HoodLatch");
        var housing=striker+new Vector3(0,-.012f,.030f);
        var tab=new Vector3(.036f,Mesh("Body_FrontHeader").box.min.y-.045f,Mesh("Body_GrilleHorizontal05").box.max.z+.014f);
        Place("Fixed latch housing","Fixed front header; 12 mm below and 30 mm forward of striker",housing,"HoodLatch origin vs moving striker");
        Place("Safety release finger tab","Fixed housing; projects 14 mm ahead of upper grille blade",tab,"Safety catch finger target");
        Place("Moving striker","Bonnet underside; crossbar centre",striker);
        Place("Moving lift grip","Bonnet; central leading-edge reference",Ref("HoodLift"),"Central leading-edge lift");

        var lens=Mesh("Body_LHeadlightLens0").box.center;
        var socket=lens+new Vector3(0,.060f,-.100f);
        var plug=socket+(Game("Loose headlamp plug")-Game("Headlamp electrical socket"));
        Place("Headlamp socket","Inner left headlamp lens centre; 60 mm up and 100 mm rearward",socket,"Headlamp electrical socket");
        Place("Loose harness plug","Socket; retains the gameplay plug-to-socket offset",plug,"Loose headlamp plug");

        var glass=Mesh("Glass_Windscreen");
        var bottom=glass.points.Where(p=>p.y<glass.box.min.y+.001f)
            .GroupBy(p=>Mathf.RoundToInt(p.x*1000))
            .Select(g=>g.Aggregate(Vector3.zero,(v,p)=>v+p)/g.Count()).OrderBy(p=>p.x).ToArray();
        var spindleGame=Game("Wiper spindle");
        var a=bottom.Last(p=>p.x<=spindleGame.x);
        var b=bottom.First(p=>p.x>=spindleGame.x);
        var toe=Vector3.Lerp(a,b,Mathf.InverseLerp(a.x,b.x,spindleGame.x));
        var spindle=toe+new Vector3(0,.014f,.006f);
        var bladeXZ=spindle+new Vector3(Game("Wiper blade clip").x-spindleGame.x,0,-.070f);
        var rayStart=new Vector3(bladeXZ.x,4,bladeXZ.z);
        var hit=FirstHit(new[]{glass},rayStart,Vector3.down);
        if(!hit.HasValue) throw new InvalidDataException("Proposed wiper clip missed the windscreen mesh");
        var clip=rayStart+Vector3.down*hit.Value+Vector3.up*.007f;
        Place("Wiper spindle","Fixed scuttle at the windscreen toe; 14 mm up and 6 mm forward",spindle,"Wiper spindle");
        Place("Wiper blade clip","Windscreen; 70 mm rearward of spindle and 7 mm above glass",clip,"Wiper blade clip");
        var bonnet=Mesh("Hood_OuterPressing");
        float HoodGap(Vector3 p)
        {
            var d=FirstHit(new[]{bonnet},new Vector3(p.x,4,p.z),Vector3.down);
            if(!d.HasValue) throw new InvalidDataException("Proposed lamp mount missed the bonnet footprint");
            return 4-d.Value-p.y;
        }
        text.AppendLine().AppendLine("Socket and plug sit "+Mm(HoodGap(socket))+" and "+Mm(HoodGap(plug))+" mm below the closed outer bonnet at their respective X/Z positions. Check the final connector body, inner pressing, hand and service tool at the 62° supported pose. The exposed finger tab should travel 25 mm toward the nose before the bonnet lifts. Test the wiper spindle and blade through the full sweep after fitting their brackets.").AppendLine();
    }
    // Transform triangle vertices into the shared vehicle frame before testing rays.
    // The editor mesh API also reads imported FBX meshes with player Read/Write disabled.
    sealed class Skin
    {
        public readonly Transform node;
        public readonly Vector3[] points;
        public readonly int[] triangles;
        public readonly Bounds box;
        public Skin(Transform frame,Transform node,Mesh mesh)
        {
            this.node=node;
            var matrix=frame.worldToLocalMatrix*node.localToWorldMatrix;
            using(var data=MeshUtility.AcquireReadOnlyMeshData(mesh))
            using(var vertices=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp))
            {
                var geometry=data[0];
                geometry.GetVertices(vertices);
                points=new Vector3[vertices.Length];
                var bounds=new Bounds(matrix.MultiplyPoint3x4(vertices[0]),Vector3.zero);
                for(int i=0;i<vertices.Length;i++) { points[i]=matrix.MultiplyPoint3x4(vertices[i]); bounds.Encapsulate(points[i]); }
                box=bounds;
                var all=new List<int>();
                for(int i=0;i<geometry.subMeshCount;i++)
                {
                    var section=geometry.GetSubMesh(i);
                    if(section.topology!=MeshTopology.Triangles) continue;
                    using(var ids=new NativeArray<int>(section.indexCount,Allocator.Temp))
                    { geometry.GetIndices(ids,i); all.AddRange(ids.ToArray()); }
                }
                triangles=all.ToArray();
            }
        }
    }

    static List<Skin> Surfaces(Transform root)
    {
        var result=new List<Skin>();
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var renderer=filter.GetComponent<MeshRenderer>();
            if(renderer && renderer.enabled && filter.sharedMesh && filter.sharedMesh.vertexCount>0)
                result.Add(new Skin(root,filter.transform,filter.sharedMesh));
        }
        return result;
    }

    static float? FirstHit(IEnumerable<Skin> surfaces,Vector3 origin,Vector3 dir)
    {
        float nearest=float.PositiveInfinity;
        var ray=new Ray(origin,dir);
        foreach(var surface in surfaces)
        {
            if(!surface.box.IntersectRay(ray,out float entry) || entry>nearest) continue;
            var ix=surface.triangles; var pts=surface.points;
            for(int i=0;i<ix.Length;i+=3)
            {
                var a=pts[ix[i]];
                var e=pts[ix[i+1]]-a;
                var f=pts[ix[i+2]]-a;
                var normal=Vector3.Cross(dir,f);
                float det=Vector3.Dot(e,normal);
                if(Mathf.Abs(det)<1e-11f) continue;
                var delta=origin-a;
                float u=Vector3.Dot(delta,normal)/det;
                if(u<0 || u>1) continue;
                var q=Vector3.Cross(delta,e);
                float v=Vector3.Dot(dir,q)/det;
                if(v<0 || u+v>1) continue;
                float t=Vector3.Dot(f,q)/det;
                if(t>=0 && t<nearest) nearest=t;
            }
        }
        return float.IsPositiveInfinity(nearest)?(float?)null:nearest;
    }

    static void WriteWash(StringBuilder text, Transform game, List<Skin> model, List<Skin> old)
    {
        text.AppendLine("## Closed wash skins").AppendLine();
        text.AppendLine("A 3 × 3 grid spans the inner 60% of each gameplay panel's projected bounding box. Rays start outside and intersect the actual baked gameplay wash triangles, then the first visible geometry on each comparison car at identical coordinates. Separate roof contact triangles supply the roof. Positive offsets put the comparison skin farther outward. Fractions show paired hits / gameplay hits.").AppendLine();
        text.AppendLine("| Wash panel / probe face | Gameplay hits / 9 | Legacy pairs | Legacy mean / max abs (mm) | Stage 0 pairs | Stage 0 mean / max abs (mm) |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|");
        var groups=new Dictionary<string,List<float>>();
        foreach(var name in new[]{"BodyShell","HoodPanel","Door_FL","Door_FR","Door_RL","Door_RR","TrunkPanel","Roof panel"})
        {
            var t=Named(game,name);
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(WashFolder+name+".asset");
            var contact=t.Find("Tool contact surface");
            if(!mesh && contact && contact.TryGetComponent<MeshCollider>(out var collider)) {mesh=collider.sharedMesh;t=contact;}
            if(!mesh) throw new InvalidDataException("Cannot measure wash mesh "+name);
            var panel=new Skin(game,t,mesh);
            var outward=name.StartsWith("Door_")?(panel.box.center.x<0?Vector3.left:Vector3.right):Vector3.up;
            var directions=name=="BodyShell"?new[]{Vector3.left,Vector3.right,Vector3.forward,Vector3.back}:new[]{outward};
            foreach(var n in directions)
            {
                int a=n.x==0?0:2;
                int b=n.y==0?1:2;
                var offsets=new[]{new List<float>(),new List<float>()};
                int count=0;
                for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++)
                {
                    var origin=panel.box.center+n*5;
                    origin[a]+=panel.box.extents[a]*.60f*i;
                    origin[b]+=panel.box.extents[b]*.60f*j;
                    var reference=FirstHit(new[]{panel},origin,-n);
                    if(!reference.HasValue) continue;
                    count++;
                    void Capture(List<Skin> geometries,List<float> list)
                    {
                        var hit=FirstHit(geometries,origin,-n);
                        if(hit.HasValue) list.Add(reference.Value-hit.Value);
                    }
                    Capture(old,offsets[0]);
                    Capture(model,offsets[1]);
                }
                string family=name=="BodyShell"?"Body shell and fascia":name.StartsWith("Door_")?"Door skins":"Bonnet, roof and boot";
                if(!groups.TryGetValue(family,out var group)) groups.Add(family,group=new List<float>());
                group.AddRange(offsets[1]);
                string Result(List<float> values)=>values.Count==0?"—":Mm(values.Average())+" / "+Mm(values.Max(v=>Mathf.Abs(v)));
                string face=n==Vector3.up?"top":n==Vector3.forward?"front":n==Vector3.back?"rear":n==Vector3.left?"left":"right";
                text.AppendLine("| "+name+" / "+face+" | "+count+" / 9 | "+offsets[0].Count+" / "+count+" | "+Result(offsets[0])+" | "+offsets[1].Count+" / "+count+" | "+Result(offsets[1])+" |");
            }
        }
        text.AppendLine().AppendLine("| Wash rebind group | Paired probes | Stage 0 peak drift (mm) | Replacement contact geometry |");
        text.AppendLine("|---|---:|---:|---|");
        foreach(var g in groups)
        {
            string action=g.Key=="Door skins"?"Bind each removable door independently to its skin and moving transform":
                          g.Key=="Body shell and fascia"?"Build fixed left, right, front and rear contacts from the replacement exterior":
                          "Bake bonnet and boot in the closed pose on their hinges; bind roof contacts to the fixed roof";
            text.AppendLine("| "+g.Key+" | "+g.Value.Count+" | "+(g.Value.Count==0?"—":Mm(g.Value.Max(v=>Mathf.Abs(v))))+" | "+action+" |");
        }
        text.AppendLine().AppendLine("SedanMud loads seven baked meshes by panel name, adds film on active renderers and queries WorkshopToolSurface contacts. Its seven progress zones also depend on roof, bonnet and boot top samples and side/front/rear coverage. A sparse ray grid measures geometric drift, including raised trim or surfaces visible through gaps. It does not exercise spray, materials, handheld access, coverage thresholds or collisions.").AppendLine();
        text.AppendLine("Approved integration basis: keep the 2.680 m Stage 0 wheelbase. On connection to FirstSedanJob, register its wheel seats, fixed latch, moving striker, lift grip and service parts to the proposed mounts above. Re-bake wash overlays and contact meshes from the replacement panels. Verify the 62° grip arc, open-bonnet clearance and wash coverage in gameplay and on the headset after integration.");
    }
}
