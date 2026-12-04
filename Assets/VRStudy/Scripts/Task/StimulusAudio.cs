using System.Collections.Generic;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Son du stimulus de sursaut : bruit_blanc.wav, le son retenu à l'issue du pré-test
    /// (pretest_TNT/sons/bruit_blanc.wav, copié tel quel dans Resources/VRStudy/).
    /// 1000 ms, mono 16 bits 48 kHz, montée de 1 ms, crête -10,1 dBFS, LAFmax -17,4 dB FS(A).
    ///
    /// Le niveau au casque (cible : 90 dB(A) LAFmax) se règle par un gain en dB, un pour le son
    /// devant et un pour le son derrière (le filtrage HRTF ne donne pas le même niveau aux oreilles).
    /// Le gain est appliqué aux échantillons : il peut être positif tant que la crête reste sous
    /// -1 dBFS, soit jusqu'à +9,1 dB avec ce fichier. Au-delà, il est plafonné (et noté).
    /// </summary>
    public static class StimulusAudio
    {
        public const string ResourcePath = "VRStudy/bruit_blanc";
        public const float CeilingDbfs = -1f;

        static AudioClip baseClip;
        static float[] baseData;
        static float basePeak;
        static readonly Dictionary<int, AudioClip> cache = new Dictionary<int, AudioClip>();

        public static bool Available => Load();
        public static string ClipName => Load() ? baseClip.name : "missing";
        public static float BasePeakDbfs => Load() ? 20f * Mathf.Log10(Mathf.Max(basePeak, 1e-6f)) : 0f;
        /// <summary>Gain maximal (dB) avant que la crête dépasse CeilingDbfs.</summary>
        public static float MaxGainDb => CeilingDbfs - BasePeakDbfs;

        static bool Load()
        {
            if (baseData != null) return true;
            baseClip = Resources.Load<AudioClip>(ResourcePath);
            if (baseClip == null)
            {
                Debug.LogError("[VRStudy] Assets/VRStudy/Resources/" + ResourcePath + ".wav introuvable : le stimulus ne peut pas être joué.");
                return false;
            }
            if (baseClip.loadState != AudioDataLoadState.Loaded) baseClip.LoadAudioData();
            var d = new float[baseClip.samples * baseClip.channels];
            if (!baseClip.GetData(d, 0))
            {
                Debug.LogError("[VRStudy] Impossible de lire les échantillons de bruit_blanc.wav (Load Type doit être Decompress On Load).");
                return false;
            }
            baseData = d;
            basePeak = 0f;
            foreach (float v in d) basePeak = Mathf.Max(basePeak, Mathf.Abs(v));
            return true;
        }

        /// <summary>Bruit blanc avec un gain de gainDb (plafonné à MaxGainDb). Null si le fichier manque.</summary>
        public static AudioClip Scaled(float gainDb, out float appliedDb)
        {
            appliedDb = 0f;
            if (!Load()) return null;
            appliedDb = Mathf.Min(gainDb, MaxGainDb);
            int key = Mathf.RoundToInt(appliedDb * 100f);
            if (cache.TryGetValue(key, out var c) && c != null) return c;
            float g = Mathf.Pow(10f, appliedDb / 20f);
            var d = new float[baseData.Length];
            for (int i = 0; i < d.Length; i++) d[i] = baseData[i] * g;
            c = AudioClip.Create($"bruit_blanc_{appliedDb:+0.0;-0.0;0.0}dB", baseClip.samples, baseClip.channels, baseClip.frequency, false);
            c.SetData(d, 0);
            cache[key] = c;
            return c;
        }
    }
}
