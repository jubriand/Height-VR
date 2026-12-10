#!/usr/bin/env python3
"""
Lit l'enregistrement LabRecorder (.xdf) de l'application VRStudy et écrit un CSV par flux,
tous sur la même base de temps, et (option) recalé sur le temps du BIOPAC.

Flux de l'application (voir docs/synchro_lsl.md) :
  VRStudy_HeadIMU   pose / cinématique du Quest 3, une ligne par image
  VRStudy_Events    lignes de _events.csv (blocs, calculs, réponses, stimuli...)
  VRStudy_Trials    lignes de _trials.csv (essais TNT, horodatés au début du calcul)
  VRStudy_Results   lignes de _resultats.csv (format du pré-test)
  VRStudy_Stimuli   lignes de sync_log.csv (commandes casque / chaise / trigger, envois réels)
Tout autre flux du fichier (ex. OpenSignals / BITalino, un autre capteur LSL) est exporté aussi.

Chaque CSV reçoit la colonne lsl_s (horloge LSL de LabRecorder, après correction des écarts
d'horloge entre machines). Avec --acq, il reçoit aussi biopac_s : le temps depuis le début de
l'enregistrement AcqKnowledge. Le recalage apparie les impulsions envoyées par le boîtier MMBT-S
(flux VRStudy_Stimuli, lignes trigger_sent) avec les fronts vus par le BIOPAC :
  - canal 4 (bit Marqueur) : impulsion de synchro toutes les ~10 s pendant la session ;
  - canal 5 (bit Stimulus) : début physique de chaque stimulus et clics de calibration.
Il ajuste un décalage ET une dérive (les deux horloges n'ont pas exactement la même fréquence).

Usage :
  python xdf_vers_csv.py session.xdf
  python xdf_vers_csv.py session.xdf --acq export.txt                   # liste les colonnes de l'export
  python xdf_vers_csv.py session.xdf --acq export.txt --sync 3 --trig 4 # numéros de colonnes (à partir de 0)

Dépendances : pip install pyxdf numpy pandas
"""
import argparse
import csv
import io
import json
import os
import sys

import numpy as np
import pandas as pd

ICI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(ICI, "..", "pc_sync"))
from analyse_latence import load_acq_text  # noqa: E402

BIT_MARQUEUR = 1 << 3   # canal 4
BIT_STIMULUS = 1 << 4   # canal 5


# ----------------------------------------------------------------------------- lecture XDF

def _info(s, key, default=""):
    try:
        return s["info"][key][0]
    except (KeyError, IndexError, TypeError):
        return default


def _desc(s, key):
    try:
        return s["info"]["desc"][0][key][0]
    except (KeyError, IndexError, TypeError):
        return None


def _labels(s, n):
    try:
        chans = s["info"]["desc"][0]["channels"][0]["channel"]
        lab = [c["label"][0] for c in chans]
        if len(lab) == n:
            return lab
    except (KeyError, IndexError, TypeError):
        pass
    cols = _desc(s, "columns")
    if cols and len(cols.split(",")) == n:
        return cols.split(",")
    return [f"ch{i}" for i in range(n)]


def stream_to_frame(s):
    """Un flux XDF -> DataFrame avec la colonne lsl_s en tête."""
    ts = np.asarray(s["time_stamps"], float)
    fmt = _info(s, "channel_format")
    if fmt == "string":
        cols = _desc(s, "columns")
        lines = [row[0] for row in s["time_series"]]
        if cols:
            header = cols.split(",")
            rows = list(csv.reader(io.StringIO("\n".join(lines))))
            rows = [r + [""] * (len(header) - len(r)) if len(r) < len(header) else r[:len(header)] for r in rows]
            df = pd.DataFrame(rows, columns=header)
            for c in df.columns:
                if c in ("detail", "label", "operation"):
                    continue
                num = pd.to_numeric(df[c], errors="coerce")
                if num.notna().sum() == (df[c] != "").sum():   # colonne entièrement numérique (vides permis)
                    df[c] = num
        else:
            df = pd.DataFrame({"marker": lines})
    else:
        data = np.asarray(s["time_series"], float)
        if data.ndim == 1:
            data = data[:, None]
        df = pd.DataFrame(data, columns=_labels(s, data.shape[1]))
    df.insert(0, "lsl_s", ts)
    return df


