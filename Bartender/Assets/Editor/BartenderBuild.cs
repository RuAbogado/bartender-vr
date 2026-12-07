using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Builds the Quest 3 APK from the command line or the Bartender menu.</summary>
public static class BartenderBuild
{
    const string OutputPath = "Builds/BartenderVR.apk";
    static readonly string[] Scenes = { "Assets/Scenes/BartenderKoreanBar.unity" };

    [MenuItem("Bartender/Generar APK para Quest 3")]
    public static void BuildAndroidFromMenu() => BuildAndroid();

    // Command line: -executeMethod BartenderBuild.BuildAndroidBatch
    public static void BuildAndroidBatch()
    {
        bool ok = BuildAndroid();
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static bool BuildAndroid()
    {
        PlayerSettings.companyName = "UTEZ";
        PlayerSettings.productName = "Bartender VR";
        PlayerSettings.bundleVersion = "1.3.0";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.utez.bartendervr");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;   // installed in Unity's bundled SDK
        PlayerSettings.colorSpace = ColorSpace.Linear;
        EnableQuestControllers();

        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
        var options = new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        Debug.Log($"Bartender build: {summary.result} - {summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errores, {summary.totalTime}");
        return summary.result == BuildResult.Succeeded;
    }

    // Feature types (by class name) that must be on for Android: without a controller interaction profile OpenXR
    // reports no controllers, so the hands never track on the Quest.
    static readonly string[] QuestFeatures =
    {
        "OculusTouchControllerProfile",          // Quest 2 / Pro controllers (and fallback)
        "MetaQuestTouchPlusControllerProfile",   // Quest 3 controllers
        "MetaQuestFeature",                      // Meta Quest support
    };

    [MenuItem("Bartender/Activar controles de Quest en OpenXR")]
    public static void EnableQuestControllers()
    {
        var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (settings == null) { Debug.LogError("Bartender: no hay configuración de OpenXR para Android."); return; }
        foreach (var feature in settings.GetFeatures())
        {
            if (feature == null || System.Array.IndexOf(QuestFeatures, feature.GetType().Name) < 0 || feature.enabled) continue;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            Debug.Log("Bartender: OpenXR Android activado: " + feature.GetType().Name);
        }
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
    }
}
