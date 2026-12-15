using System;
using UnityEngine;

namespace VRStudy
{
    /// <summary>Salle blanche (pré-test), hauteur (plateforme en bois), hauteur avec plancher et planche en verre.</summary>
    public enum EnvironmentMode { NeutralRoom, Height, HeightGlass }

    public static class EnvironmentModes
    {
        /// <summary>Vrai pour les deux scènes en hauteur (bois et verre) : même ville, mêmes stimuli.</summary>
        public static bool IsHeight(this EnvironmentMode m) => m == EnvironmentMode.Height || m == EnvironmentMode.HeightGlass;
        /// <summary>Nom de phase dans les fichiers : salle_blanche, hauteur, hauteur_verre.</summary>
        public static string PhaseName(this EnvironmentMode m) =>
            m == EnvironmentMode.Height ? "hauteur" : m == EnvironmentMode.HeightGlass ? "hauteur_verre" : "salle_blanche";
        public static string Label(this EnvironmentMode m) =>
            m == EnvironmentMode.Height ? "Acquisition (hauteur)" : m == EnvironmentMode.HeightGlass ? "Acquisition (hauteur, planche en verre)" : "Pré-test (salle blanche)";
        /// <summary>Mode suivant (+1) ou précédent (-1) : salle blanche, hauteur, hauteur verre.</summary>
        public static EnvironmentMode Cycle(this EnvironmentMode m, int step) => (EnvironmentMode)((((int)m + step) % 3 + 3) % 3);
    }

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
        [Tooltip("Distance (m) entre la position nominale de la tête (assis sur la chaise) et la source. Doit dépasser l'écran.")]
        public float soundDistance = 1.5f;
        [Tooltip("Demi-angle (degrés) du cône où la source est tirée au hasard, dans le repère de la scène : 0 = de la chaise vers l'écran. Devant : -30 à +30 ; derrière : cône symétrique. 0 = toujours dans l'axe.")]
        [Range(0f, 80f)] public float soundConeHalfAngle = 30f;
        [Tooltip("Niveau visé au casque, en dB(A) LAFmax (sonomètre : pondération A, Fast, maximum maintenu). Information seulement : le niveau réel se règle avec les deux gains ci-dessous.")]
        public float targetLevelDbA = 90f;
        [Tooltip("Gain (dB) du bruit blanc joué devant. Réglé par l'écran de calibration du casque (enregistré sur le casque, prioritaire sur cette valeur).")]
        [Range(-40f, 9f)] public float soundGainFrontDb = 0f;
        [Tooltip("Gain (dB) du bruit blanc joué derrière (le filtrage HRTF change le niveau aux oreilles).")]
        [Range(-40f, 9f)] public float soundGainBackDb = 0f;
        [Tooltip("Indice avant / arrière ajouté au bruit blanc avant le HRTF (bandes directionnelles de Blauert : 4 kHz devant, 1 kHz derrière), en dB. 0 = HRTF seul. Refaire la calibration après un changement.")]
        [Range(0f, 12f)] public float frontBackCueDb = 6f;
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

        [Header("Option visuelle")]
        public bool platformTremor = false;          // tremblement visuel de la plateforme avec la vibration

        [Header("Enregistrement")]
        public bool logEveryFrame = true;            // sinon : imuSampleRateHz
        public float imuSampleRateHz = 72f;
    }
}
