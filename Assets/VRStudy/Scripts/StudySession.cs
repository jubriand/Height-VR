using System.Collections;
using UnityEngine;

namespace VRStudy
{
    /// <summary>
    /// Point d'entrée : à poser sur un GameObject vide dans une scène qui contient un XR Origin
    /// (Tracking Origin Mode = Floor). Tout le reste est créé à l'exécution.
    ///
    /// Écran de départ (sur l'écran virtuel du bureau) :
    ///   stick gauche haut/bas  : numéro du participant
    ///   stick gauche gauche/droite : Pré-test (salle blanche) ou Acquisition (hauteur)
    ///   X : valider (recentre la plateforme sur le participant et ouvre les fichiers)
    /// Pendant la session : X lance chaque bloc, Y (ou R) recentre, Échap arrête proprement.
    /// </summary>
    public class StudySession : MonoBehaviour
    {
        public EnvironmentMode startMode = EnvironmentMode.Height;
        public StudyConfig config = new StudyConfig();
        [Tooltip("Distance (m) entre la tête et le centre de la plateforme lors du recentrage : le participant se tient un peu en arrière du centre, face au bureau.")]
        public float standOffset = 0.25f;
        [Tooltip("Un matériau Lit de ton projet (URP/Lit ou Standard). Conseillé pour le build Quest.")]
        public Material templateMaterial;
        [Tooltip("explosion.wav (1 s, Load Type = Decompress On Load), utilisé si Vibration Output = LocalAudio ou PcLink (joué sur la sortie audio de la chaise). En UdpToPc, c'est le PC qui le joue.")]
        public AudioClip vibrationClip;

        EnvironmentBuilder env;
        TaskDisplay display;
        DataSession data;
        HeadImuLogger imu;
        int participant;
        EnvironmentMode mode;
        bool running;
        StimulusController stimRef;

        const string PrefKey = "VRStudy_lastParticipant";
        const string PrefGainFront = "VRStudy_soundGainFrontDb";
        const string PrefGainBack = "VRStudy_soundGainBackDb";
        const string PrefCalibDate = "VRStudy_soundCalibratedOn";

        void Start()
        {
            // la calibration faite dans le casque est prioritaire sur les valeurs de l'inspecteur
            if (PlayerPrefs.HasKey(PrefGainFront)) config.soundGainFrontDb = PlayerPrefs.GetFloat(PrefGainFront);
            if (PlayerPrefs.HasKey(PrefGainBack)) config.soundGainBackDb = PlayerPrefs.GetFloat(PrefGainBack);
            config.soundCalibratedOn = PlayerPrefs.GetString(PrefCalibDate, "");
            if (config.forceMaxSystemVolume) AndroidVolume.SetMax();
            if (FindObjectOfType<StudyInput>() == null) gameObject.AddComponent<StudyInput>();
            // la caméra suit la tête (sinon le décor reste collé au regard)
            var mainCam = Camera.main;
            if (mainCam != null && mainCam.GetComponent<HeadPoseDriver>() == null) mainCam.gameObject.AddComponent<HeadPoseDriver>();
            ControllerTracker.Ensure(mainCam);   // manettes visibles dans les mains
            env = gameObject.GetComponent<EnvironmentBuilder>();
            if (env == null) env = gameObject.AddComponent<EnvironmentBuilder>();
            if (templateMaterial != null) env.templateMaterial = templateMaterial;
            mode = startMode;
            // acquisition = même participant que le pré-test qui vient d'avoir lieu ; pré-test = participant suivant
            int last = PlayerPrefs.GetInt(PrefKey, 0);
            participant = mode.IsHeight() ? Mathf.Max(1, last) : last + 1;
            BuildEnvironment();
            StartCoroutine(Setup());
        }

