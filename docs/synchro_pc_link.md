# Variante Quest Link : son HRTF au casque, chaise vibrante et BIOPAC synchronisés

L'application tourne sur le **PC Windows 11** et le Quest 3 lui est relié par le **câble Link (USB-C)**. Dans ce mode (`Vibration Output = PcLink`), un seul appel programme, pour le **même instant physique** :

1. **le son HRTF** : AudioSource spatialisée (Meta XR Audio) → sortie Windows par défaut = casque Link → **écouteurs branchés sur le jack du Quest** ;
2. **la vibration** : l'entité `VibrationChair` (objet Unity) joue `explosion.wav` sur une **2e sortie audio du PC** (jack ou carte son USB) → ampli → chaise ;
3. **les marqueurs BIOPAC** : boîtier NeuroSpec **MMBT-S** de la v3 (USB) → MP150 → AcqKnowledge sur le PC Windows 7 (rien à y installer).

Chaque sortie est lancée en avance de sa **latence mesurée** (`latences.json`), pour que les trois arrivent ensemble. Objectif : moins de 50 ms entre les sorties ; la calibration le vérifie.

```
 Participant : Quest 3 (image) + écouteurs sur le jack du Quest (son HRTF)
                 │ câble Link USB-C
 PC Windows 11 (Unity, Vibration Output = PcLink)
   ├─ sortie par défaut « Oculus Virtual Audio Device » ──► Quest ──► jack ──► écouteurs
   │                                                                   └─(Y, calibration)─► BIOPAC
   ├─ 2e sortie (jack du PC, WASAPI exclusif) ──► ampli ──► chaise
   │                                         └─(Y)──► INISO ──► BIOPAC
   └─ USB ──► MMBT-S ──► MP150 (canaux 5, 6, 7) ──► PC Windows 7 (AcqKnowledge)
```

## 1. Pourquoi Meta XR Audio pour le HRTF

Le projet l'utilise déjà (`com.meta.xr.sdk.audio` 209, *Spatializer Plugin = Meta XR Audio*) et la calibration à 90 dB(A) a été faite avec lui. Il fonctionne aussi sous Windows : en Link, le participant entend **le même filtrage HRTF** que dans le build Quest, calculé sur le PC et transmis au casque par le câble. Steam Audio aurait demandé de changer de HRTF et de tout recalibrer, sans gain pour un son unique devant ou derrière.

## 2. Matériel et branchements

| Liaison | Remarque |
|---|---|
| Quest 3 → PC : câble Link USB-C (USB 3) | Pas d'Air Link : il passe par le Wi-Fi. |
| Écouteurs filaires → jack 3,5 mm du Quest | Les mêmes qu'au pré-test. En Link, le son du PC sort par le jack du Quest. |
| Câble en **Y** sur le jack du Quest : écouteurs + BIOPAC | Seulement pour mesurer la latence du casque (section 5), **sans participant**. Pendant une séance, retirer la branche BIOPAC, ou la faire passer par un INISO. |
| Jack du PC → ampli de la chaise, avec un Y vers le BIOPAC (INISO) | La ligne de la chaise reste enregistrée à chaque séance. |
| PC → boîtier MMBT-S (USB) → MP150 → PC Windows 7 | Le montage de la v3, sans modification. |

## 3. Réglages sur le PC Windows 11

1. **Meta Quest Link** : app installée, Link activé dans le casque, sortie audio VR = casque.
2. **Son Windows** :
   - sortie **par défaut** = `Headset Earphones (Oculus Virtual Audio Device)` (nom variable), volume à **100 %** ;
   - sortie de la chaise : Propriétés > Avancé > cocher « Autoriser les applications à prendre le contrôle exclusif », désactiver les améliorations audio ;
   - sons système : « Aucun son ».
   - Unity choisit la sortie par défaut **au lancement** et ne suit pas ses changements : activer Link d'abord, Unity ensuite. Au démarrage, la console liste les sorties et signale une erreur si la chaise et le casque tombent sur la même.
