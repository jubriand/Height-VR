#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Salle blanche « qualité jeu » pour le Quest : la salle est construite dans l'éditeur puis son éclairage
/// est précalculé (lightmaps) : deux lumières surfaciques au plafond, 3 rebonds de lumière, occlusion
/// ambiante, ombres douces, sonde de reflets en projection de boîte et sondes de lumière pour les objets
/// mobiles (manettes). Au casque, cela ne coûte presque rien (une texture de plus par objet).
/// </summary>
public static class NeutralRoomBake
{
    const string Dir = "Assets/QuestSetup/Baked";

    public static void BakeInto(VRStudy.EnvironmentBuilder env, Material template)
    {
        if (env.bakedNeutralRoom != null) Object.DestroyImmediate(env.bakedNeutralRoom);
        if (AssetDatabase.IsValidFolder(Dir)) AssetDatabase.DeleteAsset(Dir);
        AssetDatabase.CreateFolder("Assets/QuestSetup", "Baked");

        // 1) construction de la salle (même code qu'à l'exécution)
        var prevMode = env.mode;
        env.templateMaterial = template;
        env.mode = VRStudy.EnvironmentMode.NeutralRoom;
        env.bakeBuild = true;
        env.Build();
        env.bakeBuild = false;
        var room = env.WorldRoot.gameObject;
        room.name = "BakedNeutralRoom";
        // la lumière directionnelle créée par Build n'est pas utilisée pour le précalcul
        foreach (var l in room.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);

        // 2) objets statiques pour l'éclairage global, UV de lightmap, ombres, matières enregistrées
        var matCache = new Dictionary<Material, Material>();
        int k = 0;
        foreach (var mr in room.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr.GetComponent<TextMesh>() != null) continue;
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mesh = Object.Instantiate(mf.sharedMesh);
            Unwrapping.GenerateSecondaryUVSet(mesh);
            AssetDatabase.CreateAsset(mesh, $"{Dir}/mesh_{k++:000}.asset");
            mf.sharedMesh = mesh;
            mr.shadowCastingMode = ShadowCastingMode.TwoSided;
            mr.receiveShadows = true;
            mr.receiveGI = ReceiveGI.Lightmaps;
            // pas de « Batching Static » : la salle doit pouvoir être recentrée sur le participant
            GameObjectUtility.SetStaticEditorFlags(mr.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Persist(mats[i], matCache);
            mr.sharedMaterials = mats;
        }

        // 3) lumières surfaciques au droit des pavés lumineux
        var panels = new List<Transform>();
        foreach (var t in room.GetComponentsInChildren<Transform>(true)) if (t.name == "LightPanel") panels.Add(t);
        foreach (var t in panels)
        {
            var go = new GameObject("AreaLight");
            go.transform.SetParent(room.transform, false);
            go.transform.position = t.position + Vector3.down * 0.01f;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var l = go.AddComponent<Light>();
            l.type = LightType.Rectangle;
            l.areaSize = new Vector2(0.6f, 1.2f);
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.color = new Color(1f, 0.96f, 0.91f);   // blanc neutre légèrement chaud (~4000 K)
            l.intensity = 4.6f;
            l.shadows = LightShadows.Soft;
        }

        // 4) sonde de reflets (projection de boîte) et sondes de lumière pour les objets mobiles
        var rp = new GameObject("ReflectionProbe").AddComponent<ReflectionProbe>();
        rp.transform.SetParent(room.transform, false);
        rp.transform.localPosition = new Vector3(0, 1.3f, 0);
        rp.mode = ReflectionProbeMode.Baked;
        rp.boxProjection = true;
        rp.size = new Vector3(5f, 3f, 5f);
        rp.center = new Vector3(0, 0.2f, 0);
        rp.resolution = 128;
        var probes = new List<Vector3>();
        for (float x = -2f; x <= 2.01f; x += 1f)
        for (float z = -2f; z <= 2.01f; z += 1f)
        foreach (float y in new[] { 0.3f, 1.1f, 1.8f, 2.6f })
            probes.Add(new Vector3(x, y, z));
        var lpg = new GameObject("LightProbes").AddComponent<LightProbeGroup>();
        lpg.transform.SetParent(room.transform, false);
        lpg.probePositions = probes.ToArray();

        // 5) réglages : ciel « fin de journée » pour les reflets par défaut (utilisés dans la scène en hauteur),
        //    lumière ambiante neutre pour la salle, précalcul CPU de bonne qualité
        var skyMat = new Material(Shader.Find("Skybox/Procedural"));
        skyMat.SetFloat("_AtmosphereThickness", 1.6f);
        skyMat.SetFloat("_Exposure", 1.15f);
        skyMat.SetColor("_SkyTint", new Color(0.62f, 0.55f, 0.46f));
        skyMat.SetColor("_GroundColor", new Color(0.42f, 0.36f, 0.30f));
        AssetDatabase.CreateAsset(skyMat, $"{Dir}/Sky.mat");
        RenderSettings.skybox = skyMat;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.40f, 0.40f, 0.40f);
        RenderSettings.fog = false;

