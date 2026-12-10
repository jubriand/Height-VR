using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Bits du boîtier MMBT-S et canaux AcqKnowledge (channel_map.json de la v3 : canal = bit + 1).
    /// Les bits 1 à 3 gardent leur sens de la v3 ; les bits 4 à 6 servent aux stimuli.
    /// </summary>
    public static class BiopacMarkers
    {
        public const byte RecStop  = 1 << 1;   // canal 2 (v3)
        public const byte Phase    = 1 << 2;   // canal 3 (v3)
        public const byte Marqueur = 1 << 3;   // canal 4 (v3, touche M)
        public const byte Stimulus = 1 << 4;   // canal 5 : début physique du stimulus (et clics de calibration)
        public const byte Casque   = 1 << 5;   // canal 6 : le stimulus contient le son du casque
        public const byte Chaise   = 1 << 6;   // canal 7 : le stimulus contient la vibration
    }

    /// <summary>Latences relatives (ms) mesurées par tools/pc_sync/analyse_latence.py (trigger = 0).</summary>
    [Serializable]
    public class PcSyncLatencies
    {
        public float headsetMs, chairMs, triggerMs;
        public float headsetSdMs, chairSdMs;
        public string measuredOn = "";
    }

    /// <summary>
    /// Mode « Vibration Output = PcLink » : l'application tourne sur le PC Windows 11, le Quest est relié
    /// par le câble Link. Un appel Schedule() programme pour le même instant physique :
    ///   (1) le son HRTF du casque (AudioSource spatialisée, Meta XR Audio, sortie par défaut = casque Link,
    ///       écouteurs branchés sur le jack du Quest) ;
    ///   (2) la vibration (entité VibrationChair : 2e sortie audio du PC → ampli → chaise) ;
    ///   (3) les bits du boîtier MMBT-S vers le BIOPAC.
    /// Chaque sortie est lancée en avance de sa latence mesurée (latences.json). Calibration : touches
    /// C (mesure, sans compensation) et V (vérification, avec), sur l'écran de départ.
    /// </summary>
    public class PcStimulusSync : MonoBehaviour
    {
        public static PcStimulusSync Instance { get; private set; }

        public VibrationChair Chair { get; private set; }
        public BiopacTriggerBox Trigger { get; private set; }
        public PcSyncLatencies Lat { get; private set; } = new PcSyncLatencies();
        public bool LatenciesLoaded { get; private set; }
        public string LatencyPath => Path.Combine(Application.persistentDataPath, "VRStudy", "latences.json");
        public bool Calibrating { get; private set; }

        StudyConfig cfg;
        StreamWriter log;
        AudioSource clickSrc;
        AudioClip headClick, chairClick;
        int counter;

        static string F(double v) => double.IsNaN(v) ? "" : v.ToString("0.######", CultureInfo.InvariantCulture);

        /// <summary>Crée (une seule fois) la chaise et le boîtier, persistants entre les scènes et les sessions.</summary>
        public static PcStimulusSync Ensure(StudyConfig cfg)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("PcStimulusSync");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PcStimulusSync>();
            Instance.Setup(cfg);
            return Instance;
        }

        void Setup(StudyConfig c)
        {
            cfg = c;
            var chairGo = new GameObject("VibrationChair");
            chairGo.transform.SetParent(transform, false);
            Chair = chairGo.AddComponent<VibrationChair>();
            Chair.Open(cfg.chairDeviceName, cfg.chairExclusive, cfg.chairBufferMs);

            Trigger = gameObject.AddComponent<BiopacTriggerBox>();
            Trigger.portName = cfg.biopacPort;
            Trigger.pulseMs = cfg.biopacPulseMs;
            Trigger.Open();

            LoadLatencies();

            string dir = Path.Combine(Application.persistentDataPath, "VRStudy");
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, "sync_log.csv");
            bool fresh = !File.Exists(p);
            log = new StreamWriter(p, true) { AutoFlush = true };
            if (fresh) log.WriteLine("event,kind,mask,label,t_call_s,t_onset_s,t_cmd_s,t_actual_s,late_ms,compensated,unix_ms");
            Chair.OnStarted += (id, sched, act, late) => Write(-1, "chair_start", 0, "#" + id, double.NaN, double.NaN, sched, act, late, true);
#if UNITY_STANDALONE_WIN
            Trigger.OnSent += e => Write(-1, "trigger_sent", e.Mask, "", double.NaN, double.NaN, e.Scheduled, e.Sent, (e.Sent - e.Scheduled) * 1000, true);
