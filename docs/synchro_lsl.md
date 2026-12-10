# Synchro LSL : TNT, IMU du Quest, stimuli et BIOPAC dans un seul fichier

L'application publie ses données en **Lab Streaming Layer (LSL)**. **LabRecorder**, sur le PC Windows 11, les enregistre dans un seul fichier **XDF**, avec les autres flux LSL éventuels (BITalino via OpenSignals, autre capteur). Le BIOPAC (Windows 7, rien d'installé) reste relié par le boîtier MMBT-S. `tools/lsl/xdf_vers_csv.py` recale ensuite le XDF sur le temps AcqKnowledge grâce aux impulsions TTL.

Les CSV habituels (`_imu.csv`, `_trials.csv`, `_events.csv`, `_resultats.csv`, `sync_log.csv`) sont toujours écrits. LSL en est une copie horodatée sur une horloge commune.

## 1. Les flux

| Flux LSL | Type | Contenu | Horodatage |
|---|---|---|---|
| `VRStudy_HeadIMU` | MoCap, 27 voies float32 | position, quaternion, Euler, vitesse angulaire, accélération (casque et recalculées), `tracked`, `block`, `trial_in_block`, `stimulus_active`, `stimulus_index` | image affichée (même instant que `_imu.csv`) |
| `VRStudy_Events` | Markers, texte | chaque ligne de `_events.csv` : blocs, `calc_onset`, `response`, `stimulus_onset`, recentrages... | colonne `t_s` |
| `VRStudy_Trials` | TNT, texte | chaque ligne de `_trials.csv` : calcul, cible, réponse, `rt_ms`, issue | début du calcul (`onset_t_s`) |
| `VRStudy_Results` | TNT, texte | chaque ligne de `_resultats.csv` (format du pré-test) | début du calcul, ou écriture pour les lignes « bloc » |
| `VRStudy_Stimuli` | Markers, texte | chaque ligne de `sync_log.csv` (mode PcLink) | commandes : **instant physique visé** du stimulus ; `chair_start`, `trigger_sent` : instant réel |

- Les flux texte contiennent la ligne CSV telle quelle. Les noms de colonnes sont dans la description du flux (`desc/columns`). `xdf_vers_csv.py` les relit.
- Tout est horodaté avec l'horloge de l'application (`StudyClock`), convertie vers l'horloge LSL. Une donnée n'est jamais datée à son arrivée dans LabRecorder, mais à l'instant où elle a eu lieu.
- `_events.csv` reçoit en début de session une ligne `lsl` qui donne l'écart `lsl_minus_study_s` : `temps LSL = t_s + écart`. On peut ainsi relier les CSV au XDF même sans LabRecorder.
- Les flux s'ouvrent dès le lancement de l'application (écran de départ), pour qu'on puisse les cocher dans LabRecorder avant la session.

**Impulsion de synchro sur le canal 4.** En mode PcLink, pendant la session (hors écran de départ), l'application envoie une impulsion sur le **bit Marqueur du MMBT-S (canal 4 d'AcqKnowledge, la touche M de la v3)** toutes les 8 à 12 s (*Config > Biopac Sync Pulse S*, 10 par défaut, 0 = désactivé). Les deux stimuli de la session ne suffisent pas à recaler les horloges : celle du PC et celle du MP150 dérivent de quelques dizaines de ppm, soit 20 à 40 ms sur 15 min. L'intervalle est irrégulier pour que l'appariement soit sans ambiguïté.

## 2. Installation (PC Windows 11)

1. **Paquet Unity** : `Packages/manifest.json` déclare `com.labstreaminglayer.lsl4unity` (LSL4Unity, version figée). Unity le télécharge depuis GitHub à l'ouverture du projet : il faut **Git pour Windows** installé (git-scm.com) et Unity redémarré après l'installation de Git. Le paquet contient `lsl.dll` pour Windows x64.
2. **LabRecorder** : télécharger le zip Windows de la dernière version sur <https://github.com/labstreaminglayer/App-LabRecorder/releases>, le décompresser (pas d'installation). Autoriser LabRecorder et l'application dans le pare-feu Windows (réseau privé) à la première ouverture.
3. **Python** (analyse) : `pip install pyxdf numpy pandas`.

