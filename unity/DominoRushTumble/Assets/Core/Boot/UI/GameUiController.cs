using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Boot;
using DominoRush.Core.Config;
using DominoRush.Core.State;
using DominoRush.Features.Progression;
using DominoRush.Features.Shop;
using DominoRush.Features.Tumble;
using UnityEngine;
using DominoRush.Features.Raid;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    public sealed class GameUiController : MonoBehaviour
    {
        private GreyboxGame game;
        private UiFactory ui;

        private Text coinsValue;
        private Text pushesValue;
        private Text shieldsValue;
        private Text cardsValue;
        private Text gemsValue;
        private Text levelText;
        private Text goalText;
        private Text chargeLabel;
        private Image[] chargeSegments;
        private Text bannerText;
        private Text hintText;
        private Image bannerBack;
        private float bannerUntil;
        private string lastBanner = string.Empty;

        private Button pushButton;
        private Button skipButton;
        private readonly Button[] laneButtons = new Button[3];
        private readonly Text[] laneLabels = new Text[3];
        private readonly Text[] laneSubtitles = new Text[3];
        private readonly Image[] laneHalos = new Image[3];
        private readonly Button[] railButtons = new Button[11];
        private readonly Text[] railBadges = new Text[11];
        private readonly string[] railNames = { "RAID", "ALBUM", "QUESTS", "EVENTS", "PASS", "SHOP", "GUILD", "LEAGUE", "BUILD", "SETTINGS", "AWARDS" };

        private readonly List<Button> landmarkButtons = new List<Button>();
        private readonly List<Text> landmarkLabels = new List<Text>();

        private RectTransform sheetLayer;
        private RectTransform modalLayer;
        private RectTransform toastLayer;
        private Transform worldLayer;
        private Transform hudLayer;
        private RectTransform sheetPanelRoot;
        private string openSheet;
        private string pendingPromptKind;
        private bool promptDismissed;
        private bool inviteDismissed;
        private bool valueOfferShown;
        private RectTransform ftueRoot;
        private Text ftueTitle;
        private Text ftueBubble;
        private RectTransform inviteRoot;
        private RectTransform targetRoot;
        private RectTransform offerRoot;
        private string lastFtueKey;
        private bool lastHighContrast;
        private int lastTextStep = -1;
        private float nextSlowRefresh;
        private Text perfText;
        private Image perfBack;
        private bool perfVisible;
        private int perfFrames;
        private float perfAccum;
        private float perfWorst;
        private float perfTimer;
        private Image xpFill;
        private Image xpRing;
        private RectTransform shieldChip;
        private RectTransform coinsChip;
        private HudFx hudFx;
        private float lastChipPulse = -10f;
        private UiCountUp coinsCountUp;
        private Image pushGlow;
        private float nextTipTime;
        private float nextTextRefresh;
        private static readonly string[] HudLanes = { LaneIds.Fortune, LaneIds.Relics, LaneIds.Guard };
        private int tipIndex;
        private int lastLevelSeen = 1;
        private int lastChargeSeen = -1;
        private readonly List<RectTransform> chipRects = new List<RectTransform>();
        private readonly List<float> chipPopAt = new List<float>();
        private readonly List<int> chipLastValues = new List<int>();
        private Image bannerFill;
        private float bannerShownAt;
        private readonly Image[] railBadgeBacks = new Image[11];
        private readonly Image[] laneOutlines = new Image[3];

        private static readonly Color[] RailColors =
        {
            new Color32(0xB8, 0x3A, 0x3C, 0xFF),
            new Color32(0x6B, 0x3F, 0xC8, 0xFF),
            new Color32(0x17, 0x8C, 0x7E, 0xFF),
            new Color32(0xC2, 0x36, 0x74, 0xFF),
            new Color32(0x33, 0x5D, 0xD2, 0xFF),
            new Color32(0x2A, 0x92, 0x4F, 0xFF),
            new Color32(0xC9, 0x6A, 0x1E, 0xFF),
            new Color32(0xB6, 0x86, 0x1C, 0xFF),
            new Color32(0x2A, 0x7C, 0xB8, 0xFF),
            new Color32(0x45, 0x49, 0x7E, 0xFF),
            new Color32(0x8C, 0x3F, 0xA0, 0xFF),
        };

        private static readonly Color[] SectionColors =
        {
            new Color32(0x6B, 0x3F, 0xC8, 0xFF),
            new Color32(0xC9, 0x6A, 0x1E, 0xFF),
            new Color32(0x17, 0x8C, 0x7E, 0xFF),
            new Color32(0x33, 0x5D, 0xD2, 0xFF),
            new Color32(0x5A, 0x2C, 0x8C, 0xFF),
        };

        public string OpenSheetName => openSheet;
        public bool IsVisible => ui != null && ui.Canvas != null && ui.Canvas.gameObject.activeSelf;

        public void SetCanvasVisible(bool visible)
        {
            if (ui != null && ui.Canvas != null) ui.Canvas.gameObject.SetActive(visible);
            enabled = visible;
        }
        public int ButtonCount => GetComponentsInChildren<Button>(false).Length;

        private bool invitePreview;

        // Android back on the home screen leaves the game the way players expect, without killing it.
        private static void SendAppToBackground()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    activity.Call<bool>("moveTaskToBack", true);
                }
            }
            catch (System.Exception)
            {
            }
