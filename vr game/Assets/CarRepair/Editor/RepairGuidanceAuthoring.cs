using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair.Editor
{
    public static class RepairGuidanceAuthoring
    {
        const string AudioFolder = "Assets/CarRepair/Audio/SFX/";
        static readonly string[] Steps = {
            "Open the hood", "Put the cracked cover in the return tray", "Fit the new valve cover", "Close the hood"
        };

        public static void Configure(GameObject vehicle)
        {
            var service = vehicle.GetComponent<ServiceVehicle>();
            if (service == null) throw new InvalidOperationException("Missing ServiceVehicle on " + vehicle.name);
            var source = vehicle.TryGetComponent<AudioSource>(out var existingAudioSource) ? existingAudioSource : vehicle.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.volume = .8f;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = 1.5f;
            source.maxDistance = 14f;
            var audio = vehicle.TryGetComponent<PartAudio>(out var existingPartAudio) ? existingPartAudio : vehicle.AddComponent<PartAudio>();
            var serialized = new SerializedObject(audio);
            foreach (var entry in new[] { ("grab","grab"), ("release","release"), ("socketIn","socket_in"),
                                           ("socketOut","socket_out"), ("error","error"), ("complete","complete") })
            {
                var path = AudioFolder + entry.Item2 + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) throw new InvalidOperationException("Missing repair sound " + path);
                serialized.FindProperty(entry.Item1).objectReferenceValue = clip;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (vehicle.GetComponent<RepairTask>() == null) vehicle.AddComponent<RepairTask>();
            service.SetHoodOpen(false);
            service.SetCoverDamage(true);

            // Keep the hit target on the nose throughout the hinge travel.
            var panel = vehicle.GetComponentsInChildren<Renderer>(true).First(r => r.name == "HoodPanel");
            Bounds bounds = HoodBounds(vehicle.transform, panel);
            float front = bounds.center.z >= 0 ? 1 : -1;
            var latch = vehicle.transform.Find("HoodLatch");
            if (latch == null)
            {
                latch = new GameObject("HoodLatch").transform;
                latch.SetParent(vehicle.transform, false);
            }
            latch.localPosition = new Vector3(bounds.center.x, bounds.min.y + .018f,
                                              bounds.center.z + front * (bounds.extents.z + .023f));
            if (latch.Find("Release lever") == null)
            {
                // A visible yellow thumb tab sits across the upper grille, inside the hand target.
                var tab = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                tab.name = "Release lever";
                UnityEngine.Object.DestroyImmediate(tab.GetComponent<Collider>());
                tab.transform.SetParent(latch, false);
                tab.transform.localPosition = new Vector3(0f, -.030f, .017f * front);
                tab.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                tab.transform.localScale = new Vector3(.015f, .043f, .036f);
                tab.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/CarRepair/Materials/Workshop/Safety yellow.mat");
            }
            var hit = latch.TryGetComponent<BoxCollider>(out var existingBoxCollider) ? existingBoxCollider : latch.gameObject.AddComponent<BoxCollider>();
            hit.size = new Vector3(.38f, .13f, .14f);
            hit.isTrigger = false;
            var interactable = latch.TryGetComponent<HoodLatch>(out var existingHoodLatch) ? existingHoodLatch : latch.gameObject.AddComponent<HoodLatch>();
            interactable.selectMode = InteractableSelectMode.Single;
            interactable.colliders.Clear();
            interactable.colliders.Add(hit);
            serialized = new SerializedObject(interactable);
            serialized.FindProperty("vehicle").objectReferenceValue = service;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(interactable);
        }

        static Bounds HoodBounds(Transform root, Renderer hood)
        {
            var local = hood.localBounds;
            var matrix = root.worldToLocalMatrix * hood.localToWorldMatrix;
            var bounds = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i&1)==0 ? local.min.x : local.max.x,
                                         (i&2)==0 ? local.min.y : local.max.y,
                                         (i&4)==0 ? local.min.z : local.max.z);
                bounds.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }
            return bounds;
        }

        public static RepairTaskPanel ConfigureStation(GameObject vehicle, Transform carBay,
                                                       Transform mountPart, BoxCollider discardTray, Vector3 spawnPosition)
        {
            var task = vehicle.GetComponent<RepairTask>();
            if (task == null || carBay == null || mountPart == null)
                throw new InvalidOperationException("The station requires its repair vehicle, car bay and bench mount.");
            var post = carBay.Cast<Transform>().Where(t => t.name.StartsWith("Mast collision ", StringComparison.Ordinal))
                .OrderBy(t => (t.position - mountPart.position).sqrMagnitude).First();
            Transform previous = carBay.Find("Repair Task Panel");
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var board = new GameObject("Repair Task Panel", typeof(RectTransform), typeof(Canvas), typeof(Image));
            var rect = (RectTransform)board.transform;
            rect.SetParent(carBay, false);
            rect.sizeDelta = new Vector2(800, 610);
            rect.localScale = Vector3.one * .001f;
            Vector3 towardsSpawn = Vector3.ProjectOnPlane(spawnPosition - post.position, Vector3.up).normalized;
            rect.position = new Vector3(post.position.x, carBay.position.y + 1.60f, post.position.z) + towardsSpawn*.27f;
            rect.rotation = Quaternion.LookRotation(-towardsSpawn, Vector3.up);
            board.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var backing = board.GetComponent<Image>();
            backing.color = new Color32(24, 39, 44, 255);
            backing.raycastTarget = false;
            var accent = new Color32(109, 219, 195, 255);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (font == null) throw new InvalidOperationException("The workshop TMP font is missing.");
            Label(rect,"Work order","Repair Task 01",font,32,27,450,45,29,accent);
            Label(rect,"Title","Replace the Valve Cover",font,32,76,738,55,40,Color.white).fontStyle = FontStyles.Bold;
            Block(rect,"Rule",32,146,736,2,new Color32(87,110,113,255));
            var labels = new TMP_Text[Steps.Length];
            var bands = new Image[Steps.Length];
            var checks = new GameObject[Steps.Length];
            for (int i=0; i<Steps.Length; i++)
            {
                int y = 169+i*76;
                bands[i] = Block(rect,"Active step "+(i+1),25,y,750,64,new Color32(45,88,89,255));
                labels[i] = Label(rect,"Step "+(i+1),Steps[i],font,92,y,664,64,32,Color.white);
                // Draw the check from two strokes so it survives font fallback on headsets.
                var check = Rectangle(rect,"Completed step "+(i+1),43,y+17,32,30);
                checks[i] = check.gameObject;
                Block(check,"Short stroke",0,16,13,4,accent).rectTransform.localEulerAngles = new Vector3(0,0,-45);
                Block(check,"Long stroke",5,10,24,4,accent).rectTransform.localEulerAngles = new Vector3(0,0,45);
            }
            var complete = Label(rect,"Completion","Complete",font,594,24,174,48,30,accent);
            complete.alignment = TextAlignmentOptions.MidlineRight;
            complete.fontStyle = FontStyles.Bold;
            var instructions = Label(rect,"Next action",string.Empty,font,35,480,730,100,34,accent);
            instructions.enableWordWrapping = true;

            var previousMarker = carBay.Find("Repair target marker");
            var marker = previousMarker != null ? previousMarker.GetComponent<TextMeshPro>() : null;
            if (marker == null)
            {
                marker = new GameObject("Repair target marker", typeof(TextMeshPro)).GetComponent<TextMeshPro>();
                marker.transform.SetParent(carBay, false);
            }
            marker.font = font;
            marker.fontSharedMaterial = font.material;
            marker.rectTransform.sizeDelta = new Vector2(9f, 2f);
            marker.transform.localScale = Vector3.one * .19f;
            marker.fontSize = 4.1f;
            marker.fontStyle = FontStyles.Bold;
            marker.alignment = TextAlignmentOptions.Center;
            marker.color = new Color32(255, 217, 94, 255);
            marker.enableWordWrapping = false;
            marker.text = string.Empty;
            var panel = board.AddComponent<RepairTaskPanel>();
            panel.Bind(task,labels,bands,checks,complete.gameObject);
            panel.BindGuide(instructions, marker, vehicle.GetComponentInChildren<PartSocket>(true),
                            vehicle.GetComponentInChildren<HoodLatch>(true).GetComponent<BoxCollider>(), discardTray);
            EditorUtility.SetDirty(panel);
            return panel;
        }

        static RectTransform Rectangle(Transform parent,string name,float x,float y,float w,float h)
        {
            var rect = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = new Vector2(0,1);
            rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = new Vector2(x+w*.5f,-y-h*.5f);
            return rect;
        }

        static Image Block(Transform parent,string name,float x,float y,float w,float h,Color color)
        {
            var image = Rectangle(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TMP_Text Label(Transform parent,string name,string text,TMP_FontAsset font,
                              float x,float y,float w,float h,float size,Color color)
        {
            var label = Rectangle(parent,name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            return label;
        }
    }
}
