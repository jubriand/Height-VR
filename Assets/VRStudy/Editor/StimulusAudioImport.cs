#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace VRStudy.EditorTools
{
    /// <summary>
    /// Réglages d'import du bruit blanc (Assets/VRStudy/Resources/VRStudy/*.wav), identiques sur
    /// toutes les plateformes : PCM non compressé (aucune perte, niveau inchangé, pas de délai de
    /// décodage) et Decompress On Load (le script lit les échantillons pour appliquer le gain).
    /// </summary>
    class StimulusAudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Replace('\\', '/').Contains("VRStudy/Resources/VRStudy/")) return;
            var imp = (AudioImporter)assetImporter;
            imp.forceToMono = false;
            imp.loadInBackground = false;
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.PCM;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            imp.defaultSampleSettings = s;
            imp.ClearSampleSettingOverride("Android");
        }
    }
}
#endif