Rien n'est installé sur le PC Windows 7.

**Quest autonome (Android)** : LSL4Unity ne fournit pas `liblsl.so` pour Android. L'application détecte l'absence de la bibliothèque, affiche un avertissement et continue avec les CSV seuls. Pour LSL en autonome, il faudrait ajouter un `liblsl.so` arm64 et passer par le Wi-Fi.

## 3. Déroulé d'une séance

1. PC Win7 : AcqKnowledge, canaux 4 et 5 (et 6, 7) visibles. **Lancer l'enregistrement en premier.**
2. PC Win11 : lancer l'application (mode PcLink). La console indique `LSL : 5 flux VRStudy_* ouverts`.
3. LabRecorder : *Update*, cocher les 5 flux `VRStudy_*` (et les autres capteurs LSL), nom de fichier `P007_hauteur.xdf`, **Start**.
4. Vérification de latence (V, 20 clics), puis la session.
5. Fin : **Stop** dans LabRecorder, puis arrêter AcqKnowledge et exporter en texte (*File > Save As > Text*).

LabRecorder n'enregistre que ce qui est envoyé après qu'il a démarré (Start) : il doit tourner avant la validation du participant (X), qui ouvre la session. Ce qui part avant est quand même dans les CSV.

## 4. Analyse

```
python tools/lsl/xdf_vers_csv.py P007_hauteur.xdf                     # un CSV par flux, colonne lsl_s
python tools/lsl/xdf_vers_csv.py P007_hauteur.xdf --acq P007.txt      # affiche les colonnes de l'export
python tools/lsl/xdf_vers_csv.py P007_hauteur.xdf --acq P007.txt --sync 3 --trig 4
```

Avec `--acq`, chaque CSV reçoit `biopac_s`, le temps depuis le début de l'enregistrement AcqKnowledge. L'échantillon BIOPAC correspondant est `round(biopac_s × fs)`. Le script apparie les impulsions envoyées (lignes `trigger_sent` du flux `VRStudy_Stimuli`) avec les fronts des canaux 4 et 5. Il ajuste un décalage et une dérive, puis affiche les résidus. Ils doivent rester sous ~2 ms. Le résultat est écrit dans `recalage.json`.

Test sans matériel :

```
python tools/lsl/simuler_xdf.py sim          # sim.xdf + sim_acq.txt, BIOPAC lancé 42,7 s avant, dérive 35 ppm
python tools/lsl/xdf_vers_csv.py sim.xdf --acq sim_acq.txt --sync 0 --trig 1
```

Le script retrouve le décalage à 0,3 ms près et la dérive à 0,2 ppm près, avec des résidus sous 1 ms (fs = 1 kHz).

## 5. Ce que valent les horodatages

| Donnée | Instant daté | Écart avec l'événement réel |
|---|---|---|
| Stimulus (son casque, chaise, trigger) | instant physique visé, après compensation des latences | celui de la vérification V (cible < 25 ms entre sorties) |
| Impulsions BIOPAC | envoi USB réel | ~1 ms (latence USB constante, absorbée par le recalage) |
| IMU du Quest | image Unity (`onBeforeRender`) | pose prédite par le runtime pour l'affichage : quelques ms |
| Calcul TNT affiché | image où Unity affiche le calcul | + latence d'affichage Link (non mesurée ; une photodiode sur l'écran du casque la donnerait) |
| Réponse (gâchette) | image où Unity voit l'appui | ± 1 image (11 ms à 90 Hz) |

Les temps de réaction `rt_ms` sont calculés dans Unity, sur une seule horloge. LSL ne les modifie pas.
