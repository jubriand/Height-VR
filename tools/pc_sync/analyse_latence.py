#!/usr/bin/env python3
"""
Mesure la latence de chaque sortie (casque via Quest Link, chaise, trigger BIOPAC)
à partir d'un enregistrement AcqKnowledge exporté en texte (File > Save As > Text).

Le BIOPAC enregistre pendant la calibration Unity (touche C ou V) :
  - le trigger : canal 5 d'AcqKnowledge (bit Stimulus du boîtier MMBT-S de la v3) ;
  - la ligne audio de la chaise (copie en Y du jack, ou accéléromètre) ;
  - le son du casque : jack du Quest 3, par un câble en Y (écouteurs + BIOPAC).

Usage :
  python analyse_latence.py export.txt --trig 2 --casque 0 --chaise 1
  python analyse_latence.py export.txt --trig 2 --casque 0 --chaise 1 --json latences.json
  python analyse_latence.py verif.txt  --trig 2 --casque 0 --chaise 1 --verifier --maj latences.json

Les colonnes sont numérotées à partir de 0 dans les données exportées (lance d'abord
sans --trig pour afficher les colonnes trouvées). Dépendance : numpy.
"""
import argparse
import json
import re
import sys
from datetime import date

import numpy as np


def load_acq_text(path, fs_override=None):
    fs = fs_override
    rows = []
    header = []
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for line in f:
            s = line.strip()
            if not s:
                continue
            toks = re.split(r"[\t,; ]+", s.replace(",", ".") if "\t" in s else s)
            try:
                vals = [float(t) for t in toks if t != ""]
                if len(vals) >= 2:
                    rows.append(vals)
                    continue
            except ValueError:
                pass
            if rows:            # texte après les données : on s'arrête
                break
            header.append(s)
            m = re.search(r"([\d.,]+)\s*msec/sample", s)
            if m and fs is None:
                fs = 1000.0 / float(m.group(1).replace(",", "."))
            m = re.search(r"([\d.]+)\s*(k?)Hz", s)
            if m and fs is None and "sample" in s.lower():
                fs = float(m.group(1)) * (1000 if m.group(2) else 1)
    lens = [len(r) for r in rows]
    n = max(set(lens), key=lens.count)          # nombre de colonnes le plus fréquent
    data = np.array([r[:n] for r in rows if len(r) >= n], dtype=float)
    return data, fs, header


def rising_edges(x, fs, refractory_s=0.3):
    """Débuts d'impulsion, quelle que soit la polarité : le niveau de repos est le plus
    fréquent (médiane) ; une impulsion est un départ de ce niveau. Le MMBT-S est en logique
    inversée, et selon le câblage AcqKnowledge peut voir des créneaux montants ou descendants."""
    lo, hi = np.percentile(x, 0.1), np.percentile(x, 99.9)
    if hi - lo <= 0:
        return np.array([], dtype=int)
    mid = (lo + hi) / 2
    idle_high = np.median(x) > mid
    b = (x < mid) if idle_high else (x > mid)
    idx = np.flatnonzero(~b[:-1] & b[1:]) + 1
    keep, last = [], -10**12
    for i in idx:
        if i - last >= refractory_s * fs:
            keep.append(i)
            last = i
    return np.array(keep, dtype=int)


def onset_after(x, t0, fs, pre_s, post_s, base_s, k_sd, frac_peak):
    """Premier dépassement de seuil dans [t0-pre, t0+post]. Renvoie l'indice ou None."""
    a = t0 - int(pre_s * fs)
    b0 = a - int(base_s * fs)
    e = t0 + int(post_s * fs)
    if b0 < 0 or e > len(x):
        return None
    base = x[b0:a]
    w = np.abs(x[a:e] - np.median(base))
    noise = np.abs(base - np.median(base))
    thr = max(noise.mean() + k_sd * noise.std(), frac_peak * w.max())
    if w.max() < 3 * (noise.mean() + k_sd * noise.std()):
        return None          # pas de son détecté dans la fenêtre
    hit = np.flatnonzero(w > thr)
    return a + int(hit[0]) if hit.size else None


def stats(v):
    v = np.asarray(v, float)
    v = v[~np.isnan(v)]
    if v.size == 0:
        return dict(n=0)
    return dict(n=int(v.size), moyenne=float(v.mean()), mediane=float(np.median(v)),
                sd=float(v.std(ddof=1)) if v.size > 1 else 0.0,
                min=float(v.min()), max=float(v.max()))


