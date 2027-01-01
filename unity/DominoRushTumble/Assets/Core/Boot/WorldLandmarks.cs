using UnityEngine;

namespace DominoRush.Core.Boot
{
    // The landmarks of worlds three to six. Each has its own silhouette, and it grows with each of its four steps.
    // Fronts look to +z, like every landmark here; BuildLandmark turns them to the player.
    public static partial class GreyboxWorldBuilder
    {
        private static Transform[] Steps(Transform root, LandmarkView view, int stepCount)
        {
            view.blocks = new GameObject[stepCount];
            var steps = new Transform[4];
            for (var i = 0; i < stepCount; i++) view.blocks[i] = MakeStep(root, i, "Step");
            for (var i = 0; i < 4; i++) steps[i] = view.blocks[Mathf.Min(i, stepCount - 1)].transform;
            return steps;
        }

        private static Vector3 V(float x, float y, float z)
        {
            return new Vector3(x, y, z);
        }

        private static GameObject Box(Transform t, Vector3 at, Vector3 size, Material m, Vector3? euler = null)
        {
            return Part(t, PrimitiveType.Cube, "Box", at, size, m, euler);
        }

        // Full height, unlike Unity's cylinder.
        private static GameObject Tube(Transform t, Vector3 at, float width, float height, Material m, Vector3? euler = null)
        {
            return Part(t, PrimitiveType.Cylinder, "Tube", at, new Vector3(width, height * 0.5f, width), m, euler);
        }

        private static GameObject Ball(Transform t, Vector3 at, Vector3 size, Material m, Vector3? euler = null)
        {
            return Part(t, PrimitiveType.Sphere, "Ball", at, size, m, euler);
        }

        // A cone, a pyramid, a tapered roof or a hexagonal prism: `top` is the upper width as a share of the lower.
        private static GameObject Taper(Transform t, int sides, float top, Vector3 at, Vector3 size, Material m, Vector3? euler = null)
        {
            var go = Part(t, PrimitiveType.Cube, "Taper", at, size, m, euler);
            go.GetComponent<MeshFilter>().sharedMesh = ShapeMeshes.Taper(sides, top);
            return go;
        }

        private static GameObject Bow(Transform t, Vector3 at, float radius, float height, float thickness, float depth, Material m, Vector3? euler = null)
        {
            var go = Part(t, PrimitiveType.Cube, "Bow", at, Vector3.one, m, euler);
            go.GetComponent<MeshFilter>().sharedMesh = ShapeMeshes.Arch(radius, height, thickness, depth);
            return go;
        }

        private static void Ring(Transform t, Vector3 at, float radius, float thickness, float depth, Material m)
        {
            Bow(t, at, radius, 1f, thickness, depth, m);
            Bow(t, at, radius, 1f, thickness, depth, m, V(0f, 0f, 180f));
        }

        private static Transform Spinner(Transform step, LandmarkView view, Vector3 at, Vector3 axis, float speed)
        {
            var spinner = new GameObject("Spinner").transform;
            spinner.SetParent(step, false);
            spinner.localPosition = at;
            view.spinner = spinner;
            view.spinAxis = axis;
            view.spinSpeed = speed;
            return spinner;
        }

