using System.Collections;
using System.Collections.Generic;
using DominoRush.Core.Config;
using DominoRush.Features.Build;
using DominoRush.Core.UI;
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

        public Transform Root => root;

        public void Initialize(GreyboxGame owner)
        {
            game = owner;
            Clear();
        }

        // The board floats above the valley, so no ruin, fence or tree can stand in it.
        public const float Lift = 5f;

        public static Vector3 NodeWorld(BuildLevel lvl, BuildNode node)
        {
            return new Vector3(node.X * XScale, Lift + 0.08f + node.Y * YStep, ZStart + node.Z * ZStep);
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

            var padNormal = GreyboxWorldBuilder.MakeMaterial(new Color(0.3f, 0.44f, 0.86f), 0f, 0.35f);
            var padGate = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.62f, 0.18f), 0f, 0.4f);
            var padHazard = GreyboxWorldBuilder.MakeMaterial(new Color(0.95f, 0.3f, 0.32f), 0f, 0.4f);
            var padBranch = GreyboxWorldBuilder.MakeMaterial(new Color(0.68f, 0.48f, 0.95f), 0f, 0.4f);
            var padGem = GreyboxWorldBuilder.MakeMaterial(new Color(0.35f, 0.85f, 1f), 0f, 0.5f, true);
            var startMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.32f, 0.88f, 0.45f), 0f, 0.45f, true);
            var finishMat = GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.82f, 0.24f), 0.3f, 0.6f, true);
            var nodeMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.3f, 0.44f, 0.86f), 0f, 0.35f);
            var buildPlaneMat = GreyboxWorldBuilder.MakeMaterial(GreyboxWorldBuilder.BoardColors[Mathf.Clamp(BuildCampaign.WorldIndex(lvl.WorldId), 0, GreyboxWorldBuilder.BoardColors.Length - 1)], 0f, 0.35f);
            var gemMat = GreyboxWorldBuilder.MakeMaterial(new Color(0.2f, 0.82f, 1f), 0.2f, 0.75f, true);

            // A dark board in the colour of the level's world, with a gold edge: ivory stones stand out on each of them.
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
            GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "BuildBoard", new Vector3(centerX, Lift - 0.085f, centerZ), new Vector3(maxX - minX + 2.1f, 0.3f, maxZ - minZ + 1.6f), buildPlaneMat);
            GreyboxWorldBuilder.AddPrimitive(root, PrimitiveType.Cube, "BuildBoardTrim", new Vector3(centerX, Lift - 0.16f, centerZ), new Vector3(maxX - minX + 2.35f, 0.4f, maxZ - minZ + 1.85f), GreyboxWorldBuilder.MakeMaterial(new Color(1f, 0.72f, 0.14f), 0f, 0.4f));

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
        }

        public void UpdateIdle(float time)
        {
            if (root == null) return;
            foreach (var pair in gems)
            {
                if (pair.Value != null)
                {
                    pair.Value.transform.localPosition = new Vector3(pair.Value.transform.localPosition.x, Lift + 1.45f + Mathf.Sin(time * 2.2f + pair.Key) * 0.08f, pair.Value.transform.localPosition.z);
                    pair.Value.transform.localRotation = Quaternion.Euler(0f, time * 70f + pair.Key * 30f, 45f);
                }
            }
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
            pivot.localScale = Vector3.one * 1.45f; // big enough to read from the build camera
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

        // The colour of the sign; every stone itself is ivory.
        public static Color StoneColor(string stoneId)
        {
            switch (stoneId)
            {
                case BuildStones.Gold: return new Color32(0xC9, 0x84, 0x00, 0xFF);
                case BuildStones.Gem: return new Color32(0x0E, 0x86, 0xC8, 0xFF);
                case BuildStones.Wild: return new Color32(0x7A, 0x45, 0xD6, 0xFF);
                case BuildStones.Fire: return GreyboxWorldBuilder.ElementStone[2];
                case BuildStones.Chain: return new Color32(0x3A, 0x55, 0xC9, 0xFF);
                case BuildStones.Key: return new Color32(0x97, 0x62, 0x1C, 0xFF);
                case BuildStones.Shield: return new Color32(0x0B, 0x8C, 0x7D, 0xFF);
                case BuildStones.Heavy: return new Color32(0x45, 0x50, 0x66, 0xFF);
                case BuildStones.Bouncer: return new Color32(0x2A, 0x93, 0x3C, 0xFF);
                case BuildStones.Mystery: return new Color32(0xA8, 0x3B, 0xB5, 0xFF);
                default: return UiTheme.Ink;
            }
        }

        public static readonly Color Ivory = new Color(0.98f, 0.95f, 0.88f);

        public static string SignIcon(string stoneId)
        {
            return stoneId == BuildStones.Fire ? "sign_fire" : "stone_" + stoneId.ToLowerInvariant();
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

        // The order of the signs in StoneSigns0 to StoneSigns2, one per colour channel.
        private static readonly string[] SignOrder =
        {
            BuildStones.Gold, BuildStones.Gem, BuildStones.Wild, BuildStones.Fire, BuildStones.Chain,
            BuildStones.Key, BuildStones.Shield, BuildStones.Heavy, BuildStones.Bouncer, BuildStones.Mystery,
        };

        private static readonly Dictionary<string, Material> stoneSkins = new Dictionary<string, Material>();

        private static Material StoneSkin(string stoneId)
        {
            Material skin;
            if (stoneSkins.TryGetValue(stoneId, out skin) && skin != null) return skin;
            skin = GreyboxWorldBuilder.MakeMaterial(Ivory, 0f, 0.35f);
            // The build camera looks at the unlit side of the stones: keep the ivory bright there.
            if (skin.HasProperty("_ShadowStrength")) skin.SetFloat("_ShadowStrength", 0.1f);
            if (skin.HasProperty("_AmbientStrength")) skin.SetFloat("_AmbientStrength", 0.8f);
            var sign = System.Array.IndexOf(SignOrder, stoneId);
            if (sign >= 0)
            {
                var tint = StoneColor(stoneId);
                tint.a = 0.1f; // how much the sign glows
                GreyboxWorldBuilder.Patterned(skin, 11 + (sign % 4), tint);
                skin.SetTexture("_SignMap", Resources.Load<Texture2D>("StoneSigns" + (sign / 4)));
            }

            stoneSkins[stoneId] = skin;
            return skin;
        }

        // The same smooth ivory stone as on the home course, with the sign of what it does.
        public static Transform BuildStoneModel(Transform parent, string stoneId)
        {
            var size = stoneId == BuildStones.Heavy ? new Vector3(0.46f, 0.76f, 0.26f) : new Vector3(0.38f, 0.84f, 0.14f);
            GreyboxWorldBuilder.AddPrimitive(parent, PrimitiveType.Cube, "Body", new Vector3(0f, size.y * 0.5f, 0f), size, StoneSkin(stoneId));
            return parent;
        }
    }
}
