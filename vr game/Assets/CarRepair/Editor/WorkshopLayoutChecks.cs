using System;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CarRepair.Editor
{
    internal static class WorkshopLayoutChecks
    {
        // Batch entry point. The second refresh must preserve serialized asset identity as well as counts.
        public static void VerifyEnvironment()
        {
            var path=AssetDatabase.GUIDToAssetPath("070e6699c95dc7145b948a38194af5f1");
            global::ModernWorkshop.RefreshEnvironment();
            var first=System.IO.File.ReadAllBytes(path);
            global::ModernWorkshop.RefreshEnvironment();
            if (!first.SequenceEqual(System.IO.File.ReadAllBytes(path)))
                throw new InvalidOperationException("Consecutive environment refreshes changed the prefab.");
            EditorSceneManager.OpenScene(global::ModernWorkshop.ScenePath);
            var props=GameObject.Find("05_Props").transform;
            var desk=props.Find("ServiceDesk");
            var bench=props.Find("Workbench");
            var cart=props.Find("CarBay/Repair parts cart");
            var lift=props.Find("CarBay/VehicleLift");
            foreach(var name in new[]{"SupplyReturn","AirService","West stock cabinet","PartsCabinet"})
                if (props.Cast<Transform>().Count(t=>t.name==name)!=1)
                    throw new InvalidOperationException("Missing or duplicate "+name);
            if (!cart.Find("CartHardware") || Mathf.Abs(cart.Find("Counter").GetComponent<Collider>().bounds.max.y-.82f)>.002f)
                throw new InvalidOperationException("Cart hardware or working height is incorrect.");
            if (!desk.Find("Ticket/Work order").GetComponent<TextMeshPro>().text.Contains("SERVICE DESK") ||
                Vector3.Dot(desk.forward,Vector3.back)<.99f || Vector3.Dot(bench.forward,Vector3.right)<.99f)
                throw new InvalidOperationException("Station orientation or desk screen is incorrect.");
            var station=new SerializedObject(props.Find("CarBay").GetComponent<RepairWorkstation>());
            foreach(string binding in new[]{"spare","partsBench","coverSocket","discardTray"})
                if (!station.FindProperty(binding).objectReferenceValue) throw new InvalidOperationException("Missing "+binding);

            Physics.SyncTransforms();
            var savedCounter=cart.Find("Counter").GetComponent<Collider>().bounds;
            Gap(savedCounter,desk.GetComponent<Collider>().bounds,.035f,"Parked cart against service desk");
            var fixedEquipment=props.Cast<Transform>().Where(t=>t.name!="CarBay")
                .SelectMany(t=>t.GetComponents<Collider>()).Where(c=>c.enabled && !c.isTrigger).ToArray();
            var uprights=lift.parent.Cast<Transform>().Where(t=>t.name.StartsWith("Mast collision "))
                .Select(t=>t.GetComponent<Collider>());
            var tracks=lift.GetComponentsInChildren<Collider>().Where(c=>c.name.StartsWith("Wheel track"));
            float clearance=float.PositiveInfinity;
            foreach(var structure in uprights.Concat(tracks))
                foreach(var other in fixedEquipment) {
                    Bounds a=structure.bounds,b=other.bounds;
                    float x=Mathf.Max(0,Mathf.Max(a.min.x-b.max.x,b.min.x-a.max.x));
                    float z=Mathf.Max(0,Mathf.Max(a.min.z-b.max.z,b.min.z-a.max.z));
                    clearance=Mathf.Min(clearance,Mathf.Sqrt(x*x+z*z));
                }
            var arch=props.parent.Find("00_Architecture");
            var left=arch.Find("Entrance pier -1").GetComponent<Collider>().bounds;
            var right=arch.Find("Entrance pier 1").GetComponent<Collider>().bounds;
            var opening=props.parent.Find("01_Openings");
            float aisle=Mathf.Min(right.min.x,opening.Find("Door guide 1").GetComponent<Collider>().bounds.min.x)-
                Mathf.Max(left.max.x,opening.Find("Door guide -1").GetComponent<Collider>().bounds.max.x);
            float entryZ=left.max.z;
            float carApproachZ=tracks.Min(c=>c.bounds.min.z);
            float centeredWidth=aisle;
            foreach (var obstacle in fixedEquipment.Select(c=>c.bounds).Append(savedCounter))
            {
                if (obstacle.max.z<entryZ || obstacle.min.z>carApproachZ) continue;
                float sideGap=Mathf.Max(obstacle.min.x,-obstacle.max.x);
                centeredWidth=Mathf.Min(centeredWidth,2*Mathf.Max(0,sideGap));
            }
            if (centeredWidth<1.5f || clearance<1.2f || float.IsInfinity(clearance))
                throw new InvalidOperationException($"Insufficient clearances: entry {aisle:F2} m, fixed bay aisle {clearance:F2} m.");
            Debug.Log($"Workshop environment verified: identical refreshes, retained bindings, door {aisle:F2} m, centered entry route {centeredWidth:F2} m, fixed bay aisle {clearance:F2} m.");
            global::ShopPreviewRenderer.RenderAll();
        }
        static Transform Find(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
        }

        static void Gap(Bounds a, Bounds b, float minimum, string label)
        {
            // Signed free space on the best separating axis, in world metres.
            float x = Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x);
            float y = Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y);
            float z = Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z);
            float gap = Mathf.Max(x, y, z);
            if (gap < minimum)
                throw new InvalidOperationException($"{label}: clearance {gap:F3} m (required {minimum:F3}); {a} / {b}");
        }

        internal static void Check(WorkshopShift shift)
        {
            Physics.SyncTransforms();
            var counter = shift.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
            var landing = (Vector3)typeof(WorkshopShift).GetField("landing", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shift);
            var facing = (Vector3)typeof(WorkshopShift).GetField("facing", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shift);
            var standingSpace = new Bounds(landing + Vector3.up * .80f, new Vector3(.32f,.20f,.32f));
            Gap(counter, standingSpace, .03f, "Standing space against parts cart at " + shift.Station);
            if (shift.Station == ServiceStation.Bench)
            {
                var table = Find(shift.Cart.root, "Workbench").GetComponent<BoxCollider>().bounds;
                Gap(counter, table, .035f, "Parts cart against workbench");
            }
            if (shift.Sedan.gameObject.activeSelf && shift.Station == ServiceStation.Hood)
            {
                var body = shift.Sedan.GetComponent<BoxCollider>().bounds;
                Gap(counter, body, .035f, "Parts cart against sedan");
                if (landing.z>body.min.z && landing.z<body.max.z &&
                    Mathf.Abs(landing.x-body.center.x)<body.extents.x+.095f)
                    throw new InvalidOperationException("Fender stance places the mechanic's hip in the vehicle.");
                if (Mathf.Abs(landing.x-body.center.x)>body.extents.x &&
                    landing.z>body.min.z && landing.z<body.max.z)
                {
                    var right=Vector3.Cross(Vector3.up,facing);
                    foreach (int side in new[]{-1,1})
                    {
                        var hip=landing+Vector3.up*.82f+facing*.09f+right*(side*.205f);
                        Gap(counter,new Bounds(hip,new Vector3(.13f,.22f,.13f)),.04f,"Cart against tool pockets at the fender");
                    }
                }
                foreach (var collider in shift.Cart.parent.GetComponentsInChildren<BoxCollider>())
                    if (collider.name.StartsWith("Mast collision", StringComparison.Ordinal))
                        Gap(counter, collider.bounds, .035f, "Parts cart against lift column");
            }
            if (shift.ActiveJob is FirstSedanJob first && shift.Station==ServiceStation.Hood && !first.HoodOpen)
            {
                var hook=first.Wash.Hook;
                if (hook.position.y<.85f || hook.position.y>1.25f)
                    throw new InvalidOperationException("The parked spray gun must hang between waist and chest height.");
                // Since 2026-12-04 the first ticket has no fixed order: the mechanic arrives facing the car nose
                // and the wall gun is a short walk away. Keep it reachable, and keep the hood in the opening view.
                float approach=Vector3.ProjectOnPlane(hook.position-landing,Vector3.up).magnitude;
                if (approach>6f)
                    throw new InvalidOperationException($"The parked spray gun must stay within a short walk of arrival ({approach:F2} m).");
                var hoodDirection=Vector3.ProjectOnPlane(first.HoodTarget.position-landing,Vector3.up);
                if (Vector3.Angle(facing,hoodDirection)>46f)
                    throw new InvalidOperationException("Opening stance excludes "+first.HoodTarget.name+" from the initial horizontal view.");
            }
            if (shift.ActiveJob is CoverJob)
            {
                var root = shift.ActiveJob.transform;
                Bounds Mat(string name) => Find(root, name).GetComponent<MeshRenderer>().bounds;
                Gap(Mat("Rubber bed"), Mat("Cover tray"), .035f, "Original bracket tray against cover carrier");
                Gap(Mat("Cover tray"), Mat("FILTER surface"), .025f, "Filter selector against cover carrier");
                Gap(Mat("Cover tray"), Mat("OIL SEAM surface"), .025f, "Oil selector against cover carrier");
                Gap(Mat("Fresh parts mat"), Mat("Ground datum plate"), .035f, "Replacement stock against bracket test rig");
                Gap(Mat("Old parts mat"), Mat("Cast pedestal"), .035f, "Crack inspection tray against vise");
            }
        }

        internal static void Tour(WorkshopShift shift, Action<string> record)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            void Invoke(string method, params object[] args) => typeof(WorkshopShift).GetMethod(method, flags).Invoke(shift, args);
            void At(ServiceStation station)
            {
                shift.GoTo(station);
                if (shift.Station != station) throw new InvalidOperationException("Geometry tour could not reach " + station);
                Check(shift);
            }
            void FinishTicket()
            {
                shift.SetVerified(true);
                Invoke("HandOver");
            }
            void ReturningSedan()
            {
                At(ServiceStation.Bench);
                At(ServiceStation.Hood);
                var job = (BracketJob)shift.ActiveJob;
                typeof(BracketJob).GetMethod("ToggleHood", flags).Invoke(job,null);
                At(ServiceStation.Hood);
                shift.OtherFender();
                Check(shift);
                Invoke("ApproachCart");
                Check(shift);
            }
            Invoke("BeginJob",0,false);
            At(ServiceStation.Hood);
            var first=(FirstSedanJob)shift.ActiveJob;
            var eye=shift.Player.Head;
            var start=eye.position;
            var orientation=eye.rotation;
            first.Engine.Open();
            var heading=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;
            foreach (var name in new[]{"Shield nut","Airbox seat","Headlamp plug"})
            {
                Vector3 direction=first.Engine.Point(name).position-eye.position;
                if (Vector3.Angle(heading,direction)>43f || direction.magnitude>1f)
                    throw new InvalidOperationException("Eye-level work view puts "+name+" outside its readable reach.");
            }
            Vector3 tray=shift.Player.RatchetTip.GetComponentInParent<WorkshopGrab>().transform.position;
            if (Vector3.Distance(tray,eye.position)>.75f || tray.y>eye.position.y-.18f)
                throw new InvalidOperationException("The first ratchet tray should be reachable below eye height.");
            first.Engine.Close();
            if (Vector3.Distance(start,eye.position)>.002f || Quaternion.Angle(orientation,eye.rotation)>.1f)
                throw new InvalidOperationException("Opening and leaving the work view changed the tracked head pose.");
            record("Sedan: wall gun and hood in view, cart clear, three engine repairs at eye level and tray within reach.");
            FinishTicket();
            Invoke("BeginJob",1,false);
            At(ServiceStation.Cabin); At(ServiceStation.Bench);
            record("Hatchback: cabin and electrical bench cart clear.");
            FinishTicket();
            Invoke("BeginJob",2,false);
            At(ServiceStation.Lift); At(ServiceStation.Wheel); At(ServiceStation.Bench);
            record("Van: lift, right rear wheel and pressure stand cart clear.");
            FinishTicket();
            Invoke("BeginJob",3,false);
            ReturningSedan();
            record("Returning sedan: casting and bracket carriers, selectors and worktop mats physically separated.");
        }
    }
}
