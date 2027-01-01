using System;
using System.Collections.Generic;
using System.Globalization;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Config;
using DominoRush.Features.Raid;
using UnityEngine;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    // Every full-height sheet. Each one is a list of the same few parts: Hero, Row, RewardRow, Tile, Note, Section.
    public sealed partial class GameUiController
    {
        private struct SheetStyle
        {
            public string Title;
            public string Subtitle;
            public string Icon;
            public Color Accent;

            public SheetStyle(string title, string subtitle, string icon, Color accent)
            {
                Title = title;
                Subtitle = subtitle;
                Icon = icon;
                Accent = accent;
            }
        }

        private static readonly Dictionary<string, SheetStyle> SheetStyles = new Dictionary<string, SheetStyle>
        {
            { "hub", new SheetStyle("Kingdom", "Everything beyond the board", "crown", UiTheme.Violet) },
            { "raid", new SheetStyle("Rivals", "Computer players with real vaults", "raid", UiTheme.Pink) },
            { "album", new SheetStyle("Relic album", "Finish a set for a big reward", "album", UiTheme.Violet) },
            { "quests", new SheetStyle("Quests", "Small goals, daily rewards", "quests", UiTheme.Mint) },
            { "events", new SheetStyle("Events", "Here for a limited time", "events", UiTheme.Pink) },
            { "pass", new SheetStyle("Tumble Pass", "Play, climb tiers, collect", "pass", UiTheme.Blue) },
            { "shop", new SheetStyle("Shop", "Spend the gems you earn by playing", "shop", UiTheme.Violet) },
            { "guild", new SheetStyle("Guild", "Preview with sample members", "guild", UiTheme.Mint) },
            { "league", new SheetStyle("League", "A weekly race against computer players", "league", UiTheme.Violet) },
            { "how", new SheetStyle("How rewards work", "The rules, in plain words", "how", UiTheme.Blue) },
            { "privacy", new SheetStyle("Privacy", "What this game keeps, and where", "how", UiTheme.Blue) },
            { "settings", new SheetStyle("Settings", "Sound, comfort and privacy", "settings", UiTheme.Ink) },
            { "world", new SheetStyle("World map", "Build landmarks to travel on", "world", UiTheme.Mint) },
            { "dev", new SheetStyle("Developer", "Only in development builds", "settings", UiTheme.Ink) },
            { "awards", new SheetStyle("Awards", "Milestones from your whole journey", "trophy", UiTheme.Violet) },
        };

        private string openSheet;
        private RectTransform sheetPanelRoot;
        private ScrollRect sheetScroll;
        private RectTransform scrollTarget; // a row the sheet should open on

        private Color SheetAccent => SheetStyles[openSheet].Accent;

        // ---------- Sheet frame ----------

        public void CloseSheet()
        {
            if (sheetPanelRoot != null)
            {
                if (game != null && game.AudioDirector != null) game.AudioDirector.PlayUiBack();
                Drop(ref sheetPanelRoot);
            }

            openSheet = null;
        }

        private void OpenSheet(string name)
        {
            if (!SheetStyles.ContainsKey(name) || (name == "guild" && !game.Config.guild.enabled)) return;
            if (game.AudioDirector != null) game.AudioDirector.PlayUiOpen();
            ShowSheet(name, -1f);
        }

        // Same sheet with fresh values: no sound, no slide, and the list stays where the player left it.
        private void RebuildSheet()
        {
            if (openSheet != null) ShowSheet(openSheet, sheetScroll != null ? sheetScroll.content.anchoredPosition.y : 0f);
        }

        private void SheetAction(Action action)
        {
            action();
            game.SaveNow();
            nextTextRefresh = 0f;
            RebuildSheet();
        }

        private void ShowSheet(string name, float keepScroll)
        {
            Drop(ref sheetPanelRoot);
            openSheet = name;
            scrollTarget = null;
            var style = SheetStyles[name];
            RectTransform panel;
            RectTransform content;
            sheetScroll = UiFactory.Sheet(sheetLayer, "Sheet:" + name, style.Icon, style.Title, style.Subtitle, CloseSheet, out sheetPanelRoot, out panel, out content);
            BuildSheetRows(name, content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var y = keepScroll;
            if (y < 0f) y = scrollTarget != null ? -scrollTarget.anchoredPosition.y - scrollTarget.rect.height * 0.5f - 180f : 0f;
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, Mathf.Max(0f, content.rect.height - sheetScroll.viewport.rect.height)));

            if (keepScroll < 0f) panel.gameObject.AddComponent<UiSheetAnimator>().Begin(AccessibilitySettings.ReducedMotion ? 0f : 90f);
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
                case "privacy": BuildPrivacySheet(content); break;
                case "settings": BuildSettingsSheet(content); break;
                case "world": BuildWorldSheet(content); break;
                case "dev": if (Debug.isDebugBuild) BuildDevSheet(content); break;
                case "awards": BuildAwardsSheet(content); break;
            }
        }

        // ---------- Parts ----------

        // The headline of a sheet, in the sheet's own colour.
        private RectTransform Hero(RectTransform content, string icon, string title, string sub, float progress = -1f)
        {
            var face = UiFactory.HeroSurface(content, "Hero", SheetAccent);
            var root = (RectTransform)face.transform.parent;
            UiFactory.PreferredHeight(root.gameObject, UiFactory.Tall(progress >= 0f ? 226f : 196f));
            var art = UiFactory.RichIcon(face.transform, "Icon", icon, 150f);
            UiFactory.Pin(art.rectTransform, 0f, 0.5f, 26f, 0f, 150f, 150f);
            var white = AccessibilitySettings.HighContrast ? UiTheme.Text : Color.white;
            var low = progress >= 0f ? 0.30f : 0f;
            var titleLabel = UiFactory.Label(face.transform, "Title", title, UiTheme.Title, white, TextAnchor.LowerLeft, true);
            Place(titleLabel.rectTransform, low + (1f - low) * 0.5f, 1f, 200f, -166f, 0f, -14f);
            UiFactory.Fit(titleLabel);
            var subLabel = UiFactory.Label(face.transform, "Sub", sub, UiTheme.Caption, white, TextAnchor.UpperLeft);
            Place(subLabel.rectTransform, low, low + (1f - low) * 0.5f, 200f, -166f, 4f, -4f);
            UiFactory.FitBox(subLabel);
            if (progress >= 0f)
            {
                var bar = UiFactory.ProgressBar(face.transform, "Progress", progress, Color.white, 20f);
                var track = (RectTransform)bar.transform.parent;
                if (!AccessibilitySettings.HighContrast) track.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.26f);
                UiFactory.Anchor(track, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
                track.offsetMin = new Vector2(200f, 36f);
                track.offsetMax = new Vector2(-36f, 56f);
            }

            return root;
        }

        private static void Place(RectTransform rect, float yMin, float yMax, float left, float right, float bottom, float top)
        {
            UiFactory.Anchor(rect, new Vector2(0f, yMin), new Vector2(1f, yMax), new Vector2(0f, 0.5f));
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void Section(RectTransform content, string title)
        {
            var rect = UiFactory.CreateRect("Section", content);
            UiFactory.PreferredHeight(rect.gameObject, UiFactory.Tall(56f));
            var label = UiFactory.Label(rect, "Text", title, UiTheme.Heading, UiTheme.Text, TextAnchor.LowerLeft, true);
            Place(label.rectTransform, 0f, 1f, 8f, -8f, 0f, 0f);
            UiFactory.Fit(label);
        }

        // Quiet explanatory copy, straight on the sheet: never a boxed wall of text.
        private static void Note(RectTransform content, string text)
        {
            var holder = UiFactory.MakeColumn(UiFactory.CreateRect("Note", content), 8, 0, 0f);
            UiFactory.Label(holder, "Text", text, UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
        }

        // A picture with a heading and a paragraph; grows with the text.
        private static void Explain(RectTransform content, string icon, Color accent, string title, string body)
        {
            var root = (RectTransform)UiFactory.Card(content, "Explain").transform.parent;
            var layout = UiFactory.MakeColumn(root, 28, 26, 6f).GetComponent<VerticalLayoutGroup>();
            layout.padding.left = 152;
            var plate = UiFactory.IconPlate(root, icon, accent, 100f);
            plate.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UiFactory.Pin(plate, 0f, 1f, 26f, -26f, 100f, 100f);
            UiFactory.Label(root, "Title", title, UiTheme.Heading, UiTheme.Text, TextAnchor.UpperLeft, true);
            UiFactory.Label(root, "Body", body, UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
        }

        // The standard list row: picture, title, one or two lines of detail. `right` keeps space for a control.
        private static RectTransform Row(RectTransform content, string icon, Color accent, string title, string detail, float right = 28f, float height = 140f)
        {
            var root = (RectTransform)UiFactory.Card(content, "Row").transform.parent;
            UiFactory.PreferredHeight(root.gameObject, UiFactory.Tall(height));
            var left = 32f;
            if (!string.IsNullOrEmpty(icon))
            {
                var plate = UiFactory.IconPlate(root, icon, accent, 96f);
                UiFactory.Pin(plate, 0f, 0.5f, 22f, 0f, 96f, 96f);
                left = 142f;
            }

            var single = string.IsNullOrEmpty(detail);
            var split = !single && (detail.IndexOf('\n') >= 0 || detail.Length > 46) ? 0.62f : 0.52f;
            var titleLabel = UiFactory.Label(root, "Title", title, 32, UiTheme.Text, single ? TextAnchor.MiddleLeft : TextAnchor.LowerLeft, true);
            Place(titleLabel.rectTransform, single ? 0f : split, 1f, left, -right, 0f, single ? 0f : -12f);
            if (single) UiFactory.FitBox(titleLabel);
            else UiFactory.Fit(titleLabel);
            if (!single)
            {
                var detailLabel = UiFactory.Label(root, "Detail", detail, UiTheme.Caption, UiTheme.Muted, TextAnchor.UpperLeft);
                Place(detailLabel.rectTransform, 0f, split, left, -right, 8f, -2f);
                UiFactory.FitBox(detailLabel);
            }

            return root;
        }

        private Button RowButton(RectTransform row, string text, bool primary, Action onClick, float width = 210f, bool enabled = true)
        {
            Action tap = () => { Click(); onClick(); };
            var button = primary ? UiFactory.ButtonPrimary(row, "Action", text, tap, 30) : UiFactory.ButtonQuiet(row, "Action", text, tap, 30);
            UiFactory.Pin((RectTransform)button.transform, 1f, 0.5f, -24f, 0f, width, UiFactory.Tall(92f));
            UiFactory.SetButtonInteractable(button, enabled);
            return button;
        }

        // Quiet "already done" mark that sits where the button was.
        private static void DoneMark(RectTransform row, string text)
        {
            var pill = UiFactory.Pill(row, "Done", text, UiTheme.Tint(UiTheme.Mint), UiTheme.OnTint(UiTheme.Mint), UiTheme.Caption, 56f);
            UiFactory.Pin(pill, 1f, 0.5f, -28f, 0f, pill.sizeDelta.x, 56f);
        }

        private static readonly string[] RewardKinds = { "coin", "gem", "card", "shield", "push" };

        // Picture + amount for each part of a reward.
        private static float RewardChips(Transform parent, float x, float y, int coins, int cards, int shields, int pushes, bool big = false, int gems = 0)
        {
            var values = new[] { coins, gems, cards, shields, pushes };
            var size = big ? 52f : 42f;
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i] <= 0) continue;
                var icon = UiFactory.RichIcon(parent, "Reward", RewardKinds[i], size);
                UiFactory.Pin(icon.rectTransform, 0f, 0.5f, x, y, size, size);
                var label = UiFactory.Label(parent, "Amount", UiText.FormatNumber(values[i]), big ? 32 : 28, UiTheme.Text, TextAnchor.MiddleLeft, true);
                var width = UiFactory.TextWidth(label) + 4f;
                UiFactory.Pin(label.rectTransform, 0f, 0.5f, x + size + 8f, y, width, size);
                x += size + width + 28f;
            }

            return x;
        }

        // Goal with a reward: quests, weekly, milestones and awards all look and behave the same.
        private void RewardRow(RectTransform content, string icon, string title, int coins, int cards, int shields, int pushes, int progress, int target, bool claimed, Action onClaim, string detail = null, int gems = 0)
        {
            var ready = !claimed && progress >= target;
            var root = (RectTransform)UiFactory.Card(content, "RewardRow").transform.parent;
            var height = UiFactory.Tall(detail == null ? 158f : 192f);
            UiFactory.PreferredHeight(root.gameObject, height);
            UiFactory.Pin(UiFactory.IconPlate(root, icon, SheetAccent, 104f), 0f, 0.5f, 22f, 0f, 104f, 104f);
            var titleLabel = UiFactory.Label(root, "Title", title, 32, UiTheme.Text, TextAnchor.MiddleLeft, true);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            titleLabel.rectTransform.offsetMin = new Vector2(150f, -UiFactory.Tall(62f));
            titleLabel.rectTransform.offsetMax = new Vector2(ready || claimed ? -250f : -170f, -14f);
            UiFactory.Fit(titleLabel);
            if (detail != null)
            {
                var detailLabel = UiFactory.Label(root, "Detail", detail, UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleLeft);
                UiFactory.Anchor(detailLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f));
                detailLabel.rectTransform.offsetMin = new Vector2(150f, -UiFactory.Tall(96f));
                detailLabel.rectTransform.offsetMax = new Vector2(-250f, -UiFactory.Tall(60f));
                UiFactory.Fit(detailLabel);
            }

            RewardChips(root, 150f, -height * 0.5f + 60f, coins, cards, shields, pushes, false, gems);
            var bar = UiFactory.ProgressBar(root, "Progress", target > 0 ? progress / (float)target : 1f, ready || claimed ? UiTheme.Mint : SheetAccent, 14f);
            var track = (RectTransform)bar.transform.parent;
            UiFactory.Anchor(track, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            track.offsetMin = new Vector2(150f, 18f);
            track.offsetMax = new Vector2(ready || claimed ? -254f : -30f, 32f);
            if (claimed) DoneMark(root, "Claimed");
            else if (ready) RowButton(root, "Claim", true, () => SheetAction(onClaim));
            else
            {
                var count = UiFactory.Label(root, "Count", Mathf.Min(progress, target) + "/" + target, 32, UiTheme.Muted, TextAnchor.MiddleRight, true);
                UiFactory.Pin(count.rectTransform, 1f, 1f, -30f, -14f, 138f, UiFactory.Tall(48f));
                UiFactory.Fit(count);
            }
        }

        // Two-column tile that opens something.
        private void NavTile(Transform row, string icon, Color accent, string title, string detail, int badge, Action onClick)
        {
            var face = UiFactory.Surface(row, "Tile", 40, UiTheme.Card, 0.10f, 10f);
            var button = UiFactory.MakeButton(face.transform.parent.gameObject, face, face.rectTransform, 10f, () => { Click(); onClick(); });
            var plate = UiFactory.AddOverlay(face.transform, "Plate", ProceduralTextures.Circle(), UiTheme.Tint(accent));
            UiFactory.Pin(plate.rectTransform, 0.5f, 1f, 0f, -22f, 158f, 158f);
            UiFactory.RichIcon(plate.transform, "Icon", icon, 132f);
            var titleLabel = UiFactory.Label(face.transform, "Title", title, UiTheme.Heading, UiTheme.Text, TextAnchor.MiddleCenter, true);
            UiFactory.Anchor(titleLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            titleLabel.rectTransform.offsetMin = new Vector2(16f, UiFactory.Tall(54f));
            titleLabel.rectTransform.offsetMax = new Vector2(-16f, UiFactory.Tall(102f));
            UiFactory.Fit(titleLabel);
            var detailLabel = UiFactory.Label(face.transform, "Detail", detail, UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleCenter);
            UiFactory.Anchor(detailLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            detailLabel.rectTransform.offsetMin = new Vector2(16f, 16f);
            detailLabel.rectTransform.offsetMax = new Vector2(-16f, UiFactory.Tall(54f));
            UiFactory.Fit(detailLabel);
            if (badge <= 0) return;
            Text count;
            var root = UiFactory.CountBadge(button.transform, out count, 58f);
            root.anchoredPosition = new Vector2(-14f, -14f);
            count.text = badge.ToString(CultureInfo.InvariantCulture);
        }

        private static RectTransform TileRow(RectTransform content, float height)
        {
            return UiFactory.MakeRow(content, "Tiles", UiFactory.Tall(height), 20f);
        }

        // ---------- Kingdom ----------

        private void BuildHubSheet(RectTransform content)
        {
            var session = game.Session;
            var build = Hero(content, "build", "Puzzles", "Place your own dominoes, then knock them all down");
            var face = build.Find("Fill").GetComponent<Image>();
            UiFactory.MakeButton(build.gameObject, face, null, 0f, () => OnRail(RailBuild));

            var row = TileRow(content, 300f);
            NavTile(row, "world", UiTheme.Mint, "World map", session.Kingdom.WorldName, 0, () => OnRail(RailWorld));
            NavTile(row, "raid", UiTheme.Coral, "Rivals", session.Raids.Rivals.Count + " to raid", session.HasPendingToken ? 1 : 0, () => OnRail(RailRaid));
            row = TileRow(content, 300f);
            NavTile(row, "events", UiTheme.Pink, "Events", "Limited-time goals", eventsReady, () => OnRail(RailEvents));
            NavTile(row, "pass", UiTheme.Blue, "Tumble Pass", "Tier " + session.Pass.Tier + " of " + game.Config.pass.tiers, session.Pass.DailyReadyCount(), () => OnRail(RailPass));
            row = TileRow(content, 300f);
            NavTile(row, "league", UiTheme.Violet, "League", "Rank " + session.League.Rank, LeagueReady(session), () => OnRail(RailLeague));
            NavTile(row, "trophy", UiTheme.Gold, "Awards", session.Achievements.ClaimedCount + " of " + session.AchievementViews().Count + " claimed", session.ReadyAchievementCount(), () => OnRail(RailAwards));
            if (game.Config.guild.enabled) RowButton(Row(content, "guild", UiTheme.Mint, "Guild", "Chest level " + session.Guild.ChestLevel, 260f), "Open", false, () => OpenSheet("guild"));
            RowButton(Row(content, "how", UiTheme.Blue, "How it works", "Odds and fair play", 260f), "Open", false, () => OpenSheet("how"));
        }

        // ---------- Rivals ----------

        private void BuildRaidSheet(RectTransform content)
        {
            var session = game.Session;
            var config = game.Config;
            if (session.HasPendingToken)
            {
                var ready = Hero(content, "raid", session.PendingTokenKind == "raid" ? "Raid ready!" : "Wreck ready!", "Tap here to choose who to visit.");
                UiFactory.MakeButton(ready.gameObject, ready.Find("Fill").GetComponent<Image>(), null, 0f, () => { Click(); ReopenPrompt(); });
            }
            else Hero(content, "raid", "No raid ready", "Pushes sometimes drop a raid or a wreck. Then you choose one of these rivals.");

            foreach (var rival in session.Raids.Rivals)
            {
                var revenge = session.RevengeTargetId == rival.id;
                var row = Row(content, "crown", UiTheme.Coral, rival.name,
                    "Vault " + UiText.FormatNumber(rival.vault) + ", +" + UiText.FormatNumber(rival.profile.vaultIncomePerDayCoins) + " a day\n" + StrikeDifficulty(rival.profile.strikeWindowBp) + (rival.shield > 0 ? ", shield up" : ", no shield"), 270f, 176f);
                var steal = UiFactory.Label(row, "StealHint", "You can take", UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleRight);
                UiFactory.Pin(steal.rectTransform, 1f, 0.5f, -28f, 32f, 230f, 40f);
                UiFactory.Fit(steal);
                var amount = UiFactory.Label(row, "Steal", UiText.FormatNumber(RaidState.PreviewSteal(config, rival)), 44, UiTheme.Text, TextAnchor.MiddleRight, true);
                UiFactory.Pin(amount.rectTransform, 1f, 0.5f, -28f, -18f, 150f, 60f);
                UiFactory.Fit(amount);
                var coin = UiFactory.RichIcon(row, "Coin", "coin", 52f);
                UiFactory.Pin(coin.rectTransform, 1f, 0.5f, -38f - Mathf.Min(150f, UiFactory.TextWidth(amount)), -18f, 52f, 52f);
                if (revenge)
                {
                    var pill = UiFactory.Pill(row, "Revenge", "Revenge +" + config.raid.revengeBonusBp / 100 + "%", UiTheme.ButtonPrimary, UiTheme.PrimaryText);
                    UiFactory.Pin(pill, 1f, 1f, -24f, 16f, pill.sizeDelta.x, 44f);
                }
            }

            Section(content, "How raids work");
            Explain(content, "raid", UiTheme.Coral, "Pick your risk", "A hard rival leaves you a narrow window, but a perfect strike there triples the coins. A miss leaves less than a third. An easy one never pays less than it says.");
            Explain(content, "shield", UiTheme.Blue, "They raid too", "While you are away rivals may damage a landmark. A shield stops one attack and pays " + config.incoming.blockRewardCoins + " coins.");
            Note(content, "One raid takes at most " + UiText.FormatNumber(config.rivals.stealCapCoins) + " coins from a vault. Later worlds, your combo and your strike pay more on top. A shield halves it. If a rival hits you, raiding them back within " + config.raid.revengeHours + " hours pays " + config.raid.revengeBonusBp / 100 + "% more.");
        }

        // ---------- Album ----------

        private void BuildAlbumSheet(RectTransform content)
        {
            var session = game.Session;
            var album = session.Album;
            var config = game.Config.album;
            Hero(content, "album", album.UniqueCards + " of " + album.LiveCards + " relics", album.Dust + " dust. A missing card is crafted for you at " + config.craftCostDust + ".", album.UniqueCards / (float)Mathf.Max(1, album.LiveCards));
            for (var s = 0; s < album.LiveSets; s++)
            {
                var owned = 0;
                for (var c = 0; c < album.CardsPerSet; c++) if (album.HasCard(s, c)) owned++;
                var root = (RectTransform)UiFactory.Card(content, "Set" + s, 40).transform.parent;
                UiFactory.MakeColumn(root, 24, 24, 18f);
                var head = UiFactory.CreateRect("Head", root);
                UiFactory.PreferredHeight(head.gameObject, UiFactory.Tall(76f));
                var title = UiFactory.Label(head, "Title", UiContent.SetName(s), UiTheme.Heading, UiTheme.Text, TextAnchor.MiddleLeft, true);
                Place(title.rectTransform, 0.3f, 1f, 6f, -240f, 0f, 0f);
                UiFactory.Fit(title);
                if (album.IsSetComplete(s))
                {
                    var pill = UiFactory.Pill(head, "Complete", "Complete", UiTheme.Tint(UiTheme.Mint), UiTheme.OnTint(UiTheme.Mint), UiTheme.Caption, 50f);
                    UiFactory.Pin(pill, 1f, 1f, 0f, 0f, pill.sizeDelta.x, 50f);
                }
                else
                {
                    var prize = UiFactory.Label(head, "Prize", UiText.FormatNumber(config.setCompletionCoins), 32, UiTheme.Text, TextAnchor.MiddleRight, true);
                    UiFactory.Pin(prize.rectTransform, 1f, 1f, -6f, 0f, 130f, 52f);
                    var coin = UiFactory.RichIcon(head, "Coin", "coin", 46f);
                    UiFactory.Pin(coin.rectTransform, 1f, 1f, -16f - UiFactory.TextWidth(prize), -3f, 46f, 46f);
                }

                var bar = UiFactory.ProgressBar(head, "Progress", owned / (float)album.CardsPerSet, UiTheme.Violet, 14f);
                Place((RectTransform)bar.transform.parent, 0f, 0f, 6f, -6f, 0f, 14f);

                for (var c = 0; c < album.CardsPerSet; c += 3)
                {
                    var line = UiFactory.MakeRow(root, "Cards", UiFactory.Tall(236f), 16f);
                    for (var k = c; k < c + 3 && k < album.CardsPerSet; k++) AlbumCard(line, s * album.CardsPerSet + k, album.HasCard(s, k));
                }
            }

            Note(content, "A finished set also pays " + config.setCompletionGems + " gems. Duplicates turn into " + config.duplicateDust + " dust each, and into " + config.completeCardCoins + " coins once every open relic is yours." + (album.LiveSets < config.liveSets ? " Your next world opens the next set." : string.Empty));
        }

        private static void AlbumCard(Transform line, int index, bool owned)
        {
            var face = UiFactory.Surface(line, "Card" + index, 28, owned ? UiTheme.Tint(index % 2 == 0 ? UiTheme.Violet : UiTheme.Pink) : UiTheme.InfoFill, 0f);
            var art = UiFactory.RichIcon(face.transform, "Art", "card" + index, 142f);
            art.rectTransform.anchoredPosition = new Vector2(0f, UiFactory.Tall(26f));
            if (!owned)
            {
                // Only the outline of what is still out there.
                art.color = new Color(0f, 0f, 0f, AccessibilitySettings.HighContrast ? 0.8f : 0.45f);
                UiFactory.Glyph(art.transform, "lock", UiTheme.Muted, 44f);
            }

            var label = UiFactory.Label(face.transform, "Name", UiContent.CardName(index), UiTheme.Tiny, owned ? UiTheme.Text : UiTheme.Muted, TextAnchor.MiddleCenter, owned);
            UiFactory.Anchor(label.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            label.rectTransform.offsetMin = new Vector2(10f, 10f);
            label.rectTransform.offsetMax = new Vector2(-10f, UiFactory.Tall(58f));
            UiFactory.Fit(label, 0.68f);
        }

        // ---------- Quests ----------

        private void BuildQuestsSheet(RectTransform content)
        {
            var session = game.Session;
            var slots = session.Quests.DailySlots();
            var now = session.Clock();
            var done = 0;
            foreach (var slot in slots) if (slot.claimed) done++;
            Hero(content, "quests", done == slots.Count ? "All done for today!" : done + " of " + slots.Count + " done today", "New quests in " + FormatSeconds((int)(now.Date.AddDays(1) - now).TotalSeconds), done / (float)Mathf.Max(1, slots.Count));

            Section(content, "Today");
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var index = i;
                RewardRow(content, MetricIcon(slot.metric), QuestTitle(slot.metric, slot.target), session.GoalCoins(slot.coins), slot.cards, slot.shields, slot.pushes, slot.progress, slot.target, slot.claimed, () =>
                {
                    var claim = game.Session.ClaimDailyQuest(index);
                    if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok && claim.doubled);
                    if (claim.ok) ShowBanner("Quest reward claimed: " + RewardText(claim.coins, claim.cards, claim.shields, claim.pushes, claim.gems));
                    else ShowBanner("This quest is not finished yet.");
                }, null, slot.gems);
            }

            var weekly = session.Quests.WeeklySlot();
            if (weekly != null)
            {
                Section(content, "This week");
                RewardRow(content, MetricIcon(weekly.metric), QuestTitle(weekly.metric, weekly.target), session.GoalCoins(weekly.coins), weekly.cards, weekly.shields, weekly.pushes, weekly.progress, weekly.target, weekly.claimed, () =>
                {
                    var claim = game.Session.ClaimWeeklyQuest();
                    if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                    ShowBanner(claim.ok ? "Weekly reward claimed!" : "The weekly quest is not finished yet.");
                }, null, weekly.gems);
            }

            Section(content, "Seven-day streak");
            BuildStreakCard(content);
        }

        private void BuildStreakCard(RectTransform content)
        {
            var session = game.Session;
            var next = session.Streak.NextDay;
            var ready = session.Streak.CanClaim(session.Clock());
            var root = (RectTransform)UiFactory.Card(content, "Streak", 40).transform.parent;
            UiFactory.MakeColumn(root, 22, 24, 20f);
            var days = game.Config.streaks.days;
            var row = UiFactory.MakeRow(root, "Days", UiFactory.Tall(168f), 10f);
            for (var i = 0; i < days.Length; i++)
            {
                var day = days[i];
                var isNext = i + 1 == next;
                var past = i + 1 < next;
                var tile = UiFactory.Surface(row, "Day" + (i + 1), 26, isNext ? UiTheme.Selected : UiTheme.InfoFill, 0f);
                var name = UiFactory.Label(tile.transform, "Name", "Day " + (i + 1), UiTheme.Tiny, isNext ? UiTheme.SelectedText : UiTheme.Muted, TextAnchor.MiddleCenter, true);
                Place(name.rectTransform, 0.72f, 1f, 6f, -6f, 0f, -4f);
                UiFactory.Fit(name);
                var kind = day.gem > 0 ? "gem" : day.card > 0 ? "card" : day.shield > 0 ? "shield" : day.push > 0 ? "push" : "coin";
                var art = UiFactory.RichIcon(tile.transform, "Icon", kind, 68f);
                art.color = new Color(1f, 1f, 1f, past ? 0.35f : 1f);
                var amount = UiFactory.Label(tile.transform, "Amount", past ? string.Empty : day.gem > 0 ? "+" + day.gem : day.coins > 0 ? UiText.FormatNumber(game.Session.GoalCoins(day.coins)) : "+1", 27, isNext ? UiTheme.SelectedText : UiTheme.Text, TextAnchor.MiddleCenter, true);
                Place(amount.rectTransform, 0f, 0.28f, 6f, -6f, 6f, 0f);
                UiFactory.Fit(amount);
                if (past) UiFactory.Pin(UiFactory.Glyph(tile.transform, "check", AccessibilitySettings.HighContrast ? UiTheme.Accent : UiTheme.OnTint(UiTheme.Mint), 40f).rectTransform, 0.5f, 0f, 0f, 10f, 40f, 40f);
            }

            var button = UiFactory.ButtonPrimary(root, "Claim", ready ? "Claim day " + next : "Come back tomorrow", () => SheetAction(() =>
            {
                var claim = game.Session.ClaimStreak();
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                if (!claim.ok) { ShowBanner("Come back tomorrow for the next day."); return; }
                ShowRewardDialog("Day " + claim.day + " reward", claim.coins, claim.card, claim.shield, claim.push, claim.gems);
            }));
            PanelButton(root, button, 108f);
            UiFactory.SetButtonInteractable(button, ready);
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

        private static string RewardText(int coins, int cards, int shields, int pushes, int gems = 0)
        {
            var parts = new List<string>();
            if (coins > 0) parts.Add(UiText.FormatNumber(coins) + " coins");
            if (gems > 0) parts.Add(gems + " gems");
            if (cards > 0) parts.Add(cards + (cards == 1 ? " card" : " cards"));
            if (shields > 0) parts.Add(shields + (shields == 1 ? " shield" : " shields"));
            if (pushes > 0) parts.Add(pushes + (pushes == 1 ? " push" : " pushes"));
            return string.Join(", ", parts.ToArray());
        }

        private static string QuestTitle(string metric, int target)
        {
            var plural = target == 1 ? string.Empty : "s";
            switch (metric)
            {
                case "pushes": return "Make " + target + (target == 1 ? " push" : " pushes");
                case "upgrades": return "Upgrade " + target + " landmark" + plural;
                case "raidsOrWrecks": return "Win " + target + " raid" + plural + " or wreck" + plural;
                case "chargedPushes": return "Use " + target + " charged push" + (target == 1 ? string.Empty : "es");
                case "bigMoments": return "Trigger " + target + " big win" + plural;
                case "buildWins": return "Win " + target + " puzzle" + plural;
                default: return metric + " " + target;
            }
        }

        private static string MetricIcon(string metric)
        {
            switch (metric)
            {
                case "pushes": return "push";
                case "upgrades": return "build";
                case "buildWins": return "star";
                case "raidsOrWrecks": return "raid";
                case "chargedPushes": return "flame";
                case "cards": return "card";
                case "setsCompleted": return "album";
                case "level": return "crown";
                case "worldsCompleted": return "world";
                case "passTiersClaimed": return "pass";
                case "shopPurchases": return "shop";
                case "streakClaims": return "quests";
                default: return "star";
            }
        }

        private static string FormatSeconds(int seconds)
        {
            if (seconds < 0) seconds = 0;
            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            if (hours >= 48) return hours / 24 + " days";
            return hours > 0 ? hours + "h " + minutes + "m" : minutes + "m " + seconds % 60 + "s";
        }

        // ---------- Events ----------

        private void BuildEventsSheet(RectTransform content)
        {
            var session = game.Session;
            var slots = session.Events.Slots(session.Clock());
            var anyActive = false;
            for (var e = 0; e < slots.Count; e++)
            {
                var slot = slots[e];
                if (!slot.enabled || !slot.active || slot.milestones == null) continue;
                anyActive = true;
                var eventIndex = e;
                var last = slot.milestones[slot.milestones.Length - 1];
                Hero(content, "events", slot.name, UiText.FormatNumber(slot.points) + " points. Ends in " + FormatSeconds(slot.SecondsRemaining(session.Clock())), slot.points / (float)Mathf.Max(1, last));
                for (var m = 0; m < slot.milestones.Length; m++)
                {
                    var milestoneIndex = m;
                    var def = game.Config.events[eventIndex];
                    RewardRow(content, m == slot.milestones.Length - 1 ? "chestbig" : "star", "Reach " + slot.milestones[m] + " points", session.GoalCoins(def.milestoneCoins[m]), def.milestoneCards[m], def.milestoneShields[m], 0, slot.points, slot.milestones[m], slot.claimed[m], () =>
                    {
                        var claim = game.Session.ClaimEventMilestone(eventIndex, milestoneIndex);
                        if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                        ShowBanner(claim.ok ? "Event reward claimed!" : "Not enough points yet.");
                    });
                }
            }

            if (!anyActive) Hero(content, "events", "No event right now", "Events come and go through the week. Your next one is listed below.");
            var headed = false;
            foreach (var slot in slots)
            {
                if (slot.enabled && slot.active) continue;
                if (!headed) { Section(content, "Coming up"); headed = true; }
                var row = Row(content, "events", UiTheme.Pink, slot.name, slot.enabled ? "Not started yet" : "Switched off for now", 180f, 128f);
                var pill = UiFactory.Pill(row, "Soon", slot.enabled ? "Soon" : "Off", UiTheme.InfoFill, UiTheme.Text, UiTheme.Caption, 56f);
                UiFactory.Pin(pill, 1f, 0.5f, -28f, 0f, pill.sizeDelta.x, 56f);
            }
        }

        // ---------- Pass ----------

        private void BuildPassSheet(RectTransform content)
        {
            var session = game.Session;
            var pass = session.Pass;
            var config = game.Config.pass;
            var atTop = pass.Tier >= config.tiers;
            Hero(content, "pass", "Tier " + pass.Tier + " of " + config.tiers, atTop ? "Every tier is open. Well played!" : config.xpPerTier - pass.Xp % config.xpPerTier + " XP to the next tier", atTop ? 1f : pass.Xp % config.xpPerTier / (float)config.xpPerTier);
            Note(content, "Quests, puzzles, landmarks, raids and event rewards earn XP. A new season starts in " + FormatSeconds((int)(pass.SeasonEndsUtc(session.Clock()) - session.Clock()).TotalSeconds) + "; rewards you forget are paid out then.");

            var ready = 0;
            for (var tier = 1; tier <= pass.Tier; tier++) if (!pass.IsFreeClaimed(tier)) ready++;
            if (ready > 1) ClaimAllButton(content, ready, () =>
            {
                int coins = 0, cards = 0, gems = 0;
                for (var tier = 1; tier <= pass.Tier; tier++)
                {
                    if (pass.IsFreeClaimed(tier)) continue;
                    var claim = session.ClaimPassTier(tier, false);
                    if (!claim.ok) continue;
                    coins += claim.coins;
                    cards += claim.cards;
                    gems += claim.gems;
                }

                ShowRewardDialog("Pass rewards claimed!", coins, cards, 0, 0, gems);
            });

            for (var tier = 1; tier <= config.tiers; tier++)
            {
                var reached = tier <= pass.Tier;
                var row = UiFactory.CreateRect("Tier" + tier, content);
                UiFactory.PreferredHeight(row.gameObject, UiFactory.Tall(118f));
                if (tier > 1)
                {
                    var line = UiFactory.Solid(row, "Line", reached ? UiTheme.Selected : UiTheme.ButtonQuiet);
                    line.raycastTarget = false;
                    var half = (UiFactory.Tall(118f) - 84f) * 0.5f; // from the disc above to this one
                    UiFactory.Pin(line.rectTransform, 0f, 1f, 45f, half + 20f, 10f, half * 2f + 20f);
                }

                var node = UiFactory.AddOverlay(row, "Node", ProceduralTextures.Circle(), reached ? UiTheme.Selected : UiTheme.ButtonQuiet);
                UiFactory.Pin(node.rectTransform, 0f, 0.5f, 8f, 0f, 84f, 84f);
                var number = UiFactory.Label(node.transform, "Number", tier.ToString(CultureInfo.InvariantCulture), 32, reached ? UiTheme.SelectedText : UiTheme.Muted, TextAnchor.MiddleCenter, true);
                UiFactory.Stretch(number.rectTransform);
                PassCell(row, tier, session.GoalCoins(pass.FreeCoins(tier)), pass.FreeGems(tier), reached, pass.IsFreeClaimed(tier));
                if (tier == Mathf.Max(1, pass.Tier) && pass.Tier > 3 && ready < 2) scrollTarget = row;
            }
        }

        private void PassCell(RectTransform row, int tier, int coins, int gems, bool open, bool claimed)
        {
            var ready = open && !claimed;
            var face = UiFactory.Surface(row, "Free", 30, ready ? UiTheme.ButtonPrimary : claimed ? UiTheme.InfoFill : UiTheme.Card, ready ? 0.16f : claimed ? 0f : 0.07f, ready ? 8f : 0f);
            var cell = (RectTransform)face.transform.parent;
            UiFactory.Anchor(cell, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f));
            cell.offsetMin = new Vector2(116f, 0f);
            cell.offsetMax = Vector2.zero;
            var x = RewardChips(face.transform, 20f, 0f, coins, 0, 0, 0, true, gems);
            if (ready) foreach (var label in face.GetComponentsInChildren<Text>()) label.color = UiTheme.PrimaryText;
            else if (!claimed) UiFactory.Pin(UiFactory.Glyph(face.transform, "lock", UiTheme.Muted, 34f).rectTransform, 1f, 0.5f, -20f, 0f, 34f, 34f);
            else UiFactory.Pin(UiFactory.Glyph(face.transform, "check", AccessibilitySettings.HighContrast ? UiTheme.Accent : UiTheme.OnTint(UiTheme.Mint), 48f).rectTransform, 1f, 0.5f, -20f, 0f, 48f, 48f);
            if (!ready) return;
            var claimText = UiFactory.Label(face.transform, "Claim", "Claim", 32, UiTheme.PrimaryText, TextAnchor.MiddleRight, true);
            Place(claimText.rectTransform, 0f, 1f, x - 14f, -24f, 0f, 0f);
            UiFactory.Fit(claimText);

            UiFactory.MakeButton(cell.gameObject, face, face.rectTransform, 8f, () => SheetAction(() =>
            {
                Click();
                var claim = game.Session.ClaimPassTier(tier, false);
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(claim.ok);
                ShowBanner(claim.ok ? "Tier " + tier + " claimed: " + RewardText(coins, 0, 0, 0, gems) : "This tier is not open yet.");
            }));
        }

        // ---------- Shop ----------

        private static string SkuIcon(ShopSku sku)
        {
            switch (sku.id)
            {
                case "shield-pair": return "shield";
                case "coins-pouch": return "pouch";
                case "coins-bag": return "bag";
                case "push-refill": return "refill";
                case "rocco-skin": return "skin";
                case "golden-dominoes": return "goldstone";
                default: return "shop";
            }
        }

        private static string SkuDetail(ShopSku sku)
        {
            if (!string.IsNullOrEmpty(sku.cosmetic)) return "A new look, yours forever";
            return RewardText(sku.coins, sku.cards, sku.shields, sku.pushes);
        }

        private void BuildShopSheet(RectTransform content)
        {
            var session = game.Session;
            Hero(content, "gem", UiText.FormatNumber(session.Gems) + " gems", "No ads, no real money. Earn more from quests, puzzles and building.");
            ShopSection(content, "Help", sku => string.IsNullOrEmpty(sku.cosmetic) && sku.coins == 0);
            ShopSection(content, "Coins", sku => sku.coins > 0);
            ShopSection(content, "Looks", sku => !string.IsNullOrEmpty(sku.cosmetic));
            Note(content, "You can spend up to " + game.Config.shop.dailySpendCapGems + " gems a day; today you have spent " + session.Shop.SpendTodayGems + ".");
        }

        private void ShopSection(RectTransform content, string title, Predicate<ShopSku> wanted)
        {
            RectTransform row = null;
            foreach (var sku in game.Config.shop.skus)
            {
                if (sku == null || !wanted(sku)) continue;
                if (row == null) Section(content, title);
                if (row == null || row.childCount == 2) row = TileRow(content, 340f);
                SkuTile(row, sku);
            }
        }

        private void SkuTile(Transform row, ShopSku sku)
        {
            var session = game.Session;
            var owned = sku.oneTime && session.Shop.IsOwned(sku.id);
            var available = session.Shop.IsAvailable(sku, session.FirstSocialWin);
            var shortBy = sku.gems - session.Gems;
            var face = UiFactory.Card(row, "Sku:" + sku.id, 38);
            var art = UiFactory.RichIcon(face.transform, "Icon", SkuIcon(sku), 132f);
            UiFactory.Pin(art.rectTransform, 0.5f, 1f, 0f, -18f, 132f, 132f);
            var title = UiFactory.Label(face.transform, "Title", sku.name, 29, UiTheme.Text, TextAnchor.MiddleCenter, true);
            Place(title.rectTransform, 0.42f, 0.55f, 12f, -12f, 0f, 0f);
            UiFactory.Fit(title);
            // Not enough gems is said here, before a tap can fail.
            var detail = UiFactory.Label(face.transform, "Detail", owned ? "Yours" : !available ? "Not available yet" : shortBy > 0 ? shortBy + " more gems needed" : SkuDetail(sku), UiTheme.Tiny, UiTheme.Muted, TextAnchor.MiddleCenter);
            Place(detail.rectTransform, 0.32f, 0.42f, 10f, -10f, 0f, 0f);
            UiFactory.Fit(detail, 0.7f);
            var button = UiFactory.ButtonDark(face.transform, "Buy", owned ? "Owned" : UiText.FormatNumber(sku.gems), () => { Click(); ConfirmPurchase(sku); }, 33);
            var rect = (RectTransform)button.transform;
            UiFactory.Anchor(rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));
            rect.offsetMin = new Vector2(16f, 16f);
            rect.offsetMax = new Vector2(-16f, 16f + UiFactory.Tall(84f));
            if (!owned) UiFactory.AddButtonIcon(button, "gem", 46f);
            UiFactory.SetButtonInteractable(button, available && !owned && shortBy <= 0);
        }

        private void ConfirmPurchase(ShopSku sku)
        {
            var price = "This uses " + sku.gems + " of your " + game.Session.Gems + " gems.";
            ShowConfirm(SkuIcon(sku), "Get " + sku.name + "?", SkuDetail(sku) + ".\n" + price, "Get it", "Not now", () => SheetAction(() =>
            {
                var result = game.Session.PurchaseSku(sku.id);
                if (!result.ok) { ShowBanner(PurchaseError(result.error)); return; }
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(true);
                if (sku.coins + sku.cards + sku.shields + sku.pushes > 0) ShowRewardDialog(sku.name, sku.coins, sku.cards, sku.shields, sku.pushes);
                else
                {
                    game.ApplyCosmetics();
                    PlayHudCelebration(true);
                    ShowBanner(sku.name + " is yours! Take a look at the board.");
                }
            }));
        }

        private const string PushesFullText = "Your pushes are already full. Use one first.";

        private static string PurchaseError(string error)
        {
            switch (error)
            {
                case "NotEnoughGems": return "You need more gems for this.";
                case "PushesFull": return PushesFullText;
                case "ShieldsFull": return "You have no room for more shields yet.";
                case "SpendCapReached": return "You reached today's gem limit. Come back tomorrow.";
                case "AlreadyOwned": return "You already own this.";
                case "LockedUntilFirstSocialWin": return "This opens after your first raid or wreck.";
                default: return "This could not be bought right now.";
            }
        }

        // ---------- Guild ----------

        private void BuildGuildSheet(RectTransform content)
        {
            var session = game.Session;
            var guild = session.Guild;
            var perLevel = game.Config.guild.chestXpPerLevel;
            Hero(content, "chestbig", "Guild chest, level " + guild.ChestLevel, perLevel - guild.GuildXp % perLevel + " XP to the next level. Helping fills it.", guild.GuildXp % perLevel / (float)perLevel);
            var row = Row(content, "card", UiTheme.Mint, "Ask for a card", "Your guild sends one, once a day", 270f);
            if (guild.CanRequest) RowButton(row, "Ask", true, () => SheetAction(() =>
            {
                var action = game.Session.RequestGuildCard();
                ShowBanner(action.ok ? "Your guild sent " + RewardText(0, action.cards, 0, 0) + "!" : "You already asked today.");
            }));
            else DoneMark(row, "Done today");
            row = Row(content, "gift", UiTheme.Pink, "Send a gift", game.Config.guild.requestCoins + " coins to a guild pal, once a day", 270f);
            if (guild.CanGift) RowButton(row, "Send", true, () => SheetAction(() =>
            {
                var action = game.Session.GiftGuildCoins();
                ShowBanner(action.ok ? "Gift sent: " + action.coins + " coins" : "You already sent a gift today.");
            }));
            else DoneMark(row, "Done today");

            Section(content, "Guild chat");
            var phrases = game.Config.guild.quickChat != null ? game.Config.guild.quickChat.Length : 0;
            for (var i = 0; i < Mathf.Min(3, phrases); i++)
            {
                var bubble = (RectTransform)UiFactory.Card(content, "Chat", 34).transform.parent;
                UiFactory.PreferredHeight(bubble.gameObject, UiFactory.Tall(84f));
                var text = UiFactory.Label(bubble, "Text", guild.QuickChat(i), UiTheme.Body, UiTheme.Text, TextAnchor.MiddleLeft);
                Place(text.rectTransform, 0f, 1f, 32f, -32f, 0f, 0f);
                UiFactory.Fit(text);
            }

            var roster = guild.Roster();
            Section(content, roster.Count + " members");
            for (var i = 0; i < roster.Count; i++) PersonRow(content, roster[i].Replace(" [Preview]", string.Empty), "Sample member", (i + 1).ToString(CultureInfo.InvariantCulture), i, false, null);
        }

        private static readonly Color[] PersonColors = { UiTheme.Violet, UiTheme.Mint, UiTheme.Pink, UiTheme.Blue, UiTheme.Coral };

        // One person in a list: coloured disc, name, and an optional value on the right.
        private static void PersonRow(RectTransform content, string name, string detail, string mark, int hue, bool you, string value)
        {
            var face = UiFactory.Surface(content, "Person", 30, you ? UiTheme.Selected : UiTheme.Card, 0.07f);
            var root = (RectTransform)face.transform.parent;
            UiFactory.PreferredHeight(root.gameObject, UiFactory.Tall(100f));
            var color = PersonColors[hue % PersonColors.Length];
            var disc = UiFactory.AddOverlay(root, "Disc", ProceduralTextures.Circle(), you && !AccessibilitySettings.HighContrast ? UiTheme.Accent : UiTheme.Tint(color));
            UiFactory.Pin(disc.rectTransform, 0f, 0.5f, 20f, 0f, 68f, 68f);
            var initial = UiFactory.Label(disc.transform, "Mark", mark, 32, you && !AccessibilitySettings.HighContrast ? UiTheme.AccentText : UiTheme.OnTint(color), TextAnchor.MiddleCenter, true);
            UiFactory.Stretch(initial.rectTransform);
            UiFactory.Fit(initial);
            var title = UiFactory.Label(root, "Name", name, UiTheme.Body, you ? UiTheme.SelectedText : UiTheme.Text, detail == null ? TextAnchor.MiddleLeft : TextAnchor.LowerLeft, true);
            Place(title.rectTransform, detail == null ? 0f : 0.46f, 1f, 108f, -220f, 0f, detail == null ? 0f : -8f);
            UiFactory.Fit(title);
            if (detail != null)
            {
                var sub = UiFactory.Label(root, "Detail", detail, UiTheme.Tiny, you ? UiTheme.SelectedText : UiTheme.Muted, TextAnchor.UpperLeft);
                Place(sub.rectTransform, 0f, 0.46f, 108f, -220f, 6f, 0f);
                UiFactory.Fit(sub);
            }

            if (string.IsNullOrEmpty(value)) return;
            var amount = UiFactory.Label(root, "Value", value, UiTheme.Body, you ? UiTheme.SelectedText : UiTheme.Text, TextAnchor.MiddleRight, true);
            Place(amount.rectTransform, 0f, 1f, 0f, -28f, 0f, 0f);
        }

        // ---------- League ----------

        private void BuildLeagueSheet(RectTransform content)
        {
            var session = game.Session;
            var league = session.League;
            var config = game.Config.league;
            var rank = league.Rank;
            Hero(content, "league", "You are number " + rank, league.Crowns + " crowns this week, " + config.size + " players");
            if (league.RewardReady) RowButton(Row(content, "coin", UiTheme.Gold, "Last week: rank " + league.PendingRank, UiText.FormatNumber(session.GoalCoins(config.tierCoins[league.TierIndex(league.PendingRank)])) + " coins", 270f), "Claim", true, () => SheetAction(() =>
            {
                var result = game.Session.ClaimLeagueReward();
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(result.ok);
                ShowBanner(result.ok ? "League reward: +" + UiText.FormatNumber(result.coins) + " coins" : "Nothing to claim yet.");
            }));
            Row(content, "events", UiTheme.Violet, "Week ends in " + FormatSeconds((int)(league.WeekEndsUtc(session.Clock()) - session.Clock()).TotalSeconds), UiText.FormatNumber(session.GoalCoins(config.tierCoins[league.TierIndex(rank)])) + " coins at your rank");

            Section(content, "Prizes");
            var prizes = TileRow(content, 164f);
            for (var i = 0; i < config.tierCoins.Length; i++)
            {
                var mine = i == league.TierIndex(rank);
                var tile = UiFactory.Surface(prizes, "Prize", 30, mine ? UiTheme.Selected : UiTheme.Card, 0.08f);
                var from = i == 0 ? 1 : config.tierMaxRanks[i - 1] + 1;
                var name = UiFactory.Label(tile.transform, "Ranks", from == config.tierMaxRanks[i] ? "Top " + from : from + " to " + config.tierMaxRanks[i], UiTheme.Tiny, mine ? UiTheme.SelectedText : UiTheme.Muted, TextAnchor.MiddleCenter);
                Place(name.rectTransform, 0.68f, 1f, 8f, -8f, 0f, -6f);
                UiFactory.Fit(name);
                var coin = UiFactory.RichIcon(tile.transform, "Coin", "coin", 58f);
                coin.rectTransform.anchoredPosition = new Vector2(0f, 6f);
                var amount = UiFactory.Label(tile.transform, "Amount", UiText.FormatNumber(session.GoalCoins(config.tierCoins[i])), 30, mine ? UiTheme.SelectedText : UiTheme.Text, TextAnchor.MiddleCenter, true);
                Place(amount.rectTransform, 0f, 0.32f, 8f, -8f, 6f, 0f);
                UiFactory.Fit(amount);
            }

            Section(content, "This week");
            var others = league.Others();
            for (var i = 1; i <= 10; i++) LeagueRow(content, i, rank, others);
            if (rank > 11) LeagueRow(content, rank - 1, rank, others); // the one to overtake next
            if (rank > 10) LeagueRow(content, rank, rank, others);
            Note(content, "Earn crowns by upgrading landmarks, winning raids and reaching event milestones.");
        }

        private void LeagueRow(RectTransform content, int place, int rank, List<(int index, int crowns)> others)
        {
            var you = place == rank;
            var other = you ? (index: 0, crowns: game.Session.League.Crowns) : others[place < rank ? place - 1 : place - 2];
            PersonRow(content, you ? "You" : UiContent.LeagueName(other.index), null, place.ToString(CultureInfo.InvariantCulture), place, you, other.crowns + " crowns");
        }

        // ---------- How rewards work ----------

        private void BuildHowSheet(RectTransform content)
        {
            var config = game.Config;
            Explain(content, "push", UiTheme.Coral, "Every push", "The lane you pick changes the odds: Fortune pays coins, Guard brings shields, Relics bring cards and dust. From the second world on, the third step of a landmark also takes shields and the last one relic dust, so the next building tells you which lane you need. The result is decided before the dominoes start to fall, so skipping never changes it.");
            Explain(content, "sign_fire", UiTheme.Coral, "Element combo", "Every push hides four random elements. Tap as the wave reaches each big stone: a good tap adds " + config.combo.goodPercent + "% to the coins of the push, a perfect one " + config.combo.perfectPercent + "%. The same element in a row adds " + config.combo.pairPercent + "%, " + config.combo.triplePercent + "% or " + config.combo.fourPercent + "%. All four different add " + config.combo.harmonyPercent + "%. Every push pays some coins, so a combo is always worth it. All four different or four the same also give a card on Relics and a shield on Guard. Skip ends it.");
            Explain(content, "sign_air", UiTheme.Blue, "Element storms", "A good tap adds 1 energy to its element, a perfect one 2. At " + config.combo.stormEnergy + " your next push is a storm, or tap the four signs on the home screen to save it for a charged push: all four big stones carry that element. Catch them all for the full " + config.combo.fourPercent + "%.");
            Explain(content, "star", UiTheme.Violet, "Big wins are guaranteed", "A big win comes within " + config.pity.bigMomentWithinPushes + " pushes, and something useful within " + config.pity.meaningfulWithinPushes + ". The countdown is always on the home screen.");
            Explain(content, "flame", UiTheme.Pink, "Charged pushes", "Every " + game.Session.ChargeMax + " pushes you get a stronger one. More than 60% of them are big wins.");
            Explain(content, "raid", UiTheme.Coral, "Raids", "Rivals are computer players, never real people. A raid takes " + (config.rivals.stealShareBp / 100f).ToString("0.#", CultureInfo.InvariantCulture) + "% of a vault, up to " + UiText.FormatNumber(config.rivals.stealCapCoins) + " coins. Revenge within " + config.raid.revengeHours + " hours adds " + config.raid.revengeBonusBp / 100 + "%.");
            Explain(content, "shield", UiTheme.Blue, "Shields", "You can hold " + config.shields.cap + ". Rivals may attack while you are away; each shield blocks one attack and pays " + config.incoming.blockRewardCoins + " coins. A shield that does not fit pays " + config.rewards.shieldOverflowCoins + ".");
            Explain(content, "world", UiTheme.Mint, "Tours", "After the last world a new tour begins. Landmarks cost more each time, and pushes and raids pay more too.");
            Explain(content, "shop", UiTheme.Mint, "Fair play", "No real-money purchases and no ads. Gems come from playing: quests, puzzles, landmarks, levels and the pass. Everything in the shop shows exactly what you get.");
        }

        private void BuildPrivacySheet(RectTransform content)
        {
            Explain(content, "shield", UiTheme.Blue, "It stays on your device", "Your progress and settings are saved on this device only. There is no account and no sign-in.");
            Explain(content, "how", UiTheme.Blue, "Nothing is sent", "The game works offline. It does not collect, send or sell personal data, and it has no ads.");
            Explain(content, "world", UiTheme.Blue, "You are in control", "Settings, Start over erases all progress. Removing the game removes its files too.");
        }

        // ---------- World ----------

        private void BuildWorldSheet(RectTransform content)
        {
            var session = game.Session;
            var kingdom = session.Kingdom;
            Hero(content, "world" + kingdom.WorldIndex, kingdom.WorldName + (kingdom.Tour > 0 ? ", tour " + (kingdom.Tour + 1) : string.Empty), kingdom.CompletedLandmarks + " of " + kingdom.Landmarks.Count + " landmarks finished", kingdom.CompletedLandmarks / (float)Mathf.Max(1, kingdom.Landmarks.Count));
            for (var i = 0; i < kingdom.Landmarks.Count; i++)
            {
                var landmark = kingdom.Landmarks[i];
                var index = i;
                var complete = landmark.step >= landmark.steps.Length && !landmark.damaged;
                var cost = landmark.damaged ? game.Config.incoming.repairCoins : complete ? 0 : landmark.steps[landmark.step];
                var needShields = kingdom.ShieldsFor(landmark);
                var needDust = kingdom.DustFor(landmark);
                var affordable = !complete && cost <= session.Coins && needShields <= session.Shields && needDust <= session.Album.Dust;
                var row = Row(content, landmark.damaged ? "raid" : LandmarkIcon(kingdom.WorldIndex, i), landmark.damaged ? UiTheme.Coral : UiTheme.Mint, landmark.name, " ", 270f, 146f);
                var status = row.Find("Detail");
                if (landmark.damaged) status.GetComponent<Text>().text = "Damaged. Repair it to go on.";
                else
                {
                    var pips = (RectTransform)UiFactory.Pips(row, landmark.step, landmark.steps.Length, 28f, UiTheme.Mint, UiTheme.Track, 10f)[0].transform.parent;
                    UiFactory.Pin(pips, 0f, 0.5f, 144f, -28f, pips.sizeDelta.x, 28f);
                    if (needShields + needDust > 0)
                    {
                        // The other half of the price: coral while it is missing.
                        var have = needShields > 0 ? session.Shields : session.Album.Dust;
                        var need = needShields + needDust;
                        var x = 168f + pips.sizeDelta.x;
                        UiFactory.Pin(UiFactory.RichIcon(row, "Material", needShields > 0 ? "shield" : "dust", 42f).rectTransform, 0f, 0.5f, x, -28f, 42f, 42f);
                        var label = UiFactory.Label(row, "MaterialText", Mathf.Min(have, need) + "/" + need, UiTheme.Body, have < need ? UiTheme.Coral : UiTheme.Text, TextAnchor.MiddleLeft, true);
                        UiFactory.Pin(label.rectTransform, 0f, 0.5f, x + 50f, -28f, 130f, 44f);
                    }
                }

                if (complete) { DoneMark(row, "Finished"); continue; }
                var button = RowButton(row, UiText.FormatNumber(cost), true, () => SheetAction(() => game.RequestUpgradeLandmark(index)), 220f);
                UiFactory.AddButtonIcon(button, "coin", 50f);
                UiFactory.SetButtonInteractable(button, affordable && !game.Busy);
            }

            Section(content, "The journey");
            for (var w = 0; w < kingdom.Worlds.Count; w++)
            {
                var world = kingdom.Worlds[w];
                var here = w == kingdom.WorldIndex;
                var locked = w > kingdom.WorldIndex;
                var lore = UiContent.WorldLore(w);
                var cut = lore.IndexOf(" - ", StringComparison.Ordinal);
                if (cut >= 0) lore = lore.Substring(cut + 3);
                cut = lore.IndexOf(". ", StringComparison.Ordinal);
                if (cut >= 0) lore = lore.Substring(0, cut + 1);
                lore = lore.Substring(0, 1).ToUpperInvariant() + lore.Substring(1);
                var row = Row(content, "world" + w, UiTheme.Mint, world.name, lore, locked ? 110f : 220f, 158f);
                if (locked)
                {
                    UiFactory.Pin(UiFactory.Glyph(row, "lock", UiTheme.Muted, 48f).rectTransform, 1f, 0.5f, -34f, 0f, 48f, 48f);
                    row.Find("Plate/Icon").GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.45f);
                }
                else if (here)
                {
                    var pill = UiFactory.Pill(row, "Here", "Here now", UiTheme.ButtonDark, Color.white, UiTheme.Tiny, 50f);
                    UiFactory.Pin(pill, 1f, 0.5f, -28f, 0f, pill.sizeDelta.x, 50f);
                }
                else DoneMark(row, "Finished");
            }
        }

        // The first two worlds have a relic for every landmark; its picture doubles as the landmark's.
        private static readonly int[] LandmarkRelics = { 3, 2, 1, 7, 5, 6, 9, 10, 11, 12, 13, 14 };

        private static string LandmarkIcon(int world, int landmark)
        {
            var index = world * 6 + landmark;
            return index < LandmarkRelics.Length ? "card" + LandmarkRelics[index] : "world" + world;
        }

        // ---------- Settings ----------

        private void BuildSettingsSheet(RectTransform content)
        {
            Section(content, "Audio");
            ToggleRow(content, "Sound", null, AccessibilitySettings.AudioEnabled, () => AccessibilitySettings.AudioEnabled = !AccessibilitySettings.AudioEnabled);
            StepperRow(content, "Master volume", AccessibilitySettings.MasterVolume, v => AccessibilitySettings.MasterVolume = v);
            StepperRow(content, "Music", AccessibilitySettings.MusicVolume, v => AccessibilitySettings.MusicVolume = v);
            StepperRow(content, "Effects", AccessibilitySettings.SfxVolume, v => AccessibilitySettings.SfxVolume = v);
            StepperRow(content, "Buttons", AccessibilitySettings.UiVolume, v => AccessibilitySettings.UiVolume = v);

            Section(content, "Comfort");
            StepperRow(content, "Text size", (AccessibilitySettings.TextSizeStep + 1f) / 3f, v => AccessibilitySettings.TextSizeStep = Mathf.Clamp(Mathf.RoundToInt(v * 3f) - 1, 0, 2),
                new[] { "Small", "Normal", "Large" }[Mathf.Clamp(AccessibilitySettings.TextSizeStep, 0, 2)]);
            ToggleRow(content, "High contrast", "Black and yellow, strong outlines", AccessibilitySettings.HighContrast, () => AccessibilitySettings.HighContrast = !AccessibilitySettings.HighContrast);
            ToggleRow(content, "Reduced motion", "Less movement and no timing game", AccessibilitySettings.ReducedMotion, () => AccessibilitySettings.ReducedMotion = !AccessibilitySettings.ReducedMotion);
            ToggleRow(content, "Vibration", null, AccessibilitySettings.HapticsEnabled, () => AccessibilitySettings.HapticsEnabled = !AccessibilitySettings.HapticsEnabled);
            ToggleRow(content, "Faster topples", "Dominoes fall at higher speed", AccessibilitySettings.AutoFast, () => AccessibilitySettings.AutoFast = !AccessibilitySettings.AutoFast);

            Section(content, "Privacy and help");
            ToggleRow(content, "Share play statistics", "Kept on this device. Nothing is sent.", AccessibilitySettings.AnalyticsConsent, () => AccessibilitySettings.AnalyticsConsent = !AccessibilitySettings.AnalyticsConsent);
            RowButton(Row(content, null, UiTheme.Ink, "How rewards work", "Odds, limits and fair play", 260f, 128f), "Open", false, () => OpenSheet("how"));
            RowButton(Row(content, null, UiTheme.Ink, "Privacy", "What the game keeps, and where", 260f, 128f), "Open", false, () => OpenSheet("privacy"));
            // Dev tools (free gems, state overlay) ship only in development builds.
            if (Debug.isDebugBuild) RowButton(Row(content, null, UiTheme.Ink, "Developer tools", "Test gems, wrecks and performance", 260f, 128f), "Open", false, () => OpenSheet("dev"));
            RowButton(Row(content, null, UiTheme.Ink, "Start over", "Deletes all progress on this device", 260f, 128f), "Reset", false, ConfirmReset);
        }

        private void ToggleRow(RectTransform content, string label, string detail, bool current, Action toggle)
        {
            var row = Row(content, null, UiTheme.Ink, label, detail, 190f, detail == null ? 112f : 128f);
            var control = UiFactory.Switch(row, "Toggle", current, () =>
            {
                Click();
                SheetAction(toggle);
            });
            UiFactory.Pin((RectTransform)control.transform, 1f, 0.5f, -28f, 0f, 132f, 72f);
        }

        private void StepperRow(RectTransform content, string label, float current, Action<float> set, string valueText = null)
        {
            var row = Row(content, null, UiTheme.Ink, label, null, 432f, 128f);
            StepperButton(row, "minus", -304f, current > 0.01f && (valueText == null || AccessibilitySettings.TextSizeStep > 0), () => set(Mathf.Clamp01(current - (valueText == null ? 0.2f : 0.34f))));
            var value = UiFactory.Label(row, "Value", valueText ?? Mathf.RoundToInt(current * 100f) + "%", 32, UiTheme.Text, TextAnchor.MiddleCenter, true);
            UiFactory.Pin(value.rectTransform, 1f, 0.5f, -136f, 0f, 160f, 72f);
            UiFactory.Fit(value);
            StepperButton(row, "plus", -24f, current < 0.99f, () => set(Mathf.Clamp01(current + (valueText == null ? 0.2f : 0.34f))));
        }

        private void StepperButton(RectTransform row, string glyph, float x, bool enabled, Action apply)
        {
            var button = UiFactory.IconButton(row, glyph, glyph, UiTheme.ButtonQuiet, enabled ? UiTheme.QuietText : UiTheme.DisabledText, () =>
            {
                Click();
                SheetAction(apply);
            }, 104f);
            UiFactory.Pin((RectTransform)button.transform, 1f, 0.5f, x, 0f, 104f, 104f);
            button.interactable = enabled;
            if (!enabled) button.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
        }

        private void BuildDevSheet(RectTransform content)
        {
            Note(content, game.DebugSnapshot());
            DevRow(content, "Performance overlay", "Frame rate, worst frame, memory (F3)", perfVisible ? "Hide" : "Show", () =>
            {
                perfVisible = !perfVisible;
                perfBack.gameObject.SetActive(perfVisible);
            });
            DevRow(content, "Incoming wreck", "Tests shield, repair and revenge", "Run", () => game.RequestIncomingWreck());
            DevRow(content, "Daily cycle", "Rival vaults grow, pushes refill", "Run", () => game.RequestDailyCycle());
            DevRow(content, "Test gems", "For the shop", "+100", () =>
            {
                game.Session.AddGems(100);
                ShowBanner("+100 test gems");
            });
        }

        private void DevRow(RectTransform content, string title, string detail, string action, Action run)
        {
            RowButton(Row(content, null, UiTheme.Ink, title, detail, 260f, 128f), action, false, () => SheetAction(run));
        }

        // ---------- Awards ----------

        private void BuildAwardsSheet(RectTransform content)
        {
            var session = game.Session;
            var views = session.AchievementViews();
            var claimed = session.Achievements.ClaimedCount;
            var ready = session.ReadyAchievementCount();
            Hero(content, "trophy", claimed + " of " + views.Count + " awards", ready > 0 ? ready + " ready to claim" : "Keep playing to earn the next one", claimed / (float)Mathf.Max(1, views.Count));
            if (ready > 1) ClaimAllButton(content, ready, () =>
            {
                int coins = 0, cards = 0, shields = 0, pushes = 0;
                foreach (var view in views)
                {
                    if (!view.ready) continue;
                    var claim = session.ClaimAchievement(view.id);
                    if (!claim.ok) continue;
                    coins += claim.coins;
                    cards += claim.cards;
                    shields += claim.shields;
                    pushes += claim.pushes;
                }

                ShowRewardDialog("Awards claimed!", coins, cards, shields, pushes);
            });

            // Ready first, then in progress, then done.
            foreach (var view in views) if (view.ready) AwardRow(content, view);
            foreach (var view in views) if (!view.ready && !view.claimed) AwardRow(content, view);
            foreach (var view in views) if (view.claimed) AwardRow(content, view);
        }

        private void ClaimAllButton(RectTransform content, int count, Action claim)
        {
            PanelButton(content, UiFactory.ButtonPrimary(content, "ClaimAll", "Claim all " + count, () => SheetAction(() =>
            {
                Click();
                if (game.AudioDirector != null) game.AudioDirector.PlayRedeem(true);
                claim();
            })));
        }

        private void AwardRow(RectTransform content, DominoRush.Features.Progression.AchievementView view)
        {
            RewardRow(content, MetricIcon(view.metric), view.name, view.coins, view.cards, view.shields, view.pushes, view.progress, view.target, view.claimed, () =>
            {
                var claim = game.Session.ClaimAchievement(view.id);
                if (!claim.ok) { ShowBanner("This award is not earned yet."); return; }
                if (game.AudioDirector != null)
                {
                    game.AudioDirector.PlayQuestComplete();
                    game.AudioDirector.PlayRedeem(true);
                }

                ShowBanner(claim.name + " claimed!");
            }, view.description);
        }
    }
}