        void BuildEnvironment()
        {
            env.mode = mode;
            env.Build();
            // repère du son : tête nominale au-dessus de la chaise (même géométrie que Recenter), axe vers l'écran
            SoundStage.Attach(env.WorldRoot, env.seated ? new Vector3(0f, env.seatHeight + seatedEyeAboveSeat, env.chairZ)
                                                        : new Vector3(0f, 1.6f, -standOffset));
            if (display != null) Destroy(display.gameObject);
            display = new GameObject("TaskDisplay").AddComponent<TaskDisplay>();
            display.Init(env.ScreenAnchor, env.screenSize);
        }

        IEnumerator Setup()
        {
            StudyState.Phase = "setup";
            StimulusController tester = null;
            // place la chaise sous le participant dès que le casque est suivi
            double tAuto = StudyClock.Seconds + 1.0;
            bool autoCentered = false;
            while (true)
            {
                var cond = StimulusController.ConditionFor(participant, config);
                string phase = mode.Label();
                string condText = mode.IsHeight() ? $"\nCondition {(int)cond + 1} : {ConditionLabel(cond)}{(config.startleSoundEnabled ? "" : " (bruit blanc coupé)")}" : "";
                string calib = mode.IsHeight()
                    ? (string.IsNullOrEmpty(config.soundCalibratedOn) ? "\n<size=58>Son non calibré</size>"
                                                                      : $"\n<size=58>Son calibré le {config.soundCalibratedOn}</size>")
                    : "";
                display.Show($"Participant  P{participant:000}\n{phase}{condText}{calib}", 0.5f);
                if (mode.IsHeight())
                    display.Hints(H(StudyAction.Up, "participant / mode"), H(StudyAction.Redo, "clic : calibrer le son"),
                                  H(StudyAction.Test, "tester son + vibration"), H(StudyAction.Yes, "essai d'écoute devant / derrière"),
                                  H(StudyAction.Next, "commencer"), H(StudyAction.Recenter, "recentrer (assis bien droit)"));
                else
                    display.Hints(H(StudyAction.Up, "participant / mode"), H(StudyAction.Next, "commencer"), H(StudyAction.Recenter, "recentrer (assis bien droit)"));
                yield return null;
                if (!autoCentered && StudyClock.Seconds > tAuto && HeadTracked()) { Recenter(); autoCentered = true; }
                var inp = StudyInput.Instance;
                if (inp.Down(StudyAction.Up)) participant++;
                if (inp.Down(StudyAction.Down)) participant = Mathf.Max(1, participant - 1);
                if (inp.Down(StudyAction.Left) || inp.Down(StudyAction.Right))  // salle blanche -> hauteur -> hauteur verre
                {
                    mode = mode.Cycle(inp.Down(StudyAction.Left) ? -1 : 1);
                    BuildEnvironment();
                    Recenter();
                }
                if (inp.Down(StudyAction.Test) && mode.IsHeight())
                {
                    if (tester != null) Destroy(tester.gameObject);
                    tester = new GameObject("StimulusTester").AddComponent<StimulusController>();
                    tester.Init(config, null, env.PlatformRig, 0, 0, cond, vibrationClip);
                    tester.TestNow();
                }
                if (inp.Down(StudyAction.Yes) && mode.IsHeight())
                {
                    if (tester != null) Destroy(tester.gameObject);
                    yield return ListeningTrial();
                    continue;
                }
                if (inp.Down(StudyAction.Redo) && mode.IsHeight())
                {
                    if (tester != null) Destroy(tester.gameObject);
                    yield return CalibrateSound();
                    continue;
                }
                if (inp.Down(StudyAction.Next)) break;
            }
            if (tester != null) Destroy(tester.gameObject);
            PlayerPrefs.SetInt(PrefKey, participant);
            PlayerPrefs.Save();
            yield return RunSession();
        }

