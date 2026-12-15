#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Vérifie que le spatialiseur (Meta XR Audio, HRTF) traite vraiment le son du stimulus.
/// Entre en mode Play, place VRStudy.HrtfProbe sur l'auditeur : bruit blanc à 1,5 m devant, derrière, à gauche,
/// à droite et à ±30° / ±150°, avec puis sans spatialiseur ; la sortie du mixeur (après HRTF) est enregistrée dans
/// Logs/hrtf_check.wav + hrtf_check.csv, puis AudioReport.Run écrit Logs/audio_report.txt.
///   Unity.exe -projectPath ... -executeMethod HrtfCheck.Run   (éditeur avec fenêtre : il faut une sortie audio ;
///   le test dure ~25 s puis l'éditeur se ferme)
/// Si le HRTF est actif, devant et derrière ont des spectres différents (le pavillon atténue les aigus venant de
/// l'arrière) ; sans spatialiseur, devant = derrière.
/// </summary>
[InitializeOnLoad]
public static class HrtfCheck
{
    const string Key = "VRStudy.HrtfCheck.Pending", ExitKey = "VRStudy.HrtfCheck.Exit";
    static HrtfCheck() { EditorApplication.playModeStateChanged += OnPlayMode; }

    /// <summary>Ligne de commande : ferme l'éditeur à la fin.</summary>
    public static void Run() { EditorPrefs.SetBool(ExitKey, true); Start(); }

    [MenuItem("VR Study/Vérifier le HRTF (enregistrement)")]
    public static void Start()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorPrefs.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayMode(PlayModeStateChange s)
    {
        if (s != PlayModeStateChange.EnteredPlayMode || !EditorPrefs.GetBool(Key, false)) return;
        EditorPrefs.DeleteKey(Key);
        new GameObject("HrtfProbe").AddComponent<VRStudy.HrtfProbe>();
        double deadline = EditorApplication.timeSinceStartup + 120;
        EditorApplication.CallbackFunction poll = null;
        poll = () =>
        {
            bool timeout = EditorApplication.timeSinceStartup > deadline;
            if (!VRStudy.HrtfProbe.Done && !timeout) return;
            EditorApplication.update -= poll;
            if (VRStudy.HrtfProbe.Done)
            {
                string dir = Path.GetFullPath("Logs");
                Directory.CreateDirectory(dir);
                WriteWav(Path.Combine(dir, "hrtf_check.wav"), VRStudy.HrtfProbe.Recording, VRStudy.HrtfProbe.Channels, VRStudy.HrtfProbe.Rate);
                File.WriteAllText(Path.Combine(dir, "hrtf_check.csv"), VRStudy.HrtfProbe.Csv);
                Debug.Log("[HrtfCheck] enregistrement écrit dans " + dir);
                try { AudioReport.Run(); } catch (System.Exception e) { Debug.LogError("[HrtfCheck] rapport : " + e); }
            }
            else Debug.LogError("[HrtfCheck] délai dépassé : aucune sortie audio ?");
            bool exit = EditorPrefs.GetBool(ExitKey, false);
            EditorPrefs.DeleteKey(ExitKey);
            EditorApplication.ExitPlaymode();
            if (exit) EditorApplication.Exit(VRStudy.HrtfProbe.Done ? 0 : 3);
        };
        EditorApplication.update += poll;
    }

    public static void WriteWav(string path, float[] d, int ch, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = d.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in d) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
#endif
