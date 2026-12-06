using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    /// <summary>Dedicated push target supporting both legacy workshop props and Spatial Glass UI cards with zero-delay state feedback.</summary>
    public sealed class WorkshopPushButton : XRSimpleInteractable
    {
        public Action Pressed { get; set; }
        public float MaxRayDistance { get; set; } = 1.75f;
        public Func<string> PromptProvider { get; set; }
        public Action<bool> RayHovered { get; set; }
        /// <summary>When true, physical handles (doors, hood, trunk) can be activated with either Grip or Trigger.</summary>
        public bool AllowGripActivate { get; set; }
        /// <summary>When false, brushing past the collider will not auto-fire; explicit Trigger/Grip press is required.</summary>
        public bool AllowTouchActivate { get; set; } = true;

        TextMeshPro legend;
        TextMeshPro subtitle;
        GameObject selectionMark;
        GameObject iconObject;
        bool primary, selected, secondary;

        // Spatial Glass mode
        bool glassMode;
        GlassButtonRole glassRole;
        float glassW, glassH, glassRadius, glassBorder = 0.0018f;
        int lastVisualState = -1;

        int hoverFrame = -1;
        float pressedUntil;
        Material painted;
        Renderer cachedRenderer;

        Renderer TargetRenderer => cachedRenderer ? cachedRenderer : (cachedRenderer = GetComponent<Renderer>());

        internal void Style(TextMeshPro text, GameObject mark, bool important, bool current, bool quiet = false)
        {
            glassMode = false;
            legend = text;
            subtitle = null;
            selectionMark = mark;
            iconObject = null;
            primary = important;
            selected = current;
            secondary = quiet;
            RefreshSurface();
        }

        internal void StyleGlass(
            TextMeshPro text,
            float width,
            float height,
            float radius,
            GlassButtonRole role,
            bool current = false,
            GameObject icon = null,
            TextMeshPro sub = null,
            GameObject mark = null,
            float borderWidth = 0.0018f)
        {
            glassMode = true;
            legend = text;
            subtitle = sub;
            selectionMark = mark;
            iconObject = icon;
            glassRole = role;
            selected = current;
            glassW = width;
            glassH = height;
            glassRadius = radius;
            glassBorder = borderWidth;
            lastVisualState = -1;
            RefreshGlassSurface(true);
        }

        internal void PointAt(bool down)
        {
            hoverFrame = Time.frameCount;
            if (down) pressedUntil = Time.unscaledTime + .10f;
        }

        void LateUpdate()
        {
            if (glassMode) RefreshGlassSurface(false);
            else if (legend) RefreshSurface();
        }

        void RefreshGlassSurface(bool force)
        {
            bool down = Time.unscaledTime < pressedUntil;
            bool hovered = hoverFrame == Time.frameCount;
            int stateKey = (down ? 2 : hovered ? 1 : 0) + (selected ? 8 : 0) + ((int)glassRole << 4);
            if (!force && stateKey == lastVisualState) return;
            lastVisualState = stateKey;

            Color top, bot, border, labelColor, iconColor;
            Color subColor = WorkshopMenuStyle.TextSecondary;
            float sheen = hovered ? 0.14f : 0.06f;

            switch (glassRole)
            {
                case GlassButtonRole.Primary:
                    top = down ? WorkshopMenuStyle.BtnPrimaryDownTop : hovered ? WorkshopMenuStyle.BtnPrimaryHoverTop : WorkshopMenuStyle.BtnPrimaryTop;
                    bot = down ? WorkshopMenuStyle.BtnPrimaryTop : hovered ? WorkshopMenuStyle.BtnPrimaryHoverBot : WorkshopMenuStyle.BtnPrimaryBot;
                    border = hovered || down ? new Color(1f, 0.94f, 0.78f, 0.85f) : new Color(1f, 0.86f, 0.56f, 0.55f);
                    labelColor = WorkshopMenuStyle.InkDark;
                    iconColor = WorkshopMenuStyle.InkDark;
                    subColor = new Color(0.18f, 0.16f, 0.12f, 0.88f);
                    sheen = hovered ? 0.18f : 0.10f;
                    break;

                case GlassButtonRole.Selected:
                    top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? new Color(0.19f, 0.39f, 0.40f, 0.96f) : WorkshopMenuStyle.BtnSelectedTop;
                    bot = down ? WorkshopMenuStyle.BtnSelectedTop : hovered ? new Color(0.12f, 0.28f, 0.30f, 0.96f) : WorkshopMenuStyle.BtnSelectedBot;
                    border = hovered ? new Color(0.45f, 0.94f, 0.88f, 0.88f) : WorkshopMenuStyle.BtnSelectedBorder;
                    labelColor = WorkshopMenuStyle.TextPrimary;
                    iconColor = WorkshopMenuStyle.TextTeal;
                    break;

                case GlassButtonRole.Tab:
                    if (selected)
                    {
                        top = hovered ? new Color(0.20f, 0.36f, 0.38f, 0.94f) : WorkshopMenuStyle.BtnSelectedTop;
                        bot = hovered ? new Color(0.13f, 0.27f, 0.29f, 0.96f) : WorkshopMenuStyle.BtnSelectedBot;
                        border = WorkshopMenuStyle.BtnSelectedBorder;
                        labelColor = WorkshopMenuStyle.TextPrimary;
                        iconColor = WorkshopMenuStyle.TextTeal;
                    }
                    else
                    {
                        top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? WorkshopMenuStyle.BtnSecHoverTop : new Color(0.10f, 0.14f, 0.18f, 0.30f);
                        bot = down ? WorkshopMenuStyle.BtnSecHoverBot : hovered ? WorkshopMenuStyle.BtnSecHoverBot : new Color(0.08f, 0.11f, 0.15f, 0.36f);
                        border = hovered ? WorkshopMenuStyle.GlassBorderBright : new Color(0.78f, 0.88f, 0.95f, 0.08f);
                        labelColor = hovered ? WorkshopMenuStyle.TextPrimary : WorkshopMenuStyle.TextSecondary;
                        iconColor = hovered ? WorkshopMenuStyle.TextPrimary : WorkshopMenuStyle.TextMuted;
                    }
                    break;

                case GlassButtonRole.Danger:
                    top = down ? new Color(0.68f, 0.22f, 0.20f, 0.98f) : hovered ? WorkshopMenuStyle.BtnDangerHoverTop : WorkshopMenuStyle.BtnDangerTop;
                    bot = down ? WorkshopMenuStyle.BtnDangerHoverTop : hovered ? new Color(0.42f, 0.14f, 0.13f, 0.96f) : WorkshopMenuStyle.BtnDangerBot;
                    border = hovered ? new Color(1f, 0.56f, 0.52f, 0.85f) : WorkshopMenuStyle.BtnDangerBorder;
                    labelColor = hovered ? WorkshopMenuStyle.TextPrimary : WorkshopMenuStyle.TextDanger;
                    iconColor = labelColor;
                    break;

                case GlassButtonRole.Subtle:
                    top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? WorkshopMenuStyle.BtnSecHoverTop : WorkshopMenuStyle.BtnSubtleTop;
                    bot = down ? WorkshopMenuStyle.BtnSecHoverBot : hovered ? WorkshopMenuStyle.BtnSecHoverBot : WorkshopMenuStyle.BtnSubtleBot;
                    border = hovered ? WorkshopMenuStyle.GlassBorderBright : new Color(0.78f, 0.88f, 0.95f, 0.12f);
                    labelColor = hovered ? WorkshopMenuStyle.TextPrimary : WorkshopMenuStyle.TextSecondary;
                    iconColor = hovered ? WorkshopMenuStyle.TextAmber : WorkshopMenuStyle.TextSecondary;
                    break;

                case GlassButtonRole.ToggleRow:
                    top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? new Color(0.165f, 0.228f, 0.285f, 0.90f) : WorkshopMenuStyle.GlassSubCardTop;
                    bot = down ? WorkshopMenuStyle.BtnSecHoverBot : hovered ? new Color(0.115f, 0.168f, 0.218f, 0.94f) : WorkshopMenuStyle.GlassSubCardBot;
                    border = hovered ? WorkshopMenuStyle.GlassBorderBright : WorkshopMenuStyle.GlassBorder;
                    labelColor = WorkshopMenuStyle.TextPrimary;
                    iconColor = selected ? WorkshopMenuStyle.TextTeal : (hovered ? WorkshopMenuStyle.TextPrimary : WorkshopMenuStyle.TextSecondary);
                    break;

                default: // Secondary
                    if (selected)
                    {
                        top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? new Color(0.19f, 0.39f, 0.40f, 0.96f) : WorkshopMenuStyle.BtnSelectedTop;
                        bot = down ? WorkshopMenuStyle.BtnSelectedTop : hovered ? new Color(0.12f, 0.28f, 0.30f, 0.96f) : WorkshopMenuStyle.BtnSelectedBot;
                        border = hovered ? new Color(0.45f, 0.94f, 0.88f, 0.88f) : WorkshopMenuStyle.BtnSelectedBorder;
                        labelColor = WorkshopMenuStyle.TextPrimary;
                        iconColor = WorkshopMenuStyle.TextTeal;
                    }
                    else
                    {
                        top = down ? WorkshopMenuStyle.BtnSecDownTop : hovered ? WorkshopMenuStyle.BtnSecHoverTop : WorkshopMenuStyle.BtnSecTop;
                        bot = down ? WorkshopMenuStyle.BtnSecHoverBot : hovered ? WorkshopMenuStyle.BtnSecHoverBot : WorkshopMenuStyle.BtnSecBot;
                        border = hovered ? WorkshopMenuStyle.GlassBorderBright : WorkshopMenuStyle.GlassBorder;
                        labelColor = WorkshopMenuStyle.TextPrimary;
                        iconColor = hovered ? WorkshopMenuStyle.TextAmber : WorkshopMenuStyle.TextSecondary;
                    }
                    break;
            }

            WorkshopMenuStyle.ApplyGlassProperties(TargetRenderer, glassW, glassH, glassRadius, glassBorder,
                top, bot, border, WorkshopMenuStyle.GlassHighlight, 0f, 0f, sheen);

            if (legend) legend.color = labelColor;
            if (subtitle) subtitle.color = subColor;
            if (iconObject) WorkshopMenuStyle.TintIcon(iconObject, iconColor);
            if (selectionMark) selectionMark.SetActive(selected);
        }

        void RefreshSurface()
        {
            bool down = Time.unscaledTime < pressedUntil;
            bool hovered = hoverFrame == Time.frameCount;
            var fill = primary
                ? down ? WorkshopMenuStyle.Down : hovered ? WorkshopMenuStyle.PrimaryHover : WorkshopMenuStyle.Amber
                : down ? WorkshopMenuStyle.SecondaryDown : hovered ? WorkshopMenuStyle.Hover : WorkshopMenuStyle.Inset;
            var material = WorkshopMenuStyle.Ink(fill);
            if (painted != material)
            {
                TargetRenderer.sharedMaterial = painted = material;
            }
            legend.color = primary ? ((Color)WorkshopMenuStyle.InkDark).linear :
                secondary && !hovered && !down ? WorkshopMenuStyle.Muted : WorkshopMenuStyle.Paper;
            if (selectionMark) selectionMark.SetActive(selected);
        }

        internal void ClearPointerState()
        {
            hoverFrame = -1;
            pressedUntil = 0;
            lastVisualState = -1;
        }

        protected override void OnDisable()
        {
            ClearPointerState();
            base.OnDisable();
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (isActiveAndEnabled) { WorkshopAtmosphere.PlayUiClick(); Pressed?.Invoke(); }
        }
    }
}