def fmt(s):
    if s["n"] == 0:
        return "aucune détection"
    return (f"n={s['n']:3d}  médiane {s['mediane']:7.2f}  moy {s['moyenne']:7.2f}  "
            f"SD {s['sd']:5.2f}  min {s['min']:7.2f}  max {s['max']:7.2f} ms")


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("fichier")
    p.add_argument("--fs", type=float, help="fréquence d'échantillonnage (Hz) si absente de l'en-tête")
    p.add_argument("--trig", type=int, help="colonne du trigger")
    p.add_argument("--casque", type=int, help="colonne du son du casque")
    p.add_argument("--chaise", type=int, help="colonne de la ligne / vibration de la chaise")
    p.add_argument("--avant", type=float, default=0.10, help="début de recherche avant le trigger (s)")
    p.add_argument("--apres", type=float, default=0.40, help="fin de recherche après le trigger (s)")
    p.add_argument("--base", type=float, default=0.20, help="durée de la ligne de base avant la recherche (s)")
    p.add_argument("--k", type=float, default=8.0, help="seuil = bruit + k × SD")
    p.add_argument("--frac", type=float, default=0.2, help="seuil minimal = frac × pic")
    p.add_argument("--json", help="écrit les latences mesurées (pour Unity)")
    p.add_argument("--verifier", action="store_true", help="enregistrement fait AVEC compensation (touche V)")
    p.add_argument("--maj", help="avec --verifier : corrige ce latences.json des écarts résiduels")
    p.add_argument("--tol", type=float, default=50.0, help="objectif de synchro (ms) pour le verdict")
    p.add_argument("--csv", help="écrit le détail par événement")
    a = p.parse_args(argv)

    data, fs, header = load_acq_text(a.fichier, a.fs)
    if fs is None:
        sys.exit("Fréquence d'échantillonnage inconnue : ajoute --fs.")
    print(f"{data.shape[0]} échantillons, {data.shape[1]} colonnes, fs = {fs:g} Hz ({data.shape[0]/fs:.1f} s)")
    if a.trig is None:
        for i in range(data.shape[1]):
            c = data[:, i]
            print(f"  colonne {i}: min {c.min():.4g}  max {c.max():.4g}  SD {c.std():.4g}")
        print("En-tête :", *header[:12], sep="\n  ")
        print("Relance avec --trig N --casque N --chaise N.")
        return 0
    if fs < 2000:
        print(f"ATTENTION : fs = {fs:g} Hz. Enregistre la calibration à 5 kHz ou plus pour une précision < 1 ms.")

    trig = rising_edges(data[:, a.trig], fs)
    print(f"{len(trig)} triggers détectés")
    res = {"casque": [], "chaise": []}
    for t0 in trig:
        for name, col in (("casque", a.casque), ("chaise", a.chaise)):
            if col is None:
                res[name].append(np.nan)
                continue
            o = onset_after(data[:, col], t0, fs, a.avant, a.apres, a.base, a.k, a.frac)
            res[name].append(np.nan if o is None else (o - t0) * 1000.0 / fs)
    h, c = np.array(res["casque"]), np.array(res["chaise"])
    d = h - c

    print("\nRetard par rapport au trigger (positif = la sortie arrive après le trigger) :")
    sh, sc, sd = stats(h), stats(c), stats(d)
    print(f"  casque : {fmt(sh)}")
    print(f"  chaise : {fmt(sc)}")
    print(f"  casque − chaise : {fmt(sd)}")

    if a.csv:
        with open(a.csv, "w", encoding="utf-8") as f:
            f.write("trigger_s,casque_ms,chaise_ms,casque_moins_chaise_ms\n")
            for t0, x, y in zip(trig, h, c):
                f.write(f"{t0/fs:.4f},{x:.3f},{y:.3f},{x-y:.3f}\n")

    if not a.verifier:
        out = dict(headsetMs=round(sh.get("mediane", 0.0), 2), chairMs=round(sc.get("mediane", 0.0), 2),
                   triggerMs=0.0, headsetSdMs=round(sh.get("sd", 0.0), 2), chairSdMs=round(sc.get("sd", 0.0), 2),
                   measuredOn=str(date.today()))
        print("\nLatences à compenser (référence trigger = 0) :", json.dumps(out))
        for name, s in (("casque", sh), ("chaise", sc)):
            if s["n"] and s["sd"] > 5:
                print(f"  ATTENTION : la latence {name} varie (SD {s['sd']:.1f} ms) : la compensation ne corrigera que la moyenne.")
        if a.json:
            with open(a.json, "w", encoding="utf-8") as f:
                json.dump(out, f, indent=2, ensure_ascii=False)
            print(f"Écrit : {a.json}  (copie-le à côté de l'exécutable Unity)")
        return 0

    # Vérification : après compensation, tout doit tomber sur le trigger.
    worst = np.nanmax(np.abs(np.concatenate([h, c, d]))) if len(trig) else np.nan
    ok = bool(np.isfinite(worst) and worst <= a.tol / 2)
    print(f"\nPire écart entre deux sorties ou avec le trigger : {worst:.1f} ms "
          f"-> {'OK' if ok else 'HORS OBJECTIF'} (critère : ≤ {a.tol/2:g} ms, la moitié de l'objectif de {a.tol:g} ms)")
    if a.maj:
        with open(a.maj, encoding="utf-8") as f:
            lat = json.load(f)
        if sh["n"]:
            lat["headsetMs"] = round(lat["headsetMs"] + sh["mediane"], 2)
        if sc["n"]:
            lat["chairMs"] = round(lat["chairMs"] + sc["mediane"], 2)
        lat["measuredOn"] = str(date.today()) + " (corrigé par vérification)"
        with open(a.maj, "w", encoding="utf-8") as f:
            json.dump(lat, f, indent=2, ensure_ascii=False)
        print(f"Corrigé : {a.maj} -> casque {lat['headsetMs']} ms, chaise {lat['chairMs']} ms")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
