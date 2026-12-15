#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Génère l'environnement « hauteur » dans une scène temporaire et enregistre des vues depuis la chaise
/// (PNG dans ../preview/). Sert à vérifier le rendu sans mettre le casque :
///   Unity.exe -batchmode -quit -projectPath ... -executeMethod ScenePreview.Render
/// </summary>
public static class ScenePreview
{
    static VRStudy.EnvironmentMode previewMode = VRStudy.EnvironmentMode.Height;
    static string previewDir = "../preview";
    static readonly (string name, Vector3 euler)[] GlassViews =
    {
        ("verre_1_face", new Vector3(12, 0, 0)),
        ("verre_2_plongee", new Vector3(70, 0, 0)),
        ("verre_3_sous_la_chaise", new Vector3(88, 0, 0)),
        ("verre_4_gauche_bas", new Vector3(55, -60, 0)),
        ("verre_5_planche", new Vector3(38, 175, 0)),
        ("verre_6_droite_bas", new Vector3(65, 70, 0)),
        // déplacement réel : yeux debout (1,62 m), le long du trajet
        ("marche_1_debout_chaise", new Vector3(60, 180, 0)),
        ("marche_2_sur_la_planche", new Vector3(62, 0, 0)),
        ("marche_3_depuis_le_toit", new Vector3(28, 0, 0)),
    };

    /// <summary>Variante « planche en verre » : mêmes réglages, vues vers le bas, dans ../preview/verre.</summary>
    [MenuItem("VR Study/Aperçu planche en verre (PNG)")]
    public static void RenderGlass()
    {
        previewMode = VRStudy.EnvironmentMode.HeightGlass; previewDir = "../preview/verre";
        try { Render(); } finally { previewMode = VRStudy.EnvironmentMode.Height; previewDir = "../preview"; }
    }

