#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace VRStudy.EditorTools
{
    public static class VRStudyMenu
    {
        [MenuItem("VR Study/Ajouter la session à la scène")]
        static void AddSession()
        {
            if (Object.FindObjectOfType<StudySession>() != null)
            {
                EditorUtility.DisplayDialog("VR Study", "Une StudySession existe déjà dans la scène.", "OK");
                return;
            }
            var go = new GameObject("VRStudy");
            go.AddComponent<StudySession>();
            go.AddComponent<EnvironmentBuilder>();
            Undo.RegisterCreatedObjectUndo(go, "Ajouter VRStudy");
            Selection.activeGameObject = go;
        }

        /// <summary>
        /// Variante Quest Link : l'application tourne sur le PC Windows 11 (son HRTF du casque, chaise vibrante
        /// sur une 2e sortie du PC, trigger BIOPAC par le boîtier MMBT-S). Voir docs/synchro_pc_link.md.
        /// </summary>
        [MenuItem("VR Study/Passer en mode PC (Quest Link + chaise + BIOPAC)")]
        static void SwitchToPcLink()
        {
            var standalone = UnityEditor.Build.NamedBuildTarget.Standalone;
            PlayerSettings.SetApiCompatibilityLevel(standalone, ApiCompatibilityLevel.NET_Unity_4_8);   // System.IO.Ports
            PlayerSettings.SetScriptingBackend(standalone, ScriptingImplementation.Mono2x);            // NAudio (COM)
            foreach (var s in Object.FindObjectsOfType<StudySession>())
            {
                Undo.RecordObject(s, "Mode PC Link");
                s.config.vibrationOutput = VibrationOutput.PcLink;
                EditorUtility.SetDirty(s);
            }
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            EditorUtility.DisplayDialog("VR Study",
                "Cible Windows 64 bits, Vibration Output = PcLink.\n\n" +
                "Avant de lancer : app Meta Quest Link active, sortie Windows par défaut = casque Link, " +
                "appli v3 fermée (port COM du boîtier MMBT-S), Vibration Clip renseigné dans StudySession.", "OK");
        }

        [MenuItem("VR Study/Ouvrir le dossier des données (éditeur)")]
        static void OpenData()
        {
            string p = System.IO.Path.Combine(Application.persistentDataPath, "VRStudy");
            System.IO.Directory.CreateDirectory(p);
            EditorUtility.RevealInFinder(p);
        }
    }
}
#endif
