# VRStudy : pré-test en salle blanche et acquisition en hauteur (Meta Quest, Unity)

Un seul dossier de scripts qui construit **toute la scène à l'exécution** (aucun modèle 3D, texture ou son à importer), déroule la tâche TNT 1-back du pré-test et enregistre les données en CSV.

- **Acquisition (hauteur)** : plateforme de 2 m² (1,41 × 1,41 m) en porte-à-faux au bord du toit d'une tour de 300 m. Devant : un bureau debout et un écran avec la tâche. Autour : une ville procédurale de ~4 km de diamètre (quartier d'affaires dense, puis quartiers bas), routes, voitures qui circulent 300 m plus bas, brume au loin, vent. Le dos du participant donne sur le toit, avec un acrotère.
- **Pré-test (salle blanche)** : salle neutre de 5 × 5 m, même bureau, même écran, même tâche, mêmes fichiers. Pas de stimulus.

## 1. Installation dans Unity

Testé pour Unity 2022.3 LTS ou Unity 6, Built-in ou URP.

1. Projet Unity configuré pour Quest : plateforme Android, **XR Plug-in Management** avec *OpenXR* (profil Meta Quest) ou *Oculus*, ou bien le **Meta XR Core SDK**.
2. Copier le dossier `Assets/VRStudy` dans le dossier `Assets` du projet.
3. Dans une scène vide : ajouter un **XR Origin** (ou un *OVRCameraRig*) avec *Tracking Origin Mode = Floor*, à la position (0, 0, 0).
4. Menu **VR Study > Ajouter la session à la scène**.
5. Conseillé pour le build : dans l'inspecteur de `StudySession`, champ *Template Material*, glisser un matériau Lit du projet (par exemple le matériau URP/Lit par défaut). Sinon, ajouter `Universal Render Pipeline/Lit` (ou `Standard`) et `Skybox/Procedural` dans *Project Settings > Graphics > Always Included Shaders*, sinon la scène sera rose dans le casque.
6. **Son 3D** : installer un spatialiseur HRTF, par exemple le *Meta XR Audio SDK*, puis le choisir dans *Project Settings > Audio > Spatializer Plugin*. Sans spatialiseur, Unity ne fait qu'un panoramique gauche/droite, et **un son devant et un son derrière seraient identiques**.
7. Pour le mode vibration `UdpToPc` : *Player Settings > Android > Internet Access = Require*.
8. Désactiver tout autre éclairage ou skybox de la scène si tu veux le rendu prévu (le script règle le soleil, la brume et le ciel).
9. *Build and Run* sur le Quest.

Tous les paramètres du protocole sont dans l'inspecteur de `StudySession > Config` (nombre de blocs, durées, nombre de cibles, blocs avec stimuli, condition, vibration...). Ceux de la scène (hauteur de la tour, hauteur du bureau, garde-corps oui/non, nombre de voitures, volume du vent) sont dans `EnvironmentBuilder`.

## 2. Déroulé d'une passation

| Étape | Qui | Commande |
|---|---|---|
| Écran de départ : choisir le numéro de participant et la phase | expérimentateur | stick gauche haut/bas (participant), gauche/droite (salle blanche → hauteur → hauteur avec planche en verre), **X** pour valider |
| La plateforme se recentre sous le participant, l'enregistrement IMU démarre | | automatique |
| Tester son + vibration (écran de départ et habituation) | expérimentateur | grip gauche ou T |
| Calibrer le bruit blanc à 90 dB(A) (écran de départ, mode acquisition) | expérimentateur | clic du stick gauche ou E (section 5) |
| Phase d'habituation libre (« Regardez autour de vous ») | | **X** pour passer à la tâche |
| Consignes, puis entraînement, puis lancement des 5 blocs enchaînés | expérimentateur | **X** |
| Réponse du participant (résultat identique au précédent) | participant | **gâchette droite** ou A |
| Recentrer la plateforme à tout moment | expérimentateur | **Y** (ou R au clavier) |
| Arrêt d'urgence (sauvegarde puis quitte) | expérimentateur | Échap au clavier (en Link) ou bouton Meta |