        var ls = new LightingSettings
        {
            lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
            bakedGI = true,
            realtimeGI = false,
            lightmapResolution = 48f,
            lightmapPadding = 4,
            lightmapMaxSize = 1024,
            directSampleCount = 64,
            indirectSampleCount = 1024,
            environmentSampleCount = 128,
            maxBounces = 3,
            ao = true,
            aoMaxDistance = 0.5f,
            aoExponentDirect = 0.2f,
            aoExponentIndirect = 1.0f,
            directionalityMode = LightmapsMode.NonDirectional,
            lightmapCompression = LightmapCompression.HighQuality,
            filteringMode = LightingSettings.FilterMode.Advanced,
            denoiserTypeDirect = LightingSettings.DenoiserType.OpenImage,
            denoiserTypeIndirect = LightingSettings.DenoiserType.OpenImage,
            denoiserTypeAO = LightingSettings.DenoiserType.OpenImage,
            filterTypeDirect = LightingSettings.FilterType.Gaussian,
            filterTypeIndirect = LightingSettings.FilterType.Gaussian,
            filterTypeAO = LightingSettings.FilterType.Gaussian,
            mixedBakeMode = MixedLightingMode.IndirectOnly,
        };
        AssetDatabase.CreateAsset(ls, $"{Dir}/NeutralRoom.lighting");
        Lightmapping.lightingSettings = ls;

        room.SetActive(true);
        bool ok = Lightmapping.Bake();
        Debug.Log($"[NeutralRoomBake] Précalcul {(ok ? "réussi" : "ÉCHEC")} : {LightmapSettings.lightmaps.Length} lightmap(s), {panels.Count} lumière(s) surfacique(s), {probes.Count} sondes");

        env.bakedNeutralRoom = room;
        env.mode = prevMode;
        // à l'ouverture, StudySession reconstruit l'environnement choisi ; la salle précalculée reste cachée
        // jusqu'à ce qu'on bascule en mode « salle blanche »
        room.SetActive(false);
        typeof(VRStudy.EnvironmentBuilder).GetProperty("WorldRoot").SetValue(env, null);
        EditorUtility.SetDirty(env);
    }

    static Material Persist(Material m, Dictionary<Material, Material> cache)
    {
        if (m == null || AssetDatabase.Contains(m)) return m;
        if (cache.TryGetValue(m, out var done)) return done;
        foreach (var prop in new[] { "_MainTex", "_MetallicGlossMap", "_EmissionMap", "_BumpMap" })
        {
            if (!m.HasProperty(prop)) continue;
            var tex = m.GetTexture(prop) as Texture2D;
            if (tex == null || AssetDatabase.Contains(tex)) continue;
            AssetDatabase.CreateAsset(tex, $"{Dir}/tex_{cache.Count}_{prop.Trim('_')}.asset");
        }
        AssetDatabase.CreateAsset(m, $"{Dir}/mat_{cache.Count:000}.mat");
        cache[m] = m;
        return m;
    }
}
#endif
