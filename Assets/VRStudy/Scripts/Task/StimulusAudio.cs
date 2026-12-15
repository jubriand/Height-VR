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
    /// -1 dBFS. Au-delà, il est plafonné (et noté).
    ///
    /// Indice avant / arrière renforcé (option, cueDb > 0) : avec un HRTF générique (non mesuré sur la
    /// personne), 20 à 30 % des sons sont entendus du mauvais côté quand la tête ne bouge pas. On ajoute
    /// donc au bruit blanc, avant le HRTF, les « bandes directionnelles » de Blauert : l'oreille entend devant
    /// un son qui a plus d'énergie vers 4 kHz (et 500 Hz), derrière un son qui en a plus vers 1 kHz et
    /// 10-12 kHz. Devant : +cue à 4 kHz, +cue/2 à 500 Hz, -cue/2 à 1 kHz ; derrière : l'inverse
    /// (+cue à 1 kHz, +cue/2 à 11 kHz, -cue à 4 kHz). Le timbre diffère donc un peu plus entre devant
    /// et derrière : la calibration à 90 dB(A) doit être refaite pour chaque direction après un changement.
    /// </summary>
    public static class StimulusAudio
    {
        public const string ResourcePath = "VRStudy/bruit_blanc";
        public const float CeilingDbfs = -1f;

        static AudioClip baseClip;
        static float[] baseData;
        static float basePeak;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        public static bool Available => Load();
        public static string ClipName => Load() ? baseClip.name : "missing";
        public static float BasePeakDbfs => Load() ? 20f * Mathf.Log10(Mathf.Max(basePeak, 1e-6f)) : 0f;
        /// <summary>Gain maximal (dB) avant que la crête du fichier d'origine dépasse CeilingDbfs.</summary>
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
            basePeak = Peak(d);
            return true;
        }

        static float Peak(float[] d)
        {
            float p = 0f;
            foreach (float v in d) p = Mathf.Max(p, Mathf.Abs(v));
            return p;
        }

        /// <summary>Bruit blanc avec un gain de gainDb (plafonné). Null si le fichier manque. Sans indice avant / arrière.</summary>
        public static AudioClip Scaled(float gainDb, out float appliedDb) => Scaled(gainDb, false, 0f, out appliedDb);

        /// <summary>Bruit blanc filtré par les bandes directionnelles (cueDb, 0 = aucun) puis amplifié de gainDb.</summary>
        public static AudioClip Scaled(float gainDb, bool back, float cueDb, out float appliedDb)
        {
            appliedDb = 0f;
            if (!Load()) return null;
            float[] src = baseData;
            float peak = basePeak;
            if (cueDb > 0.01f)
            {
                src = DirectionalBands(baseData, baseClip.frequency, back, cueDb);
                peak = Peak(src);
            }
            float maxGain = CeilingDbfs - 20f * Mathf.Log10(Mathf.Max(peak, 1e-6f));
            appliedDb = Mathf.Min(gainDb, maxGain);
            string key = $"{Mathf.RoundToInt(appliedDb * 100f)}_{(cueDb > 0.01f ? (back ? "B" : "F") + Mathf.RoundToInt(cueDb * 10f) : "0")}";
            if (cache.TryGetValue(key, out var c) && c != null) return c;
            float g = Mathf.Pow(10f, appliedDb / 20f);
            var d = new float[src.Length];
            for (int i = 0; i < d.Length; i++) d[i] = src[i] * g;
            string cueName = cueDb > 0.01f ? $"_{(back ? "derriere" : "devant")}{cueDb:0}dB" : "";
            c = AudioClip.Create($"bruit_blanc{cueName}_{appliedDb:+0.0;-0.0;0.0}dB", baseClip.samples, baseClip.channels, baseClip.frequency, false);
            c.SetData(d, 0);
            cache[key] = c;
            return c;
        }

        /// <summary>Égaliseur en cloches (RBJ) : bandes directionnelles de Blauert pour devant ou derrière.</summary>
        public static float[] DirectionalBands(float[] x, int fs, bool back, float cueDb)
        {
            var bands = back
                ? new[] { (1000.0, cueDb), (11000.0, cueDb * 0.5f), (4000.0, -cueDb) }
                : new[] { (4000.0, cueDb), (500.0, cueDb * 0.5f), (1000.0, -cueDb * 0.5f) };
            var y = (float[])x.Clone();
            foreach (var (f, db) in bands)
            {
                double A = System.Math.Pow(10, db / 40.0), w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * 1.0);
                double c = System.Math.Cos(w), a0 = 1 + al / A;
                double b0 = (1 + al * A) / a0, b1 = -2 * c / a0, b2 = (1 - al * A) / a0, a1 = -2 * c / a0, a2 = (1 - al / A) / a0;
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (int i = 0; i < y.Length; i++)
                {
                    double xi = y[i], yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = xi; y2 = y1; y1 = yi;
                    y[i] = (float)yi;
                }
            }
            return y;
        }
    }
}