# ----------------------------------------------------------------------------- recalage BIOPAC

def apparier(a, b, tol):
    """
    a : instants LSL des impulsions envoyées ; b : instants BIOPAC des fronts détectés (s).
    Cherche le décalage qui apparie le plus de paires (|a + d - b| < tol), puis ajuste
    b = d0 + (1 + k) * a par moindres carrés et ré-apparie. Renvoie (d0, k, ia, ib).
    """
    a = np.sort(np.asarray(a, float))
    b = np.sort(np.asarray(b, float))
    if a.size == 0 or b.size == 0:
        raise ValueError("aucune impulsion d'un côté ou de l'autre")

    def match(pred):
        j = np.clip(np.searchsorted(b, pred), 1, b.size - 1) if b.size > 1 else np.zeros(pred.size, int)
        if b.size > 1:
            j = np.where(np.abs(b[j - 1] - pred) < np.abs(b[j] - pred), j - 1, j)
        ok = np.abs(b[j] - pred) < tol
        ia, ib = np.flatnonzero(ok), j[ok]
        # une seule paire par front BIOPAC
        _, first = np.unique(ib, return_index=True)
        return ia[first], ib[first]

    best = (-1, np.inf, 0.0)
    # décalages candidats : chaque front BIOPAC face à ~25 envois répartis sur la session
    sub = a[:: max(1, a.size // 25)]
    for d in np.unique(np.round((b[None, :] - sub[:, None]).ravel(), 4)):
        ia, ib = match(a + d)
        if ia.size == 0:
            continue
        err = np.median(np.abs(b[ib] - a[ia] - d))
        if ia.size > best[0] or (ia.size == best[0] and err < best[1]):
            best = (ia.size, err, d)
    d0, k = best[2], 0.0
    for _ in range(3):
        ia, ib = match(d0 + (1 + k) * a)
        if ia.size >= 2 and np.ptp(a[ia]) > 1.0:
            slope, d0 = np.polyfit(a[ia], b[ib], 1)
            k = slope - 1
        elif ia.size:
            d0 = float(np.median(b[ib] - a[ia]))
    ia, ib = match(d0 + (1 + k) * a)
    return d0, k, ia, ib


def fronts(x, fs, refractory_s=0.3):
    """Débuts d'impulsion d'un canal numérique, quelle que soit la polarité (repos = niveau médian).
    Utilise min / max et non des percentiles : en session, les impulsions sont très rares."""
    x = np.asarray(x, float)
    lo, hi = np.nanmin(x), np.nanmax(x)
    if hi - lo < 0.5:                 # pas d'impulsion (canal TTL 0 / 5 V)
        return np.array([])
    mid = (lo + hi) / 2
    b = (x < mid) if np.median(x) > mid else (x > mid)
    idx = np.flatnonzero(~b[:-1] & b[1:]) + 1
    keep, last = [], -np.inf
    for i in idx:
        if i - last >= refractory_s * fs:
            keep.append(i)
            last = i
    return np.asarray(keep, float) / fs


def recaler(stim, acq_path, sync_col, trig_col, fs_override, tol):
    data, fs, header = load_acq_text(acq_path, fs_override)
    if sync_col is None and trig_col is None:
        print("Colonnes de l'export AcqKnowledge :")
        for h in header[-6:]:
            print("   ", h)
        print(f"  {data.shape[1]} colonnes numériques, {data.shape[0]} lignes, fs = {fs} Hz")
        print("  Relance avec --sync <col canal 4> et/ou --trig <col canal 5> (numérotées à partir de 0).")
        sys.exit(0)
    if not fs:
        sys.exit("Fréquence d'échantillonnage introuvable dans l'export : ajoute --fs.")

    sent = stim[stim["kind"] == "trigger_sent"].copy()
    sent["mask"] = sent["mask"].astype(int)
    a_all, b_all, noms = [], [], []
    for col, bit, nom in ((sync_col, BIT_MARQUEUR, "canal 4 (synchro)"), (trig_col, BIT_STIMULUS, "canal 5 (stimulus)")):
        if col is None:
            continue
        a = sent.loc[(sent["mask"] & bit) != 0, "lsl_s"].to_numpy()
        b = fronts(data[:, col], fs)
        print(f"  {nom} : {a.size} impulsions envoyées (LSL), {b.size} fronts détectés (BIOPAC)")
        a_all.append(a); b_all.append(b); noms.append(nom)
    a = np.concatenate(a_all); b = np.concatenate(b_all)
    d0, k, ia, ib = apparier(np.sort(a), np.sort(b), tol)
    a, b = np.sort(a), np.sort(b)
    res = (b[ib] - (d0 + (1 + k) * a[ia])) * 1000
    print(f"\nRecalage : {ia.size} paires sur {a.size} envois / {b.size} fronts")
    print(f"  biopac_s = {d0:.6f} + lsl_s x (1 {k * 1e6:+.1f} ppm)")
    if ia.size:
        print(f"  résidus : médiane {np.median(np.abs(res)):.2f} ms, max {np.max(np.abs(res)):.2f} ms, "
              f"SD {np.std(res):.2f} ms (1 échantillon BIOPAC = {1000 / fs:.2f} ms)")
    if ia.size < 2:
        print("  ATTENTION : moins de 2 paires, la dérive n'est pas estimée.")
    elif ia.size == 2:
        print("  ATTENTION : 2 paires seulement, la droite passe par les deux points sans aucun contrôle. "
              "Garde les impulsions de synchro du canal 4 (Config > Biopac Sync Pulse S).")
    elif np.max(np.abs(res)) > 5:
        print("  ATTENTION : résidu > 5 ms. Vérifie les colonnes et que l'enregistrement AcqKnowledge couvre la session.")
    if a.size - ia.size > 0:
        print(f"  {a.size - ia.size} envois sans front BIOPAC (AcqKnowledge lancé après Unity ou arrêté avant ?)")
    return dict(offset_s=float(d0), drift_ppm=float(k * 1e6), pairs=int(ia.size), fs=float(fs),
                residual_max_ms=float(np.max(np.abs(res))) if ia.size else None,
                residual_sd_ms=float(np.std(res)) if ia.size else None), lambda t: d0 + (1 + k) * np.asarray(t)


# ----------------------------------------------------------------------------- main

def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("xdf")
    ap.add_argument("--out", help="dossier de sortie (défaut : <nom du xdf>_csv)")
    ap.add_argument("--acq", help="export texte AcqKnowledge de la même session")
    ap.add_argument("--sync", type=int, help="colonne de l'export : canal 4 (impulsions de synchro)")
    ap.add_argument("--trig", type=int, help="colonne de l'export : canal 5 (stimulus)")
    ap.add_argument("--fs", type=float, help="fréquence d'échantillonnage AcqKnowledge si absente de l'export")
    ap.add_argument("--tol", type=float, default=0.05, help="tolérance d'appariement (s), défaut 0,05")
    args = ap.parse_args(argv)

    import pyxdf
    streams, _ = pyxdf.load_xdf(args.xdf, dejitter_timestamps=False, synchronize_clocks=True)
    frames = {}
    for s in streams:
        name = _info(s, "name") or "flux"
        if len(s["time_stamps"]) == 0:
            print(f"  {name} : vide")
            continue
        frames[name] = stream_to_frame(s)
        print(f"  {name} ({_info(s, 'type')}, {_info(s, 'hostname')}) : {len(frames[name])} échantillons")
    if not frames:
        sys.exit("Aucun flux dans le fichier.")

    meta = {"xdf": os.path.abspath(args.xdf)}
    if args.acq:
        if "VRStudy_Stimuli" not in frames:
            sys.exit("Flux VRStudy_Stimuli absent : il faut le mode PcLink et le boîtier MMBT-S pour recaler sur le BIOPAC.")
        meta["biopac"], conv = recaler(frames["VRStudy_Stimuli"], args.acq, args.sync, args.trig, args.fs, args.tol)
        meta["biopac"]["acq"] = os.path.abspath(args.acq)
        for df in frames.values():
            df.insert(1, "biopac_s", conv(df["lsl_s"]))

    out = args.out or os.path.splitext(args.xdf)[0] + "_csv"
    os.makedirs(out, exist_ok=True)
    for name, df in frames.items():
        p = os.path.join(out, f"{name}.csv")
        df.to_csv(p, index=False, float_format="%.6f")
    with open(os.path.join(out, "recalage.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2, ensure_ascii=False)
    print(f"\nCSV écrits dans {out}")


if __name__ == "__main__":
    main()
