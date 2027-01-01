using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using DominoRush.Core.Accessibility;
using DominoRush.Core.UI;
using DominoRush.Core.State;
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
        private Text statusText;
        private RectTransform toastRoot;
        private Text toastText;
        private Text selectedText;
        private Button toppleButton;
        private Button hintButton;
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
            if (Active || game == null || game.World == null || game.Busy) return;
            EnsureCampaign();
            if (campaign == null || campaign.Levels.Count == 0) return;
            Active = true;
            screenOpenSetup();
            ShowLevelSelect();
        }

        // Straight into the first puzzle that has no star yet; the last one once all have.
        public void OpenNext()
        {
            Open();
            if (Active) StartLevel(NextUp(StarsMap()));
        }

        private BuildLevel NextUp(Dictionary<string, int> stars)
        {
            foreach (var worldId in BuildCampaign.WorldOrder)
                foreach (var level in campaign.LevelsForWorld(worldId))
                    if (BuildCampaign.GetStars(stars, level.LevelId) == 0) return level;
            return campaign.Levels[campaign.Levels.Count - 1];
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
            if (game != null) game.ApplyCosmetics();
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
            statusText = null;
            toastRoot = null;
            toastText = null;
            selectedText = null;
            toppleButton = null;
            hintButton = null;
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
            var target = new Vector3(centerX, BuildStage.Lift + 0.4f, centerZ - 0.5f);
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
            if (game.World.scenery != null) game.World.scenery.SetActive(visible);
        }

        // ---------- level select ----------

        private void ClearScreen()
        {
            if (selectRoot != null) Destroy(selectRoot.gameObject);
            if (hudRoot != null) Destroy(hudRoot.gameObject);
            if (overlayRoot != null) Destroy(overlayRoot.gameObject);
            if (slotLayer != null) Destroy(slotLayer.gameObject);
            if (toastRoot != null) Destroy(toastRoot.gameObject);
            if (codexRoot != null) Destroy(codexRoot.gameObject);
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
            statusText = null;
            toastRoot = null;
            toastText = null;
            selectedText = null;
            toppleButton = null;
            hintButton = null;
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

            var stars = StarsMap();
            RectTransform panel;
            RectTransform content;
            UiFactory.Sheet(ui.SheetLayer, "BuildLevelSelect", "build", "Puzzles", campaign.TotalStars(stars) + " of " + campaign.Levels.Count * 3 + " stars", Close, out selectRoot, out panel, out content);
            var up = NextUp(stars);

            UiFactory.PreferredHeight(UiFactory.ButtonPrimary(content, "Play", "Play: " + up.DisplayName, () => StartLevel(up)).gameObject, UiFactory.Tall(132f));
            var intro = UiFactory.MakeRow(content, "Intro", UiFactory.Tall(96f), 20f);
            UiFactory.AddButtonIcon(UiFactory.ButtonQuiet(intro, "Codex", "What each stone does", ShowCodex), "how", 52f);

            for (var w = 0; w < BuildCampaign.WorldOrder.Length; w++)
            {
                var worldId = BuildCampaign.WorldOrder[w];
                var worldLevels = campaign.LevelsForWorld(worldId);
                var unlockedWorld = campaign.IsWorldUnlocked(worldId, stars);
                var worldStars = 0;
                foreach (var level in worldLevels) worldStars += BuildCampaign.GetStars(stars, level.LevelId);

                var card = (RectTransform)UiFactory.Card(content, "World" + w, 40).transform.parent;
                UiFactory.MakeColumn(card, 22, 24, 18f);
                var head = UiFactory.CreateRect("Head", card);
                UiFactory.PreferredHeight(head.gameObject, UiFactory.Tall(104f));
                var art = UiFactory.RichIcon(head, "Icon", "world" + w, 104f);
                UiFactory.Pin(art.rectTransform, 0f, 0.5f, 2f, 0f, 104f, 104f);
                var name = UiFactory.Label(head, "Name", BuildCampaign.WorldName(worldId), UiTheme.Heading, UiTheme.Text, TextAnchor.LowerLeft, true);
                Region(name.rectTransform, 0.48f, 1f, 126f, -80f);
                UiFactory.Fit(name);
                var detail = UiFactory.Label(head, "Detail", unlockedWorld ? worldStars + " of " + worldLevels.Count * 3 + " stars" : "Win the last puzzle of " + BuildCampaign.WorldName(BuildCampaign.WorldOrder[w - 1]) + " to open", UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
                Region(detail.rectTransform, 0f, 0.48f, 126f, -80f);
                UiFactory.Fit(detail);
                if (!unlockedWorld)
                {
                    art.color = new Color(1f, 1f, 1f, 0.5f);
                    UiFactory.Pin(UiFactory.Glyph(head, "lock", UiTheme.Muted, 48f).rectTransform, 1f, 0.5f, -12f, 0f, 48f, 48f);
                }

                if (!unlockedWorld) continue; // locked worlds stay one quiet line until they open

                RectTransform row = null;
                for (var index = 0; index < worldLevels.Count; index++)
                {
                    if (index % 5 == 0) row = UiFactory.MakeRow(card, "Levels", UiFactory.Tall(206f), 12f);
                    var level = worldLevels[index];
                    var unlocked = campaign.IsLevelUnlocked(worldId, level.LevelId, stars);
                    var best = BuildCampaign.GetStars(stars, level.LevelId);
                    var next = unlocked && level == up && best == 0;
                    var button = LevelTile(row, level, index + 1, unlocked, next, best);
                    levelButtons.Add(button);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            BuildToast();
            panel.gameObject.AddComponent<UiSheetAnimator>().Begin(AccessibilitySettings.ReducedMotion ? 0f : 90f);
        }

        private static void Region(RectTransform rect, float yMin, float yMax, float left, float right)
        {
            UiFactory.Anchor(rect, new Vector2(0f, yMin), new Vector2(1f, yMax), new Vector2(0f, 0.5f));
            rect.offsetMin = new Vector2(left, 0f);
            rect.offsetMax = new Vector2(right, 0f);
        }

        // A level is a domino: number on the upper half, stars and name on the lower one.
        private Button LevelTile(Transform row, BuildLevel level, int number, bool unlocked, bool next, int best)
        {
            var fill = !unlocked ? UiTheme.InfoFill : next ? UiTheme.ButtonPrimary : UiTheme.ButtonDark;
            var ink = !unlocked ? UiTheme.Muted : next ? UiTheme.PrimaryText : Color.white;
            var face = UiFactory.Surface(row, "Level_" + level.LevelId, 26, fill, 0f, unlocked ? 8f : 0f);
            var button = UiFactory.MakeButton(face.transform.parent.gameObject, face, face.rectTransform, unlocked ? 8f : 0f, () =>
            {
                if (game.AudioDirector != null) game.AudioDirector.PlayUiClick();
                if (campaign.IsLevelUnlocked(level.WorldId, level.LevelId, StarsMap())) StartLevel(level);
                else ShowToastSelect("Earn a star on the level before this one first.");
            });
            if (unlocked)
            {
                var label = UiFactory.Label(face.transform, "Number", number.ToString(CultureInfo.InvariantCulture), 52, ink, TextAnchor.MiddleCenter, true);
                Region(label.rectTransform, 0.56f, 1f, 4f, -4f);
                UiFactory.Fit(label);
            }
            else UiFactory.Pin(UiFactory.Glyph(face.transform, "lock", ink, 44f).rectTransform, 0.5f, 0.76f, 0f, 0f, 44f, 44f);

            for (var i = 0; i < 3; i++)
            {
                var star = UiFactory.RichIcon(face.transform, "Star" + i, i < best ? "star" : "glyph_star", 36f);
                UiFactory.Pin(star.rectTransform, 0.5f, 0.47f, (i - 1) * 38f, 0f, 36f, 36f);
                if (i >= best) star.color = new Color(ink.r, ink.g, ink.b, 0.28f);
            }

            var name = UiFactory.Label(face.transform, "Name", level.DisplayName, 25, ink, TextAnchor.MiddleCenter);
            Region(name.rectTransform, 0.03f, 0.36f, 6f, -6f);
            UiFactory.FitBox(name, 0.72f);
            return button;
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

            // ----- Top: back, level name, speed -----
            var back = UiFactory.IconButton(hudRoot, "Back", "back", UiTheme.ButtonDark, Color.white, BackToLevels, 100f);
            UiFactory.Pin((RectTransform)back.transform, 0f, 1f, 20f, -20f, 100f, 100f);

            var titleFace = UiFactory.Surface(hudRoot, "TitleCard", 32, UiTheme.Card, 0.16f, 6f);
            var titleRect = (RectTransform)titleFace.transform.parent;
            UiFactory.Anchor(titleRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            titleRect.offsetMin = new Vector2(134f, -120f);
            titleRect.offsetMax = new Vector2(-196f, -20f);
            var title = UiFactory.Label(titleFace.transform, "Title", currentLevel.DisplayName, 34, UiTheme.Text, TextAnchor.LowerLeft, true);
            Region(title.rectTransform, 0.46f, 0.96f, 28f, -20f);
            UiFactory.Fit(title);
            statusText = UiFactory.Label(titleFace.transform, "Status", "", UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
            Region(statusText.rectTransform, 0.06f, 0.46f, 28f, -20f);
            UiFactory.Fit(statusText);

            speedButton = UiFactory.ButtonDark(hudRoot, "Speed", SpeedLabel(), OnCycleSpeed, 30);
            UiFactory.Pin((RectTransform)speedButton.transform, 1f, 1f, -20f, -20f, 162f, 100f);
            skipButton = UiFactory.ButtonPrimary(hudRoot, "Skip", "Skip", OnSkip, 32);
            UiFactory.Pin((RectTransform)skipButton.transform, 1f, 1f, -20f, -136f, 162f, 88f);
            skipButton.gameObject.SetActive(false);

            // ----- Goals: one card per star -----
            var goals = UiFactory.MakeRow(hudRoot, "Goals", 88f, 12f);
            UiFactory.Anchor(goals, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            goals.offsetMin = new Vector2(20f, -224f);
            goals.offsetMax = new Vector2(-20f, -136f);
            var ordered = new List<BuildStarGoal>(currentLevel.Goals);
            ordered.Sort((a, b) => a.Stars.CompareTo(b.Stars));
            foreach (var goal in ordered)
            {
                var chip = UiFactory.Surface(goals, "Goal" + goal.Stars, 28, UiTheme.Card, 0.14f);
                for (var i = 0; i < goal.Stars; i++) UiFactory.Pin(UiFactory.RichIcon(chip.transform, "Star", "star", 34f).rectTransform, 0.5f, 1f, (i - (goal.Stars - 1) * 0.5f) * 36f, -8f, 34f, 34f);
                var text = UiFactory.Label(chip.transform, "Text", GoalText(goal), 26, UiTheme.Text, TextAnchor.MiddleCenter, true);
                Region(text.rectTransform, 0.06f, 0.52f, 10f, -10f);
                UiFactory.Fit(text);
            }

            BuildToast();

            // ----- Dock: stones, then actions -----
            trayRoot = UiFactory.CreateRect("Tray", hudRoot);
            UiFactory.Stretch(trayRoot);
            var dockFace = UiFactory.Surface(trayRoot, "Dock", 56, UiTheme.Panel, 0.30f);
            dockFace.raycastTarget = true;
            var dock = (RectTransform)dockFace.transform.parent;
            UiFactory.Anchor(dock, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            dock.offsetMin = new Vector2(0f, -400f);
            dock.offsetMax = new Vector2(0f, 396f);
            selectedText = UiFactory.Label(trayRoot, "Selected", "", UiTheme.Caption, UiTheme.Muted, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(selectedText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            selectedText.rectTransform.offsetMin = new Vector2(32f, 334f);
            selectedText.rectTransform.offsetMax = new Vector2(-32f, 382f);
            UiFactory.Fit(selectedText);

            var stones = UiFactory.MakeRow(trayRoot, "Stones", 130f, 12f);
            UiFactory.Anchor(stones, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            stones.offsetMin = new Vector2(28f, 196f);
            stones.offsetMax = new Vector2(-28f, 326f);
            foreach (var stone in BuildStones.All)
            {
                int total;
                if (!currentLevel.Inventory.TryGetValue(stone.Id, out total) || total <= 0) continue;
                var stoneId = stone.Id;
                var button = UiFactory.Button(stones, "Chip_" + stoneId, "", BuildStage.Ivory, UiTheme.Ink, () => SelectStone(stoneId), 26);
                AddSign(button.targetGraphic.transform, stoneId, 70f, 22f);
                var caption = button.GetComponentInChildren<Text>().rectTransform;
                caption.offsetMin = new Vector2(6f, 4f);
                caption.offsetMax = new Vector2(-6f, -82f);
                chipButtons[stoneId] = button;
            }

            var actions = UiFactory.CreateRect("Actions", trayRoot);
            UiFactory.Anchor(actions, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            actions.offsetMin = new Vector2(28f, 32f);
            actions.offsetMax = new Vector2(-28f, 176f);
            clearButton = UiFactory.IconButton(actions, "Clear", "trash", UiTheme.ButtonQuiet, UiTheme.QuietText, OnClear, 144f);
            UiFactory.Pin((RectTransform)clearButton.transform, 0f, 0.5f, 0f, 0f, 124f, 144f);
            hintButton = UiFactory.IconButton(actions, "Hint", "wand", UiTheme.ButtonQuiet, UiTheme.QuietText, OnHint, 144f);
            UiFactory.Pin((RectTransform)hintButton.transform, 0f, 0.5f, 140f, 0f, 124f, 144f);
            CaptionUnder(clearButton, "Clear");
            CaptionUnder(hintButton, "Hint");
            toppleButton = UiFactory.ButtonGo(actions, "Topple", "TOPPLE", OnTopple, 58, 126f);
            var topple = (RectTransform)toppleButton.transform;
            UiFactory.Stretch(topple);
            topple.offsetMin = new Vector2(280f, 0f);
        }

        // An icon alone does not say what it does.
        private static void CaptionUnder(Button button, string text)
        {
            var face = button.targetGraphic.transform;
            ((RectTransform)face.Find("Glyph")).sizeDelta = new Vector2(58f, 58f);
            ((RectTransform)face.Find("Glyph")).anchoredPosition = new Vector2(0f, 20f);
            var label = UiFactory.Label(face, "Label", text, UiTheme.Tiny, UiTheme.QuietText, TextAnchor.MiddleCenter, true);
            Region(label.rectTransform, 0.06f, 0.36f, 6f, -6f);
            UiFactory.Fit(label);
        }

        private void BuildToast()
        {
            var face = UiFactory.Surface(ui.ToastLayer, "Toast", 36, UiTheme.ButtonDark, 0.34f);
            toastRoot = (RectTransform)face.transform.parent;
            UiFactory.Anchor(toastRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            toastRoot.offsetMin = new Vector2(36f, -356f);
            toastRoot.offsetMax = new Vector2(-36f, -244f); // under the goals, over the board
            toastRoot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            toastText = UiFactory.Label(face.transform, "Text", "", UiTheme.Body, Color.white, TextAnchor.MiddleCenter, true);
            UiFactory.Stretch(toastText.rectTransform);
            toastText.rectTransform.offsetMin = new Vector2(28f, 10f);
            toastText.rectTransform.offsetMax = new Vector2(-28f, -10f);
            UiFactory.FitBox(toastText);
            toastRoot.gameObject.SetActive(false);
        }

        private static void AddSign(Transform face, string stoneId, float size, float y)
        {
            var sign = UiFactory.RichIcon(face, "Sign", BuildStage.SignIcon(stoneId), size);
            sign.color = BuildStage.StoneColor(stoneId);
            sign.rectTransform.anchoredPosition = new Vector2(0f, y);
        }

        private static string GoalText(BuildStarGoal goal)
        {
            if (goal.Kind == BuildGoalKinds.ToppleAll) return "Reach the finish";
            if (goal.Kind == BuildGoalKinds.ScoreAtLeast) return "Score " + goal.Target;
            if (goal.Kind == BuildGoalKinds.GemsAtLeast) return goal.Target + (goal.Target == 1 ? " gem" : " gems");
            return goal.Kind;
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
                var button = UiFactory.Button(slotLayer, "Slot_" + slot, "+", UiTheme.Card, UiTheme.Text, () => OnSlotClicked(slot), 28);
                var rect = button.GetComponent<RectTransform>();
                UiFactory.Anchor(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                rect.sizeDelta = new Vector2(150f, 84f);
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
                    label = StoneDisplayName(placedStone);
                    fill = UiTheme.Card;
                    text = UiTheme.Text;
                }
                else
                {
                    var special = edge.Gate || edge.Hazard || edge.Branch || currentLevel.IsGemSlot(slot);
                    label = special ? "+ " + BuildStage.SlotTag(currentLevel, edge) : "+";
                    fill = special ? UiTheme.ButtonDark : UiTheme.Card;
                    text = special ? Color.white : UiTheme.Text;
                }

                UiFactory.SetButtonLabel(button, label);
                button.GetComponentInChildren<Text>().fontSizeMax = UiTheme.Font(label == "+" ? 60 : 28);
                UiFactory.SetButtonColors(button, fill, text);
            }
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
                ShowToast("All stones are placed. Tap one on the board to take it back.");
                return;
            }

            if (selectedStone == null || Remaining(selectedStone) <= 0)
            {
                selectedStone = FirstAvailableStone();
                if (selectedStone == null || Remaining(selectedStone) <= 0)
                {
                    ShowToast("No stones left. Tap one on the board to take it back.");
                    return;
                }
            }

            TryPlace(slot, selectedStone);
        }

        // Hints until the board is the whole solution. For the picture tours and the tests.
        public void AutoPlace()
        {
            if (currentLevel == null) return;
            while (!Busy && !Solved) OnHint();
        }

        private bool Solved => currentLevel.Solution.TrueForAll(Placed);

        private bool Placed(BuildPlacement p)
        {
            return placements.TryGetValue(p.Slot, out var stone) && stone == p.StoneId;
        }

        // Puts one stone of a three-star board in place.
        private void OnHint()
        {
            if (Busy || currentLevel == null || Solved) return;
            var next = currentLevel.Solution.Find(p => !Placed(p));
            if (placements.ContainsKey(next.Slot)) RemoveAt(next.Slot);
            if (Remaining(next.StoneId) <= 0 || placements.Count >= currentLevel.StoneBudget)
            {
                // Its stone, or any stone when the board is full, comes back from a place where it is wrong.
                var needsStone = Remaining(next.StoneId) <= 0;
                foreach (var pair in new List<KeyValuePair<int, string>>(placements))
                {
                    if (needsStone && pair.Value != next.StoneId) continue;
                    if (currentLevel.Solution.Exists(p => p.Slot == pair.Key && p.StoneId == pair.Value)) continue;
                    RemoveAt(pair.Key);
                    break;
                }
            }

            hints.TryGetValue(currentLevel.LevelId, out var used);
            hints[currentLevel.LevelId] = ++used;
            TryPlace(next.Slot, next.StoneId);
            var stars = game.Session.StarsWithHints(used);
            ShowToast(used == 1 ? "The first hint is free. The next one costs a star." : stars == 1 ? "With these hints the puzzle pays one star." : "With these hints the puzzle pays up to " + stars + " stars.");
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
            if (statusText != null)
            {
                if (Busy && LastResult != null) UiFactory.SetText(statusText, "Score " + LastResult.Score + ", gems " + LastResult.Gems);
                else UiFactory.SetText(statusText, "Placed " + placements.Count + " of " + currentLevel.StoneBudget);
            }

            if (selectedText != null)
            {
                UiFactory.SetText(selectedText, placements.Count == 0 && game.Session.BuildStarsTotal == 0 ? "Tap a + to place the stone. The order changes the score." : placements.Count >= currentLevel.StoneBudget || selectedStone == null || Remaining(selectedStone) <= 0
                    ? "Ready to topple" : StoneDisplayName(selectedStone) + ": " + StoneInfo(selectedStone));
            }

            foreach (var pair in chipButtons)
            {
                var stone = pair.Key;
                var button = pair.Value;
                if (button == null) continue;
                var count = Remaining(stone);
                var selected = stone == selectedStone;
                UiFactory.SetButtonLabel(button, StoneDisplayName(stone) + " x" + count);
                UiFactory.SetButtonColors(button, BuildStage.Ivory, UiTheme.Ink);
                var group = button.GetComponent<CanvasGroup>();
                if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
                group.alpha = count > 0 ? 1f : 0.4f;
                var ring = button.transform.Find("Ring");
                if (ring == null)
                {
                    var image = UiFactory.AddOverlay(button.transform, "Ring", ProceduralTextures.RoundedRectStroked(38, 9), UiTheme.Accent);
                    image.rectTransform.offsetMin = new Vector2(-9f, -9f);
                    image.rectTransform.offsetMax = new Vector2(9f, 9f);
                    ring = image.transform;
                }

                ring.gameObject.SetActive(selected && count > 0);
            }

            if (toppleButton != null) UiFactory.SetButtonInteractable(toppleButton, !Busy && placements.Count > 0);
            if (hintButton != null) UiFactory.SetButtonInteractable(hintButton, !Busy && !Solved);
            if (clearButton != null) UiFactory.SetButtonInteractable(clearButton, !Busy && placements.Count > 0);
            if (skipButton != null) skipButton.gameObject.SetActive(Busy);
            UpdateSlotLabels();
        }

        private void ShowToast(string message)
        {
            if (toastText == null) return;
            toastText.text = message;
            toastRoot.gameObject.SetActive(true);
            toastRoot.SetAsLastSibling();
            UiMotion.Pop(toastRoot, 0.9f, 0.24f, 1.6f);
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
            toastUntil = 0f;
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

        private int scoreTextSlot;

        // Left of the stone, then right of it, so two scores in a row never cover each other.
        private void ScoreText(VfxDirector vfx, string text, Vector3 stone, Color color)
        {
            scoreTextSlot = (scoreTextSlot + 1) % 6;
            vfx.FloatingText(text, stone + new Vector3(scoreTextSlot % 2 == 0 ? 1.05f : -1.05f, 0.7f + (scoreTextSlot / 2 * 0.45f), 0f), color, 0.5f, false);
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
                int gainScore, gainGems;
                BuildSolver.LiveGain(currentLevel, ev, out gainScore, out gainGems);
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
                        if (stoneId != BuildStones.Gold) vfx.SparkleBurst(pos + Vector3.up * 0.8f, VfxColor(stoneId), 8, 1.6f);
                        ScoreText(vfx, (gainGems > 0 ? "GEM +" : "+") + gainScore, pos, gainGems > 0 ? VfxPools.Cyan : VfxPools.Gold);
                    }

                    if (slotEdge != null && currentLevel.IsGemSlot(ev.Slot) && stage.HasGem(ev.Slot))
                    {
                        stage.GemCollect(ev.Slot);
                        if (audio != null) audio.PlayCoin();
                    }
                }
                else if (effect == BuildSolver.FireEffect)
                {
                    if (audio != null) audio.PlayClack(scoreEvents, "candy");
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.4f, new Color(1f, 0.55f, 0.2f, 1f), false);
                        ScoreText(vfx, "FIRE +" + gainScore, pos, VfxPools.Gold);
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
                        ScoreText(vfx, "CHAIN +" + gainScore, pos, VfxPools.Cyan);
                    }
                }
                else if (effect == BuildSolver.BridgeEffect)
                {
                    if (audio != null) audio.PlayUpgrade();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.3f, VfxPools.Cyan, true);
                        ScoreText(vfx, "BRIDGE +" + gainScore, pos, VfxPools.Cyan);
                    }
                }
                else if (effect == BuildSolver.KeyEffect)
                {
                    if (audio != null) audio.PlayCard();
                    if (vfx != null && !skipReplay)
                    {
                        vfx.ImpactBurst(pos + Vector3.up * 0.4f, VfxPools.Gold, false);
                        ScoreText(vfx, "UNLOCK +" + gainScore, pos, VfxPools.Gold);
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
                        ScoreText(vfx, "MYSTERY +" + gainScore, pos, VfxPools.Pink);
                    }
                }

                runningGems += gainGems;
                if (gainScore > 0)
                {
                    runningScore += gainScore;
                    scoreEvents++;
                    if (statusText != null) UiFactory.SetText(statusText, "Score " + runningScore + ", gems " + runningGems);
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
                vfx.Celebrate(new Vector3(0.62f, BuildStage.Lift + 1.2f, 0.4f), "jackpot");
                vfx.Flash(new Color(1f, 0.95f, 0.75f, 1f), 0.28f, 0.3f);
                if (game != null) game.PlayHudCelebration(result.Stars >= 3);
            }

            var reward = game.Session.RecordBuildResult(currentLevel.LevelId, result.Stars, hints.TryGetValue(currentLevel.LevelId, out var used) ? used : 0);
            game.SaveNow();
            Busy = false;
            ShowResult(result, reward);
        }

        private string SpeedLabel()
        {
            return buildSpeed == 0 ? "Speed x1" : (buildSpeed == 1 ? "Speed x2" : "Instant");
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

        private void ShowCodex()
        {
            if (ui == null) return;
            if (codexRoot != null) Destroy(codexRoot.gameObject);
            RectTransform panel;
            RectTransform content;
            UiFactory.Sheet(ui.ModalLayer, "StoneCodex", "how", "The stones", "What each one does when it falls", CloseCodex, out codexRoot, out panel, out content);
            foreach (var stone in BuildStones.All)
            {
                var row = (RectTransform)UiFactory.Card(content, "Stone_" + stone.Id).transform.parent;
                var layout = UiFactory.MakeColumn(row, 28, 24, 4f).GetComponent<VerticalLayoutGroup>();
                layout.padding.left = 176;
                var tile = UiFactory.Surface(row, "Tile", 24, BuildStage.Ivory, 0.14f, 8f);
                var tileRoot = (RectTransform)tile.transform.parent;
                tileRoot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                UiFactory.Pin(tileRoot, 0f, 0.5f, 36f, 0f, 104f, 104f);
                AddSign(tile.transform, stone.Id, 76f, 0f);
                UiFactory.Label(row, "Name", StoneDisplayName(stone.Id), 32, UiTheme.Text, TextAnchor.UpperLeft, true);
                UiFactory.Label(row, "Text", StoneInfo(stone.Id), UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
            }

            panel.gameObject.AddComponent<UiSheetAnimator>().Begin(AccessibilitySettings.ReducedMotion ? 0f : 90f);
        }

        private static string StoneInfo(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold: return "The basic stone. Adds score with every link.";
                case BuildStones.Gem: return "Drops a gem when it falls.";
                case BuildStones.Wild: return "Carries the chain over one gap.";
                case BuildStones.Fire: return "Sets the next two stones on fire for extra score.";
                case BuildStones.Chain: return "Sets off the last three stones once more.";
                case BuildStones.Key: return "Opens one locked gate. Place it before the gate.";
                case BuildStones.Shield: return "Gets the chain past one hazard. Place it before the hazard.";
                case BuildStones.Heavy: return "Short and strong. Hits harder and reaches farther.";
                case BuildStones.Bouncer: return "Sends the chain down a side branch.";
                case BuildStones.Mystery: return "A surprise: bonus score or a gem.";
                default: return string.Empty;
            }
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

        // shortcut: counted until the game closes, move into the save if players farm it. A hint stays spent on a retry.
        private readonly Dictionary<string, int> hints = new Dictionary<string, int>();

        private string PointsShort(BuildToppleResult result)
        {
            foreach (var goal in currentLevel.Goals)
            {
                if (goal.Kind != BuildGoalKinds.ScoreAtLeast || goal.Target <= result.Score) continue;
                return (goal.Target - result.Score) + " more points for " + goal.Stars + " stars. Try another order!";
            }

            return "The chain reached the finish.";
        }

        private void ShowResult(BuildToppleResult result, BuildRewardResult reward)
        {
            var stars = reward.countedStars;
            ScreenState = "result";
            if (overlayRoot != null) Destroy(overlayRoot.gameObject);
            string note;
            if (result.IsSuccess) note = stars >= 3 ? "A perfect run!" : result.Stars > stars ? "The chain reached the finish. Hints cost stars." : PointsShort(result);
            else if (result.Stalls.Count > 0)
            {
                var reason = result.Stalls[0].Reason;
                note = reason == BuildSolver.GapReason ? "The chain met a gap. Put a stone there, or bridge it with a Wild." :
                    reason == BuildSolver.GateReason ? "The chain met a locked gate. Put a Key before it." :
                    reason == BuildSolver.HazardReason ? "The chain met a hazard. Put a Shield before it." :
                    "The chain ran out of road before the finish.";
            }
            else note = "The chain stopped before the finish.";

            var column = UiFactory.Dialog(ui.ModalLayer, "BuildResult", null, result.IsSuccess ? "Level complete!" : "Not yet!", null, out overlayRoot);
            var starRow = UiFactory.CreateRect("Stars", column);
            starRow.SetSiblingIndex(column.Find("Title").GetSiblingIndex());
            UiFactory.PreferredHeight(starRow.gameObject, 190f);
            for (var i = 0; i < 3; i++)
            {
                var earned = i < stars;
                var star = UiFactory.RichIcon(starRow, "Star" + i, earned ? "star" : "glyph_star", i == 1 ? 190f : 150f);
                star.rectTransform.anchoredPosition = new Vector2((i - 1) * 190f, i == 1 ? 14f : -10f);
                if (!earned) star.color = UiTheme.Track;
                if (earned) UiMotion.Pop(star.rectTransform, 0.2f, 0.34f, 2.2f, 0.14f + i * 0.14f);
            }

            UiFactory.Label(column, "Note", note, UiTheme.Body, UiTheme.Muted, TextAnchor.MiddleCenter);
            if (reward.newStars > 0) GameUiController.AddRewardTiles(column, reward.coins, 0, 0, 0, reward.gems);
            var stats = UiFactory.MakeRow(column, "Stats", UiFactory.Tall(136f), 16f);
            Stat(stats, "Score", result.Score.ToString(CultureInfo.InvariantCulture));
            Stat(stats, "Gem stones", result.Gems.ToString(CultureInfo.InvariantCulture));
            Stat(stats, "Stones", result.Placements.Count.ToString(CultureInfo.InvariantCulture));
            if (result.BridgesUsed > 0) Stat(stats, "Bridges", result.BridgesUsed.ToString(CultureInfo.InvariantCulture));
            if (result.Replays > 0) Stat(stats, "Replays", result.Replays.ToString(CultureInfo.InvariantCulture));

            // The strongest button is always the most useful next step.
            var next = campaign.NextLevel(currentLevel);
            var nextUnlocked = next != null && stars >= 1 && campaign.IsLevelUnlocked(next.WorldId, next.LevelId, StarsMap());
            if (nextUnlocked) UiFactory.PreferredHeight(UiFactory.ButtonPrimary(column, "Next", "Next level", () => StartLevel(next)).gameObject, UiFactory.Tall(124f));
            else UiFactory.PreferredHeight(UiFactory.ButtonPrimary(column, "Retry", "Try again", () => StartLevel(currentLevel)).gameObject, UiFactory.Tall(124f));
            var row = UiFactory.MakeRow(column, "Buttons", UiFactory.Tall(104f), 20f);
            UiFactory.ButtonQuiet(row, "Levels", "All levels", ShowLevelSelect);
            if (nextUnlocked) UiFactory.ButtonQuiet(row, "Retry", "Try again", () => StartLevel(currentLevel));
        }

        private static void Stat(Transform row, string name, string value)
        {
            var tile = UiFactory.Surface(row, name, 28, UiTheme.InfoFill, 0f);
            var amount = UiFactory.Label(tile.transform, "Value", value, 44, UiTheme.Text, TextAnchor.LowerCenter, true);
            Region(amount.rectTransform, 0.42f, 0.96f, 6f, -6f);
            UiFactory.Fit(amount);
            var label = UiFactory.Label(tile.transform, "Name", name, UiTheme.Tiny, UiTheme.Muted, TextAnchor.UpperCenter);
            Region(label.rectTransform, 0.06f, 0.42f, 6f, -6f);
            UiFactory.Fit(label);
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
            if (toastRoot != null && toastRoot.gameObject.activeSelf && Time.unscaledTime >= toastUntil) toastRoot.gameObject.SetActive(false);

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
                        // A placed stone names itself by its sign: the chip only stays to be tapped.
                        var placed = placements.ContainsKey(pair.Key);
                        var chip = button.GetComponent<RectTransform>();
                        chip.sizeDelta = new Vector2(150f, placed ? 110f : 84f);
                        chip.anchoredPosition = local + new Vector2(0f, 46f);
                        var group = button.GetComponent<CanvasGroup>();
                        if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
                        group.alpha = placed ? 0f : 1f;
                    }
                }
            }
        }
    }
}