#endif

            // source spatialisée pour les clics de calibration : même chaîne que le stimulus
            var g = new GameObject("CalibrationClick");
            g.transform.SetParent(transform, false);
            clickSrc = ConfigureHeadsetSource(g.AddComponent<AudioSource>());
            headClick = Burst("clic_casque", 1000f, 20f);
            chairClick = Burst("clic_chaise", 80f, 40f);
        }

        /// <summary>Réglages communs de la source du casque (identiques à StimulusController).</summary>
        public static AudioSource ConfigureHeadsetSource(AudioSource s)
        {
            s.playOnAwake = false; s.spatialBlend = 1f; s.spatialize = true; s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 1f; s.maxDistance = 30f; s.volume = 1f;
            return s;
        }

        public void LoadLatencies()
        {
            LatenciesLoaded = false;
            Lat = new PcSyncLatencies();
            try
            {
                if (File.Exists(LatencyPath))
                {
                    Lat = JsonUtility.FromJson<PcSyncLatencies>(File.ReadAllText(LatencyPath));
                    LatenciesLoaded = true;
                    Debug.Log($"[VRStudy] Latences ({Lat.measuredOn}) : casque {Lat.headsetMs:0.0} ms, chaise {Lat.chairMs:0.0} ms, trigger {Lat.triggerMs:0.0} ms");
                }
                else Debug.LogWarning($"[VRStudy] {LatencyPath} absent : pas de compensation. Lancer la calibration (C puis V).");
            }
            catch (Exception e) { Debug.LogError("[VRStudy] latences.json illisible : " + e.Message); }
        }

        /// <summary>Délai entre l'appel et le stimulus physique (s).</summary>
        public double ExpectedDelay(bool compensate = true) =>
            cfg.pcSyncLeadMs / 1000.0 + (compensate ? Math.Max(Lat.headsetMs, Math.Max(Lat.chairMs, Lat.triggerMs)) / 1000.0 : 0);

        public string Describe() =>
            $"chair_device={Chair.DeviceName};chair_mode={Chair.Mode};default_device={Chair.DefaultDeviceName};" +
            $"biopac_port={(Trigger.IsReady ? Trigger.OpenedPort : "none")};latencies={(LatenciesLoaded ? $"{F(Lat.headsetMs)}/{F(Lat.chairMs)}/{F(Lat.triggerMs)}@{Lat.measuredOn}" : "none")};lead_ms={F(cfg.pcSyncLeadMs)}";

        /// <summary>
        /// Programme le stimulus. headset : source spatialisée déjà placée (null = pas de son) ;
        /// chairClip : vibration (null = pas de vibration). mask = 0 : bits automatiques.
        /// Renvoie l'instant physique visé (StudyClock.Seconds).
        /// </summary>
        public double Schedule(AudioSource headset, AudioClip headClip, AudioClip chairClip, byte mask, string label, bool compensate = true)
        {
            double now = StudyClock.Seconds;
            double dsp = AudioSettings.dspTime;
            bool hasHead = headset != null && headClip != null;
            bool hasChair = chairClip != null;
            if (mask == 0) mask = (byte)(BiopacMarkers.Stimulus | (hasHead ? BiopacMarkers.Casque : 0) | (hasChair ? BiopacMarkers.Chaise : 0));

            double lh = compensate ? Lat.headsetMs / 1000.0 : 0, lc = compensate ? Lat.chairMs / 1000.0 : 0, lt = compensate ? Lat.triggerMs / 1000.0 : 0;
            double onset = now + ExpectedDelay(compensate);
            int ev = ++counter;
            if (hasHead)
            {
                double t = onset - lh;
                headset.clip = headClip;
                headset.PlayScheduled(dsp + (t - now));
                Write(ev, "headset_cmd", mask, label, now, onset, t, double.NaN, double.NaN, compensate);
            }
            if (hasChair)
            {
                double t = onset - lc;
                int id = Chair.Schedule(chairClip, t);
                Write(ev, id >= 0 ? "chair_cmd" : "chair_unavailable", mask, label + "#" + id, now, onset, t, double.NaN, double.NaN, compensate);
            }
            {
                double t = onset - lt;
                Trigger.Schedule(mask, t);
                Write(ev, Trigger.IsReady ? "trigger_cmd" : "trigger_unavailable", mask, label, now, onset, t, double.NaN, double.NaN, compensate);
            }
            return onset;
        }

        void Write(int ev, string kind, int mask, string label, double tCall, double tOnset, double tCmd, double tActual, double late, bool comp)
        {
            string row = $"{ev},{kind},{mask},{label},{F(tCall)},{F(tOnset)},{F(tCmd)},{F(tActual)},{(double.IsNaN(late) ? "" : late.ToString("0.00", CultureInfo.InvariantCulture))},{(comp ? 1 : 0)},{F(StudyClock.UnixMs)}";
            log?.WriteLine(row);
            // flux LSL VRStudy_Stimuli : commande horodatée à l'instant physique visé, départ réel sinon
            LslStreams.PushSyncRow(row, tOnset, tActual);
        }

        // ------------------------------------------------------------------ calibration (C / V)
        void Update()
        {
            SyncPulseTick();
            if (Calibrating || StudyState.Phase != "setup") return;
            if (KeyDown('c')) StartCoroutine(Calibrate(false));
            else if (KeyDown('v')) StartCoroutine(Calibrate(true));
        }

        // ------------------------------------------------------------------ impulsions de synchro (canal 4)
        double nextSyncPulse = -1;

        /// <summary>
        /// Pendant la session (hors écran de départ), une impulsion sur le bit Marqueur (canal 4) toutes les
        /// ~biopacSyncPulseS secondes, à intervalle irrégulier pour que l'appariement avec le BIOPAC soit
        /// sans ambiguïté. Chaque envoi réel part dans sync_log.csv et dans le flux LSL VRStudy_Stimuli
        /// (trigger_sent, masque 8) : tools/lsl/xdf_vers_csv.py s'en sert pour recaler le XDF sur le BIOPAC.
        /// </summary>
        void SyncPulseTick()
        {
            if (cfg.biopacSyncPulseS <= 0 || Trigger == null || !Trigger.IsReady || Calibrating) return;
            if (StudyState.Phase == "setup") { nextSyncPulse = -1; return; }
            double now = StudyClock.Seconds;
            if (nextSyncPulse < 0) nextSyncPulse = now + 1.0;
            if (now < nextSyncPulse) return;
            double t = now + 0.02;
            Trigger.Schedule(BiopacMarkers.Marqueur, t);
            Write(-1, "sync_pulse_cmd", BiopacMarkers.Marqueur, "sync", now, t, t, double.NaN, double.NaN, false);
            nextSyncPulse = now + cfg.biopacSyncPulseS * UnityEngine.Random.Range(0.8f, 1.2f);
        }

        static bool KeyDown(char k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null) return k == 'c' ? kb.cKey.wasPressedThisFrame : kb.vKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(k == 'c' ? KeyCode.C : KeyCode.V);
