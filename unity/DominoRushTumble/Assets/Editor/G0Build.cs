using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class G0Build
{
    public static void BuildAndroidEmulatorX64()
    {
        BuildAndroid(AndroidArchitecture.X86_64, "C:/UnityWork/Builds/DominoRushTumble-x86_64.apk");
    }

    public static void BuildAndroidX64()
    {
        BuildAndroid(AndroidArchitecture.X86_64, "C:/UnityWork/Builds/DominoRushTumble-x86_64.apk");
    }

    public static void BuildAndroidArm64()
    {
        BuildAndroid(AndroidArchitecture.ARM64, "C:/UnityWork/Builds/DominoRushTumble-arm64.apk");
    }

    public static void BuildWindows()
    {
        EnsureMainScene();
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

        Debug.Log("G0Build: Windows build OK -> " + output + " size=" + report.summary.totalSize);
    }

    private static void EnsureMainScene()
    {
        if (!File.Exists("Assets/Scenes/TumbleKingdoms.unity")) GameLauncher.CreateMainScene();
    }

    private static string[] BuildScenes()
    {
        return File.Exists("Assets/Scenes/TumbleKingdoms.unity")
            ? new[] { "Assets/Scenes/TumbleKingdoms.unity", "Assets/Scenes/SampleScene.unity" }
            : new[] { "Assets/Scenes/SampleScene.unity" };
    }

    private static string RepoRoot()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
    }

    private static void BuildAndroid(AndroidArchitecture architecture, string output)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                throw new InvalidOperationException("Could not switch active build target to Android");
            }
        }

        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.targetArchitectures = architecture;
        PlayerSettings.Android.useCustomKeystore = false;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        Debug.Log("G0Build architecture=" + PlayerSettings.Android.targetArchitectures + " backend=" + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = output,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException("Android build failed: " + report.summary.result);
        }

        Debug.Log("G0Build OK " + architecture + " -> " + output + " size=" + report.summary.totalSize);
    }
}
