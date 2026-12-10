using System;
using UnityEngine;

namespace VRStudy
{
    public enum EnvironmentMode { NeutralRoom, Height }

    /// <summary>Les 5 conditions inter-sujets : chaque participant garde la même pour les blocs 2 et 4.</summary>
    public enum StimulusCondition
    {
        FrontSound = 0,           // son devant, sans vibration
        FrontSoundVibration = 1,  // son devant + vibration
        BackSound = 2,            // son derrière, sans vibration
        BackSoundVibration = 3,   // son derrière + vibration
        VibrationOnly = 4         // vibration seule
    }

    public enum VibrationOutput
    {
        UdpToPc,     // le Quest envoie un message réseau ; le PC joue explosion.wav sur sa sortie jack
        LocalAudio,  // explosion.wav joué par l'application elle-même (sortie audio du casque / de Link)
        PcLink       // application sur le PC Windows (Quest Link) : son HRTF du casque, chaise sur une 2e sortie
                     // du PC et trigger BIOPAC (boîtier MMBT-S) programmés pour le même instant (PcSync/)
    }

    /// <summary>
    /// Tous les paramètres du protocole. Modifiables dans l'inspecteur de StudySession.
    /// </summary>
    [Serializable]
    public class StudyConfig
    {
        // Tâche TNT 1-back, identique au pré-test (tnt_1back_pretest.py) :
        // un calcul s'affiche 2 s, puis une croix 1 s ; le participant appuie seulement si le
        // résultat est identique à celui du calcul précédent (6 cibles sur 20, jamais deux de suite).
        [Header("Structure")]
        public int blockCount = 5;
        public int trialsPerBlock = 20;
        public bool trainingBlock = true;            // 1 bloc d'entraînement sans son, avec score
        public float restDuration = 30f;             // s de repos "00 + 00" après chaque bloc

        [Header("Calculs (1-back sur le résultat)")]
        public float calcDuration = 2.0f;            // s d'affichage du calcul (fenêtre de réponse)
        public float fixationDuration = 1.0f;        // s de croix après chaque calcul
        public int targetsPerBlock = 6;

        [Header("Stimuli")]
        public int[] stimulusBlocks = { 2, 4 };      // numérotation 1..5
        [Tooltip("Le son démarre avec un calcul tiré au hasard parmi les essais [min, max], numérotés à partir de 0 comme dans le pré-test (3 à 10 : début entre 9 et 30 s).")]
        public int stimulusTrialMin = 3;
        public int stimulusTrialMax = 10;
        public float stimulusDuration = 1.0f;        // s pendant lesquels stimulus_active = 1 (son et explosion.wav : 1 s)

        [Header("Condition (inter-sujets)")]
        [Tooltip("Condition = (numéro de participant - 1) modulo 5, sauf si useConditionOverride.")]
        public bool useConditionOverride = false;
        public StimulusCondition conditionOverride = StimulusCondition.FrontSound;

        [Header("Son spatialisé (bruit blanc, cible 90 dB(A) au casque)")]
        [Tooltip("Bruit blanc de sursaut joué aux blocs 2 et 4. Coupé pour l'instant : cocher pour le réactiver (la vibration n'est pas concernée).")]
        public bool startleSoundEnabled = false;
        public float soundDistance = 1.5f;           // m devant / derrière la tête
        [Tooltip("Niveau visé au casque, en dB(A) LAFmax (sonomètre : pondération A, Fast, maximum maintenu). Information seulement : le niveau réel se règle avec les deux gains ci-dessous.")]
        public float targetLevelDbA = 90f;
        [Tooltip("Gain (dB) du bruit blanc joué devant. Réglé par l'écran de calibration du casque (enregistré sur le casque, prioritaire sur cette valeur).")]
        [Range(-40f, 9f)] public float soundGainFrontDb = 0f;
        [Tooltip("Gain (dB) du bruit blanc joué derrière (le filtrage HRTF change le niveau aux oreilles).")]
        [Range(-40f, 9f)] public float soundGainBackDb = 0f;
        [Tooltip("Met le volume média du Quest au maximum au début de chaque session : la calibration est faite à ce volume.")]
        public bool forceMaxSystemVolume = true;
        [Tooltip("Date de la dernière calibration enregistrée sur le casque (rempli automatiquement).")]
        public string soundCalibratedOn = "";

        [Header("Vibration (explosion.wav vers le jack)")]
        public VibrationOutput vibrationOutput = VibrationOutput.UdpToPc;
        public string pcAddress = "192.168.1.10";
        public int pcPort = 9050;
        [Range(0f, 1f)] public float vibrationLocalVolume = 1.0f;

        [Header("Synchro PC (Vibration Output = PcLink, build Windows + Quest Link)")]
        [Tooltip("Partie du nom Windows de la sortie audio de la chaise (ex. \"Realtek\", \"USB\"). Ne doit pas être la sortie par défaut.")]
        public string chairDeviceName = "Realtek";
        [Tooltip("WASAPI exclusif : latence faible et stable, aucun son Windows ne peut partir dans la chaise.")]
        public bool chairExclusive = true;
        public int chairBufferMs = 10;
        [Tooltip("Port du boîtier MMBT-S : \"auto\" (même règle que la v3) ou ex. \"COM5\".")]
        public string biopacPort = "auto";
        [Tooltip("Durée des impulsions vers le BIOPAC (ms). Doit couvrir au moins 2 échantillons AcqKnowledge.")]
        public float biopacPulseMs = 10f;
        [Tooltip("Marge (ms) entre la commande et le départ de la sortie la plus lente : une frame + un tampon audio.")]
        public float pcSyncLeadMs = 30f;
        public int pcSyncCalibrationClicks = 40;
        [Tooltip("Impulsion de synchro sur le canal 4 du BIOPAC (bit Marqueur du MMBT-S) toutes les ~N s pendant la session (intervalle tiré entre 0,8 et 1,2 × N). Sert à recaler le fichier LSL (XDF) sur le BIOPAC, dérive comprise. 0 = désactivé.")]
        public float biopacSyncPulseS = 10f;

        [Header("Option visuelle")]
        public bool platformTremor = false;          // tremblement visuel de la plateforme avec la vibration

        [Header("Enregistrement")]
        public bool logEveryFrame = true;            // sinon : imuSampleRateHz
        public float imuSampleRateHz = 72f;

        [Header("LSL (Lab Streaming Layer, enregistrement LabRecorder en XDF)")]
        [Tooltip("Ouvre les flux VRStudy_HeadIMU, _Events, _Trials, _Results et _Stimuli. Sans bibliothèque LSL (ex. Quest autonome), se désactive tout seul.")]
        public bool lslEnabled = true;
        [Tooltip("Fréquence annoncée du flux IMU (Hz). 0 = irrégulière : chaque échantillon garde l'instant réel de l'image (recommandé).")]
        public float lslImuNominalHz = 0f;
    }
}