#else
            return false;
#endif
        }

        IEnumerator Calibrate(bool compensate)
        {
            Calibrating = true;
            if (compensate) LoadLatencies();
            int n = cfg.pcSyncCalibrationClicks;
            Debug.Log($"[VRStudy] Calibration {(compensate ? "VÉRIFICATION (avec compensation)" : "MESURE (sans compensation)")} : {n} clics. AcqKnowledge doit enregistrer.");
            for (int i = 0; i < n; i++)
            {
                var cam = Camera.main;
                Vector3 head = cam != null ? cam.transform.position : Vector3.up * 1.2f;
                Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
                fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
                clickSrc.transform.position = head + fwd * cfg.soundDistance;
                Schedule(clickSrc, headClick, chairClick, BiopacMarkers.Stimulus, compensate ? "verif" : "calib", compensate);
                yield return new WaitForSeconds(UnityEngine.Random.Range(1.2f, 1.8f));
            }
            Debug.Log("[VRStudy] Calibration terminée : arrêter AcqKnowledge, exporter en texte, lancer analyse_latence.py.");
            Calibrating = false;
        }

        static AudioClip Burst(string name, float hz, float ms)
        {
            int sr = AudioSettings.outputSampleRate;
            int n = Mathf.CeilToInt(ms / 1000f * sr), up = Mathf.Max(1, (int)(0.0002f * sr)), down = (int)(0.002f * sr);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float env = Mathf.Min(1f, i / (float)up) * Mathf.Min(1f, (n - i) / (float)down);
                d[i] = 0.5f * env * Mathf.Cos(2 * Mathf.PI * hz * i / sr);   // démarre au maximum : front net
            }
            var c = AudioClip.Create(name, n, 1, sr, false);
            c.SetData(d, 0);
            return c;
        }

        void OnDestroy() { log?.Dispose(); if (Instance == this) Instance = null; }
    }
}