        /// <summary>
        /// Écran de calibration du bruit blanc (procédure dans le README, section « Niveau du son ») :
        /// le son est joué par exactement la même chaîne que pendant l'expérience (source 3D à 1,5 m,
        /// spatialiseur, volume Quest au maximum). L'expérimentateur lit le sonomètre et ajuste le gain
        /// jusqu'à 90 dB(A) LAFmax, pour le son devant puis pour le son derrière.
        ///   Grip gauche (T) : jouer une fois        Gâchette droite (F) : lecture répétée toutes les 3 s
        ///   Stick haut/bas : gain ±0,5 dB           Stick gauche/droite : devant / derrière
        ///   X (Espace) : enregistrer et revenir     Clic du stick (E) : revenir sans enregistrer
        /// </summary>
        IEnumerator CalibrateSound()
        {
            float front = config.soundGainFrontDb, back = config.soundGainBackDb;
            bool isBack = false, repeat = false;
            double nextPlay = 0;
            StimulusController player = null;
            if (config.forceMaxSystemVolume) AndroidVolume.SetMax();
            yield return null;   // ne pas relire l'appui qui a ouvert cet écran

            while (true)
            {
                var inp = StudyInput.Instance;
                if (inp.Down(StudyAction.Up)) { if (isBack) back += 0.5f; else front += 0.5f; }
                if (inp.Down(StudyAction.Down)) { if (isBack) back -= 0.5f; else front -= 0.5f; }
                front = Mathf.Clamp(front, -40f, StimulusAudio.MaxGainDb);
                back = Mathf.Clamp(back, -40f, StimulusAudio.MaxGainDb);
                if (inp.Down(StudyAction.Left) || inp.Down(StudyAction.Right)) isBack = !isBack;
                if (inp.Down(StudyAction.Yes)) { repeat = !repeat; nextPlay = 0; }

                bool play = inp.Down(StudyAction.Test) || (repeat && StudyClock.Seconds >= nextPlay);
                if (play)
                {
                    nextPlay = StudyClock.Seconds + 3.0;
                    var cfg = JsonUtility.FromJson<StudyConfig>(JsonUtility.ToJson(config));
                    cfg.soundGainFrontDb = front;
                    cfg.soundGainBackDb = back;
                    cfg.startleSoundEnabled = true;   // la calibration joue toujours le bruit blanc
                    if (player != null) Destroy(player.gameObject);
                    player = new GameObject("SoundCalibration").AddComponent<StimulusController>();
                    player.Init(cfg, null, null, 0, 0,
                                isBack ? StimulusCondition.BackSound : StimulusCondition.FrontSound, null);
                    player.TestNow(0f);   // calibration dans l'axe : mesure répétable
                }

                string F1(float v) => v.ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture);
                string missing = StimulusAudio.Available ? "" : "\n<color=red>bruit_blanc.wav introuvable</color>";
                display.Show(
                    $"Calibration du son : cible {config.targetLevelDbA:0} dB(A) LAFmax\n" +
                    $"{(isBack ? "   Devant " + F1(front) + " dB\n> Derrière " + F1(back) + " dB" : "> Devant " + F1(front) + " dB\n   Derrière " + F1(back) + " dB")}\n" +
                    $"<size=58>Volume Quest {AndroidVolume.Describe()}   gain max {F1(StimulusAudio.MaxGainDb)} dB" +
                    $"{(repeat ? "   lecture répétée" : "")}</size>{missing}",
                    0.45f);
                display.Hints(H(StudyAction.Test, "jouer"), H(StudyAction.Yes, "lecture répétée"),
                              H(StudyAction.Up, "gain / devant-derrière"), H(StudyAction.Redo, "clic : annuler"),
                              H(StudyAction.Next, "enregistrer"));

                if (inp.Down(StudyAction.Next))
                {
                    config.soundGainFrontDb = front;
                    config.soundGainBackDb = back;
                    config.soundCalibratedOn = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    PlayerPrefs.SetFloat(PrefGainFront, front);
                    PlayerPrefs.SetFloat(PrefGainBack, back);
                    PlayerPrefs.SetString(PrefCalibDate, config.soundCalibratedOn);
                    PlayerPrefs.Save();
                    Debug.Log($"[VRStudy] Calibration enregistrée : devant {front:0.0} dB, derrière {back:0.0} dB, volume {AndroidVolume.Describe()}");
                    break;
                }
                if (inp.Down(StudyAction.Redo)) break;
                yield return null;
            }
            if (player != null) Destroy(player.gameObject);
            yield return null;   // l'appui sur X ne doit pas aussi lancer la session
        }

