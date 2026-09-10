using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

/// <summary>
/// One-click Editor setup that configures this project to build/run on the Meta Quest 3S.
/// Safe to run multiple times (checks before changing anything, logs every action).
/// See the plan at .claude/plans (or ask Claude) for the full rationale.
/// </summary>
public static class Quest3SBuildSetup
{
    private const string LogPrefix = "[Quest Setup] ";

    // Chosen with the user: Android application id and the demo scene that matches
    // the "Touch Plus controllers" interaction mode they picked.
    private const string QuestPackageId = "com.tcc.questtest";
    private const string DemoScenePath = "Assets/Samples/XR Interaction Toolkit/3.3.2/Starter Assets/DemoScene.unity";

    [MenuItem("Quest 3S Setup/Configure Project for Quest 3S")]
    public static void ConfigureForQuest3S()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling)
        {
            EditorUtility.DisplayDialog("Quest 3S Setup",
                "Please exit Play mode and wait for scripts to finish compiling, then try again.", "OK");
            return;
        }

        try
        {
            ConfigurePlayerSettings();
            ConfigureXRPluginManagement();
            ConfigureOpenXRFeatures();
            ConfigureBuildScenes();

            AssetDatabase.SaveAssets();
            Debug.Log(LogPrefix + "All Android/XR project settings applied and saved.");

            OfferPlatformSwitch();

            EditorUtility.DisplayDialog("Quest 3S Setup",
                "Done. Check the Console for a full log of what changed.\n\n" +
                "Next: Edit > Project Settings > XR Plug-in Management (Android tab) to double-check, " +
                "then File > Build Profiles > Android > Build And Run.", "OK");
        }
        catch (System.Exception e)
        {
            Debug.LogError(LogPrefix + "Setup failed: " + e);
            EditorUtility.DisplayDialog("Quest 3S Setup - Error",
                "Something went wrong. Check the Console for the full error, fix it, and run this again.\n\n" + e.Message,
                "OK");
        }
    }

    [MenuItem("Quest 3S Setup/Log Current XR Configuration (read-only)")]
    public static void LogCurrentConfiguration()
    {
        Debug.Log(LogPrefix + "--- Current configuration ---");
        Debug.Log(LogPrefix + $"Active build target: {EditorUserBuildSettings.activeBuildTarget}");
        Debug.Log(LogPrefix + $"Android application id: {PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)}");
        Debug.Log(LogPrefix + $"Android min SDK: {PlayerSettings.Android.minSdkVersion}");
        Debug.Log(LogPrefix + $"Android target architectures: {PlayerSettings.Android.targetArchitectures}");
        Debug.Log(LogPrefix + $"Android scripting backend: {PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)}");
        Debug.Log(LogPrefix + $"Color space: {PlayerSettings.colorSpace}");
        Debug.Log(LogPrefix + $"Android graphics APIs: {string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))}");

        if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                out XRGeneralSettingsPerBuildTarget xrGeneralSettingsPerBuildTarget) &&
            xrGeneralSettingsPerBuildTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
        {
            var androidXRSettings = xrGeneralSettingsPerBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            var loaders = androidXRSettings.Manager != null
                ? string.Join(", ", androidXRSettings.Manager.activeLoaders.Select(l => l.name))
                : "(no manager)";
            Debug.Log(LogPrefix + $"Android XR loaders assigned: {loaders}");
        }
        else
        {
            Debug.Log(LogPrefix + "Android XR loaders assigned: none (XR Plug-in Management has no Android entry yet)");
        }

        var androidOpenXR = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (androidOpenXR != null)
        {
            LogFeatureState(androidOpenXR.GetFeature<MetaQuestFeature>(), "Meta Quest Support");
            LogFeatureState(androidOpenXR.GetFeature<MetaQuestTouchPlusControllerProfile>(), "Meta Quest Touch Plus Controller Profile");
            LogFeatureState(androidOpenXR.GetFeature<OculusTouchControllerProfile>(), "Oculus Touch Controller Profile");
        }

        Debug.Log(LogPrefix + $"Build Settings scenes: {string.Join(", ", EditorBuildSettings.scenes.Select(s => s.path))}");
        Debug.Log(LogPrefix + "--- End of configuration ---");
    }

    private static void LogFeatureState(OpenXRFeature feature, string label)
    {
        Debug.Log(LogPrefix + $"OpenXR feature '{label}': " + (feature == null ? "NOT FOUND" : feature.enabled ? "enabled" : "disabled"));
    }

    private static void ConfigurePlayerSettings()
    {
        var androidTarget = NamedBuildTarget.Android;

        if (PlayerSettings.GetApplicationIdentifier(androidTarget) != QuestPackageId)
        {
            PlayerSettings.SetApplicationIdentifier(androidTarget, QuestPackageId);
            Debug.Log(LogPrefix + $"Set Android application id to '{QuestPackageId}'.");
        }
        else
        {
            Debug.Log(LogPrefix + "Android application id already correct — skipping.");
        }

        if (PlayerSettings.Android.minSdkVersion != AndroidSdkVersions.AndroidApiLevel29)
        {
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            Debug.Log(LogPrefix + "Set Android Minimum API Level to 29 (Android 10).");
        }
        else
        {
            Debug.Log(LogPrefix + "Android Minimum API Level already correct — skipping.");
        }

        if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
        {
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            Debug.Log(LogPrefix + "Set Android target architecture to ARM64.");
        }
        else
        {
            Debug.Log(LogPrefix + "Android target architecture already ARM64 — skipping.");
        }

        if (PlayerSettings.GetScriptingBackend(androidTarget) != ScriptingImplementation.IL2CPP)
        {
            PlayerSettings.SetScriptingBackend(androidTarget, ScriptingImplementation.IL2CPP);
            Debug.Log(LogPrefix + "Set Android scripting backend to IL2CPP.");
        }
        else
        {
            Debug.Log(LogPrefix + "Android scripting backend already IL2CPP — skipping.");
        }

        if (PlayerSettings.colorSpace != ColorSpace.Linear)
        {
            Debug.LogWarning(LogPrefix + "Color space is not Linear — leaving as-is, please verify manually in Player Settings.");
        }
        else
        {
            Debug.Log(LogPrefix + "Color space already Linear — skipping.");
        }

        Debug.Log(LogPrefix + $"Android graphics APIs left untouched: {string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))}");
    }

    private static void ConfigureXRPluginManagement()
    {
        if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                out XRGeneralSettingsPerBuildTarget xrGeneralSettingsPerBuildTarget))
        {
            Debug.LogError(LogPrefix + "Could not find XRGeneralSettingsPerBuildTarget config object — is XR Plug-in Management installed?");
            return;
        }

        const BuildTargetGroup androidGroup = BuildTargetGroup.Android;

        if (!xrGeneralSettingsPerBuildTarget.HasSettingsForBuildTarget(androidGroup))
        {
            xrGeneralSettingsPerBuildTarget.CreateDefaultSettingsForBuildTarget(androidGroup);
            Debug.Log(LogPrefix + "Created XR General Settings entry for Android.");
        }

        var androidXRSettings = xrGeneralSettingsPerBuildTarget.SettingsForBuildTarget(androidGroup);

        if (androidXRSettings.Manager == null)
        {
            xrGeneralSettingsPerBuildTarget.CreateDefaultManagerSettingsForBuildTarget(androidGroup);
            Debug.Log(LogPrefix + "Created XR Manager Settings for Android.");
        }

        androidXRSettings.InitManagerOnStart = true;

        var androidManager = xrGeneralSettingsPerBuildTarget.ManagerSettingsForBuildTarget(androidGroup);
        bool alreadyAssigned = androidManager.activeLoaders.Any(l => l is OpenXRLoader);
        bool assigned = XRPackageMetadataStore.AssignLoader(androidManager, "UnityEngine.XR.OpenXR.OpenXRLoader", androidGroup);

        if (!alreadyAssigned && assigned)
            Debug.Log(LogPrefix + "Assigned OpenXR Loader to Android in XR Plug-in Management.");
        else if (alreadyAssigned)
            Debug.Log(LogPrefix + "OpenXR Loader already assigned for Android — skipping.");
        else
            Debug.LogError(LogPrefix + "Failed to assign OpenXR Loader for Android.");
    }

    private static void ConfigureOpenXRFeatures()
    {
        var androidOpenXR = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (androidOpenXR == null)
        {
            Debug.LogError(LogPrefix + "Could not find OpenXR settings for Android build target group.");
            return;
        }

        EnableFeature(androidOpenXR.GetFeature<MetaQuestFeature>(), "Meta Quest Support");
        EnableFeature(androidOpenXR.GetFeature<MetaQuestTouchPlusControllerProfile>(), "Meta Quest Touch Plus Controller Profile");
        EnableFeature(androidOpenXR.GetFeature<OculusTouchControllerProfile>(), "Oculus Touch Controller Profile (compat fallback)");

        EditorUtility.SetDirty(androidOpenXR);
    }

    private static void EnableFeature(OpenXRFeature feature, string label)
    {
        if (feature == null)
        {
            Debug.LogError(LogPrefix + $"OpenXR feature not found: {label}");
            return;
        }

        if (feature.enabled)
        {
            Debug.Log(LogPrefix + $"OpenXR feature '{label}' already enabled — skipping.");
            return;
        }

        feature.enabled = true;
        Debug.Log(LogPrefix + $"Enabled OpenXR feature: {label}");
    }

    private static void ConfigureBuildScenes()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == DemoScenePath))
        {
            Debug.Log(LogPrefix + "DemoScene already in Build Settings — skipping.");
            return;
        }

        scenes.Add(new EditorBuildSettingsScene(DemoScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log(LogPrefix + "Added DemoScene (Touch controller teleport/grab demo) to Build Settings.");
    }

    private static void OfferPlatformSwitch()
    {
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
        {
            Debug.Log(LogPrefix + "Active build target is already Android — skipping platform switch.");
            return;
        }

        bool proceed = EditorUtility.DisplayDialog(
            "Switch to Android?",
            "This will switch the active build target to Android. Unity may take several minutes to reimport assets/shaders for this target.\n\n" +
            "You can also skip this and switch later — Build And Run will do it automatically.",
            "Switch now", "Skip for now");

        if (proceed)
        {
            Debug.Log(LogPrefix + "Switching active build target to Android — this may take a while...");
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        }
        else
        {
            Debug.Log(LogPrefix + "Skipped platform switch — all other Android settings were still applied and saved.");
        }
    }
}
