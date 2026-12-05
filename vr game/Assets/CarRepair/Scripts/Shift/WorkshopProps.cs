using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CarRepair
{
    public static class WorkshopProps
    {
        static readonly Dictionary<Color32, Material> finishes = new Dictionary<Color32, Material>();
        static Mesh cubeMesh;
        static Mesh cylinderMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            finishes.Clear();
            cubeMesh = null;
            cylinderMesh = null;
        }

        public static Material Finish(Color color)
        {
            Color32 key = color;
            if (finishes.TryGetValue(key, out var existing) && existing) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            var material = new Material(shader) { name = "Workshop finish " + ColorUtility.ToHtmlStringRGB(color) };
            material.color = color;
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .34f);
            finishes[key] = material;
            return material;
        }

        public static GameObject Node(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            return go;
        }

        static GameObject Shape(Transform parent, string name, Vector3 pos, Vector3 size, Color color, PrimitiveType type)
        {
            var go = Node(parent, name, pos);
            go.transform.localScale = size;
            ref Mesh cached = ref (type == PrimitiveType.Cube ? ref cubeMesh : ref cylinderMesh);
            if (!cached)
            {
                var source = GameObject.CreatePrimitive(type);
                source.SetActive(false);
                cached = source.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.Destroy(source);
            }
            go.AddComponent<MeshFilter>().sharedMesh = cached;
            go.AddComponent<MeshRenderer>().sharedMaterial = Finish(color);
            if (type == PrimitiveType.Cube) go.AddComponent<BoxCollider>();
            else
            {
                var collider = go.AddComponent<CapsuleCollider>();
                collider.radius = .5f;
                collider.height = 2f;
            }
            return go;
        }

        public static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 size,Color color) =>
            Shape(parent,name,pos,size,color,PrimitiveType.Cube);
        public static GameObject Cylinder(Transform parent,string name,Vector3 pos,Vector3 size,Color color) =>
            Shape(parent,name,pos,size,color,PrimitiveType.Cylinder);

        public static TextMeshPro Label(Transform parent,string text,Vector3 pos,float size)
        {
            var go = Node(parent,"Label",pos);
            var label = go.AddComponent<TextMeshPro>();
            label.text = text;
            label.fontSize = 4;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            label.color = new Color32(236,244,242,255);
            label.transform.localScale = Vector3.one * (size / .4f);
            label.rectTransform.sizeDelta = new Vector2(8f,1f);
            return label;
        }

        public static WorkshopPushButton Button(GameObject go, Action action)
        {
            if (!go.TryGetComponent<WorkshopPushButton>(out var button)) button = go.AddComponent<WorkshopPushButton>();
            button.Pressed = action;
            // XRBaseInteractable skips trigger colliders during auto-discovery on OnEnable.
            // Explicitly register every collider on this button so trigger-based ray/touch buttons ALWAYS work!
            if (button.colliders.Count == 0)
            {
                var found = go.GetComponents<Collider>();
                if (found.Length > 0)
                {
                    bool wasEnabled = button.enabled;
                    if (wasEnabled && go.activeInHierarchy) button.enabled = false;
                    for (int i = 0; i < found.Length; i++)
                        if (found[i] && !button.colliders.Contains(found[i])) button.colliders.Add(found[i]);
                    if (wasEnabled && go.activeInHierarchy) button.enabled = true;
                }
            }
            return button;
        }

        public static WorkshopGrab Grab(GameObject go,Action<WorkshopGrab> onRelease)
        {
            if (!go.TryGetComponent<Rigidbody>(out var body)) body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            if (!go.TryGetComponent<WorkshopGrab>(out var grab)) grab = go.AddComponent<WorkshopGrab>();
            grab.Released = onRelease;
            if (grab.colliders.Count == 0)
            {
                var found = go.GetComponents<Collider>();
                if (found.Length > 0)
                {
                    bool wasEnabled = grab.enabled;
                    if (wasEnabled && go.activeInHierarchy) grab.enabled = false;
                    for (int i = 0; i < found.Length; i++)
                        if (found[i] && !grab.colliders.Contains(found[i])) grab.colliders.Add(found[i]);
                    if (wasEnabled && go.activeInHierarchy) grab.enabled = true;
                }
            }
            return grab;
        }
    }
}
