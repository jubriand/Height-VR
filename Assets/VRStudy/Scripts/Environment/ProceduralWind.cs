using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ambiance sonore d'altitude, entièrement générée (aucun fichier audio) :
    /// - vent : bruit brun filtré, rafales lentes, léger sifflement dans les rafales fortes ;
    /// - rumeur de la ville, 450 m plus bas : roulement étouffé (bande 200-700 Hz), qui ondule lentement ;
    /// - de temps en temps, un klaxon très lointain, filtré par la distance.
    /// Les deux canaux sont légèrement décorrélés pour donner de l'espace. Volume bas : fond discret.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class ProceduralWind : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.35f;
        [Range(0f, 1f)] public float cityLevel = 0.55f;    // part de la rumeur urbaine par rapport au vent
        System.Random rng = new System.Random(42);
        int sampleRate;

        // vent (par canal), rumeur (par canal), sifflement
        readonly double[] brown = new double[2], lp = new double[2], cityA = new double[2], cityB = new double[2], cityC = new double[2], hiss = new double[2];
        double gustPhase, swellPhase, whistleBp1, whistleBp2, whistlePhase;
        // klaxon lointain
        double hornT = -1, hornWait = 6, hornF1, hornF2, hornPh1, hornPh2, hornLp, hornPan;

        void Start()
        {
            sampleRate = AudioSettings.outputSampleRate;
            var src = GetComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.loop = true;
            // un clip vide sert de support à OnAudioFilterRead
            src.clip = AudioClip.Create("ambience", sampleRate, 1, sampleRate, false);
            src.Play();
            Debug.Log($"[VRStudy] Ambiance sonore : {sampleRate} Hz, volume {volume:0.00}, écouteur actif : {FindObjectOfType<AudioListener>() != null}");
        }

        double White() => rng.NextDouble() * 2 - 1;

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (sampleRate == 0) return;
            double dt = 1.0 / sampleRate;
            double gustStep = 2 * System.Math.PI * 0.07 * dt, swellStep = 2 * System.Math.PI * 0.031 * dt;
            // coefficients des filtres (passe-bas à un pôle)
            double kCity1 = 1 - System.Math.Exp(-2 * System.Math.PI * 180 * dt);
            double kCity2 = 1 - System.Math.Exp(-2 * System.Math.PI * 90 * dt);
            double kHorn = 1 - System.Math.Exp(-2 * System.Math.PI * 900 * dt);
            double kW = 1 - System.Math.Exp(-2 * System.Math.PI * 1500 * dt), kW250 = 1 - System.Math.Exp(-2 * System.Math.PI * 250 * dt);
            double kC700 = 1 - System.Math.Exp(-2 * System.Math.PI * 700 * dt), kC200 = 1 - System.Math.Exp(-2 * System.Math.PI * 200 * dt);
            double kC2k = 1 - System.Math.Exp(-2 * System.Math.PI * 2500 * dt);
            for (int i = 0; i < data.Length; i += channels)
            {
                gustPhase += gustStep; swellPhase += swellStep;
                double gust = 0.55 + 0.45 * System.Math.Sin(gustPhase) * System.Math.Sin(gustPhase * 0.37 + 1.3);
                double swell = 0.8 + 0.2 * System.Math.Sin(swellPhase) * System.Math.Sin(swellPhase * 0.53 + 0.7);

                // sifflement : bruit passé dans un résonateur ~ 520-700 Hz, seulement dans les rafales fortes
                double wf = 520 + 180 * gust;
                double wk = 2 * System.Math.Sin(System.Math.PI * wf * dt);
                // filtre d'état variable (Chamberlin) : whistleBp2 = passe-bas, whistleBp1 = passe-bande
                whistleBp2 += wk * whistleBp1;
                double high = White() - whistleBp2 - 0.08 * whistleBp1;
                whistleBp1 += wk * high;
                double whistle = whistleBp1 * System.Math.Max(0, gust - 0.75) * 0.25;

                // klaxon lointain : deux tons, enveloppe douce, très filtré
                double horn = 0;
                if (hornT < 0)
                {
                    hornWait -= dt;
                    if (hornWait <= 0)
                    {
                        hornT = 0; hornF1 = 380 + rng.NextDouble() * 80; hornF2 = hornF1 * 1.26; hornPan = rng.NextDouble() * 2 - 1;
                        hornWait = 0;
                    }
                }
                else
                {
                    double len = 0.45;
                    hornT += dt;
                    double env = System.Math.Min(1, hornT / 0.04) * System.Math.Min(1, System.Math.Max(0, (len - hornT) / 0.08));
                    hornPh1 += 2 * System.Math.PI * hornF1 * dt; hornPh2 += 2 * System.Math.PI * hornF2 * dt;
                    double raw = (System.Math.Sign(System.Math.Sin(hornPh1)) + System.Math.Sign(System.Math.Sin(hornPh2))) * 0.5 * env;
                    hornLp += kHorn * (raw - hornLp);
                    horn = hornLp * 0.05;
                    if (hornT > len) { hornT = -1; hornWait = 8 + rng.NextDouble() * 25; }
                }

                for (int c = 0; c < channels && c < 2; c++)
                {
                    // vent : souffle dans les médiums (250 Hz - 1,5 kHz, coupure qui suit les rafales).
                    // Pas de grave pur : les haut-parleurs du Quest ne restituent presque rien sous 150 Hz.
                    double w0 = White();
                    lp[c] += kW * (0.4 + 0.6 * gust) * (w0 - lp[c]);
                    brown[c] += kW250 * (lp[c] - brown[c]);
                    double wind = (lp[c] - brown[c]) * 1.6 * gust;
                    // rumeur : bande 200-700 Hz (roulement, moteurs), un peu de souffle de pneus vers 2 kHz
                    double x = White();
                    cityA[c] += kC700 * (x - cityA[c]);
                    cityB[c] += kC700 * (cityA[c] - cityB[c]);
                    cityC[c] += kC200 * (cityB[c] - cityC[c]);
                    hiss[c] += kC2k * (x - hiss[c]);
                    double city = ((cityB[c] - cityC[c]) * 2.2 + (hiss[c] - cityA[c]) * 0.12) * swell;
                    double pan = c == 0 ? 1 - 0.4 * hornPan : 1 + 0.4 * hornPan;
                    double s = (1 - cityLevel) * (wind + whistle) + cityLevel * (city + horn * 4 * pan);
                    data[i + c] = (float)(s * volume * 2.0);
                }
                for (int c = 2; c < channels; c++) data[i + c] = data[i + (c % 2)];
            }
        }
    }
}