Clavier (casque relié en Link) : F = réponse, Espace = X, R = recentrer, E = refaire l'entraînement, T = tester le stimulus, flèches = stick.

Le numéro de participant est mémorisé : en mode acquisition l'application propose le même participant que le dernier pré-test, en mode pré-test le suivant.

## 3. La tâche

C'est la tâche **TNT 1-back du pré-test** (`tnt_1back_pretest.py`), reprise à l'identique :

- Consignes, puis **1 bloc d'entraînement** sans son, suivi de 30 s de repos puis du score (cibles détectées, oublis, fausses alarmes). **X** pour continuer, **clic du stick gauche** (ou E) pour refaire l'entraînement.
- **5 blocs enchaînés** sans interruption. Chaque bloc compte 20 calculs : un calcul « a + b » ou « a − b » est affiché 2 s (opérandes et résultats multiples de 5 entre 10 et 90, aucune opération répétée dans le bloc : portage de `tnt_logic.py`), puis une croix 1 s, soit 60 s. Viennent ensuite 30 s de repos « 00 + 00 ».
- Le participant appuie sur la **gâchette droite** (ou A) **uniquement si le résultat est identique à celui du calcul précédent**. Il y a 6 cibles sur 20, jamais deux de suite, et une cible a toujours des opérandes différents du calcul précédent. Seuls les appuis faits pendant les 2 s du calcul comptent. Un appui pendant la croix est noté `late_response`.
- Issues : `hit`, `miss`, `false_alarm`, `correct_rejection`, et TR en ms.
- **Stimuli** : uniquement dans les **blocs 2 et 4**, **un par bloc**. Comme au pré-test, il démarre en même temps qu'un calcul tiré au hasard parmi les essais 3 à 10 (numérotés à partir de 0 comme dans le pré-test), soit un début entre 9 et 30 s du bloc. Le tirage est **reproductible** : la graine dépend du numéro de participant et de la phase, et elle est enregistrée.
- **Conditions (inter-sujets)** : chaque participant garde la même condition aux blocs 2 et 4. Elle est attribuée automatiquement par rotation : condition = (numéro − 1) modulo 5, soit 15/15/15/14/14 participants pour 73. On peut l'imposer dans l'inspecteur (*Use Condition Override*).

| # | Condition | Son | Vibration |
|---|---|---|---|
| 1 | `FrontSound` | devant | non |
| 2 | `FrontSoundVibration` | devant | oui |
| 3 | `BackSound` | derrière | non |
| 4 | `BackSoundVibration` | derrière | oui |
| 5 | `VibrationOnly` | aucun | oui |

