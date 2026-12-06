using System;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Cohesive module for Car #2's 3D OHC camshaft cylinder head interior & microfiber oil-sludge wiping step.
    /// </summary>
    public sealed class CamshaftWipeModule
    {
        readonly WorkshopShift shift;
        readonly AshfordServiceCar car;
        readonly Transform headTarget;
        readonly GameObject oilResidueGroup;

        public WorkshopGrab RagGrab { get; }
        public bool SurfaceWiped { get; private set; }
        public Action WipedClean { get; set; }

        float wipeProgress;
        bool ragTouching;
        Vector3 lastRagLocalPos;

        public CamshaftWipeModule(WorkshopShift owner, AshfordServiceCar vehicle, WorkshopCartController repo,
            Transform coverSeat, Transform extractedRagVisual, Func<Transform, Vector3, WorkshopGrab> makeGrab)
        {
            shift = owner;
            car = vehicle;
            headTarget = coverSeat;

            var camHeadAnchor = repo.Own(car.Frame, "OHC camshaft valvetrain interior", new Vector3(0f, .758f, 1.415f));
            OverhaulPartLibrary.Spawn("CamshaftHeadInterior", camHeadAnchor);

            oilResidueGroup = repo.Own(car.Frame, "Cylinder head oil residue", new Vector3(0f, .769f, 1.415f)).gameObject;
            foreach (float sx in new[] { -.188f, .188f })
            {
                var strip = Box(oilResidueGroup.transform, "Oil leak strip", new Vector3(sx, 0f, 0f), new Vector3(.028f, .005f, .52f), Color.black);
                strip.GetComponent<Collider>().enabled = false;
                strip.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.OilSheenMat;
            }
            foreach (float sz in new[] { -.255f, .255f })
            {
                var strip = Box(oilResidueGroup.transform, "Oil leak end", new Vector3(0f, 0f, sz), new Vector3(.40f, .005f, .028f), Color.black);
                strip.GetComponent<Collider>().enabled = false;
                strip.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.OilSheenMat;
            }

            var ragRest = repo.CreateDeckSlot("Oil rag slot", new Vector2(.19f, -.47f), new Vector2(.16f, .12f),
                CartSlotKind.ToolRest, "OIL RAG", "擦油布", .024f);
            var ragRoot = repo.Own(ragRest, "Shop oil wipe rag", Vector3.zero);
            if (extractedRagVisual)
            {
                extractedRagVisual.SetParent(ragRoot, false);
                extractedRagVisual.localPosition = Vector3.zero;
            }
            else
            {
                var rb = Box(ragRoot, "Fallback rag", Vector3.zero, new Vector3(.14f, .022f, .14f), Color.white);
                rb.GetComponent<Collider>().enabled = false;
                rb.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.MicrofiberClothMat;
            }
            RagGrab = makeGrab(ragRoot, new Vector3(.15f, .042f, .15f));
            RagGrab.Released = g => PartPlacementHelper.ReleaseExtractedPart(shift, g, ragRest, allowScrapBin: false);
            RagGrab.ReturnHome = g => { if (ragRest) g.Dock(ragRest, Vector3.zero, Quaternion.identity); };
        }

        public void ResetTouch() => ragTouching = false;

        public void Tick(bool canSample)
        {
            if (!canSample || SurfaceWiped || !RagGrab || !RagGrab.Held)
            {
                ragTouching = false;
                return;
            }
            Vector3 p = car.Frame.InverseTransformPoint(RagGrab.transform.position);
            bool onRim = Mathf.Abs(p.x) < .30f && Mathf.Abs(p.y - .77f) < .12f && Mathf.Abs(p.z - 1.415f) < .36f;
            if (onRim && ragTouching)
            {
                float d = Vector3.Distance(p, lastRagLocalPos);
                if (d < .07f)
                {
                    wipeProgress += d * (shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 1.8f : 1.15f);
                    float remain = Mathf.Clamp01(1f - wipeProgress / .20f);
                    if (oilResidueGroup) oilResidueGroup.transform.localScale = new Vector3(1f, remain, 1f);
                    if (wipeProgress >= .20f)
                    {
                        SurfaceWiped = true;
                        if (oilResidueGroup) oilResidueGroup.SetActive(false);
                        WorkshopAtmosphere.CelebrateStep(headTarget.position);
                        if (shift.Player) shift.Player.Pulse(RagGrab.transform, .28f, .045f);
                        WipedClean?.Invoke();
                    }
                }
            }
            ragTouching = onRim;
            lastRagLocalPos = p;
        }
    }
}
