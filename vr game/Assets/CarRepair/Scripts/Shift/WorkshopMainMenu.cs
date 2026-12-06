using TMPro;
using static CarRepair.WorkshopMenuStyle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using UnityEngine.XR;
using XRController = UnityEngine.InputSystem.XR.XRController;

namespace CarRepair
{
    [RequireComponent(typeof(Camera))]
    public sealed class WorkshopMainMenu : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/Main Menu.unity";
        public const string WorkshopPath = "Assets/Scenes/VR game.unity";

        const float PanelDistance = 1.48f;
        const float ConsoleW = 1.38f;
        const float ConsoleH = 0.72f;

        Camera view, overlayView;
        Transform panel, space;
        GameObject homeGroup;
        WorkshopSettingsView settingsView;

        // Top bar
        TextMeshPro brandLabel, englishLabel, chineseLabel;
        GameObject englishKey, chineseKey;

        // Home left column
        TextMeshPro titleLabel, subtitleLabel, startLabel, settingsLabel, exitLabel, helpLabel;
        GameObject startKey, startIcon, settingsKey, settingsIcon, settingsChevron, exitKey, exitIcon;

        // Home right cinema preview
        TextMeshPro videoBadgeLabel, videoCaptionLabel;
        VideoPlayer openingVideo;
        RenderTexture openingFeed;
        Material openingMaterial;

        LineRenderer[] pointers;
        readonly bool[] armed = new bool[2], startArmed = new bool[2], backArmed = new bool[2];
        bool aligned, loading, ready, showingSettings;
        float anchorEyeHeight, spaceLift;
        UnityEngine.XR.InputDevice head;

        void Start()
        {
            if (!GetComponent<WorkshopAtmosphere>()) gameObject.AddComponent<WorkshopAtmosphere>();
            view = GetComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color32(18, 22, 26, 255);
            view.cullingMask = WorkshopMenuStyle.Mask;
            view.nearClipPlane = .03f;

            // Setup dedicated URP Overlay Camera for Layer 30 so background car glass & wall signs NEVER bleed over the menu
            var overlayGo = new GameObject("Main menu overlay camera");
            overlayGo.transform.SetParent(transform, false);
            overlayView = overlayGo.AddComponent<Camera>();
            overlayView.CopyFrom(view);
            overlayView.cullingMask = WorkshopMenuStyle.Mask;
            var overlayData = overlayView.GetUniversalAdditionalCameraData();
            overlayData.renderType = CameraRenderType.Overlay;
            overlayData.renderShadows = false;
            overlayData.renderPostProcessing = false;
            var baseData = view.GetUniversalAdditionalCameraData();
            if (!baseData.cameraStack.Contains(overlayView))
                baseData.cameraStack.Add(overlayView);
            overlayView.enabled = false;

            panel = new GameObject("Workshop entry").transform;
            PlacePanel(transform.position, transform.rotation);

            BuildConsole();

            WorkshopLocale.Changed += RefreshText;
            RefreshText();

            pointers = new[] { WorkshopMenuStyle.NewRay(null, TextPrimary), WorkshopMenuStyle.NewRay(null, Amber) };
            WorkshopMenuStyle.MarkLayer(panel);
            panel.gameObject.SetActive(false);

            SceneManager.sceneLoaded += PreviewLoaded;
            SceneManager.LoadSceneAsync(WorkshopPath, LoadSceneMode.Additive);
        }