- **Son** : uniquement le **bruit blanc** retenu à l'issue du pré-test (c'est lui qui provoque le plus de sursaut), `Assets/VRStudy/Resources/VRStudy/bruit_blanc.wav`, copie exacte de `pretest_TNT/sons/bruit_blanc.wav` (1000 ms, mono 16 bits 48 kHz, montée de 1 ms). La source est **fixe dans la scène**, à 1,5 m de la chaise et à hauteur d'oreille, quelle que soit l'orientation de la tête : son azimut est tiré au hasard à chaque stimulus dans un cône de **±30°** (*Sound Cone Half Angle*) autour de l'axe chaise-écran (0°), derrière l'écran (« devant ») ou dans le cône symétrique derrière la chaise (« derrière »). Le tirage est reproductible (même graine). `_events.csv` donne `src_azimuth_deg` (dans la scène, + = droite de la chaise) et `head_azimuth_deg` (par rapport au regard au moment du stimulus). La calibration se fait à 0°. Le son est joué à **90 dB(A) LAFmax au casque** après calibration (section 5). Il n'y a plus de son provisoire ni de champ *Stimulus Sound* : si le fichier manque, l'erreur est notée (`stimulus_sound_missing`).
- **Vibration** : `explosion.wav` (1 s) envoyé vers le transducteur branché sur un jack. Trois modes (*Config > Vibration Output*) :
  - `UdpToPc` (par défaut) : le Quest envoie un message réseau au PC, qui joue `explosion.wav` sur la sortie jack choisie avec `tools/vibration/serveur_vibration.ps1` (rien à installer ; gain 0,2 par défaut, `-Lister` affiche les sorties). Le PC renvoie un accusé de réception, ce qui permet de mesurer la latence (`vibration_ack` dans `_events.csv`). Le PC et le casque doivent être sur le même réseau Wi-Fi. Renseigne l'adresse IP du PC dans *Pc Address*.
  - `LocalAudio` : l'application joue elle-même `explosion.wav` (champ *Vibration Clip*). C'est utile si le transducteur est branché sur la sortie audio du casque ou du PC en Link. Attention : il reçoit alors aussi le son du stimulus.
  - `PcLink` : l'application tourne sur le PC Windows (Quest Link). Le son HRTF part au casque (écouteurs sur le jack du Quest), `explosion.wav` part sur une 2e sortie audio du PC (entité `VibrationChair`), et le boîtier MMBT-S marque le BIOPAC, le tout programmé pour le même instant après calibration des latences. Voir [docs/synchro_pc_link.md](docs/synchro_pc_link.md).
- **Option** : *Platform Tremor* ajoute un tremblement visuel de la plateforme pendant la vibration. Cette option est désactivée par défaut.
- **Tester le matériel** : sur l'écran de départ (mode acquisition), la gâchette latérale gauche (grip) ou la touche T joue le stimulus de la condition affichée. C'est aussi possible pendant la phase d'habituation, et c'est alors noté `stimulus_test` dans le journal.

## 4. Fichiers produits

Sur le Quest : `Android/data/<nom du paquet>/files/VRStudy/P007/` (visible depuis l'explorateur Windows quand le casque est branché en USB, ou `adb pull /sdcard/Android/data/<paquet>/files/VRStudy`). Dans l'éditeur : menu **VR Study > Ouvrir le dossier des données**.

Pour chaque passation, préfixe `P007_Height_20261123-151000` :

**`_imu.csv`** : une ligne par image affichée (72 à 120 Hz).

| Colonnes | Contenu |
|---|---|
| `unix_ms`, `t_s`, `frame`, `dt_s` | horodatage Unix (ms) et temps monotone de la session (s) |
| `phase`, `block`, `block_has_stimuli`, `task`, `trial_in_block` | où en est le protocole à cet instant |
| `stimulus_active`, `stimulus_index` | 1 pendant un stimulus, et son numéro |
| `pos_x/y/z` | position de la tête (m) |
| `quat_x/y/z/w`, `euler_pitch_x_deg`, `euler_yaw_y_deg`, `euler_roll_z_deg` | orientation sur les 3 axes |
| `angvel_x/y/z_rad_s` | vitesse angulaire fournie par le casque |
| `accel_x/y/z_m_s2` | accélération linéaire fournie par le casque |
| `linvel_*`, `angacc_*` | vitesse linéaire et accélération angulaire, si le runtime les fournit |
| `angvel_derived_*`, `accel_derived_*` | les mêmes grandeurs recalculées à partir de la pose (toujours remplies) |
| `src_angvel`, `src_accel`, `tracked` | d'où viennent les valeurs (`device`, `centereye` ou `none`) |

Repère : X à droite, Y en haut, Z vers l'avant (repère de tracking Unity, main gauche).

**`_trials.csv`** : une ligne par calcul. On y trouve la condition, le bloc, la présence de stimuli dans le bloc, l'entraînement oui/non, les opérandes et le résultat, la cible oui/non, la réponse et **`rt_ms`** (temps de réponse en ms depuis l'affichage du calcul), l'issue, l'appui tardif, `stimulus_in_trial` et le temps écoulé depuis le dernier stimulus.