        private static void Gear(Transform t, Vector3 at, float radius, int teeth, Material m, Material hub)
        {
            Tube(t, at, radius * 1.7f, 0.26f, m, V(90f, 0f, 0f));
            for (var i = 0; i < teeth; i++)
            {
                var a = Mathf.PI * 2f * i / teeth;
                Box(t, at + (V(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius * 0.9f), V(radius * 0.36f, radius * 0.3f, 0.26f), m, V(0f, 0f, a * Mathf.Rad2Deg));
            }

            Tube(t, at, radius * 0.9f, 0.32f, hub, V(90f, 0f, 0f));
            Tube(t, at, radius * 0.4f, 0.4f, m, V(90f, 0f, 0f));
        }

        // ---------- Ruins ----------

        // What lies on a plot before its first step: the remains of something that belonged to this world.
        private static void BuildRuin(Transform r, int world, Palette p)
        {
            switch (world)
            {
                case 1: // a gingerbread house the tide took apart
                {
                    var biscuit = MakeMaterial(new Color(0.78f, 0.47f, 0.24f), 0f, 0.3f);
                    Box(r, V(-0.5f, 0.68f, -0.35f), V(1.5f, 1f, 0.22f), biscuit, V(0f, 8f, -7f));
                    Box(r, V(-0.54f, 1.2f, -0.35f), V(1.56f, 0.14f, 0.3f), p.white, V(0f, 8f, -7f));
                    Box(r, V(0.75f, 0.3f, 0.35f), V(1.3f, 0.2f, 0.95f), biscuit, V(6f, 28f, 10f));
                    Box(r, V(0.74f, 0.42f, 0.35f), V(1.1f, 0.06f, 0.75f), p.white, V(6f, 28f, 10f));
                    for (var i = 0; i < 5; i++) Tube(r, V(0.72f + (i * 0.05f), 0.35f + (i * 0.26f), -0.55f), 0.2f, 0.27f, i % 2 == 0 ? p.white : p.red, V(0f, 0f, -11f)); // a broken cane
                    Tube(r, V(-0.35f, 0.34f, 0.75f), 0.75f, 0.16f, p.pink, V(70f, 25f, 0f)); // a lost lollipop
                    Tube(r, V(-0.95f, 0.24f, 0.95f), 0.08f, 0.9f, p.white, V(0f, 25f, 88f));
                    for (var i = 0; i < 3; i++) Ball(r, V(-1.25f + (i * 0.36f), 0.28f, 0.25f - (i % 2 * 0.3f)), V(0.34f, 0.32f, 0.34f), i == 0 ? p.mint : i == 1 ? p.yellow : p.pink);
                    break;
                }

                case 2: // a mine cart under a fall of dull crystals
                {
                    var rock = MakeMaterial(new Color(0.44f, 0.4f, 0.68f), 0f, 0.3f);
                    var dull = MakeMaterial(new Color(0.45f, 0.62f, 0.78f), 0f, 0.55f);
                    Ball(r, V(-0.75f, 0.35f, -0.4f), V(1.4f, 0.95f, 1.1f), rock);
                    Ball(r, V(0.15f, 0.25f, -0.65f), V(1f, 0.6f, 0.8f), rock);
                    Gem(r, "Shard", V(-0.85f, 0.95f, -0.4f), V(0.42f, 1.15f, 0.42f), dull, V(0f, 20f, 16f));
                    Gem(r, "Shard", V(-0.35f, 0.75f, -0.3f), V(0.3f, 0.8f, 0.3f), dull, V(0f, 50f, -18f));
                    Gem(r, "Shard", V(-0.55f, 0.3f, 0.75f), V(0.28f, 0.95f, 0.28f), dull, V(0f, 35f, 84f));
                    Box(r, V(0.7f, 0.62f, 0.3f), V(1f, 0.6f, 0.75f), p.wood, V(0f, -24f, 16f));
                    Box(r, V(0.62f, 0.9f, 0.3f), V(1.1f, 0.1f, 0.85f), p.dark, V(0f, -24f, 16f));
                    for (var i = 0; i < 2; i++) Tube(r, V(0.45f + (i * 0.6f), 0.32f, 0.72f + (i * 0.26f)), 0.36f, 0.1f, p.dark, V(90f, -24f, 0f));
                    for (var i = 0; i < 3; i++) Box(r, V(-0.2f + (i * 0.5f), 0.19f, 1.1f), V(0.14f, 0.06f, 0.55f), p.wood, V(0f, 8f * i, 0f));
                    break;
                }

                case 3: // broken columns with a cloud caught between them
                {
                    var marble = MakeMaterial(new Color(1f, 0.96f, 0.88f), 0f, 0.35f);
                    var tall = new[] { 1.35f, 0.7f, 1.05f };
                    for (var i = 0; i < 3; i++)
                    {
                        Tube(r, V(-0.95f + (i * 0.75f), 0.18f + (tall[i] * 0.5f), -0.45f), 0.36f, tall[i], marble);
                        Box(r, V(-0.95f + (i * 0.75f), 0.24f, -0.45f), V(0.52f, 0.14f, 0.52f), marble);
                    }

                    Box(r, V(-0.95f, 1.6f, -0.45f), V(0.55f, 0.14f, 0.55f), marble, V(0f, 10f, -9f));
                    Tube(r, V(0.35f, 0.36f, 0.5f), 0.36f, 1.5f, marble, V(0f, 24f, 88f));
                    Cloud(r, V(0.95f, 0.75f, -0.3f), 0.9f, CloudMaterial());
                    Ball(r, V(-0.2f, 0.95f, -0.42f), V(0.5f, 0.3f, 0.48f), p.leaf);
                    Ball(r, V(-0.95f, 1.1f, -0.25f), V(0.3f, 0.75f, 0.2f), p.leafLight);
                    Taper(r, 12, 1.5f, V(-0.75f, 0.38f, 0.75f), V(0.5f, 0.5f, 0.5f), p.orange, V(0f, 0f, 74f)); // a tipped flower pot
                    for (var i = 0; i < 3; i++) Ball(r, V(-1.15f - (i % 2 * 0.15f), 0.28f, 0.55f + (i * 0.2f)), V(0.2f, 0.18f, 0.2f), i == 1 ? p.yellow : p.pink);
                    break;
                }

                case 4: // a tumbled pile of toy blocks and a stopped gear
                {
                    var steel = MakeMaterial(new Color(0.66f, 0.72f, 0.82f), 0.2f, 0.5f);
                    Box(r, V(-0.8f, 0.5f, -0.35f), V(0.7f, 0.65f, 0.7f), p.red, V(0f, 14f, 0f));
                    Box(r, V(-0.72f, 1.1f, -0.38f), V(0.58f, 0.55f, 0.58f), p.yellow, V(0f, 40f, 9f));
                    Box(r, V(0.05f, 0.47f, -0.6f), V(0.6f, 0.58f, 0.6f), p.sky, V(0f, -20f, 0f));
                    Box(r, V(-0.35f, 0.44f, 0.75f), V(0.52f, 0.5f, 0.52f), p.mint, V(0f, 30f, 45f));
                    Gear(r, V(0.85f, 0.55f, 0.15f), 0.72f, 9, steel, p.dark);
                    for (var i = 0; i < 5; i++) Tube(r, V(0.15f + (i * 0.1f), 0.28f + (i * 0.11f), 0.95f), 0.34f, 0.06f, steel, V(0f, 0f, -40f)); // a sprung spring
                    Box(r, V(-1.2f, 0.26f, 0.35f), V(0.5f, 0.14f, 0.25f), p.orange, V(0f, 50f, 0f));
                    break;
                }

                case 5: // a fallen gate and lanterns that went out
                {
                    var night = MakeMaterial(new Color(0.2f, 0.2f, 0.46f), 0f, 0.3f);
                    var red = MakeMaterial(new Color(0.72f, 0.2f, 0.26f), 0f, 0.3f);
                    var paper = MakeMaterial(new Color(0.86f, 0.6f, 0.42f), 0f, 0.25f);
                    Box(r, V(-1f, 0.95f, -0.35f), V(0.22f, 1.6f, 0.24f), red, V(0f, 0f, 5f));
                    Box(r, V(0.75f, 0.55f, -0.35f), V(0.22f, 0.8f, 0.24f), red, V(0f, 0f, -6f));
                    Box(r, V(-0.1f, 1.12f, -0.33f), V(2.5f, 0.2f, 0.34f), red, V(0f, 0f, -27f));
                    Box(r, V(-0.06f, 1.3f, -0.33f), V(2.7f, 0.14f, 0.46f), night, V(0f, 0f, -27f));
                    Ball(r, V(-0.4f, 0.42f, 0.6f), V(0.62f, 0.52f, 0.62f), paper, V(0f, 0f, 30f));
                    Tube(r, V(-0.27f, 0.63f, 0.6f), 0.34f, 0.08f, night, V(0f, 0f, -30f));
                    Ball(r, V(0.85f, 0.34f, 0.65f), V(0.46f, 0.36f, 0.46f), paper);
                    for (var i = 0; i < 4; i++) Box(r, V(-1.2f + (i * 0.38f), 0.22f, 1.05f - (i % 2 * 0.2f)), V(0.34f, 0.09f, 0.24f), night, V(0f, 35f * i, 6f)); // roof tiles
                    break;
                }

                default: // the valley, when its models are switched off
                    Tube(r, V(-0.35f, 0.62f, -0.2f), 1.05f, 1.24f, p.stone);
                    Tube(r, V(-0.35f, 1.3f, -0.2f), 1.25f, 0.24f, p.orange);
                    Box(r, V(0.55f, 0.55f, 0.15f), V(1.55f, 0.85f, 0.5f), p.stone, V(0f, 14f, 16f));
                    Box(r, V(-0.15f, 0.34f, 0.75f), V(1.1f, 0.55f, 0.45f), p.stone, V(0f, -12f, -8f));
                    break;
            }

            // Work is about to start: a plan on a post, in every world.
            Box(r, V(1.3f, 0.75f, -0.75f), V(0.1f, 1.15f, 0.1f), p.wood);
            Box(r, V(1.3f, 1.3f, -0.8f), V(0.62f, 0.44f, 0.06f), p.cream, V(0f, 0f, 4f));
            Box(r, V(1.3f, 1.3f, -0.84f), V(0.34f, 0.07f, 0.03f), p.sky, V(0f, 0f, 4f));
        }

        // ---------- Crystal Cavern ----------

        private static float BuildCrystalLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount)
        {
            var s = Steps(root, view, stepCount);
            var rock = MakeMaterial(new Color(0.44f, 0.4f, 0.68f), 0f, 0.3f);
            var dark = MakeMaterial(new Color(0.24f, 0.21f, 0.42f), 0f, 0.3f);
            var cyan = CrystalMaterial(CrystalCyan);
            var violet = CrystalMaterial(CrystalViolet);
            var pink = CrystalMaterial(CrystalPink);
            var gold = p.gold;
            switch (id)
            {
                case "glow-grotto": // a cave mouth around a shining pool
                    Bow(s[0], V(0f, 0.1f, -0.35f), 1.45f, 1.15f, 0.5f, 1.3f, rock);
                    Ball(s[0], V(-1.3f, 0.35f, 0.3f), V(0.9f, 0.7f, 0.9f), dark);
                    Ball(s[0], V(1.3f, 0.3f, 0.35f), V(0.8f, 0.6f, 0.8f), dark);
                    Box(s[0], V(0f, 0.75f, -0.85f), V(2f, 1.3f, 0.2f), dark);
                    Tube(s[1], V(0f, 0.2f, 0.35f), 1.7f, 0.14f, cyan);
                    Gem(s[1], "Inner", V(-0.35f, 0.75f, -0.5f), V(0.42f, 1.1f, 0.42f), pink, V(0f, 20f, 8f));
                    Gem(s[1], "Inner", V(0.35f, 0.6f, -0.5f), V(0.36f, 0.85f, 0.36f), violet, V(0f, 50f, -10f));
                    for (var i = 0; i < 5; i++)
                    {
                        var a = Mathf.PI * (0.16f + (i * 0.17f));
                        Gem(s[2], "Crown", V(Mathf.Cos(a) * 1.5f, 0.1f + Mathf.Sin(a) * 1.75f, -0.35f), V(0.4f, 0.95f, 0.4f), i % 2 == 0 ? violet : cyan, V(0f, 30f * i, (a * Mathf.Rad2Deg) - 90f));
                    }

                    Gem(s[3], "Peak", V(0f, 2.55f, -0.4f), V(0.75f, 1.8f, 0.75f), pink, V(0f, 25f, 0f));
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Tube(s[3], V(side * 1.05f, 0.5f, 1f), 0.1f, 0.8f, gold);
                        Ball(s[3], V(side * 1.05f, 1f, 1f), V(0.34f, 0.34f, 0.34f), gold);
                    }

                    return 3.35f;
                case "echo-tunnel": // arches that repeat into the dark, like an echo
                    Box(s[0], V(0f, 0.18f, 0f), V(1.9f, 0.16f, 2.6f), dark);
                    for (var i = 0; i < 5; i++) Box(s[0], V(0f, 0.3f, -1f + (i * 0.5f)), V(1f, 0.08f, 0.16f), p.cream);
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 0.34f, 0.38f, 0f), V(0.08f, 0.08f, 2.5f), gold);
                    Bow(s[1], V(0f, 0.1f, 0.85f), 1.45f, 1.5f, 0.4f, 0.45f, rock);
                    Bow(s[2], V(0f, 0.1f, 0.1f), 1.25f, 1.5f, 0.35f, 0.4f, violet);
                    Bow(s[2], V(0f, 0.1f, -0.6f), 1.05f, 1.5f, 0.3f, 0.4f, cyan);
                    Tube(s[2], V(0f, 0.85f, -0.95f), 1.5f, 0.1f, dark, V(90f, 0f, 0f));
                    Bow(s[3], V(0f, 1.75f, 0.85f), 0.95f, 1f, 0.13f, 0.14f, cyan);
                    Bow(s[3], V(0f, 2.05f, 0.85f), 1.2f, 1f, 0.13f, 0.14f, pink);
                    Gem(s[3], "Key", V(0f, 2.25f, 0.95f), V(0.5f, 0.85f, 0.5f), gold, V(0f, 0f, 0f));
                    return 3.35f;
                case "crystal-gate": // two great pillars and a stone that floats between them
                {
                    for (var i = 0; i < 3; i++) Box(s[0], V(0f, 0.17f + (i * 0.13f), 0.5f - (i * 0.3f)), V(2.7f - (i * 0.25f), 0.14f, 1.5f), i % 2 == 0 ? dark : rock);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Gem(s[1], "Pillar", V(side * 1.02f, 1.75f, 0f), V(0.85f, 3f, 0.85f), cyan, V(0f, 20f, side * 4f));
                        Gem(s[1], "Shoot", V(side * 1.4f, 0.8f, 0.45f), V(0.4f, 1.1f, 0.4f), violet, V(0f, 0f, side * -18f));
                        Tube(s[2], V(side * 1f, 0.95f, 0f), 1f, 0.16f, gold);
                        Tube(s[2], V(side * 1.05f, 2.25f, 0f), 1f, 0.14f, gold);
                    }

