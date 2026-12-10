using System;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Flux Lab Streaming Layer (LSL) de l'application, à enregistrer avec LabRecorder (fichier XDF).
    /// Paquet : labstreaminglayer for Unity (LSL4Unity), déclaré dans Packages/manifest.json.
    ///
    ///   VRStudy_HeadIMU  (type MoCap, 27 voies float32)  : pose et cinématique du Quest 3, une ligne par image
    ///   VRStudy_Events   (type Markers, 1 voie texte)    : chaque ligne de _events.csv (blocs, calculs, réponses, stimuli...)
    ///   VRStudy_Trials   (type TNT, 1 voie texte)        : chaque ligne de _trials.csv, horodatée au début du calcul
    ///   VRStudy_Results  (type TNT, 1 voie texte)        : chaque ligne de _resultats.csv (format du pré-test)
    ///   VRStudy_Stimuli  (type Markers, 1 voie texte)    : chaque ligne de sync_log.csv (mode PcLink) :
    ///                    commandes casque / chaise / trigger horodatées à l'instant PHYSIQUE visé,
    ///                    départ réel de la chaise et envoi réel de chaque impulsion BIOPAC.
    ///
    /// Les flux texte contiennent la ligne CSV telle qu'écrite dans le fichier ; les noms de colonnes sont dans
    /// la description du flux (desc/columns). Tous les horodatages sont convertis de StudyClock vers
    /// l'horloge LSL (LSL.local_clock) : un flux n'est jamais horodaté « à la réception », mais à l'instant
    /// où l'événement a eu lieu (ou aura lieu, pour un stimulus programmé).
    ///
    /// Sans bibliothèque LSL native (ex. build Android sans liblsl.so), tout est désactivé avec un
    /// avertissement et l'application fonctionne comme avant (les CSV restent la référence).
    /// </summary>
    public static class LslStreams
    {
        public const string SourcePrefix = "VRStudy";

        public static bool Enabled { get; private set; }
        public static Outlet Imu { get; private set; }
        public static Outlet Events { get; private set; }
        public static Outlet Trials { get; private set; }
        public static Outlet Results { get; private set; }
        public static Outlet Stimuli { get; private set; }

        static bool tried;
        static double offset;          // LSL.local_clock() - StudyClock.Seconds
        static double offsetAt = -1;   // StudyClock.Seconds de la dernière mesure

        public static readonly string[] ImuChannels =
        {
            "pos_x", "pos_y", "pos_z",
            "quat_x", "quat_y", "quat_z", "quat_w",
            "euler_pitch_x_deg", "euler_yaw_y_deg", "euler_roll_z_deg",
            "angvel_x_rad_s", "angvel_y_rad_s", "angvel_z_rad_s",
            "accel_x_m_s2", "accel_y_m_s2", "accel_z_m_s2",
            "angvel_derived_x_rad_s", "angvel_derived_y_rad_s", "angvel_derived_z_rad_s",
            "accel_derived_x_m_s2", "accel_derived_y_m_s2", "accel_derived_z_m_s2",
            "tracked", "block", "trial_in_block", "stimulus_active", "stimulus_index"
        };

        public static readonly string[] SyncLogColumns =
            { "event", "kind", "mask", "label", "t_call_s", "t_onset_s", "t_cmd_s", "t_actual_s", "late_ms", "compensated", "unix_ms" };

        /// <summary>Crée les flux une seule fois, au lancement : LabRecorder peut s'y abonner avant la session.</summary>
        public static void Ensure(StudyConfig cfg, string[] eventsHeader, string[] trialsHeader, string[] resultsHeader)
        {
            if (tried) return;
            tried = true;
            if (cfg != null && !cfg.lslEnabled) { Debug.Log("[VRStudy] LSL désactivé (Config > Lsl Enabled)."); return; }
            try
            {
                string host = SystemInfo.deviceName;
                Imu = new Outlet("HeadIMU", "MoCap", ImuChannels, cfg != null ? cfg.lslImuNominalHz : 0, host, numeric: true);
                Events = new Outlet("Events", "Markers", eventsHeader, 0, host);
                Trials = new Outlet("Trials", "TNT", trialsHeader, 0, host);
                Results = new Outlet("Results", "TNT", resultsHeader, 0, host);
                Stimuli = new Outlet("Stimuli", "Markers", SyncLogColumns, 0, host);
                Enabled = true;
                RefreshOffset();
                Debug.Log($"[VRStudy] LSL : 5 flux VRStudy_* ouverts sur {host} (liblsl {LSL.LSL.library_version()}). Lancer LabRecorder et les cocher.");
            }
            catch (Exception e)
            {
                Enabled = false;
                Imu = Events = Trials = Results = Stimuli = null;
                Debug.LogWarning($"[VRStudy] LSL indisponible ({e.GetType().Name} : {e.Message}). Les CSV sont écrits normalement.");
            }
        }

        /// <summary>LSL.local_clock() - StudyClock.Seconds (s).</summary>
        public static double OffsetSeconds { get { if (Enabled) ToLsl(0); return Enabled ? offset : double.NaN; } }

        /// <summary>Instant LSL (s) correspondant à un instant StudyClock (s).</summary>
        public static double ToLsl(double studySeconds)
        {
            if (!Enabled) return 0;
            if (offsetAt < 0 || StudyClock.Seconds - offsetAt > 5.0) RefreshOffset();
            return studySeconds + offset;
        }

        /// <summary>
        /// Les deux horloges sont monotones (QueryPerformanceCounter sous Windows) : l'écart est constant,
        /// on le remesure quand même toutes les 5 s. On garde la lecture la plus serrée de 5 essais.
        /// </summary>
        static void RefreshOffset()
        {
            double best = double.MaxValue, off = offset;
            for (int i = 0; i < 5; i++)
            {
                double a = StudyClock.Seconds;
                double l = LSL.LSL.local_clock();
                double b = StudyClock.Seconds;
                if (b - a < best) { best = b - a; off = l - (a + b) / 2; }
            }
            offset = off;
            offsetAt = StudyClock.Seconds;
        }

        /// <summary>Un flux LSL. Les erreurs d'envoi sont signalées une fois et n'interrompent jamais la tâche.</summary>
        public sealed class Outlet
        {
            readonly LSL.StreamOutlet outlet;
            readonly string[] one = new string[1];
            bool warned;
            public string Name { get; }
            public int ChannelCount { get; }

            public Outlet(string name, string type, string[] columns, double nominalHz, string host, bool numeric = false)
            {
                Name = $"{SourcePrefix}_{name}";
                ChannelCount = numeric ? columns.Length : 1;
                var info = new LSL.StreamInfo(Name, type, ChannelCount, nominalHz,
                    numeric ? LSL.channel_format_t.cf_float32 : LSL.channel_format_t.cf_string,
                    $"{SourcePrefix}_{name}_{host}");
                var desc = info.desc();
                desc.append_child_value("clock", "StudyClock converti en LSL.local_clock");
                desc.append_child_value("app_version", Application.version);
                desc.append_child_value("columns", string.Join(",", columns));
                if (numeric)
                {
                    var chans = desc.append_child("channels");
                    foreach (var c in columns)
                    {
                        var ch = chans.append_child("channel");
                        ch.append_child_value("label", c);
                        ch.append_child_value("unit", Unit(c));
                    }
                    desc.append_child_value("frame", "tracking Unity : X droite, Y haut, Z avant (main gauche)");
                }
                outlet = new LSL.StreamOutlet(info);
            }

            static string Unit(string c) =>
                c.EndsWith("_deg") ? "degrees" : c.EndsWith("_rad_s") ? "rad/s" : c.EndsWith("_m_s2") ? "m/s^2" :
                c.StartsWith("pos_") ? "m" : c.StartsWith("quat_") ? "unitless" : "";

            /// <summary>Ligne texte, horodatée à l'instant StudyClock donné (NaN = maintenant).</summary>
            public void Push(string line, double studySeconds)
            {
                try
                {
                    one[0] = line;
                    double ts = double.IsNaN(studySeconds) ? ToLsl(StudyClock.Seconds) : ToLsl(studySeconds);
                    outlet.push_sample(one, ts);
                }
                catch (Exception e) { Warn(e); }
            }

            public void Push(float[] values, double studySeconds)
            {
                try { outlet.push_sample(values, ToLsl(studySeconds)); }
                catch (Exception e) { Warn(e); }
            }

            void Warn(Exception e)
            {
                if (warned) return;
                warned = true;
                Debug.LogWarning($"[VRStudy] LSL {Name} : {e.Message}");
            }
        }

        // ---------------------------------------------------------------- sync_log.csv (PcLink)

        /// <summary>
        /// Recopie une ligne de sync_log.csv. Horodatage : instant physique visé pour les commandes
        /// (*_cmd), instant réel pour chair_start / trigger_sent.
        /// </summary>
        public static void PushSyncRow(string line, double tOnset, double tActual)
        {
            if (!Enabled) return;
            double t = !double.IsNaN(tActual) ? tActual : !double.IsNaN(tOnset) ? tOnset : double.NaN;
            Stimuli.Push(line, t);
        }
    }
}