        static ControllerHints.Hint H(StudyAction a, string label) => new ControllerHints.Hint(a, label);

        /// <summary>
        /// Essai d'écoute (écran de réglage en hauteur, gâchette droite) : test à l'aveugle de la localisation
        /// devant / derrière, avec les gains calibrés et exactement la même chaîne que pendant l'expérience.
        ///   Gâchette droite : bruit blanc au hasard (devant ou derrière)
        ///   Stick haut / bas : réponse « devant » / « derrière » (puis la bonne réponse s'affiche et un repère
        ///                      lumineux apparaît là où était la source)
        ///   Grip gauche : rejouer le même son      X : revenir
        /// Fonctionne même si le bruit blanc est coupé dans le protocole. Rien n'est enregistré dans les données.
        /// </summary>
        IEnumerator ListeningTrial()
        {
            var cfg = JsonUtility.FromJson<StudyConfig>(JsonUtility.ToJson(config));
            cfg.startleSoundEnabled = true;
            if (config.forceMaxSystemVolume) AndroidVolume.SetMax();
            var rnd = new System.Random();
            StimulusController p = null;
            int played = 0, correct = 0;
            bool? isBack = null;       // son en attente de réponse
            float azimuth = 0f;        // gardé pour « rejouer »
            string feedback = "";
            double markerUntil = 0;
            var marker = MakeMarker();
            yield return null;   // ne pas relire l'appui qui a ouvert cet écran

            while (true)
            {
                var inp = StudyInput.Instance;
                bool play = false;
                if (inp.Down(StudyAction.Yes)) { isBack = rnd.Next(2) == 1; azimuth = StimulusController.DrawAzimuth(rnd, cfg); play = true; feedback = ""; marker.SetActive(false); }
                if (inp.Down(StudyAction.Test) && isBack.HasValue) play = true;
                if (play)
                {
                    if (p != null) Destroy(p.gameObject);
                    p = new GameObject("SoundTrial").AddComponent<StimulusController>();
                    p.Init(cfg, null, null, 0, 0, isBack.Value ? StimulusCondition.BackSound : StimulusCondition.FrontSound, null);
                    p.TestNow(azimuth);
                }
                bool ansFront = inp.Down(StudyAction.Up), ansBack = inp.Down(StudyAction.Down);
                if ((ansFront || ansBack) && isBack.HasValue && p != null)
                {
                    played++;
                    bool ok = ansBack == isBack.Value;
                    if (ok) correct++;
                    feedback = $"<color={(ok ? "#3fd46b" : "#ff6a5a")}>{(ok ? "Juste" : "Faux")}</color> : le son venait de {(isBack.Value ? "DERRIÈRE" : "DEVANT")}";
                    marker.transform.position = p.LastSourcePosition;
                    marker.SetActive(true);
                    markerUntil = StudyClock.Seconds + 3.0;
                    Debug.Log($"[VRStudy] Essai d'écoute : son {(isBack.Value ? "derrière" : "devant")}, réponse {(ansBack ? "derrière" : "devant")} ({correct}/{played})");
                    SaveListeningAnswer(isBack.Value, azimuth, ansBack, ok, cfg.frontBackCueDb);
                    isBack = null;
                }
                if (marker.activeSelf && StudyClock.Seconds > markerUntil) marker.SetActive(false);

                string state = isBack.HasValue ? "Où était le son ?  (stick haut = devant, bas = derrière)"
                                               : (feedback.Length > 0 ? feedback : "Gâchette droite : jouer un son au hasard");
                string hrtf = StimulusController.LastHrtfInfo.Contains("hrtf_voices=")
                    ? "\n<size=40>HRTF Meta XR Audio : " + (StimulusController.LastHrtfInfo.Contains("hrtf_voices=0;") || StimulusController.LastHrtfInfo.Contains("unavailable") ? "<color=#ff6a5a>inactif ?</color>" : "actif") +
                      $"   indice avant/arrière {cfg.frontBackCueDb:0} dB</size>" : "";
                display.Show($"Essai d'écoute devant / derrière\n<size=58>{state}\nScore : {correct} / {played}</size>{hrtf}", 0.45f);
                display.Hints(H(StudyAction.Yes, "son au hasard"), H(StudyAction.Up, "haut : devant / bas : derrière"),
                              H(StudyAction.Test, "rejouer"), H(StudyAction.Next, "revenir"));
                if (inp.Down(StudyAction.Next)) break;
                yield return null;
            }
            if (p != null) Destroy(p.gameObject);
            Destroy(marker);
            yield return null;   // l'appui sur X ne doit pas aussi lancer la session
        }