                    Bow(s[2], V(0f, 2.05f, 0f), 0.95f, 0.7f, 0.2f, 0.3f, gold);
                    var heart = Spinner(s[3], view, V(0f, 1.45f, 0f), Vector3.up, 60f);
                    Gem(heart, "Heart", V(0f, 0.22f, 0f), V(0.62f, 0.9f, 0.62f), pink, Vector3.zero);
                    Gem(heart, "Heart", V(0f, -0.3f, 0f), V(0.62f, 0.7f, 0.62f), pink, V(180f, 0f, 0f));
                    return 3.4f;
                }
                case "prism-hall": // a round temple under a crystal roof
                    Tube(s[0], V(0f, 0.22f, 0f), 2.7f, 0.2f, dark);
                    Tube(s[0], V(0f, 0.4f, 0f), 2.3f, 0.18f, rock);
                    for (var i = 0; i < 6; i++)
                    {
                        var a = Mathf.PI * (i + 0.5f) / 3f;
                        Taper(s[1], 6, 0.8f, V(Mathf.Cos(a) * 0.92f, 1.15f, Mathf.Sin(a) * 0.92f), V(0.32f, 1.4f, 0.32f), i % 2 == 0 ? cyan : p.cream);
                    }

                    Tube(s[2], V(0f, 1.92f, 0f), 2.4f, 0.18f, gold);
                    Taper(s[2], 6, 0.12f, V(0f, 2.55f, 0f), V(2.5f, 1.1f, 2.5f), violet);
                    Gem(s[3], "Spire", V(0f, 3.3f, 0f), V(0.4f, 0.9f, 0.4f), pink, Vector3.zero);
                    Gem(s[3], "Core", V(0f, 1f, 0f), V(0.7f, 1.1f, 0.7f), pink, V(0f, 20f, 0f));
                    return 3.5f;
                case "stalactite-walk": // crystals hang from a rock shelf over the path
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Taper(s[0], 6, 0.75f, V(side * 1.2f, 1.15f, -0.2f), V(0.85f, 2.1f, 0.95f), side < 0 ? rock : dark);
                        Ball(s[0], V(side * 1.25f, 0.3f, 0.4f), V(0.8f, 0.5f, 0.7f), rock);
                    }

                    Box(s[1], V(0f, 2.3f, -0.1f), V(3.1f, 0.42f, 1.5f), rock, V(0f, 0f, 3f));
                    Ball(s[1], V(-0.6f, 2.55f, -0.1f), V(1.5f, 0.6f, 1.3f), dark);
                    Ball(s[1], V(0.75f, 2.6f, -0.15f), V(1.1f, 0.5f, 1.1f), dark);
                    for (var i = 0; i < 5; i++) Gem(s[2], "Drop", V(-0.8f + (i * 0.4f), 1.75f - (i % 2 * 0.2f), 0.2f - (i % 3 * 0.25f)), V(0.3f, 0.85f + (i % 2 * 0.4f), 0.3f), i % 3 == 0 ? cyan : i % 3 == 1 ? pink : violet, V(180f, i * 35f, 0f));
                    for (var i = 0; i < 4; i++) Tube(s[3], V(Mathf.Sin(i * 1.3f) * 0.3f, 0.2f, 1f - (i * 0.55f)), 0.55f, 0.12f, cyan);
                    Gem(s[3], "Rise", V(0.55f, 3.05f, -0.1f), V(0.45f, 1f, 0.45f), cyan, V(0f, 0f, -10f));
                    Gem(s[3], "Rise", V(-0.45f, 3.15f, -0.1f), V(0.55f, 1.25f, 0.55f), pink, V(0f, 30f, 8f));
                    return 3.55f;
                default: // geode-mine: a cut geode beside the winding wheel
                {
                    Box(s[0], V(0f, 0.2f, 0f), V(2.7f, 0.16f, 2f), dark);
                    Box(s[0], V(0.85f, 0.55f, 0.75f), V(0.7f, 0.4f, 0.5f), gold);
                    Ball(s[0], V(0.85f, 0.8f, 0.75f), V(0.55f, 0.3f, 0.4f), cyan);
                    for (var side = -1; side <= 1; side += 2) Tube(s[0], V(0.85f + (side * 0.2f), 0.33f, 1.02f), 0.24f, 0.08f, dark, V(90f, 0f, 0f));
                    Ball(s[1], V(-0.45f, 1.2f, -0.2f), V(2f, 2.1f, 1.7f), rock);
                    Tube(s[1], V(-0.45f, 1.2f, 0.5f), 1.6f, 0.3f, p.cream, V(90f, 0f, 0f));
                    Tube(s[1], V(-0.45f, 1.2f, 0.54f), 1.35f, 0.3f, violet, V(90f, 0f, 0f));
                    for (var i = 0; i < 7; i++)
                    {
                        var a = Mathf.PI * 2f * i / 6f;
                        var r = i == 6 ? 0f : 0.42f;
                        Gem(s[2], "Geode", V(-0.45f + (Mathf.Cos(a) * r), 1.2f + (Mathf.Sin(a) * r), 0.8f), V(0.3f, i == 6 ? 0.8f : 0.55f, 0.3f), i % 2 == 0 ? pink : cyan, V(90f, 0f, i * 40f));
                    }

                    for (var side = -1; side <= 1; side += 2) Box(s[3], V(0.95f + (side * 0.3f), 1.55f, -0.5f), V(0.14f, 2.7f, 0.14f), p.cream, V(0f, 0f, side * 9f));
                    var wheel = Spinner(s[3], view, V(0.95f, 2.9f, -0.5f), Vector3.forward, 50f);
                    Ring(wheel, Vector3.zero, 0.52f, 0.13f, 0.16f, gold);
                    for (var i = 0; i < 3; i++) Box(wheel, Vector3.zero, V(0.9f, 0.08f, 0.08f), gold, V(0f, 0f, i * 60f));
                    return 3.5f;
                }
            }
        }

        // ---------- Sky Garden ----------

        private static void Sunflower(Transform t, Vector3 at, float size, Material petal, Material heart)
        {
            for (var i = 0; i < 10; i++)
            {
                var a = Mathf.PI * 2f * i / 10f;
                Ball(t, at + (V(Mathf.Cos(a), Mathf.Sin(a), 0f) * size * 0.42f), V(size * 0.42f, size * 0.22f, size * 0.1f), petal, V(0f, 0f, a * Mathf.Rad2Deg)).GetComponent<MeshFilter>().sharedMesh = PetalSphere();
            }

            Ball(t, at + V(0f, 0f, 0.04f * size), V(size * 0.56f, size * 0.56f, size * 0.22f), heart);
        }

        private static void Cloud(Transform t, Vector3 at, float size, Material m)
        {
            Ball(t, at, V(size, size * 0.6f, size * 0.8f), m);
            Ball(t, at + V(-size * 0.45f, -size * 0.07f, 0f), V(size * 0.65f, size * 0.4f, size * 0.6f), m);
            Ball(t, at + V(size * 0.45f, -size * 0.09f, 0f), V(size * 0.6f, size * 0.36f, size * 0.55f), m);
        }

        private static float BuildSkyGardenLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount)
        {
            var s = Steps(root, view, stepCount);
            var marble = MakeMaterial(new Color(1f, 0.96f, 0.88f), 0f, 0.35f);
            var cloud = CloudMaterial();
            var water = MakeMaterial(new Color(0.2f, 0.66f, 1f), 0f, 0.8f, true);
            var blossom = MakeMaterial(new Color(1f, 0.5f, 0.74f), 0f, 0.4f);
            var gold = p.gold;
            switch (id)
            {
                case "cloud-steps": // stairs that climb the clouds to a golden gate
                    Cloud(s[0], V(-0.7f, 0.45f, 0.5f), 1.2f, cloud);
                    Cloud(s[0], V(0.75f, 0.5f, -0.4f), 1.4f, cloud);
                    for (var i = 0; i < 4; i++) Box(s[1], V(-1f + (i * 0.38f), 0.55f + (i * 0.28f), 0.8f - (i * 0.16f)), V(0.5f, 0.14f, 0.8f), i % 2 == 0 ? marble : blossom);
                    for (var i = 4; i < 7; i++) Box(s[2], V(-1f + (i * 0.34f), 0.55f + (i * 0.28f), 0.8f - (i * 0.2f)), V(0.5f, 0.14f, 0.8f), i % 2 == 0 ? marble : blossom);
                    Cloud(s[2], V(0.85f, 2f, -0.6f), 1.2f, cloud);
                    Bow(s[3], V(0.85f, 2.35f, -0.55f), 0.6f, 1.7f, 0.17f, 0.24f, gold);
                    Sunflower(s[3], V(0.85f, 3.4f, -0.5f), 0.5f, p.yellow, gold);
                    Cloud(s[3], V(-1f, 1.9f, -0.6f), 0.9f, cloud);
                    return 3.6f;
                case "petal-arbor": // one giant flower to stand under
                    Tube(s[0], V(0f, 0.28f, 0f), 2.3f, 0.3f, marble);
                    Tube(s[0], V(0f, 0.42f, 0f), 1.95f, 0.1f, p.leaf);
                    Tube(s[1], V(0f, 1.3f, 0f), 0.34f, 1.9f, p.leafLight);
                    for (var i = 0; i < 4; i++) Ball(s[1], V(Mathf.Cos(i * 1.57f) * 0.6f, 0.75f, Mathf.Sin(i * 1.57f) * 0.6f), V(1f, 0.14f, 0.5f), p.leaf, V(0f, -i * 90f, 24f));
                    for (var i = 0; i < 8; i++)
                    {
                        var a = Mathf.PI * i / 4f;
                        Ball(s[2], V(Mathf.Cos(a) * 0.95f, 2.3f, Mathf.Sin(a) * 0.95f), V(1.35f, 0.22f, 0.82f), i % 2 == 0 ? blossom : p.candyStripe, V(0f, -a * Mathf.Rad2Deg, 20f));
                    }

                    Ball(s[3], V(0f, 2.5f, 0f), V(1.05f, 0.7f, 1.05f), p.yellow);
                    for (var i = 0; i < 6; i++) Ball(s[3], V(Mathf.Cos(i * 1.047f) * 1.2f, 1.75f, Mathf.Sin(i * 1.047f) * 1.2f), V(0.16f, 0.26f, 0.16f), gold);
                    return 3.1f;
                case "trellis-gate": // a green lattice gate grown over with roses
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Box(s[0], V(side * 1f, 0.35f, 0f), V(0.75f, 0.45f, 0.95f), marble);
                        for (var k = -1; k <= 1; k += 2) Box(s[0], V(side * (1f + (k * 0.27f)), 1.4f, 0f), V(0.1f, 1.9f, 0.14f), p.leaf);
                        for (var k = 0; k < 4; k++)
                        {
                            Box(s[1], V(side * 1f, 0.85f + (k * 0.42f), 0f), V(0.72f, 0.07f, 0.1f), p.leafLight, V(0f, 0f, 38f));
                            Box(s[1], V(side * 1f, 0.85f + (k * 0.42f), 0f), V(0.72f, 0.07f, 0.1f), p.leafLight, V(0f, 0f, -38f));
                        }

                        for (var k = 0; k < 4; k++) Ball(s[2], V(side * (0.8f + (k % 2 * 0.4f)), 0.75f + (k * 0.45f), 0.12f), V(0.36f, 0.34f, 0.26f), k % 2 == 0 ? blossom : p.white);
                    }

                    Bow(s[1], V(0f, 2.3f, 0f), 1.38f, 0.75f, 0.24f, 0.4f, p.leaf);
                    for (var i = 0; i < 7; i++)
                    {
                        var a = Mathf.PI * i / 6f;
                        Ball(s[3], V(Mathf.Cos(a) * 1.3f, 2.3f + (Mathf.Sin(a) * 0.98f), 0.14f), V(0.5f, 0.46f, 0.4f), i % 3 == 0 ? p.yellow : i % 3 == 1 ? blossom : p.white);
                    }

                    Ball(s[3], V(0f, 2.55f, 0.1f), V(0.42f, 0.5f, 0.42f), gold);
                    return 3.55f;
                case "breeze-terrace": // terraces under a pinwheel that turns in the wind
                {
                    Taper(s[0], 8, 0.9f, V(0f, 0.35f, 0f), V(2.9f, 0.45f, 2.7f), marble);
                    Tube(s[0], V(0f, 0.6f, 0f), 2.3f, 0.08f, p.leafLight);
                    Taper(s[1], 8, 0.88f, V(0f, 0.9f, -0.15f), V(1.8f, 0.6f, 1.7f), marble);
                    Tube(s[1], V(0f, 1.22f, -0.15f), 1.4f, 0.08f, p.leafLight);
                    for (var i = 0; i < 5; i++) Ball(s[1], V(Mathf.Cos(i * 0.75f) * 1.05f, 0.75f, Mathf.Sin(i * 0.75f) * 0.95f), V(0.32f, 0.28f, 0.32f), i % 2 == 0 ? blossom : p.yellow);
                    Tube(s[2], V(0f, 1.95f, -0.2f), 0.18f, 1.6f, gold);
                    var wheel = Spinner(s[3], view, V(0f, 2.55f, 0f), Vector3.forward, 70f);
                    var colours = new[] { blossom, p.yellow, p.sky, p.mint, p.purple, p.orange };
                    for (var i = 0; i < 6; i++)
                    {
                        var a = Mathf.PI * i / 3f;
                        Ball(wheel, V(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.58f, V(0.95f, 0.5f, 0.12f), colours[i], V(0f, 0f, (a * Mathf.Rad2Deg) + 18f));
                    }

                    Ball(wheel, V(0f, 0f, 0.1f), V(0.34f, 0.34f, 0.24f), gold);
                    return 3.65f;
                }
                case "waterfall-span": // an aqueduct that pours into a basin
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 1.15f, 0.95f, -0.5f), V(0.55f, 1.6f, 0.8f), marble);
                    Bow(s[0], V(0f, 0.75f, -0.5f), 0.95f, 1f, 0.2f, 0.7f, marble);
                    Box(s[1], V(0f, 1.9f, -0.5f), V(3f, 0.36f, 1f), marble);
                    for (var side = -1; side <= 1; side += 2) Box(s[1], V(0f, 2.15f, -0.5f + (side * 0.44f)), V(3f, 0.2f, 0.12f), gold);
                    Box(s[2], V(0f, 2.1f, -0.5f), V(2.9f, 0.1f, 0.74f), water);
                    Box(s[2], V(0f, 1.2f, 0.12f), V(1.05f, 1.95f, 0.14f), water);
                    Tube(s[2], V(0f, 0.25f, 0.6f), 1.8f, 0.24f, marble);
                    Tube(s[2], V(0f, 0.35f, 0.6f), 1.5f, 0.1f, water);
                    Cloud(s[3], V(0f, 0.42f, 0.35f), 0.7f, cloud);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Tube(s[3], V(side * 1.15f, 2.35f, -0.5f), 0.7f, 0.4f, gold);
                        Ball(s[3], V(side * 1.15f, 2.75f, -0.5f), V(0.95f, 0.75f, 0.85f), p.leafLight);
                        Ball(s[3], V(side * 1f, 2.95f, -0.2f), V(0.36f, 0.34f, 0.34f), blossom);
                        Ball(s[3], V(side * 1.35f, 2.8f, -0.15f), V(0.3f, 0.3f, 0.3f), p.yellow);
                    }

                    return 3.2f;
                default: // sunflower-rise
                    Ball(s[0], V(0f, 0.2f, 0f), V(2.7f, 0.7f, 2.5f), p.leaf);
                    for (var i = 0; i < 5; i++) Ball(s[0], V(Mathf.Cos(i * 1.25f) * 1.1f, 0.42f, Mathf.Sin(i * 1.25f) * 1f), V(0.3f, 0.26f, 0.3f), i % 2 == 0 ? p.white : blossom);
                    Tube(s[1], V(0f, 1.4f, -0.3f), 0.2f, 2.2f, p.leafLight);
                    Tube(s[1], V(-0.85f, 1f, 0.1f), 0.15f, 1.4f, p.leafLight, V(0f, 0f, 8f));
                    Tube(s[1], V(0.85f, 0.85f, 0.2f), 0.15f, 1.1f, p.leafLight, V(0f, 0f, -8f));
                    Ball(s[1], V(0.35f, 1.2f, -0.25f), V(0.75f, 0.12f, 0.36f), p.leaf, V(0f, 0f, 28f));
                    Ball(s[1], V(-0.35f, 1.5f, -0.25f), V(0.75f, 0.12f, 0.36f), p.leaf, V(0f, 0f, -28f));
                    Sunflower(s[2], V(-0.95f, 1.75f, 0.2f), 1.15f, p.yellow, p.roof);
                    Sunflower(s[2], V(0.95f, 1.45f, 0.3f), 1f, p.orange, p.roof);
                    Sunflower(s[3], V(0f, 2.65f, -0.15f), 1.75f, p.yellow, p.roof);
                    Sunflower(s[3], V(0f, 2.65f, 0.02f), 0.8f, p.orange, gold);
                    return 3.55f;
            }
        }

        // ---------- Toy Factory ----------

        private static float BuildToyFactoryLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount)
        {
            var s = Steps(root, view, stepCount);
            var steel = MakeMaterial(new Color(0.66f, 0.72f, 0.82f), 0.2f, 0.5f);
            var dark = MakeMaterial(new Color(0.27f, 0.31f, 0.42f), 0.1f, 0.4f);
            var colours = new[] { p.red, p.yellow, p.sky, p.mint };
            switch (id)
            {
                case "gear-floor": // three meshing gears
                {
                    Box(s[0], V(0f, 0.28f, 0f), V(2.8f, 0.3f, 1.7f), dark);
                    Box(s[0], V(0f, 0.47f, 0f), V(2.5f, 0.1f, 1.4f), p.sky);
                    Box(s[0], V(-0.55f, 1.05f, -0.45f), V(0.3f, 1.2f, 0.3f), steel);
                    Gear(s[1], V(0.85f, 1.05f, 0.1f), 0.55f, 8, p.yellow, p.white);
                    Tube(s[1], V(0.85f, 1.05f, -0.3f), 0.2f, 0.7f, steel, V(90f, 0f, 0f));
                    var big = Spinner(s[2], view, V(-0.45f, 1.7f, 0f), Vector3.forward, 34f);
                    Gear(big, Vector3.zero, 0.95f, 12, p.red, p.white);
                    Gear(s[3], V(0.75f, 2.35f, 0.05f), 0.62f, 8, p.mint, p.gold);
                    Box(s[3], V(0.75f, 1.6f, -0.35f), V(0.22f, 1.9f, 0.22f), steel);
                    Tube(s[3], V(-1.1f, 0.8f, 0.65f), 0.1f, 0.7f, steel, V(0f, 0f, 20f));
                    Ball(s[3], V(-1.24f, 1.18f, 0.65f), V(0.3f, 0.3f, 0.3f), p.gold);
                    return 3.2f;
                }
                case "conveyor-turn": // presents ride a belt through the scanner
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 0.9f, 0.38f, 0f), V(0.3f, 0.5f, 1f), dark);
                    Box(s[0], V(0f, 0.72f, 0f), V(3f, 0.22f, 1.05f), steel);
                    Box(s[0], V(0f, 0.84f, 0f), V(2.9f, 0.08f, 0.85f), dark);
                    for (var i = 0; i < 6; i++) Tube(s[0], V(-1.25f + (i * 0.5f), 0.72f, 0.56f), 0.18f, 0.08f, p.yellow, V(90f, 0f, 0f));
                    Box(s[1], V(0f, 1.6f, -0.45f), V(1.2f, 1.5f, 0.3f), p.sky);
                    Bow(s[1], V(0f, 0.85f, 0f), 0.95f, 1.5f, 0.24f, 0.7f, p.sky);
                    for (var i = -1; i <= 1; i++)
                    {
                        var size = i == 0 ? 0.62f : 0.5f;
                        var at = V(i * 1.05f, 0.88f + (size * 0.5f), 0.05f);
                        Box(s[2], at, V(size, size, size), i == 0 ? p.red : i < 0 ? p.mint : p.purple);
                        Box(s[2], at, V(size * 0.24f, size * 1.04f, size * 1.04f), p.yellow);
                        Box(s[2], at, V(size * 1.04f, size * 1.04f, size * 0.24f), p.yellow);
                    }

                    Ring(s[3], V(0f, 2.75f, 0f), 0.5f, 0.15f, 0.3f, p.gold);
                    Ball(s[3], V(0f, 2.75f, 0f), V(0.6f, 0.6f, 0.3f), p.red);
                    for (var side = -1; side <= 1; side += 2) Ball(s[3], V(side * 0.8f, 2.05f, 0.1f), V(0.3f, 0.3f, 0.3f), side < 0 ? p.mint : p.yellow);
                    return 3.35f;
                case "bolt-gate": // two giant bolts hold up the door
                    Box(s[0], V(0f, 0.25f, 0f), V(3f, 0.24f, 1.4f), dark);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Tube(s[0], V(side * 1.05f, 1.35f, 0f), 0.52f, 2.1f, steel);
                        for (var k = 0; k < 6; k++) Tube(s[1], V(side * 1.05f, 0.6f + (k * 0.27f), 0f), 0.64f, 0.1f, steel, V(0f, 0f, 6f));
                        Taper(s[1], 6, 1f, V(side * 1.05f, 2.5f, 0f), V(1f, 0.42f, 1f), side < 0 ? p.red : p.sky);
                    }

                    for (var k = 0; k < 4; k++) Box(s[2], V(-0.57f + (k * 0.38f), 1.1f, 0f), V(0.34f, 1.5f, 0.2f), k % 2 == 0 ? p.yellow : p.orange);
                    Box(s[2], V(0f, 2.05f, 0f), V(1.7f, 0.4f, 0.5f), dark);
                    for (var k = 0; k < 4; k++) Box(s[2], V(-0.6f + (k * 0.4f), 2.05f, 0.26f), V(0.16f, 0.42f, 0.04f), p.yellow, V(0f, 0f, 28f));
                    Taper(s[3], 6, 1f, V(0f, 2.75f, 0f), V(0.9f, 0.32f, 0.9f), p.gold, V(90f, 0f, 0f));
                    Tube(s[3], V(0f, 2.75f, 0.06f), 0.42f, 0.32f, dark, V(90f, 0f, 0f));
                    for (var side = -1; side <= 1; side += 2) Ball(s[3], V(side * 1.05f, 2.8f, 0f), V(0.44f, 0.3f, 0.44f), p.gold);
                    return 3.45f;
                case "block-line": // a castle of building blocks
                {
                    var rows = new[] { 3, 3, 2, 1 };
                    for (var row = 0; row < 4; row++)
                    {
                        for (var i = 0; i < rows[row]; i++)
                        {
                            var at = V((i - ((rows[row] - 1) * 0.5f)) * 0.88f, 0.55f + (row * 0.78f), -0.1f);
                            Box(s[row], at, V(0.84f, 0.76f, 0.84f), colours[(row + i) % 4], V(0f, ((i * 7) + (row * 5)) % 9 - 4f, 0f));
                            if ((row + i) % 2 == 0) Tube(s[row], at + V(0f, 0f, 0.42f), 0.5f, 0.08f, p.white, V(90f, 0f, 0f));
                            else Box(s[row], at + V(0f, 0f, 0.42f), V(0.4f, 0.4f, 0.08f), p.white, V(0f, 0f, 45f));
                        }
                    }

                    for (var side = -1; side <= 1; side += 2) Taper(s[2], 4, 0f, V(side * 0.9f, 2f, -0.1f), V(0.85f, 0.6f, 0.85f), p.red, V(0f, 45f, 0f));
                    Taper(s[3], 4, 0f, V(0f, 3.5f, -0.1f), V(1.15f, 0.7f, 1.15f), p.gold, V(0f, 45f, 0f));
                    return 3.9f;
                }
                case "spring-bridge": // a toy car on a bridge of springs
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Tube(s[0], V(side * 1f, 0.28f, 0f), 1.05f, 0.24f, dark);
                        for (var k = 0; k < 6; k++) Tube(s[k < 3 ? 0 : 1], V(side * 1f, 0.5f + (k * 0.2f), 0f), 0.78f, 0.1f, side < 0 ? p.yellow : p.mint, V(0f, 0f, k % 2 == 0 ? 9f : -9f));
                        Tube(s[1], V(side * 1f, 1.72f, 0f), 0.95f, 0.14f, steel);
                    }

                    Box(s[2], V(0f, 1.87f, 0f), V(3.1f, 0.18f, 1.05f), p.red);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Box(s[2], V(0f, 2.15f, side * 0.48f), V(3.1f, 0.08f, 0.08f), p.white);
                        for (var k = 0; k < 5; k++) Box(s[2], V(-1.3f + (k * 0.65f), 2.05f, side * 0.48f), V(0.08f, 0.26f, 0.08f), p.white);
                    }

                    Box(s[3], V(0f, 2.3f, 0f), V(1.3f, 0.36f, 0.68f), p.sky);
                    Box(s[3], V(-0.08f, 2.6f, 0f), V(0.7f, 0.34f, 0.6f), p.white);
                    for (var i = 0; i < 4; i++) Tube(s[3], V(i % 2 == 0 ? -0.4f : 0.4f, 2.13f, i < 2 ? 0.35f : -0.35f), 0.34f, 0.12f, dark, V(90f, 0f, 0f));
                    Ball(s[3], V(0.64f, 2.32f, 0.2f), V(0.14f, 0.16f, 0.16f), p.gold);
                    return 3.1f;
                default: // windup-lock: a padlock with a key that turns
                {
                    Box(s[0], V(0f, 0.25f, 0f), V(2.5f, 0.24f, 1.5f), dark);
                    Box(s[0], V(0f, 0.9f, 0f), V(2f, 1.1f, 1f), p.red);
                    Box(s[1], V(0f, 1.6f, 0f), V(2f, 0.4f, 1f), p.red);
                    Box(s[1], V(0f, 1.82f, 0f), V(2.1f, 0.14f, 1.1f), p.gold);
                    Box(s[1], V(0f, 0.42f, 0f), V(2.1f, 0.14f, 1.1f), p.gold);
                    Bow(s[2], V(0f, 1.9f, 0f), 0.78f, 1.45f, 0.26f, 0.32f, steel);
                    Tube(s[2], V(0f, 1.15f, 0.5f), 0.85f, 0.1f, p.yellow, V(90f, 0f, 0f));
                    var key = Spinner(s[3], view, V(0f, 1.15f, 0.62f), Vector3.forward, 55f);
                    Tube(key, V(0f, 0f, 0.1f), 0.22f, 0.5f, steel, V(90f, 0f, 0f));
                    for (var side = -1; side <= 1; side += 2) Ring(key, V(side * 0.33f, 0f, 0.3f), 0.32f, 0.13f, 0.14f, p.gold);
                    return 3.3f;
                }
            }
        }

        // ---------- Moon Festival ----------

        private static float BuildMoonFestivalLandmark(Transform root, string id, Palette p, LandmarkView view, int stepCount)
        {
            var s = Steps(root, view, stepCount);
            var night = MakeMaterial(new Color(0.2f, 0.2f, 0.46f), 0f, 0.3f);
            var red = MakeMaterial(new Color(0.9f, 0.2f, 0.24f), 0f, 0.35f);
            var glow = MakeMaterial(new Color(1f, 0.62f, 0.2f), 0f, 0.5f, true);
            var moon = MakeMaterial(new Color(1f, 0.93f, 0.66f), 0f, 0.3f, true);
            var stone = MakeMaterial(new Color(0.92f, 0.88f, 0.94f), 0f, 0.35f);
            var gold = p.gold;
            switch (id)
            {
                case "lantern-path": // one great lantern in a red frame
                    Tube(s[0], V(0f, 0.25f, 0f), 2.6f, 0.24f, night);
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 1.15f, 1.55f, 0f), V(0.2f, 2.5f, 0.24f), red);
                    Box(s[1], V(0f, 2.75f, 0f), V(3.1f, 0.2f, 0.36f), red);
                    Box(s[1], V(0f, 2.95f, 0f), V(3.4f, 0.14f, 0.5f), night);
                    Ball(s[2], V(0f, 1.5f, 0f), V(1.6f, 1.75f, 1.6f), glow);
                    Tube(s[2], V(0f, 2.36f, 0f), 0.8f, 0.16f, gold);
                    Tube(s[2], V(0f, 0.66f, 0f), 0.8f, 0.16f, gold);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Ball(s[3], V(side * 1.5f, 2.25f, 0f), V(0.5f, 0.62f, 0.5f), glow);
                        Box(s[3], V(side * 1.5f, 1.8f, 0f), V(0.1f, 0.36f, 0.1f), red);
                        Ball(s[3], V(side * 1.7f, 3.08f, 0f), V(0.26f, 0.26f, 0.26f), gold);
                    }

                    Box(s[3], V(0f, 1.5f, 0.78f), V(0.5f, 0.5f, 0.1f), gold, V(0f, 0f, 45f));
                    return 3.3f;
                case "market-branch": // a striped stall under a blossom tree
                    Box(s[0], V(0f, 0.25f, 0f), V(2.8f, 0.2f, 1.9f), night);
                    Box(s[0], V(0.2f, 0.65f, 0.5f), V(2f, 0.6f, 0.6f), red);
                    Box(s[0], V(0.2f, 0.98f, 0.5f), V(2.2f, 0.1f, 0.75f), stone);
                    for (var side = -1; side <= 1; side += 2) Tube(s[1], V(0.2f + (side * 1f), 1.3f, 0.75f), 0.1f, 1.7f, gold);
                    for (var k = 0; k < 6; k++) Box(s[1], V(-0.85f + (k * 0.42f), 2.12f, 0.6f), V(0.42f, 0.12f, 1.1f), k % 2 == 0 ? red : stone, V(22f, 0f, 0f));
                    for (var k = 0; k < 5; k++) Ball(s[2], V(-0.55f + (k * 0.38f), 1.15f, 0.5f), V(0.3f, 0.28f, 0.3f), k % 3 == 0 ? p.orange : k % 3 == 1 ? p.leafLight : p.pink);
                    for (var side = -1; side <= 1; side += 2) Ball(s[2], V(0.2f + (side * 0.75f), 1.68f, 1.05f), V(0.32f, 0.4f, 0.32f), glow);
                    Tube(s[3], V(-0.75f, 1.35f, -0.55f), 0.28f, 2.3f, p.roof, V(0f, 0f, 6f));
                    Ball(s[3], V(-0.85f, 2.7f, -0.55f), V(1.7f, 1.05f, 1.4f), p.pink);
                    Ball(s[3], V(0.15f, 2.95f, -0.6f), V(1.3f, 0.85f, 1.1f), p.candyStripe);
                    Ball(s[3], V(-0.4f, 3.2f, -0.5f), V(0.95f, 0.65f, 0.9f), p.pink);
                    return 3.6f;
                case "moon-gate": // a round gate with the full moon in it
                    Box(s[0], V(0f, 0.25f, 0f), V(2.9f, 0.22f, 1.3f), night);
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 1.3f, 0.95f, 0f), V(0.45f, 1.25f, 0.6f), stone);
                    Ring(s[1], V(0f, 1.5f, 0f), 1.25f, 0.28f, 0.55f, stone);
                    Tube(s[2], V(0f, 1.5f, -0.2f), 1.9f, 0.1f, moon, V(90f, 0f, 0f));
                    Tube(s[2], V(-0.35f, 1.75f, -0.14f), 0.4f, 0.06f, gold, V(90f, 0f, 0f));
                    Tube(s[2], V(0.3f, 1.2f, -0.14f), 0.3f, 0.06f, gold, V(90f, 0f, 0f));
                    Box(s[3], V(0f, 2.95f, 0f), V(2.5f, 0.3f, 1f), red);
                    Box(s[3], V(0f, 3.2f, 0f), V(1.3f, 0.14f, 0.36f), gold);
                    for (var side = -1; side <= 1; side += 2) Ball(s[3], V(side * 1.3f, 1.8f, 0f), V(0.5f, 0.5f, 0.5f), glow);
                    return 3.5f;
                case "star-terrace": // an observatory aimed at the sky
                {
                    Tube(s[0], V(0f, 0.28f, 0f), 2.7f, 0.28f, stone);
                    Tube(s[0], V(0f, 0.5f, 0f), 2.3f, 0.18f, night);
                    Tube(s[1], V(0f, 1.1f, 0f), 1.8f, 1.1f, stone);
                    Box(s[1], V(0f, 0.95f, 0.88f), V(0.5f, 0.8f, 0.12f), red);
                    for (var side = -1; side <= 1; side += 2) Tube(s[1], V(side * 0.55f, 1.2f, 0.72f), 0.34f, 0.12f, glow, V(90f, side * 38f, 0f));
                    Tube(s[2], V(0f, 1.7f, 0f), 2f, 0.16f, gold);
                    Ball(s[2], V(0f, 1.75f, 0f), V(1.85f, 1.9f, 1.85f), night);
                    Box(s[2], V(0f, 2.15f, 0.5f), V(0.42f, 1.15f, 0.7f), gold, V(-42f, 0f, 0f));
                    Tube(s[3], V(0f, 2.65f, 0.85f), 0.36f, 1.3f, stone, V(48f, 0f, 0f));
                    Tube(s[3], V(0f, 3.05f, 1.3f), 0.5f, 0.24f, gold, V(48f, 0f, 0f));
                    var star = Spinner(s[3], view, V(0f, 3.15f, -0.35f), Vector3.up, 50f);
                    Box(star, Vector3.zero, V(0.42f, 0.42f, 0.14f), moon);
                    Box(star, Vector3.zero, V(0.42f, 0.42f, 0.14f), moon, V(0f, 0f, 45f));
                    return 3.6f;
                }
                case "night-bridge": // a red bow of a bridge with a pavilion on top
                    Tube(s[0], V(0f, 0.2f, 0f), 2.9f, 0.1f, MakeMaterial(new Color(0.16f, 0.4f, 0.86f), 0f, 0.8f, true));
                    for (var side = -1; side <= 1; side += 2) Box(s[0], V(side * 1.35f, 0.35f, 0f), V(0.5f, 0.4f, 1.1f), stone);
                    Bow(s[1], V(0f, 0.3f, 0f), 1.45f, 0.62f, 0.24f, 1f, red);
                    for (var side = -1; side <= 1; side += 2) Bow(s[1], V(0f, 0.55f, side * 0.5f), 1.45f, 0.62f, 0.08f, 0.08f, gold);
                    for (var i = 0; i < 4; i++) Box(s[2], V(i % 2 == 0 ? -0.5f : 0.5f, 1.65f, i < 2 ? 0.36f : -0.36f), V(0.13f, 0.95f, 0.13f), red);
                    Taper(s[2], 4, 0.3f, V(0f, 2.3f, 0f), V(2.1f, 0.5f, 2.1f), night, V(0f, 45f, 0f));
                    Taper(s[3], 4, 0.05f, V(0f, 2.8f, 0f), V(1.25f, 0.6f, 1.25f), red, V(0f, 45f, 0f));
                    Ball(s[3], V(0f, 3.15f, 0f), V(0.26f, 0.32f, 0.26f), gold);
                    Ball(s[3], V(0f, 1.8f, 0f), V(0.4f, 0.5f, 0.4f), glow);
                    for (var side = -1; side <= 1; side += 2) Ball(s[3], V(side * 1.35f, 0.85f, 0.35f), V(0.34f, 0.42f, 0.34f), glow);
                    return 3.45f;
                default: // firefly-gems: a night tree full of lights
                    Ball(s[0], V(0f, 0.2f, 0f), V(2.5f, 0.55f, 2.3f), night);
                    Tube(s[0], V(0f, 0.95f, 0f), 0.42f, 1.5f, p.roof, V(0f, 0f, 5f));
                    Ball(s[1], V(0f, 2f, 0f), V(2.3f, 1.3f, 2f), p.purple);
                    Tube(s[1], V(0.4f, 1.35f, 0.1f), 0.2f, 0.9f, p.roof, V(0f, 0f, -38f));
                    Ball(s[2], V(-0.45f, 2.6f, 0f), V(1.4f, 0.95f, 1.3f), p.pink);
                    Ball(s[2], V(0.55f, 2.7f, -0.1f), V(1.25f, 0.85f, 1.2f), p.purple);
                    for (var i = 0; i < 9; i++)
                    {
                        var a = i * 2.4f;
                        var at = V(Mathf.Cos(a) * 0.95f, 1.75f + (i * 0.14f), 0.55f + (Mathf.Abs(Mathf.Sin(a)) * 0.4f));
                        if (i % 3 == 0) Gem(s[3], "Light", at, V(0.28f, 0.42f, 0.28f), CrystalMaterial(CrystalCyan), V(0f, 0f, 20f - (i * 5f)));
                        else Ball(s[3], at, V(0.2f, 0.2f, 0.2f), moon);
                    }

                    Gem(s[3], "Root", V(0.85f, 0.65f, 0.7f), V(0.34f, 0.75f, 0.34f), CrystalMaterial(CrystalPink), V(0f, 0f, -16f));
                    Gem(s[3], "Root", V(-0.9f, 0.6f, 0.65f), V(0.3f, 0.65f, 0.3f), CrystalMaterial(CrystalCyan), V(0f, 0f, 16f));
                    return 3.35f;
            }
        }
    }
}