        void BuildConsole()
        {
            // Main unified frosted glass console shell with soft ambient drop shadow & subtle amber top hairline
            GlassCard(panel, "Main Console Shell", new Vector3(0f, 0f, 0.018f),
                ConsoleW, ConsoleH, 0.028f,
                GlassShellTop, GlassShellBot, GlassBorderBright, 0.0022f,
                0.026f, 0.42f, 0.09f, false, 0.85f, (Color)Amber, GlassLayer.Shell);

            // Top header bar (brand mark left + EN/中文 language capsule right)
            float headerY = ConsoleH * 0.5f - 0.056f;
            float leftMargin = -ConsoleW * 0.5f + 0.054f;
            float rightMargin = ConsoleW * 0.5f - 0.054f;

            // Glowing amber status pill dot
            GlassCard(panel, "Brand Dot", new Vector3(leftMargin + 0.006f, headerY, 0.004f),
                0.011f, 0.011f, 0.0055f, Amber, Amber, Color.white * 0.6f, 0.0008f, 0f, 0f, 0.1f, false, 0f, null, GlassLayer.Accent);

            brandLabel = CreateText(panel, "Brand Header", new Vector3(leftMargin + 0.022f, headerY, -0.004f),
                0.68f, 0.036f, 0.020f, TextAmber, TextAlignmentOptions.MidlineLeft, false, true, 6f);

            // Compact top-right language capsule
            float langBoxW = 0.244f;
            float langBoxH = 0.044f;
            float langCenterX = rightMargin - langBoxW * 0.5f;
            GlassCard(panel, "Language Capsule Track", new Vector3(langCenterX, headerY, 0.008f),
                langBoxW, langBoxH, langBoxH * 0.5f,
                GlassSidebarTop, GlassSidebarBot, GlassBorder, 0.0016f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.SubCard);

            float halfLangW = (langBoxW - 0.010f) * 0.5f;
            float langBtnH = langBoxH - 0.008f;
            englishKey = GlassCard(panel, "English", new Vector3(langCenterX - halfLangW * 0.5f - 0.001f, headerY, 0.003f),
                halfLangW, langBtnH, langBtnH * 0.5f,
                BtnSubtleTop, BtnSubtleBot, GlassBorder, 0.0014f, 0f, 0f, 0.05f, true, 0f, null, GlassLayer.Control);
            englishLabel = CreateText(panel, "English Label", new Vector3(langCenterX - halfLangW * 0.5f - 0.001f, headerY, -0.004f),
                halfLangW * 0.88f, langBtnH * 0.78f, 0.020f, TextPrimary, TextAlignmentOptions.Center, false, true);
            englishLabel.text = "English";
            WorkshopProps.Button(englishKey, () => WorkshopLocale.SetChinese(false));

            chineseKey = GlassCard(panel, "Chinese", new Vector3(langCenterX + halfLangW * 0.5f + 0.001f, headerY, 0.003f),
                halfLangW, langBtnH, langBtnH * 0.5f,
                BtnSubtleTop, BtnSubtleBot, GlassBorder, 0.0014f, 0f, 0f, 0.05f, true, 0f, null, GlassLayer.Control);
            chineseLabel = CreateText(panel, "Chinese Label", new Vector3(langCenterX + halfLangW * 0.5f + 0.001f, headerY, -0.004f),
                halfLangW * 0.88f, langBtnH * 0.78f, 0.020f, TextPrimary, TextAlignmentOptions.Center, false, true);
            chineseLabel.text = "简体中文";
            WorkshopProps.Button(chineseKey, () => WorkshopLocale.SetChinese(true));

            // Hairline divider beneath top bar
            float divY = ConsoleH * 0.5f - 0.104f;
            GlassCard(panel, "Header Divider", new Vector3(0f, divY, 0.009f),
                ConsoleW - 0.108f, 0.0018f, 0.0009f, GlassDivider, GlassDivider, GlassDivider, 0f, 0f, 0f, 0f, false, 0f, null, GlassLayer.SubCard);

            // Home content group (hidden when Settings view is active)
            homeGroup = WorkshopProps.Node(panel, "Home View", Vector3.zero);
            BuildHomeColumns(leftMargin, rightMargin, divY);

            // Integrated 3-tab Settings View inside the same shell below header
            float settingsAreaH = ConsoleH - 0.114f;
            settingsView = new WorkshopSettingsView(panel, ConsoleW, settingsAreaH, null, () => ShowSettings(false), RefreshText);
            settingsView.Root.transform.localPosition = new Vector3(0f, -0.052f, 0f);
            settingsView.SetVisible(false);
        }

