using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using DominoRush.Core.Accessibility;
using DominoRush.Core.UI;
using DominoRush.Features.Build;
using UnityEngine;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.Boot
{
    public sealed class BuildModeController : MonoBehaviour
    {
        private GreyboxGame game;
        private UiFactory ui;
        private BuildCampaign campaign;
        private BuildStage stage;
        private BuildLevel currentLevel;
        private readonly Dictionary<int, string> placements = new Dictionary<int, string>();
        private string selectedStone;
        private int runCounter;

        private RectTransform selectRoot;
        private RectTransform hudRoot;
        private RectTransform overlayRoot;
        private RectTransform slotLayer;
        private RectTransform trayRoot;
        private RectTransform codexRoot;
        private int buildSpeed;
        private Button speedButton;
        private Text titleText;
        private Text statusText;
        private Text toastText;
        private Text selectedText;
        private Button toppleButton;
        private Button autoButton;
        private Button clearButton;
        private Button skipButton;
        private readonly Dictionary<int, Button> slotButtons = new Dictionary<int, Button>();
        private readonly Dictionary<string, Button> chipButtons = new Dictionary<string, Button>();
        private readonly List<Button> levelButtons = new List<Button>();
        private float toastUntil;
        private bool skipReplay;

        private Vector3 savedCamPosition;
        private Quaternion savedCamRotation;
        private float savedCamFov;
        private bool savedRigEnabled;
        private bool cameraSaved;

        public bool Active { get; private set; }
        public bool Busy { get; private set; }
        public string ScreenState { get; private set; } = "closed";
        public string SelectedLevelId => currentLevel != null ? currentLevel.LevelId : null;
        public BuildToppleResult LastResult { get; private set; }
        public int PlacementCount => placements.Count;

        public void Configure(GreyboxGame owner)
        {
            game = owner;
            stage = new BuildStage();
            if (game != null && game.World != null) stage.Initialize(game);
        }

        private void EnsureCampaign()
        {
            if (campaign != null) return;
            var asset = Resources.Load<TextAsset>("build-levels");
            if (asset == null)
            {
                Debug.LogWarning("BuildMode: Resources/build-levels.json is missing.");
                return;
            }

            campaign = BuildCampaign.FromCatalogJson(asset.text);
        }

        private Dictionary<string, int> StarsMap()
        {
            return BuildCampaign.ParseStars(game != null && game.Session != null ? game.Session.BuildStars : string.Empty);
        }

        // ---------- open / close ----------

        public void Open()
        {
            if (Active || game == null || game.World == null) return;
            EnsureCampaign();
            if (campaign == null || campaign.Levels.Count == 0) return;
            Active = true;
            screenOpenSetup();
            ShowLevelSelect();
        }

        private void screenOpenSetup()
        {
            if (game.Hud != null) game.Hud.SetVisible(false);
            SetTumbleWorldVisible(false);
            SaveCamera();
            ApplyBuildCamera();
            ui = new UiFactory(transform, 80);
            if (stage == null) stage = new BuildStage();
            stage.Initialize(game);
            buildSpeed = 0;
            GreyboxWorldBuilder.SetRoccoOutfit(game.World, "builder");
        }

        public void Close()
        {
            if (!Active) return;
            StopAllCoroutines();
            Active = false;
            Busy = false;
            ScreenState = "closed";
            DestroyUiRefs();
            if (stage != null) stage.Clear();
            if (ui != null && ui.Canvas != null) Destroy(ui.Canvas.gameObject);
            ui = null;
            if (game != null && game.World != null) GreyboxWorldBuilder.SetRoccoOutfit(game.World, GreyboxWorldBuilder.OutfitForWorld(game.World.themeWorldIndex));
            RestoreCamera();
            SetTumbleWorldVisible(true);
            if (game.Hud != null)
            {
                game.Hud.SetVisible(true);
                if (game.Hud.Controller != null) game.Hud.Controller.NotifyResetView();
            }

            if (game != null) game.SaveNow();
        }

        private void DestroyUiRefs()
        {
            selectRoot = null;
            hudRoot = null;
            overlayRoot = null;
            slotLayer = null;
            trayRoot = null;
            titleText = null;
            statusText = null;
            toastText = null;
            selectedText = null;
            toppleButton = null;
            autoButton = null;
            clearButton = null;
            skipButton = null;
            slotButtons.Clear();
            chipButtons.Clear();
            levelButtons.Clear();
            currentLevel = null;
            placements.Clear();
            selectedStone = null;
            LastResult = null;
        }

        private void SaveCamera()
        {
            var cam = game.MainCamera;
            if (cam == null) return;
            savedCamPosition = cam.transform.position;
            savedCamRotation = cam.transform.rotation;
            savedCamFov = cam.fieldOfView;
            savedRigEnabled = game.Rig != null && game.Rig.enabled;
            if (game.Rig != null) game.Rig.enabled = false;
            cameraSaved = true;
        }

        private void RestoreCamera()
        {
            if (!cameraSaved) return;
            var cam = game.MainCamera;
            if (cam != null)
            {
                cam.transform.position = savedCamPosition;
                cam.transform.rotation = savedCamRotation;
                cam.fieldOfView = savedCamFov;
            }

            if (game.Rig != null)
            {
                game.Rig.enabled = savedRigEnabled;
                game.Rig.SetShot(CameraShot.Home);
            }

            cameraSaved = false;
        }

        private void ApplyBuildCamera()
        {
            var cam = game.MainCamera;
            if (cam == null) return;
            cam.fieldOfView = 54f;
            if (currentLevel == null || currentLevel.Nodes.Count == 0)
            {
                var far = new Vector3(0.62f, 6.4f, -6.6f);
                cam.transform.position = far;
                cam.transform.rotation = Quaternion.LookRotation(new Vector3(0.62f, 0.7f, 0.55f) - far);
                return;
            }

            // Frame this level's own board: a steep, close view keeps every slot apart on screen
            // and leaves the top bar and the stone tray clear.
            var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
            var max = new Vector3(float.MinValue, 0f, float.MinValue);
            foreach (var node in currentLevel.Nodes)
            {
                var p = BuildStage.NodeWorld(currentLevel, node);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }

            var centerX = (min.x + max.x) * 0.5f;
            var centerZ = (min.z + max.z) * 0.5f;
            var distance = Mathf.Max(7.2f, Mathf.Max((max.z - min.z) * 1.15f + 2.8f, (max.x - min.x) * 1.7f + 5f));
            var target = new Vector3(centerX, 0.4f, centerZ - 0.5f);
            var pos = target + new Vector3(0f, 0.743f, -0.669f) * distance;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(target - pos);
        }

        private void SetTumbleWorldVisible(bool visible)
        {
            if (game == null || game.World == null) return;
            for (var i = 0; i < game.World.dominoes.Count; i++)
            {
                if (game.World.dominoes[i].pivot != null) game.World.dominoes[i].pivot.gameObject.SetActive(visible);
            }

            for (var i = 0; i < game.World.rivals.Count; i++)
            {
                if (game.World.rivals[i].root != null) game.World.rivals[i].root.SetActive(visible);
            }

            if (game.World.cardVisual != null) game.World.cardVisual.SetActive(false);
            if (game.World.beacon != null) game.World.beacon.SetActive(false);
            if (game.World.playerShieldRing != null) game.World.playerShieldRing.SetActive(visible && game.Session != null && game.Session.Shields > 0);
            if (game.World.candyProps != null) game.World.candyProps.SetActive(visible && game.World.themeWorldIndex == 1);
        }

        // ---------- level select ----------

        private void ClearScreen()
        {
            if (selectRoot != null) Destroy(selectRoot.gameObject);
            if (hudRoot != null) Destroy(hudRoot.gameObject);
            if (overlayRoot != null) Destroy(overlayRoot.gameObject);
            if (slotLayer != null) Destroy(slotLayer.gameObject);
            selectRoot = null;
            hudRoot = null;
            overlayRoot = null;
            slotLayer = null;
            trayRoot = null;
            slotButtons.Clear();
            chipButtons.Clear();
            levelButtons.Clear();
            codexRoot = null;
            speedButton = null;
            titleText = null;
            statusText = null;
            toastText = null;
            selectedText = null;
            toppleButton = null;
            autoButton = null;
            clearButton = null;
            skipButton = null;
        }

        private void ShowLevelSelect()
        {
            if (!Active || ui == null) return;
            StopAllCoroutines();
            Busy = false;
            ScreenState = "levels";
            currentLevel = null;
            placements.Clear();
            stage.ShowLevel(null, game.World.root);
            ClearScreen();
            ApplyBuildCamera();

            selectRoot = UiFactory.CreateRect("BuildLevelSelect", ui.SafeRoot);
            UiFactory.Stretch(selectRoot);
            var dim = UiFactory.Solid(selectRoot, "Dim", new Color(0.07f, 0.03f, 0.13f, 0.55f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            var panel = UiFactory.FramedPanel(selectRoot, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 34, 8);
            var panelRect = (RectTransform)panel.transform.parent;
            panelRect.anchorMin = new Vector2(0.03f, 0.04f);
            panelRect.anchorMax = new Vector2(0.97f, 0.96f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            var stars = StarsMap();
            var title = UiFactory.TitleLabel(panel.transform, "Title", "BUILD & TOPPLE", 40, UiTheme.Text, TextAnchor.MiddleLeft);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(32f, -96f);
            title.rectTransform.offsetMax = new Vector2(-250f, -16f);
            var subtitle = UiFactory.Label(panel.transform, "Subtitle", "Build a guided domino run, commit once, watch the server-style timeline topple.  Total stars: " + campaign.TotalStars(stars) + "/180", 22, UiTheme.Muted, TextAnchor.MiddleLeft, true);
            UiFactory.Anchor(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            subtitle.rectTransform.offsetMin = new Vector2(32f, -138f);
            subtitle.rectTransform.offsetMax = new Vector2(-250f, -98f);
            var codexButton = UiFactory.Button(panel.transform, "Codex", "STONE CODEX", UiTheme.Teal, Color.white, ShowCodex, 21);
            UiFactory.Anchor(codexButton.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            codexButton.GetComponent<RectTransform>().sizeDelta = new Vector2(200f, 76f);
            codexButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-136f, -26f);

            var close = UiFactory.CircleButton(panel.transform, "Close", UiTheme.Rose, UiTheme.Gold, Close);
            UiFactory.Anchor(close.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(104f, 104f);
            close.GetComponent<RectTransform>().anchoredPosition = new Vector2(-18f, -14f);
            var closeIcon = UiFactory.Icon(close.transform, "Icon", "close", Color.white, 42f);
            UiFactory.Stretch(closeIcon.rectTransform);
            closeIcon.rectTransform.offsetMin = new Vector2(31f, 31f);
            closeIcon.rectTransform.offsetMax = new Vector2(-31f, -31f);
            closeIcon.raycastTarget = false;

            var contentArea = UiFactory.CreateRect("ContentArea", panel.transform);
            UiFactory.Anchor(contentArea, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            contentArea.offsetMin = new Vector2(20f, 20f);
            contentArea.offsetMax = new Vector2(-20f, -152f);
            RectTransform content;
            UiFactory.Scroll(contentArea, "Scroll", out content);

            var hcBuild = AccessibilitySettings.HighContrast;
            var worldTints = new[]
            {
                UiTheme.GreenV3, UiTheme.RoseV3, UiTheme.Amethyst, UiTheme.Azure, UiTheme.RedV3, UiTheme.Royal,
            };
            for (var w = 0; w < BuildCampaign.WorldOrder.Length; w++)
            {
                var worldId = BuildCampaign.WorldOrder[w];
                var worldLevels = campaign.LevelsForWorld(worldId);
                var unlockedWorld = campaign.IsWorldUnlocked(worldId, stars);
                var header = UiFactory.CreateRect("WorldHeader", content);
                UiFactory.PreferredHeight(header.gameObject, 96f);
                var ribbon = UiFactory.Ribbon(header, "WorldRibbon", BuildCampaign.WorldName(worldId).ToUpperInvariant() + (unlockedWorld ? "  \u2022  " + worldLevels.Count + " LEVELS" : "  \u2022  LOCKED"), hcBuild ? null : "ribbon_velvet", 26, hcBuild ? UiTheme.AccentText : UiTheme.CreamHi);
                UiFactory.Stretch(ribbon.rectTransform);
                ribbon.rectTransform.offsetMin = new Vector2(24f, 18f);
                ribbon.rectTransform.offsetMax = new Vector2(-24f, -8f);
                if (!unlockedWorld) ribbon.color = new Color(0.62f, 0.62f, 0.68f, 1f);

                var rowsNeeded = Mathf.Max(1, Mathf.CeilToInt(worldLevels.Count / 5f));
                var trail = UiFactory.CreateRect("Trail" + w, content);
                UiFactory.PreferredHeight(trail.gameObject, rowsNeeded * 232f + 120f); // room for the level names under the last row
                for (var index = 0; index < worldLevels.Count; index++)
                {
                    var level = worldLevels[index];
                    var unlocked = campaign.IsLevelUnlocked(worldId, level.LevelId, stars);
                    var best = BuildCampaign.GetStars(stars, level.LevelId);
                    var captured = level;
                    var rowIndex = index / 5;
                    var within = index % 5;
                    var nodeCenterX = 74f + within * 194f;
                    var rowOffset = (rowsNeeded - 1) * 116f - rowIndex * 232f;
                    var nodeCenterY = rowOffset + (within % 2 == 0 ? -46f : 40f);
                    if (within < 4 && index + 1 < worldLevels.Count)
                    {
                        var nextYOffset = (within + 1) % 2 == 0 ? -46f : 40f;
                        var nextY = rowOffset + nextYOffset;
                        for (var d = 0; d < 4; d++)
                        {
                            var t = (d + 1) / 5f;
                            var x1 = nodeCenterX + 68f;
                            var x2 = nodeCenterX + 194f - 68f;
                            var dot = UiFactory.Panel(trail, "PathDot", hcBuild ? new Color(0.5f, 0.5f, 0.5f, 1f) : new Color(0.55f, 0.40f, 0.22f, 0.40f), 6);
                            dot.sprite = ProceduralTextures.Circle();
                            dot.raycastTarget = false;
                            UiFactory.Anchor(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
                            dot.rectTransform.sizeDelta = new Vector2(12f, 12f);
                            dot.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(x1, x2, t), Mathf.Lerp(nodeCenterY, nextY, t));
                        }
                    }

                    var discColor = unlocked ? (hcBuild ? new Color(0.14f, 0.14f, 0.14f, 1f) : worldTints[w % worldTints.Length]) : (hcBuild ? new Color(0.28f, 0.28f, 0.28f, 1f) : UiTheme.Slate);
                    var button = UiFactory.CircleButton(trail, "Level_" + level.LevelId, discColor, hcBuild ? UiTheme.Accent : UiTheme.Gold, () =>
                    {
                        if (campaign.IsLevelUnlocked(captured.WorldId, captured.LevelId, StarsMap())) StartLevel(captured);
                        else ShowToastSelect("Clear the previous level to unlock this one.");
                    });
                    var rect = button.GetComponent<RectTransform>();
                    UiFactory.Anchor(rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f));
                    rect.sizeDelta = new Vector2(128f, 128f);
                    rect.anchoredPosition = new Vector2(nodeCenterX, nodeCenterY);
                    var num = UiFactory.TitleLabel(rect, "Number", (index + 1).ToString(CultureInfo.InvariantCulture), 44, unlocked ? UiTheme.PrimaryText : UiTheme.CreamLo, TextAnchor.MiddleCenter);
                    UiFactory.Stretch(num.rectTransform);
                    num.rectTransform.offsetMin = new Vector2(0f, 8f);
                    num.rectTransform.offsetMax = Vector2.zero;
                    var starsLabel = UiFactory.Label(rect, "Stars", unlocked ? (best > 0 ? new string('\u2605', best) : "\u2606") : string.Empty, 20, unlocked ? UiTheme.GoldHiV3 : UiTheme.CreamLo, TextAnchor.MiddleCenter, true, true);
                    UiFactory.Stretch(starsLabel.rectTransform);
                    starsLabel.rectTransform.offsetMin = new Vector2(0f, -50f);
                    starsLabel.rectTransform.offsetMax = new Vector2(0f, -24f);
                    var nameLabel = UiFactory.Label(trail, "LevelName", level.DisplayName, 18, UiTheme.Text, TextAnchor.MiddleCenter, true, false);
                    UiFactory.Anchor(nameLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 1f));
                    nameLabel.rectTransform.sizeDelta = new Vector2(176f, 56f);
                    nameLabel.rectTransform.anchoredPosition = new Vector2(nodeCenterX, nodeCenterY - 72f);
                    nameLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
                    nameLabel.verticalOverflow = VerticalWrapMode.Truncate;
                    if (!unlocked)
                    {
                        var lockIcon = UiFactory.Icon(rect, "Lock", "lock", Color.white, 44f);
                        UiFactory.Anchor(lockIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                        lockIcon.rectTransform.anchoredPosition = Vector2.zero;
                        num.gameObject.SetActive(false);
                    }
                    if (!unlocked) UiFactory.SetButtonInteractable(button, false);
                    levelButtons.Add(button);
                }
            }
        }
        private void ShowToastSelect(string message)
        {
            ShowToast(message);
        }

        // ---------- level build screen ----------

        public void OpenLevel(string levelId)
        {
            if (!Active) Open();
            if (!Active) return;
            EnsureCampaign();
            if (campaign == null) return;
            var level = campaign.Find(levelId);
            if (level == null) return;
            StartLevel(level);
        }

        private void StartLevel(BuildLevel level)
        {
            if (!Active || level == null) return;
            StopAllCoroutines();
            Busy = false;
            skipReplay = false;
            LastResult = null;
            currentLevel = level;
            placements.Clear();
            ClearScreen();
            ScreenState = "build";
            stage.ShowLevel(level, game.World.root);
            ApplyBuildCamera();
            selectedStone = FirstAvailableStone();
            BuildHud();
            BuildSlotButtons();
            UpdateUi();
        }

        private string FirstAvailableStone()
        {
            if (currentLevel == null) return null;
            foreach (var stone in BuildStones.All)
            {
                int total;
                if (currentLevel.Inventory.TryGetValue(stone.Id, out total) && total > 0) return stone.Id;
            }

            return null;
        }

        private int UsedCount(string stoneId)
        {
            var count = 0;
            foreach (var pair in placements) if (pair.Value == stoneId) count++;
            return count;
        }

        private int Remaining(string stoneId)
        {
            if (currentLevel == null || stoneId == null) return 0;
            int total;
            if (!currentLevel.Inventory.TryGetValue(stoneId, out total)) return 0;
            return Math.Max(0, total - UsedCount(stoneId));
        }

        private void BuildHud()
        {
            hudRoot = UiFactory.CreateRect("BuildHud", ui.HudLayer);
            UiFactory.Stretch(hudRoot);

            // Top bar.
            var topBar = AccessibilitySettings.HighContrast
                ? UiFactory.FramedPanel(hudRoot, "TopBar", UiTheme.TopBarFill, UiTheme.PanelFrame, 30, 6)
                : UiFactory.GlassPanel(hudRoot, "TopBar", 30, new Color(0.165f, 0.082f, 0.33f, 0.97f), new Color(1f, 0.77f, 0.24f, 0.75f));
            var topRect = (RectTransform)topBar.transform.parent;
            UiFactory.Anchor(topRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            topRect.offsetMin = new Vector2(16f, -178f);
            topRect.offsetMax = new Vector2(-16f, -12f);
            var back = UiFactory.Button(topBar.transform, "Back", "LEVELS", UiTheme.Button, UiTheme.ButtonText, BackToLevels, 22);
            UiFactory.Anchor(back.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            back.GetComponent<RectTransform>().sizeDelta = new Vector2(150f, 82f);
            back.GetComponent<RectTransform>().anchoredPosition = new Vector2(14f, 0f);
            titleText = UiFactory.TitleLabel(topBar.transform, "Title", currentLevel.DisplayName, 32, Color.white, TextAnchor.MiddleLeft);
            UiFactory.Anchor(titleText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            titleText.rectTransform.offsetMin = new Vector2(180f, 44f);
            titleText.rectTransform.offsetMax = new Vector2(-200f, -8f);
            statusText = UiFactory.Label(topBar.transform, "Status", "", 23, new Color(1f, 0.92f, 0.7f, 1f), TextAnchor.MiddleLeft, true);
            UiFactory.Anchor(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
            statusText.rectTransform.offsetMin = new Vector2(182f, 10f);
            statusText.rectTransform.offsetMax = new Vector2(-200f, -56f);
            skipButton = UiFactory.Button(topBar.transform, "Skip", "SKIP", UiTheme.Pink, Color.white, OnSkip, 24);
            UiFactory.Anchor(skipButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            skipButton.GetComponent<RectTransform>().sizeDelta = new Vector2(140f, 82f);
            skipButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-14f, 0f);
            skipButton.gameObject.SetActive(false);
            speedButton = UiFactory.Button(topBar.transform, "Speed", SpeedLabel(), UiTheme.Teal, Color.white, OnCycleSpeed, 21);
            UiFactory.Anchor(speedButton.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));
            speedButton.GetComponent<RectTransform>().sizeDelta = new Vector2(148f, 82f);
            speedButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-162f, 0f);
            statusText.rectTransform.offsetMax = new Vector2(-320f, -56f);
            titleText.rectTransform.offsetMax = new Vector2(-320f, -8f);

            // Goals strip.
            var goalsPanel = UiFactory.FramedPanel(hudRoot, "Goals", UiTheme.InfoFill, UiTheme.InfoBorder, 22, 4);
            var goalsRect = (RectTransform)goalsPanel.transform.parent;
            UiFactory.Anchor(goalsRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            goalsRect.offsetMin = new Vector2(24f, -238f);
            goalsRect.offsetMax = new Vector2(-24f, -188f);
            var goalText = UiFactory.Label(goalsPanel.transform, "GoalText", GoalsLine(currentLevel), 23, UiTheme.Text, TextAnchor.MiddleCenter, true);
            UiFactory.Stretch(goalText.rectTransform);
            goalText.rectTransform.offsetMin = new Vector2(14f, 2f);
            goalText.rectTransform.offsetMax = new Vector2(-14f, -2f);

            // Toast.
            toastText = UiFactory.Label(hudRoot, "Toast", "", 25, Color.white, TextAnchor.MiddleCenter, true, true);
            UiFactory.Anchor(toastText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            toastText.rectTransform.offsetMin = new Vector2(24f, -304f);
            toastText.rectTransform.offsetMax = new Vector2(-24f, -246f);
            toastText.gameObject.SetActive(false);

            // Stone tray.
            trayRoot = UiFactory.CreateRect("Tray", hudRoot);
            UiFactory.Stretch(trayRoot);
            var trayPanel = UiFactory.FramedPanel(trayRoot, "TrayPanel", UiTheme.Panel, UiTheme.PanelFrame, 28, 6);
            var trayRect = (RectTransform)trayPanel.transform.parent;
            UiFactory.Anchor(trayRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            trayRect.offsetMin = new Vector2(14f, 218f);
            trayRect.offsetMax = new Vector2(-14f, 386f);
            var trayHeader = UiFactory.Label(trayPanel.transform, "TrayLabel", "STONES", 20, UiTheme.Muted, TextAnchor.UpperLeft, true);
            UiFactory.Anchor(trayHeader.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            trayHeader.rectTransform.offsetMin = new Vector2(24f, -34f);
            trayHeader.rectTransform.offsetMax = new Vector2(-24f, -6f);
            selectedText = UiFactory.Label(trayPanel.transform, "Selected", "", 21, UiTheme.Text, TextAnchor.UpperRight, true);
            UiFactory.Anchor(selectedText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            selectedText.rectTransform.offsetMin = new Vector2(300f, -34f);
            selectedText.rectTransform.offsetMax = new Vector2(-24f, -6f);

            var stones = new List<string>();
            foreach (var stone in BuildStones.All)
            {
                int total;
                if (currentLevel.Inventory.TryGetValue(stone.Id, out total) && total > 0) stones.Add(stone.Id);
            }

            var chipWidth = Mathf.Min(148f, (980f - (stones.Count - 1) * 8f) / Mathf.Max(1, stones.Count));
            for (var i = 0; i < stones.Count; i++)
            {
                var stoneId = stones[i];
                var button = UiFactory.Button(trayPanel.transform, "Chip_" + stoneId, "", BuildStage.StoneColor(stoneId), BuildStage.StoneTextColor(stoneId), () => SelectStone(stoneId), 21);
                UiFactory.Anchor(button.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
                button.GetComponent<RectTransform>().sizeDelta = new Vector2(chipWidth, 112f);
                button.GetComponent<RectTransform>().anchoredPosition = new Vector2(20f + i * (chipWidth + 8f), 18f);
                chipButtons[stoneId] = button;
            }

            // Action bar.
            var actionBar = UiFactory.CreateRect("Actions", hudRoot);
            UiFactory.Anchor(actionBar, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            actionBar.offsetMin = new Vector2(14f, 36f);
            actionBar.offsetMax = new Vector2(-14f, 200f);
            clearButton = UiFactory.Button(actionBar, "Clear", "CLEAR", UiTheme.Button, UiTheme.ButtonText, OnClear, 26);
            UiFactory.Anchor(clearButton.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            clearButton.GetComponent<RectTransform>().sizeDelta = new Vector2(168f, 124f);
            clearButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 0f);
            autoButton = UiFactory.Button(actionBar, "Auto", "AUTO", UiTheme.Teal, Color.white, OnAuto, 26);
            UiFactory.Anchor(autoButton.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            autoButton.GetComponent<RectTransform>().sizeDelta = new Vector2(168f, 124f);
            autoButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(180f, 0f);
            toppleButton = UiFactory.Button(actionBar, "Topple", "TOPPLE!", UiTheme.ButtonPrimary, UiTheme.PrimaryText, OnTopple, 40, true);
            UiFactory.Anchor(toppleButton.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f));
            toppleButton.GetComponent<RectTransform>().offsetMin = new Vector2(360f, -62f);
            toppleButton.GetComponent<RectTransform>().offsetMax = new Vector2(0f, 62f);
        }

        private static string GoalsLine(BuildLevel level)
        {
            var parts = new List<string>();
            var ordered = new List<BuildStarGoal>(level.Goals);
            ordered.Sort((a, b) => a.Stars.CompareTo(b.Stars));
            foreach (var goal in ordered)
            {
                string text;
                if (goal.Kind == BuildGoalKinds.ToppleAll) text = "topple all";
                else if (goal.Kind == BuildGoalKinds.ScoreAtLeast) text = goal.Target + " score";
                else if (goal.Kind == BuildGoalKinds.GemsAtLeast) text = goal.Target + " gem" + (goal.Target == 1 ? string.Empty : "s");
                else text = goal.Kind;
                parts.Add(goal.Stars + "-star: " + text);
            }

            return "Goals  -  " + string.Join("   |   ", parts.ToArray());
        }

        private void BuildSlotButtons()
        {
            slotLayer = UiFactory.CreateRect("Slots", ui.WorldLayer);
            UiFactory.Stretch(slotLayer);
            slotButtons.Clear();
            if (currentLevel == null) return;
            foreach (var edge in currentLevel.Edges)
            {
                var slot = edge.Slot;
                var button = UiFactory.Button(slotLayer, "Slot_" + slot, "+", UiTheme.Gold, UiTheme.AccentText, () => OnSlotClicked(slot), 19);
                var rect = button.GetComponent<RectTransform>();
                UiFactory.Anchor(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                rect.sizeDelta = new Vector2(128f, 80f);
                slotButtons[slot] = button;
            }
        }

        private void UpdateSlotLabels()
        {
            if (currentLevel == null) return;
            foreach (var pair in slotButtons)
            {
                var slot = pair.Key;
                var button = pair.Value;
                if (button == null) continue;
                var edge = currentLevel.FindEdge(slot);
                if (edge == null) continue;
                string placedStone;
                string label;
                Color fill;
                Color text;
                if (placements.TryGetValue(slot, out placedStone))
                {
                    label = BuildStage.ShortName(placedStone);
                    fill = BuildStage.StoneColor(placedStone);
                    text = BuildStage.StoneTextColor(placedStone);
                }
                else
                {
                    label = "+ " + BuildStage.SlotTag(currentLevel, edge);
                    var special = edge.Gate || edge.Hazard || edge.Branch || currentLevel.IsGemSlot(slot);
                    fill = special ? new Color(0.32f, 0.26f, 0.6f, 0.92f) : new Color(1f, 0.97f, 0.88f, 0.92f);
                    text = special ? Color.white : UiTheme.Text;
                }

                UiFactory.SetButtonLabel(button, label);
                StyleButton(button, fill, text);
            }
        }

        public static void StyleButton(Button button, Color fill, Color text)
        {
            if (button == null) return;
            var style = button.GetComponent<UiButtonFill>();
            if (style == null) style = button.gameObject.AddComponent<UiButtonFill>();
            style.Capture(button.targetGraphic as Image, button.GetComponentInChildren<Text>());
            style.Recolor(fill, text);
        }

        private void SelectStone(string stoneId)
        {
            if (Busy || Remaining(stoneId) <= 0) return;
            selectedStone = stoneId;
            if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
            UpdateUi();
        }

        public bool TryPlace(int slot, string stoneId)
        {
            if (Busy || currentLevel == null) return false;
            if (currentLevel.FindEdge(slot) == null) return false;
            if (placements.ContainsKey(slot)) return false;
            if (placements.Count >= currentLevel.StoneBudget) return false;
            if (Remaining(stoneId) <= 0) return false;
            placements[slot] = stoneId;
            stage.PlaceStone(slot, stoneId);
            if (Remaining(selectedStone) <= 0)
            {
                var next = FirstAvailableStone();
                if (next != null && Remaining(next) > 0) selectedStone = next;
            }

            UpdateUi();
            return true;
        }

        public bool RemoveAt(int slot)
        {
            if (Busy || currentLevel == null || !placements.ContainsKey(slot)) return false;
            placements.Remove(slot);
            stage.RemoveStone(slot);
            UpdateUi();
            return true;
        }

        private void OnSlotClicked(int slot)
        {
            if (Busy || currentLevel == null) return;
            if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
            if (placements.ContainsKey(slot))
            {
                RemoveAt(slot);
                return;
            }

            if (placements.Count >= currentLevel.StoneBudget)
            {
                ShowToast("Stone budget reached - remove a stone before placing another.");
                return;
            }

            if (selectedStone == null || Remaining(selectedStone) <= 0)
            {
                selectedStone = FirstAvailableStone();
                if (selectedStone == null || Remaining(selectedStone) <= 0)
                {
                    ShowToast("No stones left in the inventory.");
                    return;
                }
            }

            TryPlace(slot, selectedStone);
        }

        public void AutoPlace()
        {
            if (Busy || currentLevel == null) return;
            OnAuto();
        }

        private void OnAuto()
        {
            if (Busy || currentLevel == null) return;
            foreach (var pair in new List<KeyValuePair<int, string>>(placements)) stage.RemoveStone(pair.Key);
            placements.Clear();
            var plan = BuildAutoPlanner.Plan(currentLevel);
            foreach (var placement in plan)
            {
                placements[placement.Slot] = placement.StoneId;
                stage.PlaceStone(placement.Slot, placement.StoneId);
            }

            selectedStone = FirstAvailableStone();
            ShowToast("Auto plan placed - tap TOPPLE to commit.");
            UpdateUi();
        }

        private void OnClear()
        {
            if (Busy || currentLevel == null) return;
            foreach (var pair in new List<KeyValuePair<int, string>>(placements)) stage.RemoveStone(pair.Key);
            placements.Clear();
            UpdateUi();
        }

        private void UpdateUi()
        {
            if (currentLevel == null) return;
            if (titleText != null) UiFactory.SetText(titleText, currentLevel.DisplayName + "  -  " + BuildCampaign.WorldName(currentLevel.WorldId));
            if (statusText != null)
            {
                if (Busy && LastResult != null) UiFactory.SetText(statusText, "Score " + LastResult.Score + "  -  Gems " + LastResult.Gems);
                else UiFactory.SetText(statusText, "Placed " + placements.Count + "/" + currentLevel.StoneBudget + "  -  Gems on board " + currentLevel.GemSlots.Count);
            }

            if (selectedText != null) UiFactory.SetText(selectedText, selectedStone != null ? "Selected: " + BuildStage.ShortName(selectedStone) + "  -  tap a slot" : "No stones left");
            foreach (var pair in chipButtons)
            {
                var stone = pair.Key;
                var button = pair.Value;
                if (button == null) continue;
                var count = Remaining(stone);
                var selected = stone == selectedStone;
                UiFactory.SetButtonLabel(button, BuildStage.ShortName(stone) + "\nx" + count);
                StyleButton(button, BuildStage.StoneColor(stone), BuildStage.StoneTextColor(stone));
                button.transform.localScale = selected ? Vector3.one * 1.06f : Vector3.one;
                var graphic = button.targetGraphic as Image;
                if (graphic != null)
                {
                    var c = graphic.color;
                    c.a = count > 0 ? 1f : 0.45f;
                    graphic.color = c;
                }
            }

            if (toppleButton != null) UiFactory.SetButtonInteractable(toppleButton, !Busy && placements.Count > 0);
            if (autoButton != null) UiFactory.SetButtonInteractable(autoButton, !Busy);
            if (clearButton != null) UiFactory.SetButtonInteractable(clearButton, !Busy && placements.Count > 0);
            if (skipButton != null) skipButton.gameObject.SetActive(Busy);
            UpdateSlotLabels();
        }

        private void ShowToast(string message)
        {
            if (toastText == null) return;
            toastText.text = message;
            toastText.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 3f;
        }

        // ---------- topple ----------

        public void Topple()
        {
            if (Busy || currentLevel == null || placements.Count == 0) return;
            var list = new List<BuildPlacement>();
            foreach (var pair in placements)
            {
                var edge = currentLevel.FindEdge(pair.Key);
                list.Add(new BuildPlacement(pair.Key, pair.Value, edge != null && edge.Branch ? BuildPlacement.Branch : BuildPlacement.Forward));
            }

            runCounter++;
            var seed = "seed-build-" + runCounter.ToString(CultureInfo.InvariantCulture);
            LastResult = BuildSolver.Resolve(currentLevel, list, seed, "run-" + runCounter.ToString(CultureInfo.InvariantCulture));
            if (!LastResult.Validation.IsValid || LastResult.Status == BuildToppleResult.RejectedStatus)
            {
                ShowToast("Invalid build: " + (LastResult.Validation.Errors.Count > 0 ? LastResult.Validation.Errors[0].Code : "rejected"));
                return;
            }

            Busy = true;
            skipReplay = false;
            ScreenState = "toppling";
            UpdateUi();
            StartCoroutine(ToppleRoutine(LastResult));
        }

        private void OnTopple()
        {
            Topple();
        }

        private void OnSkip()
        {
            if (Busy) skipReplay = true;
        }

        private VfxDirector ActiveVfx()
        {
            return game != null && game.Director != null ? game.Director.GetComponent<VfxDirector>() : null;
        }

        private static Color VfxColor(string stoneId)
        {
            if (stoneId == BuildStones.Gem || stoneId == BuildStones.Wild) return VfxPools.Cyan;
            if (stoneId == BuildStones.Fire) return new Color(1f, 0.55f, 0.2f, 1f);
            if (stoneId == BuildStones.Shield) return VfxPools.Green;
            if (stoneId == BuildStones.Mystery) return VfxPools.Pink;
            return VfxPools.Gold;
        }

        private static string ClackMaterial(string stoneId)
        {
            if (stoneId == BuildStones.Heavy) return "stone";
            if (stoneId == BuildStones.Bouncer || stoneId == BuildStones.Mystery || stoneId == BuildStones.Fire) return "candy";
            return "wood";
        }

        private IEnumerator ToppleRoutine(BuildToppleResult result)
        {
            var vfx = ActiveVfx();
            var audio = game != null ? game.AudioDirector : null;
            var speedFactor = buildSpeed == 1 ? 2f : 1f;
            if (buildSpeed == 2) skipReplay = true;
            var events = new List<BuildTimelineEvent>(result.Events);
            events.Sort((a, b) =>
            {
                var cmp = a.TimeMs.CompareTo(b.TimeMs);
                return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
            });
            var previousTime = 0;
            var runningScore = 0;
            var runningGems = 0;
            var toppling = new HashSet<int>();
            var scoreEvents = 0;
            foreach (var ev in events)
            {
                var deltaMs = Mathf.Clamp(ev.TimeMs - previousTime, 0, 600);
                if (!skipReplay && deltaMs > 0)
                {
                    var remaining = deltaMs / 1000f / speedFactor;
                    while (remaining > 0f && !skipReplay)
                    {
                        var step = Mathf.Min(remaining, 0.03f);
                        remaining -= step;
                        yield return new WaitForSeconds(step);
                    }
                }

                previousTime = Mathf.Max(previousTime, ev.TimeMs);
                var edge = currentLevel.FindEdge(ev.Slot);
                var pos = edge != null ? BuildStage.SlotWorld(currentLevel, edge) : new Vector3(0f, 0.5f, 1f);
                var effect = ev.Effect ?? string.Empty;
                if (effect.StartsWith("ability:", StringComparison.Ordinal))
                {
                    var stoneId = effect.Substring("ability:".Length);
                    var slotEdge = edge;
                    var impulse = ev.Impulse;
                    if (slotEdge != null && !toppling.Contains(ev.Slot))
                    {
                        toppling.Add(ev.Slot);
                        if (skipReplay) stage.ToppleInstant(ev.Slot);
                        else StartCoroutine(stage.ToppleSlot(ev.Slot, impulse));
                    }

                    if (audio != null)
                    {
                        if (stoneId == BuildStones.Gem)
                        {
                            audio.PlayCoin();
                        }
                        else if (stoneId == BuildStones.Chain)
                        {
                            audio.PlayCard();
                        }
                        else if (stoneId == BuildStones.Shield)
                        {
                            audio.PlayShield();
                        }
                        else
                        {
                            audio.PlayClack(scoreEvents, ClackMaterial(stoneId));
                        }
                    }

                    if (vfx != null && !skipReplay)
                    {
                        vfx.DominoDust(pos, ClackMaterial(stoneId));
                        if (stoneId == BuildStones.Gold && ev.ScoreDelta > 0) vfx.FloatingText("+" + ev.ScoreDelta, pos + Vector3.up * 1.3f, VfxPools.Gold, 0.85f);
                    }

                    if (vfx != null && !skipReplay && stoneId != BuildStones.Gold)
                    {
                        vfx.SparkleBurst(pos + Vector3.up * 0.8f, VfxColor(stoneId), 8, 1.6f);
                        if (stoneId == BuildStones.Gem || stoneId == BuildStones.Mystery || stoneId == BuildStones.Wild)
                        {
                            vfx.FloatingText(stoneId == BuildStones.Gem ? "GEM +15" : BuildStage.ShortName(stoneId) + "!", pos + Vector3.up * 1.4f, VfxColor(stoneId), 0.9f);
                        }
                    }

                    if (slotEdge != null && currentLevel.IsGemSlot(ev.Slot) && stage.HasGem(ev.Slot))
                    {
                        stage.GemCollect(ev.Slot);
                        runningGems++;
                        if (audio != null) audio.PlayCoin();
                        if (vfx != null && !skipReplay) vfx.FloatingText("+20 GEM", pos + Vector3.up * 1.8f, VfxPools.Cyan, 1f);
                    }

                    if (stoneId == BuildStones.Gem) runningGems++;
                    if (stoneId == BuildStones.Mystery) runningGems++;
                }
                else if (effect == BuildSolver.FireEffect)
                {
                    if (audio != null) audio.PlayClack(scoreEvents, "candy");
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.2f, 1f), false);
                        vfx.FloatingText("+8", pos + Vector3.up * 1.2f, VfxPools.Gold, 0.85f);
                    }
                }
                else if (effect == "fire-burst")
                {
                    if (audio != null) audio.PlayUpgrade();
                    if (vfx != null && !skipReplay) vfx.ImpactBurst(pos + Vector3.up * 0.5f, new Color(1f, 0.55f, 0.2f, 1f), true);
                }
                else if (effect == BuildSolver.ChainEffect)
                {
                    if (audio != null) audio.PlayCard();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ChargeSparkles(pos + Vector3.up * 0.7f);
                        vfx.FloatingText("+6", pos + Vector3.up * 1.3f, VfxPools.Cyan, 0.85f);
                    }
                }
                else if (effect == BuildSolver.BridgeEffect)
                {
                    if (audio != null) audio.PlayUpgrade();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.3f, VfxPools.Cyan, true);
                        vfx.FloatingText("BRIDGE +5", pos + Vector3.up * 1.3f, VfxPools.Cyan, 0.95f);
                    }
                }
                else if (effect == BuildSolver.KeyEffect)
                {
                    if (audio != null) audio.PlayCard();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.4f, VfxPools.Gold, false);
                        vfx.FloatingText("UNLOCK +2", pos + Vector3.up * 1.3f, VfxPools.Gold, 0.85f);
                    }
                }
                else if (effect == BuildSolver.ShieldEffect)
                {
                    if (audio != null) audio.PlayShield();
                    if (vfx != null && !skipReplay) vfx.ImpactBurst(pos + Vector3.up * 0.4f, VfxPools.Green, false);
                }
                else if (effect == BuildSolver.MysteryScoreEffect || effect == BuildSolver.MysteryGemEffect)
                {
                    if (audio != null) audio.PlayCard();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.SparkleBurst(pos + Vector3.up * 0.7f, VfxPools.Pink, 12, 2.0f);
                        vfx.FloatingText("MYSTERY +" + ev.ScoreDelta, pos + Vector3.up * 1.5f, VfxPools.Pink, 1f);
                    }

                    if (effect == BuildSolver.MysteryGemEffect) runningGems++;
                }

                if (ev.ScoreDelta > 0)
                {
                    runningScore += ev.ScoreDelta;
                    scoreEvents++;
                    if (statusText != null) UiFactory.SetText(statusText, "Score " + runningScore + "  -  Gems " + runningGems + " (toppling...)");
                }
            }

            if (!skipReplay) yield return new WaitForSeconds(0.45f / speedFactor);
            yield return null;
            if (audio != null)
            {
                if (result.IsSuccess) audio.PlayJackpot();
                else audio.PlayError();
            }

            if (result.IsSuccess && vfx != null && !skipReplay)
            {
                vfx.Celebrate(new Vector3(0.62f, 1.2f, 0.4f), "jackpot");
                vfx.Flash(new Color(1f, 0.95f, 0.75f, 1f), 0.28f, 0.3f);
                if (game != null) game.PlayHudCelebration(result.Stars >= 3);
            }

            // Persist best stars.
            if (game != null && game.Session != null)
            {
                var updated = BuildCampaign.MergeBest(StarsMap(), currentLevel.LevelId, result.Stars);
                game.Session.SetBuildStars(BuildCampaign.EncodeStars(updated));
                game.SaveNow();
            }

            Busy = false;
            ShowResult(result);
        }

        private string SpeedLabel()
        {
            return buildSpeed == 0 ? "SPEED x1" : (buildSpeed == 1 ? "SPEED x2" : "INSTANT");
        }

        private void OnCycleSpeed()
        {
            buildSpeed = (buildSpeed + 1) % 3;
            if (buildSpeed == 2 && Busy) skipReplay = true;
            if (speedButton != null) UiFactory.SetButtonLabel(speedButton, SpeedLabel());
        }

        private static string StoneDisplayName(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold: return "Gold";
                case BuildStones.Gem: return "Gem";
                case BuildStones.Wild: return "Wild";
                case BuildStones.Fire: return "Fire";
                case BuildStones.Chain: return "Chain";
                case BuildStones.Key: return "Key";
                case BuildStones.Shield: return "Shield";
                case BuildStones.Heavy: return "Heavy";
                case BuildStones.Bouncer: return "Bouncer";
                case BuildStones.Mystery: return "Mystery";
                default: return stoneId;
            }
        }

        private static string SlotTagLong(BuildLevel level, BuildEdge edge)
        {
            if (edge == null) return "slot";
            if (edge.Gate) return "gate (needs a stored Key)";
            if (edge.Hazard) return "hazard (needs a stored Shield)";
            if (edge.Branch) return "branch (taken after a Bouncer)";
            if (level != null && level.IsGemSlot(edge.Slot)) return "gem slot (+1 gem when toppled)";
            return "path slot";
        }

        private void ShowCodex()
        {
            if (ui == null) return;
            if (codexRoot != null) Destroy(codexRoot.gameObject);
            codexRoot = UiFactory.CreateRect("StoneCodex", ui.SafeRoot);
            UiFactory.Stretch(codexRoot);
            var dim = UiFactory.Solid(codexRoot, "Dim", UiTheme.Backdrop);
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var panel = UiFactory.FramedPanel(codexRoot, "Panel", UiTheme.Panel, UiTheme.PanelFrame, 34, 8);
            var panelRect = (RectTransform)panel.transform.parent;
            panelRect.anchorMin = new Vector2(0.05f, 0.07f);
            panelRect.anchorMax = new Vector2(0.95f, 0.93f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            var title = UiFactory.TitleLabel(panel.transform, "Title", "STONE CODEX", 36, UiTheme.Text, TextAnchor.MiddleLeft);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(32f, -92f);
            title.rectTransform.offsetMax = new Vector2(-140f, -18f);
            var close = UiFactory.CircleButton(panel.transform, "Close", UiTheme.Rose, UiTheme.Gold, CloseCodex);
            UiFactory.Anchor(close.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(96f, 96f);
            close.GetComponent<RectTransform>().anchoredPosition = new Vector2(-16f, -12f);
            var closeIcon = UiFactory.Icon(close.transform, "Icon", "close", Color.white, 40f);
            UiFactory.Stretch(closeIcon.rectTransform);
            closeIcon.rectTransform.offsetMin = new Vector2(28f, 28f);
            closeIcon.rectTransform.offsetMax = new Vector2(-28f, -28f);
            closeIcon.raycastTarget = false;

            var contentArea = UiFactory.CreateRect("ContentArea", panel.transform);
            UiFactory.Anchor(contentArea, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            contentArea.offsetMin = new Vector2(20f, 20f);
            contentArea.offsetMax = new Vector2(-20f, -112f);
            RectTransform content;
            UiFactory.Scroll(contentArea, "Scroll", out content);
            foreach (var stone in BuildStones.All)
            {
                var rowFill = UiFactory.Card(content, "Stone_" + stone.Id, 22);
                var row = (RectTransform)rowFill.transform.parent;
                UiFactory.PreferredHeight(row.gameObject, 112f);
                var badge = UiFactory.Panel(row.transform, "Badge", BuildStage.StoneColor(stone.Id), 18);
                UiFactory.Anchor(badge.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
                badge.rectTransform.sizeDelta = new Vector2(100f, 82f);
                badge.rectTransform.anchoredPosition = new Vector2(14f, 0f);
                var badgeLabel = UiFactory.Label(badge.transform, "Label", BuildStage.ShortName(stone.Id), 19, BuildStage.StoneTextColor(stone.Id), TextAnchor.MiddleCenter, true, true);
                UiFactory.Stretch(badgeLabel.rectTransform);
                var text = UiFactory.Label(row.transform, "Text", StoneDisplayName(stone.Id) + "  -  " + stone.BuildRole + "  -  " + stone.ToppleEffect, 23, UiTheme.Text, TextAnchor.MiddleLeft, true);
                UiFactory.Anchor(text.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f));
                text.rectTransform.offsetMin = new Vector2(130f, 4f);
                text.rectTransform.offsetMax = new Vector2(-16f, -4f);
            }

            var foot = UiFactory.Label(panel.transform, "Foot", "Every stone has its own 3D shape, colour and emblem - readable in greyscale. Slot pads show gates, hazards, branches and gem slots.", 21, UiTheme.Muted, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(foot.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            foot.rectTransform.offsetMin = new Vector2(24f, 14f);
            foot.rectTransform.offsetMax = new Vector2(-24f, 52f);
        }

        public void OpenCodex()
        {
            ShowCodex();
        }

        private void CloseCodex()
        {
            if (codexRoot != null)
            {
                Destroy(codexRoot.gameObject);
                codexRoot = null;
            }
        }

        private void ShowResult(BuildToppleResult result)
        {
            ScreenState = "result";
            if (overlayRoot != null) Destroy(overlayRoot.gameObject);
            overlayRoot = UiFactory.CreateRect("BuildResult", ui.ModalLayer);
            UiFactory.Stretch(overlayRoot);
            var dim = UiFactory.Solid(overlayRoot, "Dim", UiTheme.Backdrop);
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var panel = UiFactory.FramedPanel(overlayRoot, "ResultPanel", UiTheme.Panel, UiTheme.PanelFrame, 34, 8);
            var panelRect = (RectTransform)panel.transform.parent;
            UiFactory.Anchor(panelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panelRect.sizeDelta = new Vector2(880f, 820f);
            UiMotion.Pop(panelRect, 0.84f, 0.3f);
            var celebrate = UiFactory.Icon(panelRect, "Celebrate", result.IsSuccess ? "trophy" : "flame", result.IsSuccess ? UiTheme.GoldHiV3 : UiTheme.CoralHi, 96f);
            UiFactory.Anchor(celebrate.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f));
            celebrate.rectTransform.anchoredPosition = new Vector2(0f, 6f);

            var heading = result.IsSuccess ? "TOPPLE COMPLETE!" : "CHAIN STALLED";
            var title = UiFactory.TitleLabel(panel.transform, "Title", heading, 42, result.IsSuccess ? UiTheme.GreenDark : UiTheme.Orange, TextAnchor.MiddleCenter);
            UiFactory.Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            title.rectTransform.offsetMin = new Vector2(24f, -98f);
            title.rectTransform.offsetMax = new Vector2(-24f, -16f);

            for (var i = 0; i < 3; i++)
            {
                var earned = i < result.Stars;
                var star = UiFactory.Icon(panel.transform, "Star" + i, "star", earned ? UiTheme.Gold : new Color(0.78f, 0.74f, 0.68f, 1f), 92f);
                UiFactory.Anchor(star.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f));
                star.rectTransform.anchoredPosition = new Vector2((i - 1) * 130f, -184f);
                if (earned) UiMotion.Pop(star.rectTransform, 0.2f, 0.34f, 2.2f, 0.14f + i * 0.12f);
            }

            var score = UiFactory.TitleLabel(panel.transform, "Score", "Score " + result.Score + "   -   Gems " + result.Gems, 34, UiTheme.Text, TextAnchor.MiddleCenter);
            UiFactory.Anchor(score.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            score.rectTransform.offsetMin = new Vector2(24f, -318f);
            score.rectTransform.offsetMax = new Vector2(-24f, -238f);

            var detail = "Stones " + result.Placements.Count + "   -   Events " + result.Events.Count +
                         (result.BridgesUsed > 0 ? "   -   Bridges " + result.BridgesUsed : string.Empty) +
                         (result.Replays > 0 ? "   -   Replays " + result.Replays : string.Empty);
            var detailLabel = UiFactory.Label(panel.transform, "Detail", detail, 24, UiTheme.Muted, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(detailLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            detailLabel.rectTransform.offsetMin = new Vector2(24f, -362f);
            detailLabel.rectTransform.offsetMax = new Vector2(-24f, -318f);

            string note;
            if (result.IsSuccess) note = "All stones toppled and the finish was reached. Retries are free.";
            else if (result.Stalls.Count > 0)
            {
                var stall = result.Stalls[0];
                var reason = stall.Reason == BuildSolver.GapReason ? "a gap (place a stone or bridge it with Wild)" :
                    stall.Reason == BuildSolver.GateReason ? "a locked gate (place Key before it)" :
                    stall.Reason == BuildSolver.HazardReason ? "a hazard (place Shield before it)" :
                    stall.Reason == BuildSolver.CapReason ? "the solver event cap" : "a dead end";
                note = "Stopped at " + stall.NodeId + " by " + reason + ".";
            }
            else note = "The chain stopped before the finish.";
            var noteLabel = UiFactory.Label(panel.transform, "Note", note, 24, UiTheme.Text, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(noteLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            noteLabel.rectTransform.offsetMin = new Vector2(36f, -440f);
            noteLabel.rectTransform.offsetMax = new Vector2(-36f, -370f);

            var next = campaign.NextLevel(currentLevel);
            var nextUnlocked = next != null && result.Stars >= 1 && campaign.IsLevelUnlocked(next.WorldId, next.LevelId, StarsMap());
            var retry = UiFactory.Button(panel.transform, "Retry", "RETRY", UiTheme.Button, UiTheme.ButtonText, () => StartLevel(currentLevel), 28);
            UiFactory.Anchor(retry.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            retry.GetComponent<RectTransform>().sizeDelta = new Vector2(236f, 120f);
            retry.GetComponent<RectTransform>().anchoredPosition = new Vector2(34f, 36f);
            var levels = UiFactory.Button(panel.transform, "Levels", "LEVELS", UiTheme.Teal, Color.white, ShowLevelSelect, 28);
            UiFactory.Anchor(levels.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            levels.GetComponent<RectTransform>().sizeDelta = new Vector2(236f, 120f);
            levels.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 36f);
            var nextButton = UiFactory.Button(panel.transform, "Next", nextUnlocked ? "NEXT LEVEL" : (result.Stars >= 1 ? "NEXT LOCKED" : "NEED 1 STAR"), UiTheme.ButtonPrimary, UiTheme.PrimaryText, () =>
            {
                if (!nextUnlocked || next == null) return;
                StartLevel(next);
            }, 28, true);
            UiFactory.Anchor(nextButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            nextButton.GetComponent<RectTransform>().sizeDelta = new Vector2(292f, 120f);
            nextButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-34f, 36f);
            if (!nextUnlocked) UiFactory.SetButtonInteractable(nextButton, false);
        }

        private void BackToLevels()
        {
            if (Busy) return;
            ShowLevelSelect();
        }

        // ---------- frame update ----------

        private void Update()
        {
            if (!Active) return;
            if (stage != null) stage.UpdateIdle(Time.time);
            if (toastText != null && toastText.gameObject.activeSelf && Time.unscaledTime >= toastUntil) toastText.gameObject.SetActive(false);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (codexRoot != null) CloseCodex();
                else if (Busy) skipReplay = true;
                else if (ScreenState == "levels") Close();
                else ShowLevelSelect();
            }

            if ((ScreenState == "build" || ScreenState == "toppling" || ScreenState == "result") && slotLayer != null && currentLevel != null && game.MainCamera != null)
            {
                var cam = game.MainCamera;
                var layerRect = (RectTransform)slotLayer;
                foreach (var pair in slotButtons)
                {
                    var button = pair.Value;
                    if (button == null) continue;
                    var edge = currentLevel.FindEdge(pair.Key);
                    if (edge == null) continue;
                    var world = BuildStage.SlotWorld(currentLevel, edge);
                    var screen = cam.WorldToScreenPoint(world);
                    if (screen.z <= 0f || Busy)
                    {
                        if (button.gameObject.activeSelf) button.gameObject.SetActive(false);
                        continue;
                    }

                    Vector2 local;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(layerRect, screen, null, out local))
                    {
                        if (!button.gameObject.activeSelf) button.gameObject.SetActive(true);
                        // A placed stone must stay visible: its chip shrinks to a name tag beside the stone.
                        var placed = placements.ContainsKey(pair.Key);
                        var chip = button.GetComponent<RectTransform>();
                        chip.sizeDelta = placed ? new Vector2(120f, 52f) : new Vector2(128f, 80f);
                        chip.anchoredPosition = local + (placed ? new Vector2(-116f, 36f) : new Vector2(0f, 86f));
                    }
                }
            }
        }
    }
}
