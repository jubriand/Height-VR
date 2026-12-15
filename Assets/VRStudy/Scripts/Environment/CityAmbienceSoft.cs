using System.Threading.Tasks;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ambiance de hauteur « discrète » (version du 15/12, l'ancienne CityAmbience est conservée telle quelle) :
    /// l'ambiance précédente était assez forte et contenait un vent en bruit rose large bande, proche du
    /// bruit blanc du stimulus : elle masquait en partie le sursaut et y habituait l'oreille.
    ///
    /// Ici, tout est lointain et feutré, sans aucun bruit large bande :
    ///  - rumeur de la ville très loin en contrebas (bruit brun, 150-450 Hz, presque constant) ;
    ///  - vent doux : souffle grave (bande 180-600 Hz) en rafales lentes, sans sifflement aigu ;
    ///  - klaxons lointains, rares (toutes les 12 à 30 s), étouffés par la distance, avec écho sur les façades ;
    ///  - de temps en temps un cri de goéland très loin (les goélands tournent sous la plateforme).
    /// Le niveau est fixé en valeur efficace (RMS) du mélange : levelDbfs, par défaut -46 dBFS, soit environ
    /// 30 dB sous le bruit blanc du stimulus (RMS ≈ -15 dBFS à gain 0). Volume Quest au maximum comme pour la
    /// calibration : le niveau en dB(A) au casque se mesure au sonomètre, comme le stimulus.
    /// Journal : lignes « [VRStudy] Ambiance discrète … ».
    /// </summary>
    public class CityAmbienceSoft : MonoBehaviour
    {
        [Tooltip("Niveau efficace (RMS) du mélange, en dB FS. -46 ≈ 30 dB sous le stimulus.")]
        [Range(-70f, -20f)] public float levelDbfs = -46f;
        public float loopSeconds = 90f;
        public int seed = 23;

        AudioSource src;
        float nextLog;
        public static float LastRmsDbfs { get; private set; }

        async void Start()
        {
            if (FindAnyObjectByType<AudioListener>() == null && Camera.main != null) Camera.main.gameObject.AddComponent<AudioListener>();
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.spatialize = false;
            src.bypassEffects = true;
            src.bypassListenerEffects = true;
            src.bypassReverbZones = true;
            src.priority = 0;
            src.volume = 1f;

            int rate = 48000;
            float lvl = levelDbfs;
            float[] data = await Task.Run(() => Synthesize(Mathf.RoundToInt(loopSeconds * rate), rate, seed, lvl));
            if (this == null) return;
            var clip = AudioClip.Create("city_ambience_soft", data.Length / 2, 2, rate, false);
            clip.SetData(data, 0);
            src.clip = clip;
            src.Play();
            Debug.Log($"[VRStudy] Ambiance discrète démarrée : {loopSeconds:0} s, RMS {levelDbfs:0} dBFS, volume Android={AndroidVolume.Describe()}");
            nextLog = Time.unscaledTime + 30f;
        }

        void Update()
        {
            if (src == null || src.clip == null) return;
            if (!src.isPlaying && !AudioListener.pause) src.Play();
            if (Time.unscaledTime >= nextLog)
            {
                nextLog = Time.unscaledTime + 30f;
                Debug.Log($"[VRStudy] Ambiance discrète : joue={src.isPlaying}, t={src.time:0.0}");
            }
        }

        // ---------------------------------------------------------------- synthèse
        struct Biquad
        {
            double b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public static Biquad Make(double b0, double b1, double b2, double a0, double a1, double a2) =>
                new Biquad { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };
            public static Biquad BandPass(double f, double q, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * q), c = System.Math.Cos(w);
                return Make(al, 0, -al, 1 + al, -2 * c, 1 - al);
            }
            public static Biquad HighPass(double f, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * 0.707), c = System.Math.Cos(w);
                return Make((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
            }
            public static Biquad LowPass(double f, double fs)
            {
                double w = 2 * System.Math.PI * f / fs, al = System.Math.Sin(w) / (2 * 0.707), c = System.Math.Cos(w);
                return Make((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al);
            }
            public void Retune(double f, double q, double fs) { var n = BandPass(f, q, fs); b0 = n.b0; b1 = n.b1; b2 = n.b2; a1 = n.a1; a2 = n.a2; }
            public double Run(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        static double Slow(double t, double p, double basePeriod)
        {
            double s = System.Math.Sin(2 * System.Math.PI * t / basePeriod + p) * 0.5
                     + System.Math.Sin(2 * System.Math.PI * t / (basePeriod * 0.618) + 2.1 * p) * 0.3
                     + System.Math.Sin(2 * System.Math.PI * t / (basePeriod * 2.37) + 0.7 * p) * 0.2;
            return 0.5 + 0.5 * s;
        }

        /// <summary>Boucle stéréo entrelacée, normalisée à levelDbfs RMS (public : aperçu WAV dans l'éditeur).</summary>
        public static float[] Synthesize(int n, int fs, int seed, float levelDbfs)
        {
            var rng = new System.Random(seed);
            var outL = new double[n];
            var outR = new double[n];
            double T = (double)n / fs;

            for (int ch = 0; ch < 2; ch++)
            {
                var o = ch == 0 ? outL : outR;
                double ph = rng.NextDouble() * 6.28;
                double brown = 0;
                var cityLp = Biquad.LowPass(450, fs); var cityLp2 = Biquad.LowPass(450, fs);
                var cityHp = Biquad.HighPass(150, fs);
                double p0 = 0, p1 = 0, p2 = 0;
                var windBp = Biquad.BandPass(300, 0.9, fs);
                var windLp = Biquad.LowPass(650, fs); var windLp2 = Biquad.LowPass(650, fs);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / fs;
                    double w = rng.NextDouble() * 2 - 1;
                    brown = (brown + 0.02 * w) / 1.02;
                    double city = cityHp.Run(cityLp2.Run(cityLp.Run(brown * 18))) * (0.9 + 0.1 * Slow(t, ph, 29));
                    p0 = 0.99765 * p0 + w * 0.0990460;
                    p1 = 0.96300 * p1 + w * 0.2965164;
                    p2 = 0.57000 * p2 + w * 1.0526913;
                    double pink = (p0 + p1 + p2 + w * 0.1848) * 0.25;
                    double gust = Slow(t + ch * 0.4, ph + 1.3, 21);
                    gust = 0.2 + 0.8 * gust * gust;
                    if ((i & 127) == 0) windBp.Retune(200 + 220 * gust, 0.9, fs);
                    double wind = windLp2.Run(windLp.Run(windBp.Run(pink))) * gust;
                    o[i] = city * 1.0 + wind * 1.1;
                }
            }

            void Event(double startS, double dur, System.Func<double, double> source, double amp, double pan, double cutoff, bool echo)
            {
                int start = (int)(startS * fs), len = (int)(dur * fs);
                var lp = Biquad.LowPass(cutoff, fs); var lp2 = Biquad.LowPass(cutoff, fs);
                int[] echoD = echo ? new[] { 0, (int)(0.11 * fs), (int)(0.26 * fs), (int)(0.45 * fs), (int)(0.7 * fs) } : new[] { 0 };
                double[] echoG = { 1.0, 0.5, 0.33, 0.2, 0.12 };
                for (int k = 0; k < len; k++)
                {
                    double s = lp2.Run(lp.Run(source((double)k / fs))) * amp;
                    for (int e = 0; e < echoD.Length; e++)
                    {
                        int j = start + k + echoD[e];
                        if (j >= n) j -= n;
                        double pl = e % 2 == 0 ? pan : 1 - pan;
                        outL[j] += s * echoG[e] * (1.2 - pl);
                        outR[j] += s * echoG[e] * (0.2 + pl);
                    }
                }
            }

            // klaxons lointains, rares et étouffés
            double next = 5 + rng.NextDouble() * 6;
            while (next < T - 3)
            {
                double f1 = 330 + rng.NextDouble() * 120, f2 = f1 * 1.25;
                int honks = rng.NextDouble() < 0.3 ? 2 : 1;
                double amp = 0.006 + rng.NextDouble() * 0.006;
                double pan = rng.NextDouble();
                double cutoff = 550 + rng.NextDouble() * 300;
                for (int h = 0; h < honks; h++)
                {
                    double dur = honks == 2 ? 0.18 + rng.NextDouble() * 0.1 : 0.3 + rng.NextDouble() * 0.5;
                    Event(next + h * 0.38, dur + 0.05, tt =>
                    {
                        double env = System.Math.Min(1, tt / 0.03) * System.Math.Min(1, System.Math.Max(0, dur - tt) / 0.08);
                        return (System.Math.Tanh(2.5 * System.Math.Sin(2 * System.Math.PI * f1 * tt)) + System.Math.Tanh(2.5 * System.Math.Sin(2 * System.Math.PI * f2 * tt))) * 0.5 * env;
                    }, amp, pan, cutoff, true);
                }
                next += 12 + rng.NextDouble() * 18;
            }

            // cris de goélands lointains (2 à 4 par boucle)
            int gulls = 2 + rng.Next(3);
            for (int k = 0; k < gulls; k++)
            {
                double start = 4 + rng.NextDouble() * (T - 10);
                int calls = 2 + rng.Next(3);
                double pan = rng.NextDouble(), f0 = 1500 + rng.NextDouble() * 400, amp = 0.0025 + rng.NextDouble() * 0.002;
                for (int c = 0; c < calls; c++)
                {
                    double dur = 0.22 + rng.NextDouble() * 0.12;
                    Event(start + c * (0.32 + rng.NextDouble() * 0.1), dur, tt =>
                    {
                        double u = tt / dur;
                        double f = f0 * (1.0 + 0.25 * System.Math.Sin(System.Math.PI * u)) * (1 - 0.15 * u);
                        double env = System.Math.Sin(System.Math.PI * System.Math.Min(1, u)) * System.Math.Sin(System.Math.PI * System.Math.Min(1, u));
                        return (System.Math.Sin(2 * System.Math.PI * f * tt) + 0.35 * System.Math.Sin(4 * System.Math.PI * f * tt)) * env;
                    }, amp, pan, 2600, false);
                }
            }

            // fondu enchaîné (boucle sans raccord), puis normalisation en RMS
            int xf = 3 * fs, m = n - xf;
            var res = new float[m * 2];
            double sum = 0;
            for (int i = 0; i < m; i++)
            {
                double l = outL[i], r = outR[i];
                if (i < xf)
                {
                    double a = System.Math.Sin(0.5 * System.Math.PI * i / xf), b = System.Math.Cos(0.5 * System.Math.PI * i / xf);
                    l = l * a + outL[m + i] * b;
                    r = r * a + outR[m + i] * b;
                }
                res[2 * i] = (float)l; res[2 * i + 1] = (float)r;
                sum += l * l + r * r;
            }
            double rms = System.Math.Sqrt(sum / res.Length);
            float g = (float)(System.Math.Pow(10, levelDbfs / 20.0) / System.Math.Max(rms, 1e-12));
            for (int i = 0; i < res.Length; i++) res[i] *= g;
            LastRmsDbfs = levelDbfs;
            return res;
        }
    }
}
