using System;
using System.Collections.Generic;
using System.Globalization;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Boot;
using DominoRush.Core.State;
using DominoRush.Features.Raid;
using DominoRush.Features.Tumble;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    // The home screen: HUD, landmark tags, prompts and dialogs. Sheets live in GameUiController.Sheets.cs.
    public sealed partial class GameUiController : MonoBehaviour
    {
        // Rail indices, kept from the first HUD because badges and OnRail share them.
        private const int RailRaid = 0, RailAlbum = 1, RailQuests = 2, RailEvents = 3, RailPass = 4, RailShop = 5, RailGuild = 6,
            RailLeague = 7, RailBuild = 8, RailSettings = 9, RailAwards = 10, RailWorld = 11, RailHub = 12, RailCount = 13;

        private sealed class LandmarkTag
        {
            public Button Button;
            public RectTransform Rect;
            public Text Name;
            public Text Cost;
            public Image Icon;
            public string IconKind;
        }

        private GreyboxGame game;
        private UiFactory ui;

        private Text coinsValue;
        private Text pushesValue;
        private Text pushTimer;
        private Text shieldsValue;
        private Text gemsValue;
        private Text levelText;
        private Text goalText;
        private Text goalHint;
        private Text albumCaption;
        private Text chargeLabel;
        private Image[] chargePips;
        private Text hintText;
        private RectTransform coinsChip;
        private RectTransform gemsChip;
        private RectTransform shieldChip;
        private RectTransform pushChip;
        private Image xpFill;
        private Image goalFill;
        private UiCountUp coinsCountUp;
        private readonly Dictionary<RectTransform, int> chipValues = new Dictionary<RectTransform, int>();

        private RectTransform toastRoot;
        private Text bannerText;
        private CanvasGroup toastGroup;
        private float bannerUntil;
        private string lastBanner = string.Empty;

        private Button pushButton;
        private Image pushGlow;
        private Button skipButton;
        private RectTransform comboRoot;
        private Text comboTimes;
        private RectTransform comboMarker;
        private readonly Image[] comboDiscs = new Image[ElementCombo.Beats];
        private readonly Text[] comboHidden = new Text[ElementCombo.Beats];
        private readonly Image[] comboSigns = new Image[ElementCombo.Beats];
        private RectTransform energyTile;
        private readonly Image[] energyFills = new Image[4];
        private readonly Image[] energySigns = new Image[4];
        private readonly Button[] laneButtons = new Button[3];
        private readonly Text[] laneTitles = new Text[3];
        private readonly Text[] laneSubs = new Text[3];
        private readonly Image[] lanePlates = new Image[3];
        private readonly Text[] railBadges = new Text[RailCount];
        private readonly RectTransform[] railBadgeRoots = new RectTransform[RailCount];
        private readonly GameObject[] railTiles = new GameObject[RailCount];
        private readonly List<LandmarkTag> landmarkTags = new List<LandmarkTag>();

        private RectTransform sheetLayer;
        private RectTransform modalLayer;
        private RectTransform toastLayer;
        private Transform worldLayer;
        private Transform hudLayer;
        private string pendingPromptKind;
        private string dismissedTokenId; // "Later" hides this raid or wreck only, not the next one
        private bool inviteDismissed;
        private bool invitePreview; // screenshot tool only
        private RectTransform ftueRoot;
        private RectTransform inviteRoot;
        private RectTransform targetRoot;
        private RectTransform dialogRoot;
        private string lastFtueKey;
        private bool lastHighContrast;
        private int lastTextStep = -1;
        private float nextSlowRefresh;
        private Text perfText;
        private RectTransform perfBack;
        private bool perfVisible;
        private int perfFrames;
        private float perfAccum;
        private float perfWorst;
        private float perfTimer;
        private HudFx hudFx;
        private float lastChipPulse = -10f;
        private float nextTipTime;
        private float nextTextRefresh;
        private static readonly string[] LaneGifts = { "Coins", "Cards", "Shields" };
        private static readonly string[] HudLanes = { LaneIds.Fortune, LaneIds.Relics, LaneIds.Guard };
        private int tipIndex;
        private int lastLevelSeen = 1;
        private int lastChargeSeen = -1;

        public string OpenSheetName => openSheet;
        public bool IsVisible => ui != null && ui.Canvas != null && ui.Canvas.gameObject.activeSelf;
        public int ButtonCount => GetComponentsInChildren<Button>(false).Length;

        public void SetCanvasVisible(bool visible)
        {
            if (ui != null && ui.Canvas != null) ui.Canvas.gameObject.SetActive(visible);
            enabled = visible;
        }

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

        public void OpenSheetByName(string name)
        {
            // These are dialogs, not sheets: the screenshot tool opens them by name too.
            if (name == "away") { BuildAwayDialog(new List<IncomingWreckResult> { new IncomingWreckResult { ok = true, blocked = true, attackerId = "sparring-2", coins = game.Config.incoming.blockRewardCoins }, new IncomingWreckResult { ok = true, attackerId = "sparring-1", landmarkIndex = 0 } }); return; }
            if (name == "invite") { invitePreview = true; BuildInviteDialog(); return; }
            if (name == "stoke") { BuildStokePanel(null); stokePreview = true; return; } // preview: marker frozen
            if (name == "confirm-reset") { ConfirmReset(); return; }
            if (name == "raid-prompt") { ReopenPrompt(); return; }
            if (name == "error") { BuildErrorScreen("tumble-config.v5.json could not be read."); return; }
            OpenSheet(name);
        }

        // Screenshot tool only: back to a clean home screen between shots.
        public void ClearOverlays()
        {
            invitePreview = false;
            stokePreview = false;
            stokeMarker = null;
            inviteDismissed = true;
            Drop(ref dialogRoot);
            Drop(ref inviteRoot);
            Drop(ref targetRoot);
            CloseSheet();
        }

        private static void Drop(ref RectTransform root)
        {
            if (root != null) Destroy(root.gameObject);
            root = null;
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
            if (game.Session == null)
            {
                BuildErrorScreen(game.ErrorMessage);
                return;
            }

            lastLevelSeen = game.Session.Level; // a loaded level is not a level-up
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

        // Splash: a domino tile with Rocco on one half and three pips on the other.
        private void PlayBootIntro()
        {
            if (AccessibilitySettings.ReducedMotion || modalLayer == null) return;
            var root = UiFactory.CreateRect("BootIntro", modalLayer);
            UiFactory.Stretch(root);
            var bg = UiFactory.Solid(root, "Bg", UiTheme.Panel);
            UiFactory.Stretch(bg.rectTransform);
            bg.rectTransform.offsetMin = new Vector2(-400f, -400f);
            bg.rectTransform.offsetMax = new Vector2(400f, 400f);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var face = UiFactory.Surface(root, "Tile", 56, UiTheme.White, 0f, 18f);
            var tile = (RectTransform)face.transform.parent;
            UiFactory.Pin(tile, 0.5f, 0.5f, 0f, 170f, 270f, 500f);
            var rocco = UiFactory.RichIcon(face.transform, "Rocco", "rocco", 210f);
            rocco.rectTransform.anchoredPosition = new Vector2(0f, 118f);
            var line = UiFactory.Panel(face.transform, "Line", UiTheme.OnInkMuted, 4);
            UiFactory.Pin(line.rectTransform, 0.5f, 0.5f, 0f, 0f, 200f, 8f);
            for (var i = 0; i < 3; i++)
            {
                var pip = UiFactory.AddOverlay(face.transform, "Pip" + i, ProceduralTextures.Circle(), i == 1 ? UiTheme.Coral : UiTheme.Ink);
                UiFactory.Pin(pip.rectTransform, 0.5f, 0.5f, (i - 1) * 66f, -118f - (i - 1) * 66f, 46f, 46f);
                UiMotion.Pop(pip.transform, 0f, 0.26f, 2f, 0.16f + i * 0.08f);
            }

            var title = UiFactory.Label(root, "Title", "Domino Rush", 96, Color.white, TextAnchor.MiddleCenter, true);
            UiFactory.Pin(title.rectTransform, 0.5f, 0.5f, 0f, -190f, 900f, 130f);
            UiFactory.Fit(title);
            var sub = UiFactory.Label(root, "Sub", "Tumble Kingdoms", 40, UiTheme.MutedOnDark, TextAnchor.MiddleCenter);
            UiFactory.Pin(sub.rectTransform, 0.5f, 0.5f, 0f, -280f, 900f, 70f);
            UiMotion.Pop(tile, 0.8f, 0.34f, 1.6f);
            UiMotion.Fade(group, 1f, 0f, 0.3f, 0.9f, () =>
            {
                if (root != null) Destroy(root.gameObject);
            });
        }

        private void BuildErrorScreen(string detail)
        {
            Drop(ref dialogRoot);
            var column = UiFactory.Dialog(modalLayer, "ErrorScreen", "rocco", "The game could not start",
                "Your progress is safe. Try again, and reinstall the game if this keeps happening.\n\n" + detail, out dialogRoot);
            PanelButton(column, UiFactory.ButtonPrimary(column, "Retry", "Try again", GreyboxGame.Reload));
        }

        private void RebuildHudForTheme()
        {
            for (var i = hudLayer.childCount - 1; i >= 0; i--) Destroy(hudLayer.GetChild(i).gameObject);
            for (var i = worldLayer.childCount - 1; i >= 0; i--) Destroy(worldLayer.GetChild(i).gameObject);
            landmarkTags.Clear();
            Drop(ref toastRoot);
            lastBanner = string.Empty;
            bannerUntil = 0f;
            BuildHud();
            if (hudFx != null) hudFx.SetCoinTarget(coinsChip);
            if (perfBack != null) perfBack.gameObject.SetActive(perfVisible);
        }

        public void NotifyReset()
        {
            CloseSheet();
            chipValues.Clear();
            lastLevelSeen = 1;
            lastChargeSeen = -1;
            nextTextRefresh = 0f;
            tipIndex = 0;
            nextTipTime = 0f;
            lastBanner = string.Empty;
            bannerUntil = 0f;
            inviteDismissed = false;
            dismissedTokenId = null;
            pendingPromptKind = null;
        }

        public void NotifyResetView()
        {
            nextTextRefresh = 0f;
        }

        private void Click()
        {
            if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
        }

        private static void PanelButton(Transform column, Button button, float height = 124f)
        {
            UiFactory.PreferredHeight(button.gameObject, UiFactory.Tall(height));
        }

        // ---------- HUD ----------

        private void BuildHud()
        {
            var hud = hudLayer;
            var hc = AccessibilitySettings.HighContrast;
            chipValues.Clear();
            for (var i = 0; i < RailCount; i++) { railBadges[i] = null; railBadgeRoots[i] = null; }

            // ----- Top bar: level, wallet, menu -----
            var top = UiFactory.MakeRow(hud, "TopBar", 92f, 12f);
            UiFactory.Anchor(top, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            top.offsetMin = new Vector2(20f, -112f);
            top.offsetMax = new Vector2(-20f, -20f);
            top.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;

            var level = UiFactory.Button(top, "Level", "1", UiTheme.ButtonDark, Color.white, () => OnRail(RailWorld), 38);
            Width(level.gameObject, 96f);
            levelText = level.GetComponentInChildren<Text>();
            levelText.rectTransform.offsetMin = new Vector2(6f, 20f);
            levelText.rectTransform.offsetMax = new Vector2(-6f, 0f);
            xpFill = UiFactory.ProgressBar(level.targetGraphic.transform, "Xp", 0f, UiTheme.Gold, 10f);
            var xpTrack = (RectTransform)xpFill.transform.parent;
            if (!hc) xpTrack.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.22f);
            UiFactory.Anchor(xpTrack, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            xpTrack.offsetMin = new Vector2(16f, 14f);
            xpTrack.offsetMax = new Vector2(-16f, 24f);

            coinsValue = TopChip(top, "Coins", "coin", 210f, 1f, out coinsChip);
            coinsCountUp = coinsValue.gameObject.AddComponent<UiCountUp>();
            coinsCountUp.Bind(coinsValue, UiText.FormatNumber, game.Session.Coins);
            gemsValue = TopChip(top, "Gems", "gem", 156f, 0f, out gemsChip);
            shieldsValue = TopChip(top, "Shields", "shield", 142f, 0f, out shieldChip);

            var hub = UiFactory.IconButton(top, "Menu", "more", UiTheme.ButtonDark, Color.white, () => OnRail(RailHub));
            Width(hub.gameObject, 92f);
            AddRailBadge(hub, RailHub);
            var settings = UiFactory.IconButton(top, "Settings", "gear", UiTheme.ButtonDark, Color.white, () => OnRail(RailSettings));
            Width(settings.gameObject, 92f);

            // ----- Next goal -----
            var goalFace = UiFactory.Surface(hud, "Goal", 34, UiTheme.Card, 0.16f, 6f);
            goalFace.raycastTarget = true;
            var goal = (RectTransform)goalFace.transform.parent;
            UiFactory.Anchor(goal, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            goal.offsetMin = new Vector2(20f, -244f);
            goal.offsetMax = new Vector2(-20f, -128f);
            UiFactory.MakeButton(goal.gameObject, goalFace, goalFace.rectTransform, 6f, () => OnRail(RailWorld));
            UiFactory.Pin(UiFactory.IconPlate(goalFace.transform, "build", UiTheme.Mint, 82f), 0f, 0.5f, 16f, 0f, 82f, 82f);
            goalText = UiFactory.Label(goalFace.transform, "Goal", string.Empty, 31, UiTheme.Text, TextAnchor.MiddleLeft, true);
            UiFactory.Anchor(goalText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            goalText.rectTransform.offsetMin = new Vector2(116f, 38f);
            goalText.rectTransform.offsetMax = new Vector2(-250f, -6f);
            UiFactory.Fit(goalText);
            goalHint = UiFactory.Label(goalFace.transform, "BigWin", string.Empty, UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleRight);
            UiFactory.Anchor(goalHint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f));
            goalHint.rectTransform.offsetMin = new Vector2(-244f, 38f);
            goalHint.rectTransform.offsetMax = new Vector2(-26f, -6f);
            UiFactory.Fit(goalHint);
            goalFill = UiFactory.ProgressBar(goalFace.transform, "Progress", 0f, UiTheme.Mint, 14f);
            var goalTrack = (RectTransform)goalFill.transform.parent;
            UiFactory.Anchor(goalTrack, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            goalTrack.offsetMin = new Vector2(116f, 20f);
            goalTrack.offsetMax = new Vector2(-26f, 34f);

            // ----- Side tiles -----
            AddRailTile(hud, RailAlbum, "album", "Album", true, 0);
            AddRailTile(hud, RailQuests, "quests", "Quests", true, 1);
            AddRailTile(hud, RailShop, "shop", "Shop", true, 2);
            AddRailTile(hud, RailBuild, "build", "Puzzles", false, 0);
            BuildEnergyTile(hud);

            // ----- Dock -----
            var dockFace = UiFactory.Surface(hud, "Dock", 56, UiTheme.Panel, 0.30f);
            dockFace.raycastTarget = true;
            var dock = (RectTransform)dockFace.transform.parent;
            UiFactory.Anchor(dock, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            dock.offsetMin = new Vector2(0f, -400f);
            dock.offsetMax = new Vector2(0f, 424f);
            dockRect = dock;

            pushGlow = UiFactory.Halo(hud, "PushGlow", new Color(UiTheme.Sun.r, UiTheme.Sun.g, UiTheme.Sun.b, 0.4f));
            UiFactory.Anchor(pushGlow.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            pushGlow.rectTransform.offsetMin = new Vector2(-40f, -60f);
            pushGlow.rectTransform.offsetMax = new Vector2(40f, 270f);
            pushGlow.gameObject.SetActive(false);

            var lanes = UiFactory.MakeRow(hud, "Lanes", 122f, 16f);
            lanesRow = lanes;
            UiFactory.Anchor(lanes, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            lanes.offsetMin = new Vector2(28f, 276f);
            lanes.offsetMax = new Vector2(-28f, 398f);
            BuildLane(lanes, 0, "Fortune", LaneGifts[0], "coin", UiTheme.Gold);
            BuildLane(lanes, 1, "Relics", LaneGifts[1], "card", UiTheme.Violet);
            BuildLane(lanes, 2, "Guard", LaneGifts[2], "shield", UiTheme.Blue);

            pushChip = UiFactory.CreateRect("Pushes", hud);
            UiFactory.Anchor(pushChip, new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f));
            pushChip.offsetMin = new Vector2(34f, 200f);
            pushChip.offsetMax = new Vector2(0f, 264f);
            var pushIcon = UiFactory.RichIcon(pushChip, "Icon", "push", 58f);
            UiFactory.Pin(pushIcon.rectTransform, 0f, 0.5f, 0f, 0f, 58f, 58f);
            pushesValue = UiFactory.Label(pushChip, "Value", string.Empty, 36, UiTheme.Text, TextAnchor.MiddleLeft, true);
            UiFactory.Pin(pushesValue.rectTransform, 0f, 0.5f, 68f, 0f, 96f, 60f);
            UiFactory.Fit(pushesValue);
            pushTimer = UiFactory.Label(pushChip, "Timer", string.Empty, UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleLeft);
            UiFactory.Anchor(pushTimer.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            pushTimer.rectTransform.offsetMin = new Vector2(172f, 0f);
            pushTimer.rectTransform.offsetMax = Vector2.zero;
            UiFactory.Fit(pushTimer);

            chargePips = UiFactory.Pips(hud, 0, Mathf.Max(1, game.Session.ChargeMax), 30f, UiTheme.ButtonGo, UiTheme.ButtonQuiet);
            var pipRow = (RectTransform)chargePips[0].transform.parent;
            UiFactory.Pin(pipRow, 1f, 0f, -36f, 217f, pipRow.sizeDelta.x, 30f);
            chargeLabel = UiFactory.Label(hud, "ChargeLabel", string.Empty, UiTheme.Caption, UiTheme.Muted, TextAnchor.MiddleRight, true);
            UiFactory.Pin(chargeLabel.rectTransform, 1f, 0f, -52f - pipRow.sizeDelta.x, 200f, 210f, 64f);
            UiFactory.Fit(chargeLabel);

            pushButton = UiFactory.ButtonGo(hud, "PushButton", "PUSH", PushOrPuzzle, 76);
            var pushRect = (RectTransform)pushButton.transform;
            UiFactory.Anchor(pushRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            pushRect.offsetMin = new Vector2(28f, 32f);
            pushRect.offsetMax = new Vector2(-28f, 188f);

            BuildComboTrack(hud, pushRect);

            skipButton = UiFactory.ButtonDark(hud, "SkipButton", "Skip", () => game.RequestSkip(), 30);
            UiFactory.Pin((RectTransform)skipButton.transform, 1f, 0f, -28f, 194f, 220f, 74f);
            skipButton.gameObject.SetActive(false);

            // ----- Rocco -----
            var hintFace = UiFactory.Surface(hud, "Hint", 34, UiTheme.Card, 0.16f);
            var hint = (RectTransform)hintFace.transform.parent;
            UiFactory.Anchor(hint, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            hint.offsetMin = new Vector2(72f, 446f);
            hint.offsetMax = new Vector2(-20f, 536f);
            hintRect = hint;
            hintFace.raycastTarget = true;
            UiFactory.MakeButton(hint.gameObject, hintFace, null, 0f, ReopenPrompt);
            var rocco = UiFactory.RichIcon(hint, "Rocco", "rocco", 118f);
            UiFactory.Pin(rocco.rectTransform, 0f, 0.5f, -58f, 8f, 118f, 118f);
            hintText = UiFactory.Label(hintFace.transform, "Text", string.Empty, UiTheme.Caption, UiTheme.Text, TextAnchor.MiddleLeft);
            UiFactory.Stretch(hintText.rectTransform);
            hintText.rectTransform.offsetMin = new Vector2(72f, 8f);
            hintText.rectTransform.offsetMax = new Vector2(-24f, -8f);
            UiFactory.FitBox(hintText);

            // ----- Message bar: above sheets too, so claiming a reward always answers -----
            toastRoot = UiFactory.CreateRect("Toast", toastLayer);
            UiFactory.Anchor(toastRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            toastRoot.offsetMin = new Vector2(36f, -132f);
            toastRoot.offsetMax = new Vector2(-36f, -20f);
            var toastFace = UiFactory.Surface(toastRoot, "Panel", 36, UiTheme.ButtonDark, 0.34f);
            UiFactory.Stretch((RectTransform)toastFace.transform.parent);
            toastGroup = toastRoot.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            var toastIcon = UiFactory.RichIcon(toastFace.transform, "Icon", "star", 66f);
            UiFactory.Pin(toastIcon.rectTransform, 0f, 0.5f, 22f, 0f, 66f, 66f);
            bannerText = UiFactory.Label(toastFace.transform, "Text", string.Empty, UiTheme.Body, Color.white, TextAnchor.MiddleLeft, true);
            UiFactory.Stretch(bannerText.rectTransform);
            bannerText.rectTransform.offsetMin = new Vector2(104f, 10f);
            bannerText.rectTransform.offsetMax = new Vector2(-28f, -10f);
            UiFactory.FitBox(bannerText);
            toastRoot.gameObject.SetActive(false);

            // Developer readout (F3, development builds only).
            var perfFace = UiFactory.Surface(hud, "Perf", 18, new Color(0.07f, 0.06f, 0.18f, 0.9f), 0f);
            perfBack = (RectTransform)perfFace.transform.parent;
            UiFactory.Pin(perfBack, 0f, 1f, 20f, -400f, 620f, 170f);
            perfText = UiFactory.Label(perfFace.transform, "Text", string.Empty, 21, Color.white, TextAnchor.UpperLeft);
            UiFactory.Stretch(perfText.rectTransform);
            perfText.rectTransform.offsetMin = new Vector2(16f, 10f);
            perfText.rectTransform.offsetMax = new Vector2(-16f, -10f);
            perfBack.gameObject.SetActive(false);
        }

        private static void Width(GameObject go, float width, float flexible = 0f)
        {
            var element = go.GetComponent<LayoutElement>();
            if (element == null) element = go.AddComponent<LayoutElement>();
            element.minWidth = width;
            element.preferredWidth = width;
            element.flexibleWidth = flexible;
        }

        private static Text TopChip(Transform parent, string name, string icon, float width, float flexible, out RectTransform root)
        {
            var face = UiFactory.Surface(parent, name, 32, UiTheme.Card, 0.16f, 6f);
            root = (RectTransform)face.transform.parent;
            Width(root.gameObject, width, flexible);
            var art = UiFactory.RichIcon(face.transform, "Icon", icon, 62f);
            UiFactory.Pin(art.rectTransform, 0f, 0.5f, 10f, 0f, 62f, 62f);
            var label = UiFactory.Label(face.transform, "Value", string.Empty, 34, UiTheme.Text, TextAnchor.MiddleLeft, true);
            UiFactory.Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(78f, 0f);
            label.rectTransform.offsetMax = new Vector2(-12f, 0f);
            UiFactory.Fit(label);
            return label;
        }

        private void AddRailBadge(Button button, int index)
        {
            Text label;
            railBadgeRoots[index] = UiFactory.CountBadge(button.transform, out label);
            railBadges[index] = label;
            railBadgeRoots[index].gameObject.SetActive(false);
        }

        private void AddRailTile(Transform hud, int index, string icon, string caption, bool right, int slot)
        {
            var face = UiFactory.Surface(hud, "Rail" + caption, 34, UiTheme.Card, 0.18f, 8f);
            var root = (RectTransform)face.transform.parent;
            UiFactory.Pin(root, right ? 1f : 0f, 1f, right ? -20f : 20f, -266f - slot * 144f, 122f, 130f);
            var button = UiFactory.MakeButton(root.gameObject, face, face.rectTransform, 8f, () => OnRail(index));
            var art = UiFactory.RichIcon(face.transform, "Icon", icon, 80f);
            art.rectTransform.anchoredPosition = new Vector2(0f, 16f);
            var label = UiFactory.Label(face.transform, "Caption", caption, 24, UiTheme.Text, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            label.rectTransform.offsetMin = new Vector2(6f, 3f);
            label.rectTransform.offsetMax = new Vector2(-6f, 37f);
            UiFactory.Fit(label);
            if (index == RailAlbum) albumCaption = label;
            railTiles[index] = root.gameObject;
            AddRailBadge(button, index);
        }

        private void BuildLane(Transform parent, int index, string title, string sub, string icon, Color accent)
        {
            var face = UiFactory.Surface(parent, "Lane" + index, 34, UiTheme.Card, 0.10f, 8f);
            var plate = UiFactory.IconPlate(face.transform, icon, accent, 78f);
            UiFactory.Pin(plate, 0f, 0.5f, 14f, 0f, 78f, 78f);
            lanePlates[index] = plate.GetComponent<Image>();
            laneTitles[index] = UiFactory.Label(face.transform, "Title", title, 31, UiTheme.Text, TextAnchor.LowerLeft, true);
            UiFactory.Anchor(laneTitles[index].rectTransform, new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            laneTitles[index].rectTransform.offsetMin = new Vector2(104f, 0f);
            laneTitles[index].rectTransform.offsetMax = new Vector2(-10f, -10f);
            UiFactory.Fit(laneTitles[index]);
            laneSubs[index] = UiFactory.Label(face.transform, "Sub", sub, UiTheme.Tiny, UiTheme.Muted, TextAnchor.UpperLeft);
            UiFactory.Anchor(laneSubs[index].rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.48f), new Vector2(0f, 0.5f));
            laneSubs[index].rectTransform.offsetMin = new Vector2(104f, 6f);
            laneSubs[index].rectTransform.offsetMax = new Vector2(-10f, 0f);
            UiFactory.Fit(laneSubs[index]);
            laneButtons[index] = UiFactory.MakeButton(face.transform.parent.gameObject, face, face.rectTransform, 8f, () =>
            {
                Click();
                SelectLane(HudLanes[index]);
            });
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

        private void BuildLandmarkTags()
        {
            for (var i = 0; i < game.World.landmarks.Count; i++)
            {
                var index = i;
                var tag = new LandmarkTag();
                tag.Button = UiFactory.Button(worldLayer, "Landmark" + i, string.Empty, UiTheme.Card, UiTheme.Text, () => game.RequestUpgradeLandmark(index), 27);
                tag.Rect = (RectTransform)tag.Button.transform;
                tag.Rect.sizeDelta = new Vector2(204f, 104f); // with the touch margin this is 48 dp tall on a phone
                tag.Name = tag.Button.GetComponentInChildren<Text>();
                tag.Name.rectTransform.offsetMin = new Vector2(12f, 48f);
                tag.Name.rectTransform.offsetMax = new Vector2(-12f, -4f);
                var face = tag.Button.targetGraphic.transform;
                tag.Icon = UiFactory.RichIcon(face, "Icon", "coin", 36f);
                UiFactory.Pin(tag.Icon.rectTransform, 0.5f, 0f, -34f, 10f, 36f, 36f);
                tag.IconKind = "coin";
                tag.Cost = UiFactory.Label(face, "Cost", string.Empty, 27, UiTheme.Text, TextAnchor.MiddleLeft, true);
                UiFactory.Anchor(tag.Cost.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f));
                tag.Cost.rectTransform.offsetMin = new Vector2(-8f, 9f);
                tag.Cost.rectTransform.offsetMax = new Vector2(-6f, 47f);
                UiFactory.Fit(tag.Cost);
                landmarkTags.Add(tag);
            }
        }

        // Without pushes the big button never goes dead: it leads to the puzzles, which need none.
        private void PushOrPuzzle()
        {
            if (game.Busy || game.Session.Pushes > 0) game.RequestPush();
            else
            {
                CloseSheet();
                Click();
                if (game.BuildMode != null) game.BuildMode.OpenNext();
            }
        }

        private void SelectLane(string lane)
        {
            game.SelectLane(lane);
            nextTextRefresh = 0f;
            UpdateHud();
        }

        private void OnRail(int index)
        {
            Click();
            switch (index)
            {
                case RailShop:
                    if (!game.Session.FirstSocialWin) ShowBanner("The shop opens after your first raid or wreck.");
                    else OpenSheet("shop");
                    break;
                case RailBuild:
                    if (game.Busy) { ShowBanner("Let the dominoes finish first."); break; }
                    CloseSheet();
                    if (game.BuildMode != null) game.BuildMode.Open();
                    break;
                case RailRaid: OpenSheet("raid"); break;
                case RailAlbum: OpenSheet("album"); break;
                case RailQuests: OpenSheet("quests"); break;
                case RailEvents: OpenSheet("events"); break;
                case RailPass: OpenSheet("pass"); break;
                case RailGuild: OpenSheet("guild"); break;
                case RailLeague: OpenSheet("league"); break;
                case RailSettings: OpenSheet("settings"); break;
                case RailAwards: OpenSheet("awards"); break;
                case RailWorld: OpenSheet("world"); break;
                case RailHub: OpenSheet("hub"); break;
            }
        }

        private void ShowBanner(string text)
        {
            lastBanner = string.Empty; // the same message twice still has to answer the second tap
            game.SetBanner(text);
            nextTextRefresh = 0f;
        }

        // ---------- Update ----------

        private void Update()
        {
            if (game == null || game.Session == null) return;
            if (Time.unscaledTime >= nextSlowRefresh)
            {
                nextSlowRefresh = Time.unscaledTime + 0.2f;
                var tour = game.Session.Kingdom.Tour;
                game.Session.Tick();
                if (game.Session.Kingdom.Tour > tour) game.ShowNewTour();
            }

            HandleKeyboard();
            UpdatePerformanceOverlay();
            UpdateHud();
            UpdateLandmarkTags();
            UpdateOverlays();
        }

        private void HandleKeyboard()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (dialogRoot != null) Drop(ref dialogRoot);
                else if (openSheet != null) CloseSheet();
                else if (game.PromptKind != null) DismissPrompt();
                else SendAppToBackground();
            }

            if (openSheet != null || dialogRoot != null) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectLane(LaneIds.Fortune);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectLane(LaneIds.Relics);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectLane(LaneIds.Guard);
            if (Input.GetKeyDown(KeyCode.Space) && !game.Busy) game.RequestPush();
        }

        // Writes a wallet value and pops its chip when it went up.
        private void SetChip(RectTransform chip, Text label, int value, string text)
        {
            int last;
            var known = chipValues.TryGetValue(chip, out last);
            if (known && value > last) UiMotion.Pulse(chip, 1.08f, 0.28f);
            chipValues[chip] = value;
            if (chip == coinsChip) coinsCountUp.Set(value, !known);
            else UiFactory.SetText(label, text);
        }

        private void UpdateHud()
        {
            var session = game.Session;
            if (session == null) return;
            if (lastHighContrast != AccessibilitySettings.HighContrast || lastTextStep != AccessibilitySettings.TextSizeStep)
            {
                lastHighContrast = AccessibilitySettings.HighContrast;
                lastTextStep = AccessibilitySettings.TextSizeStep;
                nextTextRefresh = 0f;
                RebuildHudForTheme();
            }

            var charged = session.Charge >= session.ChargeMax;
            if (Time.unscaledTime >= nextTextRefresh)
            {
                nextTextRefresh = Time.unscaledTime + 0.1f;
                RefreshHud(session, charged);
            }

            UpdateComboTrack();
            UpdateEnergyTile(session);
            var guidePush = !game.Busy && session.Pushes > 0 && (charged || session.StormNext || session.TotalPushes == 0);
            if (pushGlow.gameObject.activeSelf != guidePush) pushGlow.gameObject.SetActive(guidePush);
            if (guidePush && !AccessibilitySettings.ReducedMotion)
            {
                var glow = pushGlow.color;
                glow.a = 0.34f + 0.2f * Mathf.Sin(Time.unscaledTime * 3.2f);
                pushGlow.color = glow;
            }

            var showToast = Time.unscaledTime < bannerUntil;
            if (toastRoot.gameObject.activeSelf != showToast) toastRoot.gameObject.SetActive(showToast);
            if (showToast) toastGroup.alpha = Mathf.Clamp01((bannerUntil - Time.unscaledTime) * 4f);
        }

        // The four elements fill up with good taps; a full one is the next push's storm.
        private void BuildEnergyTile(Transform hud)
        {
            var face = UiFactory.Surface(hud, "RailEnergy", 34, UiTheme.Card, 0.18f, 8f);
            energyTile = (RectTransform)face.transform.parent;
            UiFactory.Pin(energyTile, 0f, 1f, 20f, -410f, 122f, 130f);
            UiFactory.MakeButton(energyTile.gameObject, face, face.rectTransform, 8f, ToggleStorm);
            for (var i = 0; i < energyFills.Length; i++)
            {
                var cup = UiFactory.AddOverlay(face.transform, "Cup" + i, ProceduralTextures.Circle(), UiTheme.Inset);
                UiFactory.Pin(cup.rectTransform, 0.5f, 0.5f, i % 2 == 0 ? -27f : 27f, i < 2 ? 27f : -27f, 50f, 50f);
                cup.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                var fill = UiFactory.AddOverlay(cup.transform, "Fill", ProceduralTextures.Circle(), GreyboxWorldBuilder.ElementStone[i]);
                UiFactory.Stretch(fill.rectTransform);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Vertical;
                energyFills[i] = fill;
                energySigns[i] = UiFactory.RichIcon(cup.transform, "Sign", "sign_" + ElementCombo.Signs[i], 34f);
            }
        }

        private void ToggleStorm()
        {
            var session = game.Session;
            if (game.Busy) return;
            if (session.StormElement < 0) { OpenSheetByName("how"); return; }
            Click();
            session.StormSaved = !session.StormSaved;
            ShowBanner(session.StormSaved ? "Storm saved for later" : "Your next push is a storm");
        }

        private void UpdateEnergyTile(PrototypeSession session)
        {
            var show = session.TotalPushes > 0;
            if (energyTile.gameObject.activeSelf != show) energyTile.gameObject.SetActive(show);
            for (var i = 0; show && i < energyFills.Length; i++)
            {
                var share = session.ElementEnergy[i] / (float)game.Config.combo.stormEnergy;
                energyFills[i].fillAmount = Mathf.MoveTowards(energyFills[i].fillAmount, share, Time.unscaledDeltaTime * 1.2f);
                energySigns[i].color = new Color(1f, 1f, 1f, share >= 1f ? 1f : 0.75f);
                var pulse = share >= 1f && !AccessibilitySettings.ReducedMotion ? 0.12f * Mathf.Sin(Time.unscaledTime * 5f) : 0f;
                energyFills[i].transform.parent.localScale = Vector3.one * (share >= 1f ? 1.14f + pulse : 1f);
            }
        }

        // Takes the place of PUSH while the line falls: a light crosses the four signs in step with the wave.
        private void BuildComboTrack(Transform hud, RectTransform push)
        {
            var face = UiFactory.Panel(hud, "ComboTrack", UiTheme.Card, 44);
            comboRoot = face.rectTransform;
            UiFactory.Anchor(comboRoot, push.anchorMin, push.anchorMax, push.pivot);
            comboRoot.offsetMin = push.offsetMin;
            comboRoot.offsetMax = push.offsetMax;
            face.raycastTarget = true;
            var press = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown }; // on touch, not on release: timing counts
            press.callback.AddListener(_ => game.Director.TapCombo());
            face.gameObject.AddComponent<EventTrigger>().triggers.Add(press);

            var rail = UiFactory.AddOverlay(comboRoot, "Rail", UiFactory.Rounded(6), UiTheme.Navy);
            UiFactory.Anchor(rail.rectTransform, new Vector2(ComboX(0f), 0.5f), new Vector2(ComboX(TumbleTimelineBuilder.ChainSeconds), 0.5f), new Vector2(0.5f, 0.5f));
            rail.rectTransform.sizeDelta = new Vector2(0f, 12f);
            for (var i = 0; i < ElementCombo.Beats; i++)
            {
                var x = ComboX(ElementCombo.BeatAt(i));
                comboDiscs[i] = UiFactory.AddOverlay(comboRoot, "Disc" + i, ProceduralTextures.Circle(), GreyboxWorldBuilder.ElementStone[i]);
                UiFactory.Pin(comboDiscs[i].rectTransform, x, 0.5f, 0f, 0f, 116f, 116f);
                comboDiscs[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                comboHidden[i] = UiFactory.Label(comboDiscs[i].transform, "Hidden", "?", 56, UiTheme.Ink, TextAnchor.MiddleCenter, true);
                UiFactory.Stretch(comboHidden[i].rectTransform);
                comboSigns[i] = UiFactory.RichIcon(comboDiscs[i].transform, "Sign", "sign_earth", 78f);
            }

            var marker = UiFactory.AddOverlay(comboRoot, "Marker", UiFactory.Rounded(6), Color.white);
            comboMarker = marker.rectTransform;
            var times = UiFactory.Pill(comboRoot, "Times", "x1.00", UiTheme.Sun, UiTheme.Ink, 34, 56f); // what the push pays so far
            UiFactory.Pin(times, 0.5f, 1f, 0f, 6f, times.sizeDelta.x + 16f, 56f);
            times.pivot = new Vector2(0.5f, 0.5f);
            comboTimes = times.GetComponentInChildren<Text>();
            comboRoot.gameObject.SetActive(false);
        }

        private static float ComboX(float chainTime)
        {
            return 0.03f + (0.9f * Mathf.Clamp01(chainTime / TumbleTimelineBuilder.ChainSeconds));
        }

        private void UpdateComboTrack()
        {
            var combo = game.Director != null ? game.Director.ActiveCombo : null;
            if (comboRoot.gameObject.activeSelf != (combo != null)) comboRoot.gameObject.SetActive(combo != null);
            if (combo == null) return;
            var now = game.Director.ChainTime;
            comboTimes.transform.parent.gameObject.SetActive(combo.Percent() > 0);
            var timesNow = "x" + (1f + (combo.Percent() / 100f)).ToString("0.00", CultureInfo.InvariantCulture);
            if (comboTimes.text != timesNow)
            {
                UiFactory.SetText(comboTimes, timesNow);
                UiMotion.Pulse(comboTimes.transform.parent, 1.2f, 0.2f);
            }

            UiFactory.Anchor(comboMarker, new Vector2(ComboX(now), 0.5f), new Vector2(ComboX(now), 0.5f), new Vector2(0.5f, 0.5f));
            comboMarker.sizeDelta = new Vector2(12f, 140f);
            for (var i = 0; i < ElementCombo.Beats; i++)
            {
                var grade = combo.Grade(i);
                var hit = grade >= ComboGrade.Good;
                var shown = combo.IsStorm || now >= ElementCombo.RevealAt(i);
                comboHidden[i].gameObject.SetActive(!shown);
                comboSigns[i].gameObject.SetActive(shown);
                comboSigns[i].sprite = UiFactory.IconSprite("sign_" + ElementCombo.Signs[combo.Element(i)]);
                comboDiscs[i].color = !shown ? UiTheme.Muted : grade == ComboGrade.Perfect ? UiTheme.Sun : grade == ComboGrade.Good ? Color.white : grade == ComboGrade.Miss ? UiTheme.Inset : GreyboxWorldBuilder.ElementStone[combo.Element(i)];
                comboSigns[i].color = hit ? UiTheme.Ink : grade == ComboGrade.Miss ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
                var near = Mathf.Clamp01(1f - (Mathf.Abs(now - ElementCombo.BeatAt(i)) * 4f));
                comboDiscs[i].transform.localScale = Vector3.one * (1f + ((AccessibilitySettings.ReducedMotion ? 0f : near) * 0.16f));
            }
        }

        // Everything a push can change, drawn only once its stones have shown it.
        private void RefreshGains(PrototypeSession session)
        {
            var config = game.Config;
            if (session.Level < lastLevelSeen) lastLevelSeen = session.Level;
            if (session.Level > lastLevelSeen)
            {
                lastLevelSeen = session.Level;
                if (game.AudioDirector != null) game.AudioDirector.PlayLevelUp();
                PlayHudCelebration(false);
                ShowBanner("Level " + session.Level + "! +" + config.levels.levelUpCoins + " coins, +" + config.levels.levelUpGems + " gems and +" + config.levels.levelUpPushes + " push");
            }

            var thresholds = config.levels.thresholds;
            var prevXp = session.Level >= 2 && session.Level - 2 < thresholds.Length ? thresholds[session.Level - 2] : 0;
            var nextXp = session.Level - 1 < thresholds.Length ? thresholds[session.Level - 1] : 0;
            UiFactory.SetProgress(xpFill, nextXp > prevXp ? (session.XP - prevXp) / (float)(nextXp - prevXp) : 1f);
            UiFactory.SetText(levelText, session.Level.ToString(CultureInfo.InvariantCulture));
            SetChip(coinsChip, coinsValue, session.Coins, null);
            SetChip(gemsChip, gemsValue, session.Gems, UiText.FormatCompact(session.Gems));
            SetChip(shieldChip, shieldsValue, session.Shields, session.Shields + "/" + config.shields.cap);
            UiFactory.SetText(albumCaption, session.Album.UniqueCards > 0 ? session.Album.UniqueCards + "/" + session.Album.LiveCards : "Album");

            int goalCost;
            UiFactory.SetText(goalText, GoalLine(session, out goalCost));
            UiFactory.SetProgress(goalFill, goalCost > 0 ? session.Coins / (float)goalCost : 1f);
            var bigLeft = Mathf.Max(1, config.pity.bigMomentWithinPushes - session.ResolverState.pushesSinceBigMoment);
            UiFactory.SetText(goalHint, bigLeft == 1 ? "Big win next push" : "Big win within " + bigLeft);
            questsReady = UpdateBadges(session);

            // The board opens up one thing at a time: a tile appears when it first means something.
            var learned = session.FtueFinished;
            ShowTile(RailQuests, learned || session.Upgrades > 0);
            ShowTile(RailAlbum, learned || session.Album.UniqueCards > 0);
            ShowTile(RailShop, session.FirstSocialWin && session.TotalPushes > 7);
            ShowTile(RailBuild, learned || session.BuildStarsTotal > 0);
            if (lanesRow.gameObject.activeSelf == learned) return;
            lanesRow.gameObject.SetActive(learned);
            dockRect.offsetMax = new Vector2(0f, learned ? 424f : 290f);
            hintRect.offsetMin = new Vector2(72f, learned ? 446f : 312f);
            hintRect.offsetMax = new Vector2(-20f, learned ? 536f : 402f);
            if (learned) UiMotion.Pop(lanesRow, 0.6f, 0.32f, 1.8f);
        }

        private void RefreshHud(PrototypeSession session, bool charged)
        {
            var config = game.Config;
            if (game.Director == null || !game.Director.PayoutPending) RefreshGains(session);
            var timer = session.SecondsToNextPush();
            SetChip(pushChip, pushesValue, session.Pushes, session.Pushes + "/" + config.pushes.capacity);
            UiFactory.SetText(pushTimer, session.Pushes >= config.pushes.capacity ? "Full" : "+1 in " + ProfileService.FormatTimer(timer));

            for (var i = 0; i < chargePips.Length; i++) chargePips[i].color = i < session.Charge ? UiTheme.ButtonGo : UiTheme.ButtonQuiet;
            if (charged && lastChargeSeen < session.ChargeMax)
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayChargeReady();
                foreach (var pip in chargePips) UiMotion.Pulse(pip.transform, 1.3f, 0.32f);
            }

            lastChargeSeen = session.Charge;

            var canSkip = game.Busy && game.Director != null && game.Director.CanSkip;
            if (skipButton.gameObject.activeSelf != canSkip)
            {
                skipButton.gameObject.SetActive(canSkip);
                chargePips[0].transform.parent.gameObject.SetActive(!canSkip);
                chargeLabel.gameObject.SetActive(!canSkip);
            }

            UiFactory.SetText(chargeLabel, charged ? "Charged!" : "Charged in " + (session.ChargeMax - session.Charge));
            UiFactory.SetButtonLabel(pushButton, game.Busy ? "Toppling..." : session.Pushes <= 0 ? "PLAY A PUZZLE" : session.StormNext ? UiContent.StormName(session.StormElement) : charged ? "CHARGED PUSH" : "PUSH");
            UiFactory.SetButtonColors(pushButton, session.Pushes <= 0 ? UiTheme.ButtonPrimary : UiTheme.ButtonGo, session.Pushes <= 0 ? UiTheme.PrimaryText : UiTheme.AccentText);
            UiFactory.SetButtonInteractable(pushButton, !game.Busy);

            var goal = session.GoalIndex();
            // The second world teaches what the other lanes are for; after that the choice is the player's.
            var wanted = goal < 0 || session.Kingdom.WorldIndex != 1 || session.Kingdom.Tour > 0 ? null : session.MissingShields(session.Kingdom.Landmarks[goal]) > 0 ? LaneIds.Guard : session.MissingDust(session.Kingdom.Landmarks[goal]) > 0 ? LaneIds.Relics : null;
            for (var i = 0; i < 3; i++)
            {
                UiFactory.SetText(laneSubs[i], HudLanes[i] == wanted ? "Needed" : LaneGifts[i]);
                var selected = game.SelectedLane == HudLanes[i];
                UiFactory.SetButtonColors(laneButtons[i], selected ? UiTheme.Selected : UiTheme.Card, UiTheme.Text);
                laneTitles[i].color = selected ? UiTheme.SelectedText : UiTheme.Text;
                laneSubs[i].color = selected ? UiTheme.SelectedMuted : HudLanes[i] == wanted ? UiTheme.Text : UiTheme.Muted;
            }

            var landmarkAffordable = session.Kingdom.CheapestAffordableIndex(session.Coins, session.Shields, session.Album.Dust) >= 0
                || (session.Coins >= config.incoming.repairCoins && session.Kingdom.Landmarks.Exists(l => l.damaged));

            var line = UiContent.RoccoLineForState(session.TotalPushes == 0, charged, landmarkAffordable, questsReady > 0 && session.Upgrades > 0, session.HasPendingToken);
            if (session.Pushes <= 0) line = "+1 push in " + ProfileService.FormatTimer(timer) + ", all full at " + FullAt(session, timer) + ". Puzzles need none!";
            if (session.StormElement >= 0 && session.Pushes > 0) line = session.StormSaved ? charged ? "Charged! Tap the four signs to add your storm." : "Storm saved. Tap the four signs to use it." : charged ? "Storm and charge together! Push now." : "Storm ready! Tap the four signs to save it for a charged push.";
            if (game.Director != null && game.Director.ActiveCombo != null) line = game.Director.WaitingForTap ? "Now! Tap the circle under the light." : "Tap as the light crosses each circle!";
            if (string.IsNullOrEmpty(line))
            {
                if (Time.unscaledTime >= nextTipTime)
                {
                    nextTipTime = Time.unscaledTime + 7f;
                    tipIndex++;
                }

                line = UiContent.RoccoTip(tipIndex);
            }

            UiFactory.SetText(hintText, line);

            if (!string.IsNullOrEmpty(game.Banner) && game.Banner != lastBanner)
            {
                lastBanner = game.Banner;
                UiFactory.SetText(bannerText, game.Banner);
                bannerUntil = Time.unscaledTime + 4f;
                // Over the board it sits under the goal card; over a sheet, at the bottom where no title is.
                var overBoard = openSheet == null && dialogRoot == null;
                toastRoot.anchoredPosition = new Vector2(0f, overBoard ? -126f : 180f - ((RectTransform)toastLayer).rect.height);
                toastRoot.gameObject.SetActive(true);
                UiMotion.Pop(toastRoot, 0.9f, 0.24f, 1.6f);
            }
        }

        private string FullAt(PrototypeSession session, int secondsToNext)
        {
            var wait = secondsToNext + ((game.Config.pushes.capacity - session.Pushes - 1) * game.Config.pushes.regenMinutes * 60);
            return session.Clock().AddSeconds(wait).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        // Counts what can be claimed right now; the menu button carries the total of what only lives inside it.
        private int UpdateBadges(PrototypeSession session)
        {
            var quests = 0;
            foreach (var q in session.Quests.DailySlots()) if (q.ready) quests++;
            var weekly = session.Quests.WeeklySlot();
            if (weekly != null && weekly.ready) quests++;
            if (session.Streak.CanClaim(session.Clock())) quests++;
            SetBadge(RailQuests, quests);

            var events = 0;
            foreach (var ev in session.Events.Slots(session.Clock()))
            {
                if (!ev.active || ev.milestones == null) continue;
                for (var m = 0; m < ev.milestones.Length; m++) if (!ev.claimed[m] && ev.points >= ev.milestones[m]) events++;
            }

            eventsReady = events;
            SetBadge(RailHub, !session.FtueFinished ? 0 : events + session.Pass.DailyReadyCount() + GuildReady(session) + LeagueReady(session) + session.ReadyAchievementCount());
            return quests;
        }

        private int eventsReady;

        private static int GuildReady(PrototypeSession session)
        {
            if (!session.Config.guild.enabled) return 0;
            return (session.Guild.CanRequest ? 1 : 0) + (session.Guild.CanGift ? 1 : 0);
        }

        private static int LeagueReady(PrototypeSession session)
        {
            return session.League.RewardReady ? 1 : 0;
        }

        private void ShowTile(int index, bool show)
        {
            var tile = railTiles[index];
            if (tile == null || tile.activeSelf == show) return;
            tile.SetActive(show);
            if (show) UiMotion.Pop(tile.transform, 0.5f, 0.32f, 1.8f);
        }

        private void SetBadge(int index, int count)
        {
            var root = railBadgeRoots[index];
            if (root == null) return;
            UiFactory.SetText(railBadges[index], count > 99 ? "99" : count.ToString(CultureInfo.InvariantCulture));
            if (root.gameObject.activeSelf == count > 0) return;
            root.gameObject.SetActive(count > 0);
            if (count > 0) UiMotion.Pop(root, 0.4f, 0.28f, 2f);
        }

        private string GoalLine(PrototypeSession session, out int cost)
        {
            cost = 0;
            var index = session.GoalIndex();
            if (index < 0) return session.Kingdom.WorldName + " complete";
            var landmark = session.Kingdom.Landmarks[index];
            cost = landmark.damaged ? game.Config.incoming.repairCoins : landmark.steps[landmark.step];
            if (landmark.damaged) return "Repair " + landmark.name;
            var shields = session.MissingShields(landmark);
            if (shields > 0) return "Needs " + shields + (shields == 1 ? " more shield" : " more shields");
            var dust = session.MissingDust(landmark);
            if (dust > 0) return "Needs " + dust + " more relic dust";
            return (landmark.step > 0 ? "Upgrade " : "Build ") + landmark.name;
        }

        private void UpdateLandmarkTags()
        {
            if (game.World == null || game.MainCamera == null) return;
            if (landmarkTags.Count == 0) BuildLandmarkTags();
            var visible = openSheet == null && !game.Busy && game.Rig.CurrentShot != CameraShot.Strike;
            var area = ((RectTransform)worldLayer).rect;
            var canvas = ui.CanvasRect;
            var layerOffset = (Vector2)canvas.InverseTransformPoint(worldLayer.position); // non-zero under a notch
            var count = Mathf.Min(landmarkTags.Count, game.World.landmarks.Count);
            var positions = new Vector2[count];
            var order = new List<int>(count);
            var goalIndex = game.Session.GoalIndex(); // the World map (goal card) lists the rest

            for (var i = 0; i < count; i++)
            {
                var tag = landmarkTags[i];
                var view = game.World.landmarks[i];
                var progress = game.LandmarkAt(i);
                var wanted = visible && progress != null && (progress.damaged || i == goalIndex);
                var screen = wanted && view != null && view.anchor != null ? game.MainCamera.WorldToScreenPoint(progress.step > 0 ? view.anchor.position : view.root.transform.position + (Vector3.up * 0.9f)) : Vector3.zero;
                var show = screen.z > 0f;
                if (tag.Button.gameObject.activeSelf != show) tag.Button.gameObject.SetActive(show);
                if (!show) continue;

                var complete = progress.step >= progress.steps.Length;
                var cost = progress.damaged ? game.Config.incoming.repairCoins : complete ? 0 : progress.steps[progress.step];
                var shields = game.Session.MissingShields(progress);
                var dust = game.Session.MissingDust(progress);
                var affordable = (progress.damaged || !complete) && cost <= game.Session.Coins && shields == 0 && dust == 0;
                UiFactory.SetText(tag.Name, progress.damaged ? "Repair " + progress.name : progress.name);
                UiFactory.SetText(tag.Cost, complete && !progress.damaged ? "Grand" : shields > 0 ? shields + " more" : dust > 0 ? dust + " more" : UiText.FormatNumber(cost));
                var icon = complete && !progress.damaged ? "star" : shields > 0 ? "shield" : dust > 0 ? "dust" : "coin";
                if (tag.IconKind != icon)
                {
                    tag.IconKind = icon;
                    tag.Icon.sprite = UiFactory.IconSprite(icon);
                }

                // What you can pay for right now is a gold tile; everything else is a quiet ink label.
                var fill = affordable ? UiTheme.Accent : UiTheme.ButtonDark;
                UiFactory.SetButtonColors(tag.Button, fill, affordable ? UiTheme.AccentText : Color.white);
                tag.Cost.color = affordable ? UiTheme.AccentText : UiTheme.MutedOnDark;
                tag.Button.interactable = affordable;

                var local = new Vector2((screen.x / game.MainCamera.pixelWidth - 0.5f) * canvas.rect.width, (screen.y / game.MainCamera.pixelHeight - 0.5f) * canvas.rect.height) - layerOffset;
                positions[i] = local + new Vector2(0f, 64f);
                order.Add(i);
            }

            // Keep tags between the side tiles, below the goal card and above Rocco, then push overlaps down.
            var minX = area.xMin + 116f;
            var maxX = area.xMax - 262f;
            var maxY = area.yMax - 316f;
            var minY = area.yMin + 608f;
            for (var k = 0; k < order.Count; k++)
            {
                var p = positions[order[k]];
                var underBuildTile = p.y > area.yMax - 450f;
                positions[order[k]] = new Vector2(Mathf.Clamp(p.x, underBuildTile ? minX + 146f : minX, maxX), Mathf.Clamp(p.y, minY, maxY));
            }

            order.Sort((a, b) => positions[b].y.CompareTo(positions[a].y));
            for (var a = 1; a < order.Count; a++)
            {
                for (var b = 0; b < a; b++)
                {
                    var other = positions[order[b]];
                    var mine = positions[order[a]];
                    if (Mathf.Abs(mine.x - other.x) >= 212f || Mathf.Abs(mine.y - other.y) >= 114f) continue;
                    positions[order[a]].y = other.y - 114f;
                    b = -1; // moved: check again against every tag above (only ever moves down, so this ends)
                }
            }

            foreach (var i in order) landmarkTags[i].Rect.anchoredPosition = positions[i];
        }

        // ---------- Overlays ----------

        private void UpdateOverlays()
        {
            UpdateStoke();
            var session = game.Session;
            if (game.PromptKind != null && game.PromptResult != null && !game.Busy && session.HasPendingToken && openSheet == null && session.PendingTokenId != dismissedTokenId)
            {
                if (pendingPromptKind != game.PromptKind || targetRoot == null)
                {
                    pendingPromptKind = game.PromptKind;
                    BuildTargetPrompt();
                }
            }
            else if (!session.HasPendingToken || game.PromptKind == null)
            {
                if (targetRoot != null && !stokePreview) ClosePrompt();
            }

            // A tip never draws over a dialog.
            var showFtue = game.ShowFtueOverlay && !game.Busy && game.PromptKind == null && openSheet == null && !game.ShowInviteTeaser && dialogRoot == null;
            if (showFtue)
            {
                if (ftueRoot == null || lastFtueKey != game.FtueStageKey)
                {
                    lastFtueKey = game.FtueStageKey;
                    BuildFtueTip();
                }
            }
            else if (ftueRoot != null)
            {
                Drop(ref ftueRoot);
                lastFtueKey = null;
            }

            var showInvite = game.ShowInviteTeaser && !inviteDismissed && !game.Busy && openSheet == null && game.PromptKind == null;
            if (showInvite && inviteRoot == null) BuildInviteDialog();
            if (!showInvite && !invitePreview) Drop(ref inviteRoot);

            // Attacks that happened while the player was away.
            if (!game.Busy && openSheet == null && game.PromptKind == null && inviteRoot == null && dialogRoot == null)
            {
                var reports = session.TakeIncomingReports();
                if (reports.Count > 0)
                {
                    game.ShowAttackDamage();
                    BuildAwayDialog(reports);
                }
                else if (session.LatePay.coins + session.LatePay.relicCards + session.LatePay.shieldDelta + session.LatePay.setCompletionGems > 0)
                {
                    var late = session.LatePay;
                    session.LatePay = new DominoRush.Features.Tumble.TumbleRewardSummary();
                    ShowRewardDialog("You forgot to collect these!", late.coins, late.relicCards, late.shieldDelta, 0, late.setCompletionGems);
                }
            }
        }

        // "Later" (or closing the app) must not lose the choice: Rocco's hint and the Rivals sheet both lead back here.
        private void ReopenPrompt()
        {
            if (!game.Session.HasPendingToken || game.Busy) return;
            CloseSheet();
            dismissedTokenId = null;
            pendingPromptKind = null;
            game.ShowPrompt(game.Session.PendingTokenKind, game.PromptResult ?? new DominoRush.Features.Tumble.TumbleResult());
        }

        private void ClosePrompt()
        {
            Drop(ref targetRoot);
            dismissedTokenId = null;
            pendingPromptKind = null;
        }

        private void DismissPrompt()
        {
            game.DismissPrompt();
            Drop(ref targetRoot);
            dismissedTokenId = game.Session.PendingTokenId;
        }

        private void BuildFtueTip()
        {
            Drop(ref ftueRoot);
            var column = UiFactory.Dialog(modalLayer, "Tip", null, game.FtueStageTitle ?? "Tip", game.FtueStageBubble, out ftueRoot, 0f, 446f);
            var rocco = UiFactory.RichIcon(column, "Rocco", "rocco", 150f);
            rocco.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiFactory.Pin(rocco.rectTransform, 0f, 1f, 20f, 92f, 150f, 150f);
            var row = UiFactory.MakeRow(column, "Buttons", UiFactory.Tall(108f), 20f);
            UiFactory.ButtonQuiet(row, "Skip", "Skip tips", () =>
            {
                Click();
                game.DismissFtueOverlay();
                Drop(ref ftueRoot);
            });
            UiFactory.ButtonPrimary(row, "Ok", "Got it", () => { Click(); game.AcknowledgeFtueStage(); }, 34);
        }

        private void BuildInviteDialog()
        {
            Drop(ref inviteRoot);
            var column = UiFactory.Dialog(modalLayer, "InviteDialog", "trophy", "You know the ropes!",
                "Now you choose before each push:\nFortune for coins, Relics for cards, Guard for shields.\n\nRocco has a gift for you:", out inviteRoot);
            AddRewardTiles(column, 0, 0, 0, game.Config.pushes.ropesGift);
            PanelButton(column, UiFactory.ButtonPrimary(column, "Continue", "Keep playing", () =>
            {
                Click();
                inviteDismissed = true;
                invitePreview = false;
                game.DismissFtueOverlay();
                Drop(ref inviteRoot);
            }));
        }

        private void BuildAwayDialog(List<IncomingWreckResult> reports)
        {
            Drop(ref dialogRoot);
            var session = game.Session;
            var lines = new List<string>();
            var damaged = -1;
            foreach (var report in reports)
            {
                var rival = session.Raids.Rivals.Find(r => r.id == report.attackerId);
                var name = rival != null ? rival.name : "A rival";
                if (report.blocked) lines.Add(name + " attacked. Your shield held: +" + report.coins + " coins.");
                else
                {
                    damaged = report.landmarkIndex;
                    lines.Add(name + " damaged your " + session.Kingdom.Landmarks[damaged].name + ".");
                }
            }

            if (session.RevengeActive) lines.Add("\nRaid them back within " + game.Config.raid.revengeHours + " hours for " + game.Config.raid.revengeBonusBp / 100 + "% more.");
            var column = UiFactory.Dialog(modalLayer, "AwayDialog", damaged >= 0 ? "raid" : "shield", "While you were away", string.Join("\n", lines.ToArray()), out dialogRoot);
            var cost = game.Config.incoming.repairCoins;
            if (damaged >= 0 && session.Kingdom.Landmarks[damaged].damaged && session.Coins >= cost)
            {
                PanelButton(column, UiFactory.ButtonPrimary(column, "Repair", "Repair for " + cost + " coins", () =>
                {
                    Click();
                    Drop(ref dialogRoot);
                    game.RequestUpgradeLandmark(damaged);
                }));
                PanelButton(column, UiFactory.ButtonQuiet(column, "Later", "Later", () => { Click(); Drop(ref dialogRoot); }), 104f);
            }
            else PanelButton(column, UiFactory.ButtonPrimary(column, "Ok", "Got it", () => { Click(); Drop(ref dialogRoot); }));
        }

        // Big "what you get" tiles for dialogs.
        public static void AddRewardTiles(Transform column, int coins, int cards, int shields, int pushes, int gems = 0)
        {
            var row = UiFactory.MakeRow(column, "Rewards", UiFactory.Tall(190f), 18f);
            var kinds = RewardKinds;
            var values = new[] { coins, gems, cards, shields, pushes };
            for (var i = 0; i < kinds.Length; i++)
            {
                if (values[i] <= 0) continue;
                var tile = UiFactory.Surface(row, "Tile", 32, UiTheme.InfoFill, 0f);
                var art = UiFactory.RichIcon(tile.transform, "Icon", kinds[i], 104f);
                art.rectTransform.anchoredPosition = new Vector2(0f, 26f);
                var label = UiFactory.Label(tile.transform, "Amount", "+" + UiText.FormatNumber(values[i]), 36, UiTheme.Text, TextAnchor.MiddleCenter, true);
                UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                label.rectTransform.offsetMin = new Vector2(8f, 10f);
                label.rectTransform.offsetMax = new Vector2(-8f, 60f);
                UiFactory.Fit(label);
                UiMotion.Pop(art.transform, 0.5f, 0.32f, 1.9f, 0.08f + i * 0.07f);
            }
        }

        private void ShowRewardDialog(string title, int coins, int cards, int shields, int pushes, int gems = 0)
        {
            Drop(ref dialogRoot);
            PlayHudCelebration(false);
            var column = UiFactory.Dialog(modalLayer, "RewardDialog", null, title, null, out dialogRoot);
            AddRewardTiles(column, coins, cards, shields, pushes, gems);
            PanelButton(column, UiFactory.ButtonPrimary(column, "Ok", "Collect", () => { Click(); Drop(ref dialogRoot); }));
        }

        private void ShowConfirm(string icon, string title, string body, string yes, string no, Action onYes)
        {
            Drop(ref dialogRoot);
            var column = UiFactory.Dialog(modalLayer, "ConfirmDialog", icon, title, body, out dialogRoot);
            PanelButton(column, UiFactory.ButtonPrimary(column, "Yes", yes, () =>
            {
                Click();
                Drop(ref dialogRoot);
                onYes();
            }));
            PanelButton(column, UiFactory.ButtonQuiet(column, "No", no, () => { Click(); Drop(ref dialogRoot); }), 104f);
        }

        // The bright button keeps the progress; deleting is the quiet one.
        private void ConfirmReset()
        {
            Drop(ref dialogRoot);
            var column = UiFactory.Dialog(modalLayer, "ConfirmDialog", null, "Delete all progress?", "Your coins, landmarks, cards and stars are erased and the game starts from the beginning. This cannot be undone.", out dialogRoot);
            PanelButton(column, UiFactory.ButtonPrimary(column, "No", "Keep my progress", () => { Click(); Drop(ref dialogRoot); }));
            PanelButton(column, UiFactory.ButtonQuiet(column, "Yes", "Delete everything", () =>
            {
                Click();
                Drop(ref dialogRoot);
                game.RequestReset();
                CloseSheet();
            }), 104f);
        }

        private RectTransform lanesRow;
        private RectTransform dockRect;
        private RectTransform hintRect;
        private int questsReady;
        private RectTransform stokeMarker;
        private string stokeTargetId;
        private int stokeTargetMs;
        private int stokeWindowBp = 10000;
        private float stokeStart;
        private bool stokePreview; // screenshot tool only

        // Raid timing strike: replaces the target list inside the same prompt root, so every existing close path cleans it up.
        private void BuildStokePanel(string targetId)
        {
            Drop(ref targetRoot);
            var column = UiFactory.Dialog(sheetLayer, "Stoke", null, "Time your strike", "Stop the marker on gold for the biggest haul.", out targetRoot, 0f, 446f);
            stokeTargetId = targetId;
            var rival = game.Session.Raids.Rivals.Find(r => r.id == targetId);
            stokeWindowBp = rival != null ? rival.profile.strikeWindowBp : 10000;
            stokeTargetMs = StokeMath.TargetMs(game.Session.RaidsLaunched);
            var holder = UiFactory.CreateRect("TrackHolder", column);
            UiFactory.PreferredHeight(holder.gameObject, 116f);
            var track = UiFactory.Panel(holder, "Track", UiTheme.Panel, 28).rectTransform;
            track.offsetMin = new Vector2(0f, 14f);
            track.offsetMax = new Vector2(0f, -14f);
            StokeZone(track, StokeMath.HalfWindowMs(StokeMath.GoodBp, stokeWindowBp), UiTheme.Blue);
            StokeZone(track, StokeMath.HalfWindowMs(StokeMath.GreatBp, stokeWindowBp), UiTheme.Mint);
            StokeZone(track, StokeMath.HalfWindowMs(StokeMath.PerfectBp, stokeWindowBp), UiTheme.Gold);
            var marker = UiFactory.Surface(track, "Marker", 10, Color.white, 0.5f);
            stokeMarker = (RectTransform)marker.transform.parent;
            stokeMarker.anchorMin = new Vector2(0f, 0f);
            stokeMarker.anchorMax = new Vector2(0f, 1f);
            stokeMarker.sizeDelta = new Vector2(20f, 28f);

            var legend = UiFactory.MakeRow(column, "Legend", 44f, 14f);
            var bonus = rival != null ? rival.profile.strikeBonusBp : 10000;
            UiFactory.Pill(legend, "Good", "Good " + StokeMath.Times(StokeMath.GoodBp, bonus), UiTheme.Blue, Color.white);
            UiFactory.Pill(legend, "Great", "Great " + StokeMath.Times(StokeMath.GreatBp, bonus), UiTheme.Mint, Color.white);
            UiFactory.Pill(legend, "Perfect", "Perfect " + StokeMath.Times(StokeMath.PerfectBp, bonus), UiTheme.Gold, UiTheme.Ink);
            PanelButton(column, UiFactory.ButtonPrimary(column, "Strike", "STRIKE!", FinishStoke, 52), 150f);
            stokeStart = Time.unscaledTime;
        }

        private void StokeZone(RectTransform track, int halfMs, Color color)
        {
            var zone = UiFactory.AddOverlay(track, "Zone" + halfMs, UiFactory.Rounded(14), color).rectTransform;
            zone.anchorMin = new Vector2(Mathf.Clamp01((stokeTargetMs - halfMs) / (float)StokeMath.BarMs), 0f);
            zone.anchorMax = new Vector2(Mathf.Clamp01((stokeTargetMs + halfMs) / (float)StokeMath.BarMs), 1f);
            zone.offsetMin = new Vector2(0f, 10f);
            zone.offsetMax = new Vector2(0f, -10f);
        }

        private void UpdateStoke()
        {
            if (stokeMarker == null) return;
            if (stokePreview) stokeStart = Time.unscaledTime - 0.7f;
            var elapsed = (Time.unscaledTime - stokeStart) * 1000f;
            var x = Mathf.Clamp01(elapsed / StokeMath.BarMs);
            stokeMarker.anchorMin = new Vector2(x, 0f);
            stokeMarker.anchorMax = new Vector2(x, 1f);
            if (elapsed <= StokeMath.BarMs) return;
            if (game.Session.RaidsLaunched == 0) stokeStart = Time.unscaledTime; // the first time the marker waits for the player
            else FinishStoke(); // ran out: a miss
        }

        private void FinishStoke()
        {
            if (stokeMarker == null) return;
            var elapsed = Mathf.RoundToInt((Time.unscaledTime - stokeStart) * 1000f);
            stokeMarker = null;
            game.ResolvePendingTarget(stokeTargetId, StokeMath.BonusBp(stokeTargetMs, elapsed, stokeWindowBp));
            ClosePrompt();
        }

        private static string StrikeDifficulty(int windowBp)
        {
            return windowBp < 8000 ? "Hard strike" : windowBp > 12000 ? "Easy strike" : "Fair strike";
        }

        // From a miss to a perfect strike, with everything that is added on top.
        private string RaidRange(RaidTargetView target, int morePercent)
        {
            if (target.revenge) morePercent += game.Config.raid.revengeBonusBp / 100;
            var low = (long)target.previewSteal * target.strikeMissBp / 10000L * (100 + morePercent) / 100;
            var high = (long)target.previewSteal * (100 + morePercent + (target.strikeBonusBp / 100)) / 100;
            return AccessibilitySettings.ReducedMotion ? UiText.FormatNumber((int)((long)target.previewSteal * (100 + morePercent) / 100)) + " coins" : UiText.FormatNumber((int)low) + " to " + UiText.FormatNumber((int)high) + " coins";
        }

        private void BuildTargetPrompt()
        {
            Drop(ref targetRoot);
            var raid = game.PromptKind == "raid";
            var combo = game.Session.RaidComboPercent;
            var doubled = raid && game.Session.RaidsDouble;
            if (raid && game.Session.RaidsLaunched == 0 && !AccessibilitySettings.ReducedMotion)
            {
                var easy = game.Session.RaidTargets();
                easy.Sort((a, b) => b.strikeWindowBp.CompareTo(a.strikeWindowBp));
                BuildStokePanel(easy[0].id); // the first raid teaches the strike; the choice comes with the second
                return;
            }

            var column = UiFactory.Dialog(sheetLayer, "TargetPrompt", null, raid ? "Who do you raid?" : "Whose landmark falls?", (raid ? "A hard strike pays far more, but only if you hit it." : "Breaking a shield pays too.") + (combo > 0 ? " Your combo adds " + combo + "%." : string.Empty) + (doubled ? " Weekend: double coins!" : string.Empty), out targetRoot, 0f, 446f);
            foreach (var target in game.Session.RaidTargets())
            {
                var id = target.id;
                var on = target.recommended;
                var button = UiFactory.Button(column, "Target", target.name, on ? UiTheme.Selected : UiTheme.ButtonQuiet, on ? UiTheme.SelectedText : UiTheme.QuietText, () =>
                {
                    // Raids get a timing strike; reduced motion skips it (no moving target to chase).
                    if (raid && !AccessibilitySettings.ReducedMotion) { BuildStokePanel(id); return; }
                    game.ResolvePendingTarget(id);
                    ClosePrompt();
                }, 34);
                UiFactory.PreferredHeight(button.gameObject, UiFactory.Tall(132f));
                var face = button.targetGraphic.transform;
                UiFactory.Pin(UiFactory.IconPlate(face, raid ? "raid" : "shield", GreyboxWorldBuilder.RivalColors[Mathf.Max(0, game.Session.Raids.Rivals.FindIndex(r => r.id == id)) % 3], 88f), 0f, 0.5f, 18f, 0f, 88f, 88f);
                var name = button.GetComponentInChildren<Text>();
                name.alignment = TMPro.TextAlignmentOptions.BottomLeft;
                UiFactory.Anchor(name.rectTransform, new Vector2(0f, 0.48f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
                name.rectTransform.offsetMin = new Vector2(126f, 0f);
                name.rectTransform.offsetMax = new Vector2(-240f, -8f);
                var detail = UiFactory.Label(face, "Detail", raid
                    ? RaidRange(target, combo + (doubled ? 100 : 0)) + (target.shield > 0 ? ". Shielded" : string.Empty)
                    : UiText.FormatNumber(target.previewSteal * (100 + combo) / 100) + " coins, " + (target.shield > 0 ? "breaks a shield" : "no shield"), UiTheme.Caption, on ? UiTheme.SelectedMuted : UiTheme.Muted, TextAnchor.UpperLeft);
                UiFactory.Anchor(detail.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.48f), new Vector2(0f, 0.5f));
                detail.rectTransform.offsetMin = new Vector2(126f, 6f);
                detail.rectTransform.offsetMax = new Vector2(-20f, 0f);
                UiFactory.Fit(detail);
                var chip = target.revenge ? "Revenge +" + game.Config.raid.revengeBonusBp / 100 + "%" : raid ? StrikeDifficulty(target.strikeWindowBp) : on ? "Best pick" : "Rival";
                var pill = UiFactory.Pill(face, "Tag", chip, target.revenge ? UiTheme.ButtonPrimary : on ? UiTheme.Accent : UiTheme.Card, target.revenge ? UiTheme.PrimaryText : on ? UiTheme.AccentText : UiTheme.Text);
                UiFactory.Pin(pill, 1f, 1f, -18f, -14f, pill.sizeDelta.x, 44f);
            }

            var row = UiFactory.MakeRow(column, "Buttons", UiFactory.Tall(112f), 20f);
            UiFactory.ButtonQuiet(row, "Later", "Later", () => { Click(); DismissPrompt(); });
            UiFactory.ButtonPrimary(row, "Auto", "Use best pick", () =>
            {
                var best = game.Session.RaidTargets().Find(t => t.recommended);
                if (raid && best != null && !AccessibilitySettings.ReducedMotion) { BuildStokePanel(best.id); return; }
                game.ConfirmPrompt();
                ClosePrompt();
            }, 34);
        }
    }
}
