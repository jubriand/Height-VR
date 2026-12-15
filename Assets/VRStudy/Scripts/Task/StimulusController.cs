using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Planifie et déclenche les stimuli selon la condition du participant (5 conditions inter-sujets) :
    ///   son devant / son devant + vibration / son derrière / son derrière + vibration / vibration seule.
    ///
    /// Planification (pseudo-aléatoire reproductible), comme le pré-test : dans chaque bloc listé (2 et 4),
    /// un essai est tiré parmi les essais 3 à 10 ; le stimulus démarre en même temps que son calcul.
    ///
    /// Son : AudioSource 3D fixe dans la scène (SoundStage), à "soundDistance" de la chaise, à hauteur d'oreille.
    /// Son azimut est tiré dans un cône de ±"soundConeHalfAngle" autour de l'axe chaise-écran, derrière l'écran
    /// ou, en miroir, derrière la chaise. Il ne dépend pas de l'orientation de la tête. Pour distinguer devant/derrière, un spatialiseur HRTF est
    /// nécessaire (Meta XR Audio SDK conseillé) : sans lui, Unity ne fait qu'un panoramique gauche/droite.
    ///
    /// Vibration : explosion.wav envoyé vers le transducteur branché sur un jack, soit par le PC
    /// (message UDP, voir analysis/vibration_server.py), soit joué directement par l'application,
    /// soit (PcLink) programmé avec le son du casque et le trigger BIOPAC par PcStimulusSync.
    /// </summary>
    public class StimulusController : MonoBehaviour
    {
        public Vector2 onsetDelayRange = Vector2.zero; // s après l'apparition du calcul (pré-test : 0, son simultané)
        public float tremorAmplitude = 0.012f;   // m
        public float tremorFrequency = 14f;      // Hz

        public StimulusCondition Condition { get; private set; }
        /// <summary>Position de la dernière source sonore jouée (repère visuel de l'essai d'écoute).</summary>
        public Vector3 LastSourcePosition { get; private set; }
        /// <summary>État du spatialiseur relevé pendant le dernier son (affiché dans l'essai d'écoute).</summary>
        public static string LastHrtfInfo { get; private set; } = "";
        public bool HasSound => Condition != StimulusCondition.VibrationOnly && (cfg == null || cfg.startleSoundEnabled);
        public bool HasVibration => Condition == StimulusCondition.FrontSoundVibration ||
                                    Condition == StimulusCondition.BackSoundVibration ||
                                    Condition == StimulusCondition.VibrationOnly;
        public bool IsBack => Condition == StimulusCondition.BackSound || Condition == StimulusCondition.BackSoundVibration;
        /// <summary>Stimulus des blocs 2 et 4, pour le récapitulatif : "bruit_blanc_devant", "bruit_blanc_derriere+vibration", "vibration".</summary>
        public string Description => HasSound
            ? "bruit_blanc_" + (IsBack ? "derriere" : "devant") + (HasVibration ? "+vibration" : "")
            : "vibration";

        StudyConfig cfg;
        DataSession data;
        Transform rig;
        Vector3 rigRest;
        System.Random rng;
        readonly Dictionary<int, HashSet<int>> plan = new Dictionary<int, HashSet<int>>();
        readonly Dictionary<int, float> azimuths = new Dictionary<int, float>();   // azimut de la source, par bloc
        AudioSource soundSrc, vibSrc;
        AudioClip soundClip, vibClip;
        bool soundMissing;
        float requestedGainDb, appliedGainDb;
        int count;

        PcStimulusSync sync;
        bool PcLink => cfg != null && cfg.vibrationOutput == VibrationOutput.PcLink && sync != null;

        UdpClient udp;
        IPEndPoint pcEndPoint;
        Thread ackThread;
        volatile bool stopAck;
        readonly ConcurrentQueue<string> acks = new ConcurrentQueue<string>();

        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public static StimulusCondition ConditionFor(int participantNumber, StudyConfig cfg)
        {
            if (cfg.useConditionOverride) return cfg.conditionOverride;
            int k = ((participantNumber - 1) % 5 + 5) % 5;
            return (StimulusCondition)k;
        }

        /// <param name="data">null autorisé : mode test sur l'écran de départ (rien n'est enregistré)</param>
        public void Init(StudyConfig cfg, DataSession data, Transform platformRig, int seed, int trialsPerBlock,
                         StimulusCondition condition, AudioClip vibration)
        {
            this.cfg = cfg;
            this.data = data;
            Condition = condition;
            rig = platformRig;
            if (rig != null) rigRest = rig.localPosition;
            rng = new System.Random(seed ^ 0x5f3759df);

            // son du stimulus : uniquement le bruit blanc du pré-test, avec le gain calibré pour la direction
            requestedGainDb = IsBack ? cfg.soundGainBackDb : cfg.soundGainFrontDb;
            // + indice avant / arrière (bandes de Blauert) si frontBackCueDb > 0
            soundClip = HasSound ? StimulusAudio.Scaled(requestedGainDb, IsBack, cfg.frontBackCueDb, out appliedGainDb) : null;
            soundMissing = HasSound && soundClip == null;
            if (HasSound && appliedGainDb < requestedGainDb - 0.01f)
                Debug.LogWarning($"[VRStudy] Gain demandé {requestedGainDb:0.0} dB plafonné à {appliedGainDb:0.0} dB (crête -1 dBFS).");
            vibClip = vibration;

            var go = new GameObject("StimulusSound");
            go.transform.SetParent(transform, false);
            soundSrc = go.AddComponent<AudioSource>();
            soundSrc.playOnAwake = false;
            soundSrc.spatialBlend = 1f;
            soundSrc.spatialize = true;          // utilise le spatialiseur du projet (Meta XR Audio...)
            soundSrc.dopplerLevel = 0f;
            soundSrc.rolloffMode = AudioRolloffMode.Linear;
            soundSrc.minDistance = 1f;
            soundSrc.maxDistance = 30f;
            soundSrc.volume = 1f;                // le niveau est réglé par le gain appliqué au fichier

            vibSrc = gameObject.AddComponent<AudioSource>();
            vibSrc.playOnAwake = false;
            vibSrc.spatialBlend = 0f;
            vibSrc.volume = cfg.vibrationLocalVolume;

            if (HasVibration && cfg.vibrationOutput == VibrationOutput.UdpToPc) OpenUdp();
            if (cfg.vibrationOutput == VibrationOutput.PcLink)
            {
                sync = PcStimulusSync.Ensure(cfg);
                if (HasVibration && vibClip == null)
                    Debug.LogError("[VRStudy] PcLink : StudySession > Vibration Clip (explosion.wav) est vide, la chaise ne vibrera pas.");
            }

            if (data != null)
            {
                var azRng = AzimuthRng(seed);
                foreach (int b in cfg.stimulusBlocks)
                {
                    var chosen = PickTrials(trialsPerBlock);
                    plan[b] = chosen;
                    azimuths[b] = DrawAzimuth(azRng, cfg);
                    data.Event("stimulus_plan", b, "trials_in_block=" + string.Join(";", chosen.OrderBy(x => x)) +
                                                   (HasSound ? $";src_azimuth_deg={F(azimuths[b])}" : ""));
                }
                data.Event("stimulus_condition", 0,
                    $"condition={Condition};startle_sound_enabled={(cfg.startleSoundEnabled ? 1 : 0)};sound={(HasSound ? (IsBack ? "back" : "front") : "none")};vibration={(HasVibration ? 1 : 0)};" +
                    $"sound_clip={(HasSound ? (soundMissing ? "missing" : StimulusAudio.ClipName) : "none")};" +
                    $"sound_gain_requested_db={F(requestedGainDb)};sound_gain_applied_db={F(appliedGainDb)};" +
                    $"front_back_cue_db={F(cfg.frontBackCueDb)};sound_frame=scene;sound_cone_half_angle_deg={F(cfg.soundConeHalfAngle)};sound_distance_m={F(cfg.soundDistance)};" +
                    $"target_level_dba={F(cfg.targetLevelDbA)};calibrated_on={cfg.soundCalibratedOn};system_volume={AndroidVolume.Describe()};" +
                    $"vibration_clip={(vibClip != null ? vibClip.name : "none")};" +
                    $"vibration_output={cfg.vibrationOutput};spatializer={AudioSettings.GetSpatializerPluginName()}" +
                    (PcLink ? ";" + sync.Describe() : ""));
                if (soundMissing)
                    data.Event("stimulus_sound_missing", 0, StimulusAudio.ResourcePath);
            }
        }

        public bool BlockHasStimuli(int block) => plan.ContainsKey(block);

        /// <summary>Générateur propre aux azimuts : le tirage des essais (rng) reste celui des versions précédentes.</summary>
        public static System.Random AzimuthRng(int seed) => new System.Random(seed ^ 0x2545f491);

        /// <summary>Azimut uniforme dans [-demi-angle, +demi-angle], dans le repère de la scène.</summary>
        public static float DrawAzimuth(System.Random r, StudyConfig cfg) =>
            (float)(r.NextDouble() * 2.0 - 1.0) * cfg.soundConeHalfAngle;

        HashSet<int> PickTrials(int total)
        {
            // comme le pré-test (tnt_logic.sound_trial_candidates) : essai k (numéroté à partir de 0) tiré
            // dans [stimulusTrialMin, stimulusTrialMax], soit un début de calcul entre 9 et 30 s du bloc
            int lo = Mathf.Clamp(cfg.stimulusTrialMin, 0, Mathf.Max(0, total - 1));
            int hi = Mathf.Clamp(cfg.stimulusTrialMax, lo, Mathf.Max(0, total - 1));
            return new HashSet<int> { rng.Next(lo, hi + 1) };
        }

        /// <summary>Appelé par la tâche au début de chaque essai. Renvoie le délai prévu (s) ou -1.</summary>
        public float OnTrialStart(int block, int trialInBlock)
        {
            if (!plan.TryGetValue(block, out var set) || !set.Contains(trialInBlock)) return -1f;
            float delay = Mathf.Lerp(onsetDelayRange.x, onsetDelayRange.y, (float)rng.NextDouble());
            StartCoroutine(Fire(block, trialInBlock, delay, azimuths[block]));
            // PcLink : le stimulus physique part après la marge de programmation et la latence la plus longue
            return PcLink ? delay + (float)sync.ExpectedDelay() : delay;
        }

        /// <summary>Déclenchement manuel pour vérifier le matériel (écran de départ, touche T).</summary>
        /// <param name="azimuthDeg">azimut imposé (calibration : 0) ; null = au hasard dans le cône</param>
        public void TestNow(float? azimuthDeg = null) =>
            StartCoroutine(Fire(0, -1, 0f, azimuthDeg ?? DrawAzimuth(new System.Random(), cfg)));

        IEnumerator Fire(int block, int trialInBlock, float delay, float azimuthDeg)
        {
            double target = StudyClock.Seconds + delay;
            while (StudyClock.Seconds < target) yield return null;

            bool test = trialInBlock < 0;
            if (!test) count++;
            double onset = StudyClock.Seconds;

            // --- position de la source : cône devant / derrière, fixe dans la scène (indépendant du casque)
            Vector3 pos = Vector3.zero;
            string where = "";
            if (HasSound && soundClip != null)
            {
                pos = SoundStage.Position(IsBack, azimuthDeg, cfg.soundDistance);
                soundSrc.transform.position = pos;
                LastSourcePosition = pos;
                // src_azimuth_deg : dans la scène ; head_azimuth_deg : par rapport au regard à cet instant
                where = $"{(IsBack ? "back" : "front")};src_azimuth_deg={F(azimuthDeg)};head_azimuth_deg={F(SoundStage.HeadAzimuth(pos))};" +
                        $"src_x={F(pos.x)};src_y={F(pos.y)};src_z={F(pos.z)};gain_db={F(appliedGainDb)}" +
                        (Camera.main != null ? $";head_to_src_m={F(Vector3.Distance(Camera.main.transform.position, pos))}" : "");   // en marchant, la distance n'est plus fixe
            }

            string soundInfo = "none", vibInfo = "none";
            if (PcLink)
            {
                // son du casque, vibration et trigger BIOPAC programmés pour le même instant physique
                bool snd = HasSound && soundClip != null;
                bool vib = HasVibration && vibClip != null;
                onset = sync.Schedule(snd ? soundSrc : null, snd ? soundClip : null, vib ? vibClip : null, 0,
                                      test ? "test" : $"stim{count}");
                if (snd) soundInfo = where + ";scheduled";
                else if (HasSound) soundInfo = "missing_clip";
                vibInfo = vib ? "pc_link_scheduled" : (HasVibration ? "pc_link_missing_clip" : "none");
                while (StudyClock.Seconds < onset) yield return null;   // StudyState suit l'instant physique
            }
            else
            {
                // --- son spatialisé devant / derrière la tête
                if (HasSound && soundClip != null)
                {
                    soundSrc.PlayOneShot(soundClip, 1f);
                    soundInfo = where + $";system_volume={AndroidVolume.Describe()}";
                }
                else if (HasSound) soundInfo = "missing_clip";

                // --- vibration
                if (HasVibration)
                {
                    if (cfg.vibrationOutput == VibrationOutput.UdpToPc) vibInfo = SendUdp(test ? 0 : count);
                    else if (vibClip != null) { vibSrc.PlayOneShot(vibClip, 1f); vibInfo = "local"; }
                    else vibInfo = "local_missing_clip";
                }
            }

            if (!test)
            {
                StudyState.StimulusActive = true;
                StudyState.StimulusIndex = count;
                StudyState.LastStimulusOnset = onset;
            }

            if (data != null)
                data.Event(test ? "stimulus_test" : "stimulus_onset", block,
                    $"index={(test ? 0 : count)};trial_in_block={trialInBlock};condition={Condition};delay_s={F(delay)};sound={soundInfo};vibration={vibInfo}" +
                    (PcLink ? $";physical_onset_s={F(onset)}" : ""));

            bool tremor = cfg.platformTremor && HasVibration && rig != null;
            float dur = Mathf.Max(cfg.stimulusDuration, 0.05f);
            bool hrtfChecked = !(HasSound && soundClip != null);
            while (StudyClock.Seconds - onset < dur)
            {
                // preuve que le HRTF traite bien ce son : nombre de voix actives dans Meta XR Audio pendant la lecture
                if (!hrtfChecked && StudyClock.Seconds - onset > 0.1)
                {
                    hrtfChecked = true;
                    bool okVoices = soundSrc.GetSpatializerFloat(8, out float voices);   // P_READONLY_NUM_VOICES
                    string info = $"spatializer={AudioSettings.GetSpatializerPluginName()};spatialize={(soundSrc.spatialize ? 1 : 0)};" +
                                  $"hrtf_voices={(okVoices ? F(voices) : "unavailable")};playing={(soundSrc.isPlaying ? 1 : 0)}";
                    Debug.Log("[VRStudy] HRTF : " + info);
                    LastHrtfInfo = info;
                    data?.Event("stimulus_hrtf", block, info);
                }
                if (tremor)
                {
                    float u = (float)(StudyClock.Seconds - onset);
                    float env = Mathf.Exp(-3f * u / dur);
                    rig.localPosition = rigRest + new Vector3(Mathf.Sin(u * tremorFrequency * 6.283f),
                                                              Mathf.Sin(u * tremorFrequency * 1.3f * 6.283f + 1f),
                                                              Mathf.Sin(u * tremorFrequency * 0.8f * 6.283f + 2f)) * tremorAmplitude * env;
                }
                yield return null;
            }
            if (tremor) rig.localPosition = rigRest;
            if (!test)
            {
                StudyState.StimulusActive = false;
                if (data != null) data.Event("stimulus_offset", block, $"index={count}");
            }
        }

        // ------------------------------------------------------------------ vibration par le réseau
        void OpenUdp()
        {
            try
            {
                pcEndPoint = new IPEndPoint(IPAddress.Parse(cfg.pcAddress), cfg.pcPort);
                udp = new UdpClient(0);
                ackThread = new Thread(AckLoop) { IsBackground = true };
                ackThread.Start();
            }
            catch (Exception e)
            {
                Debug.LogError("[VRStudy] UDP vibration : " + e.Message);
                data?.Event("vibration_udp_error", 0, e.Message);
            }
        }

        string SendUdp(int index)
        {
            if (udp == null) return "udp_unavailable";
            string msg = $"VIB;{index};{F(StudyClock.UnixMs)}";
            try
            {
                byte[] b = Encoding.ASCII.GetBytes(msg);
                udp.Send(b, b.Length, pcEndPoint);
                return "udp_sent";
            }
            catch (Exception e) { return "udp_error:" + e.Message.Replace(';', ' ').Replace(',', ' '); }
        }

        // le PC répond "ACK;index;t_envoi_quest;t_lecture_pc" : on enregistre l'aller-retour
        void AckLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (!stopAck)
            {
                try
                {
                    byte[] r = udp.Receive(ref any);
                    acks.Enqueue(Encoding.ASCII.GetString(r) + ";received_unix_ms=" + F(StudyClock.UnixMs));
                }
                catch { if (stopAck) break; Thread.Sleep(10); }
            }
        }

        void Update()
        {
            while (acks.TryDequeue(out string a))
                data?.Event("vibration_ack", StudyState.Block, a);
        }

        void OnDestroy()
        {
            stopAck = true;
            try { udp?.Close(); } catch { }
        }
    }
}