        void BuildHomeColumns(float leftMargin, float rightMargin, float topLimitY)
        {
            float contentW = rightMargin - leftMargin;
            float leftColW = contentW * 0.405f;
            float colGap = contentW * 0.042f;
            float rightColW = contentW - leftColW - colGap;

            float leftColCenter = leftMargin + leftColW * 0.5f;
            float rightColCenter = leftMargin + leftColW + colGap + rightColW * 0.5f;
            float bottomMargin = -ConsoleH * 0.5f + 0.048f;

            // --- LEFT COLUMN: Hero Title + CTA Buttons + Subtle Exit & Hint ---
            titleLabel = CreateText(homeGroup.transform, "Hero Title",
                new Vector3(leftMargin, topLimitY - 0.072f, -0.004f),
                leftColW, 0.088f, 0.068f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true);

            subtitleLabel = CreateText(homeGroup.transform, "Hero Subtitle",
                new Vector3(leftMargin, topLimitY - 0.132f, -0.004f),
                leftColW, 0.044f, 0.024f, TextSecondary, TextAlignmentOptions.MidlineLeft, false, false);

            // Primary CTA: Enter Workshop
            float ctaH = 0.096f;
            float ctaY = topLimitY - 0.244f;
            startKey = GlassCard(homeGroup.transform, "Start shift", new Vector3(leftColCenter, ctaY, 0.003f),
                leftColW, ctaH, 0.016f,
                BtnPrimaryTop, BtnPrimaryBot, new Color(1f, 0.88f, 0.60f, 0.65f), 0.0020f, 0f, 0f, 0.12f, true, 0f, null, GlassLayer.Control);
            startIcon = IconQuad(homeGroup.transform, "Start Icon",
                new Vector3(leftMargin + 0.044f, ctaY, -0.002f), 0.036f, UiIcon.Play, InkDark);
            startLabel = CreateText(homeGroup.transform, "Start Label",
                new Vector3(leftMargin + 0.082f, ctaY, -0.004f),
                leftColW - 0.105f, ctaH * 0.72f, 0.038f, InkDark, TextAlignmentOptions.MidlineLeft, false, true);
            WorkshopProps.Button(startKey, StartShift)
                .StyleGlass(startLabel, leftColW, ctaH, 0.016f, GlassButtonRole.Primary, false, startIcon);

            // Secondary Button: Settings
            float secH = 0.078f;
            float secY = ctaY - ctaH * 0.5f - 0.022f - secH * 0.5f;
            settingsKey = GlassCard(homeGroup.transform, "Settings", new Vector3(leftColCenter, secY, 0.003f),
                leftColW, secH, 0.014f,
                BtnSecTop, BtnSecBot, GlassBorder, 0.0018f, 0f, 0f, 0.07f, true, 0f, null, GlassLayer.Control);
            settingsIcon = IconQuad(homeGroup.transform, "Settings Icon",
                new Vector3(leftMargin + 0.044f, secY, -0.002f), 0.032f, UiIcon.Settings, TextSecondary);
            settingsChevron = IconQuad(homeGroup.transform, "Settings Chevron",
                new Vector3(leftMargin + leftColW - 0.034f, secY, -0.002f), 0.024f, UiIcon.ChevronRight, TextMuted);
            settingsLabel = CreateText(homeGroup.transform, "Settings Label",
                new Vector3(leftMargin + 0.082f, secY, -0.004f),
                leftColW - 0.135f, secH * 0.72f, 0.031f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true);
            WorkshopProps.Button(settingsKey, () => ShowSettings(true))
                .StyleGlass(settingsLabel, leftColW, secH, 0.014f, GlassButtonRole.Secondary, false, settingsIcon);

            // Lightweight bottom Quit button + helper hint
            float exitW = leftColW * 0.44f;
            float exitH = 0.052f;
            float exitY = bottomMargin + exitH * 0.5f + 0.036f;
            exitKey = GlassCard(homeGroup.transform, "Quit", new Vector3(leftMargin + exitW * 0.5f, exitY, 0.003f),
                exitW, exitH, 0.011f,
                BtnSubtleTop, BtnSubtleBot, GlassBorder, 0.0014f, 0f, 0f, 0.04f, true, 0f, null, GlassLayer.Control);
            exitIcon = IconQuad(homeGroup.transform, "Exit Icon",
                new Vector3(leftMargin + 0.028f, exitY, -0.002f), 0.022f, UiIcon.Exit, TextSecondary);
            exitLabel = CreateText(homeGroup.transform, "Exit Label",
                new Vector3(leftMargin + 0.052f, exitY, -0.004f),
                exitW - 0.064f, exitH * 0.74f, 0.023f, TextSecondary, TextAlignmentOptions.MidlineLeft, false, true);
            WorkshopProps.Button(exitKey, QuitApplication)
                .StyleGlass(exitLabel, exitW, exitH, 0.011f, GlassButtonRole.Subtle, false, exitIcon);

            helpLabel = CreateText(homeGroup.transform, "Controls Hint",
                new Vector3(leftMargin, bottomMargin + 0.006f, -0.004f),
                leftColW, 0.032f, 0.019f, TextMuted, TextAlignmentOptions.MidlineLeft, false, false);

            // --- RIGHT COLUMN: Integrated Cinema Preview Card ---
            float cardH = topLimitY - bottomMargin - 0.024f;
            float cardCenterY = (topLimitY - 0.016f + bottomMargin) * 0.5f;
            GlassCard(homeGroup.transform, "Preview Card Frame", new Vector3(rightColCenter, cardCenterY, 0.009f),
                rightColW, cardH, 0.020f,
                GlassSubCardTop, GlassSubCardBot, GlassBorder, 0.0018f, 0f, 0f, 0.05f, false, 0f, null, GlassLayer.SubCard);

            float vidW = rightColW - 0.034f;
            float vidH = vidW * (9f / 16f);
            float maxVidH = cardH - 0.088f;
            if (vidH > maxVidH) { vidH = maxVidH; vidW = vidH * (16f / 9f); }
            float vidY = cardCenterY + 0.024f;

            AttachOpeningFilm(rightColCenter, vidY, vidW, vidH);

            // Top-left live preview badge pill over the video corner
            float badgeW = 0.250f;
            float badgeH = 0.038f;
            float badgeX = rightColCenter - vidW * 0.5f + badgeW * 0.5f + 0.016f;
            float badgeY = vidY + vidH * 0.5f - badgeH * 0.5f - 0.016f;
            GlassCard(homeGroup.transform, "Video Badge", new Vector3(badgeX, badgeY, 0.0002f),
                badgeW, badgeH, badgeH * 0.5f,
                new Color(0.05f, 0.08f, 0.11f, 0.84f), new Color(0.03f, 0.05f, 0.08f, 0.90f),
                BtnSelectedBorder, 0.0014f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.Accent);
            GlassCard(homeGroup.transform, "Video Badge Dot", new Vector3(badgeX - badgeW * 0.5f + 0.020f, badgeY, -0.001f),
                0.0095f, 0.0095f, 0.0047f, TextTeal, TextTeal, Color.white, 0.0005f, 0f, 0f, 0f, false, 0f, null, GlassLayer.Icon);
            videoBadgeLabel = CreateText(homeGroup.transform, "Video Badge Text",
                new Vector3(badgeX - badgeW * 0.5f + 0.036f, badgeY, -0.004f),
                badgeW - 0.046f, badgeH * 0.78f, 0.020f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true, 2f);

            // Subtle feature caption under the video
            videoCaptionLabel = CreateText(homeGroup.transform, "Video Caption",
                new Vector3(rightColCenter - vidW * 0.5f + 0.006f, cardCenterY - cardH * 0.5f + 0.034f, -0.004f),
                vidW - 0.012f, 0.036f, 0.020f, TextSecondary, TextAlignmentOptions.MidlineLeft, false, false);
        }

