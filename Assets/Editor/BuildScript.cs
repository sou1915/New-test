using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Dugout.Editor
{
    /// <summary>
    /// Android build entry points, callable from the Editor menu or from CI with
    /// <c>-executeMethod Dugout.Editor.BuildScript.BuildApk</c>.
    ///
    /// Settings are applied here rather than relied upon from ProjectSettings.asset so that a CI
    /// build cannot silently produce a differently configured binary from a local one.
    /// </summary>
    public static class BuildScript
    {
        private const string BootScene = "Assets/Scenes/Boot.unity";

        [MenuItem("Dugout/Build Android APK")]
        public static void BuildApk()
        {
            Build(false);
        }

        [MenuItem("Dugout/Build Android App Bundle")]
        public static void BuildAab()
        {
            Build(true);
        }

        private static void Build(bool appBundle)
        {
            ConfigureAndroidSettings(appBundle);

            string outputDirectory = ResolveOutputDirectory();
            Directory.CreateDirectory(outputDirectory);

            string extension = appBundle ? ".aab" : ".apk";
            string outputPath = Path.Combine(outputDirectory, "dugout" + extension);

            BuildPlayerOptions options = new BuildPlayerOptions();
            options.scenes = new[] { BootScene };
            options.locationPathName = outputPath;
            options.target = BuildTarget.Android;
            options.targetGroup = BuildTargetGroup.Android;
            options.options = ResolveBuildOptions();

            Debug.Log("Building Android " + (appBundle ? "app bundle" : "APK") + " to " + outputPath);

            BuildReport report = BuildPipeline.BuildPlayer(options);

            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log("Build succeeded: " + report.summary.totalSize + " bytes in "
                          + report.summary.totalTime);
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError("Build failed: " + report.summary.result
                               + " with " + report.summary.totalErrors + " error(s)");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Applies the Android configuration the project depends on. IL2CPP and ARM64 are not
        /// optional: Google Play requires a 64-bit binary, and Mono is not available for it.
        /// </summary>
        private static void ConfigureAndroidSettings(bool appBundle)
        {
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures =
                AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;

            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            EditorUserBuildSettings.buildAppBundle = appBundle;

            // Landscape only, either way round.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            // The game renders under the notch and handles the safe area itself in Theme.
            PlayerSettings.Android.renderOutsideSafeArea = true;

            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Medium);

            // ASTC is supported on effectively every device this game targets and is the right
            // default even though the match renderer is currently untextured.
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            string versionFromEnvironment = Environment.GetEnvironmentVariable("DUGOUT_VERSION");
            if (!string.IsNullOrEmpty(versionFromEnvironment))
            {
                PlayerSettings.bundleVersion = versionFromEnvironment;
            }

            string buildNumber = Environment.GetEnvironmentVariable("DUGOUT_BUILD_NUMBER");
            int parsed;
            if (!string.IsNullOrEmpty(buildNumber) && int.TryParse(buildNumber, out parsed))
            {
                PlayerSettings.Android.bundleVersionCode = parsed;
            }

            EnsureSceneRegistered();
        }

        /// <summary>
        /// Guarantees the boot scene is in the build settings. A fresh clone whose
        /// EditorBuildSettings did not survive would otherwise produce an APK that starts on an
        /// empty scene and does nothing.
        /// </summary>
        private static void EnsureSceneRegistered()
        {
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].path == BootScene && existing[i].enabled) return;
            }

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScene, true)
            };
        }

        private static BuildOptions ResolveBuildOptions()
        {
            BuildOptions options = BuildOptions.None;

            if (Environment.GetEnvironmentVariable("DUGOUT_DEVELOPMENT_BUILD") == "1")
            {
                options |= BuildOptions.Development;
                options |= BuildOptions.AllowDebugging;
            }

            return options;
        }

        private static string ResolveOutputDirectory()
        {
            string fromEnvironment = Environment.GetEnvironmentVariable("DUGOUT_BUILD_PATH");
            if (!string.IsNullOrEmpty(fromEnvironment)) return fromEnvironment;
            return Path.Combine(Directory.GetCurrentDirectory(), "build");
        }
    }
}