**`_events.csv`** : début et fin de session, d'habituation et de blocs, plan des stimuli, chaque début et fin de stimulus, recentrages, retrait du casque (`app_paused`).

**`_resultats.csv`** : **le fichier récapitulatif**, au format de `P<id>_<date>_essais.csv` du pré-test (mêmes colonnes, mêmes noms), complété pour l'expérience VR. Il est écrit au fil de la session, donc rien n'est perdu en cas d'arrêt.

- `ligne = essai` : un calcul par ligne, avec `participant`, **`phase`** (`salle_blanche` pour l'entraînement en salle blanche, `hauteur` pour l'acquisition), `condition`, `block`, `block_name` (`entrainement`, `bloc1`…`bloc5`), `is_training`, `trial`, `operation`, `result`, `is_target`, `block_sound` (stimulus du bloc : `bruit_blanc_devant`, `bruit_blanc_derriere+vibration`, `vibration`…), `sound_on_trial`, `onset_unix_ms`, `onset_exp_s`, `responded`, `rt_ms`, `outcome`, et, sur l'essai du stimulus, **`stimulus_onset_unix_ms`** et `stimulus_onset_exp_s` (instant où le stimulus est envoyé) ainsi que `stimulus_from_calc_ms`.
- `ligne = bloc` : une ligne de **résultats par bloc** (entraînement compris), juste après ses essais : `n_trials`, `n_targets`, `hits`, `misses`, `false_alarms`, `correct_rejections`, `mean_rt_hits_ms`, et l'horodatage du stimulus du bloc.
- Pour retrouver exactement le tableau du pré-test : filtrer `ligne == "essai"`.

**`_session.json`** : tous les paramètres utilisés, la graine, le modèle de casque, la fréquence d'affichage.

Côté PC, `vibration_server.py` écrit aussi `vibration_<participant>_<date>.csv` avec l'heure de chaque vibration jouée.

Contrôle rapide après une passation : `python analysis/check_session.py dossier/P007` (fréquence IMU, trous, temps de réponse moyens par bloc et par condition).

## 5. Niveau du son : 90 dB(A) au casque

Le niveau au casque dépend de toute la chaîne : fichier, gain, spatialiseur HRTF, volume du Quest, écouteurs. Il se règle donc **dans le casque**, avec un sonomètre, et pas dans Unity. La mesure est la même qu'au pré-test, pour que « 90 dB » veuille dire la même chose dans les deux expériences.

**Ce qui est fixé par l'application**

- **Volume média du Quest au maximum** au lancement, à l'ouverture de la calibration et à chaque session (*Config > Force Max System Volume*). Le volume est enregistré à chaque stimulus (`system_volume=15/15` par exemple dans `_events.csv`). Ne pas toucher aux boutons de volume du casque pendant une passation.
- **Un gain en dB pour le son devant et un pour le son derrière** : le filtrage HRTF ne donne pas tout à fait le même niveau aux oreilles dans les deux directions. Le gain est appliqué aux échantillons, sans compression (import PCM). Il peut monter jusqu'à **+9,1 dB** (crête du fichier à -10,1 dBFS, plafond à -1 dBFS) et descendre jusqu'à -40 dB.
- Les deux gains sont **enregistrés sur le casque** par l'écran de calibration et l'emportent sur les valeurs de l'inspecteur. La date de calibration s'affiche sur l'écran de départ.

**Matériel**