        void AttachOpeningFilm(float x, float y, float width, float height)
        {
            var clip = Resources.Load<VideoClip>("Video/OpeningCG");
            if (!clip) return;
            openingFeed = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "Opening CG feed",
                filterMode = FilterMode.Bilinear
            };
            openingFeed.Create();
            openingMaterial = CreateVideoMaterial(openingFeed);
            VideoCard(homeGroup.transform, "Opening film", new Vector3(x, y, 0.003f), width, height, 0.014f, openingMaterial, 0.08f);

            openingVideo = gameObject.AddComponent<VideoPlayer>();
            openingVideo.playOnAwake = true;
            openingVideo.source = VideoSource.VideoClip;
            openingVideo.clip = clip;
            openingVideo.renderMode = VideoRenderMode.RenderTexture;
            openingVideo.targetTexture = openingFeed;
            openingVideo.audioOutputMode = VideoAudioOutputMode.None;
            openingVideo.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            openingVideo.isLooping = true;
            openingVideo.skipOnDrop = true;
            openingVideo.Play();
        }

        void ShowSettings(bool show)
        {
            showingSettings = show;
            if (homeGroup) homeGroup.SetActive(!show);
            if (settingsView != null) settingsView.SetVisible(show);
        }

        void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void PreviewLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != WorkshopPath || mode != LoadSceneMode.Additive) return;
            SceneManager.sceneLoaded -= PreviewLoaded;
            GameObject shell = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "ShopRoot") shell = root;
                if (root.name == "ShopRoot" || root.name == "ShopGrade" || root.name == "ShopReflection" || !root.activeSelf) continue;
                root.SetActive(false);
            }

            var car = shell ? shell.GetComponentInChildren<AshfordServiceCar>() : null;
            if (!car)
            {
                Debug.LogError("The workshop preview could not find the parked Ashford.");
                return;
            }

            // Keep the parked car clear in the preview. Start loads a fresh gameplay scene.
            var bay = shell.transform.Find("05_Props/CarBay");
            if (bay)
            {
                HideWorkshopFixture(bay.Find("Repair parts cart"), false);
                HideWorkshopFixture(bay.Find("VehicleLift"), true);
            }
            SceneManager.SetActiveScene(scene);
            space = new GameObject("Menu tracking space").transform;
            SceneManager.MoveGameObjectToScene(space.gameObject, gameObject.scene);
            Vector3 position = car.Point(new Vector3(1.45f, 0, 5.48f));
            position.y = 0;
            var forward = Quaternion.AngleAxis(4f, Vector3.up) * -car.Frame.forward;
            space.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            transform.SetParent(space, false);
            transform.localPosition = new Vector3(0, 1.52f, 0);
            transform.localRotation = Quaternion.identity;
            PlacePanel(transform.position, transform.rotation);
            panel.gameObject.SetActive(true);
            RefreshText();
            view.cullingMask = ~WorkshopMenuStyle.Mask;
            if (overlayView)
            {
                overlayView.CopyFrom(view);
                overlayView.cullingMask = WorkshopMenuStyle.Mask;
                overlayView.enabled = true;
            }
            ready = true;
        }

        void HideWorkshopFixture(Transform fixture, bool retainTracks)
        {
            if (!fixture) return;
            foreach (var renderer in fixture.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || retainTracks && HydraulicLiftController.IsWheelTrack(renderer.name)) continue;
                renderer.enabled = false;
            }
        }

        void RefreshText()
        {
            bool zh = WorkshopLocale.Chinese;

            ApplyLocaleFont(brandLabel);
            ApplyLocaleFont(titleLabel);
            ApplyLocaleFont(subtitleLabel);
            ApplyLocaleFont(startLabel);
            ApplyLocaleFont(settingsLabel);
            ApplyLocaleFont(exitLabel);
            ApplyLocaleFont(helpLabel);
            ApplyLocaleFont(videoBadgeLabel);
            ApplyLocaleFont(videoCaptionLabel);
            ApplyLocaleFont(englishLabel, false);
            ApplyLocaleFont(chineseLabel, true);

            brandLabel.text = zh ? "ASHFORD 经典汽车维修站  ·  创于 1984" : "ASHFORD MOTOR SERVICE  ·  EST. 1984";
            titleLabel.text = zh ? "汽修车间" : "Workshop Shift";
            subtitleLabel.text = zh ? "VR 沉浸式经典车整备与机械维保" : "VR Classic Car Repair & Service Bay";
            startLabel.text = zh ? "进入车间" : "Enter Workshop";
            settingsLabel.text = zh ? "系统设置" : "Settings";
            exitLabel.text = zh ? "退出" : "Quit";
            helpLabel.text = zh ? "按 A / X 快速开始  ·  瞄准后扣扳机确认" : "Press A / X to start  ·  Point & trigger";
            videoBadgeLabel.text = zh ? "01 号工位  ·  实景预览" : "BAY 01  ·  PREVIEW";
            videoCaptionLabel.text = zh ? "3 辆待修经典车  ·  发动机 / 车厢 / 轮胎全流程作业" : "3 Classic Vehicles  ·  Engine · Cabin · Tyre Service";

            var enScale = englishKey.transform.localScale;
            var zhScale = chineseKey.transform.localScale;
            englishKey.GetComponent<WorkshopPushButton>().StyleGlass(englishLabel, enScale.x, enScale.y, enScale.y * 0.5f,
                !zh ? GlassButtonRole.Selected : GlassButtonRole.Subtle, !zh);
            chineseKey.GetComponent<WorkshopPushButton>().StyleGlass(chineseLabel, zhScale.x, zhScale.y, zhScale.y * 0.5f,
                zh ? GlassButtonRole.Selected : GlassButtonRole.Subtle, zh);

            if (settingsView != null && showingSettings) settingsView.Refresh();
        }

        void OnDestroy()
        {
            WorkshopLocale.Changed -= RefreshText;
            SceneManager.sceneLoaded -= PreviewLoaded;
            if (openingVideo) openingVideo.Stop();
            if (openingFeed) { openingFeed.Release(); Destroy(openingFeed); }
            if (openingMaterial) Destroy(openingMaterial);
            if (overlayView && view)
                view.GetUniversalAdditionalCameraData()?.cameraStack.Remove(overlayView);
        }

        void PlacePanel(Vector3 eye, Quaternion rotation)
        {
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < .02f)
                forward = Vector3.Cross(rotation * Vector3.right, Vector3.up);
            if (forward.sqrMagnitude < .02f) forward = Vector3.forward;
            forward.Normalize();
            panel.SetPositionAndRotation(eye + forward * PanelDistance, Quaternion.LookRotation(forward, Vector3.up));
            anchorEyeHeight = eye.y;
        }

        void UpdateMenuAnchor(Vector3 eye, Quaternion rotation)
        {
            if (!aligned)
            {
                aligned = true;
                PlacePanel(eye, rotation);
                Physics.SyncTransforms();
                return;
            }
            if (Mathf.Abs(eye.y - anchorEyeHeight) < .18f) return;
            var position = panel.position;
            position.y = Mathf.Lerp(position.y, eye.y, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            panel.position = position;
            Physics.SyncTransforms();
        }

        void ApplyHeadPose()
        {
            if (!head.isValid) head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            Vector3 at = default;
            Quaternion rotation = default;
            bool hasPose = head.isValid &&
                (!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || tracked) &&
                head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out at) &&
                head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out rotation);
            if (!hasPose)
            {
                var hmd = InputSystem.GetDevice<UnityEngine.InputSystem.XR.XRHMD>();
                if (hmd == null || !hmd.isTracked.isPressed || (hmd.trackingState.ReadValue() & 3) != 3) return;
                at = hmd.centerEyePosition.ReadValue();
                rotation = hmd.centerEyeRotation.ReadValue();
                if (Quaternion.Dot(rotation, rotation) < .9f)
                {
                    at = hmd.devicePosition.ReadValue();
                    rotation = hmd.deviceRotation.ReadValue();
                }
            }
            if (Quaternion.Dot(rotation, rotation) < .9f) return;
            if (!space) return;
            if (!aligned && at.sqrMagnitude < 1e-4f && Quaternion.Angle(rotation, Quaternion.identity) < .01f) return;
            if (at.y < .65f && spaceLift <= 0f)
            {
                spaceLift = 1.52f - at.y;
                space.position += Vector3.up * spaceLift;
            }
            else if (at.y >= .85f && spaceLift > 0f)
            {
                space.position -= Vector3.up * spaceLift;
                spaceLift = 0f;
                aligned = false;
            }
            transform.SetLocalPositionAndRotation(at, rotation);
            UpdateMenuAnchor(transform.position, transform.rotation);
        }

        void Update()
        {
            if (loading || !ready) return;
            ApplyHeadPose();
            if (XRSettings.isDeviceActive)
                panel.localScale = Vector3.one;
            else
            {
                float halfWidth = PanelDistance * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f) * view.aspect;
                float halfHeight = PanelDistance * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
                float fitW = (halfWidth * 1.62f) / ConsoleW;
                float fitH = (halfHeight * 1.62f) / ConsoleH;
                panel.localScale = Vector3.one * Mathf.Clamp(Mathf.Min(fitW, fitH), .55f, 1.05f);
            }

            if (Keyboard.current != null)
            {
                if (showingSettings && Keyboard.current.escapeKey.wasPressedThisFrame) { ShowSettings(false); return; }
                if (!showingSettings && Keyboard.current.enterKey.wasPressedThisFrame) { StartShift(); return; }
            }

            Point(0, XRController.leftHand);
            Point(1, XRController.rightHand);
            if (Mouse.current == null) return;
            var aim = view.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!WorkshopMenuStyle.Pick(aim, out var button, out _)) return;
            button.PointAt(Mouse.current.leftButton.isPressed);
            if (Mouse.current.leftButton.wasPressedThisFrame) { WorkshopAtmosphere.PlayUiClick(); button.Pressed?.Invoke(); }
        }

        void Point(int index, XRController controller)
        {
            var ray = pointers[index];
            if (controller == null)
            {
                WorkshopMenuStyle.HideRay(ray);
                armed[index] = startArmed[index] = backArmed[index] = false;
                return;
            }

            bool back = controller.TryGetChildControl<ButtonControl>("secondaryButton")?.isPressed ?? false;
            if (!back) backArmed[index] = true;
            else if (backArmed[index] && showingSettings) { backArmed[index] = false; WorkshopAtmosphere.PlayUiClick(); ShowSettings(false); return; }

            bool start = controller.TryGetChildControl<ButtonControl>("primaryButton")?.isPressed ?? false;
            if (!start) startArmed[index] = true;
            else if (startArmed[index] && !showingSettings) { startArmed[index] = false; StartShift(); return; }

            if (!controller.isTracked.isPressed || (controller.trackingState.ReadValue() & 3) != 3)
            {
                WorkshopMenuStyle.HideRay(ray);
                armed[index] = false;
                return;
            }
            var at = controller.TryGetChildControl<Vector3Control>("pointerPosition");
            var pose = controller.TryGetChildControl<QuaternionControl>("pointerRotation");
            var rotation = pose?.ReadValue() ?? Quaternion.identity;
            bool hasAim = at != null && pose != null && Quaternion.Dot(rotation, rotation) > .9f;
            var rayPosition = hasAim ? at.ReadValue() : controller.devicePosition.ReadValue();
            var rayRotation = hasAim ? rotation : controller.deviceRotation.ReadValue();
            var aim = new Ray(space ? space.TransformPoint(rayPosition) : rayPosition,
                (space ? space.rotation * rayRotation : rayRotation) * Vector3.forward);
            bool hit = WorkshopMenuStyle.Pick(aim, out var button, out var end);
            WorkshopMenuStyle.DrawRay(ray, aim, end, hit);
            var trigger = controller.TryGetChildControl<AxisControl>("trigger");
            var click = controller.TryGetChildControl<ButtonControl>("triggerPressed") ??
                controller.TryGetChildControl<ButtonControl>("triggerButton");
            bool pressed = (click?.isPressed ?? false) || (trigger?.ReadValue() ?? 0) > .65f;
            if (hit) button.PointAt(pressed);
            if (!pressed) armed[index] = true;
            else if (armed[index])
            {
                armed[index] = false;
                if (hit) { WorkshopAtmosphere.PlayUiClick(); button.Pressed?.Invoke(); }
            }
        }

        public void StartShift()
        {
            if (loading || !ready) return;
            loading = true;
            Time.timeScale = 1f;
            if (openingVideo) openingVideo.Stop();
            foreach (var pointer in pointers) WorkshopMenuStyle.HideRay(pointer);
            SceneManager.LoadSceneAsync(WorkshopPath, LoadSceneMode.Single);
        }
    }
}
