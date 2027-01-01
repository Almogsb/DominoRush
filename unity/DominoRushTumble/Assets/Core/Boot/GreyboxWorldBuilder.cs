using System.Collections.Generic;
using DominoRush.Core.Config;
using DominoRush.Features.Tumble;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public sealed class DominoStone
    {
        public Transform pivot;
        public Transform body;
        public Quaternion restRotation;
        public Quaternion toppleRotation;
        public int index;
        public bool big; // ends the run of one element
    }

    public sealed class LandmarkView
    {
        public int index;
        public string id;
        public string name;
        public GameObject root;
        public GameObject[] blocks;
        public GameObject emblem;
        public Transform anchor;
        public Transform spinner;
        public Vector3 spinAxis = Vector3.up;
        public float spinSpeed = 38f;
        public GameObject damageGroup;
        public Material ruinMaterial;
        public Material repairedMaterial;
        public Material grandMaterial;
        public bool exclusiveStages; // model landmarks swap whole stages instead of stacking parts
        public int shownStep = -2;
        public bool shownDamaged;
    }

    public sealed class RivalPlotView
    {
        public int index;
        public GameObject root;
        public GameObject shieldDisc;
        public Transform vaultStack;
        public Renderer baseRenderer;
        public Material normalBase;
        public Material highlightBase;
        public int shownShield = -1;
        public int shownDamaged = -1;
    }

    public sealed class GreyboxWorld
    {
        public Transform root;
        public readonly List<LandmarkView> landmarks = new List<LandmarkView>();
        public readonly List<DominoStone> dominoes = new List<DominoStone>();
        public const int HiddenSmall = 8;
        public const int HiddenBig = 9;
        public readonly Material[,] stoneSkins = new Material[2, 10]; // [golden set, element | 4 + element for a big stone | hidden]
        public bool goldenStones;

        // element -1 turns the stone back to its blank side.
        public void ShowStone(int index, int element)
        {
            var big = dominoes[index].big;
            var skin = element < 0 ? (big ? HiddenBig : HiddenSmall) : big ? 4 + element : element;
            dominoes[index].body.GetComponent<Renderer>().sharedMaterial = stoneSkins[goldenStones ? 1 : 0, skin];
        }

        public readonly List<RivalPlotView> rivals = new List<RivalPlotView>();
        public Transform rocco;
        public Transform roccoHead;
        public Transform roccoBody;
        public Transform roccoEarLeft;
        public Transform roccoEarRight;
        public Transform roccoTail;
        public Transform roccoArmLeft;
        public Transform roccoArmRight;
        public GameObject cardVisual;
        public GameObject beacon;
        public GameObject playerShieldRing;
        public readonly Dictionary<string, GameObject> roccoOutfits = new Dictionary<string, GameObject>();
        public string roccoOutfit = "explorer";
        public readonly List<Transform> clouds = new List<Transform>();
        public readonly List<Transform> butterflies = new List<Transform>();
        public readonly List<Transform> floaters = new List<Transform>();
        public readonly List<Transform> smokePuffs = new List<Transform>();
        public Renderer groundRenderer;
        public Renderer beachRenderer;
        public Renderer waterRenderer;
        public Material groundMaterial;
        public Material beachMaterial;
        public Material waterMaterial;
        public Transform nature; // the valley's own trees, flowers and hills
        public GameObject scenery; // the same for every later world, built when it is reached
        public Material groundNow;
        public int themeWorldIndex = -1;
        public readonly List<Transform> coins = new List<Transform>();
        public readonly List<Vector3> coinVelocities = new List<Vector3>();
        public readonly List<float> coinLife = new List<float>();
        public Material coinMaterial;
    }

    public static class GreyboxWorldBuilder
    {
        private static readonly Color WoodColor = new Color(0.82f, 0.61f, 0.36f);
        private static readonly Color IvoryColor = new Color(0.96f, 0.9f, 0.76f);
        private static readonly Color GrandColor = new Color(1f, 0.78f, 0.22f);

        private static readonly Vector3[] LandmarkPositions =
        {
            new Vector3(-3.7f, 0f, 0.6f),
            new Vector3(3.7f, 0f, 0.6f),
            new Vector3(-4.4f, 0f, 4.8f),
            new Vector3(4.4f, 0f, 4.8f),
            new Vector3(-3.5f, 0f, 9.2f),
            new Vector3(3.5f, 0f, 9.2f),
        };

        public struct Palette
        {
            public Material wood;
            public Material stone;
            public Material dark;
            public Material cream;
            public Material gold;
            public Material barnRed;
            public Material roof;
            public Material white;
            public Material leaf;
            public Material leafLight;
            public Material pink;
            public Material mint;
            public Material sky;
            public Material orange;
            public Material red;
            public Material purple;
            public Material yellow;
            public Material candyStripe;
            public Material fruit;
        }

        public static GreyboxWorld Build(TumbleConfig config)
        {
            var world = new GreyboxWorld();
            var root = new GameObject("GreyboxWorld").transform;
            world.root = root;

            var palette = CreatePalette();

            var groundColor = new Color(0.46f, 0.74f, 0.36f);
            var beachColor = new Color(1f, 0.88f, 0.58f);
            world.groundMaterial = RealMaterial("Grass", 30f, 42f, GrassTint) ?? MakeMaterial(groundColor, 0f, 0.32f);
            world.beachMaterial = RealMaterial("Sand", 26f, 36f, new Color(3.0f, 2.6f, 1.9f)) ?? MakeMaterial(beachColor, 0f, 0.3f);
            world.waterMaterial = MakeWaterMaterial();
            var water = world.waterMaterial;

            world.waterRenderer = AddPrimitive(root, PrimitiveType.Cube, "Water", new Vector3(0f, -0.66f, 15f), new Vector3(74f, 0.1f, 92f), water).GetComponent<Renderer>();
            var foamMat = MakeMaterial(new Color(0.95f, 1f, 1f), 0f, 0.5f);
            var foam = AddPrimitive(root, PrimitiveType.Cylinder, "FoamRing", new Vector3(0f, -0.52f, 5f), new Vector3(21.9f, 0.05f, 30.2f), foamMat);
            foam.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            world.beachRenderer = AddPrimitive(root, PrimitiveType.Cylinder, "Beach", new Vector3(0f, -0.42f, 5f), new Vector3(21.2f, 0.16f, 29.4f), world.beachMaterial).GetComponent<Renderer>();
            AddTexturedTop(world.beachRenderer.gameObject, world.beachMaterial);
            world.groundRenderer = AddPrimitive(root, PrimitiveType.Cylinder, "Island", new Vector3(0f, -0.26f, 5f), new Vector3(19f, 0.25f, 27f), world.groundMaterial).GetComponent<Renderer>();
            AddTexturedTop(world.groundRenderer.gameObject, world.groundMaterial);
            AddPrimitive(root, PrimitiveType.Cube, "Path", new Vector3(0f, 0.005f, 4.5f), new Vector3(2.7f, 0.05f, 27f), RealMaterial("Wood", 1.4f, 13f, new Color(2.1f, 1.7f, 1.35f)) ?? MakeMaterial(new Color(1f, 0.92f, 0.66f), 0f, 0.36f));
            for (var side = -1; side <= 1; side += 2)
            {
                Part(root, PrimitiveType.Cube, "PathEdge_" + side, new Vector3(side * 1.45f, 0.03f, 4.5f), new Vector3(0.18f, 0.08f, 27f), palette.orange);
            }

            // Colorful rounded stepping tiles along the domino course.
            var tileColors = new[] { palette.white, palette.pink, palette.mint, palette.yellow, palette.cream };
            for (var i = 0; i < 20; i++)
            {
                var z = -4.6f + i * 1.48f;
                var x = Mathf.Sin(z * 0.5f) * 0.35f;
                Part(root, PrimitiveType.Cylinder, "StepTile_" + i, new Vector3(x, 0.035f, z), new Vector3(0.92f, 0.02f, 0.72f), tileColors[i % tileColors.Length], new Vector3(0f, (i * 37f) % 60f - 30f, 0f)).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // The course is a row of carved slabs: earth, air, fire, water, over and over. Three crack patterns each.
            // Every stone stands blank until it falls. Small ones turn up ivory with the sign in the element's colour;
            // the big one that ends each run, the beat of the combo, is gold while hidden and then takes the colour itself.
            var signs = Resources.Load<Texture2D>("ElementSigns");
            var ivory = new Color(0.98f, 0.95f, 0.88f, 0.3f); // alpha: how much a sign glows
            var gold = new Color(1f, 0.69f, 0.1f, 0.3f);
            for (var set = 0; set < 2; set++)
            {
                var plain = set == 0 ? ivory : gold;
                for (var i = 0; i < 4; i++)
                {
                    var tint = ElementStone[i];
                    tint.a = 0.25f;
                    world.stoneSkins[set, i] = Patterned(MakeMaterial(plain, set * 0.5f, 0.35f), 11 + i, tint);
                    world.stoneSkins[set, 4 + i] = Patterned(MakeMaterial(tint, 0f, 0.35f), 11 + i, ivory);
                    world.stoneSkins[set, i].SetTexture("_SignMap", signs);
                    world.stoneSkins[set, 4 + i].SetTexture("_SignMap", signs);
                }

                world.stoneSkins[set, GreyboxWorld.HiddenSmall] = MakeMaterial(plain, set * 0.5f, 0.35f);
                world.stoneSkins[set, GreyboxWorld.HiddenBig] = MakeMaterial(set == 0 ? gold : ivory, 0.5f - (set * 0.5f), 0.6f);
            }

            var count = 48;
            for (var i = 0; i < count; i++)
            {
                var domino = new DominoStone { index = i };
                var z = -3.5f + (i * 0.48f);
                var x = Mathf.Sin(i * 0.25f) * 1.25f;
                var pivot = new GameObject("Domino_" + i).transform;
                pivot.SetParent(root, false);
                pivot.position = new Vector3(x, 0.02f, z);
                var dir = Vector3.forward;
                if (i < count - 1)
                {
                    var nextZ = -3.5f + ((i + 1) * 0.48f);
                    var nextX = Mathf.Sin((i + 1) * 0.25f) * 1.25f;
                    dir = new Vector3(nextX - x, 0f, nextZ - z).normalized;
                }

                pivot.rotation = Quaternion.LookRotation(dir);
                var beat = i % ElementCombo.StonesPerElement == ElementCombo.StonesPerElement - 1;
                pivot.localScale = Vector3.one * (beat ? 1.75f : 1.3f);
                var body = AddPrimitive(pivot, PrimitiveType.Cube, "Body", new Vector3(0f, 0.42f, 0f), new Vector3(0.38f, 0.84f, 0.14f), world.stoneSkins[0, beat ? GreyboxWorld.HiddenBig : GreyboxWorld.HiddenSmall]);
                domino.pivot = pivot;
                domino.body = body.transform;
                domino.big = beat;
                domino.restRotation = pivot.rotation;
                domino.toppleRotation = pivot.rotation * Quaternion.Euler(82f, 0f, 0f);
                world.dominoes.Add(domino);
            }

            world.nature = new GameObject("Nature").transform;
            world.nature.SetParent(root, false);
            BuildEnvironment(world.nature, palette, world);
            BuildAmbientLife(world.nature, palette, world);
            var moving = new List<Transform>(world.clouds);
            moving.AddRange(world.butterflies);
            moving.AddRange(world.floaters);
            moving.AddRange(world.smokePuffs);
            MergeParts(world.nature, moving);
            BuildRocco(world, root, palette);
            var worldCfg = config.worlds[0];
            for (var i = 0; i < worldCfg.landmarks.Length; i++)
            {
                var landmark = worldCfg.landmarks[i];
                var view = BuildLandmark(root, i, landmark.id, landmark.name, LandmarkPositions[Mathf.Min(i, LandmarkPositions.Length - 1)], palette, 0, landmark.steps.Length);
                world.landmarks.Add(view);
            }

            for (var i = 0; i < config.rivals.rivalCount; i++)
            {
                // The middle one stands back beside the line: on it, it hid the last element.
                var side = i - ((config.rivals.rivalCount - 1) * 0.5f);
                world.rivals.Add(BuildRival(root, i, side == 0f ? new Vector3(-3f, 0f, 17.4f) : new Vector3(side * 4f, 0f, 14.2f), palette));
            }


            world.cardVisual = AddPrimitive(root, PrimitiveType.Cube, "RelicCard", new Vector3(0f, 2.2f, 2.5f), new Vector3(0.9f, 0.06f, 1.3f), palette.gold);
            world.cardVisual.transform.rotation = Quaternion.Euler(70f, 0f, 0f);
            AddPrimitive(world.cardVisual.transform, PrimitiveType.Sphere, "CardGem", new Vector3(0f, 0f, 0f), new Vector3(0.55f, 0.7f, 0.55f), palette.purple);
            world.cardVisual.SetActive(false);

            var shieldMat = MakeMaterial(new Color(0.32f, 0.68f, 0.96f), 0.2f, 0.75f, true);
            world.playerShieldRing = AddPrimitive(world.rocco, PrimitiveType.Cylinder, "PlayerShieldRing", new Vector3(0f, 0.12f, 0f), new Vector3(2.4f, 0.04f, 2.4f), shieldMat);
            world.playerShieldRing.SetActive(false);

            world.beacon = AddPrimitive(root, PrimitiveType.Cylinder, "WorldBeacon", new Vector3(-2.6f, 4.2f, -0.8f), new Vector3(0.55f, 4.2f, 0.55f), MakeBeamMaterial());
            world.beacon.SetActive(false);

            world.coinMaterial = palette.gold;
            for (var i = 0; i < 16; i++)
            {
                var coin = AddPrimitive(root, PrimitiveType.Cylinder, "Coin_" + i, new Vector3(0f, -10f, 0f), new Vector3(0.48f, 0.04f, 0.48f), palette.gold).transform;
                coin.rotation = Quaternion.Euler(90f, 0f, 0f);
                coin.gameObject.SetActive(false);
                world.coins.Add(coin);
                world.coinVelocities.Add(Vector3.zero);
                world.coinLife.Add(0f);
            }

            world.themeWorldIndex = 0;
            return world;
        }

        public static void ApplyWorldTheme(GreyboxWorld world, TumbleConfig config, int worldIndex)
        {
            if (world == null || config == null || config.worlds == null || config.worlds.Length == 0) return;
            worldIndex = Mathf.Clamp(worldIndex, 0, config.worlds.Length - 1);
            if (world.themeWorldIndex == worldIndex) return;
            world.themeWorldIndex = worldIndex;

            var ground = new[]
            {
                new Color(0.46f, 0.74f, 0.36f),
                new Color(0.98f, 0.62f, 0.74f),
                new Color(0.5f, 0.43f, 0.78f),
                new Color(0.62f, 0.86f, 0.62f),
                new Color(0.95f, 0.72f, 0.38f),
                new Color(0.36f, 0.38f, 0.72f),
            };
            var beach = new[]
            {
                new Color(1f, 0.86f, 0.55f),
                new Color(1f, 0.8f, 0.88f),
                new Color(0.45f, 0.42f, 0.66f),
                new Color(1f, 0.97f, 0.88f),
                new Color(0.9f, 0.86f, 0.74f),
                new Color(0.32f, 0.28f, 0.52f),
            };
            var deep = new[]
            {
                new Color(0.02f, 0.6f, 0.9f),
                new Color(0.95f, 0.38f, 0.62f),
                new Color(0.05f, 0.22f, 0.46f),
                new Color(0.72f, 0.88f, 1f),
                new Color(0.34f, 0.5f, 0.86f),
                new Color(0.08f, 0.1f, 0.3f),
            };
            var foam = new[]
            {
                new Color(0.94f, 1f, 1f),
                new Color(1f, 0.96f, 0.99f),
                new Color(0.55f, 0.9f, 1f),
                new Color(1f, 1f, 1f),
                new Color(0.82f, 0.94f, 1f),
                new Color(0.62f, 0.72f, 1f),
            };
            // Grass belongs to the valley; later worlds stand on their own ground colour.
            world.groundNow = worldIndex == 0 ? world.groundMaterial : Patterned(MakeMaterial(ground[worldIndex], 0f, 0.25f), worldIndex + 1, GroundAccents[worldIndex]);
            foreach (var renderer in world.groundRenderer.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = world.groundNow;
            var textured = world.beachMaterial != null && world.beachMaterial.mainTexture != null;
            SetColor(world.beachMaterial, textured ? beach[worldIndex] * 2.8f : beach[worldIndex]);
            SetWaterColors(world.waterMaterial, deep[worldIndex], foam[worldIndex]);
            SetRoccoOutfit(world, OutfitForWorld(worldIndex));

            var palette = CreatePalette();
            world.nature.gameObject.SetActive(worldIndex == 0);
            if (world.scenery != null) Object.Destroy(world.scenery);
            world.scenery = worldIndex == 0 ? null : BuildScenery(world.root, worldIndex, palette);
            if (worldIndex == 2)
            {
                palette.stone = MakeMaterial(new Color(0.42f, 0.38f, 0.66f), 0f, 0.35f);
                palette.orange = MakeMaterial(new Color(0.24f, 0.9f, 1f), 0.2f, 0.7f, true);
                palette.cream = MakeMaterial(new Color(0.72f, 0.7f, 0.94f), 0f, 0.35f);
                palette.wood = MakeMaterial(new Color(0.5f, 0.44f, 0.78f), 0f, 0.35f);
            }
            else if (worldIndex == 3)
            {
                palette.stone = MakeMaterial(new Color(0.95f, 0.93f, 0.88f), 0f, 0.4f);
                palette.orange = MakeMaterial(new Color(1f, 0.62f, 0.8f), 0f, 0.45f);
                palette.cream = MakeMaterial(new Color(1f, 0.98f, 0.93f), 0f, 0.4f);
                palette.wood = MakeMaterial(new Color(0.52f, 0.82f, 0.52f), 0f, 0.35f);
            }
            else if (worldIndex == 4)
            {
                palette.stone = MakeMaterial(new Color(0.55f, 0.6f, 0.68f), 0.2f, 0.45f);
                palette.orange = MakeMaterial(new Color(1f, 0.8f, 0.22f), 0f, 0.45f);
                palette.cream = MakeMaterial(new Color(0.82f, 0.86f, 0.92f), 0.1f, 0.4f);
                palette.wood = MakeMaterial(new Color(0.86f, 0.3f, 0.26f), 0f, 0.4f);
            }
            else if (worldIndex == 5)
            {
                palette.stone = MakeMaterial(new Color(0.24f, 0.22f, 0.44f), 0f, 0.35f);
                palette.orange = MakeMaterial(new Color(0.88f, 0.22f, 0.24f), 0f, 0.4f);
                palette.cream = MakeMaterial(new Color(0.94f, 0.88f, 0.8f), 0f, 0.35f);
                palette.wood = MakeMaterial(new Color(0.86f, 0.2f, 0.22f), 0f, 0.4f);
            }

            var worldCfg = config.worlds[worldIndex];
            for (var i = 0; i < worldCfg.landmarks.Length && i < LandmarkPositions.Length; i++)
            {
                var landmark = worldCfg.landmarks[i];
                var previous = i < world.landmarks.Count ? world.landmarks[i] : null;
                var step = previous != null ? Mathf.Max(0, previous.shownStep) : 0;
                var damaged = previous != null && previous.shownDamaged;
                if (previous != null && previous.root != null) Object.Destroy(previous.root);
                var view = BuildLandmark(world.root, i, landmark.id, landmark.name, LandmarkPositions[i], palette, worldIndex, landmark.steps.Length);
                ApplyLandmarkState(view, step, damaged);
                if (i < world.landmarks.Count) world.landmarks[i] = view;
                else world.landmarks.Add(view);
            }
        }

        private static Palette CreatePalette()
        {
            return new Palette
            {
                wood = MakeMaterial(new Color(0.96f, 0.66f, 0.3f), 0f, 0.34f),
                stone = MakeMaterial(new Color(0.88f, 0.84f, 0.82f), 0f, 0.3f),
                dark = MakeMaterial(new Color(0.17f, 0.13f, 0.24f), 0f, 0.44f),
                cream = MakeMaterial(new Color(1f, 0.96f, 0.84f), 0f, 0.34f),
                gold = MakeMaterial(new Color(1f, 0.69f, 0.1f), 0.45f, 0.75f, true),
                barnRed = MakeMaterial(new Color(0.95f, 0.22f, 0.18f), 0f, 0.36f),
                roof = MakeMaterial(new Color(0.65f, 0.26f, 0.14f), 0f, 0.3f),
                white = MakeMaterial(new Color(1f, 0.99f, 0.95f), 0f, 0.4f),
                leaf = MakeMaterial(new Color(0.15f, 0.74f, 0.22f), 0f, 0.26f),
                leafLight = MakeMaterial(new Color(0.46f, 0.94f, 0.26f), 0f, 0.26f),
                pink = MakeMaterial(new Color(1f, 0.52f, 0.76f), 0f, 0.46f),
                mint = MakeMaterial(new Color(0.34f, 0.95f, 0.78f), 0f, 0.36f),
                sky = MakeMaterial(new Color(0.24f, 0.7f, 1f), 0f, 0.4f),
                orange = MakeMaterial(new Color(1f, 0.55f, 0.1f), 0f, 0.38f),
                red = MakeMaterial(new Color(0.96f, 0.18f, 0.2f), 0f, 0.38f),
                purple = MakeMaterial(new Color(0.62f, 0.38f, 0.98f), 0f, 0.38f),
                yellow = MakeMaterial(new Color(1f, 0.76f, 0.16f), 0f, 0.46f),
                candyStripe = MakeMaterial(new Color(1f, 0.8f, 0.9f), 0f, 0.5f),
                fruit = MakeMaterial(new Color(1f, 0.2f, 0.2f), 0f, 0.55f),
            };
        }

        private static void BuildEnvironment(Transform root, Palette p, GreyboxWorld world)
        {
            // Trees (trunk + layered canopy) and bushes around the path.
            var treeSpots = new[]
            {
                new Vector3(-5.4f, 0f, -2.4f), new Vector3(5.5f, 0f, -2.0f), new Vector3(-5.7f, 0f, 2.7f),
                new Vector3(5.8f, 0f, 3.1f), new Vector3(-5.5f, 0f, 7.0f), new Vector3(5.6f, 0f, 7.2f),
                new Vector3(-5.2f, 0f, 11.1f), new Vector3(5.3f, 0f, 11.2f), new Vector3(-2.6f, 0f, 12.6f),
                new Vector3(2.7f, 0f, 12.7f),
            };
            for (var i = 0; i < treeSpots.Length; i++)
            {
                var s = treeSpots[i];
                var scale = 0.86f + (i % 3) * 0.12f;
                var tree = new GameObject("Tree_" + i).transform;
                tree.SetParent(root, false);
                tree.localPosition = s;
                tree.localScale = Vector3.one * scale;
                if (Model(tree, i % 2 == 0 ? "tree_single_A" : "tree_single_B", Vector3.zero, 2.6f, i * 47f) != null) continue;
                Part(tree, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 0.45f, 0f), new Vector3(0.34f, 0.45f, 0.34f), p.roof);
                Part(tree, PrimitiveType.Sphere, "Canopy1", new Vector3(0f, 1.35f, 0f), new Vector3(1.5f, 1.0f, 1.5f), p.leaf);
                Part(tree, PrimitiveType.Sphere, "Canopy2", new Vector3(-0.45f, 1.15f, 0.2f), new Vector3(1.05f, 0.8f, 1.05f), p.leafLight);
                Part(tree, PrimitiveType.Sphere, "Canopy3", new Vector3(0.42f, 1.75f, -0.15f), new Vector3(0.95f, 0.75f, 0.95f), p.leafLight);
            }

            var bushSpots = new[]
            {
                new Vector3(-2.9f, 0f, -4.8f), new Vector3(3.1f, 0f, -4.5f), new Vector3(-5.6f, 0f, -3.2f),
                new Vector3(5.8f, 0f, -3.0f), new Vector3(-2.6f, 0f, 7.4f), new Vector3(2.7f, 0f, 7.6f),
            };
            for (var i = 0; i < bushSpots.Length; i++)
            {
                var bush = new GameObject("Bush_" + i).transform;
                bush.SetParent(root, false);
                bush.localPosition = bushSpots[i];
                Part(bush, PrimitiveType.Sphere, "Leaf", new Vector3(0f, 0.28f, 0f), new Vector3(0.95f, 0.55f, 0.85f), p.leaf);
                Part(bush, PrimitiveType.Sphere, "Leaf2", new Vector3(0.35f, 0.24f, 0.15f), new Vector3(0.65f, 0.42f, 0.6f), p.leafLight);
                Part(bush, PrimitiveType.Sphere, "Flower", new Vector3(-0.25f, 0.5f, 0.2f), new Vector3(0.18f, 0.18f, 0.18f), (i % 2 == 0) ? p.pink : p.yellow);
            }

            // Rocks and flower tufts.
            var rockSpots = new[]
            {
                new Vector3(-8.0f, 0f, 0.2f), new Vector3(8.2f, 0f, 1.4f), new Vector3(-5.4f, 0f, 12.6f),
                new Vector3(5.6f, 0f, 12.4f), new Vector3(-1.7f, 0f, -5.2f), new Vector3(1.9f, 0f, -5.0f),
            };
            for (var i = 0; i < rockSpots.Length; i++)
            {
                if (Model(root, "rock_single_" + "ABC"[i % 3], rockSpots[i], 0.7f, i * 37f) != null) continue;
                Part(root, PrimitiveType.Sphere, "Rock_" + i, rockSpots[i] + new Vector3(0f, 0.16f, 0f), new Vector3(0.75f, 0.42f, 0.65f), p.stone, new Vector3(0f, i * 37f, i * 9f));
            }

            // Clouds and distant floating islands for depth.
            var cloudSpots = new[]
            {
                new Vector3(-12f, 11.5f, 22f), new Vector3(11f, 12.4f, 25f), new Vector3(-5f, 13.2f, 32f),
                new Vector3(13f, 10.8f, 16f), new Vector3(-14f, 10.2f, 14f),
            };
            var cloudWhite = CloudMaterial();
            for (var i = 0; i < cloudSpots.Length; i++)
            {
                var cloud = new GameObject("Cloud_" + i).transform;
                cloud.SetParent(root, false);
                cloud.localPosition = cloudSpots[i];
                world.clouds.Add(cloud);
                var s = 1.35f + (i % 3) * 0.3f;
                cloud.localScale = Vector3.one * s;
                Part(cloud, PrimitiveType.Sphere, "Puff1", Vector3.zero, new Vector3(3.2f, 1.4f, 2.2f), cloudWhite);
                Part(cloud, PrimitiveType.Sphere, "Puff2", new Vector3(-1.5f, -0.2f, 0.2f), new Vector3(2.0f, 1.1f, 1.7f), cloudWhite);
                Part(cloud, PrimitiveType.Sphere, "Puff3", new Vector3(1.6f, -0.1f, -0.1f), new Vector3(2.2f, 1.2f, 1.8f), cloudWhite);
            }

            for (var i = 0; i < 3; i++)
            {
                var island = new GameObject("SkyIsland_" + i).transform;
                island.SetParent(root, false);
                island.localPosition = new Vector3(i == 1 ? 11f : -11.5f, 5.2f + i * 0.8f, 6f + i * 6f);
                Part(island, PrimitiveType.Cylinder, "Grass", Vector3.zero, new Vector3(3.2f - i * 0.5f, 0.25f, 2.8f - i * 0.4f), p.leafLight);
                Part(island, PrimitiveType.Cylinder, "Rock", new Vector3(0f, -0.6f, 0f), new Vector3(2.0f - i * 0.3f, 1.2f, 1.8f - i * 0.3f), p.stone);
                Part(island, PrimitiveType.Cylinder, "TreeTrunk", new Vector3(0.4f, 0.55f, 0f), new Vector3(0.22f, 0.4f, 0.22f), p.roof);
                Part(island, PrimitiveType.Sphere, "TreeTop", new Vector3(0.4f, 1.2f, 0f), new Vector3(1.1f, 0.8f, 1.1f), i == 2 ? p.pink : p.leaf);
            }

            var patchMat = MakeMaterial(new Color(0.26f, 0.68f, 0.26f), 0f, 0.22f);
            var patchSpots = new[]
            {
                new Vector3(-5.4f, 0f, 1.2f), new Vector3(5.5f, 0f, 0.6f), new Vector3(-5.6f, 0f, 9.4f),
                new Vector3(5.7f, 0f, 9.6f), new Vector3(-2.4f, 0f, 11.4f), new Vector3(2.5f, 0f, 11.6f),
            };
            for (var i = 0; i < patchSpots.Length; i++)
            {
                Part(root, PrimitiveType.Cylinder, "GrassPatch_" + i, patchSpots[i] + new Vector3(0f, -0.012f, 0f), new Vector3(2.9f - (i % 2) * 0.5f, 0.012f, 2.4f - (i % 3) * 0.25f), patchMat, new Vector3(0f, i * 31f, 0f));
            }

            // Fences flanking the lane entrance and signpost.
            for (var side = -1; side <= 1; side += 2)
            {
                for (var i = 0; i < 3; i++)
                {
                    var fence = new GameObject("Fence_" + side + "_" + i).transform;
                    fence.SetParent(root, false);
                    fence.localPosition = new Vector3(side * 2.15f, 0f, -4.4f + i * 1.15f);
                    Part(fence, PrimitiveType.Cube, "PostA", new Vector3(-0.45f, 0.34f, 0f), new Vector3(0.14f, 0.7f, 0.14f), p.wood);
                    Part(fence, PrimitiveType.Cube, "PostB", new Vector3(0.45f, 0.34f, 0f), new Vector3(0.14f, 0.7f, 0.14f), p.wood);
                    Part(fence, PrimitiveType.Cube, "Rail", new Vector3(0f, 0.46f, 0f), new Vector3(1.08f, 0.12f, 0.09f), p.cream);
                }
            }

            Part(root, PrimitiveType.Cylinder, "SignPost", new Vector3(2.4f, 0.6f, -4.2f), new Vector3(0.13f, 0.6f, 0.13f), p.wood);
            Part(root, PrimitiveType.Cube, "SignBoard", new Vector3(2.4f, 1.15f, -4.2f), new Vector3(0.95f, 0.55f, 0.1f), p.cream, new Vector3(0f, -12f, 0f));

            // Distant hazy hills and islands along the horizon for depth.
            var hillFar = Patterned(MakeMaterial(new Color(0.5f, 0.78f, 0.8f), 0f, 0.05f), 1, Color.white);
            var hillMid = Patterned(MakeMaterial(new Color(0.4f, 0.74f, 0.5f), 0f, 0.05f), 1, Color.white);
            var hillSpots = new[]
            {
                new Vector3(-18f, 0.4f, 44f), new Vector3(20f, 0.7f, 47f), new Vector3(-1f, 0.2f, 54f),
                new Vector3(-34f, 0.2f, 40f), new Vector3(36f, 0.3f, 42f), new Vector3(8f, 0.2f, 62f),
            };
            var hillSizes = new[]
            {
                new Vector3(18f, 4.8f, 8f), new Vector3(22f, 5.6f, 9f), new Vector3(26f, 3.8f, 8f),
                new Vector3(20f, 4.0f, 8f), new Vector3(21f, 4.6f, 9f), new Vector3(24f, 3.2f, 8f),
            };
            for (var i = 0; i < hillSpots.Length; i++)
            {
                Part(root, PrimitiveType.Sphere, "FarHill_" + i, hillSpots[i], hillSizes[i], i % 2 == 0 ? hillFar : hillMid);
            }

            // Near-field grass tufts, daisies and pebbles to enrich the foreground.
            var tuftSpots = new[]
            {
                new Vector3(-3.1f, 0f, -4.3f), new Vector3(3.3f, 0f, -4.5f), new Vector3(-5.2f, 0f, -4.0f),
                new Vector3(5.4f, 0f, -4.1f), new Vector3(-2.6f, 0f, -2.7f), new Vector3(2.8f, 0f, -2.5f),
                new Vector3(-4.1f, 0f, -1.7f), new Vector3(4.3f, 0f, -1.5f), new Vector3(-5.9f, 0f, -0.6f),
                new Vector3(6.0f, 0f, -0.5f), new Vector3(-3.2f, 0f, 3.4f), new Vector3(3.4f, 0f, 3.6f),
                new Vector3(-5.3f, 0f, 5.0f), new Vector3(5.4f, 0f, 5.2f),
            };
            for (var i = 0; i < tuftSpots.Length; i++)
            {
                var tuft = new GameObject("GrassTuft_" + i).transform;
                tuft.SetParent(root, false);
                tuft.localPosition = tuftSpots[i];
                Part(tuft, PrimitiveType.Sphere, "BladeA", new Vector3(-0.12f, 0.16f, 0f), new Vector3(0.26f, 0.34f, 0.2f), p.leafLight, new Vector3(0f, 0f, 14f));
                Part(tuft, PrimitiveType.Sphere, "BladeB", new Vector3(0.12f, 0.18f, 0.05f), new Vector3(0.24f, 0.38f, 0.2f), p.leaf, new Vector3(0f, 0f, -12f));
                Part(tuft, PrimitiveType.Sphere, "BladeC", new Vector3(0f, 0.14f, -0.1f), new Vector3(0.22f, 0.28f, 0.2f), p.leafLight);
            }

            for (var i = 0; i < 8; i++)
            {
                var x = (i % 2 == 0 ? -1f : 1f) * (2.9f + (i / 2) * 0.9f);
                var z = -4.6f + (i / 2) * 1.7f;
                var daisy = new GameObject("Daisy_" + i).transform;
                daisy.SetParent(root, false);
                daisy.localPosition = new Vector3(x, 0f, z);
                Part(daisy, PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.14f, 0f), new Vector3(0.05f, 0.14f, 0.05f), p.leaf);
                Flower(daisy, 0.3f, 0.34f, i % 2 == 0 ? p.white : p.yellow, i % 2 == 0 ? p.yellow : p.orange);
            }

            var pebbleSpots = new[]
            {
                new Vector3(-3.6f, 0.06f, -4.9f), new Vector3(4.0f, 0.06f, -4.6f), new Vector3(-6.3f, 0.06f, 1.6f),
                new Vector3(6.4f, 0.06f, 1.8f), new Vector3(-3.0f, 0.06f, 1.2f), new Vector3(3.2f, 0.06f, 1.0f),
            };
            for (var i = 0; i < pebbleSpots.Length; i++)
            {
                Part(root, PrimitiveType.Sphere, "Pebble_" + i, pebbleSpots[i], new Vector3(0.42f - (i % 2) * 0.12f, 0.16f, 0.36f), i % 3 == 0 ? p.stone : p.cream, new Vector3(0f, i * 41f, 0f));
            }
        }

        private static void BuildAmbientLife(Transform root, Palette p, GreyboxWorld world)
        {
            // Cheerful rainbow arching over the far edge of the island.
            var rainbow = new Material[] { p.red, p.orange, p.yellow, p.leafLight, p.sky, p.purple };
            var puffWhite = CloudMaterial();
            for (var band = 0; band < rainbow.Length; band++)
            {
                var arch = Part(root, PrimitiveType.Cube, "Rainbow_" + band, new Vector3(0f, -0.3f, 27f), Vector3.one, rainbow[band]);
                arch.GetComponent<MeshFilter>().sharedMesh = ShapeMeshes.Arch(6.8f - band * 0.34f, 0.66f, 0.34f, 0.5f);
            }

            for (var side = -1; side <= 1; side += 2)
            {
                Part(root, PrimitiveType.Sphere, "RainbowPuffA", new Vector3(side * 5.9f, 0.1f, 26.6f), new Vector3(3.0f, 1.7f, 1.8f), puffWhite);
                Part(root, PrimitiveType.Sphere, "RainbowPuffB", new Vector3(side * 7.1f, -0.1f, 26.4f), new Vector3(2.0f, 1.2f, 1.5f), puffWhite);
                Part(root, PrimitiveType.Sphere, "RainbowPuffC", new Vector3(side * 4.7f, -0.1f, 26.3f), new Vector3(1.8f, 1.1f, 1.4f), puffWhite);
            }

            // Blossom trees for extra color.
            var blossomSpots = new[]
            {
                new Vector3(-4.7f, 0f, -4.2f), new Vector3(4.9f, 0f, -3.6f), new Vector3(-6.0f, 0f, 5.2f), new Vector3(6.1f, 0f, 5.6f),
            };
            var blossomMats = new Material[]
            {
                MakeMaterial(new Color(1f, 0.55f, 0.74f), 0f, 0.35f),
                MakeMaterial(new Color(1f, 0.78f, 0.86f), 0f, 0.35f),
                MakeMaterial(new Color(1f, 0.92f, 0.95f), 0f, 0.35f),
            };
            for (var i = 0; i < blossomSpots.Length; i++)
            {
                var blossomMat = blossomMats[i % blossomMats.Length];
                var tree = new GameObject("BlossomTree_" + i).transform;
                tree.SetParent(root, false);
                tree.localPosition = blossomSpots[i];
                tree.localScale = Vector3.one * (0.82f + (i % 2) * 0.14f);
                Part(tree, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 0.45f, 0f), new Vector3(0.32f, 0.45f, 0.32f), p.roof);
                Part(tree, PrimitiveType.Sphere, "BlossomA", new Vector3(0f, 1.35f, 0f), new Vector3(1.55f, 1.0f, 1.55f), blossomMat);
                Part(tree, PrimitiveType.Sphere, "BlossomB", new Vector3(-0.45f, 1.15f, 0.2f), new Vector3(1.05f, 0.8f, 1.05f), blossomMat);
                Part(tree, PrimitiveType.Sphere, "BlossomC", new Vector3(0.42f, 1.78f, -0.15f), new Vector3(0.95f, 0.75f, 0.95f), blossomMat);
                Part(tree, PrimitiveType.Sphere, "BlossomD", new Vector3(0.1f, 1.0f, 0.72f), new Vector3(0.6f, 0.5f, 0.6f), blossomMat);
            }

            // Mushrooms near the lane.
            var mushroomSpots = new[]
            {
                new Vector3(-2.55f, 0f, -3.2f), new Vector3(2.6f, 0f, -3.0f), new Vector3(-2.4f, 0f, 6.8f),
                new Vector3(2.45f, 0f, 7.0f), new Vector3(-5.0f, 0f, 7.8f), new Vector3(5.1f, 0f, 8.0f),
            };
            for (var i = 0; i < mushroomSpots.Length; i++)
            {
                var m = new GameObject("Mushroom_" + i).transform;
                m.SetParent(root, false);
                m.localPosition = mushroomSpots[i];
                m.localScale = Vector3.one * (0.85f + (i % 2) * 0.25f);
                Part(m, PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.2f, 0f), new Vector3(0.22f, 0.2f, 0.22f), p.cream);
                Part(m, PrimitiveType.Sphere, "Cap", new Vector3(0f, 0.44f, 0f), new Vector3(0.6f, 0.38f, 0.6f), p.red);
                Part(m, PrimitiveType.Sphere, "DotA", new Vector3(0.16f, 0.55f, 0.12f), new Vector3(0.16f, 0.1f, 0.16f), p.white);
                Part(m, PrimitiveType.Sphere, "DotB", new Vector3(-0.15f, 0.54f, -0.1f), new Vector3(0.12f, 0.08f, 0.12f), p.white);
            }

            // Flower clusters.
            var flowerColors = new Material[] { p.pink, p.yellow, p.white, p.orange, p.purple };
            for (var i = 0; i < 18; i++)
            {
                var angle = i * 0.9f;
                var radius = 2.4f + (i % 3) * 1.35f;
                var x = Mathf.Clamp(Mathf.Cos(angle) * radius + ((i % 2 == 0) ? -3.4f : 3.4f), -5.8f, 5.8f);
                var z = 0.6f + (i / 3) * 1.55f;
                var flower = new GameObject("FlowerCluster_" + i).transform;
                flower.SetParent(root, false);
                flower.localPosition = new Vector3(x, 0f, z);
                Part(flower, PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.18f, 0f), new Vector3(0.07f, 0.17f, 0.07f), p.leaf);
                Flower(flower, 0.38f, 0.5f, flowerColors[i % flowerColors.Length], i % flowerColors.Length == 1 ? p.orange : p.yellow);
            }

            // Drifting butterflies (animated in GreyboxGame).
            var butterflyMats = new Material[]
            {
                MakeMaterial(new Color(1f, 0.55f, 0.74f), 0f, 0.4f, true),
                MakeMaterial(new Color(1f, 0.86f, 0.28f), 0f, 0.4f, true),
                MakeMaterial(new Color(0.28f, 0.7f, 1f), 0f, 0.4f, true),
                MakeMaterial(new Color(1f, 0.55f, 0.12f), 0f, 0.4f, true),
                MakeMaterial(new Color(1f, 0.98f, 0.94f), 0f, 0.4f, true),
                MakeMaterial(new Color(0.64f, 0.42f, 0.94f), 0f, 0.4f, true),
            };
            var butterflySpots = new[]
            {
                new Vector3(-2.2f, 1.1f, 0.2f), new Vector3(2.3f, 1.3f, 1.2f), new Vector3(-3.1f, 1.45f, 4.2f),
                new Vector3(3.2f, 1.15f, 4.8f), new Vector3(-1.9f, 1.5f, 8.8f), new Vector3(2.0f, 1.3f, 9.0f),
            };
            for (var i = 0; i < butterflySpots.Length; i++)
            {
                var butterfly = new GameObject("Butterfly_" + i).transform;
                butterfly.SetParent(root, false);
                butterfly.localPosition = butterflySpots[i];
                var mat = butterflyMats[i % butterflyMats.Length];
                for (var side = -1; side <= 1; side += 2)
                {
                    Part(butterfly, PrimitiveType.Sphere, "WingTop" + side, new Vector3(side * 0.15f, 0.03f, 0.07f), new Vector3(0.28f, 0.03f, 0.2f), mat, new Vector3(0f, side * -24f, side * 22f));
                    Part(butterfly, PrimitiveType.Sphere, "WingLow" + side, new Vector3(side * 0.11f, 0.02f, -0.08f), new Vector3(0.19f, 0.03f, 0.15f), mat, new Vector3(0f, side * 28f, side * 22f));
                }

                Part(butterfly, PrimitiveType.Sphere, "Body", Vector3.zero, new Vector3(0.07f, 0.07f, 0.14f), p.dark);
                MergeParts(butterfly, null);
                world.butterflies.Add(butterfly);
            }

            // Floating balloons for vertical color.
            var floaters = new[]
            {
                new Vector3(-6.6f, 3.6f, 8.8f), new Vector3(6.8f, 4.1f, 7.8f), new Vector3(-5.6f, 4.9f, 15.5f),
            };
            var floaterColors = new Material[] { p.red, p.sky, p.pink };
            for (var i = 0; i < floaters.Length; i++)
            {
                var holder = new GameObject("FloatingBalloon_" + i).transform;
                holder.SetParent(root, false);
                holder.localPosition = floaters[i];
                AddBalloon(holder, Vector3.zero, floaterColors[i], p.white, 0.62f);
                world.floaters.Add(holder);
            }

            // Chimney smoke puffs above the mill and cottage.
            var smokeSpots = new[]
            {
                new Vector3(-3.7f, 2.55f, 4.5f), new Vector3(-4.34f, 3.1f, 4.45f), new Vector3(3.85f, 3.0f, 8.9f),
            };
            for (var i = 0; i < smokeSpots.Length; i++)
            {
                var puff = Part(root, PrimitiveType.Sphere, "SmokePuff_" + i, smokeSpots[i], new Vector3(0.28f, 0.24f, 0.28f), p.white);
                world.smokePuffs.Add(puff.transform);
            }
        }

        private static readonly Vector3[] TreeSpots =
        {
            new Vector3(-5.6f, 0f, -2.6f), new Vector3(5.7f, 0f, -2.3f), new Vector3(-6.9f, 0f, 2.7f), new Vector3(7.0f, 0f, 3.1f),
            new Vector3(-6.6f, 0f, 7.3f), new Vector3(6.7f, 0f, 7.6f), new Vector3(-5.6f, 0f, 11.6f), new Vector3(5.7f, 0f, 11.8f),
        };

        private static readonly Vector3[] SmallSpots =
        {
            new Vector3(-2.6f, 0f, -4.4f), new Vector3(2.8f, 0f, -4.2f), new Vector3(-2.3f, 0f, 2.9f), new Vector3(2.4f, 0f, 2.7f),
            new Vector3(-2.4f, 0f, 7.0f), new Vector3(2.5f, 0f, 7.2f), new Vector3(-7.4f, 0f, 5.0f), new Vector3(7.5f, 0f, 5.3f),
        };

        // What grows and stands around the landmarks of worlds 2 to 6, out to the horizon.
        private static GameObject BuildScenery(Transform parent, int worldIndex, Palette p)
        {
            var root = new GameObject("Scenery_" + worldIndex).transform;
            root.SetParent(parent, false);
            for (var i = 0; i < TreeSpots.Length + SmallSpots.Length; i++)
            {
                var tall = i < TreeSpots.Length;
                var t = new GameObject((tall ? "Tall_" : "Small_") + i).transform;
                t.SetParent(root, false);
                t.localPosition = tall ? TreeSpots[i] : SmallSpots[i - TreeSpots.Length];
                t.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
                t.localScale = Vector3.one * (0.9f + (i % 3) * 0.14f);
                if (tall) BuildTallProp(t, worldIndex, i, p);
                else BuildSmallProp(t, worldIndex, i, p);
            }

            BuildHorizon(root, worldIndex, p);
            MergeParts(root, null);
            return root.gameObject;
        }

        private static void BuildTallProp(Transform t, int worldIndex, int i, Palette p)
        {
            switch (worldIndex)
            {
                case 1: // lollipops and candy canes
                    t.localRotation = Quaternion.Euler(0f, (i % 3 - 1) * 16f, 0f);
                    if (i % 2 == 0)
                    {
                        Part(t, PrimitiveType.Cylinder, "Stick", new Vector3(0f, 1f, 0f), new Vector3(0.12f, 1f, 0.12f), p.white);
                        Part(t, PrimitiveType.Cylinder, "Candy", new Vector3(0f, 2.5f, 0f), new Vector3(1.5f, 0.12f, 1.5f), i % 4 == 0 ? p.red : p.mint, new Vector3(90f, 0f, 0f));
                        Part(t, PrimitiveType.Cylinder, "Swirl", new Vector3(0f, 2.5f, -0.02f), new Vector3(1.0f, 0.13f, 1.0f), p.white, new Vector3(90f, 0f, 0f));
                        Part(t, PrimitiveType.Cylinder, "Core", new Vector3(0f, 2.5f, -0.04f), new Vector3(0.5f, 0.14f, 0.5f), i % 4 == 0 ? p.red : p.mint, new Vector3(90f, 0f, 0f));
                    }
                    else
                    {
                        for (var k = 0; k < 6; k++) Part(t, PrimitiveType.Cylinder, "Cane" + k, new Vector3(0f, 0.2f + k * 0.4f, 0f), new Vector3(0.28f, 0.2f, 0.28f), k % 2 == 0 ? p.red : p.white);
                        for (var k = 1; k <= 5; k++)
                        {
                            var a = Mathf.PI * (1f - k / 5f);
                            Part(t, PrimitiveType.Sphere, "Hook" + k, new Vector3(0.4f + Mathf.Cos(a) * 0.4f, 2.4f + Mathf.Sin(a) * 0.4f, 0f), new Vector3(0.32f, 0.32f, 0.32f), k % 2 == 0 ? p.red : p.white);
                        }
                    }

                    break;
                case 2: // crystal clusters
                {
                    var glow = new[] { CrystalCyan, CrystalViolet, CrystalPink };
                    Part(t, PrimitiveType.Sphere, "Rock", new Vector3(0f, 0.1f, 0f), new Vector3(1.9f, 0.7f, 1.7f), p.dark);
                    for (var k = 0; k < 4; k++)
                    {
                        var lean = new Vector3((k - 1.5f) * 9f, k * 50f, (k - 1.5f) * -13f);
                        Gem(t, "Crystal" + k, new Vector3((k - 1.5f) * 0.36f, 0.9f + (k % 2) * 0.45f, (k % 2) * 0.24f), new Vector3(0.5f, 1.9f + (k % 2) * 0.9f, 0.5f), CrystalMaterial(glow[(i + k) % 3]), lean);
                    }

                    break;
                }
                case 3: // marble columns in bloom
                    Part(t, PrimitiveType.Cylinder, "Foot", new Vector3(0f, 0.12f, 0f), new Vector3(0.95f, 0.12f, 0.95f), p.white);
                    Part(t, PrimitiveType.Cylinder, "Column", new Vector3(0f, 1.3f, 0f), new Vector3(0.5f, 1.2f, 0.5f), p.cream);
                    Part(t, PrimitiveType.Cylinder, "Head", new Vector3(0f, 2.55f, 0f), new Vector3(0.95f, 0.1f, 0.95f), p.white);
                    Part(t, PrimitiveType.Sphere, "Leaves", new Vector3(0f, 2.95f, 0f), new Vector3(1.5f, 0.9f, 1.5f), p.leafLight);
                    Part(t, PrimitiveType.Sphere, "BloomA", new Vector3(-0.4f, 3.15f, -0.45f), new Vector3(0.55f, 0.45f, 0.55f), p.pink);
                    Part(t, PrimitiveType.Sphere, "BloomB", new Vector3(0.45f, 2.95f, -0.5f), new Vector3(0.45f, 0.4f, 0.45f), i % 2 == 0 ? p.yellow : p.purple);
                    break;
                case 4: // towers of toy blocks
                {
                    var blocks = new[] { p.red, p.yellow, p.sky, p.mint };
                    for (var k = 0; k < 3; k++)
                    {
                        var size = 1.1f - k * 0.2f;
                        Part(t, PrimitiveType.Cube, "Block" + k, new Vector3(0f, 0.55f + k * 0.94f, 0f), new Vector3(size, 0.94f, size), blocks[(i + k) % 4], new Vector3(0f, k * 23f, 0f));
                        Part(t, PrimitiveType.Cylinder, "Dot" + k, new Vector3(0f, 0.55f + k * 0.94f, 0f), new Vector3(size * 0.5f, size * 0.52f, size * 0.5f), p.white, new Vector3(90f, k * 23f, 0f));
                    }

                    break;
                }
                default: // lantern posts and plum trees
                    if (i % 2 == 0)
                    {
                        Part(t, PrimitiveType.Cylinder, "Post", new Vector3(0f, 1.3f, 0f), new Vector3(0.12f, 1.3f, 0.12f), p.roof);
                        Part(t, PrimitiveType.Cube, "Arm", new Vector3(0f, 2.5f, 0f), new Vector3(1.5f, 0.1f, 0.12f), p.roof);
                        for (var side = -1; side <= 1; side += 2) Part(t, PrimitiveType.Sphere, "Lantern" + side, new Vector3(side * 0.6f, 2.05f, 0f), new Vector3(0.55f, 0.68f, 0.55f), MakeMaterial(new Color(1f, 0.56f, 0.2f), 0f, 0.5f, true));
                    }
                    else
                    {
                        Part(t, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 0.7f, 0f), new Vector3(0.3f, 0.7f, 0.3f), p.roof, new Vector3(0f, 0f, 8f));
                        Part(t, PrimitiveType.Sphere, "BlossomA", new Vector3(-0.1f, 1.9f, 0f), new Vector3(1.9f, 1.0f, 1.7f), p.pink);
                        Part(t, PrimitiveType.Sphere, "BlossomB", new Vector3(0.45f, 2.3f, 0.1f), new Vector3(1.2f, 0.8f, 1.2f), p.candyStripe);
                    }

                    break;
            }
        }

        private static void BuildSmallProp(Transform t, int worldIndex, int i, Palette p)
        {
            switch (worldIndex)
            {
                case 1:
                    Part(t, PrimitiveType.Sphere, "Gumdrop", new Vector3(0f, 0.2f, 0f), new Vector3(0.7f, 0.62f, 0.7f), i % 3 == 0 ? p.yellow : i % 3 == 1 ? p.mint : p.purple);
                    break;
                case 2:
                    Gem(t, "ShardA", new Vector3(0f, 0.45f, 0f), new Vector3(0.34f, 1.05f, 0.34f), CrystalMaterial(i % 2 == 0 ? CrystalCyan : CrystalPink), new Vector3(10f, 30f, 14f));
                    Gem(t, "ShardB", new Vector3(-0.28f, 0.28f, -0.1f), new Vector3(0.24f, 0.66f, 0.24f), CrystalMaterial(CrystalViolet), new Vector3(-8f, 10f, -20f));
                    Part(t, PrimitiveType.Sphere, "Stone", new Vector3(0.3f, 0.08f, 0f), new Vector3(0.6f, 0.34f, 0.5f), p.dark);
                    break;
                case 3:
                    Part(t, PrimitiveType.Cylinder, "Planter", new Vector3(0f, 0.2f, 0f), new Vector3(0.75f, 0.2f, 0.75f), p.white);
                    Part(t, PrimitiveType.Sphere, "Flowers", new Vector3(0f, 0.5f, 0f), new Vector3(0.7f, 0.45f, 0.7f), i % 2 == 0 ? p.pink : p.yellow);
                    break;
                case 4:
                    Part(t, PrimitiveType.Cylinder, "Gear", new Vector3(0f, 0.42f, 0f), new Vector3(0.84f, 0.09f, 0.84f), p.gold, new Vector3(90f, 0f, 0f));
                    for (var k = 0; k < 3; k++) Part(t, PrimitiveType.Cube, "Teeth" + k, new Vector3(0f, 0.42f, 0f), new Vector3(1.04f, 0.2f, 0.16f), p.gold, new Vector3(0f, 0f, k * 60f));
                    break;
                default:
                    Part(t, PrimitiveType.Cylinder, "Stone", new Vector3(0f, 0.22f, 0f), new Vector3(0.36f, 0.22f, 0.36f), p.cream);
                    Part(t, PrimitiveType.Cube, "Light", new Vector3(0f, 0.56f, 0f), new Vector3(0.36f, 0.3f, 0.36f), MakeMaterial(new Color(1f, 0.74f, 0.3f), 0f, 0.5f, true));
                    Part(t, PrimitiveType.Cube, "Cap", new Vector3(0f, 0.76f, 0f), new Vector3(0.62f, 0.1f, 0.62f), p.dark);
                    break;
            }
        }

        private static readonly Color CrystalCyan = new Color(0.24f, 0.9f, 1f);
        private static readonly Color CrystalViolet = new Color(0.62f, 0.42f, 0.96f);
        private static readonly Color CrystalPink = new Color(0.96f, 0.46f, 0.86f);

        // Clouds light up from inside: lit from below by the grass they turned olive.
        private static Material CloudMaterial()
        {
            return MakeMaterial(new Color(0.92f, 0.96f, 1f), 0f, 0f, true);
        }

        private static void BuildHorizon(Transform root, int worldIndex, Palette p)
        {
            var spots = new[]
            {
                new Vector3(-15f, 0f, 34f), new Vector3(16f, 0f, 36f), new Vector3(-4f, 0f, 44f), new Vector3(-28f, 0f, 38f), new Vector3(29f, 0f, 40f), new Vector3(7f, 0f, 50f),
            };
            var near = MakeMaterial(new[] { Color.white, new Color(1f, 0.74f, 0.84f), new Color(0.44f, 0.36f, 0.72f), Color.white, new Color(0.86f, 0.42f, 0.34f), new Color(0.3f, 0.3f, 0.62f) }[worldIndex], 0f, 0.15f);
            var far = MakeMaterial(new[] { Color.white, new Color(0.8f, 0.94f, 0.9f), new Color(0.34f, 0.28f, 0.6f), new Color(0.92f, 0.95f, 1f), new Color(0.5f, 0.62f, 0.8f), new Color(0.24f, 0.24f, 0.54f) }[worldIndex], 0f, 0.15f);
            for (var i = 0; i < spots.Length; i++)
            {
                var mat = i % 2 == 0 ? near : far;
                switch (worldIndex)
                {
                    case 2: // spires of the cavern
                        for (var k = 0; k < 3; k++) Gem(root, "Spire", spots[i] + new Vector3((k - 1) * 4f, 1.5f, k), new Vector3(4.2f, 10f + (k % 2) * 5f, 4.2f), k == 1 && i % 2 == 0 ? MakeMaterial(CrystalViolet, 0.2f, 0.7f, true) : mat, new Vector3(8f, 40f + k * 30f, (k - 1) * -12f));
                        break;
                    case 4: // factory roofs and chimneys
                        Part(root, PrimitiveType.Cube, "Hall", spots[i] + new Vector3(0f, 2f, 0f), new Vector3(9f, 6f, 5f), mat);
                        Part(root, PrimitiveType.Sphere, "Shore", spots[i] + new Vector3(0f, -1.1f, -1f), new Vector3(16f, 2.6f, 12f), p.mint);
                        for (var k = -1; k <= 1; k++) Part(root, PrimitiveType.Cube, "Window", spots[i] + new Vector3(k * 2.6f, 2.6f, -2.5f), new Vector3(1.3f, 1.5f, 0.2f), p.yellow);
                        Part(root, PrimitiveType.Cylinder, "Chimney", spots[i] + new Vector3(3f, 6f, 0f), new Vector3(1.2f, 4f, 1.2f), p.cream);
                        Part(root, PrimitiveType.Cylinder, "ChimneyBand", spots[i] + new Vector3(3f, 9f, 0f), new Vector3(1.3f, 0.5f, 1.3f), p.red);
                        break;
                    default: // soft hills: ice cream, clouds or night mountains
                        Part(root, PrimitiveType.Sphere, "Hill", spots[i], new Vector3(18f, worldIndex == 5 ? 12f : 8f, 8f), mat);
                        if (worldIndex == 1) Part(root, PrimitiveType.Sphere, "Cherry", spots[i] + new Vector3(0f, 4.4f, 0f), new Vector3(1.6f, 1.6f, 1.6f), p.red);
                        if (worldIndex == 3) Part(root, PrimitiveType.Sphere, "Puff", spots[i] + new Vector3(6f, 1f, -1f), new Vector3(10f, 5f, 6f), mat);
                        break;
                }
            }
        }

        // One renderer per material instead of one per part: the scenery is hundreds of small shapes that never move.
        // Parts that move (clouds, butterflies, balloons, smoke) and models without readable meshes are left alone.
        private static void MergeParts(Transform root, ICollection<Transform> moving)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var merged = new List<GameObject>();
            var shadows = new Dictionary<Material, UnityEngine.Rendering.ShadowCastingMode>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.transform == root || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial == null) continue;
                var skip = false;
                for (var t = filter.transform; t != null && t != root; t = t.parent) skip |= moving != null && moving.Contains(t);
                if (skip) continue;
                List<CombineInstance> group;
                if (!groups.TryGetValue(renderer.sharedMaterial, out group)) groups[renderer.sharedMaterial] = group = new List<CombineInstance>();
                var size = filter.transform.lossyScale;
                var small = filter.sharedMesh == GetPrimitiveMesh(PrimitiveType.Sphere) && Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) < 0.7f;
                group.Add(new CombineInstance { mesh = small ? SmallSphere() : filter.sharedMesh, transform = root.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                shadows[renderer.sharedMaterial] = renderer.shadowCastingMode;
                merged.Add(filter.gameObject);
            }

            foreach (var go in merged)
            {
                go.transform.SetParent(null, false); // gone from the world now; Destroy itself waits for the end of the frame
                Object.Destroy(go);
            }

            foreach (var pair in groups)
            {
                var mesh = new Mesh { name = "Merged", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                var go = new GameObject("Merged", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Key;
                // A shadow smaller than a hand is invisible, but costs a phone as much as a big one.
                renderer.shadowCastingMode = renderer.bounds.size.magnitude < 0.6f ? UnityEngine.Rendering.ShadowCastingMode.Off : shadows[pair.Key];
            }
        }

        private static Mesh smallSphere;
        private static Mesh petalSphere;

        private static Mesh PetalSphere()
        {
            return petalSphere != null ? petalSphere : petalSphere = LowSphere(8, 5);
        }

        // Flowers, eyes, lanterns: a quarter of the triangles of the built-in sphere, same size, smooth shading.
        private static Mesh SmallSphere()
        {
            return smallSphere != null ? smallSphere : smallSphere = LowSphere(14, 8);
        }

        private static Mesh LowSphere(int around, int down)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (var y = 0; y <= down; y++)
            {
                for (var x = 0; x <= around; x++)
                {
                    var a = Mathf.PI * 2f * x / around;
                    var b = Mathf.PI * y / down;
                    vertices.Add(new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)) * 0.5f);
                    uv.Add(new Vector2(x / (float)around, 1f - (y / (float)down)));
                    if (x == around || y == down) continue;
                    var i = (y * (around + 1)) + x;
                    if (y > 0) triangles.AddRange(new[] { i, i + 1, i + around + 1 });
                    if (y < down - 1) triangles.AddRange(new[] { i + 1, i + around + 2, i + around + 1 });
                }
            }

            var mesh = new Mesh { name = "LowSphere" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(vertices.ConvertAll(v => v * 2f));
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            return mesh;
        }

        // What the floor of each world is made of: sprinkles, glowing veins, paving, brick studs, fallen petals.
        private static readonly Color[] GroundAccents =
        {
            Color.white, Color.white, new Color(0.3f, 0.95f, 1f), new Color(0.44f, 0.68f, 0.46f), new Color(1f, 0.9f, 0.6f), new Color(1f, 0.66f, 0.84f),
        };

        // Kinds are listed in ToonDiorama.shader (GroundPattern); 1 is a soft mottle.
        private static Material Patterned(Material material, int kind, Color accent)
        {
            if (!material.HasProperty("_Pattern")) return material;
            material.SetFloat("_Pattern", kind);
            material.SetColor("_PatternColor", accent);
            return material;
        }

        // Earth, air, fire, water.
        public static readonly Color[] ElementStone = { new Color(0.09f, 0.6f, 0.36f), new Color(0.06f, 0.6f, 0.68f), new Color(0.94f, 0.36f, 0.1f), new Color(0.18f, 0.42f, 1f) };
        public static readonly Color[] ElementLight = { new Color(0.25f, 0.9f, 0.5f), new Color(0.2f, 0.85f, 0.95f), new Color(1f, 0.6f, 0.1f), new Color(0.3f, 0.6f, 1f) };

        private static Material CrystalMaterial(Color color)
        {
            var material = MakeMaterial(color, 0.3f, 0.5f, true);
            if (material.HasProperty("_EmissionStrength")) material.SetFloat("_EmissionStrength", 0.2f); // low, so the facets stay readable
            return material;
        }

        private static GameObject Gem(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material, Vector3 euler)
        {
            var go = Part(parent, PrimitiveType.Cube, name, localPosition, localScale, material, euler);
            go.GetComponent<MeshFilter>().sharedMesh = ShapeMeshes.Crystal();
            return go;
        }

        private static void Flower(Transform parent, float height, float size, Material petal, Material heart)
        {
            for (var k = 0; k < 5; k++)
            {
                var a = Mathf.PI * 2f * k / 5f;
                Part(parent, PrimitiveType.Sphere, "Petal" + k, new Vector3(Mathf.Cos(a) * size * 0.34f, height, Mathf.Sin(a) * size * 0.34f), new Vector3(size * 0.56f, size * 0.2f, size * 0.4f), petal, new Vector3(0f, -a * Mathf.Rad2Deg, 16f)).GetComponent<MeshFilter>().sharedMesh = PetalSphere();
            }

            Part(parent, PrimitiveType.Sphere, "Heart", new Vector3(0f, height + size * 0.06f, 0f), new Vector3(size * 0.36f, size * 0.26f, size * 0.36f), heart);
        }

        private static Material PlotMaterial(int worldIndex)
        {
            return Patterned(MakeMaterial(new[] { Color.green, new Color(0.72f, 0.95f, 0.86f), new Color(0.68f, 0.6f, 0.95f), new Color(0.96f, 0.94f, 0.88f), new Color(0.74f, 0.79f, 0.88f), new Color(0.56f, 0.5f, 0.86f) }[worldIndex], 0f, 0.25f), 1, Color.white);
        }

        private static void BuildRocco(GreyboxWorld world, Transform parent, Palette p)
        {
            var root = new GameObject("Rocco").transform;
            root.SetParent(parent, false);
            root.position = new Vector3(-2.7f, 0f, -2.5f); // in front of the farm plot, not on it
            root.localScale = Vector3.one * 1.34f;
            world.rocco = root;
            var model = new GameObject("Model").transform;
            model.SetParent(root, false);
            model.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Part(root, PrimitiveType.Quad, "ContactShadow", new Vector3(0f, 0.05f, 0f), new Vector3(1.7f, 1.45f, 1f), BlobShadowMaterial(), new Vector3(90f, 0f, 0f));

            var fur = MakeMaterial(new Color(0.5f, 0.58f, 0.84f), 0f, 0.4f);
            var furDark = MakeMaterial(new Color(0.2f, 0.22f, 0.38f), 0f, 0.44f);
            var cream = p.cream;
            var hat = MakeMaterial(new Color(1f, 0.8f, 0.2f), 0f, 0.45f);
            var scarf = MakeMaterial(new Color(0.06f, 0.82f, 0.78f), 0f, 0.45f);

            var body = Part(model, PrimitiveType.Sphere, "Body", new Vector3(0f, 0.82f, 0f), new Vector3(0.95f, 1.1f, 0.8f), fur);
            world.roccoBody = body.transform;
            Part(body.transform, PrimitiveType.Sphere, "Belly", new Vector3(0f, -0.02f, 0.28f), new Vector3(0.6f, 0.72f, 0.42f), cream);
            Part(body.transform, PrimitiveType.Sphere, "Scarf", new Vector3(0f, 0.4f, 0.04f), new Vector3(0.98f, 0.26f, 0.98f), scarf);
            Part(body.transform, PrimitiveType.Cube, "ScarfTail", new Vector3(0.28f, 0.28f, 0.42f), new Vector3(0.16f, 0.38f, 0.1f), scarf, new Vector3(18f, 0f, 12f));

            var head = new GameObject("Head").transform;
            head.SetParent(model, false);
            head.localPosition = new Vector3(0f, 1.68f, 0.05f);
            world.roccoHead = head;
            Part(head, PrimitiveType.Sphere, "Skull", Vector3.zero, new Vector3(0.92f, 0.84f, 0.84f), fur);
            Part(head, PrimitiveType.Sphere, "MaskPatchL", new Vector3(-0.21f, 0.08f, 0.3f), new Vector3(0.34f, 0.3f, 0.24f), furDark);
            Part(head, PrimitiveType.Sphere, "MaskPatchR", new Vector3(0.21f, 0.08f, 0.3f), new Vector3(0.34f, 0.3f, 0.24f), furDark);
            Part(head, PrimitiveType.Sphere, "Snout", new Vector3(0f, -0.13f, 0.4f), new Vector3(0.42f, 0.32f, 0.34f), cream);
            Part(head, PrimitiveType.Sphere, "Nose", new Vector3(0f, -0.06f, 0.58f), new Vector3(0.13f, 0.1f, 0.1f), p.dark);
            Part(head, PrimitiveType.Sphere, "EyeL", new Vector3(-0.21f, 0.13f, 0.42f), new Vector3(0.17f, 0.18f, 0.12f), p.dark);
            Part(head, PrimitiveType.Sphere, "EyeR", new Vector3(0.21f, 0.13f, 0.42f), new Vector3(0.17f, 0.18f, 0.12f), p.dark);
            Part(head, PrimitiveType.Sphere, "GlintL", new Vector3(-0.24f, 0.17f, 0.47f), new Vector3(0.085f, 0.085f, 0.05f), p.white);
            Part(head, PrimitiveType.Sphere, "GlintR", new Vector3(0.18f, 0.17f, 0.47f), new Vector3(0.085f, 0.085f, 0.05f), p.white);
            Part(head, PrimitiveType.Cube, "BrowL", new Vector3(-0.22f, 0.31f, 0.37f), new Vector3(0.18f, 0.045f, 0.05f), p.dark, new Vector3(0f, 0f, 16f));
            Part(head, PrimitiveType.Cube, "BrowR", new Vector3(0.22f, 0.31f, 0.37f), new Vector3(0.18f, 0.045f, 0.05f), p.dark, new Vector3(0f, 0f, -16f));
            Part(head, PrimitiveType.Sphere, "Smile", new Vector3(0f, -0.22f, 0.54f), new Vector3(0.24f, 0.08f, 0.06f), p.dark);
            Part(head, PrimitiveType.Sphere, "BlushL", new Vector3(-0.32f, -0.04f, 0.38f), new Vector3(0.16f, 0.1f, 0.06f), p.pink);
            Part(head, PrimitiveType.Sphere, "BlushR", new Vector3(0.32f, -0.04f, 0.38f), new Vector3(0.16f, 0.1f, 0.06f), p.pink);

            var earLeft = new GameObject("EarLeft").transform;
            earLeft.SetParent(head, false);
            earLeft.localPosition = new Vector3(-0.34f, 0.4f, 0f);
            world.roccoEarLeft = earLeft;
            Part(earLeft, PrimitiveType.Sphere, "Outer", Vector3.zero, new Vector3(0.3f, 0.32f, 0.2f), fur);
            Part(earLeft, PrimitiveType.Sphere, "Inner", new Vector3(0f, 0f, 0.07f), new Vector3(0.16f, 0.17f, 0.1f), p.pink);
            var earRight = new GameObject("EarRight").transform;
            earRight.SetParent(head, false);
            earRight.localPosition = new Vector3(0.34f, 0.4f, 0f);
            world.roccoEarRight = earRight;
            Part(earRight, PrimitiveType.Sphere, "Outer", Vector3.zero, new Vector3(0.3f, 0.32f, 0.2f), fur);
            Part(earRight, PrimitiveType.Sphere, "Inner", new Vector3(0f, 0f, 0.07f), new Vector3(0.16f, 0.17f, 0.1f), p.pink);

            // Outfits are toggled groups under the model root (model-space coordinates: head centre is 0,1.68,0.05).
            var explorerOutfit = NewOutfit(world, model, "explorer");
            Part(explorerOutfit, PrimitiveType.Cylinder, "HatBrim", new Vector3(0f, 2.08f, 0.07f), new Vector3(1.05f, 0.035f, 1.05f), hat);
            Part(explorerOutfit, PrimitiveType.Cylinder, "HatCrown", new Vector3(0f, 2.2f, 0.07f), new Vector3(0.6f, 0.13f, 0.6f), hat);
            Part(explorerOutfit, PrimitiveType.Cylinder, "HatBand", new Vector3(0f, 2.13f, 0.07f), new Vector3(0.63f, 0.035f, 0.63f), scarf);
            Part(explorerOutfit, PrimitiveType.Sphere, "HatBadge", new Vector3(0.3f, 2.14f, 0.33f), new Vector3(0.12f, 0.12f, 0.08f), p.gold);

            var builderOutfit = NewOutfit(world, model, "builder");
            var hardHatYellow = MakeMaterial(new Color(1f, 0.8f, 0.2f), 0f, 0.45f);
            var vestOrange = MakeMaterial(new Color(1f, 0.52f, 0.12f), 0f, 0.4f);
            Part(builderOutfit, PrimitiveType.Sphere, "HardHat", new Vector3(0f, 2.28f, 0.07f), new Vector3(1.0f, 0.6f, 1.0f), hardHatYellow);
            Part(builderOutfit, PrimitiveType.Cylinder, "HardHatBrim", new Vector3(0f, 2.12f, 0.07f), new Vector3(1.15f, 0.04f, 1.15f), hardHatYellow);
            Part(builderOutfit, PrimitiveType.Cube, "HardHatRidge", new Vector3(0f, 2.44f, 0.07f), new Vector3(0.24f, 0.07f, 0.95f), vestOrange);
            Part(builderOutfit, PrimitiveType.Sphere, "Vest", new Vector3(0f, 0.9f, 0f), new Vector3(1.0f, 0.86f, 0.88f), vestOrange);
            Part(builderOutfit, PrimitiveType.Cube, "VestStripeL", new Vector3(-0.24f, 0.92f, 0.38f), new Vector3(0.09f, 0.56f, 0.07f), p.white);
            Part(builderOutfit, PrimitiveType.Cube, "VestStripeR", new Vector3(0.24f, 0.92f, 0.38f), new Vector3(0.09f, 0.56f, 0.07f), p.white);
            Part(builderOutfit, PrimitiveType.Cylinder, "Belt", new Vector3(0f, 0.62f, 0f), new Vector3(0.99f, 0.05f, 0.87f), furDark);

            var pirateOutfit = NewOutfit(world, model, "pirate");
            var tricornMat = MakeMaterial(new Color(0.16f, 0.15f, 0.22f), 0f, 0.4f);
            var sashRed = MakeMaterial(new Color(0.86f, 0.2f, 0.22f), 0f, 0.4f);
            Part(pirateOutfit, PrimitiveType.Sphere, "TricornCrown", new Vector3(0f, 2.25f, 0.05f), new Vector3(1.0f, 0.5f, 0.95f), tricornMat);
            Part(pirateOutfit, PrimitiveType.Cylinder, "TricornBrim", new Vector3(0f, 2.12f, 0.05f), new Vector3(1.35f, 0.05f, 1.15f), tricornMat);
            Part(pirateOutfit, PrimitiveType.Cylinder, "Bandana", new Vector3(0f, 2.17f, 0.05f), new Vector3(0.98f, 0.05f, 0.92f), sashRed);
            Part(pirateOutfit, PrimitiveType.Cube, "EyePatch", new Vector3(-0.21f, 1.81f, 0.5f), new Vector3(0.22f, 0.16f, 0.05f), tricornMat);
            Part(pirateOutfit, PrimitiveType.Cube, "EyeStrap", new Vector3(0f, 1.86f, 0.42f), new Vector3(0.74f, 0.05f, 0.06f), tricornMat, new Vector3(0f, 0f, 12f));
            Part(pirateOutfit, PrimitiveType.Cube, "Sash", new Vector3(0f, 1.0f, 0f), new Vector3(0.95f, 0.18f, 0.86f), sashRed, new Vector3(0f, 0f, 32f));

            var minerOutfit = NewOutfit(world, model, "miner");
            var minerBlue = MakeMaterial(new Color(0.24f, 0.64f, 0.95f), 0f, 0.45f);
            Part(minerOutfit, PrimitiveType.Sphere, "MinerHat", new Vector3(0f, 2.26f, 0.07f), new Vector3(0.98f, 0.55f, 0.98f), minerBlue);
            Part(minerOutfit, PrimitiveType.Cylinder, "MinerBrim", new Vector3(0f, 2.11f, 0.07f), new Vector3(1.1f, 0.04f, 1.1f), minerBlue);
            Part(minerOutfit, PrimitiveType.Sphere, "HeadLamp", new Vector3(0f, 2.36f, 0.62f), new Vector3(0.22f, 0.22f, 0.16f), p.yellow);
            Part(minerOutfit, PrimitiveType.Cylinder, "MinerBelt", new Vector3(0f, 0.62f, 0f), new Vector3(0.97f, 0.05f, 0.85f), p.dark);

            var floralOutfit = NewOutfit(world, model, "floralkit");
            Part(floralOutfit, PrimitiveType.Cylinder, "HatBrim", new Vector3(0f, 2.08f, 0.07f), new Vector3(1.05f, 0.035f, 1.05f), hat);
            Part(floralOutfit, PrimitiveType.Cylinder, "HatCrown", new Vector3(0f, 2.2f, 0.07f), new Vector3(0.6f, 0.13f, 0.6f), hat);
            Part(floralOutfit, PrimitiveType.Cylinder, "HatBand", new Vector3(0f, 2.13f, 0.07f), new Vector3(0.63f, 0.035f, 0.63f), scarf);
            Part(floralOutfit, PrimitiveType.Sphere, "FlowerPink", new Vector3(-0.38f, 2.2f, 0.25f), new Vector3(0.26f, 0.22f, 0.26f), p.pink);
            Part(floralOutfit, PrimitiveType.Sphere, "FlowerYellow", new Vector3(0.38f, 2.18f, 0.25f), new Vector3(0.24f, 0.2f, 0.24f), p.yellow);
            Part(floralOutfit, PrimitiveType.Sphere, "FlowerWhite", new Vector3(0.05f, 2.36f, 0.1f), new Vector3(0.24f, 0.2f, 0.24f), p.white);
            Part(floralOutfit, PrimitiveType.Sphere, "Leaf", new Vector3(-0.22f, 2.14f, 0.32f), new Vector3(0.2f, 0.1f, 0.16f), p.leaf);

            var astroOutfit = NewOutfit(world, model, "astro");
            var bubble = MakeMaterial(new Color(0.55f, 0.86f, 1f), 0.1f, 0.7f, true);
            var collarOrange = MakeMaterial(new Color(1f, 0.55f, 0.15f), 0f, 0.45f);
            Part(astroOutfit, PrimitiveType.Cylinder, "BubbleCollar", new Vector3(0f, 1.34f, 0.05f), new Vector3(1.0f, 0.06f, 0.98f), collarOrange);
            Part(astroOutfit, PrimitiveType.Sphere, "Helmet", new Vector3(0f, 2.16f, -0.02f), new Vector3(1.12f, 0.72f, 1.0f), p.white);
            Part(astroOutfit, PrimitiveType.Sphere, "Visor", new Vector3(0f, 2.2f, 0.3f), new Vector3(0.8f, 0.34f, 0.44f), bubble);
            Part(astroOutfit, PrimitiveType.Cylinder, "Antenna", new Vector3(0.32f, 2.34f, 0.02f), new Vector3(0.04f, 0.22f, 0.04f), p.white);
            Part(astroOutfit, PrimitiveType.Sphere, "AntennaTip", new Vector3(0.32f, 2.58f, 0.02f), new Vector3(0.14f, 0.14f, 0.14f), p.red);
            Part(astroOutfit, PrimitiveType.Cube, "ChestPanel", new Vector3(0f, 1.0f, 0.42f), new Vector3(0.42f, 0.3f, 0.06f), collarOrange);
            Part(astroOutfit, PrimitiveType.Sphere, "ChestLight", new Vector3(0f, 1.0f, 0.47f), new Vector3(0.12f, 0.12f, 0.08f), p.yellow);

            // Tail: ringed segments, curved behind.
            var tail = new GameObject("Tail").transform;
            tail.SetParent(model, false);
            tail.localPosition = new Vector3(0f, 0.62f, -0.36f);
            tail.localRotation = Quaternion.Euler(-38f, 0f, 0f);
            world.roccoTail = tail;
            for (var i = 0; i < 6; i++)
            {
                var size = 0.36f - (i * 0.035f);
                Part(tail, PrimitiveType.Sphere, "TailSeg_" + i, new Vector3(0f, 0f, 0.18f + (i * 0.27f)), new Vector3(size, size * 0.86f, 0.33f), (i % 2 == 0) ? fur : furDark);
            }

            for (var side = -1; side <= 1; side += 2)
            {
                var arm = new GameObject(side < 0 ? "ArmLeft" : "ArmRight").transform;
                arm.SetParent(model, false);
                arm.localPosition = new Vector3(side * 0.48f, 1.06f, 0.08f);
                arm.localRotation = Quaternion.Euler(0f, 0f, side * -28f);
                Part(arm, PrimitiveType.Capsule, "Arm", new Vector3(0f, -0.2f, 0f), new Vector3(0.24f, 0.28f, 0.24f), fur);
                Part(arm, PrimitiveType.Sphere, "Paw", new Vector3(0f, -0.44f, 0.04f), new Vector3(0.24f, 0.2f, 0.26f), cream);
                if (side < 0)
                {
                    world.roccoArmLeft = arm;
                }
                else
                {
                    world.roccoArmRight = arm;
                }

                Part(model, PrimitiveType.Sphere, side < 0 ? "FootLeft" : "FootRight", new Vector3(side * 0.26f, 0.11f, 0.22f), new Vector3(0.3f, 0.16f, 0.42f), furDark);
            }

            // One mesh per colour and moving limb instead of forty small parts.
            var limbs = new List<Transform> { world.roccoBody, head, earLeft, earRight, tail, world.roccoArmLeft, world.roccoArmRight };
            foreach (var outfit in world.roccoOutfits.Values)
            {
                outfit.SetActive(true); // only active parts are merged
                limbs.Add(outfit.transform);
            }

            foreach (var limb in limbs) MergeParts(limb, limbs);
            MergeParts(model, limbs);
            SetRoccoOutfit(world, "explorer");
        }

        private static Transform NewOutfit(GreyboxWorld world, Transform model, string name)
        {
            var go = new GameObject("Outfit_" + name);
            go.transform.SetParent(model, false);
            go.SetActive(false);
            world.roccoOutfits[name] = go;
            return go.transform;
        }

        private static LandmarkView BuildLandmark(Transform parent, int index, string id, string name, Vector3 position, Palette p, int worldIndex, int stepCount)
        {
            var view = new LandmarkView
            {
                index = index,
                id = id,
                name = name,
                ruinMaterial = p.stone,
                repairedMaterial = p.cream,
                grandMaterial = p.gold,
            };

            var root = new GameObject("Landmark_" + id).transform;
            root.SetParent(parent, false);
            root.position = position;
            view.root = root.gameObject;

            Part(root, PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.08f, 0f), new Vector3(3.4f, 0.07f, 3.3f), p.yellow);
            // Photo grass only in the green valley: later worlds recolour their ground, and the plots follow the palette.
            // One shared material, because landmarks are rebuilt on every world switch.
            if (plotGrassMaterial == null) plotGrassMaterial = RealMaterial("Grass", 6f, 6f, GrassTint);
            var plotGrass = worldIndex == 0 ? plotGrassMaterial : null;
            AddTexturedTop(Part(root, PrimitiveType.Cylinder, "BaseGrass", new Vector3(0f, 0.13f, 0f), new Vector3(3.15f, 0.05f, 3.05f), plotGrass ?? PlotMaterial(worldIndex)), plotGrass);
            Part(root, PrimitiveType.Quad, "ContactShadow", new Vector3(0f, 0.014f, 0f), new Vector3(4.15f, 4.0f, 1f), BlobShadowMaterial(), new Vector3(90f, 0f, 0f));
            root.localScale = Vector3.one * 1.16f;

            var ruin = new GameObject("Ruin").transform;
            ruin.SetParent(root, false);
            Part(ruin, PrimitiveType.Cylinder, "RuinedTower", new Vector3(-0.35f, 0.62f, -0.2f), new Vector3(1.05f, 0.62f, 1.05f), p.stone);
            Part(ruin, PrimitiveType.Cylinder, "TowerBand", new Vector3(-0.35f, 1.1f, -0.2f), new Vector3(1.12f, 0.1f, 1.12f), p.orange);
            Part(ruin, PrimitiveType.Cube, "RuinedWallA", new Vector3(0.55f, 0.55f, 0.15f), new Vector3(1.55f, 0.85f, 0.5f), p.stone, new Vector3(0f, 14f, 16f));
            Part(ruin, PrimitiveType.Cube, "RuinedWallB", new Vector3(-0.15f, 0.34f, 0.75f), new Vector3(1.1f, 0.55f, 0.45f), p.stone, new Vector3(0f, -12f, -8f));
            Part(ruin, PrimitiveType.Cube, "ScaffoldA", new Vector3(0.9f, 0.55f, -0.5f), new Vector3(0.16f, 1.1f, 0.16f), p.wood, new Vector3(0f, 0f, 8f));
            Part(ruin, PrimitiveType.Cube, "ScaffoldB", new Vector3(0.9f, 0.55f, 0.2f), new Vector3(0.16f, 1.1f, 0.16f), p.wood, new Vector3(0f, 0f, -6f));
            Part(ruin, PrimitiveType.Cube, "ScaffoldBeam", new Vector3(0.9f, 1.05f, -0.15f), new Vector3(0.14f, 0.14f, 1.05f), p.wood, new Vector3(0f, 0f, 0f));
            Part(ruin, PrimitiveType.Cube, "Crate", new Vector3(0.2f, 0.36f, 0.6f), new Vector3(0.55f, 0.5f, 0.5f), p.wood, new Vector3(0f, 22f, 0f));
            Part(ruin, PrimitiveType.Cube, "PlanFlag", new Vector3(1.15f, 1.45f, -0.15f), new Vector3(0.5f, 0.34f, 0.05f), p.sky, new Vector3(0f, 20f, 0f));
            Part(ruin, PrimitiveType.Sphere, "Rubble", new Vector3(0.1f, 0.26f, 0.55f), new Vector3(0.62f, 0.36f, 0.5f), p.stone, new Vector3(22f, 20f, 0f));
            if (index % 2 == 1) ruin.localScale = new Vector3(-1f, 1f, 1f);
            var ruinAccent = index % 3 == 0 ? p.orange : (index % 3 == 1 ? p.pink : p.mint);
            Part(ruin, PrimitiveType.Cylinder, "BrokenRoof", new Vector3(-0.35f, 1.3f, -0.2f), new Vector3(1.25f, 0.12f, 1.25f), p.roof);
            Part(ruin, PrimitiveType.Cube, "RoofShard", new Vector3(0.35f, 1.52f, 0.05f), new Vector3(0.75f, 0.16f, 0.85f), p.roof, new Vector3(0f, 20f, -20f));
            Part(ruin, PrimitiveType.Sphere, "Moss", new Vector3(0.55f, 0.95f, 0.25f), new Vector3(0.85f, 0.26f, 0.6f), p.leafLight);
            Part(ruin, PrimitiveType.Sphere, "Moss2", new Vector3(-0.85f, 0.32f, 0.5f), new Vector3(0.62f, 0.24f, 0.5f), p.leaf);
            Part(ruin, PrimitiveType.Sphere, "RuinBloom", new Vector3(-0.75f, 0.22f, 0.95f), new Vector3(0.3f, 0.24f, 0.3f), ruinAccent == p.pink ? p.yellow : p.pink);
            Part(ruin, PrimitiveType.Cylinder, "PebbleA", new Vector3(1.25f, 0.16f, 0.78f), new Vector3(0.36f, 0.14f, 0.32f), p.stone);
            Part(ruin, PrimitiveType.Cube, "ToolBox", new Vector3(-1.05f, 0.32f, -0.55f), new Vector3(0.46f, 0.36f, 0.36f), ruinAccent, new Vector3(0f, -18f, 0f));

            float height;
            if (worldIndex == 1)
            {
                height = BuildCandyLandmark(root, id, p, view, stepCount, -1);
            }
            else if (worldIndex >= 2)
            {
                height = BuildThemedLandmark(root, worldIndex, index, p, view, stepCount);
            }
            else
            {
                height = BuildValleyLandmark(root, id, p, view, stepCount, -1);
            }

            // The builders put doors, windows and signs at +z; the player looks from -z. Models are turned already.
            if (!view.exclusiveStages)
            {
                foreach (var block in view.blocks) if (block != null) block.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            view.anchor = new GameObject("Anchor").transform;
            view.anchor.SetParent(root, false);
            view.anchor.localPosition = new Vector3(0f, height + 0.35f, 0f);

            view.emblem = Part(root, PrimitiveType.Cube, "Emblem", new Vector3(0f, height + 0.35f, 0f), new Vector3(0.2f, 0.2f, 0.2f), p.gold);
            view.emblem.transform.localRotation = Quaternion.Euler(45f, 0f, 35.3f); // a diamond standing on its tip
            view.damageGroup = new GameObject("Damage").gameObject;
            view.damageGroup.transform.SetParent(root, false);
            Part(view.damageGroup.transform, PrimitiveType.Cube, "BoardA", new Vector3(-0.5f, 0.8f, 0.9f), new Vector3(1.4f, 0.18f, 0.08f), p.wood, new Vector3(18f, 20f, 32f));
            Part(view.damageGroup.transform, PrimitiveType.Cube, "BoardB", new Vector3(0.5f, 0.7f, 0.86f), new Vector3(1.2f, 0.18f, 0.08f), p.wood, new Vector3(-12f, -18f, -28f));
            Part(view.damageGroup.transform, PrimitiveType.Sphere, "Warning", new Vector3(0f, height + 0.85f, 0f), new Vector3(0.5f, 0.5f, 0.5f), p.orange);
            view.damageGroup.SetActive(false);

            MergeParts(ruin, null);
            foreach (var block in view.blocks) if (block != null) MergeParts(block.transform, new[] { view.spinner });
            if (view.spinner != null) MergeParts(view.spinner, null);
            ApplyLandmarkState(view, -1, false);
            return view;
        }

        private static float BuildValleyLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount, int unused)
        {
            var modelHeight = BuildModelLandmark(root, id, view, stepCount);
            if (modelHeight > 0f) return modelHeight;
            switch (id)
            {
                case "farm":
                    return BuildFarm(root, p, view, stepCount);
                case "windmill":
                    return BuildWindmill(root, p, view, stepCount);
                case "mill":
                    return BuildMill(root, p, view, stepCount);
                case "town-gate":
                    return BuildTownGate(root, p, view, stepCount);
                case "orchard":
                    return BuildOrchard(root, p, view, stepCount);
                default:
                    return BuildCottage(root, p, view, stepCount);
            }
        }

        private static float BuildCandyLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount, int unused)
        {
            switch (id)
            {
                case "lighthouse":
                    return BuildLighthouse(root, p, view, stepCount);
                case "candy-shop":
                    return BuildCandyShop(root, p, view, stepCount);
                case "pier":
                    return BuildPier(root, p, view, stepCount);
                case "carousel":
                    return BuildCarousel(root, p, view, stepCount);
                case "balloon-dock":
                    return BuildBalloonDock(root, p, view, stepCount);
                default:
                    return BuildHarborBell(root, p, view, stepCount);
            }
        }

        private static GameObject MakeStep(Transform root, int index, string name)
        {
            var step = new GameObject(name + "_" + index).transform;
            step.SetParent(root, false);
            return step.gameObject;
        }

        private static float BuildFarm(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "BarnBody", new Vector3(0f, 1.05f, 0f), new Vector3(2.3f, 1.4f, 1.8f), p.barnRed);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.72f, 0.92f), new Vector3(0.72f, 0.95f, 0.08f), p.cream);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofA", new Vector3(-0.62f, 1.9f, 0f), new Vector3(1.45f, 0.18f, 2.05f), p.roof, new Vector3(0f, 0f, 32f));
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofB", new Vector3(0.62f, 1.9f, 0f), new Vector3(1.45f, 0.18f, 2.05f), p.roof, new Vector3(0f, 0f, -32f));
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Silo", new Vector3(1.5f, 1.15f, -0.45f), new Vector3(0.72f, 1.05f, 0.72f), p.cream);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "SiloCap", new Vector3(1.5f, 2.28f, -0.45f), new Vector3(0.78f, 0.45f, 0.78f), p.barnRed);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowL", new Vector3(-0.65f, 1.2f, 0.92f), new Vector3(0.32f, 0.34f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowR", new Vector3(0.65f, 1.2f, 0.92f), new Vector3(0.32f, 0.34f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "HayBale", new Vector3(-1.6f, 0.45f, 0.9f), new Vector3(0.7f, 0.5f, 0.6f), p.yellow);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "WeatherVane", new Vector3(0f, 2.85f, 0f), new Vector3(0.05f, 0.4f, 0.05f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "VaneArrow", new Vector3(0.1f, 3.12f, 0f), new Vector3(0.55f, 0.08f, 0.06f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "FenceA", new Vector3(-1.75f, 0.55f, 0.3f), new Vector3(0.12f, 0.6f, 1.3f), p.cream);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "BannerL", new Vector3(-1.25f, 1.9f, 0.65f), new Vector3(0.42f, 0.55f, 0.05f), p.gold, new Vector3(0f, 0f, -12f));
            return 2.9f;
        }

        private static float BuildWindmill(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "TowerBase", new Vector3(0f, 0.95f, 0f), new Vector3(1.75f, 0.95f, 1.75f), p.cream);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "TowerMid", new Vector3(0f, 1.95f, 0f), new Vector3(1.35f, 0.7f, 1.35f), p.white);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.65f, 0.9f), new Vector3(0.55f, 0.85f, 0.1f), p.wood);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "Cap", new Vector3(0f, 2.78f, 0f), new Vector3(1.55f, 0.24f, 1.55f), p.roof);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "CapTop", new Vector3(0f, 3.04f, 0f), new Vector3(0.7f, 0.45f, 0.7f), p.barnRed);
            var spinner = new GameObject("Blades").transform;
            spinner.SetParent(view.blocks[2].transform, false);
            spinner.localPosition = new Vector3(0f, 2.55f, 0.95f);
            for (var i = 0; i < 4; i++)
            {
                var blade = new GameObject("Blade_" + i).transform;
                blade.SetParent(spinner, false);
                blade.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                Part(blade, PrimitiveType.Cube, "Spar", new Vector3(0f, 0.8f, 0f), new Vector3(0.13f, 1.7f, 0.1f), p.wood);
                Part(blade, PrimitiveType.Cube, "Sail", new Vector3(0.28f, 1.05f, 0f), new Vector3(0.46f, 1.15f, 0.06f), p.cream);
            }

            Part(spinner, PrimitiveType.Sphere, "Hub", Vector3.zero, new Vector3(0.32f, 0.32f, 0.28f), p.gold);
            view.spinner = spinner;
            view.spinAxis = Vector3.forward;
            view.spinSpeed = 42f;
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "WindowTop", new Vector3(0f, 2.25f, 0.78f), new Vector3(0.3f, 0.34f, 0.08f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "FlagPole", new Vector3(0.9f, 3.35f, 0f), new Vector3(0.06f, 0.7f, 0.06f), p.dark);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Flag", new Vector3(1.15f, 3.55f, 0f), new Vector3(0.5f, 0.3f, 0.05f), p.red);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldRing", new Vector3(0f, 1.35f, 0f), new Vector3(1.52f, 0.14f, 1.52f), p.gold);
            return 3.45f;
        }

        private static float BuildMill(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "MillBody", new Vector3(0.35f, 0.95f, 0f), new Vector3(1.9f, 1.25f, 1.65f), p.cream);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Door", new Vector3(0.35f, 0.68f, 0.84f), new Vector3(0.5f, 0.8f, 0.08f), p.wood);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofA", new Vector3(0.35f, 1.72f, -0.42f), new Vector3(2.1f, 0.16f, 1.1f), p.roof, new Vector3(28f, 0f, 0f));
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofB", new Vector3(0.35f, 1.72f, 0.42f), new Vector3(2.1f, 0.16f, 1.1f), p.roof, new Vector3(-28f, 0f, 0f));
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Chimney", new Vector3(0.95f, 2.05f, -0.3f), new Vector3(0.28f, 0.45f, 0.28f), p.stone);
            view.blocks[2] = MakeStep(root, 2, "Step");
            var wheel = new GameObject("WaterWheel").transform;
            wheel.SetParent(view.blocks[2].transform, false);
            wheel.localPosition = new Vector3(-0.85f, 0.85f, 0.1f);
            Part(wheel, PrimitiveType.Cylinder, "WheelDisk", Vector3.zero, new Vector3(1.45f, 0.08f, 1.45f), p.wood, new Vector3(0f, 0f, 90f));
            for (var i = 0; i < 6; i++)
            {
                var spoke = new GameObject("Spoke_" + i).transform;
                spoke.SetParent(wheel, false);
                spoke.localRotation = Quaternion.Euler(i * 30f, 0f, 0f);
                Part(spoke, PrimitiveType.Cube, "Paddle", new Vector3(0f, 0f, 0.7f), new Vector3(0.14f, 1.5f, 0.14f), p.barnRed);
            }

            view.spinner = wheel;
            view.spinAxis = Vector3.right;
            view.spinSpeed = 34f;
            Part(view.blocks[2].transform, PrimitiveType.Cube, "Window1", new Vector3(0.3f, 1.15f, 0.84f), new Vector3(0.34f, 0.36f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "Window2", new Vector3(0.95f, 1.15f, 0.84f), new Vector3(0.34f, 0.36f, 0.07f), p.yellow);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "SackA", new Vector3(1.25f, 0.42f, 0.95f), new Vector3(0.5f, 0.55f, 0.5f), p.cream, new Vector3(0f, 15f, 0f));
            Part(view.blocks[3].transform, PrimitiveType.Cube, "SackB", new Vector3(0.8f, 0.35f, 1.05f), new Vector3(0.42f, 0.42f, 0.42f), p.cream, new Vector3(0f, -20f, 0f));
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldWheelRim", new Vector3(-0.85f, 0.85f, 0.1f), new Vector3(1.62f, 0.12f, 1.62f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Banner", new Vector3(-1.35f, 1.65f, 0.5f), new Vector3(0.4f, 0.5f, 0.05f), p.sky, new Vector3(0f, 0f, 14f));
            return 2.65f;
        }

        private static float BuildTownGate(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "TowerL", new Vector3(-0.95f, 1.1f, 0f), new Vector3(0.95f, 2.0f, 1.1f), p.stone);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "TowerR", new Vector3(0.95f, 1.1f, 0f), new Vector3(0.95f, 2.0f, 1.1f), p.stone);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "Arch", new Vector3(0f, 1.95f, 0f), new Vector3(1.2f, 0.35f, 1.05f), p.cream);
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "ArchTop", new Vector3(0f, 2.2f, 0f), new Vector3(0.9f, 0.12f, 0.9f), p.cream, new Vector3(0f, 0f, 90f));
            Part(view.blocks[1].transform, PrimitiveType.Cube, "GateDoor", new Vector3(0f, 0.75f, 0.55f), new Vector3(0.95f, 1.25f, 0.12f), p.wood);
            view.blocks[2] = MakeStep(root, 2, "Step");
            for (var side = -1; side <= 1; side += 2)
            {
                Part(view.blocks[2].transform, PrimitiveType.Cube, "BattlementA" + side, new Vector3(side * 1.22f, 2.18f, 0.3f), new Vector3(0.3f, 0.28f, 0.3f), p.stone);
                Part(view.blocks[2].transform, PrimitiveType.Cube, "BattlementB" + side, new Vector3(side * 0.72f, 2.18f, -0.3f), new Vector3(0.3f, 0.28f, 0.3f), p.stone);
                Part(view.blocks[2].transform, PrimitiveType.Cube, "Banner" + side, new Vector3(side * 0.95f, 1.4f, 0.58f), new Vector3(0.42f, 0.7f, 0.05f), side < 0 ? p.sky : p.red);
            }

            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "LanternL", new Vector3(-0.95f, 2.3f, 0.35f), new Vector3(0.22f, 0.24f, 0.22f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "LanternR", new Vector3(0.95f, 2.3f, 0.35f), new Vector3(0.22f, 0.24f, 0.22f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Crest", new Vector3(0f, 2.42f, 0.56f), new Vector3(0.55f, 0.55f, 0.1f), p.gold, new Vector3(0f, 0f, 45f));
            return 2.75f;
        }

        private static float BuildOrchard(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "FenceL", new Vector3(-1.5f, 0.45f, 0.5f), new Vector3(0.14f, 0.55f, 1.7f), p.wood);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "FenceR", new Vector3(1.5f, 0.45f, 0.5f), new Vector3(0.14f, 0.55f, 1.7f), p.wood);
            view.blocks[1] = MakeStep(root, 1, "Step");
            AddFruitTree(view.blocks[1].transform, new Vector3(-0.7f, 0f, 0f), 1f, p);
            AddFruitTree(view.blocks[1].transform, new Vector3(0.75f, 0f, -0.2f), 0.9f, p);
            view.blocks[2] = MakeStep(root, 2, "Step");
            AddFruitTree(view.blocks[2].transform, new Vector3(0f, 0f, 0.65f), 1.1f, p);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "CrateA", new Vector3(-1.2f, 0.35f, 1.0f), new Vector3(0.55f, 0.5f, 0.55f), p.wood);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "AppleRed", new Vector3(-1.2f, 0.68f, 1.0f), new Vector3(0.42f, 0.36f, 0.42f), p.fruit);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "Beehive", new Vector3(1.25f, 0.7f, 1.0f), new Vector3(0.45f, 0.5f, 0.45f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "HiveTop", new Vector3(1.25f, 1.25f, 1.0f), new Vector3(0.46f, 0.3f, 0.46f), p.orange);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldApple", new Vector3(0.75f, 1.55f, -0.2f), new Vector3(0.28f, 0.28f, 0.28f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Scarecrow", new Vector3(-1.35f, 1.1f, -0.55f), new Vector3(0.14f, 1.4f, 0.14f), p.wood);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "ScarecrowHat", new Vector3(-1.35f, 1.85f, -0.55f), new Vector3(0.65f, 0.1f, 0.65f), p.orange);
            return 2.35f;
        }

        private static void AddFruitTree(Transform parent, Vector3 position, float scale, Palette p)
        {
            var tree = new GameObject("FruitTree").transform;
            tree.SetParent(parent, false);
            tree.localPosition = position;
            tree.localScale = Vector3.one * scale;
            Part(tree, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 0.55f, 0f), new Vector3(0.28f, 0.55f, 0.28f), p.roof);
            Part(tree, PrimitiveType.Sphere, "Canopy", new Vector3(0f, 1.45f, 0f), new Vector3(1.55f, 1.15f, 1.5f), p.leaf);
            Part(tree, PrimitiveType.Sphere, "CanopyTop", new Vector3(0.2f, 1.9f, -0.1f), new Vector3(0.95f, 0.7f, 0.95f), p.leafLight);
            Part(tree, PrimitiveType.Sphere, "AppleA", new Vector3(-0.45f, 1.45f, 0.62f), new Vector3(0.24f, 0.24f, 0.24f), p.fruit);
            Part(tree, PrimitiveType.Sphere, "AppleB", new Vector3(0.42f, 1.3f, 0.6f), new Vector3(0.24f, 0.24f, 0.24f), p.fruit);
            Part(tree, PrimitiveType.Sphere, "AppleC", new Vector3(0.05f, 1.62f, -0.5f), new Vector3(0.22f, 0.22f, 0.22f), p.fruit);
        }

        private static float BuildCottage(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "House", new Vector3(0f, 0.95f, 0f), new Vector3(2.1f, 1.35f, 1.7f), p.cream);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.7f, 0.86f), new Vector3(0.55f, 0.9f, 0.1f), p.wood);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofFront", new Vector3(0f, 1.75f, 0.42f), new Vector3(2.35f, 0.16f, 1.25f), p.barnRed, new Vector3(-30f, 0f, 0f));
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofBack", new Vector3(0f, 1.75f, -0.42f), new Vector3(2.35f, 0.16f, 1.25f), p.barnRed, new Vector3(30f, 0f, 0f));
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Chimney", new Vector3(0.72f, 2.1f, -0.25f), new Vector3(0.3f, 0.45f, 0.3f), p.stone);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowL", new Vector3(-0.65f, 1.1f, 0.87f), new Vector3(0.36f, 0.36f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowR", new Vector3(0.65f, 1.1f, 0.87f), new Vector3(0.36f, 0.36f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "Planter", new Vector3(-1.2f, 0.3f, 0.95f), new Vector3(0.7f, 0.3f, 0.4f), p.wood);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "FlowerA", new Vector3(-1.32f, 0.5f, 0.95f), new Vector3(0.2f, 0.2f, 0.2f), p.pink);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "FlowerB", new Vector3(-1.08f, 0.5f, 0.95f), new Vector3(0.2f, 0.2f, 0.2f), p.yellow);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "GardenFence", new Vector3(0f, 0.4f, 1.15f), new Vector3(2.4f, 0.3f, 0.1f), p.white);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Lantern", new Vector3(1.1f, 1.15f, 0.8f), new Vector3(0.2f, 0.28f, 0.2f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldChimneyCap", new Vector3(0.72f, 2.58f, -0.25f), new Vector3(0.36f, 0.2f, 0.36f), p.gold);
            return 2.45f;
        }

        private static float BuildLighthouse(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 0.75f, 1.9f), p.stone);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "TowerLow", new Vector3(0f, 1.9f, 0f), new Vector3(1.45f, 0.8f, 1.45f), p.white);
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "StripeA", new Vector3(0f, 2.25f, 0f), new Vector3(1.5f, 0.16f, 1.5f), p.red);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "TowerHigh", new Vector3(0f, 3.15f, 0f), new Vector3(1.05f, 0.55f, 1.05f), p.white);
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "StripeB", new Vector3(0f, 3.25f, 0f), new Vector3(1.1f, 0.13f, 1.1f), p.red);
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "Gallery", new Vector3(0f, 3.75f, 0f), new Vector3(1.5f, 0.08f, 1.5f), p.dark);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "LampRoom", new Vector3(0f, 4.1f, 0f), new Vector3(0.85f, 0.35f, 0.85f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "LampDome", new Vector3(0f, 4.5f, 0f), new Vector3(1.0f, 0.5f, 1.0f), p.red);
            var beam = Part(view.blocks[3].transform, PrimitiveType.Cylinder, "LightBeam", new Vector3(0.9f, 4.1f, 0f), new Vector3(0.35f, 0.6f, 0.35f), p.gold, new Vector3(0f, 0f, 90f));
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Flag", new Vector3(0f, 4.92f, 0f), new Vector3(0.55f, 0.3f, 0.05f), p.gold);
            return 4.35f;
        }

        private static float BuildCandyShop(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "ShopBody", new Vector3(0f, 0.95f, 0f), new Vector3(2.2f, 1.3f, 1.7f), p.pink);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Door", new Vector3(0f, 0.7f, 0.86f), new Vector3(0.55f, 0.85f, 0.1f), p.cream);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RoofFlat", new Vector3(0f, 1.68f, 0f), new Vector3(2.45f, 0.2f, 1.95f), p.mint);
            for (var i = 0; i < 5; i++)
            {
                Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Awning_" + i, new Vector3(-0.9f + i * 0.45f, 1.42f, 0.92f), new Vector3(0.46f, 0.08f, 0.46f), (i % 2 == 0) ? p.white : p.red, new Vector3(0f, 0f, 90f));
            }

            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowA", new Vector3(-0.72f, 1.05f, 0.87f), new Vector3(0.36f, 0.36f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "WindowB", new Vector3(0.72f, 1.05f, 0.87f), new Vector3(0.36f, 0.36f, 0.07f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "LollipopSign", new Vector3(1.45f, 1.3f, 0.5f), new Vector3(0.06f, 1.3f, 0.06f), p.white);
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "LollipopCandy", new Vector3(1.45f, 2.4f, 0.5f), new Vector3(0.78f, 0.08f, 0.78f), p.pink, new Vector3(90f, 0f, 0f));
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GumdropA", new Vector3(-1.25f, 0.35f, 0.9f), new Vector3(0.5f, 0.44f, 0.5f), p.purple);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GumdropB", new Vector3(-0.7f, 0.32f, 1.05f), new Vector3(0.42f, 0.38f, 0.42f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "CandyCaneA", new Vector3(-1.5f, 0.9f, 0.4f), new Vector3(0.16f, 0.9f, 0.16f), p.white, new Vector3(0f, 0f, 14f));
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "CandyCaneB", new Vector3(1.45f, 2.95f, 0.5f), new Vector3(0.5f, 0.2f, 0.5f), p.gold);
            return 2.55f;
        }

        private static float BuildPier(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Deck", new Vector3(0f, 0.38f, 0.2f), new Vector3(2.5f, 0.14f, 3.2f), p.wood);
            for (var i = 0; i < 3; i++)
            {
                Part(view.blocks[0].transform, PrimitiveType.Cylinder, "PostA" + i, new Vector3(-1.1f, 0.25f, -1.1f + i * 1.3f), new Vector3(0.18f, 0.55f, 0.18f), p.roof);
                Part(view.blocks[0].transform, PrimitiveType.Cylinder, "PostB" + i, new Vector3(1.1f, 0.25f, -1.1f + i * 1.3f), new Vector3(0.18f, 0.55f, 0.18f), p.roof);
            }

            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "Railing", new Vector3(-1.15f, 0.75f, 0.2f), new Vector3(0.1f, 0.3f, 3.1f), p.cream);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "RailingR", new Vector3(1.15f, 0.75f, 0.2f), new Vector3(0.1f, 0.3f, 3.1f), p.cream);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "LampPost", new Vector3(-0.95f, 1.25f, 1.35f), new Vector3(0.07f, 0.85f, 0.07f), p.dark);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "Lamp", new Vector3(-0.95f, 2.15f, 1.35f), new Vector3(0.34f, 0.36f, 0.34f), p.yellow);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "Crate", new Vector3(0.65f, 0.62f, 0.9f), new Vector3(0.55f, 0.4f, 0.55f), p.cream);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Sign", new Vector3(0.75f, 1.05f, -0.2f), new Vector3(0.9f, 0.4f, 0.08f), p.sky, new Vector3(0f, 18f, 0f));
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Bench", new Vector3(0f, 0.56f, -0.35f), new Vector3(1.2f, 0.12f, 0.36f), p.barnRed);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "LampGold", new Vector3(-0.95f, 2.4f, 1.35f), new Vector3(0.2f, 0.08f, 0.2f), p.gold);
            return 2.1f;
        }

        private static float BuildCarousel(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Stage", new Vector3(0f, 0.32f, 0f), new Vector3(2.9f, 0.25f, 2.9f), p.pink);
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Center", new Vector3(0f, 1.25f, 0f), new Vector3(0.4f, 1.1f, 0.4f), p.gold);
            view.blocks[1] = MakeStep(root, 1, "Step");
            var canopy = new GameObject("CarouselCanopy").transform;
            canopy.SetParent(view.blocks[1].transform, false);
            canopy.localPosition = new Vector3(0f, 2.55f, 0f);
            Part(canopy, PrimitiveType.Cylinder, "Roof", Vector3.zero, new Vector3(2.75f, 0.16f, 2.75f), p.red);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Mathf.PI / 3f;
                Part(canopy, PrimitiveType.Cylinder, "RoofPanel_" + i, new Vector3(Mathf.Cos(angle) * 0.85f, -0.03f, Mathf.Sin(angle) * 0.85f), new Vector3(0.9f, 0.2f, 0.9f), p.white, new Vector3(0f, 0f, 0f));
            }

            Part(canopy, PrimitiveType.Sphere, "RoofTop", new Vector3(0f, 0.5f, 0f), new Vector3(0.6f, 0.5f, 0.6f), p.gold);
            view.spinner = canopy;
            view.spinAxis = Vector3.up;
            view.spinSpeed = 30f;
            view.blocks[2] = MakeStep(root, 2, "Step");
            for (var i = 0; i < 3; i++)
            {
                var angle = i * 2f * Mathf.PI / 3f;
                var x = Mathf.Cos(angle) * 1.35f;
                var z = Mathf.Sin(angle) * 1.35f;
                Part(view.blocks[2].transform, PrimitiveType.Cylinder, "Pole_" + i, new Vector3(x, 1.35f, z), new Vector3(0.07f, 0.95f, 0.07f), p.gold);
                Part(view.blocks[2].transform, PrimitiveType.Sphere, "HorseBody_" + i, new Vector3(x, 1.25f, z), new Vector3(0.68f, 0.46f, 0.34f), i % 2 == 0 ? p.white : p.sky, new Vector3(0f, -angle * Mathf.Rad2Deg, 0f));
                Part(view.blocks[2].transform, PrimitiveType.Sphere, "HorseHead_" + i, new Vector3(x, 1.52f, z), new Vector3(0.3f, 0.34f, 0.3f), i % 2 == 0 ? p.white : p.sky);
            }

            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "BaseTrim", new Vector3(0f, 0.62f, 0f), new Vector3(3.0f, 0.06f, 3.0f), p.gold);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Mathf.PI / 3f + 0.5f;
                Part(view.blocks[3].transform, PrimitiveType.Sphere, "Bulb_" + i, new Vector3(Mathf.Cos(angle) * 2.4f, 2.34f, Mathf.Sin(angle) * 2.4f), new Vector3(0.22f, 0.22f, 0.22f), i % 2 == 0 ? p.yellow : p.pink);
            }

            return 2.75f;
        }

        private static float BuildBalloonDock(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Deck", new Vector3(0f, 0.22f, 0f), new Vector3(2.2f, 0.16f, 2.2f), p.wood);
            for (var i = 0; i < 4; i++)
            {
                var x = (i % 2 == 0 ? -1f : 1f) * 1.35f;
                var z = (i < 2 ? -1f : 1f) * 1.35f;
                Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Bollard_" + i, new Vector3(x, 0.4f, z), new Vector3(0.2f, 0.4f, 0.2f), p.roof);
            }

            view.blocks[1] = MakeStep(root, 1, "Step");
            AddBalloon(view.blocks[1].transform, new Vector3(-0.55f, 2.15f, -0.35f), p.pink, p.white, 1.0f);
            AddBalloon(view.blocks[1].transform, new Vector3(0.65f, 2.35f, 0.25f), p.sky, p.yellow, 0.9f);
            view.blocks[2] = MakeStep(root, 2, "Step");
            AddBalloon(view.blocks[2].transform, new Vector3(0.05f, 2.75f, -0.5f), p.mint, p.white, 1.1f);
            AddBalloon(view.blocks[2].transform, new Vector3(-0.9f, 1.75f, 0.55f), p.yellow, p.orange, 0.72f);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Basket", new Vector3(0f, 0.55f, 0.75f), new Vector3(0.75f, 0.45f, 0.55f), p.wood);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "FlagPole", new Vector3(-1.5f, 1.15f, -1.2f), new Vector3(0.07f, 1.1f, 0.07f), p.dark);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Flag", new Vector3(-1.25f, 1.6f, -1.2f), new Vector3(0.48f, 0.3f, 0.05f), p.red);
            return 3.05f;
        }

        private static void AddBalloon(Transform parent, Vector3 position, Material main, Material stripe, float scale)
        {
            var balloon = new GameObject("Balloon").transform;
            balloon.SetParent(parent, false);
            balloon.localPosition = position;
            balloon.localScale = Vector3.one * scale;
            Part(balloon, PrimitiveType.Sphere, "Envelope", Vector3.zero, new Vector3(1.35f, 1.5f, 1.35f), main);
            Part(balloon, PrimitiveType.Cylinder, "Stripe", new Vector3(0f, 0.05f, 0f), new Vector3(1.38f, 0.08f, 1.38f), stripe);
            Part(balloon, PrimitiveType.Cylinder, "Neck", new Vector3(0f, -0.78f, 0f), new Vector3(0.32f, 0.12f, 0.32f), main);
            Part(balloon, PrimitiveType.Cube, "Ropes", new Vector3(0f, -1.25f, 0f), new Vector3(0.08f, 0.8f, 0.08f), stripe);
            Part(balloon, PrimitiveType.Cube, "Basket", new Vector3(0f, -1.75f, 0f), new Vector3(0.5f, 0.34f, 0.5f), stripe);
        }

        private static float BuildHarborBell(Transform root, Palette p, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "PillarL", new Vector3(-0.95f, 1f, 0f), new Vector3(0.55f, 1.8f, 0.75f), p.stone);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "PillarR", new Vector3(0.95f, 1f, 0f), new Vector3(0.55f, 1.8f, 0.75f), p.stone);
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "Beam", new Vector3(0f, 1.95f, 0f), new Vector3(2.6f, 0.35f, 0.8f), p.cream);
            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Bell", new Vector3(0f, 1.55f, 0f), new Vector3(0.7f, 0.28f, 0.7f), p.gold);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "Clapper", new Vector3(0f, 1.25f, 0f), new Vector3(0.2f, 0.24f, 0.2f), p.orange);
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 2.28f, 0f), new Vector3(2.85f, 0.16f, 1.05f), p.red);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "RoofPeak", new Vector3(0f, 2.55f, 0f), new Vector3(0.7f, 0.42f, 0.7f), p.red);
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "BellCap", new Vector3(0f, 1.82f, 0f), new Vector3(0.28f, 0.22f, 0.28f), p.gold);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cube, "BannerL", new Vector3(-1.28f, 1.25f, 0.4f), new Vector3(0.4f, 0.75f, 0.05f), p.sky);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "BannerR", new Vector3(1.28f, 1.25f, 0.4f), new Vector3(0.4f, 0.75f, 0.05f), p.mint);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldFinial", new Vector3(0f, 2.8f, 0f), new Vector3(0.36f, 0.36f, 0.36f), p.gold);
            return 2.6f;
        }

        private static float BuildThemedLandmark(Transform root, int worldIndex, int index, Palette p, LandmarkView view, int stepCount)
        {
            var variant = index % 4;
            switch (worldIndex)
            {
                case 2: return BuildCrystalLandmark(root, variant, p, view, stepCount);
                case 3: return BuildSkyGardenLandmark(root, variant, p, view, stepCount);
                case 4: return BuildToyFactoryLandmark(root, variant, p, view, stepCount);
                default: return BuildMoonFestivalLandmark(root, variant, p, view, stepCount);
            }
        }

        private static float BuildCrystalLandmark(Transform root, int variant, Palette p, LandmarkView view, int stepCount)
        {
            var rock = MakeMaterial(new Color(0.4f, 0.36f, 0.62f), 0f, 0.35f);
            var rockDark = MakeMaterial(new Color(0.26f, 0.24f, 0.42f), 0f, 0.35f);
            var cyan = CrystalMaterial(CrystalCyan);
            var violet = CrystalMaterial(CrystalViolet);
            var magenta = CrystalMaterial(CrystalPink);
            var crystals = new[] { cyan, violet, magenta };
            var main = crystals[variant % crystals.Length];
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "RockBase", new Vector3(0f, 0.28f, 0f), new Vector3(2.1f, 0.3f, 1.9f), rockDark);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "RockA", new Vector3(-0.75f, 0.55f, 0.1f), new Vector3(1.0f, 0.7f, 0.9f), rock, new Vector3(8f, 22f, 12f));
            Part(view.blocks[0].transform, PrimitiveType.Cube, "RockB", new Vector3(0.8f, 0.48f, -0.1f), new Vector3(0.8f, 0.6f, 0.8f), rock, new Vector3(-6f, -18f, -10f));
            view.blocks[1] = MakeStep(root, 1, "Step");
            var spireCount = variant == 1 ? 2 : 1;
            for (var i = 0; i < spireCount; i++)
            {
                var offset = spireCount == 1 ? 0f : (i == 0 ? -0.45f : 0.5f);
                Gem(view.blocks[1].transform, "CrystalMain_" + i, new Vector3(offset, 1.45f + i * 0.15f, 0.05f), new Vector3(0.86f, 2.1f - i * 0.3f, 0.86f), i == 0 ? main : crystals[(variant + 1) % crystals.Length], new Vector3(6f, 35f, i == 0 ? 8f : -12f));
                Gem(view.blocks[1].transform, "CrystalSmall_" + i, new Vector3(offset + 0.5f, 0.95f, 0.3f), new Vector3(0.46f, 1.1f, 0.46f), crystals[(variant + 2) % crystals.Length], new Vector3(0f, 20f, 24f));
            }

            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Sphere, "GlowCore", new Vector3(0f, 0.85f, 0.85f), new Vector3(0.6f, 0.5f, 0.4f), main);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "StairA", new Vector3(-0.6f, 0.5f, 0.95f), new Vector3(0.8f, 0.35f, 0.6f), rock);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "StairB", new Vector3(0.55f, 0.4f, 1.05f), new Vector3(0.7f, 0.25f, 0.5f), rockDark);
            Gem(view.blocks[2].transform, "SideCrystal", new Vector3(-1.15f, 1.1f, 0.4f), new Vector3(0.42f, 1.3f, 0.42f), crystals[(variant + 1) % crystals.Length], new Vector3(0f, 0f, 26f));
            view.blocks[3] = MakeStep(root, 3, "Step");
            var archCount = variant == 2 ? 2 : 1;
            for (var i = 0; i < archCount; i++)
            {
                Gem(view.blocks[3].transform, "PrismPillar_" + i, new Vector3(-0.9f + i * 1.8f, 1.6f, -0.35f), new Vector3(0.7f, 3.0f, 0.7f), main, new Vector3(0f, 18f, 0f));
                Part(view.blocks[3].transform, PrimitiveType.Cylinder, "PrismCollar_" + i, new Vector3(-0.9f + i * 1.8f, 0.75f, -0.35f), new Vector3(0.86f, 0.09f, 0.86f), p.gold);
            }

            Part(view.blocks[3].transform, PrimitiveType.Sphere, "FloatingGem", new Vector3(0.95f, 2.15f, 0.4f), new Vector3(0.42f, 0.42f, 0.42f), p.gold);
            view.spinner = null;
            return 3.25f;
        }

        private static float BuildSkyGardenLandmark(Transform root, int variant, Palette p, LandmarkView view, int stepCount)
        {
            var marble = MakeMaterial(new Color(0.98f, 0.96f, 0.9f), 0f, 0.4f);
            var gold = p.gold;
            var water = MakeMaterial(new Color(0.4f, 0.8f, 1f), 0.1f, 0.7f, true);
            var blossom = MakeMaterial(new Color(1f, 0.62f, 0.8f), 0f, 0.4f);
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "PlanterBase", new Vector3(0f, 0.32f, 0f), new Vector3(2.4f, 0.32f, 2.2f), marble);
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Soil", new Vector3(0f, 0.62f, 0f), new Vector3(2.05f, 0.06f, 1.85f), p.roof);
            view.blocks[1] = MakeStep(root, 1, "Step");
            var pillarOffset = variant % 2 == 0 ? 0.95f : 0.75f;
            for (var side = -1; side <= 1; side += 2)
            {
                Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Column" + side, new Vector3(side * pillarOffset, 1.35f, -0.35f), new Vector3(0.36f, 1.05f, 0.36f), marble);
                Part(view.blocks[1].transform, PrimitiveType.Sphere, "ColumnCap" + side, new Vector3(side * pillarOffset, 2.42f, -0.35f), new Vector3(0.5f, 0.24f, 0.5f), gold);
            }

            Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Bowl", new Vector3(0f, 0.85f, 0.55f), new Vector3(1.05f, 0.16f, 1.05f), marble);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "Bush", new Vector3(0f, 1.08f, 0.55f), new Vector3(0.85f, 0.55f, 0.8f), p.leafLight);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "BloomA", new Vector3(-0.25f, 1.35f, 0.62f), new Vector3(0.28f, 0.24f, 0.28f), blossom);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "BloomB", new Vector3(0.3f, 1.28f, 0.5f), new Vector3(0.24f, 0.2f, 0.24f), p.yellow);
            view.blocks[2] = MakeStep(root, 2, "Step");
            if (variant == 2 || variant == 0)
            {
                Part(view.blocks[2].transform, PrimitiveType.Cube, "Waterfall", new Vector3(0f, 1.5f, -0.55f), new Vector3(0.7f, 2.1f, 0.22f), water);
                Part(view.blocks[2].transform, PrimitiveType.Sphere, "Mist", new Vector3(0f, 0.85f, -0.4f), new Vector3(0.9f, 0.3f, 0.7f), p.white);
            }
            else
            {
                Part(view.blocks[2].transform, PrimitiveType.Cylinder, "VinePillarA", new Vector3(-0.6f, 1.4f, 0.1f), new Vector3(0.26f, 1.3f, 0.26f), p.leaf);
                Part(view.blocks[2].transform, PrimitiveType.Cylinder, "VinePillarB", new Vector3(0.62f, 1.32f, 0.05f), new Vector3(0.24f, 1.2f, 0.24f), p.leafLight);
                Part(view.blocks[2].transform, PrimitiveType.Sphere, "VineBloom", new Vector3(0.62f, 2.5f, 0.05f), new Vector3(0.4f, 0.34f, 0.4f), blossom);
            }

            Part(view.blocks[2].transform, PrimitiveType.Sphere, "CloudPuff", new Vector3(1.25f, 2.05f, 0.35f), new Vector3(0.95f, 0.45f, 0.75f), p.white);
            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "Canopy", new Vector3(0f, 2.85f, 0f), new Vector3(2.65f, 0.14f, 2.4f), variant % 2 == 0 ? gold : marble);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "CanopyTop", new Vector3(0f, 3.15f, 0f), new Vector3(0.9f, 0.52f, 0.9f), gold);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "SunFlower", new Vector3(0f, 3.55f, 0f), new Vector3(0.42f, 0.42f, 0.12f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "PetalRing", new Vector3(0f, 3.55f, 0.03f), new Vector3(0.62f, 0.62f, 0.08f), blossom);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Banner", new Vector3(-1.35f, 2.15f, 0.3f), new Vector3(0.4f, 0.55f, 0.05f), p.pink);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "BannerPole", new Vector3(-1.14f, 1.25f, 0.3f), new Vector3(0.06f, 1.25f, 0.06f), gold);
            return 3.45f;
        }

        private static float BuildToyFactoryLandmark(Transform root, int variant, Palette p, LandmarkView view, int stepCount)
        {
            var steel = MakeMaterial(new Color(0.58f, 0.62f, 0.7f), 0.2f, 0.45f);
            var steelDark = MakeMaterial(new Color(0.32f, 0.35f, 0.42f), 0.2f, 0.4f);
            var primary = new[] { p.red, p.yellow, p.sky, p.mint }[variant % 4];
            var accent = new[] { p.yellow, p.sky, p.red, p.orange }[(variant + 1) % 4];
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Platform", new Vector3(0f, 0.25f, 0f), new Vector3(2.4f, 0.26f, 1.9f), steelDark);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Conveyor", new Vector3(0f, 0.48f, 0.15f), new Vector3(2.6f, 0.14f, 0.8f), steel);
            for (var i = 0; i < 4; i++) Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Roller" + i, new Vector3(-0.95f + i * 0.63f, 0.48f, 0.64f), new Vector3(0.2f, 0.1f, 0.2f), accent, new Vector3(90f, 0f, 0f));
            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "MachineBody", new Vector3(-0.35f, 1.15f, -0.25f), new Vector3(1.55f, 1.15f, 1.2f), primary);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "MachinePanel", new Vector3(-0.35f, 1.2f, 0.38f), new Vector3(0.95f, 0.55f, 0.08f), p.white);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "LightA", new Vector3(-0.62f, 1.35f, 0.45f), new Vector3(0.16f, 0.16f, 0.08f), p.red);
            Part(view.blocks[1].transform, PrimitiveType.Sphere, "LightB", new Vector3(-0.3f, 1.35f, 0.45f), new Vector3(0.16f, 0.16f, 0.08f), MakeMaterial(new Color(0.35f, 0.86f, 0.45f), 0f, 0.4f));
            var gear = new GameObject("Gear").transform;
            gear.SetParent(view.blocks[1].transform, false);
            gear.localPosition = new Vector3(1.15f, 1.45f, -0.1f);
            Part(gear, PrimitiveType.Cylinder, "GearDisc", Vector3.zero, new Vector3(1.1f, 0.14f, 1.1f), accent, new Vector3(0f, 0f, 90f));
            Part(gear, PrimitiveType.Sphere, "GearHub", new Vector3(0f, 0f, 0f), new Vector3(0.36f, 0.5f, 0.36f), steelDark);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Mathf.PI / 3f;
                Part(gear, PrimitiveType.Cube, "Tooth_" + i, new Vector3(0f, Mathf.Cos(angle) * 0.64f, Mathf.Sin(angle) * 0.64f), new Vector3(0.28f, 0.28f, 0.28f), accent, new Vector3(i * 30f, 0f, 0f));
            }

            view.spinner = gear;
            view.spinAxis = Vector3.right;
            view.spinSpeed = 46f;
            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "PipeA", new Vector3(-0.4f, 2.05f, -0.55f), new Vector3(0.24f, 0.75f, 0.24f), steel, new Vector3(0f, 0f, 90f));
            Part(view.blocks[2].transform, PrimitiveType.Cylinder, "PipeB", new Vector3(0.75f, 0.72f, -0.65f), new Vector3(0.22f, 0.5f, 0.22f), accent);
            for (var i = 0; i < 3; i++)
            {
                Part(view.blocks[2].transform, PrimitiveType.Cube, "ToyBlock_" + i, new Vector3(0.85f + (i == 2 ? 0f : 0f), 0.78f + i * 0.42f, 0.55f), new Vector3(0.44f, 0.4f, 0.44f), i % 2 == 0 ? primary : p.sky, new Vector3(0f, i * 14f, 0f));
            }

            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "Smokestack", new Vector3(-0.95f, 2.2f, -0.55f), new Vector3(0.36f, 0.7f, 0.36f), steelDark);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "StackCap", new Vector3(-0.95f, 2.9f, -0.55f), new Vector3(0.46f, 0.1f, 0.46f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "GoldBolt", new Vector3(0.75f, 2.55f, -0.35f), new Vector3(0.42f, 0.42f, 0.42f), p.gold);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Banner", new Vector3(1.35f, 2.2f, 0.1f), new Vector3(0.4f, 0.55f, 0.05f), p.yellow);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "BannerPole", new Vector3(1.14f, 1.28f, 0.1f), new Vector3(0.06f, 1.28f, 0.06f), steel);
            return 3.05f;
        }

        private static float BuildMoonFestivalLandmark(Transform root, int variant, Palette p, LandmarkView view, int stepCount)
        {
            var night = MakeMaterial(new Color(0.16f, 0.16f, 0.36f), 0f, 0.35f);
            var red = MakeMaterial(new Color(0.86f, 0.2f, 0.22f), 0f, 0.4f);
            var goldGlow = p.gold;
            var lantern = MakeMaterial(new Color(1f, 0.72f, 0.24f), 0.2f, 0.6f, true);
            var marble = MakeMaterial(new Color(0.96f, 0.92f, 0.86f), 0f, 0.4f);
            view.blocks = new GameObject[stepCount];
            view.blocks[0] = MakeStep(root, 0, "Step");
            Part(view.blocks[0].transform, PrimitiveType.Cylinder, "Plaza", new Vector3(0f, 0.22f, 0f), new Vector3(2.4f, 0.22f, 2.2f), night);
            Part(view.blocks[0].transform, PrimitiveType.Cube, "Platform", new Vector3(0f, 0.55f, 0f), new Vector3(2.0f, 0.24f, 1.8f), marble);
            if (variant == 2)
            {
                Part(view.blocks[0].transform, PrimitiveType.Cube, "ToriiL", new Vector3(-0.85f, 1.4f, 0.1f), new Vector3(0.24f, 1.7f, 0.24f), red);
                Part(view.blocks[0].transform, PrimitiveType.Cube, "ToriiR", new Vector3(0.85f, 1.4f, 0.1f), new Vector3(0.24f, 1.7f, 0.24f), red);
            }

            view.blocks[1] = MakeStep(root, 1, "Step");
            Part(view.blocks[1].transform, PrimitiveType.Cube, "HallBody", new Vector3(0f, 1.15f, -0.1f), new Vector3(1.7f, 0.95f, 1.4f), red);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "EaveA", new Vector3(0f, 1.72f, -0.1f), new Vector3(2.35f, 0.18f, 1.95f), night);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "EaveTrim", new Vector3(0f, 1.85f, -0.1f), new Vector3(1.85f, 0.14f, 1.55f), goldGlow);
            Part(view.blocks[1].transform, PrimitiveType.Cube, "Door", new Vector3(0f, 1.02f, 0.6f), new Vector3(0.46f, 0.68f, 0.08f), night);
            for (var side = -1; side <= 1; side += 2)
            {
                Part(view.blocks[1].transform, PrimitiveType.Cube, "Window" + side, new Vector3(side * 0.54f, 1.16f, 0.6f), new Vector3(0.36f, 0.42f, 0.08f), lantern);
                Part(view.blocks[1].transform, PrimitiveType.Cylinder, "Pillar" + side, new Vector3(side * 0.92f, 1.15f, 0.7f), new Vector3(0.13f, 0.5f, 0.13f), goldGlow);
            }

            view.blocks[2] = MakeStep(root, 2, "Step");
            Part(view.blocks[2].transform, PrimitiveType.Cube, "TierBody", new Vector3(0f, 2.15f, -0.1f), new Vector3(1.15f, 0.55f, 1.0f), marble);
            Part(view.blocks[2].transform, PrimitiveType.Cube, "EaveTop", new Vector3(0f, 2.55f, -0.1f), new Vector3(1.8f, 0.16f, 1.5f), red);
            for (var i = 0; i < 2; i++)
            {
                var side = i == 0 ? -1.25f : 1.25f;
                Part(view.blocks[2].transform, PrimitiveType.Cylinder, "LanternPost" + i, new Vector3(side, 1.25f, 0.55f), new Vector3(0.07f, 0.8f, 0.07f), night);
                Part(view.blocks[2].transform, PrimitiveType.Sphere, "Lantern" + i, new Vector3(side, 2.15f, 0.55f), new Vector3(0.46f, 0.54f, 0.46f), lantern);
            }

            view.blocks[3] = MakeStep(root, 3, "Step");
            Part(view.blocks[3].transform, PrimitiveType.Sphere, "MoonDisc", new Vector3(0f, 3.15f, -0.45f), new Vector3(0.7f, 0.7f, 0.16f), goldGlow);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "Finial", new Vector3(0f, 2.85f, -0.1f), new Vector3(0.3f, 0.34f, 0.3f), goldGlow, new Vector3(0f, 45f, 0f));
            Part(view.blocks[3].transform, PrimitiveType.Cube, "BannerA", new Vector3(-1.5f, 1.75f, 0.2f), new Vector3(0.4f, 0.75f, 0.05f), p.sky);
            Part(view.blocks[3].transform, PrimitiveType.Cube, "BannerB", new Vector3(1.5f, 1.75f, 0.2f), new Vector3(0.4f, 0.75f, 0.05f), p.pink);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "BannerPole", new Vector3(1.72f, 1.12f, 0.2f), new Vector3(0.06f, 1.12f, 0.06f), night);
            Part(view.blocks[3].transform, PrimitiveType.Cylinder, "BannerPole", new Vector3(-1.72f, 1.12f, 0.2f), new Vector3(0.06f, 1.12f, 0.06f), night);
            view.spinner = null;
            return 3.35f;
        }

        public static string OutfitForWorld(int worldIndex)
        {
            switch (worldIndex)
            {
                case 1: return "pirate";
                case 2: return "miner";
                case 3: return "floralkit";
                case 4: return "builder";
                case 5: return "astro";
                default: return "explorer";
            }
        }

        public static void SetRoccoOutfit(GreyboxWorld world, string outfit)
        {
            if (world == null) return;
            if (string.IsNullOrEmpty(outfit) || !world.roccoOutfits.ContainsKey(outfit)) outfit = "explorer";
            world.roccoOutfit = outfit;
            foreach (var pair in world.roccoOutfits)
            {
                if (pair.Value != null) pair.Value.SetActive(pair.Key == outfit);
            }
        }

        public static void SetGoldenDominoes(GreyboxWorld world, bool golden)
        {
            if (world == null || world.goldenStones == golden) return;
            world.goldenStones = golden;
            for (var i = 0; i < world.dominoes.Count; i++) world.ShowStone(i, -1);
        }

        public static void ApplyLandmarkState(LandmarkView view, int step, bool damaged)
        {
            if (view == null) return;
            if (view.shownStep == step && view.shownDamaged == damaged) return;
            view.shownStep = step;
            view.shownDamaged = damaged;
            var clamped = Mathf.Clamp(step, 0, view.blocks.Length);
            var showRuin = clamped <= 0;
            if (view.root != null)
            {
                var ruin = view.root.transform.Find("Ruin");
                if (ruin != null) ruin.gameObject.SetActive(showRuin);
            }

            for (var i = 0; i < view.blocks.Length; i++)
            {
                if (view.blocks[i] != null) view.blocks[i].SetActive(!showRuin && (view.exclusiveStages ? i == clamped - 1 : i < clamped));
            }

            if (view.emblem != null) view.emblem.SetActive(clamped >= view.blocks.Length && !damaged);
            if (view.damageGroup != null) view.damageGroup.SetActive(damaged && !showRuin);
        }

        private static RivalPlotView BuildRival(Transform parent, int index, Vector3 position, Palette p)
        {
            var view = new RivalPlotView { index = index };
            var root = new GameObject("SparringRival_" + (index + 1)).transform;
            root.SetParent(parent, false);
            root.position = position;
            view.root = root.gameObject;
            view.normalBase = MakeMaterial(new Color(1f, 0.8f, 0.5f), 0f, 0.3f);
            view.highlightBase = MakeMaterial(new Color(1f, 0.72f, 0.15f), 0.1f, 0.45f, true);
            Part(root, PrimitiveType.Quad, "ContactShadow", new Vector3(0f, 0.02f, 0f), new Vector3(3.45f, 3.1f, 1f), BlobShadowMaterial(), new Vector3(90f, 0f, 0f));
            var platform = Part(root, PrimitiveType.Cylinder, "Platform", new Vector3(0f, 0.12f, 0f), new Vector3(2.6f, 0.12f, 2.3f), view.normalBase);
            view.baseRenderer = platform.GetComponent<Renderer>();
            Part(root, PrimitiveType.Cube, "TentBody", new Vector3(-0.45f, 0.72f, -0.15f), new Vector3(1.15f, 1.05f, 1.05f), p.cream, new Vector3(0f, 14f, 0f));
            Part(root, PrimitiveType.Cube, "TentRoofA", new Vector3(-0.62f, 1.38f, -0.15f), new Vector3(0.85f, 0.14f, 1.2f), p.red, new Vector3(0f, 14f, 34f));
            Part(root, PrimitiveType.Cube, "TentRoofB", new Vector3(-0.26f, 1.38f, -0.15f), new Vector3(0.85f, 0.14f, 1.2f), p.red, new Vector3(0f, 14f, -34f));
            Part(root, PrimitiveType.Cylinder, "BannerPole", new Vector3(0.75f, 1.15f, -0.35f), new Vector3(0.07f, 1.1f, 0.07f), p.wood);
            Part(root, PrimitiveType.Cube, "Banner", new Vector3(1.0f, 1.85f, -0.35f), new Vector3(0.46f, 0.52f, 0.05f), p.sky);
            Part(root, PrimitiveType.Cube, "Crate", new Vector3(0.62f, 0.38f, 0.5f), new Vector3(0.5f, 0.42f, 0.5f), p.wood, new Vector3(0f, 22f, 0f));
            var stack = Part(root, PrimitiveType.Cylinder, "VaultStack", new Vector3(0f, 0.34f, 0.62f), new Vector3(0.32f, 0.1f, 0.32f), view.highlightBase).transform;
            Part(stack, PrimitiveType.Cylinder, "VaultCoinTop", new Vector3(0f, 1f, 0f), new Vector3(0.8f, 0.35f, 0.8f), p.gold);
            view.vaultStack = stack;
            var disc = Part(root, PrimitiveType.Cylinder, "ShieldDisc", new Vector3(0f, 1.4f, 0f), new Vector3(1.65f, 0.02f, 1.65f), MakeMaterial(new Color(0.32f, 0.68f, 0.96f), 0.2f, 0.75f, true));
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            view.shieldDisc = disc;
            view.shieldDisc.SetActive(false);
            MergeParts(root, new[] { platform.transform, stack });
            return view;
        }

        private static Material matteModelSource;
        private static Material matteModelMaterial;

        // The pack shares one atlas material. As imported it is glossy, and flat roofs flashed white in the sun.
        private static Material MatteModelMaterial(Material source)
        {
            if (source == null || source == matteModelMaterial) return source;
            if (matteModelMaterial == null || matteModelSource != source)
            {
                matteModelSource = source;
                matteModelMaterial = new Material(source);
                matteModelMaterial.SetFloat("_Smoothness", 0.12f);
                matteModelMaterial.SetFloat("_Metallic", 0f);
            }

            return matteModelMaterial;
        }

        // CC0 KayKit model (Resources/KayKit), scaled to a target height and standing on localPosition.
        // Returns null when the realistic look is off or the model is missing, so callers keep their primitives.
        private static GameObject Model(Transform parent, string model, Vector3 localPosition, float height, float yaw = 0f)
        {
            if (!GreyboxGame.RealisticLook) return null;
            var prefab = Resources.Load<GameObject>("KayKit/" + model);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = model;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return go;
            foreach (var renderer in renderers) renderer.sharedMaterial = MatteModelMaterial(renderer.sharedMaterial);
            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            var parentScale = Mathf.Max(0.0001f, parent.lossyScale.y);
            var factor = height * parentScale / Mathf.Max(0.0001f, bounds.size.y);
            go.transform.localScale = Vector3.one * factor;
            var bottom = (bounds.min.y - go.transform.position.y) * factor / parentScale;
            go.transform.localPosition = localPosition - new Vector3(0f, bottom, 0f);
            return go;
        }

        // Valley landmarks as models: construction stages A-C, then the finished building. One stage shows at a time.
        private static float BuildModelLandmark(Transform root, string id, LandmarkView view, int stepCount)
        {
            string main; string side; float height;
            switch (id)
            {
                case "farm": main = "building_home_A_red"; side = "wheelbarrow"; height = 2.5f; break;
                case "windmill": main = "building_windmill_red"; side = "sack"; height = 3.6f; break;
                case "mill": main = "building_watermill_red"; side = "resource_lumber"; height = 2.7f; break;
                case "town-gate": main = "building_tower_A_red"; side = "flag_red"; height = 3.8f; break;
                case "orchard": main = "trees_A_large"; side = "building_well_red"; height = 2.6f; break;
                default: main = "building_home_B_red"; side = "barrel"; height = 2.6f; break;
            }

            // All-or-nothing: a missing stage or ruin model would leave an empty plot, so fall back to primitives.
            if (!GreyboxGame.RealisticLook) return -1f;
            foreach (var needed in new[] { main, "building_destroyed", "building_scaffolding", "building_stage_A", "building_stage_B", "building_stage_C" })
            {
                if (Resources.Load<GameObject>("KayKit/" + needed) == null) return -1f;
            }
            var ruin = root.Find("Ruin");
            if (ruin != null)
            {
                foreach (Transform child in ruin) child.gameObject.SetActive(false);
                Model(ruin, "building_destroyed", new Vector3(0f, 0.18f, 0f), 1.3f, 20f);
            }

            var stages = new[] { "building_stage_A", "building_stage_B", "building_stage_C" };
            view.blocks = new GameObject[stepCount];
            view.exclusiveStages = true;
            for (var i = 0; i < stepCount; i++)
            {
                view.blocks[i] = MakeStep(root, i, "Step");
                var parent = view.blocks[i].transform;
                if (i == stepCount - 1)
                {
                    Model(parent, main, new Vector3(0f, 0.18f, 0f), height, 180f);
                    Model(parent, side, new Vector3(1.05f, 0.18f, 0.75f), side.StartsWith("building") ? 1.2f : 0.6f, 35f);
                }
                else
                {
                    Model(parent, stages[Mathf.Min(i, stages.Length - 1)], new Vector3(0f, 0.18f, 0f), 1.1f + 0.45f * i, 180f);
                    Model(parent, "building_scaffolding", new Vector3(0.95f, 0.18f, -0.3f), 1.5f + 0.3f * i, -30f);
                }
            }

            return height;
        }

        private static readonly Color GrassTint = new Color(1.3f, 1.85f, 0.95f);
        private static Mesh discMesh;
        private static Material plotGrassMaterial;

        // Flat top for a built-in cylinder. The cylinder's own cap UVs are radial and smear a photo texture,
        // so textured ground gets this disc with planar UVs laid just above the cap.
        private static void AddTexturedTop(GameObject cylinder, Material material)
        {
            if (material == null || material.mainTexture == null) return;
            if (discMesh == null)
            {
                const int segments = 40;
                var vertices = new Vector3[segments + 1];
                var uv = new Vector2[segments + 1];
                var normals = new Vector3[segments + 1];
                var triangles = new int[segments * 6]; // both windings: visible whichever way the pipeline culls
                normals[0] = Vector3.up;
                uv[0] = new Vector2(0.5f, 0.5f);
                for (var i = 0; i < segments; i++)
                {
                    var a = Mathf.PI * 2f * i / segments;
                    vertices[i + 1] = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                    uv[i + 1] = new Vector2(vertices[i + 1].x + 0.5f, vertices[i + 1].z + 0.5f);
                    normals[i + 1] = Vector3.up;
                    triangles[i * 3] = 0;
                    triangles[i * 3 + 1] = 1 + (i + 1) % segments;
                    triangles[i * 3 + 2] = 1 + i;
                    triangles[segments * 3 + i * 3] = 0;
                    triangles[segments * 3 + i * 3 + 1] = 1 + i;
                    triangles[segments * 3 + i * 3 + 2] = 1 + (i + 1) % segments;
                }

                discMesh = new Mesh { name = "GroundDisc", vertices = vertices, uv = uv, normals = normals, triangles = triangles };
                discMesh.RecalculateTangents();
                discMesh.RecalculateBounds();
            }

            var top = new GameObject(cylinder.name + "Top", typeof(MeshFilter), typeof(MeshRenderer));
            top.transform.SetParent(cylinder.transform, false);
            top.transform.localPosition = new Vector3(0f, 1f + 0.012f / Mathf.Max(0.01f, cylinder.transform.localScale.y), 0f); // 12 mm above the cap, clear of z-fighting
            top.GetComponent<MeshFilter>().sharedMesh = discMesh;
            var renderer = top.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 localPosition, Vector3 localScale, Material material, Vector3? euler = null)
        {
            var go = AddPrimitive(parent, type, name, localPosition, localScale, material);
            if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
            return go;
        }

        private static readonly Dictionary<PrimitiveType, Mesh> PrimitiveMeshes = new Dictionary<PrimitiveType, Mesh>();

        private static Mesh GetPrimitiveMesh(PrimitiveType type)
        {
            Mesh mesh;
            if (PrimitiveMeshes.TryGetValue(type, out mesh) && mesh != null) return mesh;
            string resourceName;
            switch (type)
            {
                // "New-": the shapes the editor's 3D Object menu makes. The plain names are Unity's old ones, twice the size and blocky.
                case PrimitiveType.Sphere: resourceName = "New-Sphere.fbx"; break;
                case PrimitiveType.Capsule: resourceName = "New-Capsule.fbx"; break;
                case PrimitiveType.Cylinder: resourceName = "New-Cylinder.fbx"; break;
                case PrimitiveType.Plane: resourceName = "New-Plane.fbx"; break;
                case PrimitiveType.Quad: resourceName = "Quad.fbx"; break;
                default: resourceName = "Cube.fbx"; break;
            }

            mesh = Resources.GetBuiltinResource<Mesh>(resourceName);
            PrimitiveMeshes[type] = mesh;
            return mesh;
        }

        public static GameObject AddPrimitive(Transform parent, PrimitiveType type, string name, Vector3 localPosition, Vector3 localScale, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            var transform = go.transform;
            transform.SetParent(parent, false);
            transform.localPosition = localPosition;
            transform.localScale = localScale;
            var filter = go.GetComponent<MeshFilter>();
            filter.sharedMesh = type == PrimitiveType.Cube ? ShapeMeshes.Box(localScale) : type == PrimitiveType.Cylinder ? ShapeMeshes.Cylinder(localScale) : GetPrimitiveMesh(type);
            var renderer = go.GetComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            return go;
        }

        private static void SetColor(Material material, Color color)
        {
            if (material == null) return;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        }

        private static void SetWaterColors(Material material, Color deep, Color foam)
        {
            if (material == null) return;
            if (material.HasProperty("_DeepColor")) material.SetColor("_DeepColor", deep);
            if (material.HasProperty("_FoamColor")) material.SetColor("_FoamColor", foam);
            if (material.HasProperty("_ShallowColor")) material.SetColor("_ShallowColor", Color.Lerp(deep, foam, 0.3f));
            if (material.HasProperty("_SkyColor")) material.SetColor("_SkyColor", Color.Lerp(deep, foam, 0.55f));
        }

        // Photo-scanned PBR material (Resources/RealMaterials, CC0 Poly Haven), tiled and tinted per use.
        // Returns null when the realistic look is off or the asset is missing, so callers keep their toon material.
        public static Material RealMaterial(string name, float tileX, float tileY, Color tint)
        {
            if (!GreyboxGame.RealisticLook) return null;
            var source = Resources.Load<Material>("RealMaterials/" + name);
            if (source == null) return null;
            var material = new Material(source);
            // Ground is seen at a grazing angle from eye height: without anisotropic filtering it blurs to a flat colour.
            if (material.mainTexture != null) material.mainTexture.anisoLevel = 12;
            material.mainTextureScale = new Vector2(tileX, tileY);
            if (material.HasProperty("_BumpMap")) material.SetTextureScale("_BumpMap", new Vector2(tileX, tileY));
            if (name == "Grass" || name == "Sand")
            {
                // Seen at a grazing angle from eye height, the scanned normal map reads as streaks: keep the colour only.
                material.SetTexture("_BumpMap", null);
                material.DisableKeyword("_NORMALMAP");
                material.SetFloat("_Smoothness", 0f);
            }

            SetColor(material, tint);
            return material;
        }

        public static Material MakeMaterial(Color color, float metallic = 0f, float smoothness = 0.3f, bool emissive = false)
        {
            var shader = Shader.Find("DominoRush/ToonDiorama");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_ShadowTint"))
            {
                material.SetColor("_ShadowTint", new Color(0.72f, 0.58f, 0.9f, 1f));
                material.SetFloat("_ShadowStrength", 0.42f);
            }

            if (material.HasProperty("_AmbientStrength")) material.SetFloat("_AmbientStrength", 0.45f);
            if (material.HasProperty("_SpecStrength"))
            {
                var gloss = metallic > 0.05f ? Mathf.Clamp(0.48f + (metallic * 1.05f), 0f, 1.8f) : 0.14f + (Mathf.Clamp01(smoothness) * 0.55f);
                material.SetFloat("_SpecStrength", gloss);
                material.SetFloat("_SpecPower", Mathf.Lerp(54f, 11f, Mathf.Clamp01(smoothness)));
                material.SetColor("_SpecColor", Color.Lerp(color, Color.white, 0.55f));
            }

            if (material.HasProperty("_RimStrength"))
            {
                material.SetFloat("_RimStrength", emissive ? 1.0f : 0.7f);
                material.SetColor("_RimColor", emissive ? color : new Color(1f, 0.94f, 0.72f));
            }

            if (emissive && material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 1.4f);
                if (material.HasProperty("_EmissionStrength")) material.SetFloat("_EmissionStrength", 0.5f); // higher values bloom into white blobs that hide the stones
            }

            return material;
        }

        private static Material blobShadowMaterial;

        private static Material BlobShadowMaterial()
        {
            if (blobShadowMaterial != null) return blobShadowMaterial;
            var shader = Shader.Find("DominoRush/BlobShadow");
            if (shader == null) return null;
            blobShadowMaterial = new Material(shader);
            blobShadowMaterial.name = "BlobShadow";
            if (blobShadowMaterial.HasProperty("_Color")) blobShadowMaterial.SetColor("_Color", new Color(0.12f, 0.07f, 0.24f, 0.5f));
            return blobShadowMaterial;
        }

        public static Material MakeWaterMaterial()
        {
            var shader = Shader.Find("DominoRush/Water");
            if (shader == null) return MakeMaterial(new Color(0.3f, 0.62f, 0.82f), 0f, 0.6f);
            var material = new Material(shader);
            if (material.HasProperty("_DeepColor")) material.SetColor("_DeepColor", new Color(0.02f, 0.48f, 0.8f));
            if (material.HasProperty("_FoamColor")) material.SetColor("_FoamColor", new Color(0.94f, 0.99f, 1f));
            return material;
        }

        public static Material MakeBeamMaterial()
        {
            var shader = Shader.Find("DominoRush/AdditiveBeam");
            if (shader == null) return MakeMaterial(new Color(1f, 0.85f, 0.4f), 0f, 0.5f, true);
            var material = new Material(shader);
            material.SetColor("_Color", new Color(1f, 0.88f, 0.45f, 1f));
            return material;
        }
    }
}
