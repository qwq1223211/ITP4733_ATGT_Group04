using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace CarRepair.Editor
{
    /// <summary>
    /// The workshop rig ships Near-Far Interactors without a visible ray, which makes a
    /// world-space screen impossible to aim at. This adds the same line visual the teleport
    /// interactor uses and switches on the haptic cues so a hit is felt as well as seen.
    /// </summary>
    public static class ShopRaySetup
    {
        [MenuItem("Tools/CarRepair/Enable Shop Pointer Rays")]
        public static void EnablePointerRays()
        {
            int touched = 0;
            foreach (var interactor in Object.FindObjectsOfType<NearFarInteractor>(true))
            {
                if (interactor == null) continue;
                Configure(interactor);
                touched++;
            }
            if (touched == 0)
            {
                Debug.LogWarning("No NearFarInteractor found in the open scene.");
                return;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Shop] Pointer rays enabled on " + touched + " controller interactor(s).");
        }

        static void Configure(NearFarInteractor interactor)
        {
            var host = interactor.gameObject;

            // 1) A line renderer that the XR Interaction Toolkit can drive. The material comes
            //    from the teleport interactor so the pointer matches the rest of the rig.
            if (!host.TryGetComponent(out LineRenderer line))
            {
                line = host.AddComponent<LineRenderer>();
                line.material = BorrowLineMaterial(interactor);
                line.widthMultiplier = .006f;
                line.useWorldSpace = true;
                line.positionCount = 0;
                line.numCornerVertices = 4;
                line.numCapVertices = 4;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.textureMode = LineTextureMode.Stretch;
                line.alignment = LineAlignment.View;
                line.colorGradient = AimGradient();
            }

            // 2) The visual driver, styled like a pointing ray rather than a teleport arc.
            if (!host.TryGetComponent(out XRInteractorLineVisual visual))
                visual = host.AddComponent<XRInteractorLineVisual>();

            var so = new SerializedObject(visual);
            so.FindProperty("m_LineWidth")!.floatValue = .006f;
            so.FindProperty("m_OverrideInteractorLineLength")!.boolValue = false;
            so.FindProperty("m_AutoAdjustLineLength")!.boolValue = false;
            so.FindProperty("m_UseDistanceToHitAsMaxLineLength")!.boolValue = true;
            so.FindProperty("m_StopLineAtFirstRaycastHit")!.boolValue = true;
            so.FindProperty("m_StopLineAtSelection")!.boolValue = false;
            so.FindProperty("m_LineBendRatio")!.floatValue = .1f;
            so.FindProperty("m_SetLineColorGradient")!.boolValue = true;
            so.FindProperty("m_Reticle")!.objectReferenceValue = null;
            so.FindProperty("m_BlockedReticle")!.objectReferenceValue = null;
            so.FindProperty("m_OverrideInteractorLineOrigin")!.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 3) Haptics so a hit is felt even when the screen is out of view.
            var iso = new SerializedObject(interactor);
            SetBool(iso, "m_PlayHapticsOnHoverEntered", true);
            SetFloat(iso, "m_HapticHoverEnterIntensity", .15f);
            SetFloat(iso, "m_HapticHoverEnterDuration", .04f);
            SetBool(iso, "m_PlayHapticsOnSelectEntered", true);
            SetFloat(iso, "m_HapticSelectEnterIntensity", .6f);
            SetFloat(iso, "m_HapticSelectEnterDuration", .08f);
            SetBool(iso, "m_PlayHapticsOnSelectExited", false);
            // Trigger while pointing is more forgiving than a pure state change.
            var trigger = iso.FindProperty("m_SelectActionTrigger");
            if (trigger != null) trigger.intValue = 1;
            iso.ApplyModifiedPropertiesWithoutUndo();
        }

        static Material BorrowLineMaterial(NearFarInteractor interactor)
        {
            // Reuse whatever material the rig's teleport ray uses (Unity's built-in line).
            foreach (var ray in interactor.GetComponentsInParent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(true))
            {
                var lr = ray.GetComponent<LineRenderer>();
                if (lr != null && lr.sharedMaterial != null) return lr.sharedMaterial;
            }
            foreach (var ray in Object.FindObjectsOfType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>(true))
            {
                var lr = ray.GetComponent<LineRenderer>();
                if (lr != null && lr.sharedMaterial != null) return lr.sharedMaterial;
            }
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            return new Material(shader) { color = Color.white };
        }

        static void SetBool(SerializedObject so, string path, bool value)
        {
            var p = so.FindProperty(path);
            if (p != null) p.boolValue = value;
        }

        static void SetFloat(SerializedObject so, string path, float value)
        {
            var p = so.FindProperty(path);
            if (p != null) p.floatValue = value;
        }

        static Gradient AimGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color32(224, 159, 62, 255), 0f), new GradientColorKey(new Color32(234, 224, 200, 255), 1f) },
                new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}
