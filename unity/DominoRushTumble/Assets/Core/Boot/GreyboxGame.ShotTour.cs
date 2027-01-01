using System;
using System.Collections;
using System.IO;
using DominoRush.Core.State;
using DominoRush.Core.UI;
using DominoRush.Features.Tumble;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace DominoRush.Core.Boot
{
    // -shotTour <folder>: photographs every screen and state in one silent run, on a throwaway session,
    // and logs any text that does not fit ("LAYOUT" lines). The player's save is never read or written.
    public sealed partial class GreyboxGame
    {
        private string tourFolder;
        private int tourIndex;

        private IEnumerator ShotTourRoutine(string folder)
        {
            tourFolder = folder;
            Directory.CreateDirectory(folder);
            SetPersistenceEnabled(false);
            var seed = 7u; // the photographed push deals all four elements, so its last beat shows ONE MORE
            while (new System.Collections.Generic.HashSet<int>(ElementCombo.Deal(seed, 2)).Count < 4) seed++;
            Session = new PrototypeSession(Config, seed);
            FtueStageKey = null;
            UpdateFtueStage();
            RefreshWorld();
            yield return new WaitForSecondsRealtime(2.5f);
            if (shotPart == 3) { yield return FirstMinutes(); yield break; }
            yield return Shot("home-first");
            yield return LogRenderCost("home-first");
            yield return ComboPush(false); // as a player meets it: any stall here would cost a beat
            yield return ComboPush(true);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("ftue-tip");

            // A player some days in: every sheet has something ready, something done and something locked.
            Session.AddCoinsForTesting(4000, 0);
            Session.AddGems(140);
            for (var i = 0; i < 60; i++) { Session.TopUpPushes(5); Session.Push(null); CatchAll(); }
            for (var i = 0; i < 6; i++) Session.TryUpgradeLandmark(i % 4);
            Session.MarkFtueFinished();
            Session.ClaimDailyQuest(0);
            Session.ClaimPassTier(1, false);
            while (!Session.HasPendingToken || Session.PendingTokenKind != "raid") { Session.TopUpPushes(5); Session.Push(null); }
            Session.TopUpPushes(23);
            Busy = false;
            ShowFtueOverlay = false;
            RefreshWorld();
            Hud.Controller.ClearOverlays();
            yield return new WaitForSecondsRealtime(4f);
            Hud.Controller.OpenSheetByName("raid-prompt");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("raid-prompt");
            ResolvePendingTarget(null);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("toast");
            Hud.Controller.ClearOverlays();
            yield return new WaitForSecondsRealtime(4f);
            Hud.Controller.ClearOverlays();
            yield return null;
            yield return Shot("home");

            // Two halves can run side by side: -shotPart 1 (home and sheets), -shotPart 2 (dialogs and puzzles).
            if (shotPart != 2) foreach (var name in new[] { "hub", "world", "raid", "album", "quests", "events", "pass", "shop", "league", "awards", "how", "privacy", "settings" })
            {
                Hud.Controller.OpenSheetByName(name);
                yield return Pages("sheet-" + name);
                if (name == "shop")
                {
                    Press("Sku:coins-pouch");
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Shot("confirm-buy");
                    Press("Yes");
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Shot("reward");
                }

                Hud.Controller.ClearOverlays();
                yield return null;
            }

            if (shotPart == 1)
            {
                Session.AddGems(300);
                Session.PurchaseSku("golden-dominoes");
                while (Session.StormElement < 0) { Session.TopUpPushes(5); Session.Push(null); CatchAll(); }
                RefreshWorld();
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("golden-hidden");
                yield return ComboPush(true);
                yield return new WaitForSecondsRealtime(2.2f);
                yield return Shot("golden-rising");
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("golden-home");
                Application.Quit(0);
                yield break;
            }

            tourIndex = 40;
            foreach (var name in new[] { "away", "invite", "stoke", "confirm-reset", "error" })
            {
                Hud.Controller.OpenSheetByName(name);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("dialog-" + name);
                Hud.Controller.ClearOverlays();
                yield return null;
            }

            while (Session.Pushes > 0) Session.Push("left");
            while (Session.HasPendingToken) ResolvePendingTarget(null);
            Session.Kingdom.Landmarks[0].damaged = true;
            RefreshWorld();
            Hud.Controller.ClearOverlays();
            yield return new WaitForSecondsRealtime(4.2f);
            Hud.Controller.ClearOverlays();
            yield return Shot("home-no-pushes");

            GameObject.Find("PushButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.8f);
            Debug.Log("GameLauncher: PLAY A PUZZLE opened " + BuildMode.ScreenState);
            BuildMode.Close();
            BuildMode.Open();
            yield return Pages("build-levels");
            BuildMode.OpenCodex();
            yield return Pages("build-stones");
            BuildMode.OpenLevel("sv-01");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("build-empty");
            BuildMode.AutoPlace();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("build-placed");
            BuildMode.Topple();
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Shot("build-toppling");
            var wait = 20f;
            while (BuildMode.Busy && wait > 0f) { wait -= Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("build-won");
            BuildMode.OpenLevel("sv-08");
            BuildMode.TryPlace(1, "Gold");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("build-big");
            BuildMode.Topple();
            wait = 20f;
            while (BuildMode.Busy && wait > 0f) { wait -= Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("build-lost");
            foreach (var level in new[] { "sv-10", "cc-09", "mf-10" })
            {
                BuildMode.OpenLevel(level);
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Shot(level + "-empty");
                BuildMode.AutoPlace();
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Shot(level + "-placed");
            }

            BuildMode.Close();
            Session.Kingdom.SetWorldIndex(1);
            foreach (var step in new[] { 2, 3 }) // the steps that need shields, then dust
            {
                foreach (var landmark in Session.Kingdom.Landmarks) { landmark.step = step; landmark.damaged = false; }
                RefreshWorld();
                yield return new WaitForSecondsRealtime(3f);
                yield return Shot("materials-home-" + step);
                Hud.Controller.OpenSheetByName("world");
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("materials-map-" + step);
                Hud.Controller.ClearOverlays();
            }

            Debug.Log("GameLauncher: tour done, " + tourIndex + " shots");
            Application.Quit(0);
        }

        private void CatchAll()
        {
            var combo = Session.DealCombo();
            for (var beat = 0; beat < ElementCombo.Beats; beat++) combo.Tap(ElementCombo.BeatAt(beat));
            Session.ClaimCombo(combo);
        }

        private IEnumerator ComboPush(bool shots)
        {
            RequestPush();
            while (Director.ActiveCombo == null) yield return null;
            for (var beat = 0; beat < ElementCombo.Beats; beat++)
            {
                var slowest = 0f;
                while (Director.ActiveCombo != null && Director.ChainTime < ElementCombo.BeatAt(beat))
                {
                    yield return null;
                    slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
                }

                Director.TapCombo();
                Debug.Log("PERF combo beat " + beat + ": " + (Director.ActiveCombo != null ? Director.ActiveCombo.Grade(beat).ToString() : "over") + ", slowest frame " + (slowest * 1000f).ToString("0") + " ms, at " + Time.realtimeSinceStartup.ToString("0.0") + " s");
                yield return new WaitForSeconds(0.12f);
                if (shots) yield return FrozenShot("combo-" + beat);
            }

            while (Director.ActiveCombo != null) yield return null;
            yield return new WaitForSeconds(0.3f);
            if (shots) yield return FrozenShot("combo-paid");
            var wait = 15f;
            while (Busy && wait > 0f) { wait -= Time.unscaledDeltaTime; yield return null; }
        }

        // Saving a picture takes longer than a beat, so the game waits for it.
        private IEnumerator FrozenShot(string name)
        {
            Time.timeScale = 0f;
            yield return Shot(name);
            yield return new WaitForSecondsRealtime(0.4f);
            Time.timeScale = 1f;
        }

        // -shotPart 3: the first five pushes as a new player meets them, pressing only what the screen offers.
        private IEnumerator FirstMinutes()
        {
            for (var push = 1; push <= 5; push++)
            {
                var started = Time.unscaledTime;
                Press("PushButton");
                while (push == 1 && !Director.WaitingForTap) yield return null;
                if (push == 1) { yield return new WaitForSecondsRealtime(0.5f); yield return Shot("lesson"); Director.TapCombo(); }
                while (Busy) yield return null;
                Debug.Log("PACE push " + push + ": " + (Time.unscaledTime - started).ToString("0.0") + " s, outcome " + Session.LastResult.outcome + ", coins " + Session.Coins);
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot("push" + push + "-after");
                if (Session.HasPendingToken)
                {
                    Press("Target");
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot("push" + push + "-strike");
                    Press("Strike");
                    yield return new WaitForSecondsRealtime(0.45f);
                    yield return Shot("push" + push + "-raided");
                }

                Press("Ok");
                yield return new WaitForSecondsRealtime(0.5f);
                for (var i = 0; i < 6; i++) Press("Landmark" + i);
                yield return new WaitForSecondsRealtime(1.6f);
                yield return Shot("push" + push + "-build");
            }

            Press("Continue");
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("lanes");

            Debug.Log("GameLauncher: tour done, " + tourIndex + " shots");
            Application.Quit(0);
        }

        // What one frame costs to draw. Counts do not depend on the computer, so they also say something about phones.
        private IEnumerator LogRenderCost(string name)
        {
            var names = new[] { "SetPass Calls Count", "Draw Calls Count", "Triangles Count", "Shadow Casters Count" };
            var recorders = Array.ConvertAll(names, counter => ProfilerRecorder.StartNew(ProfilerCategory.Render, counter));
            var start = Time.realtimeSinceStartup;
            for (var i = 0; i < 60; i++) yield return null;
            var line = "PERF " + name + ": " + ((Time.realtimeSinceStartup - start) * 1000f / 60f).ToString("0.0") + " ms a frame";
            for (var i = 0; i < names.Length; i++)
            {
                line += ", " + names[i] + " " + (recorders[i].Valid ? recorders[i].LastValue.ToString() : "n/a");
                recorders[i].Dispose();
            }

            Debug.Log(line);

            // Who draws it: active renderers and triangles per branch of the scene.
            var parts = new System.Collections.Generic.SortedDictionary<string, Vector3Int>();
            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!renderer.enabled || filter == null || filter.sharedMesh == null) continue;
                var node = renderer.transform;
                while (node.parent != null && node.parent.parent != null) node = node.parent;
                var key = (node.parent != null ? node.parent.name + "/" : string.Empty) + node.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_');
                Vector3Int sum;
                parts.TryGetValue(key, out sum);
                var triangles = 0;
                for (var s = 0; s < filter.sharedMesh.subMeshCount; s++) triangles += (int)filter.sharedMesh.GetIndexCount(s) / 3;
                parts[key] = sum + new Vector3Int(renderer.sharedMaterials.Length, triangles, renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off ? 0 : 1);
            }

            foreach (var part in parts) Debug.Log("PERF   " + part.Key + ": draws " + part.Value.x + ", triangles " + part.Value.y + ", casters " + part.Value.z);
        }

        private static ScrollRect TopScroll()
        {
            var all = FindObjectsByType<ScrollRect>(FindObjectsSortMode.InstanceID);
            ScrollRect best = null;
            foreach (var scroll in all) if (best == null || scroll.GetInstanceID() < best.GetInstanceID()) best = scroll; // runtime ids count down: the smallest is the newest
            return best;
        }

        private static void Press(string name)
        {
            foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.InstanceID))
            {
                if (!button.interactable || button.name != name && (button.transform.parent.parent == null || button.transform.parent.parent.name != name)) continue;
                button.onClick.Invoke();
                return;
            }

            Debug.Log("LAYOUT no button " + name);
        }

        private IEnumerator Pages(string name)
        {
            yield return new WaitForSecondsRealtime(0.7f);
            var scroll = TopScroll();
            if (scroll == null) { yield return Shot(name); yield break; }
            var page = scroll.viewport.rect.height * 0.86f;
            var max = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
            var y = scroll.content.anchoredPosition.y;
            for (var i = 1; i <= 4; i++)
            {
                scroll.content.anchoredPosition = new Vector2(0f, y);
                yield return null;
                yield return Shot(name + (i == 1 ? string.Empty : "-" + i));
                if (y >= max - 2f) yield break;
                y = i == 3 ? max : Mathf.Min(max, y + page);
            }
        }

        private IEnumerator Shot(string name)
        {
            tourIndex++;
            var corners = new Vector3[4];
            var labels = 0;
            foreach (var label in FindObjectsByType<UiLabel>(FindObjectsSortMode.None))
            {
                if (!label.isActiveAndEnabled || string.IsNullOrEmpty(label.text)) continue;
                labels++;
                label.ForceMeshUpdate();
                var bounds = label.textBounds.size;
                var rect = label.rectTransform.rect;
                if (label.isTextTruncated || bounds.x > rect.width + 4f || bounds.y > rect.height + 10f)
                {
                    Debug.Log("LAYOUT " + name + ": \"" + label.text + "\" needs " + bounds.x.ToString("0") + "x" + bounds.y.ToString("0") + " has " + rect.width.ToString("0") + "x" + rect.height.ToString("0"));
                }

                label.rectTransform.GetWorldCorners(corners);
                if (corners[0].x < -2f || corners[2].x > Screen.width + 2f) Debug.Log("LAYOUT " + name + ": \"" + label.text + "\" off the side");
            }

            foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                var rect = ((RectTransform)button.transform).rect;
                if (button.isActiveAndEnabled && button.name != "Dim" && (rect.width < 84f || rect.height < 60f)) Debug.Log("LAYOUT " + name + ": small button " + button.name + " " + rect.size);
            }

            Debug.Log("GameLauncher: " + name + " checked " + labels + " labels");
            var path = Path.Combine(tourFolder, tourIndex.ToString("00") + "-" + name + ".png");
            CaptureScreenshotViaReflection(path, shotScale);
            yield return null;
            yield return null;
        }
    }
}
