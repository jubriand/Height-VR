#!/usr/bin/env python3
"""Fabrique un faux export texte AcqKnowledge pour tester analyse_latence.py.
Colonnes : 0 casque (clic 1 kHz), 1 chaise (80 Hz), 2 trigger digital (0/5 V)."""
import argparse
import numpy as np

p = argparse.ArgumentParser()
p.add_argument("sortie")
p.add_argument("--fs", type=float, default=5000)
p.add_argument("--n", type=int, default=40)
p.add_argument("--casque", type=float, default=47.0, help="latence moyenne casque (ms)")
p.add_argument("--casque-sd", type=float, default=3.0)
p.add_argument("--chaise", type=float, default=16.0)
p.add_argument("--chaise-sd", type=float, default=0.5)
p.add_argument("--trig", type=float, default=1.2, help="latence du trigger (ms)")
p.add_argument("--seed", type=int, default=1)
p.add_argument("--inverse", action="store_true", help="trigger au repos à 5 V, impulsion vers 0 V")
a = p.parse_args()

rng = np.random.default_rng(a.seed)
fs = a.fs
cmds = 2.0 + np.cumsum(rng.uniform(1.2, 1.8, a.n))
N = int((cmds[-1] + 2.0) * fs)
casque = rng.normal(0, 0.01, N)
chaise = rng.normal(0, 0.005, N)
trig = np.full(N, 5.0) if a.inverse else np.zeros(N)
truth = []
for t in cmds:
    tt = t + (a.trig + rng.normal(0, 0.3)) / 1000
    th = t + rng.normal(a.casque, a.casque_sd) / 1000
    tc = t + rng.normal(a.chaise, a.chaise_sd) / 1000
    i = int(tt * fs); trig[i:i + int(0.010 * fs)] = 0.0 if a.inverse else 5.0
    i = int(th * fs); n = int(0.020 * fs); k = np.arange(n)
    casque[i:i + n] += 0.5 * np.cos(2 * np.pi * 1000 * k / fs + rng.uniform(-0.3, 0.3))
    i = int(tc * fs); n = int(0.040 * fs); k = np.arange(n)
    chaise[i:i + n] += 1.0 * np.cos(2 * np.pi * 80 * k / fs)
    truth.append(((th - tt) * 1000, (tc - tt) * 1000))
truth = np.array(truth)
with open(a.sortie, "w") as f:
    f.write("simulation.acq\n%g msec/sample\n3 channels\nCasque\nVolts\nChaise\nVolts\nTrigger\nVolts\n" % (1000 / fs))
    for row in zip(casque, chaise, trig):
        f.write("\t".join(f"{v:.5f}" for v in row) + "\n")
print(f"vérité : casque {np.median(truth[:,0]):.2f} ms (SD {truth[:,0].std(ddof=1):.2f}), "
      f"chaise {np.median(truth[:,1]):.2f} ms (SD {truth[:,1].std(ddof=1):.2f}) par rapport au trigger")