- Le sonomètre du pré-test : pondération **A**, constante **Fast**, **maximum maintenu** (LAFmax).
- Les **mêmes écouteurs filaires** qu'au pré-test, branchés sur la prise jack 3,5 mm du Quest 3. Les haut-parleurs intégrés à la sangle sont ouverts : le niveau à l'oreille y dépend de la position de la sangle, et ils atteignent difficilement 90 dB(A) sans distorsion. Si tu les utilises quand même, calibre avec le casque porté (tête artificielle ou micro à l'entrée du conduit) et note-le.
- Le même couplage micro / écouteur qu'au pré-test (idéalement un coupleur ou une oreille artificielle IEC 60318-4 ; sinon, le micro du sonomètre au centre de l'oreillette, plaqué de la même façon).

**Procédure (5 minutes, à refaire au début de chaque journée de passation ou après tout changement d'écouteurs)**

1. Lancer l'application, mode **Acquisition (hauteur)** sur l'écran de départ.
2. **Clic du stick gauche** (ou E en Link) : écran *Calibration du son*. Vérifier que la ligne du bas affiche le volume au maximum (par exemple `Volume Quest 15/15`).
3. **Gâchette droite** : le bruit blanc est rejoué toutes les 3 s (re-appuyer pour arrêter). Le **grip gauche** le joue une seule fois. C'est exactement la même chaîne que pendant l'expérience (source 3D à 1,5 m, spatialiseur).
4. Direction **Devant** (le curseur `>`) : **stick haut/bas** pour changer le gain par pas de 0,5 dB, jusqu'à lire **90,0 dB(A) ± 0,5** au sonomètre. Remettre le maximum maintenu à zéro avant chaque lecture.
5. **Stick gauche/droite** : direction **Derrière**, même réglage.
6. Contrôler l'autre oreille : l'écart doit rester sous 1 dB (la source est dans l'axe, les deux oreilles reçoivent à peu près le même niveau).
7. **X** : enregistrer (le **clic du stick** ressort sans enregistrer).

Si 90 dB(A) n'est pas atteint au gain maximal (+9,1 dB), les écouteurs ne sont pas assez sensibles : en changer, ou ajouter un petit amplificateur casque, puis recalibrer.

**Vérifier après coup** dans `_events.csv` :

- la ligne `stimulus_condition` donne `sound_clip=bruit_blanc`, `sound_gain_requested_db`, `sound_gain_applied_db` (différents seulement si le gain a été plafonné), `target_level_dba=90`, `calibrated_on` et `system_volume` ;
- chaque `stimulus_onset` redonne `gain_db` et `system_volume` au moment exact du son ;
- `_session.json` contient aussi les deux gains et la date de calibration.

Exposition : deux bruits de 1 s à 90 dB(A) par passation (plus les essais de calibration côté expérimentateur), très en dessous des valeurs limites d'exposition au bruit.


## 5 bis. Planche en verre, ambiance discrète, avant / arrière (15/12/2026)

- **Planche en verre** : 3e mode de l'écran de départ, « Acquisition (hauteur, planche en verre) ». Même ville, même plateforme, mêmes stimuli que la scène hauteur ; le plancher de la plateforme et la planche d'accès sont en verre feuilleté transparent (shader `VRStudy/Glass` : reflet de la ville, tranche verte, poussière légère). Les poutres passent sur les côtés pour laisser voir le vide sous la chaise. Fichiers : phase `hauteur_verre`, environnement `HeightGlass`. Réglages : `EnvironmentBuilder > glassPlatform / glassPlank / glassDirt`.
- **Ambiance discrète** (`CityAmbienceSoft`, l'ancienne `CityAmbience` est conservée : décocher `softAmbience` pour la retrouver) : rumeur lointaine, vent doux grave, klaxons rares étouffés, goélands au loin, sans bruit large bande. Niveau fixé en RMS : `softAmbienceDbfs` = -46 dBFS, environ 30 dB sous le bruit blanc.
- **Devant / derrière** : le spatialiseur Meta XR Audio (HRTF générique) est actif ; chaque son l'atteste dans les événements (`stimulus_hrtf`, `hrtf_voices` ≥ 1). Avec un HRTF générique et la tête immobile, les confusions devant / derrière restent fréquentes (≈ 28 % en moyenne, ≈ 7 % quand la tête bouge). `frontBackCueDb` (6 dB par défaut, 0 = HRTF seul) ajoute au bruit blanc les bandes directionnelles de Blauert (≈ 4 kHz : devant ; ≈ 1 kHz et 11 kHz : derrière). **Refaire la calibration 90 dB(A) devant et derrière après tout changement de ce réglage.** Le timbre diffère alors entre les deux conditions : à mentionner comme limite.
- L'essai d'écoute (gâchette droite sur l'écran de départ en hauteur) enregistre maintenant chaque réponse dans `VRStudy/essai_ecoute.csv` (source, réponse, juste, réglage de l'indice, état du HRTF).
- Vérifications sans casque (éditeur) : `HrtfCheck.Run` (il faut une sortie audio Windows active : sur Tourapidité le 15/12 aucune sortie ne tournait, test non abouti) enregistre le son reçu pour 8 directions avec et sans spatialiseur, `AudioReport.Run` en tire les spectres et les niveaux d'ambiance (Logs/audio_report.txt, WAV à écouter).

## 6. Limites à connaître

- **IMU** : le Quest ne donne pas accès aux mesures brutes de l'accéléromètre et du gyroscope (≈1 kHz). Les valeurs enregistrées sont celles du système de tracking (fusion IMU + caméras), à la fréquence d'affichage. Avec le plugin OpenXR, l'accélération et parfois la vitesse angulaire du casque ne sont pas exposées : les colonnes `*_derived_*` prennent alors le relais (voir `src_accel` / `src_angvel`). Si tu as besoin de l'accélération fournie par le casque, utilise le plugin *Oculus* (XR Plug-in Management) plutôt qu'OpenXR.
- **Temps de réponse** : les boutons sont lus une fois par image, donc la précision est d'une image (≈11 ms à 90 Hz). Pour 90 Hz : *OVRManager* ou *Meta XR > Display Frequency*.
- **Tremblement visuel (option)** : seule la plateforme virtuelle bouge, jamais la caméra, pour ne pas provoquer de cybercinétose.
- **Latence de la vibration en UdpToPc** : Wi-Fi et sortie audio du PC, généralement entre 5 et 30 ms. Elle est mesurée à chaque stimulus par l'aller-retour (`vibration_ack`). À vérifier une fois avec un micro ou un accéléromètre sur le transducteur.
- Le code n'a pas pu être compilé ici : signale-moi toute erreur de compilation, je corrige.

## 5 ter. Déplacement réel dans la scène en verre (15/12/2026)

- Version 3 validée conservée : étiquette git `v3-verre-validee`, APK `build/VRStudy_verre_v3_validee_20261215.apk`.
- `EnvironmentBuilder.glassFreeWalk` (coché) : dans la scène en verre, le recentrage cale le sol virtuel sur le sol réel
  du Quest au lieu de la hauteur d'yeux assise. Si la tête est à moins de 0,9 m ou plus de 2,2 m du sol, le calage
  assis est gardé et un avertissement est écrit dans le journal (refaire le réglage du sol).
- Recentrer (Y) **assis sur la vraie chaise, face à l'écran**. Le bord du toit est à environ 3,6 m derrière le centre de la chaise.
- Limite du Quest en mode « à l'échelle d'une pièce » ; en mode stationnaire la scène est interrompue hors du petit cercle.
- `recenter` enregistre aussi `y` et `free_walk` ; `stimulus_onset` enregistre `head_to_src_m`. Le son reste calé sur la
  chaise : « devant / derrière » et 90 dB(A) ne sont valables que si le participant est assis au moment du stimulus.
- APK à part : `-executeMethod QuestSetup.BuildVariant -vrstudySuffix marche` (fr.phd.vrstudy.marche).