        /// <summary>
        /// Ajoute chaque réponse de l'essai d'écoute à VRStudy/essai_ecoute.csv (dossier de l'application) : le taux
        /// de confusions devant / derrière peut ainsi être rapporté par participant et par réglage de l'indice.
        /// </summary>
        void SaveListeningAnswer(bool back, float azimuthDeg, bool answeredBack, bool correct, float cueDb)
        {
            try
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "VRStudy");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "essai_ecoute.csv");
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (!System.IO.File.Exists(path))
                    System.IO.File.WriteAllText(path, "date,participant,phase,source,azimut_deg,reponse,juste,indice_db,gain_devant_db,gain_derriere_db,hrtf\n");
                System.IO.File.AppendAllText(path, string.Join(",",
                    System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), $"P{participant:000}", mode.PhaseName(),
                    back ? "derriere" : "devant", azimuthDeg.ToString("0.#", ci), answeredBack ? "derriere" : "devant", correct ? 1 : 0,
                    cueDb.ToString("0.#", ci), config.soundGainFrontDb.ToString("0.#", ci), config.soundGainBackDb.ToString("0.#", ci),
                    StimulusController.LastHrtfInfo.Replace(',', ' ')) + "\n");
            }
            catch (System.Exception e) { Debug.LogWarning("[VRStudy] essai_ecoute.csv : " + e.Message); }
        }

        /// <summary>Repère lumineux (haut-parleur stylisé) montré à l'emplacement de la source après la réponse.</summary>
        static GameObject MakeMarker()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "SoundSourceMarker";
            go.transform.localScale = Vector3.one * 0.14f;
            var m = MaterialFactory.Lit(new Color(1f, 0.75f, 0.2f), 0.5f);
            MaterialFactory.SetEmission(m, null, new Color(1f, 0.7f, 0.2f) * 2f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go;
        }

        static bool HeadTracked()
        {
            var cam = Camera.main;
            if (cam == null) return false;
            var d = cam.GetComponent<HeadPoseDriver>();
            return d == null || d.Tracking;
        }

        public static string ConditionLabel(StimulusCondition c)
        {
            switch (c)
            {
                case StimulusCondition.FrontSound: return "son devant";
                case StimulusCondition.FrontSoundVibration: return "son devant + vibration";
                case StimulusCondition.BackSound: return "son derrière";
                case StimulusCondition.BackSoundVibration: return "son derrière + vibration";
                default: return "vibration seule";
            }
        }

        IEnumerator RunSession()
        {
            string pid = $"P{participant:000}";
            int seed = participant * 1009 + (mode.IsHeight() ? 500 : 0);
            data = new DataSession(pid, mode, config, seed);
            running = true;
            Recenter();

            imu = gameObject.AddComponent<HeadImuLogger>();
            imu.logEveryFrame = config.logEveryFrame;
            imu.sampleRateHz = config.imuSampleRateHz;
            imu.Session = data;

            StimulusController stim = null;
            if (mode.IsHeight())   // pas de stimulus dans la salle neutre
            {
                stim = new GameObject("Stimuli").AddComponent<StimulusController>();
                stim.Init(config, data, env.PlatformRig, seed, config.trialsPerBlock,
                          StimulusController.ConditionFor(participant, config), vibrationClip);
                stimRef = stim;
                data.Condition = stim.Condition.ToString();
            }

            // temps d'habituation libre à l'environnement avant le premier bloc
            StudyState.Phase = "baseline";
            data.Event("baseline_start", 0);
            display.Show("Bienvenue\n\nRegardez autour de vous", 0.4f);
            display.Hints(H(StudyAction.Next, "commencer la tâche"), H(StudyAction.Recenter, "recentrer"));
            yield return null;
            while (!StudyInput.Instance.Down(StudyAction.Next)) yield return null;
            display.Hints();
            data.Event("baseline_end", 0);

            var task = gameObject.AddComponent<CognitiveTask>();
            task.Init(config, data, display, stim, seed);
            yield return task.Run();

            data.Event("task_end", 0);
            display.Hints();
            display.Show("Fin de l'expérience\n\nMerci !", 0.4f, "Vous pouvez retirer le casque");
            // on continue d'enregistrer l'IMU quelques secondes, puis on ferme
            double t0 = StudyClock.Seconds;
            while (StudyClock.Seconds - t0 < 5.0) yield return null;
            Close();
        }

        void Update()
        {
            var inp = StudyInput.Instance;
            if (inp == null) return;
            if (inp.Down(StudyAction.Recenter)) Recenter();
            if (running && inp.Down(StudyAction.Test) && StudyState.Phase == "baseline" && stimRef != null) stimRef.TestNow();
            if (inp.Down(StudyAction.Abort) && running)
            {
                data.Event("aborted", StudyState.Block);
                Close();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        /// <summary>
        /// Place la plateforme sous les pieds du participant et oriente le bureau face à lui.
        /// On déplace le monde, jamais la caméra : les données IMU restent dans le repère de tracking.
        /// </summary>
        [Tooltip("Hauteur des yeux (m) au-dessus de l'assise pour une personne assise bien droite.")]
        public float seatedEyeAboveSeat = 0.78f;

        public void Recenter()
        {
            var cam = Camera.main;
            if (cam == null || env.WorldRoot == null) return;
            Vector3 fwd = cam.transform.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 head = cam.transform.position;
            // assis : la tête est au-dessus de la chaise, elle-même en arrière du centre de la plateforme
            Vector3 c = head + fwd * (env.seated ? -env.chairZ : standOffset);
            // hauteur : assis bien droit, les yeux à seatedEyeAboveSeat au-dessus de l'assise, quelle que soit
            // la taille du participant ou l'origine du suivi (debout : le sol réel reste le sol)
            float y = env.seated ? head.y - (env.seatHeight + seatedEyeAboveSeat) : 0f;
            y = Mathf.Clamp(y, -1.2f, 1.2f);
            // déplacement réel : sol virtuel = sol réel, pour que la marche et la position debout soient justes.
            // Si la hauteur de tête est impossible (sol du Quest mal réglé), on garde le calage assis.
            bool floorOk = head.y > 0.9f && head.y < 2.2f;
            if (env.FreeWalk && floorOk) y = 0f;
            else if (env.FreeWalk) Debug.LogWarning($"[VRStudy] Sol du Quest incohérent (tête à {head.y:0.00} m) : calage assis utilisé. Refaire le réglage du sol dans le casque.");
            env.WorldRoot.position = new Vector3(c.x, y, c.z);
            env.WorldRoot.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            if (data != null)
                data.Event("recenter", StudyState.Block,
                    $"x={c.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)};" +
                    $"z={c.z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)};" +
                    $"y={y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)};free_walk={(env.FreeWalk ? 1 : 0)};" +
                    $"yaw={env.WorldRoot.eulerAngles.y.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}");
        }

        void Close()
        {
            if (!running) return;
            running = false;
            if (imu != null) imu.Session = null;
            data.Dispose();
            Debug.Log($"[VRStudy] Session fermée : {data.Folder}");
        }

        void OnApplicationQuit() => Close();
    }
}
