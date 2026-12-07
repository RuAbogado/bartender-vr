using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Builds the Android APK from the command line or the Bartender menu.</summary>
public static class BartenderBuild
{
    const string OutputPath = "Builds/Bartender.apk";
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
        PlayerSettings.productName = "Bartender";
        PlayerSettings.bundleVersion = "1.3.0";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.utez.bartender");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;   // installed in Unity's bundled SDK
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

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

    // Command line: -executeMethod BartenderBuild.BuildWebGLBatch
    // Output goes to Builds/WebGL; it is served by the Caddy container in /web (Railway).
    public static void BuildWebGLBatch()
    {
        PlayerSettings.companyName = "UTEZ";
        PlayerSettings.productName = "Bartender";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;   // Caddy sends Content-Encoding: br
        PlayerSettings.WebGL.nameFilesAsHashes = true;        // safe to cache forever
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

        Directory.CreateDirectory("Builds/WebGL");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = "Builds/WebGL",
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        });
        var s = report.summary;
        Debug.Log($"Bartender WebGL build: {s.result} - {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errores, {s.totalTime}");
        EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }

    // Command line: -executeMethod BartenderBuild.BuildMacBatch
    public static void BuildMacBatch()
    {
        PlayerSettings.companyName = "UTEZ";
        PlayerSettings.productName = "Bartender";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        Directory.CreateDirectory("Builds/Mac");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = "Builds/Mac/Bartender.app",
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None,
        });
        Debug.Log($"Bartender Mac build: {report.summary.result}");
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
