using System;
using System.Diagnostics;

namespace VRStudy
{
    /// <summary>
    /// Horloge unique de la session : chronomètre haute résolution (monotone) + heure Unix pour la
    /// synchronisation avec d'autres capteurs (caméras, physiologie...).
    /// </summary>
    public static class StudyClock
    {
        static readonly Stopwatch sw = Stopwatch.StartNew();
        static readonly long unixAtStartMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>Secondes écoulées depuis le lancement de l'application (monotone).</summary>
        public static double Seconds => sw.Elapsed.TotalSeconds;

        /// <summary>Heure Unix en ms, dérivée du chronomètre (pas de saut si l'horloge système est corrigée).</summary>
        public static double UnixMs => unixAtStartMs + sw.Elapsed.TotalMilliseconds;

        public static double ToUnixMs(double seconds) => unixAtStartMs + seconds * 1000.0;
    }

    /// <summary>État courant du protocole, lu par l'enregistreur IMU pour annoter chaque échantillon.</summary>
    public static class StudyState
    {
        public static string Phase = "setup";      // setup, instructions, countdown, trials, pause, end
        public static int Block = 0;               // 1..5, 0 hors bloc
        public static bool BlockHasStimuli;
        public static string Task = "none";        // calc, fixation, rest, none
        public static int TrialInBlock = -1;
        public static bool StimulusActive;
        public static int StimulusIndex = -1;      // numéro du dernier stimulus déclenché
        public static double LastStimulusOnset = -1; // StudyClock.Seconds
    }
}