#endif
        }
        private bool resetArmed;

        public void OpenSheetByName(string name)
        {
            // "offer" and "invite" are modals, not sheets: the screenshot tool opens them by name too.
            if (name == "offer") { BuildOfferModal(); return; }
            if (name == "invite") { invitePreview = true; BuildInviteModal(); return; }
            if (name == "stoke") { BuildStokePanel(null); stokePreview = true; return; } // preview: marker frozen
            OpenSheet(name);
        }

        public void Configure(GreyboxGame owner)
        {
            game = owner;
            ui = new UiFactory(transform);
            sheetLayer = (RectTransform)ui.SheetLayer;
            modalLayer = (RectTransform)ui.ModalLayer;
            toastLayer = (RectTransform)ui.ToastLayer;
            worldLayer = ui.WorldLayer;
            hudLayer = ui.HudLayer;
            lastHighContrast = AccessibilitySettings.HighContrast;
            lastTextStep = AccessibilitySettings.TextSizeStep;
            BuildHud();
            UpdateHud();
            var fxRoot = UiFactory.CreateRect("HudFx", toastLayer);
            UiFactory.Stretch(fxRoot);
            hudFx = fxRoot.gameObject.AddComponent<HudFx>();
            hudFx.Configure(ui, coinsChip, OnHudCoinArrived);
            PlayBootIntro();
        }

        public void PlayHudCoinStream(Vector3 screenPoint, int amount)
        {
            if (hudFx != null) hudFx.PlayCoinStream(screenPoint, amount);
        }

        public void PlayHudCelebration(bool grand)
        {
            if (hudFx != null) hudFx.PlayCelebration(grand);
        }

        private void OnHudCoinArrived()
        {
            if (coinsChip == null) return;
            var now = Time.unscaledTime;
            if (now - lastChipPulse < 0.07f) return;
            lastChipPulse = now;
            UiMotion.Pulse(coinsChip, 1.09f, 0.24f);
        }

        private void PlayBootIntro()
        {
            if (AccessibilitySettings.ReducedMotion || modalLayer == null) return;
            var root = UiFactory.CreateRect("BootIntro", modalLayer);
            UiFactory.Stretch(root);
            var hc = AccessibilitySettings.HighContrast;
            var bg = UiFactory.Solid(root, "Bg", hc ? Color.black : UiTheme.VelvetV3);
            UiFactory.Stretch(bg.rectTransform);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var halo = UiFactory.Halo(root, "Halo", hc ? new Color(0f, 0f, 0f, 0f) : new Color(1f, 0.82f, 0.42f, 0.42f));
            UiFactory.Anchor(halo.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            halo.rectTransform.sizeDelta = new Vector2(860f, 860f);
            halo.rectTransform.anchoredPosition = new Vector2(0f, 80f);
            var emblem = UiFactory.Medallion(root, "Emblem", "rocco", UiTheme.Amber, 280f);
            UiFactory.Anchor(emblem.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            emblem.rectTransform.anchoredPosition = new Vector2(0f, 130f);
            var title = UiFactory.TitleLabel(root, "Title", "DOMINO RUSH", 86, hc ? Color.white : UiTheme.CreamHi, TextAnchor.MiddleCenter);
            UiFactory.Anchor(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            title.rectTransform.sizeDelta = new Vector2(960f, 130f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -140f);
            var ribbon = UiFactory.Ribbon(root, "SubRibbon", "TUMBLE KINGDOMS", hc ? null : "ribbon_gold", 34, hc ? UiTheme.AccentText : UiTheme.InkV3);
            UiFactory.Anchor(ribbon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            ribbon.rectTransform.sizeDelta = new Vector2(760f, 104f);
            ribbon.rectTransform.anchoredPosition = new Vector2(0f, -250f);
            UiMotion.Pop(emblem.rectTransform, 0.6f, 0.34f, 1.8f, 0.05f);
            UiMotion.Fade(group, 1f, 0f, 0.42f, 0.72f, () =>
            {
                if (root != null) Destroy(root.gameObject);
            });
        }

        public void NotifyResetView()
        {
            nextTextRefresh = 0f;
        }

        private void RebuildHudForTheme()
        {
            for (var i = hudLayer.childCount - 1; i >= 0; i--)
            {
                Destroy(hudLayer.GetChild(i).gameObject);
            }

            lastBanner = string.Empty;
            bannerUntil = 0f;
            BuildHud();
            if (hudFx != null) hudFx.SetCoinTarget(coinsChip);
            if (perfBack != null) perfBack.gameObject.SetActive(perfVisible);
        }

        public void CloseSheet()
        {
            if (sheetPanelRoot != null)
            {
                if (game != null && game.AudioDirector != null) game.AudioDirector.PlayUiBack();
            }

            if (sheetPanelRoot != null)
            {
                Destroy(sheetPanelRoot.gameObject);
                sheetPanelRoot = null;
            }

            openSheet = null;
        }

        public void NotifyReset()
        {
            CloseSheet();
            for (var i = 0; i < chipLastValues.Count; i++)
            {
                chipLastValues[i] = -1;
                chipPopAt[i] = -10f;
            }

            lastLevelSeen = 1;
            lastChargeSeen = -1;
            nextTextRefresh = 0f;
            tipIndex = 0;
            nextTipTime = 0f;
            lastBanner = string.Empty;
            if (bannerText != null) bannerText.text = string.Empty;
            inviteDismissed = false;
            valueOfferShown = false;
            promptDismissed = false;
            pendingPromptKind = null;
        }

        // ---------- HUD ----------

        private void BuildHud()
        {
            var hud = hudLayer;
            chipRects.Clear();
            chipPopAt.Clear();
            chipLastValues.Clear();
            coinsCountUp = null;
            xpRing = null;
            shieldChip = null;

            var hc = AccessibilitySettings.HighContrast;

            // Top readability scrim.
            if (!hc)
            {
                var scrimRect = UiFactory.CreateRect("TopScrim", hud);
                UiFactory.Anchor(scrimRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                scrimRect.offsetMin = new Vector2(0f, -430f);
                scrimRect.offsetMax = new Vector2(0f, 0f);
                var scrim = scrimRect.gameObject.AddComponent<Image>();
                scrim.sprite = ProceduralTextures.FadeDown();
                scrim.type = Image.Type.Simple;
                scrim.color = new Color(0.06f, 0.03f, 0.13f, 0.72f);
                scrim.raycastTarget = false;
            }

            // Bottom scrim behind the dock.
            if (!hc)
            {
                var bottomScrimRect = UiFactory.CreateRect("BottomScrim", hud);
                UiFactory.Anchor(bottomScrimRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                bottomScrimRect.offsetMin = new Vector2(0f, 0f);
                bottomScrimRect.offsetMax = new Vector2(0f, 820f);
                var bottomScrim = bottomScrimRect.gameObject.AddComponent<Image>();
                bottomScrim.sprite = ProceduralTextures.FadeUp();
                bottomScrim.type = Image.Type.Simple;
                bottomScrim.color = new Color(0.06f, 0.03f, 0.13f, 0.62f);
                bottomScrim.raycastTarget = false;
            }

            // ----- Top bar (velvet) -----
            var topBar = UiFactory.SkinPanel(hud, "TopBar", PanelStyle.Velvet);
            var topRect = topBar.rectTransform;
            UiFactory.Anchor(topRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            topRect.offsetMin = new Vector2(16f, -128f);
            topRect.offsetMax = new Vector2(-16f, -14f);

            var levelButton = UiFactory.CircleButton(topRect, "LevelMedallion", hc ? UiTheme.Accent : UiTheme.VelvetHi, hc ? new Color(0f, 0f, 0f, 1f) : UiTheme.Gold, () => OpenSheet("world"));
            UiFactory.Anchor(levelButton.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            levelButton.GetComponent<RectTransform>().sizeDelta = new Vector2(102f, 102f);
            levelButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(14f, 0f);
            levelText = UiFactory.Label(levelButton.transform, "Level", "Lv 1", 28, hc ? Color.black : UiTheme.CreamHi, TextAnchor.MiddleCenter, true, !hc);
            UiFactory.Stretch(levelText.rectTransform);
            levelText.rectTransform.offsetMin = new Vector2(4f, 6f);
            levelText.rectTransform.offsetMax = new Vector2(-4f, -4f);
            levelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var ringFill = UiFactory.ProgressRing(topRect, "XpRing", 0.05f, 106f, UiTheme.GoldHiV3);
            var ringRoot = (RectTransform)ringFill.transform.parent;
            UiFactory.Anchor(ringRoot, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            ringRoot.anchoredPosition = new Vector2(12f, 0f);
            ringRoot.gameObject.GetComponentInChildren<Image>(true).raycastTarget = false;
            ringFill.raycastTarget = false;
            xpRing = ringFill;

            coinsValue = CreateTopChip(topRect, "ChipCoins", "coin", 0, hc ? null : "chip_velvet", 62f, 33, hc ? UiTheme.Text : UiTheme.CreamHi, 10f, out coinsChip);
            UiFactory.Anchor(coinsChip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            coinsChip.sizeDelta = new Vector2(292f, 68f);
            coinsChip.anchoredPosition = new Vector2(122f, 0f);
            coinsCountUp = coinsValue.gameObject.AddComponent<UiCountUp>();
            coinsCountUp.Bind(coinsValue, UiText.FormatNumber, game != null && game.Session != null ? game.Session.Coins : 0);

            gemsValue = CreateTopChip(topRect, "ChipGems", "gem", 4, hc ? null : "chip_velvet", 58f, 32, hc ? UiTheme.Text : UiTheme.CreamHi, 8f, out var gemsChip);
            UiFactory.Anchor(gemsChip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            gemsChip.sizeDelta = new Vector2(178f, 68f);
            gemsChip.anchoredPosition = new Vector2(428f, 0f);

            shieldsValue = CreateTopChip(topRect, "ChipShields", "shield", 2, hc ? null : "chip_ivory", 46f, 24, hc ? UiTheme.Text : UiTheme.Text, 8f, out shieldChip);
            UiFactory.Anchor(shieldChip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            shieldChip.sizeDelta = new Vector2(112f, 62f);
            shieldChip.anchoredPosition = new Vector2(618f, 0f);

            var settingsButton = UiFactory.IconMedallionButton(topRect, "RailSETTINGS", "settings", hc ? new Color(0.18f, 0.18f, 0.18f) : UiTheme.Slate, () => OnRail(9), 92f);
            UiFactory.Anchor(settingsButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            settingsButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-8f, 0f);

            var hubButton = UiFactory.IconMedallionButton(topRect, "HubButton", "more", hc ? new Color(0.18f, 0.18f, 0.18f) : UiTheme.Amethyst, () => OnRail(99), 92f);
            UiFactory.Anchor(hubButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            hubButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-112f, 0f);

            // ----- Goal strip (parchment card) -----
            var goalStrip = UiFactory.Card(hud, "GoalStrip");
            var goalPanel = (RectTransform)goalStrip.transform.parent;
            UiFactory.Anchor(goalPanel, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            goalPanel.offsetMin = new Vector2(16f, -262f);
            goalPanel.offsetMax = new Vector2(-16f, -138f);

            var roccoMedal = UiFactory.Medallion(goalPanel, "RoccoGoal", "rocco", UiTheme.Amber, 82f);
            UiFactory.Anchor(roccoMedal.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            roccoMedal.rectTransform.anchoredPosition = new Vector2(16f, 0f);

            goalText = UiFactory.Label(goalPanel, "Goal", "", 29, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(goalText.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            goalText.rectTransform.offsetMin = new Vector2(112f, 0f);
            goalText.rectTransform.offsetMax = new Vector2(-236f, -6f);
            goalText.horizontalOverflow = HorizontalWrapMode.Wrap;
            goalText.verticalOverflow = VerticalWrapMode.Truncate;

            cardsValue = UiFactory.Label(goalPanel, "CardsValue", "Cards 0/12", 25, UiTheme.Muted, TextAnchor.MiddleRight, true, false);
            UiFactory.Anchor(cardsValue.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(1f, 0.5f));
            cardsValue.rectTransform.offsetMin = new Vector2(-236f, 0f);
            cardsValue.rectTransform.offsetMax = new Vector2(-22f, -6f);
            chipRects.Add(cardsValue.rectTransform);
            chipPopAt.Add(-10f);
            chipLastValues.Add(-1);
            cardsValue.gameObject.AddComponent<UiCountUp>();

            var xpBack = UiFactory.Panel(goalPanel, "XpBack", hc ? new Color(0.2f, 0.2f, 0.2f, 1f) : new Color(0.42f, 0.30f, 0.16f, 0.18f), 6);
            UiFactory.Anchor(xpBack.rectTransform, new Vector2(0f, 0f), new Vector2(0.58f, 0f), new Vector2(0f, 0f));
            xpBack.rectTransform.offsetMin = new Vector2(112f, 16f);
            xpBack.rectTransform.offsetMax = new Vector2(0f, 30f);
            xpBack.raycastTarget = false;
            xpFill = UiFactory.Solid(xpBack.transform, "XpFill", Color.white);
            xpFill.sprite = ProceduralTextures.GradientGoldOrange();
            xpFill.type = Image.Type.Simple;
            UiFactory.Anchor(xpFill.rectTransform, new Vector2(0f, 0f), new Vector2(0.05f, 1f), new Vector2(0.5f, 0.5f));
            xpFill.rectTransform.offsetMin = new Vector2(2f, 2f);
            xpFill.rectTransform.offsetMax = new Vector2(-2f, -2f);
            xpFill.raycastTarget = false;

            // ----- Event cluster (right column) -----
            for (var i = 0; i < railBadgeBacks.Length; i++) railBadgeBacks[i] = null;
            for (var i = 0; i < laneOutlines.Length; i++) laneOutlines[i] = null;
            for (var i = 0; i < laneHalos.Length; i++) laneHalos[i] = null;
            for (var i = 0; i < laneSubtitles.Length; i++) laneSubtitles[i] = null;
            for (var i = 0; i < railButtons.Length; i++) railButtons[i] = null;

            var clusterIndices = new[] { 1, 3, 2, 4, 5 };
            var clusterIcons = new[] { "album", "events", "quests", "pass", "shop" };
            var clusterColors = new[] { UiTheme.Amethyst, UiTheme.CoralV3, UiTheme.Jade, UiTheme.Royal, UiTheme.GreenV3 };
            for (var i = 0; i < clusterIndices.Length; i++)
            {
                var index = clusterIndices[i];
                var button = CreateClusterMedallion(hud, index, clusterIcons[i], clusterColors[i]);
                var rect = button.GetComponent<RectTransform>();
                UiFactory.Anchor(rect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
                rect.anchoredPosition = new Vector2(-16f, -282f - i * 132f);
                railButtons[index] = button;
            }

            // ----- Bottom dock -----
            var dock = UiFactory.SkinPanel(hud, "Dock", PanelStyle.Velvet);
            var dockRect = dock.rectTransform;
            UiFactory.Anchor(dockRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            dockRect.offsetMin = new Vector2(-4f, -90f);
            dockRect.offsetMax = new Vector2(4f, 468f);
            dock.raycastTarget = true;

            pushGlow = UiFactory.Halo(hud, "PushGlow", new Color(1f, 0.84f, 0.38f, 0.45f));
            UiFactory.Anchor(pushGlow.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            pushGlow.rectTransform.sizeDelta = new Vector2(1040f, 420f);
            pushGlow.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            pushGlow.gameObject.SetActive(false);

            var lanes = new[] { LaneIds.Fortune, LaneIds.Relics, LaneIds.Guard };
            var laneTitles = new[] { "FORTUNE", "RELICS", "GUARD" };
            var laneSubs = new[] { "Coins", "Cards", "Shields" };
            var laneIcons = new[] { "coin", "card", "shield" };
            var laneBadgeColors = new[] { UiTheme.GoldV3, UiTheme.Amethyst, UiTheme.Azure };
            var laneIconColors = new[] { UiTheme.Brown, Color.white, Color.white };
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                var button = CreateLaneCard(hud, i, laneTitles[i], laneSubs[i], laneIcons[i],
                    hc ? new Color(0.3f, 0.3f, 0.3f) : laneBadgeColors[i], hc ? Color.white : laneIconColors[i],
                    () => SelectLane(lanes[index]));
                var rect = button.GetComponent<RectTransform>();
                UiFactory.Anchor(rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
                rect.sizeDelta = new Vector2(324f, 134f);
                rect.anchoredPosition = new Vector2(28f + i * 344f, 316f);
                laneButtons[i] = button;
            }

            // Energy chip with refill timer.
            pushesValue = CreateTopChip(hud, "ChipPushes", "push", 1, hc ? null : "chip_ivory", 44f, 23, hc ? UiTheme.Text : UiTheme.Text, 8f, out var pushChip);
            UiFactory.Anchor(pushChip, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            pushChip.sizeDelta = new Vector2(268f, 54f);
            pushChip.anchoredPosition = new Vector2(-150f, 258f);

            chargeLabel = UiFactory.Label(hud, "ChargeLabel", "Charged in 5", 25, hc ? Color.white : UiTheme.GoldHiV3, TextAnchor.MiddleLeft, true, true);
            UiFactory.Anchor(chargeLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0.5f));
            chargeLabel.rectTransform.sizeDelta = new Vector2(300f, 50f);
            chargeLabel.rectTransform.anchoredPosition = new Vector2(6f, 285f);

            chargeSegments = new Image[5];
            for (var i = 0; i < chargeSegments.Length; i++)
            {
                var inactive = hc ? new Color(0.25f, 0.25f, 0.25f, 1f) : new Color(1f, 0.93f, 0.82f, 0.24f);
                var seg = UiFactory.Panel(hud, "ChargeSeg" + i, inactive, 8);
                UiFactory.Anchor(seg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
                seg.rectTransform.sizeDelta = new Vector2(40f, 20f);
                seg.rectTransform.anchoredPosition = new Vector2(-92f + i * 46f, 212f);
                seg.raycastTarget = false;
                seg.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.35f);
                seg.GetComponent<Shadow>().effectDistance = new Vector2(0f, -2f);
                chargeSegments[i] = seg;
            }

            pushButton = UiFactory.Button(hud, "PushButton", "PUSH", hc ? UiTheme.ButtonPrimary : UiTheme.GreenV3, UiTheme.PrimaryText, () => game.RequestPush(), 58, true);
            UiFactory.Anchor(pushButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            pushButton.GetComponent<RectTransform>().sizeDelta = new Vector2(760f, 158f);
            pushButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 44f);

            skipButton = UiFactory.Button(hud, "SkipButton", "SKIP", hc ? UiTheme.Accent : UiTheme.RoseV3, hc ? UiTheme.AccentText : Color.white, () => game.RequestSkip(), 26);
            // Anchored to the right edge so it stays on screen on tall, narrow phones.
            UiFactory.Anchor(skipButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            skipButton.GetComponent<RectTransform>().sizeDelta = new Vector2(180f, 78f);
            skipButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-30f, 207f);
            skipButton.gameObject.SetActive(false);

            // Rocco hint bubble.
            var hintBubble = UiFactory.SpeechBubble(hud, "HintPill");
            var hintRect = hintBubble.rectTransform;
            UiFactory.Anchor(hintRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            hintRect.offsetMin = new Vector2(24f, 474f);
            hintRect.offsetMax = new Vector2(-24f, 584f);
            var roccoBadge = UiFactory.Medallion(hintRect, "RoccoBadge", "rocco", UiTheme.Amber, 64f);
            UiFactory.Anchor(roccoBadge.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            roccoBadge.rectTransform.anchoredPosition = new Vector2(20f, 2f);
            hintText = UiFactory.Label(hintRect, "Hint", "Rocco: Pick a lane and tap PUSH to topple the dominoes!", 25, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(hintText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            hintText.rectTransform.offsetMin = new Vector2(96f, 12f);
            hintText.rectTransform.offsetMax = new Vector2(-30f, -6f);
            hintText.verticalOverflow = VerticalWrapMode.Truncate;

            // Toast/banner.
            var toast = UiFactory.ToastBar(hud, "Banner");
            var bannerOuter = toast.rectTransform;
            bannerBack = toast;
            UiFactory.Anchor(bannerOuter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            bannerOuter.sizeDelta = new Vector2(860f, 92f);
            bannerOuter.anchoredPosition = new Vector2(0f, -272f);
            var bannerStar = UiFactory.Icon(bannerOuter, "BannerStar", "star", hc ? UiTheme.Accent : UiTheme.GoldHiV3, 40f);
            UiFactory.Anchor(bannerStar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            bannerStar.rectTransform.anchoredPosition = new Vector2(32f, 2f);
            bannerText = UiFactory.Label(bannerOuter, "BannerText", "", 26, hc ? Color.white : UiTheme.TextOnDark, TextAnchor.MiddleCenter, true, true);
            UiFactory.Stretch(bannerText.rectTransform);
            bannerText.rectTransform.offsetMin = new Vector2(74f, 12f);
            bannerText.rectTransform.offsetMax = new Vector2(-32f, -6f);
            var bannerProg = UiFactory.ProgressBar(bannerOuter, "BannerProgress", 1f, hc ? UiTheme.Accent : UiTheme.Gold);
            var bannerProgBack = (RectTransform)bannerProg.transform.parent;
            UiFactory.Anchor(bannerProgBack, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            bannerProgBack.offsetMin = new Vector2(40f, 10f);
            bannerProgBack.offsetMax = new Vector2(-40f, 18f);
            bannerFill = bannerProg;
            bannerOuter.gameObject.SetActive(false);

            var perfFill = UiFactory.GlassPanel(hud, "PerfBack", 18,
                hc ? new Color(0.05f, 0.05f, 0.05f, 0.95f) : new Color(0.07f, 0.043f, 0.14f, 0.86f),
                hc ? UiTheme.PanelFrame : UiTheme.GlassStrokeSoft);
            perfBack = perfFill.transform.parent.GetComponent<Image>();
            perfBack.rectTransform.anchorMin = new Vector2(0f, 1f);
            perfBack.rectTransform.anchorMax = new Vector2(0f, 1f);
            perfBack.rectTransform.pivot = new Vector2(0f, 1f);
            perfBack.rectTransform.sizeDelta = new Vector2(540f, 160f);
            perfBack.rectTransform.anchoredPosition = new Vector2(16f, -330f);
            perfText = UiFactory.Label(perfBack.transform, "PerfText", string.Empty, 21, UiTheme.TextOnDark, TextAnchor.UpperLeft);
            UiFactory.Stretch(perfText.rectTransform);
            perfText.rectTransform.offsetMin = new Vector2(16f, 10f);
            perfText.rectTransform.offsetMax = new Vector2(-16f, -10f);
            perfBack.gameObject.SetActive(false);
        }

        private void UpdatePerformanceOverlay()
        {
            if (Debug.isDebugBuild && Input.GetKeyDown(KeyCode.F3))
            {
                perfVisible = !perfVisible;
                perfBack.gameObject.SetActive(perfVisible);
            }

            if (!perfVisible) return;
            var dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            perfFrames++;
            perfAccum += dt;
            if (dt * 1000f > perfWorst) perfWorst = dt * 1000f;
            perfTimer -= dt;
            if (perfTimer > 0f) return;
            perfTimer = 0.25f;
            var fps = perfAccum > 0f ? perfFrames / perfAccum : 0f;
            var memoryMb = GC.GetTotalMemory(false) / (1024f * 1024f);
            var session = game.Session;
            perfText.text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "PERF F3 hide | {0:0} fps | worst {1:0.0} ms | mem {2:0.0} MB\n{3} | rev {4} | pushes {5}/{6} | charge {7}/{8}\nLv {9} xp {10} | cards {11}/{12} | pass T{13}",
                fps, perfWorst, memoryMb, game.Config.configVersion, session.Revision, session.Pushes, game.Config.pushes.capacity,
                session.Charge, session.ChargeMax, session.Level, session.XP, session.Album.UniqueCards, session.Album.LiveCards, session.Pass.Tier);
            perfFrames = 0;
            perfAccum = 0f;
            perfWorst = 0f;
        }

        private Button CreateClusterMedallion(Transform parent, int index, string iconKind, Color fill)
        {
            var hc = AccessibilitySettings.HighContrast;
            var button = UiFactory.IconMedallionButton(parent, "Rail" + railNames[index], iconKind, hc ? new Color(0.18f, 0.18f, 0.18f) : UiTheme.CreamHi, () => OnRail(index), 100f);
            var rect = button.GetComponent<RectTransform>();
            // Name under each side button: an icon alone does not say what it opens.
            var caption = UiFactory.Label(rect, "Caption", railNames[index], 19, Color.white, TextAnchor.MiddleCenter, true, true);
            UiFactory.Anchor(caption.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f));
            caption.rectTransform.sizeDelta = new Vector2(150f, 28f);
            caption.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            var badgeBack = UiFactory.Panel(rect, "BadgeBack", hc ? UiTheme.Accent : UiTheme.Red, 18);
            badgeBack.sprite = ProceduralTextures.Circle();
            badgeBack.raycastTarget = false;
            UiFactory.AddShadow(badgeBack, 0.42f, -2f);
            UiFactory.Anchor(badgeBack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            badgeBack.rectTransform.sizeDelta = new Vector2(36f, 36f);
            badgeBack.rectTransform.anchoredPosition = new Vector2(2f, 2f);
            var badge = UiFactory.Label(badgeBack.transform, "Badge", "", 18, hc ? Color.black : Color.white, TextAnchor.MiddleCenter, true, true);
            UiFactory.Stretch(badge.rectTransform);
            railBadges[index] = badge;
            railBadgeBacks[index] = badgeBack;
            badgeBack.gameObject.SetActive(false);
            return button;
        }

        private Button CreateLaneCard(Transform parent, int index, string title, string subtitle, string iconKind, Color badgeColor, Color iconColor, Action onClick)
        {
            var hc = AccessibilitySettings.HighContrast;
            var baseColor = hc ? UiTheme.Panel : UiTheme.Glass;
            var card = UiFactory.Panel(parent, "Lane" + index, hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x19, 0x0B, 0x36, 0xFF), 30);
            UiFactory.AddShadow(card, 0.46f, -7f);
            var rect = card.rectTransform;

            var fillRect = UiFactory.CreateRect("Fill", rect);
            UiFactory.Stretch(fillRect);
            fillRect.offsetMin = new Vector2(4f, 4f);
            fillRect.offsetMax = new Vector2(-4f, -4f);
            var fill = fillRect.gameObject.AddComponent<Image>();
            fill.sprite = ProceduralTextures.RoundedRect(26);
            fill.type = Image.Type.Sliced;
            fill.color = baseColor;
            fill.raycastTarget = false;
            UiFactory.AddOverlay(fillRect, "Shade", ProceduralTextures.RoundedShade(26), new Color(0f, 0f, 0f, hc ? 0f : 0.32f));
            UiFactory.AddOverlay(fillRect, "Gloss", ProceduralTextures.GlossArc(26), new Color(1f, 1f, 1f, hc ? 0f : 0.16f));
            UiFactory.AddOverlay(fillRect, "Bevel", ProceduralTextures.RoundedRectStroked(26, 2), new Color(1f, 1f, 1f, hc ? 0f : 0.2f));

            var icon = UiFactory.RichIcon(rect, "LaneIcon", iconKind, 78f);
            UiFactory.Anchor(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            icon.rectTransform.anchoredPosition = new Vector2(12f, 0f);

            var titleLabel = UiFactory.Label(rect, "Title", title, 31, hc ? UiTheme.Text : UiTheme.TextOnDark, TextAnchor.MiddleLeft, true, !hc);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            titleLabel.rectTransform.offsetMin = new Vector2(100f, 56f);
            titleLabel.rectTransform.offsetMax = new Vector2(-8f, -10f);
            laneLabels[index] = titleLabel;

            var subtitleLabel = UiFactory.Label(rect, "Subtitle", subtitle, 23, hc ? UiTheme.Muted : UiTheme.MutedOnDark, TextAnchor.MiddleLeft, false, false);
            UiFactory.Anchor(subtitleLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            subtitleLabel.rectTransform.offsetMin = new Vector2(100f, 12f);
            subtitleLabel.rectTransform.offsetMax = new Vector2(-8f, -72f);
            laneSubtitles[index] = subtitleLabel;

            var outlineRect = UiFactory.CreateRect("Outline", rect);
            UiFactory.Stretch(outlineRect);
            outlineRect.offsetMin = new Vector2(-5f, -5f);
            outlineRect.offsetMax = new Vector2(5f, 5f);
            var outlineImage = outlineRect.gameObject.AddComponent<Image>();
            outlineImage.sprite = ProceduralTextures.RoundedRectStroked(34, 6);
            outlineImage.type = Image.Type.Sliced;
            outlineImage.color = hc ? UiTheme.Accent : UiTheme.Gold;
            outlineImage.raycastTarget = false;
            outlineRect.gameObject.SetActive(false);
            laneOutlines[index] = outlineImage;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.05f, 1.05f, 1.05f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = Color.white;
            colors.fadeDuration = 0.08f;
            colors.colorMultiplier = 1f;
            button.colors = colors;
            var press = rect.gameObject.AddComponent<UiButtonPress>();
            press.Configure(rect);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        private void UpdateChip(int index, Text label, int value, string text)
        {
            var increased = false;
            if (index < chipLastValues.Count)
            {
                var last = chipLastValues[index];
                if (last >= 0 && value > last)
                {
                    chipPopAt[index] = Time.unscaledTime;
                    increased = true;
                }

                chipLastValues[index] = value;
            }

            if (index == 0 && coinsCountUp != null && label == coinsValue)
            {
                coinsCountUp.Set(value, chipPopAt[index] < -1f && !increased);
                return;
            }

            UiFactory.SetText(label, text);
        }

        private Text CreateTopChip(Transform parent, string name, string iconKind, int index, string spriteName, float iconSize, int fontSize, Color textColor, float iconLeft, out RectTransform chipRoot)
        {
            var hc = AccessibilitySettings.HighContrast;
            chipRoot = UiFactory.CreateRect(name, parent);
            var image = chipRoot.gameObject.AddComponent<Image>();
            var sprite = UiSkin.Get(hc ? null : spriteName);
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
            }
            else
            {
                image.sprite = ProceduralTextures.RoundedRect(28);
                image.type = Image.Type.Sliced;
                image.color = hc ? new Color(0.1f, 0.1f, 0.1f, 0.98f) : (Color)new Color32(0x2A, 0x15, 0x54, 0xFF);
            }

            image.raycastTarget = false;
            var rich = UiFactory.RichIcon(chipRoot, "Icon", iconKind, iconSize);
            UiFactory.Anchor(rich.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            rich.rectTransform.anchoredPosition = new Vector2(iconLeft, 0f);
            var label = UiFactory.Label(chipRoot, "Value", "0", fontSize, textColor, TextAnchor.MiddleLeft, true, true);
            UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            label.rectTransform.offsetMin = new Vector2(iconLeft + iconSize + 4f, 0f);
            label.rectTransform.offsetMax = new Vector2(-8f, 0f);
            label.verticalOverflow = VerticalWrapMode.Truncate;
            chipRects.Add(chipRoot);
            chipPopAt.Add(-10f);
            chipLastValues.Add(-1);
            return label;
        }

        private void BuildLandmarkButtons()
        {
            for (var i = 0; i < game.World.landmarks.Count; i++)
            {
                var index = i;
                var button = UiFactory.Button(worldLayer, "LandmarkButton" + i, "", UiTheme.Card, UiTheme.Text, () => game.RequestUpgradeLandmark(index), 25, false, true);
                button.GetComponent<RectTransform>().sizeDelta = new Vector2(228f, 94f);
                landmarkButtons.Add(button);
                landmarkLabels.Add(button.GetComponentInChildren<Text>());
            }
        }

        private void SelectLane(string lane)
        {
            game.SelectLane(lane);
            UpdateHud();
        }

        private void OnRail(int index)
        {
            if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
            if (index == 9)
            {
                OpenSheet("settings");
                return;
            }

            if (index == 5 && !game.Session.FirstSocialWin)
            {
                ShowBanner("Shop unlocks after your first resolved raid or wreck.");
                return;
            }

            if (index == 10)
            {
                OpenSheet("awards");
                return;
            }

            if (index == 8)
            {
                CloseSheet();
                if (game.BuildMode != null) game.BuildMode.Open();
                return;
            }

            if (index == 99)
            {
                OpenSheet("hub");
                return;
            }

            if (index == 11)
            {
                OpenSheet("world");
                return;
            }

            var names = new[] { "raid", "album", "quests", "events", "pass", "shop", "guild", "league" };
            OpenSheet(names[index]);
        }

        private void ShowBanner(string text)
        {
            game.SetBanner(text);
        }

        // ---------- Update ----------

        private void Update()
        {
            if (game == null || game.Session == null) return;
            if (Time.unscaledTime >= nextSlowRefresh)
            {
                nextSlowRefresh = Time.unscaledTime + 0.2f;
                game.Session.Tick();
            }

            HandleKeyboard();
            UpdatePerformanceOverlay();
            UpdateHud();
            UpdateLandmarkButtons();
            UpdateOverlays();
        }

        private void HandleKeyboard()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (openSheet != null) CloseSheet();
                else if (offerRoot != null) { Destroy(offerRoot.gameObject); offerRoot = null; }
                else if (game.PromptKind != null) DismissPrompt();
                else SendAppToBackground();
            }

            if (openSheet != null) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectLane(LaneIds.Fortune);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectLane(LaneIds.Relics);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectLane(LaneIds.Guard);
            if (Input.GetKeyDown(KeyCode.Space) && !game.Busy) game.RequestPush();
        }

        private void UpdateHud()
        {
            var session = game.Session;
            if (session == null) return;
            var charged = session.Charge >= session.ChargeMax;
            var hcNow = AccessibilitySettings.HighContrast;

            if (lastHighContrast != AccessibilitySettings.HighContrast || lastTextStep != AccessibilitySettings.TextSizeStep)
            {
                lastHighContrast = AccessibilitySettings.HighContrast;
                lastTextStep = AccessibilitySettings.TextSizeStep;
                RebuildHudForTheme();
            }

            if (Time.unscaledTime >= nextTextRefresh)
            {
                nextTextRefresh = Time.unscaledTime + 0.1f;
                if (session.Level < lastLevelSeen) lastLevelSeen = session.Level;
                if (session.Level > lastLevelSeen)
                {
                    lastLevelSeen = session.Level;
                    if (game.AudioDirector != null) game.AudioDirector.PlayLevelUp();
                    ShowBanner("LEVEL " + session.Level + "! +" + game.Config.levels.levelUpCoins + " coins, +" + game.Config.levels.levelUpPushes + " push");
                }

                var thresholds = game.Config.levels.thresholds;
                var prevXp = session.Level >= 2 && session.Level - 2 < thresholds.Length ? thresholds[session.Level - 2] : 0;
                var nextXp = session.Level - 1 < thresholds.Length ? thresholds[session.Level - 1] : 0;
                var xpFraction = nextXp > prevXp ? Mathf.Clamp01((session.XP - prevXp) / (float)(nextXp - prevXp)) : 1f;
                if (xpFill != null)
                {
                    var xpRect = xpFill.rectTransform;
                    xpRect.anchorMin = new Vector2(0f, 0f);
                    xpRect.anchorMax = new Vector2(Mathf.Max(0.02f, xpFraction), 1f);
                    xpRect.offsetMin = new Vector2(2f, 2f);
                    xpRect.offsetMax = new Vector2(-2f, -2f);
                }

                if (xpRing != null) xpRing.fillAmount = Mathf.Max(0.02f, xpFraction);

                UpdateChip(0, coinsValue, session.Coins, session.Coins.ToString("N0", CultureInfo.InvariantCulture));
                var timer = session.SecondsToNextPush();
                UpdateChip(1, pushesValue, session.Pushes, session.Pushes + "/" + game.Config.pushes.capacity + (session.Pushes < game.Config.pushes.capacity ? " " + ProfileService.FormatTimer(timer) : string.Empty));
                UpdateChip(2, shieldsValue, session.Shields, session.Shields + "/" + game.Config.shields.cap);
                if (shieldChip != null && shieldChip.gameObject.activeSelf != (session.Shields > 0)) shieldChip.gameObject.SetActive(session.Shields > 0);
                UpdateChip(3, cardsValue, session.Album.UniqueCards, "Cards " + session.Album.UniqueCards + "/" + session.Album.LiveCards);
                UpdateChip(4, gemsValue, session.Gems, session.Gems.ToString(CultureInfo.InvariantCulture));
                UiFactory.SetText(levelText, "Lv " + session.Level);

                var bigLeft = Mathf.Max(0, game.Config.pity.bigMomentWithinPushes - session.ResolverState.pushesSinceBigMoment);
                UiFactory.SetText(goalText, "Next: " + ShortGoalText(session) + "   \u2022   Big <= " + bigLeft);
                UiFactory.SetText(chargeLabel, charged ? "CHARGED!" : "Charged in " + (session.ChargeMax - session.Charge));
                chargeLabel.color = charged ? (hcNow ? UiTheme.Accent : UiTheme.GoldHiV3) : (hcNow ? Color.white : UiTheme.GoldHiV3);
                for (var i = 0; i < chargeSegments.Length; i++)
                {
                    chargeSegments[i].color = i < session.Charge ? (hcNow ? UiTheme.Accent : UiTheme.GoldHiV3) : (hcNow ? new Color(0.25f, 0.25f, 0.25f, 1f) : new Color(1f, 0.93f, 0.82f, 0.24f));
                }

                if (charged && lastChargeSeen < session.ChargeMax)
                {
                    if (game.AudioDirector != null) game.AudioDirector.PlayChargeReady();
                    if (chargeLabel != null) UiMotion.Pulse(chargeLabel.rectTransform, 1.18f, 0.32f);
                }
                lastChargeSeen = charged ? session.ChargeMax : session.Charge;

                if (game.Busy)
                {
                    var canSkip = game.Director != null && game.Director.CanSkip;
                    UiFactory.SetButtonLabel(pushButton, "RESOLVING...");
                    UiFactory.SetButtonInteractable(pushButton, false);
                    if (!AccessibilitySettings.HighContrast) UiFactory.SetButtonLabelColor(pushButton, UiTheme.GoldHiV3);
                    skipButton.gameObject.SetActive(canSkip);
                }
                else
                {
                    skipButton.gameObject.SetActive(false);
                    var label = session.Pushes > 0 ? (charged ? "CHARGED PUSH!" : "PUSH") : "NO PUSHES (" + ProfileService.FormatTimer(timer) + ")";
                    UiFactory.SetButtonLabel(pushButton, label);
                    UiFactory.SetButtonInteractable(pushButton, session.Pushes > 0);
                }

                for (var i = 0; i < 3; i++)
                {
                    var selected = game.SelectedLane == HudLanes[i];
                    var hcLane = AccessibilitySettings.HighContrast;
                    var fillImage = laneButtons[i].targetGraphic as Image;
                    var selectedSprite = !hcLane && selected ? UiSkin.Get("card_selected") : null;
                    if (fillImage != null)
                    {
                        if (selectedSprite != null)
                        {
                            if (fillImage.sprite != selectedSprite)
                            {
                                fillImage.sprite = selectedSprite;
                                fillImage.type = Image.Type.Sliced;
                            }

                            fillImage.color = Color.white;
                        }
                        else
                        {
                            var rounded = ProceduralTextures.RoundedRect(26);
                            if (fillImage.sprite != rounded)
                            {
                                fillImage.sprite = rounded;
                                fillImage.type = Image.Type.Sliced;
                            }

                            fillImage.color = selected ? UiTheme.Card : (hcLane ? UiTheme.Panel : UiTheme.Glass);
                        }
                    }

                    if (laneLabels[i] != null)
                    {
                        laneLabels[i].color = selected ? UiTheme.Text : (hcLane ? UiTheme.Text : UiTheme.TextOnDark);
                        // The dark drop shadow is for light text only: on the selected card's dark text it smears.
                        laneLabels[i].SetShadow(!selected && laneLabels[i].color.grayscale > 0.55f, false);
                    }
                    if (laneSubtitles[i] != null) laneSubtitles[i].color = selected ? UiTheme.Muted : (hcLane ? UiTheme.Muted : UiTheme.MutedOnDark);
                    if (laneOutlines[i] != null && laneOutlines[i].gameObject.activeSelf != selected) laneOutlines[i].gameObject.SetActive(selected);
                    if (laneHalos[i] != null && laneHalos[i].gameObject.activeSelf != selected) laneHalos[i].gameObject.SetActive(selected);
                }

                var questReady = 0;
                var quests = session.Quests.DailySlots();
                foreach (var q in quests) if (q.ready) questReady++;
                if (session.Quests.WeeklySlot() != null && session.Quests.WeeklySlot().ready) questReady++;
                SetBadge(2, questReady);
                var eventReady = 0;
                foreach (var ev in session.Events.Slots(session.Clock()))
                {
                    if (!ev.active || ev.milestones == null) continue;
                    for (var m = 0; m < ev.milestones.Length; m++)
                    {
                        if (!ev.claimed[m] && ev.points >= ev.milestones[m]) eventReady++;
                    }
                }

                SetBadge(3, eventReady);
                SetBadge(4, session.Pass.DailyReadyCount());
                SetBadge(6, session.Guild.CanRequest || session.Guild.CanGift ? 1 : 0);
                SetBadge(7, session.League.ClaimedThisWeek ? 0 : 1);
                SetBadge(10, session.ReadyAchievementCount());

                var landmarkAffordable = false;
                foreach (var landmark in session.Kingdom.Landmarks)
                {
                    if (landmark.damaged) landmarkAffordable = session.Coins >= game.Config.incoming.repairCoins;
                    else if (landmark.step < landmark.steps.Length && landmark.steps[landmark.step] <= session.Coins) landmarkAffordable = true;
                    if (landmarkAffordable) break;
                }

                var stateLine = UiContent.RoccoLineForState(charged, session.Pushes <= 0, landmarkAffordable, questReady > 0, session.HasPendingToken);
                if (!string.IsNullOrEmpty(stateLine))
                {
                    UiFactory.SetText(hintText, "Rocco: " + stateLine);
                    nextTipTime = Time.unscaledTime + 7f;
                }
                else
                {
                    if (Time.unscaledTime >= nextTipTime)
                    {
                        nextTipTime = Time.unscaledTime + 7f;
                        tipIndex++;
                    }

                    UiFactory.SetText(hintText, "Rocco: " + UiContent.RoccoTip(tipIndex));
                }

                if (!string.IsNullOrEmpty(game.Banner) && game.Banner != lastBanner)
                {
                    lastBanner = game.Banner;
                    bannerText.text = game.Banner;
                    bannerUntil = Time.unscaledTime + 4.5f;
                    bannerShownAt = Time.unscaledTime;
                }
            }

            for (var c = 0; c < chipRects.Count; c++)
            {
                var pop = Time.unscaledTime - chipPopAt[c];
                var scale = pop >= 0f && pop < 0.30f ? 1f + 0.10f * Mathf.Sin((pop / 0.30f) * Mathf.PI) : 1f;
                chipRects[c].localScale = new Vector3(scale, scale, 1f);
            }

            if (pushGlow != null)
            {
                var guidePush = !game.Busy && (charged || session.TotalPushes == 0 || (game.ShowFtueOverlay && session.FtueProgress() <= 1));
                if (pushGlow.gameObject.activeSelf != guidePush) pushGlow.gameObject.SetActive(guidePush);
                if (guidePush)
                {
                    var glowColor = pushGlow.color;
                    glowColor.a = 0.26f + 0.18f * Mathf.Sin(Time.unscaledTime * 3.2f);
                    pushGlow.color = glowColor;
                }
            }

            var showBanner = bannerText != null && !string.IsNullOrEmpty(bannerText.text) && Time.unscaledTime < bannerUntil;
            if (bannerBack != null && bannerBack.gameObject.activeSelf != showBanner) bannerBack.gameObject.SetActive(showBanner);
            if (showBanner && bannerBack != null)
            {
                var alpha = Mathf.Clamp01((bannerUntil - Time.unscaledTime) * 2f);
                var c = bannerBack.color;
                c.a = alpha;
                bannerBack.color = c;
                if (bannerFill != null)
                {
                    var remaining = Mathf.Clamp01((bannerUntil - Time.unscaledTime) / 4.5f);
                    bannerFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.02f, remaining), 1f);
                }

                var pop = 1f;
                if (!AccessibilitySettings.ReducedMotion)
                {
                    var age = Time.unscaledTime - bannerShownAt;
                    if (age >= 0f && age < 0.24f)
                    {
                        var k = Mathf.Clamp01(age / 0.24f);
                        pop = 0.86f + 0.14f * (1f - (1f - k) * (1f - k)) + 0.04f * Mathf.Sin(k * Mathf.PI);
                    }
                }

                bannerBack.rectTransform.localScale = new Vector3(pop, pop, 1f);
            }
        }

        private string ShortGoalText(DominoRush.Core.State.PrototypeSession session)
        {
            var bestName = string.Empty;
            var bestCost = int.MaxValue;
            foreach (var landmark in session.Kingdom.Landmarks)
            {
                if (landmark.damaged) return "Repair " + landmark.name + " " + game.Config.incoming.repairCoins + "c";
                if (landmark.step >= landmark.steps.Length) continue;
                var cost = landmark.steps[landmark.step];
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestName = landmark.name;
                }
            }

            return bestCost == int.MaxValue ? "World complete" : bestName + " " + bestCost + "c";
        }

        private void SetBadge(int railIndex, int count)
        {
            if (railIndex < 0 || railIndex >= railBadges.Length) return;
            var text = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : string.Empty;
            if (railBadges[railIndex] != null) UiFactory.SetText(railBadges[railIndex], text);
            var back = railBadgeBacks[railIndex];
            if (back != null)
            {
                var show = count > 0;
                if (back.gameObject.activeSelf != show) back.gameObject.SetActive(show);
            }
        }

        private void UpdateLandmarkButtons()
        {
            if (game.World == null || game.MainCamera == null) return;
            if (landmarkButtons.Count == 0) BuildLandmarkButtons();
            var canvasRect = (RectTransform)ui.Canvas.transform;
            var scale = canvasRect.rect.height / Mathf.Max(1f, Screen.height);
            var count = Mathf.Min(landmarkButtons.Count, game.World.landmarks.Count);
            var placed = new bool[count];
            var positions = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                var view = game.World.landmarks[i];
                var progress = game.LandmarkAt(i);
                if (view == null || view.anchor == null || progress == null)
                {
                    landmarkButtons[i].gameObject.SetActive(false);
                    continue;
                }

                var screen = game.MainCamera.WorldToScreenPoint(view.anchor.position);
                if (screen.z <= 0f)
                {
                    landmarkButtons[i].gameObject.SetActive(false);
                    continue;
                }

                var complete = progress.step >= view.blocks.Length;
                var nextCost = complete ? 0 : progress.steps[progress.step];
                var actionable = !game.Busy && (progress.damaged || (!complete && nextCost <= game.Session.Coins));
                if (progress.damaged) UiFactory.SetButtonLabel(landmarkButtons[i], progress.name + "\nRepair " + game.Config.incoming.repairCoins);
                else if (complete) UiFactory.SetButtonLabel(landmarkButtons[i], progress.name + "\nGrand");
                else UiFactory.SetButtonLabel(landmarkButtons[i], progress.name + "\n" + nextCost + "c (" + (progress.step + 1) + "/" + view.blocks.Length + ")");
                var buttonRect = landmarkButtons[i].GetComponent<RectTransform>();
                var localX = screen.x * scale - canvasRect.rect.width * 0.5f;
                var localY = screen.y * scale - canvasRect.rect.height * 0.5f;
                positions[i] = new Vector2(Mathf.Clamp(localX, -300f, 300f), Mathf.Clamp(localY, -300f, 460f)) + new Vector2(0f, 70f);
                placed[i] = true;
                var isVisible = openSheet == null && !game.Busy;
                if (landmarkButtons[i].gameObject.activeSelf != isVisible) landmarkButtons[i].gameObject.SetActive(isVisible);
                if (AccessibilitySettings.HighContrast)
                {
                    UiFactory.SetButtonInteractable(landmarkButtons[i], actionable, 1f);
                    UiFactory.SetButtonLabelColor(landmarkButtons[i], actionable ? UiTheme.Text : UiTheme.Muted);
                }
                else
                {
                    // Affordable landmarks are gold calls to action; the rest sit back as quiet velvet tags.
                    // Colours are set once here (not through SetButtonInteractable) so an idle HUD does not redraw every frame.
                    landmarkButtons[i].interactable = actionable;
                    var pill = landmarkButtons[i].targetGraphic as Image;
                    if (pill != null) pill.color = actionable ? UiTheme.GoldV3 : new Color(0.16f, 0.08f, 0.33f, 0.86f);
                    UiFactory.SetButtonLabelColor(landmarkButtons[i], actionable ? UiTheme.InkV3 : UiTheme.GoldHiV3);
                }
            }

            var order = new List<int>(count);
            for (var i = 0; i < count; i++) if (placed[i]) order.Add(i);
            order.Sort((a, b) => positions[b].y.CompareTo(positions[a].y));
            for (var a = 1; a < order.Count; a++)
            {
                var idx = order[a];
                for (var b = 0; b < a; b++)
                {
                    var other = positions[order[b]];
                    if (Mathf.Abs(positions[idx].x - other.x) < 216f && Mathf.Abs(positions[idx].y - other.y) < 98f)
                    {
                        positions[idx].y = other.y - 98f;
                        b = -1; // moved: check again against every pill above (only ever moves down, so this ends)
                    }
                }
            }
            for (var i = 0; i < order.Count; i++)
            {
                var idx = order[i];
                positions[idx].y = Mathf.Clamp(positions[idx].y, -250f, 530f); // 530 = the 460 cap plus the 70 lift applied above
                landmarkButtons[idx].GetComponent<RectTransform>().anchoredPosition = positions[idx];
            }
        }

        // ---------- Overlays ----------

        private void UpdateOverlays()
        {
            UpdateStoke();
            var session = game.Session;
            // Target prompt.
            if (game.PromptKind != null && game.PromptResult != null && !game.Busy && session.HasPendingToken && openSheet == null && !promptDismissed)
            {
                if (pendingPromptKind != game.PromptKind || targetRoot == null)
                {
                    pendingPromptKind = game.PromptKind;
                    BuildTargetSheet();
                }
            }
            else if (!session.HasPendingToken || game.PromptKind == null)
            {
                if (targetRoot != null && !stokePreview)
                {
                    Destroy(targetRoot.gameObject);
                    targetRoot = null;
                    promptDismissed = false;
                    pendingPromptKind = null;
                }
            }

            // FTUE bubble.
            var showFtue = game.ShowFtueOverlay && !game.Busy && game.PromptKind == null && openSheet == null && !game.ShowInviteTeaser && offerRoot == null; // a tip must not draw over the offer modal
            if (showFtue)
            {
                if (ftueRoot == null || lastFtueKey != game.FtueStageKey)
                {
                    lastFtueKey = game.FtueStageKey;
                    BuildFtueBubble();
                }
            }
            else if (ftueRoot != null)
            {
                Destroy(ftueRoot.gameObject);
                ftueRoot = null;
                lastFtueKey = null;
            }

            // Value moment / invite teaser.
            var showInvite = game.ShowInviteTeaser && !inviteDismissed && !game.Busy && openSheet == null && game.PromptKind == null;
            if (showInvite && inviteRoot == null) BuildInviteModal();
            if (!showInvite && !invitePreview && inviteRoot != null)
            {
                Destroy(inviteRoot.gameObject);
                inviteRoot = null;
            }

            // Offer trigger after first social win (value moment, never before Push 3).
            if (session.FirstSocialWin && !valueOfferShown && session.TotalPushes >= 3 && !game.Busy && openSheet == null && game.PromptKind == null && inviteRoot == null)
            {
                valueOfferShown = true;
                BuildOfferModal();
            }
        }

        private void DismissPrompt()
        {
            promptDismissed = true;
            game.DismissPrompt();
            if (targetRoot != null)
            {
                Destroy(targetRoot.gameObject);
                targetRoot = null;
            }
        }

        private void BuildFtueBubble()
        {
            if (ftueRoot != null) Destroy(ftueRoot.gameObject);
            var root = UiFactory.CreateRect("FtueBubble", modalLayer);
            UiFactory.Anchor(root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            root.offsetMin = new Vector2(24f, 440f);
            root.offsetMax = new Vector2(-136f, 740f);
            ftueRoot = root;
            var hc = AccessibilitySettings.HighContrast;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 32, 8);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Stretch(panel);
            var roccoBadge = UiFactory.Badge(panel, "RoccoBadge", "rocco", hc ? new Color(0.24f, 0.24f, 0.24f) : UiTheme.Purple, Color.white, 60f, hc ? UiTheme.PanelFrame : UiTheme.GoldDeep);
            UiFactory.Anchor(roccoBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            roccoBadge.rectTransform.anchoredPosition = new Vector2(26f, -16f);
            ftueTitle = UiFactory.Label(panel.transform, "Title", game.FtueStageTitle ?? "Tip", 32, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(ftueTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            ftueTitle.rectTransform.offsetMin = new Vector2(100f, -64f);
            ftueTitle.rectTransform.offsetMax = new Vector2(-28f, -10f);
            ftueBubble = UiFactory.Label(panel.transform, "Bubble", game.FtueStageBubble ?? "", 26, UiTheme.Text, TextAnchor.UpperLeft, false, false);
            UiFactory.Anchor(ftueBubble.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            ftueBubble.rectTransform.offsetMin = new Vector2(28f, 138f);
            ftueBubble.rectTransform.offsetMax = new Vector2(-28f, -76f);
            var ok = UiFactory.Button(panel.transform, "Ok", "GOT IT", UiTheme.ButtonPrimary, UiTheme.PrimaryText, () => game.AcknowledgeFtueStage(), 27, true);
            UiFactory.Anchor(ok.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            ok.GetComponent<RectTransform>().sizeDelta = new Vector2(452f, 96f);
            ok.GetComponent<RectTransform>().anchoredPosition = new Vector2(26f, 22f);
            var skip = UiFactory.Button(panel.transform, "Skip", "SKIP TIPS", UiTheme.Button, UiTheme.ButtonText, () =>
            {
                game.DismissFtueOverlay();
                if (ftueRoot != null) { Destroy(ftueRoot.gameObject); ftueRoot = null; }
            }, 26);
            UiFactory.Anchor(skip.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            skip.GetComponent<RectTransform>().sizeDelta = new Vector2(360f, 96f);
            skip.GetComponent<RectTransform>().anchoredPosition = new Vector2(-26f, 22f);
        }

        private void BuildInviteModal()
        {
            var root = UiFactory.CreateRect("InviteModal", modalLayer);
            UiFactory.Stretch(root);
            inviteRoot = root;
            var dim = UiFactory.Solid(root, "Dim", UiTheme.Backdrop);
            UiFactory.Stretch(dim.rectTransform);
            var hc = AccessibilitySettings.HighContrast;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 36, 8);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Anchor(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panel.sizeDelta = new Vector2(880f, 680f);
            var inviteBadge = UiFactory.Badge(panel, "RoccoBadge", "rocco", hc ? new Color(0.24f, 0.24f, 0.24f) : UiTheme.Purple, Color.white, 76f, UiTheme.PanelFrame);
            UiFactory.Anchor(inviteBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            inviteBadge.rectTransform.anchoredPosition = new Vector2(32f, -18f);
            var title = UiFactory.Label(panel.transform, "Title", "FIRST SESSION COMPLETE", 40, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(124f, -100f);
            title.rectTransform.offsetMax = new Vector2(-24f, -20f);
            var body = UiFactory.Label(panel.transform, "Body", "You pushed, built, raided a Sparring rival and found a relic. Great start!\n\nGuilds, leagues and rivals are previews for now. Friend invites and notifications arrive in a later update.", 30, UiTheme.Text, TextAnchor.UpperCenter);
            UiFactory.Anchor(body.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            body.rectTransform.offsetMin = new Vector2(36f, 170f);
            body.rectTransform.offsetMax = new Vector2(-36f, -110f);
            var ok = UiFactory.Button(panel.transform, "Continue", "CONTINUE", UiTheme.ButtonPrimary, UiTheme.PrimaryText, () =>
            {
                inviteDismissed = true;
                invitePreview = false;
                game.DismissFtueOverlay();
                Destroy(root.gameObject);
                inviteRoot = null;
            }, 38, true);
            UiFactory.Anchor(ok.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            ok.GetComponent<RectTransform>().offsetMin = new Vector2(40f, 36f);
            ok.GetComponent<RectTransform>().offsetMax = new Vector2(-40f, 148f);
        }

        private void BuildOfferModal()
        {
            if (offerRoot != null) Destroy(offerRoot.gameObject);
            var root = UiFactory.CreateRect("OfferModal", modalLayer);
            UiFactory.Stretch(root);
            offerRoot = root;
            var dim = UiFactory.Solid(root, "Dim", UiTheme.Backdrop);
            UiFactory.Stretch(dim.rectTransform);
            var hc = AccessibilitySettings.HighContrast;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 36, 8);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Anchor(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panel.sizeDelta = new Vector2(860f, 660f);
            var offerBadge = UiFactory.Badge(panel, "RoccoBadge", "rocco", hc ? new Color(0.24f, 0.24f, 0.24f) : UiTheme.Orange, Color.white, 76f, UiTheme.PanelFrame);
            UiFactory.Anchor(offerBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            offerBadge.rectTransform.anchoredPosition = new Vector2(32f, -18f);
            var title = UiFactory.Label(panel.transform, "Title", "FIRST RAID COMPLETE!", 40, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(124f, -100f);
            title.rectTransform.offsetMax = new Vector2(-24f, -20f);
            var body = UiFactory.Label(panel.transform, "Body", "Your Starter Pack is ready!\nPreview only: no real money is charged, and there are no random pulls.", 30, UiTheme.Text, TextAnchor.UpperCenter);
            UiFactory.Anchor(body.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            body.rectTransform.offsetMin = new Vector2(36f, 330f);
            body.rectTransform.offsetMax = new Vector2(-36f, -110f);
            // What is in the pack, shown as icons with amounts.
            var packKinds = new[] { "coin", "card", "shield" };
            var packAmounts = new[] { "1,500", "x3", "x1" };
            foreach (var sku in game.Config.shop.skus)
            {
                if (sku.id == "starter-pack") packAmounts = new[] { sku.coins.ToString("N0", CultureInfo.InvariantCulture), "x" + sku.cards, "x" + sku.shields };
            }

            for (var i = 0; i < packKinds.Length; i++)
            {
                var packIcon = UiFactory.RichIcon(panel.transform, "Pack" + i, packKinds[i], 92f);
                UiFactory.Anchor(packIcon.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
                packIcon.rectTransform.anchoredPosition = new Vector2((i - 1) * 230f, 222f);
                var packLabel = UiFactory.Label(panel.transform, "PackAmount" + i, packAmounts[i], 32, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
                UiFactory.Anchor(packLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
                packLabel.rectTransform.sizeDelta = new Vector2(220f, 44f);
                packLabel.rectTransform.anchoredPosition = new Vector2((i - 1) * 230f, 172f);
            }
            var view = UiFactory.Button(panel.transform, "ViewShop", "VIEW OFFER", UiTheme.ButtonPrimary, UiTheme.PrimaryText, () =>
            {
                Destroy(root.gameObject);
                offerRoot = null;
                OpenSheet("shop");
            }, 30, true);
            UiFactory.Anchor(view.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f));
            view.GetComponent<RectTransform>().offsetMin = new Vector2(36f, 36f);
            view.GetComponent<RectTransform>().offsetMax = new Vector2(-12f, 148f);
            var later = UiFactory.Button(panel.transform, "Later", "LATER", UiTheme.Button, UiTheme.ButtonText, () =>
            {
                Destroy(root.gameObject);
                offerRoot = null;
            }, 30);
            UiFactory.Anchor(later.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            later.GetComponent<RectTransform>().offsetMin = new Vector2(12f, 36f);
            later.GetComponent<RectTransform>().offsetMax = new Vector2(-36f, 148f);
        }

        private static RectTransform AddPill(Transform parent, string name, string text, Color fill, Color textColor, int fontSize, float width, float height)
        {
            var hc = AccessibilitySettings.HighContrast;
            var radius = Mathf.RoundToInt(height * 0.5f);
            var pill = UiFactory.Panel(parent, name, hc ? new Color(0.2f, 0.2f, 0.2f, 1f) : fill, radius);
            var rect = pill.rectTransform;
            rect.sizeDelta = new Vector2(width, height);
            if (!hc)
            {
                var hiRect = UiFactory.CreateRect("Highlight", rect);
                UiFactory.Stretch(hiRect);
                var hi = hiRect.gameObject.AddComponent<Image>();
                hi.sprite = ProceduralTextures.RoundedHighlight(radius);
                hi.type = Image.Type.Sliced;
                hi.color = new Color(1f, 1f, 1f, 0.18f);
                hi.raycastTarget = false;
            }

            var label = UiFactory.Label(rect, "Text", text, fontSize, textColor, TextAnchor.MiddleCenter, true, false);
            UiFactory.Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(8f, 0f);
            label.rectTransform.offsetMax = new Vector2(-8f, 0f);
            return rect;
        }

        private static float AddTagChip(Transform parent, string text, Color fill, Color textColor, float rightX)
        {
            var width = Mathf.Max(84f, 30f + text.Length * 12.5f);
            var rect = AddPill(parent, "Tag", text, fill, textColor, 19, width, 34f);
            UiFactory.Anchor(rect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            rect.anchoredPosition = new Vector2(rightX, -6f);
            return rightX - width - 6f;
        }

        private RectTransform stokeMarker;
        private string stokeTargetId;
        private int stokeTargetMs;
        private float stokeStart;
        private bool stokePreview; // screenshot tool only

        // Raid timing strike: replaces the target list inside the same prompt root, so every existing close path cleans it up.
        private void BuildStokePanel(string targetId)
        {
            if (targetRoot != null) Destroy(targetRoot.gameObject);
            var root = UiFactory.CreateRect("StokeSheet", sheetLayer);
            UiFactory.Anchor(root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            root.offsetMin = new Vector2(24f, 420f);
            root.offsetMax = new Vector2(-24f, 1000f);
            targetRoot = root;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 36, 8);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Stretch(panel);
            var title = UiFactory.TitleLabel(panel, "Title", "TIME YOUR STRIKE", 44, UiTheme.Text);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(24f, -100f);
            title.rectTransform.offsetMax = new Vector2(-24f, -24f);
            var sub = UiFactory.Label(panel, "Sub", "Stop the marker in the gold zone.\nPerfect x2  \u2022  Great x1.5  \u2022  Good x1.2", 26, UiTheme.Muted, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(sub.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            sub.rectTransform.offsetMin = new Vector2(24f, -200f);
            sub.rectTransform.offsetMax = new Vector2(-24f, -104f);

            stokeTargetId = targetId;
            stokeTargetMs = StokeMath.TargetMs(game.Session.RaidsLaunched);
            var track = UiFactory.CreateRect("Track", panel);
            UiFactory.Anchor(track, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            track.offsetMin = new Vector2(48f, -320f);
            track.offsetMax = new Vector2(-48f, -236f);
            track.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.06f, 0.24f, 1f);
            track.gameObject.AddComponent<RectMask2D>();
            StokeZone(track, 500, new Color(0.25f, 0.55f, 0.95f, 1f));
            StokeZone(track, 250, new Color(0.2f, 0.78f, 0.45f, 1f));
            StokeZone(track, 80, UiTheme.GoldV3);
            stokeMarker = UiFactory.CreateRect("Marker", track);
            stokeMarker.anchorMin = new Vector2(0f, 0f);
            stokeMarker.anchorMax = new Vector2(0f, 1f);
            stokeMarker.sizeDelta = new Vector2(12f, 0f);
            stokeMarker.gameObject.AddComponent<Image>().color = Color.white;

            var strike = UiFactory.Button(panel, "Strike", "STRIKE!", UiTheme.ButtonPrimary, UiTheme.PrimaryText, FinishStoke, 44, true);
            UiFactory.Anchor(strike.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            strike.GetComponent<RectTransform>().offsetMin = new Vector2(60f, 36f);
            strike.GetComponent<RectTransform>().offsetMax = new Vector2(-60f, 196f);
            stokeStart = Time.unscaledTime;
        }

        private void StokeZone(RectTransform track, int halfMs, Color color)
        {
            var zone = UiFactory.CreateRect("Zone" + halfMs, track);
            zone.anchorMin = new Vector2(Mathf.Clamp01((stokeTargetMs - halfMs) / (float)StokeMath.BarMs), 0f);
            zone.anchorMax = new Vector2(Mathf.Clamp01((stokeTargetMs + halfMs) / (float)StokeMath.BarMs), 1f);
            zone.offsetMin = Vector2.zero;
            zone.offsetMax = Vector2.zero;
            var image = zone.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private void UpdateStoke()
        {
            if (stokeMarker == null) return;
            if (stokePreview) stokeStart = Time.unscaledTime - 0.7f;
            var elapsed = (Time.unscaledTime - stokeStart) * 1000f;
            var x = Mathf.Clamp01(elapsed / StokeMath.BarMs);
            stokeMarker.anchorMin = new Vector2(x, 0f);
            stokeMarker.anchorMax = new Vector2(x, 1f);
            if (elapsed > StokeMath.BarMs) FinishStoke(); // ran out: a miss, the raid still lands
        }

        private void FinishStoke()
        {
            if (stokeMarker == null) return;
            var elapsed = Mathf.RoundToInt((Time.unscaledTime - stokeStart) * 1000f);
            stokeMarker = null;
            game.ResolvePendingTarget(stokeTargetId, StokeMath.BonusBp(stokeTargetMs, elapsed));
            if (targetRoot != null) { Destroy(targetRoot.gameObject); targetRoot = null; }
            promptDismissed = false;
            pendingPromptKind = null;
        }

        private void BuildTargetSheet()
        {
            if (targetRoot != null) Destroy(targetRoot.gameObject);
            var root = UiFactory.CreateRect("TargetSheet", sheetLayer);
            UiFactory.Anchor(root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            root.offsetMin = new Vector2(24f, 280f);
            root.offsetMax = new Vector2(-24f, 1140f); // tall enough that the third target clears the buttons
            targetRoot = root;
            var hc = AccessibilitySettings.HighContrast;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 36, 8);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Stretch(panel);
            var kind = game.PromptKind;
            var title = UiFactory.Label(panel.transform, "Title", kind == "raid" ? "PICK A RAID TARGET" : "PICK A WRECK TARGET", 40, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(24f, -80f);
            title.rectTransform.offsetMax = new Vector2(-24f, -12f);
            var sub = UiFactory.Label(panel.transform, "Sub", "Choose one of 3 Sparring rivals. If you push without choosing, the highlighted one is used.", 25, UiTheme.Muted, TextAnchor.MiddleCenter);
            UiFactory.Anchor(sub.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            sub.rectTransform.offsetMin = new Vector2(24f, -140f);
            sub.rectTransform.offsetMax = new Vector2(-24f, -76f);

            var targets = game.Session.RaidTargets();
            var y = 164f;
            for (var i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                var id = target.id;
                var detail = kind == "raid"
                    ? "Vault " + target.vault + "c - steal up to " + target.previewSteal + "c"
                    : "Shield " + (target.shield > 0 ? "ON" : "off") + " - damaged landmarks " + target.damagedLandmarks;
                var button = UiFactory.Button(panel.transform, "Target" + i, target.name + "\n" + detail,
                    target.recommended ? UiTheme.ButtonPrimary : (hc ? UiTheme.Panel : UiTheme.RoyalBlue),
                    target.recommended ? UiTheme.PrimaryText : Color.white,
                    () =>
                    {
                        // Raids get a timing strike; reduced motion skips it (no moving target to chase).
                        if (kind == "raid" && !AccessibilitySettings.ReducedMotion) { BuildStokePanel(id); return; }
                        game.ResolvePendingTarget(id);
                        if (targetRoot != null) { Destroy(targetRoot.gameObject); targetRoot = null; }
                        promptDismissed = false;
                        pendingPromptKind = null;
                    }, 29, target.recommended);
                var targetIcon = UiFactory.RichIcon(button.transform, "TargetIcon", kind == "raid" ? "coin" : "shield", 84f);
                UiFactory.Anchor(targetIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
                targetIcon.rectTransform.anchoredPosition = new Vector2(28f, 0f);
                UiFactory.Anchor(button.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                button.GetComponent<RectTransform>().offsetMin = new Vector2(26f, -y - 156f);
                button.GetComponent<RectTransform>().offsetMax = new Vector2(-26f, -y);
                var targetLabel = button.GetComponentInChildren<Text>();
                if (targetLabel != null)
                {
                    targetLabel.rectTransform.offsetMin = new Vector2(14f, 8f);
                    targetLabel.rectTransform.offsetMax = new Vector2(-14f, -34f);
                }

                var chipX = -14f;
                if (target.revenge) chipX = AddTagChip(button.transform, "REVENGE +" + (game.Config.raid.revengeBonusBp / 100) + "%", hc ? UiTheme.Accent : UiTheme.Rose, hc ? Color.black : Color.white, chipX);
                if (target.recommended) chipX = AddTagChip(button.transform, "RECOMMENDED", hc ? UiTheme.Accent : UiTheme.Gold, hc ? Color.black : UiTheme.Brown, chipX);
                if (target.sparring) chipX = AddTagChip(button.transform, "SPARRING", hc ? new Color(0.3f, 0.3f, 0.3f) : UiTheme.Sky, Color.white, chipX);
                y += 168f;
            }

            var autoButton = UiFactory.Button(panel.transform, "Auto", "USE HIGHLIGHTED TARGET", UiTheme.ButtonPrimary, UiTheme.PrimaryText, () =>
            {
                game.ConfirmPrompt();
                if (targetRoot != null) { Destroy(targetRoot.gameObject); targetRoot = null; }
                promptDismissed = false;
                pendingPromptKind = null;
            }, 26, true);
            UiFactory.Anchor(autoButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            autoButton.GetComponent<RectTransform>().sizeDelta = new Vector2(520f, 104f);
            autoButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(26f, 26f);
            var later = UiFactory.Button(panel.transform, "Later", "DECIDE LATER", UiTheme.Button, UiTheme.ButtonText, DismissPrompt, 26);
            UiFactory.Anchor(later.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            later.GetComponent<RectTransform>().sizeDelta = new Vector2(380f, 104f);
            later.GetComponent<RectTransform>().anchoredPosition = new Vector2(-26f, 26f);
        }

        // ---------- Sheets ----------

        private void OpenSheet(string name)
        {
            CloseSheet();
            openSheet = name;
            if (game != null && game.AudioDirector != null) game.AudioDirector.PlayUiOpen();
            var root = UiFactory.CreateRect("Sheet:" + name, sheetLayer);
            UiFactory.Stretch(root);
            sheetPanelRoot = root;
            var dim = UiFactory.Solid(root, "Dim", UiTheme.Backdrop);
            UiFactory.Stretch(dim.rectTransform);
            var hc = AccessibilitySettings.HighContrast;
            var panelFill = UiFactory.FramedPanel(root, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 44, 6);
            var panel = (RectTransform)panelFill.transform.parent;
            UiFactory.Anchor(panel, new Vector2(0.035f, 0.05f), new Vector2(0.965f, 0.955f), new Vector2(0.5f, 0.5f));
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;
            var anim = panel.gameObject.AddComponent<UiSheetAnimator>();
            anim.Begin(AccessibilitySettings.ReducedMotion ? 0f : -90f);

            string badgeIcon;
            Color badgeColor;
            SheetBadge(name, out badgeIcon, out badgeColor);
            var ribbon = UiFactory.Ribbon(panel, "TitleRibbon", TitleFor(name), hc ? null : "ribbon_gold", 36, hc ? UiTheme.AccentText : UiTheme.InkV3);
            var ribbonRect = ribbon.rectTransform;
            UiFactory.Anchor(ribbonRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            ribbonRect.sizeDelta = new Vector2(760f, 112f);
            ribbonRect.anchoredPosition = new Vector2(0f, -6f);
            var title = ribbon.GetComponentInChildren<Text>();
            if (title != null)
            {
                title.fontSize = UiTheme.Font(36);
                UiText.AutoFit(title, 36);
            }

            var titleBadge = UiFactory.Medallion(panel, "TitleBadge", badgeIcon, hc ? UiTheme.Accent : badgeColor, 98f);
            UiFactory.Anchor(titleBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            titleBadge.rectTransform.anchoredPosition = new Vector2(18f, -14f);

            var subtitle = UiFactory.Label(panel.transform, "Subtitle", SheetSubtitle(name), 25, UiTheme.Muted, TextAnchor.MiddleCenter, true, false);
            UiFactory.Anchor(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            subtitle.rectTransform.offsetMin = new Vector2(120f, -142f);
            subtitle.rectTransform.offsetMax = new Vector2(-120f, -104f);
            subtitle.horizontalOverflow = HorizontalWrapMode.Overflow;

            var close = UiFactory.CircleButton(panel.transform, "Close", hc ? UiTheme.ButtonPrimary : UiTheme.VelvetV3, hc ? UiTheme.PanelFrame : UiTheme.Gold, CloseSheet);
            UiFactory.Anchor(close.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(96f, 96f);
            close.GetComponent<RectTransform>().anchoredPosition = new Vector2(-14f, -8f);
            var closeIcon = UiFactory.Icon(close.transform, "CloseIcon", "close", hc ? UiTheme.PrimaryText : Color.white, 38f);
            UiFactory.Anchor(closeIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            closeIcon.rectTransform.anchoredPosition = Vector2.zero;

            var contentArea = UiFactory.CreateRect("ContentArea", panel.transform);
            UiFactory.Anchor(contentArea, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            contentArea.offsetMin = new Vector2(20f, 22f);
            contentArea.offsetMax = new Vector2(-20f, -152f);

            RectTransform scrollContent;
            UiFactory.Scroll(contentArea, "Scroll", out scrollContent, 16f, true);
            BuildSheetBody(name, scrollContent);

            if (!hc)
            {
                var topFade = UiFactory.CreateRect("TopFade", contentArea);
                UiFactory.Anchor(topFade, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                topFade.offsetMin = new Vector2(14f, -36f);
                topFade.offsetMax = new Vector2(-14f, 0f);
                var topFadeImg = topFade.gameObject.AddComponent<Image>();
                topFadeImg.sprite = ProceduralTextures.FadeDown();
                topFadeImg.color = new Color(0.165f, 0.082f, 0.33f, 0.96f);
                topFadeImg.raycastTarget = false;
                var bottomFade = UiFactory.CreateRect("BottomFade", contentArea);
                UiFactory.Anchor(bottomFade, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                bottomFade.offsetMin = new Vector2(14f, 0f);
                bottomFade.offsetMax = new Vector2(-14f, 36f);
                var bottomFadeImg = bottomFade.gameObject.AddComponent<Image>();
                bottomFadeImg.sprite = ProceduralTextures.FadeUp();
                bottomFadeImg.color = new Color(0.165f, 0.082f, 0.33f, 0.96f);
                bottomFadeImg.raycastTarget = false;
            }

            if (game != null && game.Session != null) UpdateHud();
        }

        private static string SheetSubtitle(string name)
        {
            switch (name)
            {
                case "hub": return "Everything in your kingdom";
                case "raid": return "Sparring rivals \u2022 pick a target";
                case "album": return "Collect, duplicate, craft";
                case "quests": return "Daily and weekly objectives";
                case "events": return "Limited-time event windows";
                case "pass": return "Season track and rewards";
                case "shop": return "Starter packs and coin bundles";
                case "guild": return "Preview \u2022 mock roster";
                case "league": return "Weekly bracket preview";
                case "how": return "Odds, pity, caps and fair play";
                case "settings": return "Accessibility, audio and privacy";
                case "world": return "Kingdoms and landmarks";
                case "dev": return "Developer tools";
                case "awards": return "Milestones from every system";
                default: return string.Empty;
            }
        }

        private static void SheetBadge(string name, out string icon, out Color color)
        {
            switch (name)
            {
                case "hub": icon = "star"; color = new Color32(0x8A, 0x5C, 0xF6, 0xFF); break;
                case "raid": icon = "raid"; color = new Color32(0xB8, 0x3A, 0x3C, 0xFF); break;
                case "album": icon = "card"; color = new Color32(0x6B, 0x3F, 0xC8, 0xFF); break;
                case "quests": icon = "check"; color = new Color32(0x17, 0x8C, 0x7E, 0xFF); break;
                case "events": icon = "event"; color = new Color32(0xC2, 0x36, 0x74, 0xFF); break;
                case "pass": icon = "pass"; color = new Color32(0x33, 0x5D, 0xD2, 0xFF); break;
                case "shop": icon = "shop"; color = new Color32(0x2A, 0x92, 0x4F, 0xFF); break;
                case "guild": icon = "guild"; color = new Color32(0xC9, 0x6A, 0x1E, 0xFF); break;
                case "league": icon = "league"; color = new Color32(0xB6, 0x86, 0x1C, 0xFF); break;
                case "how": icon = "info"; color = new Color32(0x2A, 0x7C, 0xB8, 0xFF); break;
                case "settings": icon = "settings"; color = new Color32(0x45, 0x49, 0x7E, 0xFF); break;
                case "world": icon = "star"; color = new Color32(0x17, 0x8C, 0x7E, 0xFF); break;
                case "dev": icon = "settings"; color = new Color32(0x5A, 0x34, 0x18, 0xFF); break;
                case "awards": icon = "trophy"; color = new Color32(0x8C, 0x3F, 0xA0, 0xFF); break;
                default: icon = "star"; color = new Color32(0x33, 0x5D, 0xD2, 0xFF); break;
            }
        }

        private string TitleFor(string name)
        {
            switch (name)
            {
                case "hub": return "ROYAL HUB";
                case "raid": return "SPARRING RIVALS";
                case "album": return "RELIC ALBUM";
                case "quests": return "QUESTS";
                case "events": return "EVENTS";
                case "pass": return "TUMBLE PASS";
                case "shop": return "SHOP";
                case "guild": return "GUILD PREVIEW";
                case "league": return "LEAGUE PREVIEW";
                case "how": return "HOW REWARDS WORK";
                case "settings": return "SETTINGS";
                case "world": return "WORLD MAP";
                case "dev": return "DEV OVERLAY";
                case "awards": return "AWARDS";
                default: return name.ToUpperInvariant();
            }
        }

        private void BuildSheetBody(string name, RectTransform content)
        {
            UiTheme.OnDark = true;
            cardHue = 0;
            try { BuildSheetRows(name, content); }
            finally { UiTheme.OnDark = false; }
        }

        private void BuildSheetRows(string name, RectTransform content)
        {
            switch (name)
            {
                case "hub": BuildHubSheet(content); break;
                case "raid": BuildRaidSheet(content); break;
                case "album": BuildAlbumSheet(content); break;
                case "quests": BuildQuestsSheet(content); break;
                case "events": BuildEventsSheet(content); break;
                case "pass": BuildPassSheet(content); break;
                case "shop": BuildShopSheet(content); break;
                case "guild": BuildGuildSheet(content); break;
                case "league": BuildLeagueSheet(content); break;
                case "how": BuildHowSheet(content); break;
                case "settings": BuildSettingsSheet(content); break;
                case "world": BuildWorldSheet(content); break;
                case "dev": if (Debug.isDebugBuild) BuildDevSheet(content); break;
                case "awards": BuildAwardsSheet(content); break;
            }
        }

        private RectTransform gridRow;
        private int gridColumn;
        private int cardHue;
        private static readonly UiRamp[] CardRamps = { UiTheme.AzureRamp, UiTheme.RoseRamp, UiTheme.AmethystRamp, UiTheme.OrangeRamp, UiTheme.JadeRamp };

        // A menu card in the next colour of the cycle: bright at the top, deeper at the bottom, gold rim.
        private Image VividCard(Transform parent)
        {
            if (AccessibilitySettings.HighContrast) return UiFactory.Card(parent, "Row", 26);
            var ramp = CardRamps[cardHue++ % CardRamps.Length];
            var fill = UiFactory.Card(parent, "Row", 26, ramp.Base);
            var deep = UiFactory.AddOverlay(fill.transform, "Deep", ProceduralTextures.RoundedShade(24), new Color(ramp.Lo.r, ramp.Lo.g, ramp.Lo.b, 0.9f)); // rounded, so it stays inside the corners
            deep.transform.SetAsFirstSibling();
            return fill;
        }

        // Card art that tells rewards apart at a glance: coins fan out into one, two or three by amount,
        // and a second reward kind (card, shield) rides as a small badge on the corner.
        private static void AddRewardArt(RectTransform card, string rewardText, string fallbackKind, float size, float top)
        {
            var lower = (rewardText ?? string.Empty).ToLowerInvariant();
            var kinds = new List<string>();
            var coinMatch = System.Text.RegularExpressions.Regex.Match(lower, @"(\d+)\s*c\b");
            var coins = 0;
            if (coinMatch.Success) int.TryParse(coinMatch.Groups[1].Value, out coins);
            if (coinMatch.Success || lower.Contains("coin")) kinds.Add("coin");
            if (lower.Contains("gem")) kinds.Add("gem");
            if (lower.Contains("card")) kinds.Add("card");
            if (lower.Contains("shield")) kinds.Add("shield");
            if (kinds.Count == 0) kinds.Add(fallbackKind ?? "coin");

            var root = UiFactory.CreateRect("RewardArt", card);
            UiFactory.Anchor(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            root.sizeDelta = new Vector2(size, size);
            root.anchoredPosition = new Vector2(0f, -top);
            if (!AccessibilitySettings.HighContrast)
            {
                var burst = UiFactory.AddOverlay(root, "Burst", ProceduralTextures.Sunburst(), new Color(1f, 0.97f, 0.7f, 0.85f));
                burst.rectTransform.offsetMin = new Vector2(-size * 0.75f, -size * 0.75f);
                burst.rectTransform.offsetMax = new Vector2(size * 0.75f, size * 0.75f);
                var glow = UiFactory.AddOverlay(root, "Glow", ProceduralTextures.RadialGlow(), new Color(1f, 1f, 0.85f, 0.6f));
                glow.rectTransform.offsetMin = new Vector2(-size * 0.3f, -size * 0.3f);
                glow.rectTransform.offsetMax = new Vector2(size * 0.3f, size * 0.3f);
            }

            var copies = kinds[0] == "coin" ? (coins >= 1500 ? 3 : (coins >= 300 ? 2 : 1)) : 1;
            for (var i = 0; i < copies; i++)
            {
                var icon = UiFactory.RichIcon(root, "RewardIcon", kinds[0], copies == 1 ? size : size * 0.78f);
                var spread = copies == 1 ? 0f : (i - (copies - 1) * 0.5f) * size * 0.34f;
                icon.rectTransform.anchoredPosition = new Vector2(spread, copies == 3 && i == 1 ? size * 0.08f : 0f);
            }

            for (var k = 1; k < kinds.Count && k < 3; k++)
            {
                var extra = UiFactory.RichIcon(root, "RewardExtra", kinds[k], size * 0.46f);
                extra.rectTransform.anchoredPosition = new Vector2((k == 1 ? 1f : -1f) * size * 0.52f, -size * 0.26f);
            }
        }

        // Store-style card for the two-column grids: reward icon, title, detail, optional progress bar, action button.
        // Call with a fresh grid (gridRow = null) after any full-width row.
        private Button AddGridCard(RectTransform content, string title, string detail, string rewardText, float progress, string buttonText, bool ready, Action onClick)
        {
            if (gridRow == null || gridColumn == 0)
            {
                gridRow = UiFactory.CreateRect("GridRow", content);
                UiFactory.PreferredHeight(gridRow.gameObject, 312f);
                gridColumn = 0;
            }

            var fill = VividCard(gridRow);
            var card = (RectTransform)fill.transform.parent;
            card.anchorMin = new Vector2(gridColumn == 0 ? 0f : 0.5f, 0f);
            card.anchorMax = new Vector2(gridColumn == 0 ? 0.5f : 1f, 1f);
            card.offsetMin = new Vector2(gridColumn == 0 ? 0f : 6f, 0f);
            card.offsetMax = new Vector2(gridColumn == 0 ? -6f : 0f, 0f);
            gridColumn = 1 - gridColumn;

            AddRewardArt(card, rewardText, "coin", 84f, 18f);

            var titleLabel = UiFactory.Label(card, "Text", title, 25, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            titleLabel.rectTransform.anchoredPosition = new Vector2(0f, -106f);
            titleLabel.rectTransform.sizeDelta = new Vector2(-20f, 34f);
            titleLabel.enableAutoSizing = true; // long names shrink to fit one line
            titleLabel.fontSizeMin = 16f;
            titleLabel.fontSizeMax = 25f;
            titleLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;

            var detailLabel = UiFactory.Label(card, "Contents", detail, 21, UiTheme.Muted, TextAnchor.MiddleCenter, true, false);
            UiFactory.Anchor(detailLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            detailLabel.rectTransform.anchoredPosition = new Vector2(0f, -140f);
            detailLabel.rectTransform.sizeDelta = new Vector2(-20f, 54f);

            if (progress >= 0f)
            {
                var hc = AccessibilitySettings.HighContrast;
                var track = UiFactory.Solid(card, "ProgressTrack", new Color(0f, 0f, 0f, 0.35f));
                track.raycastTarget = false;
                UiFactory.Anchor(track.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                track.rectTransform.sizeDelta = new Vector2(-36f, 16f);
                track.rectTransform.anchoredPosition = new Vector2(0f, 100f);
                var bar = UiFactory.Solid(track.transform, "ProgressFill", hc ? UiTheme.Accent : (ready ? UiTheme.Lime : UiTheme.GoldHiV3));
                bar.raycastTarget = false;
                bar.rectTransform.anchorMin = Vector2.zero;
                bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
                bar.rectTransform.offsetMin = Vector2.zero;
                bar.rectTransform.offsetMax = Vector2.zero;
            }

            var button = RowButton(card, buttonText, onClick, 200f, ready);
            var buttonRect = button.GetComponent<RectTransform>();
            UiFactory.Anchor(buttonRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            buttonRect.sizeDelta = new Vector2(-28f, 76f);
            buttonRect.anchoredPosition = new Vector2(0f, 14f);
            UiFactory.SetButtonInteractable(button, ready);
            return button;
        }

        private RectTransform AddRow(RectTransform content, float height)
        {
            var fill = UiFactory.Card(content, "Row", 22);
            var row = (RectTransform)fill.transform.parent;
            UiFactory.PreferredHeight(row.gameObject, height);
            return row;
        }

        private void AddHeroCard(RectTransform content, string iconKind, string title, string subtitle, float height)
        {
            var hc = AccessibilitySettings.HighContrast;
            // The hero card wears the sheet's own colour, so each menu has an identity at a glance.
            string heroBadgeIcon;
            Color heroColor;
            SheetBadge(openSheet, out heroBadgeIcon, out heroColor);
            var heroText = hc ? UiTheme.Text : Color.white;
            var fill = hc ? UiFactory.Card(content, "HeroCard", 28) : UiFactory.Card(content, "HeroCard", 28, heroColor, Color.Lerp(heroColor, Color.black, 0.5f));
            var hero = (RectTransform)fill.transform.parent;
            UiFactory.PreferredHeight(hero.gameObject, height);
            if (hc) fill.color = new Color(1f, 1f, 1f, 0.001f);
            var haloRect = UiFactory.CreateRect("Halo", hero);
            UiFactory.Stretch(haloRect);
            haloRect.offsetMin = new Vector2(8f, 8f);
            haloRect.offsetMax = new Vector2(-8f, -8f);
            var halo = haloRect.gameObject.AddComponent<Image>();
            halo.sprite = ProceduralTextures.RadialGlow();
            halo.color = hc ? new Color(0f, 0f, 0f, 0f) : new Color(1f, 0.86f, 0.5f, 0.30f);
            halo.raycastTarget = false;
            var medal = UiFactory.Medallion(hero, "HeroIcon", iconKind, UiTheme.Amber, 112f);
            UiFactory.Anchor(medal.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            medal.rectTransform.anchoredPosition = new Vector2(24f, 0f);
            var titleLabel = UiFactory.Label(hero, "HeroTitle", title, 34, heroText, TextAnchor.MiddleLeft, true, true);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            titleLabel.rectTransform.offsetMin = new Vector2(158f, -6f);
            titleLabel.rectTransform.offsetMax = new Vector2(-24f, -14f);
            titleLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            titleLabel.verticalOverflow = VerticalWrapMode.Truncate;
            var subLabel = UiFactory.Label(hero, "HeroSub", subtitle, 24, hc ? UiTheme.Muted : new Color(1f, 1f, 1f, 0.9f), TextAnchor.UpperLeft, true, false);
            UiFactory.Anchor(subLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f));
            subLabel.rectTransform.offsetMin = new Vector2(158f, 10f);
            subLabel.rectTransform.offsetMax = new Vector2(-24f, 4f);
            subLabel.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private static void AddStepPips(RectTransform row, int step, int total)
        {
            const float size = 18f;
            const float gap = 8f;
            var startX = 24f;
            for (var i = 0; i < total; i++)
            {
                var pip = UiFactory.Panel(row, "StepPip" + i, i < step ? UiTheme.Gold : (AccessibilitySettings.HighContrast ? new Color(0.35f, 0.35f, 0.35f, 1f) : new Color(0.42f, 0.30f, 0.16f, 0.22f)), 9);
                pip.sprite = ProceduralTextures.Circle();
                pip.raycastTarget = false;
                UiFactory.Anchor(pip.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
                pip.rectTransform.sizeDelta = new Vector2(size, size);
                pip.rectTransform.anchoredPosition = new Vector2(startX + i * (size + gap), 12f);
            }
        }

        private static void AddRowRing(RectTransform row, float fraction, Color fillColor)
        {
            var ring = UiFactory.ProgressRing(row, "Ring", fraction, 68f, fillColor);
            var ringRoot = (RectTransform)ring.transform.parent;
            UiFactory.Anchor(ringRoot, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            ringRoot.anchoredPosition = new Vector2(-268f, 0f);
            var back = ringRoot.GetComponent<Image>();
            if (back != null) back.raycastTarget = false;
            var label = UiFactory.Label(ringRoot, "Percent", Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f) + "%", 16, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
            UiFactory.Stretch(label.rectTransform);
        }
        private void BuildHubSheet(RectTransform content)
        {
            var session = game.Session;
            var totalAwards = session.AchievementViews().Count;
            AddHubRow(content, 368f,
                "RAID TARGETS", "Sparring rivals ready", "raid", UiTheme.CoralV3, 0, () => OnRail(0),
                "WORLD MAP", "Build and repair landmarks", "world", UiTheme.Jade, 0, () => OnRail(11));
            AddHubRow(content, 368f,
                "GUILD", "Guild chest level " + session.Guild.ChestLevel, "guild", UiTheme.Amber, session.Guild.CanRequest || session.Guild.CanGift ? 1 : 0, () => OnRail(6),
                "LEAGUE", "Weekly bracket preview", "league", UiTheme.GoldV3, session.League.ClaimedThisWeek ? 0 : 1, () => OnRail(7));
            AddHubRow(content, 368f,
                "AWARDS", "Ready " + session.ReadyAchievementCount() + " of " + totalAwards, "trophy", UiTheme.PlumV3, session.ReadyAchievementCount(), () => OnRail(10),
                "HOW REWARDS WORK", "Odds, pity, caps and fair play", "how", UiTheme.Azure, 0, () => OpenSheet("how"));
            AddHubRow(content, 368f,
                "BUILD & TOPPLE", "Level select, codex, sandbox", "push", UiTheme.OrangeV3, 0, () => OnRail(8),
                "SETTINGS", "Accessibility, audio and privacy", "settings", UiTheme.Slate, 0, () => OnRail(9));
        }

        private void AddHubRow(RectTransform content, float height,
            string titleA, string subA, string iconA, Color colorA, int badgeA, Action actionA,
            string titleB, string subB, string iconB, Color colorB, int badgeB, Action actionB)
        {
            var row = UiFactory.CreateRect("HubRow", content);
            UiFactory.PreferredHeight(row.gameObject, height);
            AddHubTile(row, true, titleA, subA, iconA, colorA, badgeA, actionA);
            AddHubTile(row, false, titleB, subB, iconB, colorB, badgeB, actionB);
        }

        private void AddHubTile(RectTransform row, bool left, string title, string subtitle, string iconKind, Color color, int badge, Action onClick)
        {
            var hc = AccessibilitySettings.HighContrast;
            // Each destination owns a colour: saturated glossy tiles read faster than eight identical cream cards.
            var tileText = hc ? UiTheme.Text : (color.grayscale > 0.62f ? UiTheme.InkV3 : Color.white);
            var fill = hc ? UiFactory.Card(row, "HubTile", 28) : UiFactory.Card(row, "HubTile", 28, color, Color.Lerp(color, Color.black, 0.5f));
            var tile = (RectTransform)fill.transform.parent;
            tile.anchorMin = new Vector2(left ? 0f : 0.5f, 0f);
            tile.anchorMax = new Vector2(left ? 0.5f : 1f, 1f);
            tile.offsetMin = new Vector2(left ? 0f : 5f, 0f);
            tile.offsetMax = new Vector2(left ? -5f : 0f, 0f);
            var target = tile.GetComponent<Image>();
            if (target != null) target.raycastTarget = true;
            var button = tile.gameObject.AddComponent<Button>();
            button.targetGraphic = target != null ? target : fill;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.02f, 1.02f, 1.02f, 1f);
            colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            var press = tile.gameObject.AddComponent<UiButtonPress>();
            press.Configure(tile);
            button.onClick.AddListener(() =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                onClick();
            });

            var medal = UiFactory.Medallion(tile, "Icon", iconKind, hc ? UiTheme.Accent : color, 168f);
            // Big icon on top, name and one-line hint below: the tiles fill the whole sheet.
            UiFactory.Anchor(medal.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            medal.rectTransform.anchoredPosition = new Vector2(0f, -30f);

            var titleLabel = UiFactory.Label(tile, "Title", title, 34, tileText, TextAnchor.MiddleCenter, true, true);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            titleLabel.rectTransform.offsetMin = new Vector2(12f, 88f);
            titleLabel.rectTransform.offsetMax = new Vector2(-12f, 152f);
            titleLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            titleLabel.verticalOverflow = VerticalWrapMode.Truncate;

            var subLabel = UiFactory.Label(tile, "Subtitle", subtitle, 24, hc ? UiTheme.Muted : new Color(tileText.r, tileText.g, tileText.b, 0.88f), TextAnchor.UpperCenter, true, false);
            UiFactory.Anchor(subLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            subLabel.rectTransform.offsetMin = new Vector2(16f, 18f);
            subLabel.rectTransform.offsetMax = new Vector2(-16f, 88f);
            subLabel.verticalOverflow = VerticalWrapMode.Truncate;

            if (badge > 0)
            {
                var badgeBack = UiFactory.Panel(tile, "Badge", hc ? UiTheme.Accent : UiTheme.RedV3, 18);
                badgeBack.sprite = ProceduralTextures.Circle();
                badgeBack.raycastTarget = false;
                UiFactory.AddShadow(badgeBack, 0.4f, -2f);
                UiFactory.Anchor(badgeBack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
                badgeBack.rectTransform.sizeDelta = new Vector2(40f, 40f);
                badgeBack.rectTransform.anchoredPosition = new Vector2(-10f, -10f);
                var badgeLabel = UiFactory.Label(badgeBack.transform, "Count", badge.ToString(CultureInfo.InvariantCulture), 20, hc ? Color.black : Color.white, TextAnchor.MiddleCenter, true, true);
                UiFactory.Stretch(badgeLabel.rectTransform);
            }
        }

        // Coins first: they are the reward in most rows; a row with no reward gets no icon.
        public static string RewardIconKind(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var lower = text.ToLowerInvariant();
            if (lower.Contains("coin") || System.Text.RegularExpressions.Regex.IsMatch(lower, @"\d+c\b")) return "coin";
            if (lower.Contains("gem")) return "gem";
            if (lower.Contains("card")) return "card";
            if (lower.Contains("shield")) return "shield";
            return null;
        }

        private Text RowText(RectTransform row, string text, int fontSize, float rightPadding, string iconSource = null)
        {
            var label = UiFactory.Label(row, "Text", text, fontSize + 3, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            // A row that names a reward shows that reward's icon, so the list scans without reading.
            var rewardKind = RewardIconKind(iconSource ?? text);
            if (rewardKind != null)
            {
                var rewardIcon = UiFactory.RichIcon(row, "RewardIcon", rewardKind, 56f);
                UiFactory.Anchor(rewardIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
                rewardIcon.rectTransform.anchoredPosition = new Vector2(16f, 0f);
            }

            label.rectTransform.offsetMin = new Vector2(rewardKind != null ? 86f : 22f, 6f);
            label.rectTransform.offsetMax = new Vector2(-rightPadding, -6f);
            return label;
        }

        private Button RowButton(RectTransform row, string text, Action onClick, float width = 250f, bool primary = false)
        {
            var button = UiFactory.Button(row, "Action", text, primary ? UiTheme.ButtonPrimary : UiTheme.Button, primary ? UiTheme.PrimaryText : UiTheme.ButtonText, () =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                onClick();
            }, 26);
            UiFactory.Anchor(button.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            button.GetComponent<RectTransform>().sizeDelta = new Vector2(width, 88f);
            button.GetComponent<RectTransform>().anchoredPosition = new Vector2(-12f, 0f);
            return button;
        }

        private void SheetAction(Action action)
        {
            action();
            game.SaveNow();
            UpdateHud();
            RebuildSheet();
        }

        private void RebuildSheet()
        {
            if (openSheet != null) OpenSheet(openSheet);
        }

        private void BuildRaidSheet(RectTransform content)
        {
            var session = game.Session;
            AddInfoRow(content, "Sparring rivals are labeled previews. Raid tokens let you pick 3 targets; Revenge pays +" + (game.Config.raid.revengeBonusBp / 100) + "% for " + game.Config.raid.revengeHours + "h after a hit.");
            if (session.HasPendingToken)
            {
                AddInfoRow(content, "Pending " + session.PendingTokenKind + " token - pick a target from the prompt, or push to auto-resolve the highlighted target.");
            }

            foreach (var rival in session.Raids.Rivals)
            {
                var row = AddRow(content, 132f);
                RowText(row, rival.name + " [SPARRING]" + (session.RevengeTargetId == rival.id ? "  REVENGE" : string.Empty) + "\nVault " + rival.vault + "c - shield " + (rival.shield > 0 ? "ON" : "off") + " - damaged landmarks " + rival.damagedLandmarks + "\nSteal preview " + DominoRush.Features.Raid.RaidState.PreviewSteal(game.Config, rival) + "c (cap " + game.Config.rivals.stealCapCoins + ")", 24, 24f);
            }
        }

        private void BuildAlbumSheet(RectTransform content)
        {
            var session = game.Session;
            var album = session.Album;
            var hc = AccessibilitySettings.HighContrast;
            AddInfoRow(content, "Collect relic cards in " + album.LiveSets + " live sets (" + album.LiveCards + " cards). Duplicate cards pay " + game.Config.album.duplicateDust + " dust; crafting fills a missing card at " + game.Config.album.craftCostDust + " dust. Complete a set for " + game.Config.album.setCompletionCoins + " coins.");
            var chapterTabs = UiFactory.CreateRect("ChapterTabs", content);
            UiFactory.PreferredHeight(chapterTabs.gameObject, 64f);
            for (var tabIndex = 0; tabIndex < album.LiveSets; tabIndex++)
            {
                var tabComplete = album.IsSetComplete(tabIndex);
                var tabPill = AddPill(chapterTabs, "Tab" + tabIndex, "SET " + (tabIndex + 1) + (tabComplete ? "  \u2713" : string.Empty), hc ? (tabComplete ? UiTheme.Accent : new Color(0.2f, 0.2f, 0.2f, 1f)) : (tabComplete ? UiTheme.Gold : UiTheme.PlumV3), hc ? (tabComplete ? Color.black : Color.white) : Color.white, 20, 180f, 50f);
                var tabRect = tabPill;
                tabRect.anchorMin = new Vector2(tabIndex / (float)album.LiveSets, 0.5f);
                tabRect.anchorMax = new Vector2((tabIndex + 1) / (float)album.LiveSets, 0.5f);
                tabRect.offsetMin = new Vector2(tabIndex == 0 ? 0f : 5f, -25f);
                tabRect.offsetMax = new Vector2(tabIndex == album.LiveSets - 1 ? 0f : -5f, 25f);
            }

            for (var s = 0; s < album.LiveSets; s++)
            {
                var ownedCount = 0;
                for (var c = 0; c < album.CardsPerSet; c++) if (album.HasCard(s, c)) ownedCount++;
                var sunny = s % 2 == 0;
                Color setFill = hc ? UiTheme.PanelAlt : (sunny ? (Color)new Color32(0xFF, 0xF0, 0xCC, 0xFF) : new Color32(0xFF, 0xE3, 0xF0, 0xFF));
                Color setFrame = hc ? UiTheme.PanelFrame : (sunny ? (Color)new Color32(0xFF, 0xB0, 0x30, 0xFF) : new Color32(0xFF, 0x7F, 0xB0, 0xFF));
                var setFillImg = UiFactory.FramedPanel(content, "Set" + s, setFill, setFrame, 28, 5);
                var setPanel = (RectTransform)setFillImg.transform.parent;
                UiFactory.PreferredHeight(setPanel.gameObject, 512f);
                var setTitle = UiFactory.Label(setPanel, "SetTitle", UiContent.SetName(s) + (album.IsSetComplete(s) ? "  -  COMPLETE!" : string.Empty) + "   [" + ownedCount + "/" + album.CardsPerSet + "]", 28, (AccessibilitySettings.HighContrast ? UiTheme.Text : UiTheme.InkV3), TextAnchor.MiddleLeft, true, false);
                UiFactory.Anchor(setTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                setTitle.rectTransform.offsetMin = new Vector2(22f, -58f);
                setTitle.rectTransform.offsetMax = new Vector2(-22f, -6f);
                for (var c = 0; c < album.CardsPerSet; c++)
                {
                    var owned = album.HasCard(s, c);
                    Color textColor = hc ? (owned ? Color.white : new Color(0.8f, 0.8f, 0.8f, 1f)) : (owned ? (Color)new Color32(0x2A, 0x14, 0x30, 0xFF) : (Color)new Color32(0x5E, 0x4F, 0x7A, 0xFF));
                    var tileFill = UiFactory.Card(setPanel, "Card" + c, owned ? "highlight" : "locked");
                    var tile = (RectTransform)tileFill.transform.parent;
                    if (!hc)
                    {
                        if (c % 2 == 1)
                        {
                            var tint = tile.GetComponent<Image>();
                            if (tint != null && tint.sprite == null) tint.color = new Color(1f, 0.985f, 0.95f, 1f);
                        }
                    }
                    UiFactory.Anchor(tile, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
                    tile.sizeDelta = new Vector2(300f, 132f);
                    tile.anchoredPosition = new Vector2(20f + (c % 3) * 318f, -68f - (c / 3) * 142f);
                    if (owned)
                    {
                        var glossRect = UiFactory.CreateRect("Gloss", tileFill.transform);
                        UiFactory.Stretch(glossRect);
                        glossRect.offsetMin = new Vector2(4f, 4f);
                        glossRect.offsetMax = new Vector2(-4f, -4f);
                        var gloss = glossRect.gameObject.AddComponent<Image>();
                        gloss.sprite = ProceduralTextures.Gloss();
                        gloss.color = new Color(1f, 1f, 1f, hc ? 0.08f : 0.32f);
                        gloss.raycastTarget = false;
                    }

                    var cardName = UiContent.CardName(s * album.CardsPerSet + c);
                    var label = UiFactory.Label(tile, "CardText", "CARD " + (c + 1) + "\n" + cardName + (owned ? string.Empty : "\nNot found yet"), 22, textColor, TextAnchor.MiddleCenter, true, false);
                    UiFactory.Stretch(label.rectTransform);
                    label.rectTransform.offsetMin = new Vector2(10f, 4f);
                    label.rectTransform.offsetMax = new Vector2(-10f, -4f);

                    Color stateColor;
                    Color stateTextColor;
                    if (hc)
                    {
                        stateColor = owned ? UiTheme.Accent : new Color(0.4f, 0.4f, 0.4f, 1f);
                        stateTextColor = owned ? Color.black : Color.white;
                    }
                    else
                    {
                        stateColor = owned ? (Color)new Color32(0x35, 0xC7, 0x59, 0xFF) : new Color32(0xBC, 0xAE, 0xD6, 0xFF);
                        stateTextColor = owned ? Color.white : new Color32(0x5E, 0x4F, 0x7A, 0xFF);
                    }

                    var stateBadge = UiFactory.Badge(tile, "StateBadge", owned ? "check" : "lock", stateColor, stateTextColor, 32f, hc ? UiTheme.PanelFrame : UiTheme.Gold);
                    UiFactory.Anchor(stateBadge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
                    stateBadge.rectTransform.anchoredPosition = new Vector2(-5f, -5f);
                }
            }
        }

        private static void AddProgressBar(RectTransform row, float fraction, Color fillColor)
        {
            var hc = AccessibilitySettings.HighContrast;
            var back = UiFactory.Panel(row, "ProgressBack", hc ? new Color(0.25f, 0.25f, 0.25f, 1f) : new Color(0.42f, 0.30f, 0.16f, 0.16f), 5);
            UiFactory.Anchor(back.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f));
            back.rectTransform.offsetMin = new Vector2(22f, 12f);
            back.rectTransform.offsetMax = new Vector2(-268f, 22f);
            back.raycastTarget = false;
            var clamped = Mathf.Clamp01(fraction);
            var fill = UiFactory.Panel(back.transform, "ProgressFill", fillColor, 5);
            UiFactory.Anchor(fill.rectTransform, new Vector2(0f, 0f), new Vector2(Mathf.Max(0.02f, clamped), 1f), new Vector2(0.5f, 0.5f));
            fill.rectTransform.offsetMin = new Vector2(1f, 1f);
            fill.rectTransform.offsetMax = new Vector2(-1f, -1f);
            fill.raycastTarget = false;
            fill.gameObject.SetActive(clamped > 0.001f);
        }

        private void BuildQuestsSheet(RectTransform content)
        {
            var session = game.Session;
            var hc = AccessibilitySettings.HighContrast;
            var slots = session.Quests.DailySlots();
            var now = session.Clock();
            var secsLeft = (int)Mathf.Max(0f, (float)(now.Date.AddDays(1) - now).TotalSeconds);
            AddHeroCard(content, "quests", "DAILY QUESTS", "Refreshes in " + FormatSeconds(secsLeft) + "  \u2022  Weekly + streak included", 154f);
            AddInfoRow(content, "New quests arrive every day at midnight (UTC). Finish them to earn coins, cards and shields.");
            gridRow = null;
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var index = i;
                AddGridCard(content, MetricName(slot.metric), RewardText(slot.coins, slot.cards, slot.shields, slot.pushes), RewardText(slot.coins, slot.cards, slot.shields, slot.pushes),
                    slot.target > 0 ? slot.progress / (float)slot.target : 0f, slot.claimed ? "CLAIMED" : (slot.ready ? "CLAIM" : slot.progress + "/" + slot.target), slot.ready, () =>
                {
                    var claim = game.Session.ClaimDailyQuest(index);
                    if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok && claim.doubled);
                    if (claim.ok) ShowBanner(claim.doubled ? "Daily quest doubled! +" + claim.coins + " coins" : "Quest reward claimed!");
                    else ShowBanner("Quest not ready yet.");
                });
            }

            var weekly = session.Quests.WeeklySlot();
            if (weekly != null)
            {
                var weeklyReward = RewardText(weekly.coins, weekly.cards, weekly.shields, weekly.pushes);
                AddGridCard(content, "Weekly: " + MetricName(weekly.metric), weeklyReward, weeklyReward, weekly.target > 0 ? weekly.progress / (float)weekly.target : 0f,
                    weekly.claimed ? "CLAIMED" : (weekly.ready ? "CLAIM" : weekly.progress + "/" + weekly.target), weekly.ready, () =>
                {
                    var claim = game.Session.ClaimWeeklyQuest();
                    if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                    ShowBanner(claim.ok ? "Weekly quest reward claimed!" : "Weekly quest not ready yet.");
                });
            }

            var streak = session.Streak;
            var streakReady = streak.CanClaim(session.Clock());
            var streakReward = StreakRewardText(game.Config, streak.NextDay);
            AddGridCard(content, "7-day streak: day " + streak.NextDay, streakReward, streakReward, Mathf.Clamp01((streak.NextDay - 1) / 7f),
                streakReady ? "CLAIM DAY " + streak.NextDay : "TOMORROW", streakReady, () =>
            {
                var claim = game.Session.ClaimStreak();
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                ShowBanner(claim.ok ? "Streak day " + claim.day + " claimed!" : "Streak not ready yet.");
            });
        }

        private static string StreakRewardText(TumbleConfig config, int day)
        {
            var index = Mathf.Clamp(day - 1, 0, config.streaks.days.Length - 1);
            var d = config.streaks.days[index];
            return RewardText(d.coins, d.card, d.shield, d.push);
        }

        private static string RewardText(int coins, int cards, int shields, int pushes)
        {
            var parts = new List<string>();
            if (coins > 0) parts.Add(coins + "c");
            if (cards > 0) parts.Add(cards + " card");
            if (shields > 0) parts.Add(shields + " shield");
            if (pushes > 0) parts.Add(pushes + " push");
            return parts.Count == 0 ? "-" : string.Join(" + ", parts.ToArray());
        }

        private static string MetricName(string metric)
        {
            switch (metric)
            {
                case "pushes": return "Make pushes";
                case "upgrades": return "Upgrade landmarks";
                case "raidsOrWrecks": return "Resolve raids or wrecks";
                case "chargedPushes": return "Charged pushes";
                case "bigMoments": return "Big moments";
                default: return metric;
            }
        }

        private void BuildEventsSheet(RectTransform content)
        {
            var session = game.Session;
            AddInfoRow(content, "Limited-time events. Earn points while an event is active and claim every milestone you reach.");
            var slots = session.Events.Slots(session.Clock());
            for (var h = 0; h < slots.Count; h++)
            {
                if (!slots[h].enabled || !slots[h].active) continue;
                AddHeroCard(content, "events", slots[h].name, "Ends in " + FormatSeconds(slots[h].SecondsRemaining(session.Clock())) + "  \u2022  " + slots[h].points + " pts", 162f);
                break;
            }
            var hc = AccessibilitySettings.HighContrast;
            foreach (var slot in slots)
            {
                var row = AddRow(content, 108f);
                var status = !slot.enabled ? "DISABLED" : (slot.active ? "ACTIVE" : "UPCOMING");
                Color statusFill;
                Color statusText;
                if (!slot.enabled)
                {
                    statusFill = hc ? new Color(0.2f, 0.2f, 0.2f, 1f) : new Color(0.58f, 0.54f, 0.62f, 1f);
                    statusText = Color.white;
                }
                else if (slot.active)
                {
                    statusFill = hc ? UiTheme.Accent : UiTheme.Green;
                    statusText = hc ? Color.black : Color.white;
                }
                else
                {
                    statusFill = hc ? new Color(0.25f, 0.25f, 0.25f, 1f) : UiTheme.RoyalBlue;
                    statusText = Color.white;
                }

                var cursor = -12f;
                var statusWidth = Mathf.Max(104f, 26f + status.Length * 10.5f);
                var statusPill = AddPill(row, "Status", status, statusFill, statusText, 18, statusWidth, 36f);
                UiFactory.Anchor(statusPill, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
                statusPill.anchoredPosition = new Vector2(cursor, 0f);
                cursor -= statusWidth + 8f;

                if (slot.enabled && slot.active)
                {
                    var timerText = FormatSeconds(slot.SecondsRemaining(session.Clock())) + " left";
                    var timerWidth = Mathf.Max(100f, 24f + timerText.Length * 10.5f);
                    var timerPill = AddPill(row, "Timer", timerText, hc ? UiTheme.Accent : UiTheme.Gold, hc ? Color.black : UiTheme.Brown, 18, timerWidth, 36f);
                    UiFactory.Anchor(timerPill, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
                    timerPill.anchoredPosition = new Vector2(cursor, 0f);
                    cursor -= timerWidth + 8f;
                }

                var pointsText = slot.points + " pts";
                var pointsWidth = Mathf.Max(84f, 26f + pointsText.Length * 10.5f);
                var pointsPill = AddPill(row, "Points", pointsText, hc ? new Color(0.25f, 0.25f, 0.25f, 1f) : UiTheme.RoyalBlue, Color.white, 18, pointsWidth, 36f);
                UiFactory.Anchor(pointsPill, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
                pointsPill.anchoredPosition = new Vector2(cursor, 0f);
                cursor -= pointsWidth + 12f;

                var nameLabel = UiFactory.Label(row, "Name", slot.name, 26, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
                UiFactory.Anchor(nameLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
                nameLabel.rectTransform.offsetMin = new Vector2(22f, 6f);
                nameLabel.rectTransform.offsetMax = new Vector2(cursor, -6f);
            }

            gridRow = null;
            for (var e = 0; e < slots.Count; e++)
            {
                var slot = slots[e];
                if (!slot.active || slot.milestones == null) continue;
                var eventIndex = e;
                for (var m = 0; m < slot.milestones.Length; m++)
                {
                    var milestoneIndex = m;
                    var def = game.Config.events[eventIndex];
                    var claimed = slot.claimed[m];
                    var ready = !claimed && slot.points >= slot.milestones[m];
                    var reward = RewardText(def.milestoneCoins[m], def.milestoneCards[m], def.milestoneShields[m], 0);
                    AddGridCard(content, "Milestone " + slot.milestones[m] + " pts", reward, reward, slot.milestones[m] > 0 ? slot.points / (float)slot.milestones[m] : 0f,
                        claimed ? "CLAIMED" : (ready ? "CLAIM" : slot.points + "/" + slot.milestones[m]), ready, () =>
                    {
                        var claim = game.Session.ClaimEventMilestone(eventIndex, milestoneIndex);
                        if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                        ShowBanner(claim.ok ? "Event milestone claimed!" : "Milestone not ready.");
                    });
                }
            }
        }

        private static string FormatSeconds(int seconds)
        {
            if (seconds < 0) seconds = 0;
            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            var secs = seconds % 60;
            return hours > 0 ? hours + "h " + minutes + "m" : minutes + "m " + secs + "s";
        }

        private void BuildPassSheet(RectTransform content)
        {
            var session = game.Session;
            var pass = session.Pass;
            var premium = pass.PremiumUnlocked ? "Premium unlocked" : "Premium locked";
            AddHeroCard(content, "pass", "TUMBLE PASS  TIER " + pass.Tier + "/" + game.Config.pass.tiers, "XP " + pass.Xp + "  \u2022  " + premium, 162f);
            AddInfoRow(content, "Earn XP to unlock tiers, then claim your rewards. Premium is a preview: no real money is charged.");
            if (!pass.PremiumUnlocked)
            {
                var row = AddRow(content, 116f);
                RowText(row, "Premium pass (preview, free)", 26, 290f);
                RowButton(row, "UNLOCK", () =>
                {
                    var result = game.Session.PurchaseSku("pass-premium");
                    ShowBanner(result.ok ? "Tumble Pass Premium unlocked!" : "Could not unlock pass.");
                }, 260f, true);
            }

            gridRow = null;
            for (var tier = 1; tier <= game.Config.pass.tiers; tier++)
            {
                var t = tier;
                var unlocked = tier <= pass.Tier;
                var freeClaimed = pass.IsFreeClaimed(tier);
                var premiumClaimed = pass.IsPremiumClaimed(tier);
                var premiumReward = pass.PremiumCoins(tier) + "c" + (tier % game.Config.pass.premiumEveryTiers == 0 ? " + card" : string.Empty);
                var premiumReady = pass.PremiumUnlocked && unlocked && !premiumClaimed;
                var freeReady = unlocked && !freeClaimed;
                // One button per card: the premium reward first when it is claimable, as the list did.
                string action;
                if (!unlocked) action = "LOCKED";
                else if (premiumReady) action = "PREMIUM";
                else if (freeReady) action = "FREE";
                else action = "CLAIMED";
                AddGridCard(content, "Tier " + tier, "Free " + pass.FreeCoins(tier) + "c" + (freeClaimed ? " (claimed)" : string.Empty) + "\nPremium " + premiumReward + (premiumClaimed ? " (claimed)" : string.Empty),
                    premiumReady ? premiumReward : pass.FreeCoins(tier) + "c", -1f, action, premiumReady || freeReady, () =>
                {
                    var claim = game.Session.ClaimPassTier(t, premiumReady);
                    if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                    ShowBanner(claim.ok ? "Tier " + claim.tier + (premiumReady ? " premium" : " free") + " reward claimed!" : "Tier not ready.");
                });
            }
        }

        private void BuildShopSheet(RectTransform content)
        {
            var session = game.Session;
            var hc = AccessibilitySettings.HighContrast;
            AddHeroCard(content, "chest", session.Shop.IsOwned("starter-pack") ? "FEATURED: ROYAL CHEST" : "FEATURED: STARTER PACK", "1,500 coins + 3 relic cards + 1 shield", 162f);
            AddInfoRow(content, "Preview shop: purchases are simulated and no real money is charged. Every pack shows exactly what is inside. Daily gem spend cap " + game.Config.shop.dailySpendCapGems + "; spent today " + session.Shop.SpendTodayGems + ". Gems: " + session.Gems + ".");
            // Store-style grid: two cards a row, each with a big reward icon, what is inside and a price button.
            RectTransform shopRow = null;
            var column = 0;
            foreach (var sku in game.Config.shop.skus)
            {
                if (sku == null) continue;
                var id = sku.id;
                if (column == 0)
                {
                    shopRow = UiFactory.CreateRect("ShopGridRow", content);
                    UiFactory.PreferredHeight(shopRow.gameObject, 338f);
                }

                var fill = VividCard(shopRow);
                var row = (RectTransform)fill.transform.parent;
                row.anchorMin = new Vector2(column == 0 ? 0f : 0.5f, 0f);
                row.anchorMax = new Vector2(column == 0 ? 0.5f : 1f, 1f);
                row.offsetMin = new Vector2(column == 0 ? 0f : 6f, 0f);
                row.offsetMax = new Vector2(column == 0 ? -6f : 0f, 0f);
                column = 1 - column;

                var contents = RewardText(sku.coins, sku.cards, sku.shields, sku.pushes);
                if (!string.IsNullOrEmpty(sku.cosmetic)) contents = "Cosmetic";
                if (sku.unlocksPass) contents = "Premium pass track";
                var owned = sku.oneTime && session.Shop.IsOwned(sku.id);
                var available = session.Shop.IsAvailable(sku, session.FirstSocialWin);
                AddRewardArt(row, contents, sku.unlocksPass ? "card" : (sku.pushes > 0 ? "shield" : "gem"), 104f, 34f);

                var title = UiFactory.Label(row, "Text", sku.name, 27, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
                UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                title.rectTransform.anchoredPosition = new Vector2(0f, -144f);
                title.rectTransform.sizeDelta = new Vector2(-20f, 36f);
                title.enableAutoSizing = true; // long names shrink to fit one line
                title.fontSizeMin = 18f;
                title.fontSizeMax = 27f;
                title.textWrappingMode = TMPro.TextWrappingModes.NoWrap;

                var inside = UiFactory.Label(row, "Contents", available || owned ? contents : (sku.requiresFirstSocialWin ? "Unlocks after your first raid" : "Locked"), 21, UiTheme.Muted, TextAnchor.MiddleCenter, true, false);
                UiFactory.Anchor(inside.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
                inside.rectTransform.anchoredPosition = new Vector2(0f, -182f);
                inside.rectTransform.sizeDelta = new Vector2(-20f, 52f);

                var badge = UiContent.ShopBadge(sku.id);
                if (!string.IsNullOrEmpty(badge))
                {
                    Color ribbonFill;
                    if (sku.id == "starter-pack") ribbonFill = hc ? UiTheme.Accent : UiTheme.Rose;
                    else if (sku.id == "coins-4000") ribbonFill = hc ? UiTheme.Accent : UiTheme.Orange;
                    else if (sku.id == "pass-premium") ribbonFill = hc ? UiTheme.Accent : UiTheme.Purple;
                    else ribbonFill = hc ? UiTheme.Accent : UiTheme.Teal;
                    Color ribbonText = hc ? Color.black : Color.white;
                    var ribbonWidth = Mathf.Min(228f, Mathf.Max(104f, 32f + badge.Length * 11f));
                    var ribbon = AddPill(row, "Ribbon", badge, ribbonFill, ribbonText, 17, ribbonWidth, 32f);
                    UiFactory.Anchor(ribbon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
                    ribbon.anchoredPosition = new Vector2(0f, 6f);
                }

                // The button is the price tag, as in a store; the preview note above says nothing is charged.
                var price = (sku.priceLabel ?? string.Empty).Replace(" (simulated)", string.Empty).ToUpperInvariant();
                var button = RowButton(row, owned ? "OWNED" : price, () =>
                {
                    var result = game.Session.PurchaseSku(id);
                    ShowBanner(result.ok ? "Simulated purchase: " + sku.name : "Purchase refused: " + result.error);
                }, 200f, true);
                var buttonRect = button.GetComponent<RectTransform>();
                UiFactory.Anchor(buttonRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                buttonRect.sizeDelta = new Vector2(-28f, 80f);
                buttonRect.anchoredPosition = new Vector2(0f, 14f);
                UiFactory.SetButtonInteractable(button, available && !owned);
            }

            AddInfoRow(content, "Rewarded ads (" + session.Ads.Label + ") - no interstitials:");
            foreach (var placement in game.Config.ads.placements)
            {
                var id = placement.id;
                var row = AddRow(content, 112f);
                var remaining = session.Ads.Remaining(placement.id);
                RowText(row, placement.name + "\nUsed " + session.Ads.Count(placement.id) + "/" + placement.dailyCap + " today", 24, 268f);
                var button = RowButton(row, session.Ads.Label, () =>
                {
                    var claim = game.Session.WatchAd(id);
                    ShowBanner(claim.ok ? "Simulated ad reward: " + placement.name : "Ad not available: " + claim.error);
                }, 250f, remaining > 0);
                UiFactory.SetButtonInteractable(button, remaining > 0);
            }
        }

        private void BuildGuildSheet(RectTransform content)
        {
            var session = game.Session;
            AddHeroCard(content, "guild", "GUILD CHEST  Lv " + session.Guild.ChestLevel, "Guild XP " + session.Guild.GuildXp + "  \u2022  Preview roster", 162f);
            AddInfoRow(content, "Your guild has " + game.Config.guild.size + " members (preview). Once a day you can request a card and gift " + game.Config.guild.requestCoins + " coins. Helping each other fills the guild chest.");
            gridRow = null;
            AddGridCard(content, "Request a card", "From your guild, once a day", "1 card", -1f, session.Guild.CanRequest ? "REQUEST" : "DONE", session.Guild.CanRequest, () =>
            {
                var action = game.Session.RequestGuildCard();
                ShowBanner(action.ok ? "Guild Preview: received " + action.cards + " card." : "Already requested today.");
            });
            AddGridCard(content, "Gift coins", game.Config.guild.requestCoins + " coins to a guild pal, once a day", game.Config.guild.requestCoins + "c", -1f, session.Guild.CanGift ? "GIFT" : "DONE", session.Guild.CanGift, () =>
            {
                var action = game.Session.GiftGuildCoins();
                ShowBanner(action.ok ? "Guild Preview: gifted " + action.coins + " coins." : "Already gifted today.");
            });
            for (var i = 0; i < 3; i++)
            {
                var phrase = session.Guild.QuickChat(i);
                var row = AddRow(content, 92f);
                RowText(row, "Quick chat: \"" + phrase + "\"", 25, 24f);
            }

            foreach (var name in session.Guild.Roster())
            {
                var row = AddRow(content, 78f);
                RowText(row, name, 24, 24f);
            }
        }

        private void BuildLeagueSheet(RectTransform content)
        {
            var session = game.Session;
            var rank = session.League.Rank;
            var tier = session.League.TierIndex();
            AddHeroCard(content, "league", "LEAGUE PREVIEW  #" + rank, session.League.Crowns + " crowns  \u2022  Tier reward " + game.Config.league.tierCoins[tier] + "c", 162f);
            AddInfoRow(content, "Compete with " + (game.Config.league.size - 1) + " rivals every week (preview). Earn crowns by upgrading landmarks, raiding and reaching event milestones. You are #" + rank + " with " + session.League.Crowns + " crowns.");
            var row = AddRow(content, 116f);
            RowText(row, "Claim this week's league reward (" + game.Config.league.tierCoins[tier] + " coins)", 26, 268f);
            var claim = RowButton(row, session.League.ClaimedThisWeek ? "CLAIMED" : "CLAIM", () =>
            {
                var result = game.Session.ClaimLeagueReward();
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(result.ok);
                ShowBanner(result.ok ? "League Preview reward: +" + result.coins + " coins" : "League reward already claimed this week.");
            }, 240f, !session.League.ClaimedThisWeek);
            UiFactory.SetButtonInteractable(claim, !session.League.ClaimedThisWeek);
            for (var i = 0; i < 10; i++)
            {
                var rowEntry = AddRow(content, 76f);
                RowText(rowEntry, "#" + (i + 1) + (rank == i + 1 ? "  YOU" : "  Rival " + (i + 1)), 24, 24f);
            }
        }

        private void BuildHowSheet(RectTransform content)
        {
            AddInfoRow(content, "No wagers, no paid random pulls, no cash-out. Lane choice biases a server-style weighted table; outcomes are committed before the animation plays. Charged Push every 5 pushes uses stronger deterministic tables (60%+ big moments). Pity counters are visible: big moment within " + game.Config.pity.bigMomentWithinPushes + " pushes, meaningful within " + game.Config.pity.meaningfulWithinPushes + ".\n\nRaid targets are labeled Sparring previews; steal is " + (game.Config.rivals.stealShareBp / 100f).ToString("0.0", CultureInfo.InvariantCulture) + "% capped at " + game.Config.rivals.stealCapCoins + " coins, never a player's wallet. Shields cap at " + game.Config.shields.cap + " and each blocks one incoming raid or wreck. Revenge adds +" + (game.Config.raid.revengeBonusBp / 100) + "% for " + game.Config.raid.revengeHours + "h.\n\nPaid catalog is deterministic (shown contents, spend cap, consent toggle). No interstitials. All social surfaces are labeled Preview/Sparring until the Phase C backend.");
        }

        private void BuildWorldSheet(RectTransform content)
        {
            var session = game.Session;
            AddHeroCard(content, "world", "WORLD " + (session.Kingdom.WorldIndex + 1) + "/" + game.Config.worlds.Length + "  " + session.Kingdom.WorldName, "Upgrade landmarks to unlock the next world", 162f);
            AddInfoRow(content, "World " + (session.Kingdom.WorldIndex + 1) + "/" + game.Config.worlds.Length + ": " + session.Kingdom.WorldName + ". Each landmark has 4 visual tiers (Ruin / Repaired / Grand / Masterpiece). Upgrade landmarks to unlock the next world.");
            for (var w = 0; w < session.Kingdom.Worlds.Count; w++)
            {
                var world = session.Kingdom.Worlds[w];
                var row = AddRow(content, 164f);
                var status = world.IsComplete ? "COMPLETE" : (w == session.Kingdom.WorldIndex ? "ACTIVE" : "LOCKED");
                RowText(row, world.name + "  [" + status + "]  -  " + world.CompletedLandmarks + "/" + world.Landmarks.Count + " landmarks\n" + UiContent.WorldLore(w), 22, 24f);
            }

            for (var i = 0; i < session.Kingdom.Landmarks.Count; i++)
            {
                var landmark = session.Kingdom.Landmarks[i];
                var index = i;
                var complete = landmark.step >= landmark.steps.Length;
                var row = AddRow(content, 112f);
                var text = landmark.name + "  step " + landmark.step + "/" + landmark.steps.Length + (landmark.damaged ? "  DAMAGED" : string.Empty) + "\nNext: " + (complete ? "Grand" : (landmark.damaged ? "Repair " + game.Config.incoming.repairCoins + "c" : landmark.steps[landmark.step] + "c"));
                RowText(row, text, 24, 268f);
                AddStepPips(row, landmark.step, landmark.steps.Length);
                var affordable = landmark.damaged || (!complete && landmark.steps[landmark.step] <= session.Coins);
                var button = RowButton(row, landmark.damaged ? "REPAIR" : (complete ? "GRAND" : "UPGRADE"), () =>
                {
                    game.RequestUpgradeLandmark(index);
                }, 240f, affordable);
                UiFactory.SetButtonInteractable(button, affordable);
            }
        }

        private void BuildSettingsSheet(RectTransform content)
        {
            AddInfoRow(content, "Accessibility and privacy settings persist locally with your save. This build makes no network requests and shows no third-party ads.");
            AddSectionRow(content, "ACCESSIBILITY");
            AddToggleRow(content, "Reduced motion", AccessibilitySettings.ReducedMotion, () => AccessibilitySettings.ReducedMotion = !AccessibilitySettings.ReducedMotion);
            AddToggleRow(content, "High contrast", AccessibilitySettings.HighContrast, () => AccessibilitySettings.HighContrast = !AccessibilitySettings.HighContrast);
            AddToggleRow(content, "Haptics", AccessibilitySettings.HapticsEnabled, () => AccessibilitySettings.HapticsEnabled = !AccessibilitySettings.HapticsEnabled);
            AddStepperRow(content, "Text size", (AccessibilitySettings.TextSizeStep + 1f) / 3f, v => AccessibilitySettings.TextSizeStep = Mathf.Clamp(Mathf.RoundToInt(v * 3f) - 1, 0, 2),
                new[] { "Small", "Normal", "Large" }[Mathf.Clamp(AccessibilitySettings.TextSizeStep, 0, 2)]); // "67%" read as a fault
            AddSectionRow(content, "AUDIO");
            AddToggleRow(content, "Audio", AccessibilitySettings.AudioEnabled, () => AccessibilitySettings.AudioEnabled = !AccessibilitySettings.AudioEnabled);
            AddStepperRow(content, "Master volume", AccessibilitySettings.MasterVolume, v => AccessibilitySettings.MasterVolume = v);
            AddStepperRow(content, "Music volume", AccessibilitySettings.MusicVolume, v => AccessibilitySettings.MusicVolume = v);
            AddStepperRow(content, "SFX volume", AccessibilitySettings.SfxVolume, v => AccessibilitySettings.SfxVolume = v);
            AddStepperRow(content, "UI volume", AccessibilitySettings.UiVolume, v => AccessibilitySettings.UiVolume = v);
            AddSectionRow(content, "TIMELINE");
            AddToggleRow(content, "Auto-fast timeline", AccessibilitySettings.AutoFast, () => AccessibilitySettings.AutoFast = !AccessibilitySettings.AutoFast);
            AddSectionRow(content, "PRIVACY");
            AddToggleRow(content, "Analytics consent", AccessibilitySettings.AnalyticsConsent, () => AccessibilitySettings.AnalyticsConsent = !AccessibilitySettings.AnalyticsConsent);
            AddInfoRow(content, "Analytics consent is stored locally only; no analytics are sent in this offline build. Simulated purchases and ads are deterministic and send nothing. Daily gem spend cap: " + game.Config.shop.dailySpendCapGems + ".");
            var howRow = AddRow(content, 116f);
            RowText(howRow, "How rewards work (odds, pity, caps, fair-play rules)", 24, 290f);
            RowButton(howRow, "OPEN HOW", () => OpenSheet("how"), 260f, false);
            // Dev tools (free gems, state overlay) ship only in development builds.
            var devTools = Debug.isDebugBuild;
            AddSectionRow(content, devTools ? "DEVELOPER" : "DATA");
            if (devTools)
            {
            var devRow = AddRow(content, 116f);
            RowText(devRow, "DEV overlay: state snapshot, perf overlay (F3), incoming wreck, daily cycle", 24, 290f);
            RowButton(devRow, "OPEN DEV", () =>
            {
                OpenSheet("dev");
            }, 260f, false);
            var gemRow = AddRow(content, 116f);
            RowText(gemRow, "Test gems for simulated shop SKUs", 24, 268f);
            RowButton(gemRow, "+100 GEMS", () =>
            {
                game.Session.AddGems(100);
                ShowBanner("DEV: +100 gems");
            }, 240f, false);
            }

            var resetRow = AddRow(content, 116f);
            RowText(resetRow, "Reset save (deletes profile and restarts fresh)", 24, 268f);
            RowButton(resetRow, "RESET SAVE", () =>
            {
                if (!resetArmed)
                {
                    resetArmed = true; // one stray tap must not wipe a profile
                    ShowBanner("Tap RESET SAVE again to delete all progress.");
                    return;
                }

                resetArmed = false;
                game.RequestReset();
                CloseSheet();
                ShowBanner("Save reset: fresh profile started.");
            }, 240f, false);
        }

        private void AddSectionRow(RectTransform content, string title)
        {
            var rect = UiFactory.CreateRect("Section", content);
            UiFactory.PreferredHeight(rect.gameObject, 62f);
            var label = UiFactory.Label(rect, "Text", UiFactory.Spaced(title), 22, AccessibilitySettings.HighContrast ? UiTheme.Muted : UiTheme.GoldHiV3, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            label.rectTransform.offsetMin = new Vector2(8f, 16f);
            label.rectTransform.offsetMax = new Vector2(-8f, -6f);
            var rule = UiFactory.Solid(rect, "Rule", UiTheme.Hairline);
            UiFactory.Anchor(rule.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            rule.rectTransform.offsetMin = new Vector2(8f, 9f);
            rule.rectTransform.offsetMax = new Vector2(-8f, 11f);
            rule.raycastTarget = false;
        }

        private void BuildDevSheet(RectTransform content)
        {
            AddInfoRow(content, game.DebugSnapshot());
            var perfRow = AddRow(content, 116f);
            RowText(perfRow, "Performance overlay (F3) - fps, worst frame ms, memory", 24, 290f);
            RowButton(perfRow, perfVisible ? "HIDE PERF" : "SHOW PERF", () =>
            {
                perfVisible = true;
                perfBack.gameObject.SetActive(true);
                RebuildSheet();
            }, 260f, false);
            var wreckRow = AddRow(content, 116f);
            RowText(wreckRow, "Incoming Sparring wreck (tests shield/repair/revenge)", 24, 290f);
            RowButton(wreckRow, "INCOMING", () =>
            {
                game.RequestIncomingWreck();
                RebuildSheet();
            }, 260f, true);
            var dayRow = AddRow(content, 116f);
            RowText(dayRow, "Daily cycle (+ daily coins, rival vaults, push refill)", 24, 290f);
            RowButton(dayRow, "DAILY CYCLE", () =>
            {
                game.RequestDailyCycle();
                RebuildSheet();
            }, 260f, false);
            var gemRow = AddRow(content, 116f);
            RowText(gemRow, "Add 100 test gems for simulated shop SKUs", 24, 290f);
            RowButton(gemRow, "+100 GEMS", () =>
            {
                game.Session.AddGems(100);
                ShowBanner("DEV: +100 gems");
            }, 260f, false);
            var resetRow = AddRow(content, 116f);
            RowText(resetRow, "Reset save (deletes profile and restarts fresh)", 24, 290f);
            RowButton(resetRow, "RESET SAVE", () =>
            {
                game.RequestReset();
                CloseSheet();
                ShowBanner("Save reset: fresh profile started.");
            }, 260f, false);
        }

        private void BuildAwardsSheet(RectTransform content)
        {
            var session = game.Session;
            var views = session.AchievementViews();
            AddInfoRow(content, "Awards celebrate your journey. Reach a milestone, then claim its reward.");
            var ready = 0;
            foreach (var view in views) if (view.ready) ready++;
            AddInfoRow(content, "Claimed " + session.Achievements.ClaimedCount + "/" + views.Count + "  -  " + ready + " ready to claim.");
            gridRow = null;
            foreach (var view in views)
            {
                var id = view.id;
                var reward = RewardText(view.coins, view.cards, view.shields, view.pushes);
                AddGridCard(content, view.name, view.description + "\n" + reward, reward, view.target > 0 ? view.progress / (float)view.target : 0f,
                    view.claimed ? "CLAIMED" : (view.ready ? "CLAIM" : view.progress + "/" + view.target), view.ready, () =>
                {
                    var claim = game.Session.ClaimAchievement(id);
                    if (claim.ok)
                    {
                        if (game.AudioDirector != null) game.AudioDirector.PlayQuestComplete();
                        if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(true);
                        ShowBanner("Award claimed: " + claim.name + "!");
                    }
                    else
                    {
                        ShowBanner("Award not ready.");
                    }
                });
            }
        }

        private void AddToggleRow(RectTransform content, string label, bool current, Action toggle)
        {
            var row = AddRow(content, 112f);
            RowText(row, label, 26, 330f);
            var state = UiFactory.Label(row, "State", current ? "ON" : "OFF", 22, current ? new Color(0.55f, 1f, 0.6f) : UiTheme.Muted, TextAnchor.MiddleRight, true, false);
            UiFactory.Anchor(state.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            state.rectTransform.sizeDelta = new Vector2(120f, 60f);
            state.rectTransform.anchoredPosition = new Vector2(-160f, 0f);
            var control = UiFactory.Switch(row, "Toggle", current, () =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                toggle();
                game.SaveNow();
                RebuildSheet();
            });
            UiFactory.Anchor(control.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            control.GetComponent<RectTransform>().anchoredPosition = new Vector2(-16f, 0f);
        }

        private void AddStepperRow(RectTransform content, string label, float current, Action<float> set, string valueText = null)
        {
            var hc = AccessibilitySettings.HighContrast;
            var row = AddRow(content, 112f);
            var valueLabel = UiFactory.Label(row, "StepperValue", label + "  " + (valueText ?? Mathf.RoundToInt(current * 100f) + "%"), 25, UiTheme.Text, TextAnchor.MiddleLeft, true, false);
            UiFactory.Anchor(valueLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            valueLabel.rectTransform.offsetMin = new Vector2(22f, 6f);
            valueLabel.rectTransform.offsetMax = new Vector2(-250f, -6f);
            valueLabel.verticalOverflow = VerticalWrapMode.Truncate;
            var minus = UiFactory.CircleButton(row, "Minus", hc ? UiTheme.PanelAlt : UiTheme.CreamV3, hc ? UiTheme.PanelFrame : UiTheme.Gold, () =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                set(Mathf.Clamp01(current - 0.2f));
                game.SaveNow();
                RebuildSheet();
            });
            UiFactory.Anchor(minus.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            minus.GetComponent<RectTransform>().sizeDelta = new Vector2(84f, 84f);
            minus.GetComponent<RectTransform>().anchoredPosition = new Vector2(-112f, 0f);
            var minusLabel = UiFactory.Label(minus.transform, "Glyph", "-", 44, (AccessibilitySettings.HighContrast ? UiTheme.Text : UiTheme.InkV3), TextAnchor.MiddleCenter, true, false);
            UiFactory.Stretch(minusLabel.rectTransform);
            var plus = UiFactory.CircleButton(row, "Plus", hc ? UiTheme.PanelAlt : UiTheme.CreamV3, hc ? UiTheme.PanelFrame : UiTheme.Gold, () =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                set(Mathf.Clamp01(current + 0.2f));
                game.SaveNow();
                RebuildSheet();
            });
            UiFactory.Anchor(plus.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            plus.GetComponent<RectTransform>().sizeDelta = new Vector2(84f, 84f);
            plus.GetComponent<RectTransform>().anchoredPosition = new Vector2(-16f, 0f);
            var plusLabel = UiFactory.Label(plus.transform, "Glyph", "+", 42, (AccessibilitySettings.HighContrast ? UiTheme.Text : UiTheme.InkV3), TextAnchor.MiddleCenter, true, false);
            UiFactory.Stretch(plusLabel.rectTransform);
        }

        private void AddInfoRow(RectTransform content, string text)
        {
            // On the vivid sheet body the note is dark glass with white text, not a cream paper strip.
            var glass = UiTheme.OnDark && !AccessibilitySettings.HighContrast;
            var fill = glass ? UiFactory.Card(content, "Info", 20, new Color(0.09f, 0.05f, 0.34f, 0.92f), UiTheme.AzureHi) : UiFactory.FramedPanel(content, "Info", UiTheme.InfoFill, UiTheme.InfoBorder, 20, 2);
            var row = (RectTransform)fill.transform.parent;
            var label = UiFactory.Label(row, "Text", text, 24, AccessibilitySettings.HighContrast || glass ? UiTheme.Text : UiTheme.InkSoft, TextAnchor.UpperLeft, true);
            UiFactory.Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(22f, 12f);
            label.rectTransform.offsetMax = new Vector2(-22f, -12f);
            var fitter = row.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var textFitter = label.gameObject.AddComponent<ContentSizeFitter>();
            textFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var element = row.gameObject.AddComponent<LayoutElement>();
            var preferred = Mathf.Max(90f, 34f * Mathf.Ceil(text.Length / 58f) + 40f);
            element.minHeight = preferred;
            element.preferredHeight = preferred;
        }

    }
}
