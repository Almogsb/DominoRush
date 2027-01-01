using System.Collections;
using System.IO;
using DominoRush.Core.Boot;
using DominoRush.Features.Tumble;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DominoRush.Tests.PlayMode
{
    public sealed class GreyboxPlayModeTests
    {
        private string saveDirectory;

        [OneTimeSetUp]
        public void UseTemporarySaveFolder()
        {
            Assert.IsNull(Object.FindFirstObjectByType<GreyboxGame>(), "the game must not start before the temporary save folder is set");
            saveDirectory = Path.Combine(Path.GetTempPath(), "domino-playmode-" + System.Guid.NewGuid().ToString("N"));
            GreyboxGame.SaveDirectoryOverride = saveDirectory;
        }

        [OneTimeTearDown]
        public void RemoveTemporarySaveFolder()
        {
            // The game goes first: a live one would write into the folder again on quit.
            foreach (var game in Object.FindObjectsByType<GreyboxGame>(FindObjectsSortMode.None)) Object.DestroyImmediate(game.gameObject);
            GreyboxGame.SaveDirectoryOverride = null;
            if (saveDirectory != null && Directory.Exists(saveDirectory)) Directory.Delete(saveDirectory, true);
        }

        [UnityTest]
        public IEnumerator BootstrapCommitsFtueWithChoiceSkipAndSave()
        {
            var previousTimeScale = Time.timeScale;
            Time.timeScale = 4f;
            try
            {
                var game = Object.FindFirstObjectByType<GreyboxGame>();
                if (game == null)
                {
                    var go = new GameObject("TestGreybox");
                    game = go.AddComponent<GreyboxGame>();
                    yield return null;
                }

                Assert.AreEqual(saveDirectory, game.SaveStore.DirectoryPath, "tests never use the player's save");
                game.RequestReset();
                yield return null;

                Assert.IsNotNull(game.Config, "config not loaded");
                Assert.IsNotNull(game.Session, "session not created");
                Assert.IsNotNull(game.World, "world not built");
                Assert.IsNotNull(game.Hud, "HUD not created");
                Assert.IsNotNull(UnityEngine.EventSystems.EventSystem.current, "EventSystem present for pointer input");
                Assert.IsNotNull(game.MainCamera, "camera missing");
                Assert.AreEqual("g0-tumble-v5", game.Config.configVersion);
                Assert.AreEqual(6, game.World.landmarks.Count);
                Assert.AreEqual(game.World.roccoOutfits.Count, game.World.roccoHats.Count, "every outfit has its hat");
                foreach (var hat in game.World.roccoHats.Values) Assert.AreEqual(game.World.roccoHead, hat.transform.parent, "a hat turns with the head");
                var tailTip = game.World.roccoHead.parent.InverseTransformPoint(game.World.roccoTail.TransformPoint(Vector3.forward * 1.5f));
                Assert.Less(tailTip.z, 0f, "the tail stays behind the body");
                Assert.GreaterOrEqual(game.World.dominoes.Count, 40);
                Assert.AreEqual(3, game.World.rivals.Count);
                Assert.AreEqual(game.Config.pushes.start, game.Session.Pushes);
                Assert.AreEqual(0, game.Session.TotalPushes);

                var expected = new[] { "coinsLarge", "coinsMedium", "raid", "relic", "shield" };
                var expectedPushes = game.Config.pushes.start;
                for (var i = 0; i < 5; i++)
                {
                    game.RequestPush();
                    yield return WaitSettled(game);
                    expectedPushes--;
                    Assert.AreEqual(expected[i], game.Session.LastResult.outcome, "push " + (i + 1));
                    Assert.AreEqual(expectedPushes, game.Session.Pushes, "pushes after push " + (i + 1));
                    Assert.AreEqual(i + 1, game.Session.Charge, "charge after push " + (i + 1));

                    Assert.AreEqual(i == 4, game.ShowInviteTeaser, "the closing dialog waits for the fifth push, not push " + (i + 1));
                    if (i == 3) Assert.IsTrue(game.ShowFtueOverlay && game.FtueStageKey == "first_relic", "the relic tip follows the first relic");
                    if (i == 0)
                    {
                        Assert.IsTrue(game.ShowFtueOverlay && game.FtueStageKey == "first_upgrade", "the build tip follows the first coins");
                        var index = game.Session.CheapestBuildable();
                        Assert.GreaterOrEqual(index, 0, "expected an affordable landmark after the first push");
                        game.RequestUpgradeLandmark(index);
                        yield return null;
                        Assert.AreEqual(1, game.Session.Upgrades, "landmark upgrade count");
                        Assert.IsFalse(game.ShowFtueOverlay, "no tip about a raid before there is one");
                        Assert.IsTrue(game.Ftue.Has("first_upgrade"), "first_upgrade timing recorded");
                        if (game.Session.Level > 1) expectedPushes += game.Config.levels.levelUpPushes;
                    }

                    if (i == 2)
                    {
                        Assert.IsTrue(game.Session.HasPendingToken, "raid token pending");
                        Assert.AreEqual("raid", game.PromptKind);
                        var targets = game.Session.RaidTargets();
                        Assert.AreEqual(3, targets.Count, "three raid targets");
                        Assert.IsTrue(targets.TrueForAll(t => t.sparring), "targets are computer players");
                        var pick = targets[1];
                        game.ResolvePendingTarget(pick.id);
                        yield return null;
                        Assert.IsFalse(game.Session.HasPendingToken, "token consumed after pick");
                        Assert.AreEqual(1, game.Session.RaidsLaunched, "one raid resolved");
                        Assert.AreEqual(pick.id, game.Session.LastRaidResolution.targetId, "chosen target used");
                        Assert.IsNull(game.PromptKind, "prompt closed");
                    }
                }

                Assert.IsTrue(game.Ftue.IsCoreLoopComplete, "FTUE incomplete: " + game.Ftue.Summary());
                Assert.IsNotNull(game.Hud.Controller, "UGUI controller missing");
                Assert.GreaterOrEqual(game.Hud.Controller.ButtonCount, 9, "UGUI HUD built from runtime buttons, before the lanes and quests appear");
                Assert.IsNotNull(GameObject.Find("RailEnergy"), "rail tiles are found by name");
                Assert.IsNull(GameObject.Find("RailQuests"), "quests wait until the lesson is over");
                foreach (var sheet in new[] { "hub", "raid", "album", "quests", "events", "pass", "shop", "privacy", "league", "world", "how", "awards", "settings" })
                {
                    game.Hud.Controller.OpenSheetByName(sheet);
                    yield return null;
                    Assert.AreEqual(sheet, game.Hud.OpenSheetName, "sheet reachable: " + sheet);
                    Assert.Greater(game.Hud.Controller.ButtonCount, 1, "sheet has controls: " + sheet);
                }

                game.Hud.Controller.CloseSheet();
                game.Hud.Controller.OpenSheetByName("guild");
                yield return null;
                Assert.IsNull(game.Hud.OpenSheetName, "the sample guild is switched off");
                game.Hud.Controller.OpenSheetByName("quests");
                yield return null;
                game.Hud.Controller.CloseSheet();
                yield return null;
                Assert.IsNull(game.Hud.OpenSheetName, "sheet closed");
                Assert.GreaterOrEqual(game.Session.Album.UniqueCards, 1);
                Assert.AreEqual(1, game.Session.Shields);
                Assert.AreEqual(0, game.Session.Reconcile(), "coin ledger reconcile");
                Assert.IsTrue(game.Session.Raids.Rivals.TrueForAll(rival => rival.sparring));
                Assert.AreEqual(5, game.Session.Charge, "charge meter full after five pushes");

                game.RequestIncomingWreck();
                yield return null;
                Assert.AreEqual(0, game.Session.Shields, "shield consumed by incoming wreck");
                Assert.AreEqual(1, game.Session.IncomingBlocked);
                Assert.IsTrue(game.Session.RevengeActive, "revenge granted after incoming hit");
                Assert.AreEqual(0, game.Session.Reconcile(), "coin ledger reconcile after wreck");

                game.Session.RefillPushes();
                game.RequestPush();
                yield return WaitSettled(game);
                Assert.IsTrue(game.Session.LastResult.charged, "charged push path exercised");
                var line = game.World.dominoes;
                Assert.Greater(Quaternion.Angle(line[10].pivot.rotation, line[10].restRotation), 5f, "the line has fallen");
                yield return new WaitForSeconds(3.5f);
                Assert.IsTrue(line.TrueForAll(stone => Quaternion.Angle(stone.pivot.rotation, stone.restRotation) < 0.1f), "the line stands up again for the next push");

                game.SaveNow();
                var coinsBefore = game.Session.Coins;
                var pushesBefore = game.Session.Pushes;
                var totalBefore = game.Session.TotalPushes;
                var shieldBefore = game.Session.Shields;

                Object.Destroy(game.gameObject);
                yield return null;
                yield return null;

                var reloaded = new GameObject("TestReloaded").AddComponent<GreyboxGame>();
                yield return null;
                yield return null;
                Assert.AreEqual(coinsBefore, reloaded.Session.Coins, "saved coins restored");
                Assert.AreEqual(pushesBefore, reloaded.Session.Pushes, "saved pushes restored");
                Assert.AreEqual(totalBefore, reloaded.Session.TotalPushes, "saved progress restored");
                Assert.AreEqual(shieldBefore, reloaded.Session.Shields, "saved shields restored");
                Assert.AreEqual(0, reloaded.Session.Reconcile(), "restored ledger reconciles");

                reloaded.RequestReset();
                yield return null;
                Assert.AreEqual(reloaded.Config.pushes.start, reloaded.Session.Pushes);
                Assert.AreEqual(0, reloaded.Session.Coins);
                Assert.AreEqual(0, reloaded.Session.TotalPushes);
                Assert.IsFalse(reloaded.ShowInviteTeaser, "the lessons start over after deleting the progress");

                reloaded.RequestPush();
                var waitTimeout = 4f;
                while (reloaded.Director != null && !reloaded.Director.CanSkip && waitTimeout > 0f)
                {
                    waitTimeout -= Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.IsTrue(reloaded.Director.CanSkip, "skip available after 0.55s");
                var committedOutcome = reloaded.Session.LastResult.outcome;
                var skipAt = Time.realtimeSinceStartup;
                reloaded.RequestSkip();
                yield return WaitSettled(reloaded);
                var skipDuration = Time.realtimeSinceStartup - skipAt;
                Assert.IsFalse(reloaded.Busy, "skip settled the presentation");
                Assert.AreEqual(committedOutcome, reloaded.Session.LastResult.outcome, "skip never changes the committed result");
                Assert.Less(skipDuration, 1.0f, "skip fast-forwards under 1s");

                Object.Destroy(reloaded.gameObject);
                yield return null;
            }
            finally
            {
                Time.timeScale = previousTimeScale;
            }
        }

        [UnityTest]
        public IEnumerator BuildModePlacesAutoAndTopples()
        {
            var previousTimeScale = Time.timeScale;
            Time.timeScale = 4f;
            try
            {
                var game = Object.FindFirstObjectByType<GreyboxGame>();
                if (game == null)
                {
                    var go = new GameObject("TestGreyboxBuild");
                    game = go.AddComponent<GreyboxGame>();
                    yield return null;
                }

                Assert.AreEqual(saveDirectory, game.SaveStore.DirectoryPath, "tests never use the player's save");
                game.RequestReset();
                yield return null;
                Assert.IsNotNull(game.BuildMode, "Build mode controller missing");
                Assert.IsFalse(game.BuildMode.Active, "build mode starts closed");

                game.BuildMode.Open();
                yield return null;
                Assert.IsTrue(game.BuildMode.Active, "build mode active");
                Assert.AreEqual("levels", game.BuildMode.ScreenState, "level select is the first screen");
                Assert.IsFalse(game.Hud.Visible, "tumble HUD hidden while building");

                game.BuildMode.OpenLevel("sv-01");
                yield return null;
                Assert.AreEqual("build", game.BuildMode.ScreenState, "level build screen active");
                Assert.AreEqual("sv-01", game.BuildMode.SelectedLevelId);
                Assert.AreEqual(0, game.BuildMode.PlacementCount);

                Assert.IsTrue(game.BuildMode.TryPlace(0, "Fire"), "manual place works");
                Assert.AreEqual(1, game.BuildMode.PlacementCount);
                Assert.IsTrue(game.BuildMode.RemoveAt(0), "manual remove works");
                Assert.AreEqual(0, game.BuildMode.PlacementCount);
                Assert.IsFalse(game.BuildMode.TryPlace(99, "Gold"), "unknown slot refused");

                game.BuildMode.AutoPlace();
                Assert.Greater(game.BuildMode.PlacementCount, 0, "auto plan placed stones");
                game.BuildMode.Topple();
                var timeout = 25f;
                while (game.BuildMode.Busy && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }

                yield return null;
                Assert.IsFalse(game.BuildMode.Busy, "topple replay finished");
                Assert.AreEqual("result", game.BuildMode.ScreenState, "result screen shown");
                var result = game.BuildMode.LastResult;
                Assert.IsNotNull(result, "committed result recorded");
                Assert.IsTrue(result.Validation.IsValid, "committed result is valid");
                Assert.IsTrue(result.IsSuccess, "auto plan toppled sv-01: " + result.Status);
                Assert.GreaterOrEqual(result.Stars, 1, "at least one star earned");
                Assert.AreEqual(1, game.Session.BuildStarsTotal, "an automatic plan pays one star");
                Assert.AreEqual(game.Config.build.gemsPerStar, game.Session.Gems, "the star pays gems");
                Assert.IsTrue(game.Session.BuildStars.Contains("sv-01:"), "build stars persisted in session: '" + game.Session.BuildStars + "'");

                // Reload the save into a fresh session to prove the build stars round-trip.
                game.SaveNow();
                var snapshot = game.Session.CaptureState();
                var restored = DominoRush.Core.State.PrototypeSession.FromSave(game.Config, snapshot);
                Assert.AreEqual(game.Session.BuildStars, restored.BuildStars, "build stars survive save/load");

                game.BuildMode.Close();
                yield return null;
                Assert.IsFalse(game.BuildMode.Active, "build mode closed");
                Assert.IsTrue(game.Hud.Visible, "tumble HUD restored");
                Assert.IsNotNull(game.Hud.Controller, "hud controller alive after build");
            }
            finally
            {
                Time.timeScale = previousTimeScale;
            }
        }

        [UnityTest]
        public IEnumerator ReturningPlayerFindsTheKingdomAsItWas()
        {
            var game = Object.FindFirstObjectByType<GreyboxGame>();
            game.RequestReset();
            yield return null;
            game.Session.AddCoinsForTesting(5000, 0);
            Assert.IsTrue(game.Session.TryUpgradeLandmark(0).ok);
            game.SaveNow();
            Object.DestroyImmediate(game.gameObject);
            yield return null;

            game = new GameObject("SecondLaunch").AddComponent<GreyboxGame>();
            yield return null;
            yield return null;
            Assert.AreEqual(1, game.Session.Kingdom.Landmarks[0].step, "the save was loaded");
            Assert.IsFalse(game.World.landmarks[0].root.transform.Find("Ruin").gameObject.activeSelf, "the built landmark is no ruin after a restart");
        }

        [UnityTest]
        public IEnumerator FinishedWorldStaysInViewBeforeTheNextOne()
        {
            var game = Object.FindFirstObjectByType<GreyboxGame>();
            game.RequestReset();
            yield return null;
            game.Session.AddCoinsForTesting(900000, 0);
            for (var step = 0; step < 4; step++)
            {
                for (var i = 0; i < 6; i++) game.RequestUpgradeLandmark(i);
            }

            Assert.AreEqual(1, game.Session.Kingdom.WorldIndex, "the rules are in the next world");
            Assert.AreEqual(0, game.World.themeWorldIndex, "the finished one is still on the screen");
            yield return new WaitForSeconds(4f);
            Assert.AreEqual(1, game.World.themeWorldIndex, "then the next world opens");
            Assert.IsFalse(game.Busy);
        }

        private static IEnumerator WaitSettled(GreyboxGame game)
        {
            var timeout = 15f; // the first push waits up to 12 game seconds for the lesson's tap
            while (game.Busy && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsFalse(game.Busy, "presentation settled");
        }
    }
}
