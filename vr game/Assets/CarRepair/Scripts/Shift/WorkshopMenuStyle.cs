using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    public enum GlassButtonRole
    {
        Secondary,
        Primary,
        Selected,
        Subtle,
        Tab,
        Danger,
        ToggleRow
    }

    public enum GlassLayer
    {
        Shell = 0,
        SubCard = 1,
        Control = 2,
        Accent = 3,
        Icon = 4,
        Reticle = 5
    }

    /// <summary>Modern Automotive HMI x Spatial Glass design tokens, SDF glass card builders, and VR laser pointer.</summary>
    public static class WorkshopMenuStyle
    {
        const int MenuLayer = 30;
        public const int Mask = 1 << MenuLayer;

        // Legacy color tokens kept for workshop physical props & backward compatibility
        internal static readonly Color32 Charcoal = new Color32(16, 23, 30, 255);
        internal static readonly Color32 Amber = new Color32(244, 174, 58, 255);
        internal static readonly Color32 Paper = new Color32(245, 242, 235, 255);
        internal static readonly Color32 InkDark = new Color32(16, 21, 26, 255);
        internal static readonly Color32 Rim = new Color32(42, 56, 66, 255);
        internal static readonly Color32 Inset = new Color32(12, 18, 24, 255);
        internal static readonly Color32 Muted = new Color32(154, 174, 184, 255);
        internal static readonly Color32 TealAccent = new Color32(72, 206, 190, 255);
        internal static readonly Color32 SuccessGreen = new Color32(94, 224, 152, 255);
        internal static readonly Color32 PrimaryHover = new Color32(255, 198, 92, 255);
        internal static readonly Color32 Hover = new Color32(48, 70, 84, 255);
        internal static readonly Color32 SecondaryDown = new Color32(64, 92, 108, 255);
        internal static readonly Color32 Down = new Color32(255, 216, 132, 255);

        // Spatial Glass design palette (Automotive HMI dark frosted charcoal + warm amber + luminous teal)
        internal static readonly Color GlassShellTop = new Color(0.075f, 0.110f, 0.145f, 0.94f);
        internal static readonly Color GlassShellBot = new Color(0.042f, 0.064f, 0.088f, 0.97f);
        internal static readonly Color GlassSubCardTop = new Color(0.105f, 0.150f, 0.194f, 0.80f);
        internal static readonly Color GlassSubCardBot = new Color(0.070f, 0.102f, 0.136f, 0.88f);
        internal static readonly Color GlassSidebarTop = new Color(0.062f, 0.090f, 0.118f, 0.82f);
        internal static readonly Color GlassSidebarBot = new Color(0.042f, 0.064f, 0.086f, 0.88f);
        internal static readonly Color GlassBorder = new Color(0.78f, 0.88f, 0.95f, 0.19f);
        internal static readonly Color GlassBorderBright = new Color(0.86f, 0.94f, 1.00f, 0.36f);
        internal static readonly Color GlassHighlight = new Color(0.95f, 0.98f, 1.00f, 0.16f);
        internal static readonly Color GlassDivider = new Color(0.78f, 0.88f, 0.94f, 0.13f);

        internal static readonly Color BtnSecTop = new Color(0.130f, 0.180f, 0.228f, 0.82f);
        internal static readonly Color BtnSecBot = new Color(0.092f, 0.130f, 0.168f, 0.88f);
        internal static readonly Color BtnSecHoverTop = new Color(0.195f, 0.270f, 0.335f, 0.92f);
        internal static readonly Color BtnSecHoverBot = new Color(0.140f, 0.200f, 0.255f, 0.95f);
        internal static readonly Color BtnSecDownTop = new Color(0.240f, 0.330f, 0.400f, 0.96f);

        internal static readonly Color BtnPrimaryTop = new Color(0.985f, 0.725f, 0.265f, 0.98f);
        internal static readonly Color BtnPrimaryBot = new Color(0.910f, 0.610f, 0.165f, 0.99f);
        internal static readonly Color BtnPrimaryHoverTop = new Color(1.000f, 0.805f, 0.400f, 1.00f);
        internal static readonly Color BtnPrimaryHoverBot = new Color(0.960f, 0.680f, 0.225f, 1.00f);
        internal static readonly Color BtnPrimaryDownTop = new Color(1.000f, 0.860f, 0.540f, 1.00f);

        internal static readonly Color BtnSelectedTop = new Color(0.145f, 0.310f, 0.325f, 0.90f);
        internal static readonly Color BtnSelectedBot = new Color(0.095f, 0.225f, 0.245f, 0.94f);
        internal static readonly Color BtnSelectedBorder = new Color(0.32f, 0.84f, 0.78f, 0.65f);

        internal static readonly Color BtnSubtleTop = new Color(0.105f, 0.145f, 0.185f, 0.48f);
        internal static readonly Color BtnSubtleBot = new Color(0.080f, 0.112f, 0.145f, 0.58f);

        internal static readonly Color BtnDangerTop = new Color(0.360f, 0.135f, 0.135f, 0.86f);
        internal static readonly Color BtnDangerBot = new Color(0.255f, 0.092f, 0.095f, 0.92f);
        internal static readonly Color BtnDangerHoverTop = new Color(0.560f, 0.195f, 0.185f, 0.95f);
        internal static readonly Color BtnDangerBorder = new Color(0.94f, 0.42f, 0.38f, 0.48f);

        internal static readonly Color TextPrimary = new Color(0.965f, 0.953f, 0.925f, 1f);
        internal static readonly Color TextSecondary = new Color(0.655f, 0.745f, 0.800f, 1f);
        internal static readonly Color TextMuted = new Color(0.490f, 0.580f, 0.640f, 1f);
        internal static readonly Color TextDanger = new Color(0.980f, 0.660f, 0.620f, 1f);
        internal static readonly Color TextAmber = new Color(0.965f, 0.725f, 0.310f, 1f);
        internal static readonly Color TextTeal = new Color(0.350f, 0.855f, 0.790f, 1f);
        internal static readonly Color TextGreen = new Color(0.420f, 0.900f, 0.630f, 1f);

        internal static readonly Color ToggleTrackOff = new Color(0.16f, 0.22f, 0.27f, 0.92f);
        internal static readonly Color ToggleTrackOn = new Color(0.18f, 0.66f, 0.60f, 0.98f);
        internal static readonly Color ToggleThumbOff = new Color(0.72f, 0.79f, 0.84f, 0.96f);
        internal static readonly Color ToggleThumbOn = new Color(0.98f, 0.99f, 1.00f, 1.00f);

        static readonly int PropFillTop = Shader.PropertyToID("_FillTop");
        static readonly int PropFillBot = Shader.PropertyToID("_FillBottom");
        static readonly int PropBorder = Shader.PropertyToID("_BorderColor");
        static readonly int PropHighlight = Shader.PropertyToID("_HighlightColor");
        static readonly int PropMetrics = Shader.PropertyToID("_CardMetrics");
        static readonly int PropEffect = Shader.PropertyToID("_Effect");
        static readonly int PropAccent = Shader.PropertyToID("_AccentColor");
        static readonly int PropMainTex = Shader.PropertyToID("_MainTex");
        static readonly int PropColor = Shader.PropertyToID("_Color");
        static readonly int PropTint = Shader.PropertyToID("_Tint");
        static readonly int PropVignette = Shader.PropertyToID("_Vignette");

        static readonly Dictionary<Color32, Material> inks = new Dictionary<Color32, Material>();
        static Mesh quadMesh;
        static readonly Material[] glassMats = new Material[6];
        static Material iconMat;
        static Shader glassShader, videoShader, iconShader;
        static readonly int[] LayerQueues = { 2950, 2960, 2970, 2980, 2990, 3020 };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            inks.Clear();
            quadMesh = null;
            for (int i = 0; i < glassMats.Length; i++) glassMats[i] = null;
            iconMat = null;
            glassShader = null;
            videoShader = null;
            iconShader = null;
        }

        static Mesh QuadMesh
        {
            get
            {
                if (quadMesh) return quadMesh;
                var temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                temp.SetActive(false);
                quadMesh = temp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(temp);
                return quadMesh;
            }
        }

        static Shader LoadShader(ref Shader cache, string resourcePath, string shaderName)
        {
            if (cache) return cache;
            cache = Resources.Load<Shader>(resourcePath);
            if (!cache) cache = Shader.Find(shaderName);
            return cache;
        }

        internal static Material GetGlassMaterial(GlassLayer layer)
        {
            int idx = Mathf.Clamp((int)layer, 0, glassMats.Length - 1);
            if (glassMats[idx]) return glassMats[idx];
            var sh = LoadShader(ref glassShader, "Shaders/SpatialGlassCard", "CarRepair/SpatialGlassCard");
            var mat = sh ? new Material(sh) { name = "SpatialGlassCard_" + layer } : Ink(Charcoal);
            mat.renderQueue = LayerQueues[idx];
            glassMats[idx] = mat;
            return mat;
        }

        internal static Material IconMaterial
        {
            get
            {
                if (iconMat) return iconMat;
                var sh = LoadShader(ref iconShader, "Shaders/SpatialIcon", "CarRepair/SpatialIcon");
                iconMat = sh ? new Material(sh) { name = "SpatialIcon_Shared" } : Ink(Paper);
                iconMat.renderQueue = 2992;
                return iconMat;
            }
        }

        internal static Material CreateVideoMaterial(Texture feed = null)
        {
            var sh = LoadShader(ref videoShader, "Shaders/SpatialVideoScreen", "CarRepair/SpatialVideoScreen");
            Material mat;
            if (sh)
                mat = new Material(sh) { name = "SpatialVideoScreen_Instance" };
            else
                mat = new Material(Resources.Load<Material>("WorkshopDisplayInk")) { name = "VideoFallback" };
            mat.renderQueue = 2965;
            if (feed) mat.mainTexture = feed;
            return mat;
        }

        /// <summary>Creates a razor-sharp SDF rounded glass quad (facing -Z toward viewer, matching WorkshopMainMenu & WorkshopBoard conventions).</summary>
        internal static GameObject GlassCard(
            Transform parent,
            string name,
            Vector3 localPos,
            float width,
            float height,
            float radius,
            Color fillTop,
            Color fillBottom,
            Color borderColor,
            float borderWidth = 0.0020f,
            float shadowSpread = 0f,
            float shadowAlpha = 0f,
            float sheen = 0.07f,
            bool interactive = false,
            float topBarAlpha = 0f,
            Color? accentColor = null,
            GlassLayer layer = GlassLayer.Control)
        {
            var go = WorkshopProps.Node(parent, name, localPos);
            float fullW = width + shadowSpread * 2f;
            float fullH = height + shadowSpread * 2f;
            go.transform.localScale = new Vector3(fullW, fullH, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = GetGlassMaterial(layer);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ApplyGlassProperties(renderer, fullW, fullH, radius, borderWidth, fillTop, fillBottom, borderColor,
                GlassHighlight, shadowSpread, shadowAlpha, sheen, topBarAlpha, accentColor ?? (Color)Amber);

            if (interactive)
            {
                var col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(width / Mathf.Max(fullW, 0.001f), height / Mathf.Max(fullH, 0.001f), 0.016f);
            }
            return go;
        }

        internal static void ApplyGlassProperties(
            Renderer renderer,
            float fullW,
            float fullH,
            float radius,
            float borderWidth,
            Color fillTop,
            Color fillBottom,
            Color borderColor,
            Color highlightColor,
            float shadowSpread = 0f,
            float shadowAlpha = 0f,
            float sheen = 0.07f,
            float topBarAlpha = 0f,
            Color? accentColor = null)
        {
            if (!renderer) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor(PropFillTop, fillTop);
            block.SetColor(PropFillBot, fillBottom);
            block.SetColor(PropBorder, borderColor);
            block.SetColor(PropHighlight, highlightColor);
            block.SetVector(PropMetrics, new Vector4(fullW, fullH, radius, borderWidth));
            block.SetVector(PropEffect, new Vector4(shadowSpread, shadowAlpha, sheen, topBarAlpha));
            block.SetColor(PropAccent, accentColor ?? (Color)Amber);
            renderer.SetPropertyBlock(block);
        }

        internal static void ResizeGlassCard(GameObject card, float width, float height, float radius, float borderWidth = 0.0020f, float shadowSpread = 0f)
        {
            if (!card) return;
            float fullW = width + shadowSpread * 2f;
            float fullH = height + shadowSpread * 2f;
            card.transform.localScale = new Vector3(fullW, fullH, 1f);
            var renderer = card.GetComponent<Renderer>();
            if (renderer)
            {
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetVector(PropMetrics, new Vector4(fullW, fullH, radius, borderWidth));
                renderer.SetPropertyBlock(block);
            }
            var col = card.GetComponent<BoxCollider>();
            if (col) col.size = new Vector3(width / Mathf.Max(fullW, 0.001f), height / Mathf.Max(fullH, 0.001f), 0.016f);
        }

        internal static GameObject VideoCard(Transform parent, string name, Vector3 localPos, float width, float height, float radius, Material videoMat, float vignette = 0.22f)
        {
            var go = WorkshopProps.Node(parent, name, localPos);
            go.transform.localScale = new Vector3(width, height, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = videoMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ApplyVideoMetrics(renderer, width, height, radius, 0.0022f, GlassBorderBright, vignette);
            return go;
        }

        internal static void ApplyVideoMetrics(Renderer renderer, float width, float height, float radius, float borderWidth, Color borderColor, float vignette = 0.22f)
        {
            if (!renderer) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetVector(PropMetrics, new Vector4(width, height, radius, borderWidth));
            block.SetColor(PropBorder, borderColor);
            block.SetColor(PropTint, Color.white);
            block.SetFloat(PropVignette, vignette);
            renderer.SetPropertyBlock(block);
        }

        internal static GameObject IconQuad(Transform parent, string name, Vector3 localPos, float size, UiIcon icon, Color color)
        {
            var go = WorkshopProps.Node(parent, name, localPos);
            go.transform.localScale = new Vector3(size, size, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = IconMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetIcon(go, icon, color);
            return go;
        }

        internal static void SetIcon(GameObject iconObj, UiIcon icon, Color color)
        {
            if (!iconObj) return;
            if (icon == UiIcon.None) { iconObj.SetActive(false); return; }
            var tex = WorkshopUiIcons.Get(icon);
            if (!tex) { iconObj.SetActive(false); return; }
            iconObj.SetActive(true);
            var renderer = iconObj.GetComponent<Renderer>();
            if (!renderer) return;
            var block = new MaterialPropertyBlock();
            block.SetTexture(PropMainTex, tex);
            block.SetColor(PropColor, color);
            renderer.SetPropertyBlock(block);
        }

        internal static void TintIcon(GameObject iconObj, Color color)
        {
            if (!iconObj || !iconObj.activeSelf) return;
            var renderer = iconObj.GetComponent<Renderer>();
            if (!renderer) return;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor(PropColor, color);
            renderer.SetPropertyBlock(block);
        }

        internal sealed class ToggleVisual
        {
            public GameObject Root;
            public GameObject Track;
            public GameObject Thumb;
            public float TrackWidth;
            public float TrackHeight;

            public void SetState(bool on)
            {
                if (!Track || !Thumb) return;
                float rTrack = TrackHeight * 0.5f;
                var trackCol = on ? ToggleTrackOn : ToggleTrackOff;
                var trackBot = on ? new Color(0.12f, 0.52f, 0.48f, 0.98f) : new Color(0.11f, 0.16f, 0.21f, 0.94f);
                var borderCol = on ? new Color(0.45f, 0.94f, 0.88f, 0.65f) : GlassBorder;
                ApplyGlassProperties(Track.GetComponent<Renderer>(), TrackWidth, TrackHeight, rTrack, 0.0016f,
                    trackCol, trackBot, borderCol, GlassHighlight, 0f, 0f, 0.04f);

                float thumbD = TrackHeight * 0.74f;
                float travel = (TrackWidth - TrackHeight) * 0.5f;
                Thumb.transform.localPosition = new Vector3(on ? travel : -travel, 0f, -0.0008f);
                var thumbCol = on ? ToggleThumbOn : ToggleThumbOff;
                ApplyGlassProperties(Thumb.GetComponent<Renderer>(), thumbD, thumbD, thumbD * 0.5f, 0.0008f,
                    thumbCol, thumbCol * 0.94f, new Color(1f, 1f, 1f, 0.35f), GlassHighlight, 0f, 0f, 0.05f);
            }
        }

        internal static ToggleVisual CreateToggle(Transform parent, Vector3 localPos, float width = 0.052f, float height = 0.026f)
        {
            var root = WorkshopProps.Node(parent, "Toggle switch", localPos);
            var track = GlassCard(root.transform, "Track", Vector3.zero, width, height, height * 0.5f,
                ToggleTrackOff, ToggleTrackOff, GlassBorder, 0.0016f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.Accent);
            float thumbD = height * 0.74f;
            var thumb = GlassCard(root.transform, "Thumb", new Vector3(0f, 0f, -0.0008f), thumbD, thumbD, thumbD * 0.5f,
                ToggleThumbOff, ToggleThumbOff, new Color(1f, 1f, 1f, 0.35f), 0.0008f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.Icon);
            var toggle = new ToggleVisual { Root = root, Track = track, Thumb = thumb, TrackWidth = width, TrackHeight = height };
            toggle.SetState(false);
            return toggle;
        }

        internal static TMPro.TextMeshPro CreateText(
            Transform parent,
            string name,
            Vector3 localPos,
            float width,
            float height,
            float fontSizeMeters,
            Color color,
            TMPro.TextAlignmentOptions alignment = TMPro.TextAlignmentOptions.MidlineLeft,
            bool wrap = false,
            bool bold = false,
            float letterSpacing = 0f)
        {
            var item = WorkshopProps.Node(parent, name, localPos);
            var t = item.AddComponent<TMPro.TextMeshPro>();
            bool centerX = alignment == TMPro.TextAlignmentOptions.Center ||
                           alignment == TMPro.TextAlignmentOptions.Top ||
                           alignment == TMPro.TextAlignmentOptions.Bottom;
            bool rightX = alignment == TMPro.TextAlignmentOptions.MidlineRight ||
                          alignment == TMPro.TextAlignmentOptions.TopRight ||
                          alignment == TMPro.TextAlignmentOptions.BottomRight;
            t.rectTransform.pivot = new Vector2(centerX ? 0.5f : (rightX ? 1f : 0f), 0.5f);
            t.rectTransform.sizeDelta = new Vector2(width, height);
            t.fontSize = fontSizeMeters * 10f;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = t.fontSize * 0.58f;
            t.enableAutoSizing = true;
            t.enableWordWrapping = wrap;
            t.overflowMode = TMPro.TextOverflowModes.Truncate;
            t.alignment = alignment;
            t.color = color;
            t.fontStyle = bold ? TMPro.FontStyles.Bold : TMPro.FontStyles.Normal;
            t.characterSpacing = letterSpacing;
            t.raycastTarget = false;
            t.richText = false;
            WorkshopLocale.Apply(t);
            return t;
        }

        internal static void ApplyLocaleFont(TMPro.TextMeshPro label, bool forceChinese = false)
        {
            if (!label) return;
            WorkshopLocale.Apply(label);
            var target = (forceChinese || WorkshopLocale.Chinese) && WorkshopLocale.ChineseFont
                ? WorkshopLocale.ChineseFont
                : TMPro.TMP_Settings.defaultFontAsset;
            if (target && label.font != target) label.font = target;
        }

        internal static Material Ink(Color color)
        {
            Color32 key = color;
            if (inks.TryGetValue(key, out var existing) && existing) return existing;
            var preset = Resources.Load<Material>("WorkshopDisplayInk");
            var material = new Material(preset) { name = "Menu ink", color = color };
            inks[key] = material;
            return material;
        }

        internal static void Paint(GameObject panel, Color color)
        {
            var renderer = panel.GetComponent<Renderer>();
            renderer.sharedMaterial = Ink(color);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal static void StockSlot(Transform parent, Vector3 at, float width, float length)
        {
            Box("Recessed stock slot", at, new Vector3(width, .003f, length), Inset);
            Box("Slot rim", at + Vector3.left * (width * .5f - .003f), new Vector3(.006f, .007f, length), Rim);
            Box("Slot rim", at + Vector3.right * (width * .5f - .003f), new Vector3(.006f, .007f, length), Rim);
            Box("Slot index", at + Vector3.back * (length * .5f - .007f), new Vector3(width * .55f, .005f, .004f), Muted);

            void Box(string name, Vector3 position, Vector3 size, Color finish)
            {
                var box = WorkshopProps.Box(parent, name, position, size, finish);
                box.GetComponent<Collider>().enabled = false;
                box.GetComponent<Renderer>().sharedMaterial = WorkshopProps.Finish(finish);
            }
        }

        internal static TMPro.TextMeshPro StockLabel(Transform parent, Vector3 surface, float size, float yaw, float tilt = 90f)
        {
            var label = WorkshopProps.Label(parent, "", surface, size);
            label.transform.localRotation = Quaternion.Euler(tilt, yaw, 0);
            label.color = Paper;
            WorkshopLocale.Apply(label);
            return label;
        }

        internal static void MarkLayer(Transform root)
        {
            if (!root) return;
            root.gameObject.layer = MenuLayer;
            foreach (Transform child in root) MarkLayer(child);
        }

        public static bool Pick(Ray aim, out WorkshopPushButton button, out Vector3 end)
        {
            if (Physics.Raycast(aim, out var hit, 3.2f, Mask, QueryTriggerInteraction.Collide) &&
                hit.collider.TryGetComponent(out button) && button.isActiveAndEnabled)
            {
                end = hit.point;
                return true;
            }
            button = null;
            end = aim.GetPoint(.75f);
            return false;
        }

        internal static LineRenderer NewRay(Transform parent, Color color)
        {
            var ray = WorkshopProps.Node(parent, "Menu pointer", Vector3.zero).AddComponent<LineRenderer>();
            ray.gameObject.layer = MenuLayer;
            ray.sharedMaterial = Ink(color);
            ray.positionCount = 2;
            ray.useWorldSpace = true;
            ray.shadowCastingMode = ShadowCastingMode.Off;
            ray.receiveShadows = false;
            ray.numCapVertices = 4;
            var widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.75f, 0.85f), new Keyframe(1f, 0.55f));
            ray.widthCurve = widthCurve;

            // Sleek circular SDF ring reticle instead of rotated cube
            var dot = GlassCard(ray.transform, "Pointer reticle", Vector3.zero, 0.014f, 0.014f, 0.007f,
                new Color(color.r, color.g, color.b, 0.92f),
                new Color(color.r, color.g, color.b, 0.78f),
                Color.white, 0.0022f, 0.004f, 0.35f, 0.05f, false, 0f, null, GlassLayer.Reticle);
            dot.layer = MenuLayer;
            HideRay(ray);
            return ray;
        }

        internal static void HideRay(LineRenderer pointer)
        {
            if (!pointer) return;
            pointer.enabled = false;
            if (pointer.transform.childCount > 0)
                pointer.transform.GetChild(0).gameObject.SetActive(false);
        }

        internal static void DrawRay(LineRenderer pointer, Ray aim, Vector3 end, bool hit)
        {
            if (!pointer) return;
            pointer.enabled = true;
            pointer.widthMultiplier = hit ? .0042f : .0022f;
            pointer.SetPosition(0, aim.origin);
            pointer.SetPosition(1, end);
            if (pointer.transform.childCount > 0)
            {
                var dot = pointer.transform.GetChild(0);
                dot.gameObject.SetActive(hit);
                if (hit)
                {
                    dot.position = end - aim.direction * .003f;
                    dot.rotation = Quaternion.LookRotation(aim.direction, Vector3.up);
                }
            }
        }
    }
}
