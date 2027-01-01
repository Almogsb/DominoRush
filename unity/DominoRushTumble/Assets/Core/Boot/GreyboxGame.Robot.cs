using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DominoRush.Core.Audio;
using DominoRush.Core.State;
using DominoRush.Core.UI;
using DominoRush.Features.Tumble;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DominoRush.Core.Boot
{
    // A player that never gets tired: -robot <folder> [-robotSeed n] [-robotSeconds n] [-robotSkill 0..1].
    // It presses what a finger could press, prefers what it pressed least, taps the combo with human error, and writes
    // down what went wrong: errors, buttons that do nothing or lie under something, freezes and broken balances.
    public sealed partial class GreyboxGame
    {
        private sealed class RobotLog
        {
            public readonly Dictionary<string, int> Pressed = new Dictionary<string, int>();
            public readonly Dictionary<string, int> Silent = new Dictionary<string, int>();
            public readonly Dictionary<string, int> Covered = new Dictionary<string, int>();
            public readonly HashSet<string> Seen = new HashSet<string>();
            public readonly List<string> Problems = new List<string>();
            public readonly List<string> Diary = new List<string>();
        }

        private static string RobotButtonName(Button button)
        {
            var name = button.name;
            for (var node = button.transform.parent; node != null && (name == "Fill" || name == "Button"); node = node.parent) name = node.name;
            return name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_');
        }

        private static string RobotScreenText()
        {
            var text = new StringBuilder();
            foreach (var label in FindObjectsByType<UiLabel>(FindObjectsSortMode.InstanceID))
                if (label.isActiveAndEnabled && label.text.IndexOf(':') < 0) text.Append(label.text).Append('|').Append(label.color.grayscale.ToString("0.0"));
            foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.InstanceID)) text.Append(button.interactable ? '1' : '0');
            return text.ToString();
        }

        private IEnumerator RobotRoutine(string folder, int seed, float seconds, float skill)
        {
            tourFolder = folder;
            Directory.CreateDirectory(folder);
            // Its own save folder: a reset turns saving back on, and it must never reach the player's save.
            SaveDirectoryOverride = Path.Combine(folder, "save");
            SetPersistenceEnabled(true);
            var away = TimeSpan.Zero;
            Func<DateTime> clock = () => DateTime.UtcNow + away;
            Session = new PrototypeSession(Config, (uint)seed, clock);
            FtueStageKey = null;
            UpdateFtueStage();
            RefreshWorld();
            var log = new RobotLog();
            var random = new System.Random(seed);
            var started = Time.realtimeSinceStartup;
            Func<string> at = () => (Time.realtimeSinceStartup - started).ToString("0.0") + " s";
            var shots = 0;
            var pendingShot = string.Empty;
            Action<string> problem = text =>
            {
                if (log.Problems.Any(p => p.EndsWith(text, StringComparison.Ordinal))) return;
                log.Problems.Add(at() + "  " + text);
                Debug.Log("ROBOT PROBLEM " + text);
                pendingShot = "problem-" + log.Problems.Count;
            };
            Application.LogCallback onLog = (message, stack, type) =>
            {
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) problem(type + ": " + message + " @ " + stack.Split('\n')[0]);
            };
            Application.logMessageReceived += onLog;

            var beat = -1;
            var tapAt = 0f;
            var busySince = -1f;
            var emptySince = -1f;
            var slowFrames = 0;
            var frames = 0;
            var worst = 0f;
            var perfect = 0;
            var caught = 0;
            var beats = 0;
            var visits = 1;
            var puzzlesSince = 0f;
            var nextPicture = 4f;
            var corners = new Vector3[4];
            var hits = new List<RaycastResult>();
            yield return new WaitForSecondsRealtime(1.5f);

            while (Time.realtimeSinceStartup - started < seconds)
            {
                yield return null;
                frames++;
                var frame = Time.unscaledDeltaTime * 1000f;
                if (frame > 100f) slowFrames++;
                worst = Mathf.Max(worst, frame);
                if (Session.Coins < 0 || Session.Gems < 0 || Session.Pushes < 0) problem("a balance went below zero");
                if (Session.Reconcile() != 0) problem("coins do not add up: off by " + Session.Reconcile());

                // The combo: a hand is late or early by a little, and sometimes misses the beat altogether.
                var running = Director.ActiveCombo;
                if (running == null) beat = -1;
                else
                {
                    if (beat < 0) { beat = 0; tapAt = RobotTap(random, skill, 0); }
                    if (beat < ElementCombo.Beats && Director.ChainTime >= tapAt)
                    {
                        Director.TapCombo();
                        var grade = running.Grade(beat);
                        beats++;
                        if (grade == ComboGrade.Perfect) perfect++;
                        if (grade >= ComboGrade.Good) caught++;
                        beat++;
                        if (beat < ElementCombo.Beats) tapAt = RobotTap(random, skill, beat);
                    }

                    if (random.NextDouble() > 0.002) continue; // now and then it loses patience and looks for Skip
                }

                var busy = Busy || (BuildMode != null && BuildMode.Busy);
                if (!busy) busySince = -1f;
                else if (busySince < 0f) busySince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - busySince > 25f) { problem("busy for more than 25 s"); busySince = Time.realtimeSinceStartup; }
                if (busy && running == null && random.NextDouble() > 0.01) continue;

                if (pendingShot.Length > 0 && shots < 12) { shots++; var name = pendingShot; pendingShot = string.Empty; yield return Shot(name); }
                if (Time.realtimeSinceStartup - started > nextPicture) { nextPicture += 12f; yield return Shot("diary"); }

                var choices = new List<Button>();
                foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.InstanceID))
                {
                    if (!button.isActiveAndEnabled || !button.IsInteractable()) continue;
                    ((RectTransform)button.transform).GetWorldCorners(corners);
                    var centre = (Vector2)(corners[0] + corners[2]) * 0.5f;
                    if (centre.x < 0f || centre.y < 0f || centre.x > Screen.width || centre.y > Screen.height) continue;
                    var name = RobotButtonName(button);
                    log.Seen.Add(name);
                    hits.Clear();
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = centre }, hits);
                    if (hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject) { choices.Add(button); continue; }
                    // Under an open sheet is where a button belongs; under its own neighbour it is a mistake.
                    var over = hits.Count > 0 ? hits[0].gameObject.GetComponentInParent<Button>() : null;
                    if (over == null || over.transform.parent != button.transform.parent) continue;
                    name += " under " + RobotButtonName(over);
                    log.Covered[name] = log.Covered.TryGetValue(name, out var c) ? c + 1 : 1;
                }

                if (choices.Count == 0)
                {
                    if (emptySince < 0f) emptySince = Time.realtimeSinceStartup;
                    else if (!busy && Time.realtimeSinceStartup - emptySince > 8f) { problem("nothing to press for 8 s"); emptySince = Time.realtimeSinceStartup; }
                    continue;
                }

                emptySince = -1f;
                // Nobody stays in one place for ever: after a while only the ways out are interesting.
                if (!BuildMode.Active) puzzlesSince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - puzzlesSince > 20f)
                {
                    var exits = choices.Where(b => b.name == "Back" || b.name == "Close" || b.name == "Levels").ToList();
                    if (exits.Count > 0) choices = exits;
                }

                var pick = choices.OrderBy(b => (log.Pressed.TryGetValue(RobotButtonName(b), out var n) ? n : 0) * (b.name == "PushButton" ? 0.1 : b.name == "RailPuzzles" ? 4.0 : 1.0) + random.NextDouble() * 3.0).First();
                var picked = RobotButtonName(pick);
                var before = RobotScreenText();
                var revision = Session.Revision;
                log.Pressed[picked] = log.Pressed.TryGetValue(picked, out var times) ? times + 1 : 1;
                log.Diary.Add(at() + "  " + picked + "  coins " + Session.Coins + ", gems " + Session.Gems + ", pushes " + Session.Pushes);
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(pick.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(pick.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(pick.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                yield return new WaitForSecondsRealtime(0.35f);
                if (before == RobotScreenText() && revision == Session.Revision) log.Silent[picked] = log.Silent.TryGetValue(picked, out var s) ? s + 1 : 1;

                // A reset gives a new session: keep it on the robot's clock.
                if (Session.Clock != clock) { Session.Clock = clock; log.Diary.Add(at() + "  started over"); }

                // Out of pushes: play a little on, then put the phone away for some hours.
                if (!Busy && !BuildMode.Active && Session.Pushes == 0 && random.NextDouble() < 0.15)
                {
                    away += TimeSpan.FromHours(3 + random.Next(15));
                    visits++;
                    Session.Tick();
                    log.Diary.Add(at() + "  came back after " + away.TotalHours.ToString("0") + " h in all");
                }
            }

            Application.logMessageReceived -= onLog;
            var report = new StringBuilder();
            report.AppendLine("seed " + seed + ", skill " + skill + ", " + seconds + " s, " + visits + " visits over " + away.TotalHours.ToString("0") + " h");
            report.AppendLine("pushes " + Session.TotalPushes + ", coins " + Session.Coins + ", gems " + Session.Gems + ", level " + Session.Level + ", puzzle stars " + Session.BuildStarsTotal);
            report.AppendLine("beats caught " + caught + " of " + beats + ", perfect " + perfect);
            report.AppendLine("frames " + frames + ", over 100 ms " + slowFrames + ", worst " + worst.ToString("0") + " ms");
            report.AppendLine("problems " + log.Problems.Count);
            foreach (var line in log.Problems) report.AppendLine("  " + line);
            Action<string, Dictionary<string, int>> list = (title, counts) => report.AppendLine(title + ": " + string.Join(", ", counts.OrderByDescending(p => p.Value).Select(p => p.Key + " " + p.Value)));
            list("pressed", log.Pressed);
            list("pressed and no text on screen changed", log.Silent);
            list("buttons under their neighbour", log.Covered);
            report.AppendLine("seen and never pressed: " + string.Join(", ", log.Seen.Where(n => !log.Pressed.ContainsKey(n))));
            report.AppendLine("diary");
            foreach (var line in log.Diary) report.AppendLine("  " + line);
            File.WriteAllText(Path.Combine(folder, "robot.txt"), report.ToString());
            Debug.Log("ROBOT done, " + log.Problems.Count + " problems");
            Application.Quit(log.Problems.Count == 0 ? 0 : 1);
        }

        private static float RobotTap(System.Random random, float skill, int beat)
        {
            if (random.NextDouble() > 0.6 + 0.4 * skill) return ElementCombo.BeatAt(beat) + 0.3f;
            var bell = Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(2.0 * Math.PI * random.NextDouble());
            return ElementCombo.BeatAt(beat) + (float)(bell * (0.16 - 0.12 * skill));
        }
    }
}
