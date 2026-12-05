using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>
    /// Unified physical part-release & translucent fit-ghost system shared across Car #1, Car #2, and Car #3.
    /// Guarantees removed parts NEVER teleport back inside the vehicle when set down or passed between hands,
    /// while supporting effortless drop anywhere on the rolling cart / scrap bin or natural gravity + Force-Pull.
    /// </summary>
    internal static class PartPlacementHelper
    {
        /// <summary>True when a world point lies over any part of the rolling tool cart (with generous 28cm halo) or near the shop scrap bin.</summary>
        public static bool IsNearCartOrBin(WorkshopShift shift, Vector3 worldPos)
        {
            if (!shift) return false;
            if (shift.Cart)
            {
                var counter = shift.Cart.Find("Counter");
                var box = counter ? counter.GetComponent<BoxCollider>() : null;
                if (box)
                {
                    Vector3 local = shift.Cart.InverseTransformPoint(worldPos);
                    if (Mathf.Abs(local.x) <= .64f && Mathf.Abs(local.z) <= .88f && local.y >= .52f && local.y <= 1.48f)
                        return true;
                }
                else if (Vector3.Distance(worldPos, shift.Cart.position + Vector3.up * .85f) < .75f)
                {
                    return true;
                }
            }
            // Also accept dropping old parts into/above the shop's USED PARTS / ScrapBin!
            var props = shift.Cart ? shift.Cart.parent : null;
            var scrap = props && props.parent ? props.parent.Find("ScrapBin") : null;
            if (scrap && Vector3.Distance(Vector3.ProjectOnPlane(worldPos - scrap.position, Vector3.up), Vector3.zero) < .52f &&
                worldPos.y >= .20f && worldPos.y <= 1.45f)
                return true;
            return false;
        }

        /// <summary>
        /// Releases an ALREADY-EXTRACTED old/removed part or trim cover:
        /// - If near ANY part of the rolling cart or scrap bin -> neatly docks onto cartSlot;
        /// - Otherwise -> rests physically where released via DropFreely (seat, floor, fender, or hand-swap!) with 4.5m Force-Pull active!
        /// NEVER teleports the part back inside the car!
        /// </summary>
        public static void ReleaseExtractedPart(WorkshopShift shift, WorkshopGrab grab, Transform cartSlot,
            Quaternion? slotLocalRot = null, Action onSettledOnCart = null)
        {
            if (!grab) return;
            Quaternion rot = slotLocalRot ?? Quaternion.identity;
            if (cartSlot)
                grab.ReturnHome = g => { if (cartSlot) g.Dock(cartSlot, Vector3.zero, rot); };

            if (cartSlot && IsNearCartOrBin(shift, grab.transform.position))
            {
                grab.Dock(cartSlot, Vector3.zero, rot);
                if (shift && shift.Player) shift.Player.Pulse(cartSlot, .24f, .04f);
                WorkshopAtmosphere.PlayUiClick();
                onSettledOnCart?.Invoke();
            }
            else
            {
                EnsureSafePhysicalCollider(grab);
                grab.DropFreely(shift ? shift.Player : null);
            }
        }

        /// <summary>
        /// Releases an installable replacement part or removable cover:
        /// - If within snapRadius of targetSeat (and prerequisites pass) -> snaps cleanly into targetSeat;
        /// - If near cart -> docks back on cartSlot;
        /// - Otherwise -> rests physically via DropFreely so hand-switching or setting down never teleports 3m away!
        /// </summary>
        public static bool ReleaseInstallablePart(WorkshopShift shift, WorkshopGrab grab,
            Transform targetSeat, float snapRadius, Transform cartSlot, Quaternion? cartLocalRot = null,
            Func<bool> canInstall = null, Action onInstalled = null, Action onBlocked = null)
        {
            if (!grab) return false;
            Quaternion cRot = cartLocalRot ?? Quaternion.identity;
            if (cartSlot)
                grab.ReturnHome = g => { if (cartSlot) g.Dock(cartSlot, Vector3.zero, cRot); };

            if (targetSeat && Vector3.Distance(grab.transform.position, targetSeat.position) <= snapRadius)
            {
                if (canInstall == null || canInstall())
                {
                    grab.Dock(targetSeat, Vector3.zero, Quaternion.identity);
                    if (shift && shift.Player) shift.Player.Pulse(targetSeat, .30f, .045f);
                    onInstalled?.Invoke();
                    return true;
                }
                onBlocked?.Invoke();
            }

            if (cartSlot && IsNearCartOrBin(shift, grab.transform.position))
            {
                grab.Dock(cartSlot, Vector3.zero, cRot);
            }
            else
            {
                EnsureSafePhysicalCollider(grab);
                grab.DropFreely(shift ? shift.Player : null);
            }
            return false;
        }

        static void EnsureSafePhysicalCollider(WorkshopGrab grab)
        {
            // Trigger-only colliders would fall through the floor if rigidbody gravity activates; ensure non-trigger solid box exists.
            foreach (var col in grab.GetComponentsInChildren<Collider>())
                if (col && col.enabled && !col.isTrigger) return;
            var solid = grab.gameObject.AddComponent<BoxCollider>();
            var trigger = grab.GetComponent<BoxCollider>();
            if (trigger && trigger != solid)
            {
                solid.center = trigger.center;
                solid.size = Vector3.Max(trigger.size * .85f, new Vector3(.04f, .025f, .04f));
            }
            else solid.size = new Vector3(.08f, .04f, .08f);
        }
    }

    /// <summary>Translucent target silhouette that glows green when a held replacement part enters snap range.</summary>
    internal sealed class PartFitGhost
    {
        readonly GameObject root;
        readonly MeshRenderer[] renderers;
        readonly Transform seat;
        bool lastAligned;

        public PartFitGhost(Transform targetSeat, Transform visualTemplate, float uniformScale = 1f)
        {
            seat = targetSeat;
            root = WorkshopProps.Node(targetSeat, targetSeat.name + " fit ghost", Vector3.zero);
            root.layer = 2;
            root.transform.localScale = Vector3.one * uniformScale;
            if (visualTemplate)
            {
                foreach (var mf in visualTemplate.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf || !mf.sharedMesh) continue;
                    var child = WorkshopProps.Node(root.transform, mf.name + "_ghost", Vector3.zero);
                    child.layer = 2;
                    var rel = visualTemplate.InverseTransformPoint(mf.transform.position);
                    var relRot = Quaternion.Inverse(visualTemplate.rotation) * mf.transform.rotation;
                    child.transform.SetLocalPositionAndRotation(rel, relRot);
                    Vector3 ls = mf.transform.lossyScale;
                    Vector3 ts = visualTemplate.lossyScale;
                    child.transform.localScale = new Vector3(
                        Mathf.Abs(ts.x) > 1e-4f ? ls.x / ts.x : ls.x,
                        Mathf.Abs(ts.y) > 1e-4f ? ls.y / ts.y : ls.y,
                        Mathf.Abs(ts.z) > 1e-4f ? ls.z / ts.z : ls.z);
                    child.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                    var mr = child.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }
            renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            ApplyMat(false);
            root.SetActive(false);
        }

        void ApplyMat(bool aligned)
        {
            lastAligned = aligned;
            var mat = GhostMatAccessor.Get(aligned);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i]) renderers[i].sharedMaterial = mat;
        }

        public void Refresh(bool shouldShow, Vector3 heldWorldPos, float snapRadius)
        {
            if (!root || !seat) return;
            if (!shouldShow)
            {
                if (root.activeSelf) root.SetActive(false);
                return;
            }
            if (!root.activeSelf) root.SetActive(true);
            bool aligned = Vector3.Distance(heldWorldPos, seat.position) <= snapRadius;
            if (aligned != lastAligned) ApplyMat(aligned);
        }

        internal static class GhostMatAccessor
        {
            static Material amber, green;
            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Reset() { amber = green = null; }

            public static Material Get(bool aligned)
            {
                ref Material mat = ref (aligned ? ref green : ref amber);
                if (mat) return mat;
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader) { name = aligned ? "FitGhost_Green" : "FitGhost_Amber" };
                Color col = aligned ? new Color(.20f, .88f, .56f, .46f) : new Color(.96f, .64f, .20f, .30f);
                mat.color = col;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_Surface"))
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", aligned ? new Color(.08f, .45f, .25f) : new Color(.35f, .20f, .04f));
                }
                return mat;
            }
        }
    }
}
