using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    /// <summary>Dedicated push target, separate from levers selected with a grip.</summary>
    public sealed class WorkshopPushButton : XRSimpleInteractable
    {
        public Action Pressed { get; set; }
        public float MaxRayDistance { get; set; } = 1.75f;
        public Func<string> PromptProvider { get; set; }
        public Action<bool> RayHovered { get; set; }

        TextMeshPro legend;
        GameObject selectionMark;
        bool primary, selected, secondary;
        int hoverFrame=-1;
        float pressedUntil;
        Material painted;

        internal void Style(TextMeshPro text, GameObject mark, bool important, bool current, bool quiet=false)
        {
            legend=text;
            selectionMark=mark;
            primary=important;
            selected=current;
            secondary=quiet;
            RefreshSurface();
        }

        internal void PointAt(bool down)
        {
            hoverFrame=Time.frameCount;
            if(down) pressedUntil=Time.unscaledTime+.12f;
        }

        void LateUpdate()
        {
            if(legend) RefreshSurface();
        }

        void RefreshSurface()
        {
            bool down=Time.unscaledTime<pressedUntil;
            bool hovered=hoverFrame==Time.frameCount;
            var fill=primary
                ? down ? WorkshopMenuStyle.Down : hovered ? WorkshopMenuStyle.PrimaryHover : WorkshopMenuStyle.Amber
                : down ? WorkshopMenuStyle.SecondaryDown : hovered ? WorkshopMenuStyle.Hover : WorkshopMenuStyle.Inset;
            var material=WorkshopMenuStyle.Ink(fill);
            if(painted!=material)
            {
                GetComponent<Renderer>().sharedMaterial=painted=material;
            }
            legend.color=primary ? ((Color)WorkshopMenuStyle.InkDark).linear :
                secondary && !hovered && !down ? WorkshopMenuStyle.Muted : WorkshopMenuStyle.Paper;
            if(selectionMark) selectionMark.SetActive(selected);
        }

        internal void ClearPointerState()
        {
            hoverFrame=-1;
            pressedUntil=0;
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
