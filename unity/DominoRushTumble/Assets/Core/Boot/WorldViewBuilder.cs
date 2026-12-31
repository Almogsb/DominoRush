using System;
using UnityEngine;
using DominoRush.Core.Config;

public sealed class LandmarkBlueprint
{
    public string Id;
    public string Name;
    public Sprite Icon;
    public GameObject Prefab;
    public Sprite[] StateSprites; // Ruin, Repaired, Upgraded, Grand/Masterpiece
    public int Steps; // 0-3 per landmark step

    public LandmarkBlueprint(string id, string name)
    {
        Id = id;
        Name = name;
        Icon = null;
        Prefab = null;
        StateSprites = new Sprite[4];
        Steps = 0;
    }

    public LandmarkBlueprint(LandmarkConfig config)
    {
        Id = config != null ? config.id : string.Empty;
        Name = config != null ? config.name : string.Empty;
        Icon = null;
        Prefab = null;
        StateSprites = new Sprite[4];
        Steps = config != null && config.steps != null ? config.steps.Length : 0;
    }
}

public sealed class WorldViewBuilder
{
    public int WorldIndex { get; }
    public int LandmarkCount => Landmarks.Length;
    public LandmarkBlueprint[] Landmarks { get; }

    public WorldViewBuilder(int worldIndex, LandmarkBlueprint[] landmarks)
    {
        WorldIndex = worldIndex;
        Landmarks = landmarks ?? new LandmarkBlueprint[0];
    }

    public static WorldViewBuilder Create(int worldIndex, TumbleConfig config)
    {
        if (config == null || config.worlds == null || config.worlds.Length == 0)
        {
            return new WorldViewBuilder(worldIndex, new LandmarkBlueprint[0]);
        }

        worldIndex = Mathf.Clamp(worldIndex, 0, config.worlds.Length - 1);
        var world = config.worlds[worldIndex];
        var landmarks = new LandmarkBlueprint[world.landmarks != null ? world.landmarks.Length : 0];
        for (var i = 0; i < landmarks.Length; i++)
        {
            landmarks[i] = new LandmarkBlueprint(world.landmarks[i]);
        }
        return new WorldViewBuilder(worldIndex, landmarks);
    }

    public GameObject BuildLandmark(int landmarkIndex, int state)
    {
        var bp = Landmarks[Mathf.Clamp(landmarkIndex, 0, Landmarks.Length - 1)];
        var root = new GameObject("Landmark_" + bp.Id);
        root.transform.position = Vector3.zero;

        var stateIdx = Mathf.Clamp(state, 0, 3);
        var blocks = bp.Steps > 0 ? bp.Steps : 1;
        for (var i = 0; i < blocks; i++)
        {
            var step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = "Step_" + i;
            step.transform.SetParent(root.transform, false);
            step.transform.localPosition = new Vector3(0f, 0.55f + i * 0.62f, 0f);
            step.transform.localScale = new Vector3(1.3f, 0.5f, 1.3f);
        }

        var emblem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        emblem.name = "Emblem";
        emblem.transform.SetParent(root.transform, false);
        emblem.transform.localPosition = new Vector3(0f, 0.55f + blocks * 0.62f + 0.5f, 0f);
        emblem.transform.localScale = Vector3.one * 0.55f;

        root.transform.localScale = Vector3.one * 1.16f;
        return root;
    }
}
