# VR hauteur, phase 2

Projet Unity complet (Unity 6000.6.11f1, Built-in, OpenXR) de l'expérience en hauteur sur Meta Quest 3.
Le participant est assis sur une plateforme suspendue en haut d'une tour de 450 m, dans un canyon de gratte-ciel.

- `Assets/VRStudy/` : tout le code de l'expérience (tâche n-back, stimuli, journalisation, environnement procédural).
  - `Scripts/Environment/` : ville, façades, ombres (sol, façades, plateforme), circulation, goélands,
    grue jaune (`RooftopCrane`), laveurs de vitres (`WindowCleaners`), ambiance sonore (`CityAmbience`).
- `Assets/QuestSetup/Editor/` : configuration du projet, aperçus (`ScenePreview`) et build Android (`QuestSetup`).
- `tools/` : scripts PowerShell de Tourapidité (`run_all.ps1 -Build` : configuration, aperçus, build de l'APK).
  Les chemins de Unity et du projet y sont écrits en dur : à adapter sur un autre PC.
- `docs/apercus/` : aperçus de la scène et extraits audio.

Ouvrir le dossier racine du dépôt dans Unity Hub (le dossier `Library/` se recrée au premier lancement).

Synchronisation : `git pull` avant de travailler, `git add -A`, `git commit -m "…"`, `git push` après.
Les sons, images et textures passent par Git LFS (voir `.gitattributes`). Les données de passation et les APK ne sont pas versionnés.
