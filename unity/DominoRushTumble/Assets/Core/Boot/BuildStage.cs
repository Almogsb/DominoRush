using System.Collections;
using System.Collections.Generic;
using DominoRush.Core.Config;
using DominoRush.Features.Build;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public sealed class BuildStage
    {
        public const float XScale = 1.15f;
        public const float ZStart = -2.6f;
        public const float ZStep = 0.95f;
        public const float YStep = 0.5f;

        private GreyboxGame game;
        private Transform root;
        private BuildLevel level;
        private readonly Dictionary<int, Transform> stonePivots = new Dictionary<int, Transform>();
        private readonly Dictionary<int, Quaternion> standRotations = new Dictionary<int, Quaternion>();
        private readonly Dictionary<int, Quaternion> fallRotations = new Dictionary<int, Quaternion>();
        private readonly Dictionary<int, bool> fallen = new Dictionary<int, bool>();
        private readonly Dictionary<int, GameObject> gems = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Renderer> slotRenders = new Dictionary<int, Renderer>();
        private Transform selectedRing;
        private int selectedSlot = -1;

        public Transform Root => root;

        public void Initialize(GreyboxGame owner)
        {
            game = owner;
            Clear();
        }

        public static Vector3 NodeWorld(BuildLevel lvl, BuildNode node)
        {
            return new Vector3(node.X * XScale, 0.08f + node.Y * YStep, ZStart + node.Z * ZStep);
        }

        public static Vector3 SlotWorld(BuildLevel lvl, BuildEdge edge)
        {
            var from = lvl.FindNode(edge.From);
            var to = lvl.FindNode(edge.To);
            if (from == null || to == null) return Vector3.zero;
            var a = NodeWorld(lvl, from);
            var b = NodeWorld(lvl, to);
            var mid = (a + b) * 0.5f;
            mid.y = Mathf.Max(a.y, b.y) + 0.02f;
            return mid;
        }

        private static Vector3 SlotDirection(BuildLevel lvl, BuildEdge edge)
        {
            var from = lvl.FindNode(edge.From);
            var to = lvl.FindNode(edge.To);
            if (from == null || to == null) return Vector3.forward;
            var dir = NodeWorld(lvl, to) - NodeWorld(lvl, from);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return Vector3.forward;
            return dir.normalized;
        }

        public void Clear()
        {
            stonePivots.Clear();
            standRotations.Clear();
            fallRotations.Clear();
            fallen.Clear();
            gems.Clear();
            slotRenders.Clear();
            selectedRing = null;
            selectedSlot = -1;
            if (root != null)
            {
                Object.Destroy(root.gameObject);
                root = null;
            }
        }

        public void ShowLevel(BuildLevel lvl, Transform parent)
        {
            level = lvl;
            Clear();
            level = lvl;
            var go = new GameObject("BuildStage");
            root = go.transform;
            root.SetParent(parent, false);
            if (lvl == null) return;

            var padNormal = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.95f, 0.8f), 0f, 0.35f);
            var padGate = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.62f, 0.18f), 0f, 0.4f);
            var padHazard = GreyboxWorldBuilder.MakeMaterial(new Color(0.95f, 0.3f, 0.32f), 0f, 0.4f);
            var padBranch = GreyboxWorldBuilder.MakeMaterial(new Color(0.68f, 0.48f, 0.95f), 0f, 0.4f);
            var padGem = GreyboxWorldBuilder.MakeMaterial(new Color(0.35f, 0.85f, 1f), 0f, 0.5f, true);
            var startMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.32f, 0.88f, 0.45f), 0f, 0.45f, true);
            var finishMat = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.82f, 0.24f), 0.3f, 0.6f, true);
            var nodeMat = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.93f, 0.72f), 0f, 0.35f);
            var buildPlaneMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.98f, 0.9f, 0.66f), 0f, 0.35f);
            var gemMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.2f, 0.82f, 1f), 0.2f, 0.75f, true);

            // A clean board strip under the guided path so the run reads clearly against the valley.
            var minZ = float.MaxValue;
            var maxZ = float.MinValue;
            var minX = float.MaxValue;
            var maxX = float.MinValue;
            foreach (var node in lvl.Nodes)
            {
                var p = NodeWorld(lvl, node);
                minZ = Mathf.Min(minZ, p.z);
                maxZ = Mathf.Max(maxZ, p.z);
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
            }

            var centerX = (minX + maxX) * 0.5f;
            var centerZ = (minZ + maxZ) * 0.5f;
            GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "BuildBoard", new Vector3(centerX, 0.035f, centerZ), new Vector3(maxX - minX + 2.1f, 0.06f, maxZ - minZ + 1.6f), buildPlaneMat);
            GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "BuildBoardTrim", new Vector3(centerX, 0.028f, centerZ), new Vector3(maxX - minX + 2.35f, 0.055f, maxZ - minZ + 1.85f), GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.55f, 0.12f), 0f, 0.4f));

            foreach (var node in lvl.Nodes)
            {
                var p = NodeWorld(lvl, node);
                var mat = node.Kind == BuildNodeKinds.Start ? startMat : (node.Kind == BuildNodeKinds.Finish ? finishMat : (node.Kind == BuildNodeKinds.Branch ? padBranch : nodeMat));
                var marker = GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cylinder, "Node_" + node.Id, p, new Vector3(0.42f, 0.04f, 0.42f), mat);
                marker.transform.localRotation = Quaternion.identity;
                if (node.Kind == BuildNodeKinds.Start)
                {
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cylinder, "StartPole", p + new Vector3(-0.32f, 0.42f, 0f), new Vector3(0.05f, 0.42f, 0.05f), GreyboxWorldBuilder.MakeMaterial(new Color(0.55f, 0.36f, 0.2f), 0f, 0.35f));
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "StartFlag", p + new Vector3(-0.1f, 0.74f, 0f), new Vector3(0.42f, 0.28f, 0.05f), startMat);
                }
                else if (node.Kind == BuildNodeKinds.Finish)
                {
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Sphere, "FinishStar", p + new Vector3(0f, 0.3f, 0f), new Vector3(0.24f, 0.24f, 0.24f), finishMat);
                }
            }

            foreach (var edge in lvl.Edges)
            {
                var p = SlotWorld(lvl, edge);
                var dir = SlotDirection(lvl, edge);
                var isGem = lvl.IsGemSlot(edge.Slot);
                var padColor = isGem ? padGem : (edge.Gate ? padGate : (edge.Hazard ? padHazard : (edge.Branch ? padBranch : padNormal)));
                var pad = GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cylinder, "SlotPad_" + edge.Slot, p, new Vector3(0.74f, 0.03f, 0.74f), padColor);
                pad.transform.localRotation = Quaternion.identity;
                slotRenders[edge.Slot] = pad.GetComponent<Renderer>();
                GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cylinder, "SlotRim_" + edge.Slot, p + new Vector3(0f, -0.012f, 0f), new Vector3(0.9f, 0.025f, 0.9f), GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.82f, 0.32f), 0f, 0.5f));
                if (isGem)
                {
                    var gem = GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "GemMarker_" + edge.Slot, p + new Vector3(0f, 1.45f, 0f), new Vector3(0.22f, 0.3f, 0.22f), gemMat);
                    gem.transform.localRotation = Quaternion.Euler(0f, 45f, 45f);
                    gems[edge.Slot] = gem;
                }

                if (edge.Gate)
                {
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "GatePostL_" + edge.Slot, p + new Vector3(-0.42f, 0.35f, 0f), new Vector3(0.12f, 0.7f, 0.12f), padGate);
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "GatePostR_" + edge.Slot, p + new Vector3(0.42f, 0.35f, 0f), new Vector3(0.12f, 0.7f, 0.12f), padGate);
                }

                if (edge.Hazard)
                {
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "HazardSpikeA_" + edge.Slot, p + new Vector3(-0.3f, 0.28f, 0f), new Vector3(0.16f, 0.42f, 0.16f), padHazard).transform.localRotation = Quaternion.Euler(0f, 0f, 28f);
                    GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "HazardSpikeB_" + edge.Slot, p + new Vector3(0.3f, 0.28f, 0f), new Vector3(0.16f, 0.42f, 0.16f), padHazard).transform.localRotation = Quaternion.Euler(0f, 0f, -28f);
                }
            }

            selectedRing = GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cylinder, "SelectedRing", new Vector3(0f, -50f, 0f), new Vector3(1.05f, 0.03f, 1.05f), GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.86f, 0.25f), 0.2f, 0.7f, true)).transform;
            selectedRing.gameObject.SetActive(false);
        }

        public void SetSelectedSlot(int slot)
        {
            selectedSlot = slot;
            if (selectedRing == null) return;
            if (slot >= 0 && level != null)
            {
                var edge = level.FindEdge(slot);
                if (edge != null)
                {
                    selectedRing.gameObject.SetActive(true);
                    selectedRing.position = SlotWorld(level, edge) + new Vector3(0f, -0.03f, 0f);
                    return;
                }
            }

            selectedRing.gameObject.SetActive(false);
        }

        public void UpdateIdle(float time)
        {
            if (root == null) return;
            foreach (var pair in gems)
            {
                if (pair.Value != null)
                {
                    pair.Value.transform.localPosition = new Vector3(pair.Value.transform.localPosition.x, 1.45f + Mathf.Sin(time * 2.2f + pair.Key) * 0.08f, pair.Value.transform.localPosition.z);
                    pair.Value.transform.localRotation = Quaternion.Euler(0f, time * 70f + pair.Key * 30f, 45f);
                }
            }

            if (selectedRing != null && selectedRing.gameObject.activeSelf)
            {
                var s = 1f + Mathf.Sin(time * 5f) * 0.05f;
                selectedRing.localScale = new Vector3(1.05f * s, 0.03f, 1.05f * s);
            }
        }

        public bool IsFallen(int slot)
        {
            bool value;
            return fallen.TryGetValue(slot, out value) && value;
        }

        public void PlaceStone(int slot, string stoneId)
        {
            if (level == null) return;
            var edge = level.FindEdge(slot);
            if (edge == null) return;
            RemoveStone(slot);
            var p = SlotWorld(level, edge);
            var dir = SlotDirection(level, edge);
            var pivotGo = new GameObject("StonePivot_" + slot);
            var pivot = pivotGo.transform;
            pivot.SetParent(root, false);
            pivot.position = p;
            pivot.rotation = Quaternion.LookRotation(dir, Vector3.up);
            // BuildStoneModel returns the pivot itself: moving its result used to drag every stone to the origin.
            BuildStoneModel(pivot, stoneId);
            pivot.localScale = new Vector3(1.15f, 1f, 1.1f); // big enough to read from the build camera
            stonePivots[slot] = pivot;
            standRotations[slot] = pivot.rotation;
            fallRotations[slot] = pivot.rotation * Quaternion.Euler(82f, 0f, 0f);
            fallen[slot] = false;
        }

        public void RemoveStone(int slot)
        {
            Transform existing;
            if (stonePivots.TryGetValue(slot, out existing))
            {
                if (existing != null) Object.Destroy(existing.gameObject);
                stonePivots.Remove(slot);
                standRotations.Remove(slot);
                fallRotations.Remove(slot);
                fallen.Remove(slot);
            }
        }

        public IEnumerator ToppleSlot(int slot, int impulse)
        {
            Transform pivot;
            if (!stonePivots.TryGetValue(slot, out pivot) || pivot == null) yield break;
            bool already;
            if (fallen.TryGetValue(slot, out already) && already) yield break;
            fallen[slot] = true;
            var from = standRotations[slot];
            var to = fallRotations[slot];
            var duration = impulse >= 3 ? 0.32f : 0.2f;
            if (DominoRush.Core.Accessibility.AccessibilitySettings.ReducedMotion) duration = 0.02f;
            var elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var k = Mathf.Clamp01(elapsed / duration);
                pivot.rotation = Quaternion.Slerp(from, to, k * k);
                yield return null;
            }

            // Short damped rebound so the stone lands with weight instead of stopping dead.
            if (!DominoRush.Core.Accessibility.AccessibilitySettings.ReducedMotion)
            {
                var after = 0f;
                while (after < 0.24f && pivot != null)
                {
                    after += Time.deltaTime;
                    var lift = 0.1f * Mathf.Exp(-after * 16f) * Mathf.Abs(Mathf.Sin(after * 30f));
                    pivot.rotation = Quaternion.Slerp(from, to, 1f - lift);
                    yield return null;
                }
            }

            if (pivot != null) pivot.rotation = to;
        }

        public void ToppleInstant(int slot)
        {
            Transform pivot;
            if (!stonePivots.TryGetValue(slot, out pivot) || pivot == null) return;
            fallen[slot] = true;
            pivot.rotation = fallRotations[slot];
        }

        public void RestoreStanding()
        {
            foreach (var pair in stonePivots)
            {
                if (pair.Value == null) continue;
                fallen[pair.Key] = false;
                pair.Value.rotation = standRotations[pair.Key];
            }
        }

        public void FlashSlot(int slot)
        {
            Renderer renderer;
            if (slotRenders.TryGetValue(slot, out renderer) && renderer != null)
            {
                var tr = renderer.transform;
                tr.localScale = new Vector3(0.95f, 0.05f, 0.95f);
            }
        }

        public void GemCollect(int slot)
        {
            GameObject gem;
            if (gems.TryGetValue(slot, out gem) && gem != null)
            {
                gem.SetActive(false);
                gems.Remove(slot);
            }
        }

        public bool HasGem(int slot)
        {
            GameObject gem;
            return gems.TryGetValue(slot, out gem) && gem != null && gem.activeSelf;
        }

        public Transform StoneTransform(int slot)
        {
            Transform pivot;
            return stonePivots.TryGetValue(slot, out pivot) ? pivot : null;
        }

        public static Color StoneColor(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold: return new Color32(0xFF, 0xC9, 0x3C, 0xFF);
                case BuildStones.Gem: return new Color32(0x3F, 0xC1, 0xF4, 0xFF);
                case BuildStones.Wild: return new Color32(0xFF, 0x5C, 0x93, 0xFF);
                case BuildStones.Fire: return new Color32(0xFF, 0x7A, 0x1A, 0xFF);
                case BuildStones.Chain: return new Color32(0xFF, 0xE9, 0xBF, 0xFF);
                case BuildStones.Key: return new Color32(0xE8, 0xC1, 0x5A, 0xFF);
                case BuildStones.Shield: return new Color32(0x21, 0xC7, 0xA8, 0xFF);
                case BuildStones.Heavy: return new Color32(0x5B, 0x64, 0x75, 0xFF);
                case BuildStones.Bouncer: return new Color32(0xFF, 0x6B, 0xAA, 0xFF);
                case BuildStones.Mystery: return new Color32(0x9B, 0x5D, 0xE5, 0xFF);
                default: return new Color32(0xFF, 0xF6, 0xE3, 0xFF);
            }
        }

        public static Color StoneTextColor(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold:
                case BuildStones.Gem:
                case BuildStones.Chain:
                case BuildStones.Key:
                    return new Color32(0x3B, 0x24, 0x14, 0xFF);
                default:
                    return Color.white;
            }
        }

        public static string ShortName(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold: return "GOLD";
                case BuildStones.Gem: return "GEM";
                case BuildStones.Wild: return "WILD";
                case BuildStones.Fire: return "FIRE";
                case BuildStones.Chain: return "CHAIN";
                case BuildStones.Key: return "KEY";
                case BuildStones.Shield: return "SHIELD";
                case BuildStones.Heavy: return "HEAVY";
                case BuildStones.Bouncer: return "BOUNCE";
                case BuildStones.Mystery: return "MYSTERY";
                default: return stoneId == null ? "?" : stoneId.ToUpperInvariant();
            }
        }

        public static string SlotTag(BuildLevel level, BuildEdge edge)
        {
            if (edge == null) return string.Empty;
            if (edge.Gate) return "GATE";
            if (edge.Hazard) return "HAZARD";
            if (edge.Branch) return "BRANCH";
            if (level != null && level.IsGemSlot(edge.Slot)) return "GEM";
            return "SLOT";
        }

        public static Transform BuildStoneModel(Transform parent, string stoneId)
        {
            var main = GreyboxWorldBuilder.MakeMaterial(StoneColor(stoneId), 0f, 0.6f);
            // The camera sees the unlit back of each stone: keep its identity colour true there.
            if (main.HasProperty("_ShadowStrength")) main.SetFloat("_ShadowStrength", 0.1f);
            if (main.HasProperty("_AmbientStrength")) main.SetFloat("_AmbientStrength", 0.9f);
            // Not emissive: a glowing accent blooms into a white blob that hides the stone.
            var accent = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.97f, 0.88f), 0.3f, 0.6f);
            var dark = GreyboxWorldBuilder.MakeMaterial(new Color(0.2f, 0.15f, 0.12f), 0f, 0.35f);
            var isHeavy = stoneId == BuildStones.Heavy;
            var width = isHeavy ? 0.62f : 0.52f;
            var height = isHeavy ? 0.78f : 0.84f;
            var depth = isHeavy ? 0.3f : 0.22f;
            var body = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Body", new Vector3(0f, 0.02f + height * 0.5f, 0f), new Vector3(width, height, depth), main);
            // Pale cap: the build camera looks down on the stones, so the top edge carries the trim.
            GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Cap", new Vector3(0f, 0.02f + height - 0.035f, 0f), new Vector3(width * 1.06f, 0.07f, depth * 1.1f), accent);
            // Edge studs: colourblind-safe silhouette detail on both sides.
            GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "StudL", new Vector3(-width * 0.52f, 0.2f, 0f), new Vector3(0.12f, 0.12f, 0.12f), accent);
            GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "StudR", new Vector3(width * 0.52f, 0.2f, 0f), new Vector3(0.12f, 0.12f, 0.12f), accent);
            var emblemZ = depth * 0.5f + 0.03f;
            switch (stoneId)
            {
                case BuildStones.Gold:
                    var coin = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cylinder, "Emblem", new Vector3(0f, 0.5f, emblemZ), new Vector3(0.34f, 0.035f, 0.34f), accent);
                    coin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    break;
                case BuildStones.Gem:
                    var gem = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Emblem", new Vector3(0f, 0.52f, emblemZ), new Vector3(0.24f, 0.24f, 0.08f), accent);
                    gem.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    break;
                case BuildStones.Wild:
                    var s1 = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemA", new Vector3(0f, 0.52f, emblemZ), new Vector3(0.3f, 0.08f, 0.06f), accent);
                    s1.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    var s2 = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemB", new Vector3(0f, 0.52f, emblemZ), new Vector3(0.3f, 0.08f, 0.06f), accent);
                    s2.transform.localRotation = Quaternion.Euler(0f, 0f, -45f);
                    break;
                case BuildStones.Fire:
                    var flame = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Emblem", new Vector3(0f, 0.5f, emblemZ), new Vector3(0.2f, 0.3f, 0.07f), accent);
                    flame.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "FlameTip", new Vector3(0.04f, 0.74f, emblemZ), new Vector3(0.11f, 0.14f, 0.06f), dark).transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    break;
                case BuildStones.Chain:
                    var l1 = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cylinder, "EmblemA", new Vector3(-0.09f, 0.5f, emblemZ), new Vector3(0.22f, 0.03f, 0.22f), accent);
                    l1.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    var l2 = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cylinder, "EmblemB", new Vector3(0.09f, 0.5f, emblemZ + 0.01f), new Vector3(0.22f, 0.03f, 0.22f), main);
                    l2.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    break;
                case BuildStones.Key:
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemBow", new Vector3(0f, 0.64f, emblemZ), new Vector3(0.18f, 0.18f, 0.06f), dark);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemStem", new Vector3(0f, 0.42f, emblemZ), new Vector3(0.07f, 0.3f, 0.06f), dark);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemTooth", new Vector3(0.07f, 0.34f, emblemZ), new Vector3(0.1f, 0.06f, 0.06f), dark);
                    break;
                case BuildStones.Shield:
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Emblem", new Vector3(0f, 0.52f, emblemZ), new Vector3(0.28f, 0.3f, 0.07f), accent);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "EmblemBoss", new Vector3(0f, 0.52f, emblemZ + 0.05f), new Vector3(0.12f, 0.12f, 0.08f), main);
                    break;
                case BuildStones.Heavy:
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "BandTop", new Vector3(0f, 0.7f, 0f), new Vector3(0.66f, 0.08f, 0.34f), accent);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "BandBottom", new Vector3(0f, 0.28f, 0f), new Vector3(0.66f, 0.08f, 0.34f), accent);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "Emblem", new Vector3(0f, 0.5f, emblemZ + 0.02f), new Vector3(0.18f, 0.18f, 0.1f), accent);
                    break;
                case BuildStones.Bouncer:
                    var ramp = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Emblem", new Vector3(0f, 0.48f, emblemZ), new Vector3(0.34f, 0.1f, 0.07f), accent);
                    ramp.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);
                    var ramp2 = GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemB", new Vector3(0f, 0.6f, emblemZ), new Vector3(0.34f, 0.1f, 0.07f), accent);
                    ramp2.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);
                    break;
                case BuildStones.Mystery:
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "Emblem", new Vector3(0f, 0.56f, emblemZ), new Vector3(0.24f, 0.26f, 0.1f), accent);
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "EmblemDot", new Vector3(0f, 0.38f, emblemZ), new Vector3(0.09f, 0.09f, 0.07f), accent);
                    break;
                default:
                    GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Sphere, "Emblem", new Vector3(0f, 0.52f, emblemZ), new Vector3(0.2f, 0.2f, 0.08f), accent);
                    break;
            }

            // The build camera looks at the back of each stone, so mirror the emblem onto that face too.
            for (var i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child.localPosition.z < 0.05f) continue;
                var copy = Object.Instantiate(child.gameObject, parent).transform;
                copy.name = child.name + "Back";
                copy.localPosition = new Vector3(-child.localPosition.x, child.localPosition.y, -child.localPosition.z);
                var e = child.localRotation.eulerAngles;
                copy.localRotation = Quaternion.Euler(e.x, e.y, -e.z);
            }

            return parent;
        }
    }
}
