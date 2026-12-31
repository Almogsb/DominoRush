using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GameLauncher
{
    public const string MainScenePath = "Assets/Scenes/TumbleKingdoms.unity";

    [MenuItem("Domino Rush/Create Main Scene")]
    public static void CreateMainScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        var camera = cameraGo.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.55f, 0.78f, 0.94f);
        camera.fieldOfView = 50f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 120f;
        cameraGo.AddComponent<AudioListener>();
        cameraGo.transform.position = new Vector3(0f, 20f, -19f);
        cameraGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.5f, 4f) - cameraGo.transform.position);

        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.95f, 0.84f);
        light.intensity = 1.25f;
        lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

        new GameObject("GameRoot");

        var directory = Path.GetDirectoryName(MainScenePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        if (!EditorSceneManager.SaveScene(scene, MainScenePath))
        {
            throw new InvalidOperationException("Could not save " + MainScenePath);
        }

        AddSceneToBuildSettings(MainScenePath, 0);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("GameLauncher: created " + MainScenePath + " and added it to build settings.");
    }

    public static void AddSceneToBuildSettings(string scenePath, int index)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(entry => entry != null && entry.path == scenePath);
        var entryToAdd = new EditorBuildSettingsScene(scenePath, true);
        if (index < 0 || index > scenes.Count) index = 0;
        scenes.Insert(index, entryToAdd);
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    [MenuItem("Domino Rush/Play Tumble Kingdoms")]
    public static void PlayTumbleKingdoms()
    {
        if (!File.Exists(MainScenePath)) CreateMainScene();
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
    }

    // Every icon slot of the platform gets the brand icon; without this the store build ships Unity's default icon.
    private static void ApplyAppIcon(NamedBuildTarget target)
    {
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Brand/app_icon.png");
        if (icon == null)
        {
            Debug.LogWarning("GameLauncher: Assets/Brand/app_icon.png is missing; the build keeps the default icon.");
            return;
        }

        var slots = PlayerSettings.GetIconSizes(target, IconKind.Any).Length;
        var icons = new Texture2D[Mathf.Max(1, slots)];
        for (var i = 0; i < icons.Length; i++) icons[i] = icon;
        PlayerSettings.SetIcons(target, icons, IconKind.Any);
    }

    // One-time setup: TextMeshPro needs its settings asset and shaders inside the project.
    public static void ImportTmpEssentials()
    {
        AssetDatabase.ImportPackage("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage", false);
        AssetDatabase.Refresh();
        Debug.Log("GameLauncher: TMP essentials imported");
    }

    // Builds the photo-scanned material assets (CC0, Poly Haven) once. They live in Resources so the URP Lit
    // variants they use are part of every player build; runtime code only copies and tiles them.
    public static void EnsureRealMaterials()
    {
        const string art = "Assets/Art/PolyHaven/";
        const string outDir = "Assets/Resources/RealMaterials";
        if (!AssetDatabase.IsValidFolder(outDir))
        {
            Directory.CreateDirectory(outDir);
            AssetDatabase.Refresh();
        }

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var sets = new[]
        {
            new[] { "Grass", "aerial_grass_rock", "0.12" },
            new[] { "Marble", "marble_01", "0.86" },
            new[] { "Wood", "wood_table_001", "0.42" },
            new[] { "Sand", "coast_sand_rocks_02", "0.18" },
        };
        foreach (var set in sets)
        {
            var path = outDir + "/" + set[0] + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null || lit == null) continue;
            var normalPath = art + set[1] + "_nor_gl_1k.jpg";
            var importer = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            var material = new Material(lit);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(art + set[1] + "_diff_1k.jpg"));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Smoothness", float.Parse(set[2], System.Globalization.CultureInfo.InvariantCulture));
            AssetDatabase.CreateAsset(material, path);
        }

        var skyPath = outDir + "/Sky.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(skyPath) == null)
        {
            var hdr = art + "sky_kloofendal_1k.hdr";
            var skyImporter = AssetImporter.GetAtPath(hdr) as TextureImporter;
            if (skyImporter != null && skyImporter.textureShape != TextureImporterShape.TextureCube)
            {
                skyImporter.textureShape = TextureImporterShape.TextureCube;
                skyImporter.SaveAndReimport();
            }

            var skyShader = Shader.Find("Skybox/Cubemap");
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(hdr);
            if (skyShader != null && cube != null)
            {
                var sky = new Material(skyShader);
                sky.SetTexture("_Tex", cube);
                AssetDatabase.CreateAsset(sky, skyPath);
            }
        }

        AssetDatabase.SaveAssets();
    }

    [MenuItem("Domino Rush/Build Windows Player")]
    public static void BuildWindowsPlayer()
    {
        EnsureMainScene();
        ApplyAppIcon(NamedBuildTarget.Standalone);
        EnsureRealMaterials();
        var output = Path.Combine(RepoRoot(), "Builds", "Windows", "DominoRushTumble.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var options = new BuildPlayerOptions
        {
            scenes = BuildScenes(),
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException("Windows build failed: " + report.summary.result);
        }

        Debug.Log("GameLauncher: Windows build OK -> " + output + " size=" + report.summary.totalSize);
    }

    [MenuItem("Domino Rush/Build Android ARM64")]
    public static void BuildAndroidArm64()
    {
        EnsureMainScene();
        var output = Path.Combine(RepoRoot(), "Builds", "Android", "DominoRushTumble-arm64.apk");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                throw new InvalidOperationException("Could not switch active build target to Android");
            }
        }

        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.useCustomKeystore = false;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        ApplyAppIcon(NamedBuildTarget.Android);
        EnsureRealMaterials();

        var options = new BuildPlayerOptions
        {
            scenes = BuildScenes(),
            locationPathName = output,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException("Android build failed: " + report.summary.result);
        }

        Debug.Log("GameLauncher: Android ARM64 build OK -> " + output + " size=" + report.summary.totalSize);
    }

    private static void EnsureMainScene()
    {
        if (!File.Exists(MainScenePath)) CreateMainScene();
    }

    private static string[] BuildScenes()
    {
        return File.Exists(MainScenePath)
            ? new[] { MainScenePath, "Assets/Scenes/SampleScene.unity" }
            : new[] { "Assets/Scenes/SampleScene.unity" };
    }

    private static string RepoRoot()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
    }
}
