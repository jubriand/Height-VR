using System.Threading.Tasks;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ambiance de hauteur : rumeur de ville étouffée, vent en rafales avec un léger sifflement,
    /// klaxons lointains avec écho sur les façades et une sirène très loin. Le son est calculé une fois
    /// au démarrage (boucle stéréo de 75 s, fondu enchaîné aux bords) puis joué comme un clip ordinaire,
    /// par le même chemin que le bruit blanc du stimulus, qui lui est bien entendu sur le Quest.
    ///
    /// Pourquoi pas OnAudioFilterRead (ancienne version) : la synthèse temps réel dépend du
    /// thread audio et d'un clip vide ; un clip pré-calculé supprime ces causes possibles de silence.
    /// Le contenu est volontairement placé entre 200 Hz et 3 kHz : les haut-parleurs du Quest
    /// ne restituent presque rien sous 150 Hz.
    ///
    /// Utilisation : CityAmbience.Attach(); (dans la scène de hauteur seulement)
    /// Journal : lignes « [VRStudy] Ambiance … » au démarrage puis toutes les 15 s.
    /// </summary>
    public class CityAmbience : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.55f;
        public float loopSeconds = 75f;
        public int seed = 11;

        AudioSource src;
        float nextLog;

        public static CityAmbience Attach()
        {
            var existing = FindAnyObjectByType<CityAmbience>();
            if (existing != null) return existing;
            var go = new GameObject("CityAmbience");
            DontDestroyOnLoad(go);
            return go.AddComponent<CityAmbience>();
        }

        async void Start()
        {
            EnsureListener();
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;          // 2D : pas de spatialiseur, pas d'atténuation
            src.spatialize = false;
            src.bypassEffects = true;
            src.bypassListenerEffects = true;
            src.bypassReverbZones = true;
            src.priority = 0;
            src.volume = volume;

            int rate = 48000;
            int n = Mathf.RoundToInt(loopSeconds * rate);
            float[] data = await Task.Run(() => Synthesize(n, rate, seed));
            if (this == null) return;

            var clip = AudioClip.Create("city_ambience", data.Length / 2, 2, rate, false);
            clip.SetData(data, 0);
            src.clip = clip;
            src.Play();
            Debug.Log($"[VRStudy] Ambiance démarrée : clip {loopSeconds:0} s, volume {volume:0.00}, " +
                      $"listener={(FindAnyObjectByType<AudioListener>() != null)}, AudioListener.volume={AudioListener.volume:0.00}, " +
                      $"pause={AudioListener.pause}, volume Android={AndroidVolume.Describe()}");
            nextLog = Time.unscaledTime + 15f;
        }

        void Update()
        {
            if (src == null || src.clip == null) return;
            src.volume = volume;
            if (!src.isPlaying && !AudioListener.pause) src.Play();   // relance si une scène l'a coupée
            if (Time.unscaledTime >= nextLog)
            {
                nextLog = Time.unscaledTime + 15f;
                Debug.Log($"[VRStudy] Ambiance : joue={src.isPlaying}, t={src.time:0.0}, vol={src.volume:0.00}, " +
                          $"listener.vol={AudioListener.volume:0.00}, pause={AudioListener.pause}");
            }
        }

        static void EnsureListener()
        {
            if (FindAnyObjectByType<AudioListener>() != null) return;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.gameObject.AddComponent<AudioListener>();
                Debug.LogWarning("[VRStudy] Aucun AudioListener dans la scène : ajouté sur la caméra principale.");
            }
            else Debug.LogError("[VRStudy] Aucun AudioListener ni caméra principale : aucun son ne peut être entendu.");
        }

        // ---------------------------------------------------------------- synthèse

        struct Biquad
        {
            double b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public static Biquad BandPass(double f, double q, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * q), c = System.Math.Cos(w), a0 = 1 + al;
                return new Biquad { b0 = al / a0, b1 = 0, b2 = -al / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0 };
            }
            public static Biquad HighPass(double f, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * 0.707), c = System.Math.Cos(w), a0 = 1 + al;
                return new Biquad { b0 = (1 + c) / 2 / a0, b1 = -(1 + c) / a0, b2 = (1 + c) / 2 / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0 };
            }
            public static Biquad LowPass(double f, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * 0.707), c = System.Math.Cos(w), a0 = 1 + al;
                return new Biquad { b0 = (1 - c) / 2 / a0, b1 = (1 - c) / a0, b2 = (1 - c) / 2 / a0, a1 = -2 * c / a0, a2 = (1 - al) / a0 };
            }
            /// <summary>Change la fréquence centrale sans remettre l'état à zéro (filtre qui « glisse »).</summary>
            public void Retune(double f, double q, double fs)
            {
                var n = BandPass(f, q, fs);
                b0 = n.b0; b1 = n.b1; b2 = n.b2; a1 = n.a1; a2 = n.a2;
            }
            public double Run(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        /// <summary>Enveloppe lente et irrégulière (somme de sinus à périodes non commensurables), entre 0 et 1.</summary>
        static double Slow(double t, double p, double basePeriod)
        {
            double s = System.Math.Sin(2 * System.Math.PI * t / basePeriod + p) * 0.5
                     + System.Math.Sin(2 * System.Math.PI * t / (basePeriod * 0.618) + 2.1 * p) * 0.3
                     + System.Math.Sin(2 * System.Math.PI * t / (basePeriod * 2.37) + 0.7 * p) * 0.2;
            return 0.5 + 0.5 * s;
        }

        static float[] Synthesize(int n, int fs, int seed)
        {
            var rng = new System.Random(seed);
            var outL = new double[n];
            var outR = new double[n];
            double T = (double)n / fs;

            for (int ch = 0; ch < 2; ch++)
            {
                var o = ch == 0 ? outL : outR;
                double ph = rng.NextDouble() * 6.28;
                // 1) rumeur de la ville, très loin en contrebas : bruit brun, grave et feutré, presque constant
                double brown = 0;
                var cityLp = Biquad.LowPass(420, fs);
                var cityHp = Biquad.HighPass(140, fs);
                // 2) vent : bruit rose filtré par une bande qui glisse avec la force de la rafale
                double p0 = 0, p1 = 0, p2 = 0;
                var windBp = Biquad.BandPass(400, 1.2, fs);
                var windBp2 = Biquad.BandPass(800, 2.5, fs);
                var windLp = Biquad.LowPass(1600, fs);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / fs;
                    double w = rng.NextDouble() * 2 - 1;
                    brown = (brown + 0.02 * w) / 1.02;
                    double city = cityHp.Run(cityLp.Run(brown * 18)) * (0.85 + 0.15 * Slow(t, ph, 23));

                    // bruit rose (filtre de Kellet simplifié)
                    p0 = 0.99765 * p0 + w * 0.0990460;
                    p1 = 0.96300 * p1 + w * 0.2965164;
                    p2 = 0.57000 * p2 + w * 1.0526913;
                    double pink = (p0 + p1 + p2 + w * 0.1848) * 0.25;

                    // force du vent : fond léger + rafales lentes (8 à 25 s), un peu décalées entre les oreilles
                    double gust = Slow(t + ch * 0.35, ph + 1.3, 17);
                    gust = 0.25 + 0.75 * gust * gust;
                    if ((i & 63) == 0)
                    {
                        windBp.Retune(260 + 520 * gust, 1.1, fs);
                        windBp2.Retune(620 + 700 * gust, 3.0, fs);
                    }
                    double wind = windLp.Run(windBp.Run(pink) * 1.0 + windBp2.Run(pink) * 0.35 * gust) * gust;

                    o[i] = city * 0.9 + wind * 1.6;
                }
            }

            // 3) klaxons lointains : deux tons, harmoniques douces, filtrés (distance) et échos sur les façades
            void Event(double startS, double dur, System.Func<double, double> source, double amp, double pan, double cutoff)
            {
                int start = (int)(startS * fs), len = (int)(dur * fs);
                var lp = Biquad.LowPass(cutoff, fs);
                var lp2 = Biquad.LowPass(cutoff, fs);
                int[] echoD = { 0, (int)(0.09 * fs), (int)(0.21 * fs), (int)(0.37 * fs), (int)(0.6 * fs) };
                double[] echoG = { 1.0, 0.45, 0.3, 0.18, 0.1 };
                for (int k = 0; k < len; k++)
                {
                    double tt = (double)k / fs;
                    double s = lp2.Run(lp.Run(source(tt))) * amp;
                    for (int e = 0; e < echoD.Length; e++)
                    {
                        int j = start + k + echoD[e];
                        if (j >= n) j -= n;          // la boucle se referme sur elle-même
                        double g = echoG[e];
                        double pl = e % 2 == 0 ? pan : 1 - pan;   // les échos reviennent d'un peu partout
                        outL[j] += s * g * (1.2 - pl);
                        outR[j] += s * g * (0.2 + pl);
                    }
                }
            }

            double next = 4 + rng.NextDouble() * 5;
            while (next < T - 3)
            {
                double f1 = 360 + rng.NextDouble() * 140, f2 = f1 * 1.25;
                int honks = rng.NextDouble() < 0.35 ? 2 : 1;
                double amp = 0.010 + rng.NextDouble() * 0.012;
                double pan = rng.NextDouble();
                double cutoff = 700 + rng.NextDouble() * 500;
                for (int h = 0; h < honks; h++)
                {
                    double dur = honks == 2 ? 0.18 + rng.NextDouble() * 0.1 : 0.3 + rng.NextDouble() * 0.6;
                    Event(next + h * 0.38, dur + 0.05, tt =>
                    {
                        double env = System.Math.Min(1, tt / 0.02) * System.Math.Min(1, System.Math.Max(0, dur - tt) / 0.06);
                        double a = System.Math.Sin(2 * System.Math.PI * f1 * tt), b = System.Math.Sin(2 * System.Math.PI * f2 * tt);
                        return (System.Math.Tanh(3 * a) + System.Math.Tanh(3 * b)) * 0.5 * env;
                    }, amp, pan, cutoff);
                }
                next += 7 + rng.NextDouble() * 14;
            }

            // 4) une sirène très lointaine qui passe, une fois par boucle
            {
                double start = T * (0.3 + rng.NextDouble() * 0.4), dur = 11;
                double pan = rng.NextDouble();
                Event(start, dur, tt =>
                {
                    double env = System.Math.Sin(System.Math.PI * tt / dur);   // approche puis éloignement
                    return System.Math.Sin(2 * System.Math.PI * (700 * tt - 250 * 3.2 / (2 * System.Math.PI) * System.Math.Cos(2 * System.Math.PI * tt / 3.2))) * env * env;
                }, 0.006, pan, 900);
            }

            // fondu enchaîné : la fin (3 s) se fond dans le début, pour une boucle sans raccord audible
            int xf = 3 * fs;
            int m = n - xf;
            var res = new float[m * 2];
            double peak = 1e-9;
            for (int i = 0; i < m; i++)
            {
                double l = outL[i], r = outR[i];
                if (i < xf)
                {
                    double a = System.Math.Sin(0.5 * System.Math.PI * i / xf);
                    double b = System.Math.Cos(0.5 * System.Math.PI * i / xf);
                    l = l * a + outL[m + i] * b;
                    r = r * a + outR[m + i] * b;
                }
                res[2 * i] = (float)l; res[2 * i + 1] = (float)r;
                peak = System.Math.Max(peak, System.Math.Max(System.Math.Abs(l), System.Math.Abs(r)));
            }
            // normalisation : crête à -6 dBFS (le volume de l'AudioSource fait le reste)
            float g = (float)(0.5 / peak);
            for (int i = 0; i < res.Length; i++) res[i] *= g;
            return res;
        }
    }
}