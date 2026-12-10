using System;
using System.IO;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Ouvre les fichiers d'un participant :
    ///   P007_Height_20261123-151000_imu.csv     : centrale inertielle / pose du casque, chaque frame
    ///   P007_Height_20261123-151000_trials.csv  : un calcul par ligne (1-back), avec temps de réponse et issue
    ///   P007_Height_20261123-151000_events.csv  : début/fin de blocs, stimuli, recentrages, pauses du casque
    ///   P007_Height_20261123-151000_session.json: paramètres complets du protocole et graine aléatoire
    /// Dossier : Application.persistentDataPath/VRStudy/P007/
    /// (sur Quest : Android/data/[nom du paquet]/files/VRStudy/P007/)
    /// </summary>
    public class DataSession : IDisposable
    {
        public string ParticipantId { get; }
        public string Environment { get; }
        /// <summary>Condition de stimulus du participant (écrite dans chaque ligne d'essai).</summary>
        public string Condition { get; set; } = "none";
        public string Folder { get; }
        public string Prefix { get; }
        public CsvWriter Imu { get; }
        public CsvWriter Trials { get; }
        public CsvWriter Events { get; }
        /// <summary>Récapitulatif au format du pré-test (essais + résultats par bloc), écrit au fil de l'eau.</summary>
        public CsvWriter Results { get; }
        /// <summary>Phase du participant : "salle_blanche" (pré-test / entraînement) ou "hauteur" (acquisition).</summary>
        public string Phase => Environment == EnvironmentMode.Height.ToString() ? "hauteur" : "salle_blanche";

        public static readonly string[] TrialsHeader =
        {
            "participant", "environment", "condition", "block", "block_has_stimuli", "is_training",
            "trial", "operation", "onset_unix_ms", "onset_t_s", "end_t_s",
            "operand_a", "operator", "operand_b", "result", "is_target", "responded", "rt_ms", "outcome",
            "late_response", "late_rt_ms",
            "stimulus_in_trial", "stimulus_onset_from_trial_ms", "time_since_last_stimulus_ms"
        };

        public static readonly string[] EventsHeader =
        {
            "unix_ms", "t_s", "event", "block", "detail"
        };

        public static readonly string[] ResultsHeader =
        {
            "ligne", "participant", "phase", "condition",
            "block", "block_name", "is_training", "trial",
            "operation", "result", "is_target", "block_sound", "sound_on_trial",
            "onset_unix_ms", "onset_exp_s", "responded", "rt_ms", "outcome",
            "stimulus_onset_unix_ms", "stimulus_onset_exp_s", "stimulus_from_calc_ms",
            "n_trials", "n_targets", "hits", "misses", "false_alarms", "correct_rejections", "mean_rt_hits_ms"
        };

        public DataSession(string participantId, EnvironmentMode env, StudyConfig cfg, int seed)
        {
            ParticipantId = participantId;
            Environment = env.ToString();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            Folder = Path.Combine(Application.persistentDataPath, "VRStudy", participantId);
            Prefix = $"{participantId}_{Environment}_{stamp}";
            string P(string suffix) => Path.Combine(Folder, $"{Prefix}_{suffix}");

            Imu = new CsvWriter(P("imu.csv"),
                "unix_ms", "t_s", "frame", "dt_s",
                "phase", "block", "block_has_stimuli", "task", "trial_in_block", "stimulus_active", "stimulus_index",
                "pos_x", "pos_y", "pos_z",
                "quat_x", "quat_y", "quat_z", "quat_w",
                "euler_pitch_x_deg", "euler_yaw_y_deg", "euler_roll_z_deg",
                "angvel_x_rad_s", "angvel_y_rad_s", "angvel_z_rad_s",
                "accel_x_m_s2", "accel_y_m_s2", "accel_z_m_s2",
                "linvel_x_m_s", "linvel_y_m_s", "linvel_z_m_s",
                "angacc_x_rad_s2", "angacc_y_rad_s2", "angacc_z_rad_s2",
                "angvel_derived_x_rad_s", "angvel_derived_y_rad_s", "angvel_derived_z_rad_s",
                "accel_derived_x_m_s2", "accel_derived_y_m_s2", "accel_derived_z_m_s2",
                "src_angvel", "src_accel", "tracked");

            Trials = new CsvWriter(P("trials.csv"), TrialsHeader).MirrorTo(LslStreams.Trials, "onset_t_s");

            Events = new CsvWriter(P("events.csv"), EventsHeader).MirrorTo(LslStreams.Events, "t_s");

            // Fichier récapitulatif, au format de P<id>_<date>_essais.csv du pré-test (mêmes colonnes,
            // mêmes noms), avec en plus la phase, la condition, l'horodatage des stimuli et une ligne
            // de résultats par bloc (ligne = "bloc") après les lignes d'essais (ligne = "essai").
            Results = new CsvWriter(P("resultats.csv"), ResultsHeader).MirrorTo(LslStreams.Results, "onset_exp_s");

            var meta = new SessionMeta
            {
                participant = participantId,
                environment = Environment,
                seed = seed,
                startedLocal = DateTime.Now.ToString("o"),
                startUnixMs = StudyClock.UnixMs,
                device = SystemInfo.deviceModel,
                os = SystemInfo.operatingSystem,
                unityVersion = Application.unityVersion,
                appVersion = Application.version,
                refreshRateHz = XRRefreshRate(),
                config = cfg
            };
            File.WriteAllText(P("session.json"), JsonUtility.ToJson(meta, true));
            Event("session_start", 0, Folder);
            // écart d'horloge : lsl_time = t_s + lsl_minus_study_s (permet de relier les CSV au fichier XDF)
            Event("lsl", 0, LslStreams.Enabled
                ? "on;lsl_minus_study_s=" + LslStreams.OffsetSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                : "off");
            Debug.Log($"[VRStudy] Données enregistrées dans {Folder}");
        }

        public void Event(string name, int block, string detail = "")
        {
            Events.Add(StudyClock.UnixMs, "0.###").Add(StudyClock.Seconds).Add(name).Add(block).Add(detail).EndRow();
            Events.Flush();
        }

        public void FlushAll() { Imu.Flush(); Trials.Flush(); Events.Flush(); Results.Flush(); }

        public void Dispose()
        {
            Event("session_end", StudyState.Block);
            Imu.Dispose(); Trials.Dispose(); Events.Dispose(); Results.Dispose();
        }

        static float XRRefreshRate()
        {
            try
            {
                var displays = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(displays);
                foreach (var d in displays)
                    if (d.running && d.TryGetDisplayRefreshRate(out float hz)) return hz;
            }
            catch { }
            return 0f;
        }

        [Serializable]
        class SessionMeta
        {
            public string participant, environment, startedLocal, device, os, unityVersion, appVersion;
            public int seed;
            public double startUnixMs;
            public float refreshRateHz;
            public StudyConfig config;
        }
    }
}
