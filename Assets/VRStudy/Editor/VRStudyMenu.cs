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