3. **Fermer l'appli v3** avant de lancer Unity : un seul programme à la fois peut ouvrir le port COM du MMBT-S.
4. **Unity** : menu **VR Study > Passer en mode PC (Quest Link + chaise + BIOPAC)**. Il règle la cible Windows 64 bits, Mono, l'API .NET Framework pour Windows (nécessaire au port série ; le build Android ne change pas) et `Vibration Output = PcLink`.
5. Dans `StudySession` : **Vibration Clip** = `explosion.wav` (Load Type = *Decompress On Load*). Dans `Config > Synchro PC` : nom de la sortie de la chaise (`Chair Device Name`, par ex. `Realtek`), port du boîtier (`auto`).
6. **Recalibrer le son à 90 dB(A)** (écran E, section 5 du README) en Link : la chaîne a changé (Link, volume Windows). Les gains sont enregistrés sur le PC, séparément de ceux du Quest.

Les NAudio (`Assets/Plugins/NAudio`, licence MIT) ne sont activés que pour Windows : le build Quest autonome reste identique.

## 4. Marqueurs dans AcqKnowledge

Même boîtier et même règle que la v3 (`channel_map.json` : canal = bit + 1, logique inversée, repos 0xFF). Impulsions de 10 ms (`Biopac Pulse Ms`), au début **physique** du stimulus :

| Bit | Canal | Sens |
|---|---|---|
| 1, 2 | 2, 3 | REC/STOP, phase (v3, inchangés) |
| 3 | **4** | marqueur M de la v3 ; pendant la session, **impulsion de synchro toutes les 8 à 12 s** pour recaler le fichier LSL (voir [synchro_lsl.md](synchro_lsl.md)) |
| 4 | **5** | début du stimulus (et clics de calibration) |
| 5 | **6** | le stimulus contient le son du casque |
| 6 | **7** | le stimulus contient la vibration |

Les canaux 5 à 7 sont dans `channel_map.json` mais la v3 ne s'en servait pas : vérifier au premier essai qu'ils s'affichent. Si AcqKnowledge enregistre à moins de 200 Hz, allonger `Biopac Pulse Ms`.

## 5. Mesurer et compenser les latences

**Montage, sans participant** : canal 5 (trigger), ligne de la chaise, et la branche BIOPAC du **Y du jack du Quest** sur une entrée analogique. AcqKnowledge à **5 kHz** pendant la calibration.

1. **Mesure.** Sur l'écran de départ, lancer l'enregistrement AcqKnowledge, puis touche **C** : 40 clics partent en même temps sur les trois sorties, sans compensation (le clic du casque passe par la même source spatialisée que le stimulus). Exporter en texte (File > Save As > Text), puis :
   ```
   python tools/pc_sync/analyse_latence.py calib.txt                    # liste les colonnes
   python tools/pc_sync/analyse_latence.py calib.txt --trig 2 --casque 0 --chaise 1 --json latences.json
   ```
   Copier `latences.json` dans le dossier des données (**VR Study > Ouvrir le dossier des données**, sous-dossier `VRStudy`).
2. **Vérification.** Touche **V** : mêmes clics, avec compensation. Puis `analyse_latence.py verif.txt ... --verifier --maj latences.json`. Verdict « OK » si le pire écart entre deux sorties reste sous 25 ms (la moitié de l'objectif). `--maj` corrige l'écart résiduel.
3. **À chaque séance** : une vérification V avant le participant et une après. Si la médiane du casque bouge de plus de 5 ms (nouvelle connexion Link), refaire la mesure.

## 6. Ce qui change dans les données

- `_events.csv` : `stimulus_condition` décrit la sortie de la chaise, la sortie par défaut, le port du boîtier et les latences utilisées. `stimulus_onset` est écrit à l'**instant physique** du stimulus (`physical_onset_s`).
- Le stimulus part `Pc Sync Lead Ms` (30 ms) plus la latence la plus longue après l'apparition du calcul, au lieu d'« en même temps ». `stimulus_from_calc_ms` de `_resultats.csv` donne cet écart exact. Le build Quest autonome avait aussi un délai audio, mais il n'était pas mesuré.
- `sync_log.csv` (dossier des données) : chaque commande, et l'instant réel de départ de la chaise et du trigger.

## 7. Limites

- **Code non compilé** dans l'environnement où il a été écrit : à ouvrir dans Unity et signaler toute erreur. Point le plus sensible : NAudio sous Mono (il ne marche pas en IL2CPP, d'où le réglage Mono pour Windows).
- La latence de Link est l'inconnue principale : seule la calibration dira si sa variation (écart-type) reste sous quelques ms.
- Pendant la séance, le son du casque n'est pas enregistré par le BIOPAC (sauf Y + INISO) : on s'appuie sur la calibration avant et après.