    [MenuItem("VR Study/Aperçu de l'environnement (PNG)")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.03f;
        cam.allowMSAA = true;

        var envGo = new GameObject("Env");
        var env = envGo.AddComponent<VRStudy.EnvironmentBuilder>();
        env.templateMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/VRStudyLit.mat");
        env.mode = previewMode;
        env.Build();
        var disp = new GameObject("TaskDisplay").AddComponent<VRStudy.TaskDisplay>();
        disp.Init(env.ScreenAnchor, env.screenSize);
        disp.Show("Participant  P001\n" + VRStudy.EnvironmentModes.Label(previewMode), 0.5f);
        disp.Hints(new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Up, "participant / mode"),
                   new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Redo, "clic : calibrer le son"),
                   new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Test, "tester son + vibration"),
                   new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Yes, "essai d'écoute devant / derrière"),
                   new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Next, "commencer"),
                   new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Recenter, "recentrer (assis bien droit)"));

        string dir = Path.GetFullPath(previewDir);
        Directory.CreateDirectory(dir);
        Vector3 eye = new Vector3(0, 1.2f, env.chairZ);
        // manettes « tenues en main » (même modèle que celui suivi au casque) pour vérifier leur aspect
        foreach (var (hand, x) in new[] { (VRStudy.ControllerHand.Left, -0.17f), (VRStudy.ControllerHand.Right, 0.17f) })
        {
            var cm = VRStudy.ControllerModel.Create(hand, null, "PreviewController" + hand);
            cm.transform.position = eye + new Vector3(x, -0.38f, 0.30f);
            cm.transform.rotation = Quaternion.Euler(15f, -x * 60f, 0);
        }
        var views = previewMode == VRStudy.EnvironmentMode.HeightGlass ? GlassViews : new (string name, Vector3 euler)[]
        {
            ("1_face", new Vector3(12, 0, 0)),
            ("2_plongee", new Vector3(70, 0, 0)),
            ("3_gauche_bas", new Vector3(40, -70, 0)),
            ("4_droite", new Vector3(20, 80, 0)),
            ("5_derriere_haut", new Vector3(-25, 170, 0)),
            ("6_planche", new Vector3(38, 175, 0)),
            ("7_horizon", new Vector3(-2, 60, 0)),
            ("8_manettes", new Vector3(48, 0, 0)),
            ("9_rue_droite", new Vector3(58, 38, 0)),
            ("10_rue_gauche", new Vector3(58, -38, 0)),
            ("11_pied", new Vector3(86, 0, 0)),
            ("12_pied_zoom", new Vector3(87, 0, 0)),
            ("13_voisines", new Vector3(5, 0, 0)),
            
            ("14_laveurs_diag", new Vector3(45, 40, 0)),
            ("16_laveurs_zoom", new Vector3(60, 40, 0)),
        };
        var rt = new RenderTexture(1600, 1200, 24) { antiAliasing = 4 };
        var tex = new Texture2D(1600, 1200, TextureFormat.RGB24, false);
        foreach (var v in views)
        {
            // vues du pied de la tour : penché au-dessus du bord avant de la plateforme (zoom : détail du parvis)
            bool foot = v.name.StartsWith("11") || v.name.StartsWith("12");
            cam.fieldOfView = v.name.StartsWith("16") ? 22f : v.name.StartsWith("12") ? 14f : v.name.StartsWith("13") ? 110f : 90f;
            Vector3 at = foot ? eye + new Vector3(0, -0.2f, 1.35f) : eye;
            if (v.name.StartsWith("marche"))   // debout sur la plateforme, au milieu de la planche, au bord du toit
                at = new Vector3(0, 1.62f, v.name.StartsWith("marche_1") ? -0.45f : v.name.StartsWith("marche_2") ? -env.platformLength / 2f - env.platformGap / 2f : -env.platformLength / 2f - env.platformGap - 0.5f);
            camGo.transform.SetPositionAndRotation(at, Quaternion.Euler(v.euler));
            foreach (var d in Object.FindObjectsOfType<VRStudy.CloudDrift>()) d.Apply(cam, 0f);
            foreach (var b in Object.FindObjectsOfType<VRStudy.AxisBillboards>()) b.Apply(cam);
            foreach (var s in Object.FindObjectsOfType<VRStudy.SteamPlumes>()) s.Apply(cam, 0f);
            foreach (var tr in Object.FindObjectsOfType<VRStudy.CarTraffic>()) tr.Draw(cam);
            foreach (var bd in Object.FindObjectsOfType<VRStudy.Birds>()) bd.Draw(cam);
            foreach (var cr in Object.FindObjectsOfType<VRStudy.RooftopCrane>()) cr.Tick(9f);
            foreach (var wc in Object.FindObjectsOfType<VRStudy.WindowCleaners>()) wc.Tick(40f);
            foreach (var cs in Object.FindObjectsOfType<VRStudy.ContactShadows>()) cs.Rebuild(true);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1600, 1200), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, v.name + ".png"), tex.EncodeToPNG());
        }
        RenderTexture.active = null;
        cam.targetTexture = null;
        Debug.Log("[ScenePreview] Vues enregistrées dans " + dir);
    }

    /// <summary>Vues de la salle blanche précalculée (scène VRStudy.unity), depuis la chaise.</summary>
    public static void RenderNeutral()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/VRStudy.unity", OpenSceneMode.Single);
        var env = Object.FindObjectOfType<VRStudy.EnvironmentBuilder>();
        env.mode = VRStudy.EnvironmentMode.NeutralRoom;
        env.Build();
        var cam = Camera.main;
        cam.fieldOfView = 90f;
        var hints = new GameObject("TaskDisplay").AddComponent<VRStudy.TaskDisplay>();
        hints.Init(env.ScreenAnchor, env.screenSize);
        hints.Show("Participant  P001\nPré-test (salle blanche)", 0.5f);
        hints.Hints(new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Up, "participant / mode"),
                    new VRStudy.ControllerHints.Hint(VRStudy.StudyAction.Next, "commencer"));
        string dir = Path.GetFullPath("../preview");
        Directory.CreateDirectory(dir);
        Vector3 eye = env.WorldRoot.TransformPoint(new Vector3(0, 1.2f, env.chairZ));
        var views = new (string name, Vector3 euler)[]
        {
            ("salle_1_face", new Vector3(14, 0, 0)),
            ("salle_2_gauche", new Vector3(5, -75, 0)),
            ("salle_3_derriere", new Vector3(5, 160, 0)),
            ("salle_4_plafond", new Vector3(-40, 30, 0)),
        };
        var rt = new RenderTexture(1600, 1200, 24) { antiAliasing = 4 };
        var tex = new Texture2D(1600, 1200, TextureFormat.RGB24, false);
        foreach (var v in views)
        {
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(v.euler));
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1600, 1200), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, v.name + ".png"), tex.EncodeToPNG());
        }
        RenderTexture.active = null;
        cam.targetTexture = null;
        Debug.Log("[ScenePreview] Salle blanche enregistrée dans " + dir);
    }
}
#endif
