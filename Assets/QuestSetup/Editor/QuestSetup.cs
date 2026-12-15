#if UNITY_EDITOR
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

/// <summary>
/// Configure le projet pour le Meta Quest 3 (OpenXR + Meta Quest Support, Meta XR Audio),
/// crée la scène VRStudy et compile l'APK. Utilisable depuis le menu ou en ligne de commande :
///   Unity.exe -batchmode -quit -projectPath ... -executeMethod QuestSetup.Configure
///   Unity.exe -batchmode -quit -projectPath ... -executeMethod QuestSetup.Build
/// </summary>
public static class QuestSetup
{
    const string ScenePath = "Assets/Scenes/VRStudy.unity";
    const string MaterialPath = "Assets/VRStudyLit.mat";
    public const string ApkPath = "../build/VRStudy.apk";

    [MenuItem("VR Study/Quest : configurer le projet")]
    public static void Configure()
    {
        ConfigurePlayer();
        ConfigureXR();
        ConfigureAudio();
        ConfigureShaders();
        CreateScene();
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestSetup] Configuration terminée.");
    }

    static void ConfigurePlayer()
    {
        PlayerSettings.companyName = "PhD";
        PlayerSettings.productName = "VRStudy";
        var android = NamedBuildTarget.Android;
        PlayerSettings.SetApplicationIdentifier(android, "fr.phd.vrstudy");
        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.Android.forceInternetPermission = true;    // vibration UdpToPc
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.bundleVersion = "1.2-assis";
        PlayerSettings.Android.bundleVersionCode = 2;
        // Input System + ancien Input Manager (StudyInput sait lire les deux)
        var ps = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
        var ih = ps.FindProperty("activeInputHandler");
        if (ih != null) { ih.intValue = 2; ps.ApplyModifiedPropertiesWithoutUndo(); }
    }

    static void ConfigureXR()
    {
        EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
        if (perTarget == null)
        {
            Directory.CreateDirectory("Assets/XR");
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
        }
        foreach (var group in new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone })
        {
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            var gs = perTarget.SettingsForBuildTarget(group);
            gs.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(gs.Manager, typeof(OpenXRLoader).FullName, group);
            EditorUtility.SetDirty(gs);
            EditorUtility.SetDirty(gs.Manager);
        }
        EditorUtility.SetDirty(perTarget);

        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        foreach (var f in settings.GetFeatures())
        {
            string n = f.GetType().Name;
            if (n == "MetaQuestFeature" || n == "OculusTouchControllerProfile" || n == "MetaQuestTouchPlusControllerProfile")
            {
                f.enabled = true;
                Debug.Log("[QuestSetup] OpenXR : " + n + " activé");
            }
        }
        EditorUtility.SetDirty(settings);

        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);   // casque en Link depuis l'éditeur
        var pc = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
        foreach (var f in pc.GetFeatures())
            if (f.GetType().Name == "OculusTouchControllerProfile" || f.GetType().Name == "MetaQuestTouchPlusControllerProfile") f.enabled = true;
        EditorUtility.SetDirty(pc);
    }

    static void ConfigureAudio()
    {
        string[] names = AudioSettings.GetSpatializerPluginNames();
        string meta = names.FirstOrDefault(s => s.Contains("Meta")) ?? names.FirstOrDefault(s => s.Contains("Oculus"));
        Debug.Log("[QuestSetup] Spatialiseurs disponibles : " + string.Join(", ", names));
        if (meta == null) { Debug.LogError("[QuestSetup] Spatialiseur Meta XR Audio introuvable : son devant = son derrière !"); return; }
        var am = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
        am.FindProperty("m_SpatializerPlugin").stringValue = meta;
        var sr = am.FindProperty("m_SampleRate");
        if (sr != null) sr.intValue = 48000;
        am.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log("[QuestSetup] Spatialiseur : " + meta);
    }

    static void ConfigureShaders()
    {
        var gs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
        var arr = gs.FindProperty("m_AlwaysIncludedShaders");
        foreach (var name in new[] { "Standard", "Skybox/Procedural", "Legacy Shaders/Particles/Alpha Blended", "Legacy Shaders/Particles/Additive" })
        {
            var sh = Shader.Find(name);
            if (sh == null) continue;
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
            if (has) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }
        gs.ApplyModifiedPropertiesWithoutUndo();

        // anticrénelage 4x et filtrage anisotrope : arêtes des tours nettes dans le casque
        int cur = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.pixelLightCount = 1;
            QualitySettings.shadows = ShadowQuality.Disable;
        }
        QualitySettings.SetQualityLevel(cur, false);
    }

    static void CreateScene()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var originGo = new GameObject("XR Origin");
        var offset = new GameObject("Camera Offset");
        offset.transform.SetParent(originGo.transform, false);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.transform.SetParent(offset.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 6000f;
        cam.clearFlags = CameraClearFlags.Skybox;
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<VRStudy.HeadPoseDriver>();   // suivi de la tête par l'API XR (indépendant de l'Input System)

        var origin = originGo.AddComponent<XROrigin>();
        origin.Origin = originGo;
        origin.CameraFloorOffsetObject = offset;
        origin.Camera = cam;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

        var study = new GameObject("VRStudy");
        var session = study.AddComponent<VRStudy.StudySession>();
        var env = study.AddComponent<VRStudy.EnvironmentBuilder>();
        session.templateMaterial = mat;

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        // salle blanche : construite ici et éclairage précalculé (lightmaps, AO, reflets)
        NeutralRoomBake.BakeInto(env, mat);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    [MenuItem("VR Study/Quest : compiler l'APK")]
    /// <summary>
    /// APK installable à côté de la version principale : -executeMethod QuestSetup.BuildVariant -vrstudySuffix verre
    /// -> paquet fr.phd.vrstudy.verre, nom « VRStudy verre » (réglages du projet remis ensuite).
    /// </summary>
    public static void BuildVariant()
    {
        string suffix = "verre";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-vrstudySuffix") suffix = args[i + 1];
        var android = NamedBuildTarget.Android;
        string oldId = PlayerSettings.GetApplicationIdentifier(android), oldName = PlayerSettings.productName;
        PlayerSettings.SetApplicationIdentifier(android, "fr.phd.vrstudy." + suffix);
        PlayerSettings.productName = "VRStudy " + suffix;
        bool batch = Application.isBatchMode;
        try
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.GetFullPath($"../build/VRStudy_{suffix}.apk"),
                target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None
            });
            Debug.Log($"[QuestSetup] Build variante {suffix} : {report.summary.result} -> {report.summary.outputPath}");
            if (batch) { PlayerSettings.SetApplicationIdentifier(android, oldId); PlayerSettings.productName = oldName; EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1); }
        }
        finally { PlayerSettings.SetApplicationIdentifier(android, oldId); PlayerSettings.productName = oldName; }
    }

    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ApkPath)));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.GetFullPath(ApkPath),
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        });
        Debug.Log($"[QuestSetup] Build : {report.summary.result}, {report.summary.totalErrors} erreurs, {report.summary.totalSize / 1e6:0.0} Mo -> {report.summary.outputPath}");
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
#endif
