#!/usr/bin/env python3
"""
Fabrique une fausse session pour tester xdf_vers_csv.py, sans casque ni BIOPAC :
  - sim.xdf     : les 5 flux VRStudy_* (IMU à 90 Hz, événements, essais TNT, résultats, sync_log) ;
  - sim_acq.txt : faux export texte AcqKnowledge, colonnes 0 = canal 4 (synchro), 1 = canal 5 (stimulus),
                  logique inversée du MMBT-S (repos à 5 V).
Le BIOPAC démarre avant Unity et son horloge dérive de --drift ppm ; chaque impulsion arrive avec
~1 ms de latence USB (± 0,3 ms). Le script affiche la vérité à retrouver.

  python simuler_xdf.py sim            # écrit sim.xdf et sim_acq.txt
  python xdf_vers_csv.py sim.xdf --acq sim_acq.txt --sync 0 --trig 1
"""
import argparse
import struct
import xml.sax.saxutils as xs

import numpy as np

LSL_CLOCK = 1000.0   # LSL.local_clock() au lancement simulé de l'application


# ----------------------------------------------------------------------------- écriture XDF minimale

def varlen(n):
    if n < 256:
        return struct.pack("<BB", 1, n)
    if n < 2 ** 32:
        return struct.pack("<BI", 4, n)
    return struct.pack("<BQ", 8, n)


def chunk(tag, content):
    body = struct.pack("<H", tag) + content
    return varlen(len(body)) + body


def header_xml(name, typ, cols, fmt):
    n = len(cols) if fmt == "float32" else 1
    chans = ""
    if fmt == "float32":
        chans = "<channels>" + "".join(f"<channel><label>{c}</label></channel>" for c in cols) + "</channels>"
    return (f"<?xml version=\"1.0\"?><info><name>{name}</name><type>{typ}</type>"
            f"<channel_count>{n}</channel_count><nominal_srate>0</nominal_srate>"
            f"<channel_format>{fmt}</channel_format><source_id>{name}_SIM</source_id>"
            f"<hostname>SIM</hostname><created_at>{LSL_CLOCK}</created_at>"
            f"<desc><columns>{xs.escape(','.join(cols))}</columns>{chans}</desc></info>")


def samples_chunk(sid, ts, values, fmt):
    out = bytearray(struct.pack("<I", sid))
    out += varlen(len(ts))
    for t, v in zip(ts, values):
        out += struct.pack("<Bd", 8, t)
        if fmt == "float32":
            out += np.asarray(v, "<f4").tobytes()
        else:
            b = v.encode("utf-8")
            out += varlen(len(b)) + b
    return chunk(3, bytes(out))


def write_xdf(path, streams):
    with open(path, "wb") as f:
        f.write(b"XDF:")
        f.write(chunk(1, b"<?xml version=\"1.0\"?><info><version>1.0</version></info>"))
        for sid, s in enumerate(streams, 1):
            f.write(chunk(2, struct.pack("<I", sid) + header_xml(s["name"], s["type"], s["cols"], s["fmt"]).encode()))
        for sid, s in enumerate(streams, 1):
            for k in range(0, len(s["ts"]), 500):
                f.write(samples_chunk(sid, s["ts"][k:k + 500], s["values"][k:k + 500], s["fmt"]))
            f.write(chunk(4, struct.pack("<Idd", sid, s["ts"][-1], 0.0)))
            footer = (f"<?xml version=\"1.0\"?><info><first_timestamp>{s['ts'][0]}</first_timestamp>"
                      f"<last_timestamp>{s['ts'][-1]}</last_timestamp><sample_count>{len(s['ts'])}</sample_count></info>")
            f.write(chunk(6, struct.pack("<I", sid) + footer.encode()))


# ----------------------------------------------------------------------------- session simulée

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("prefixe")
    ap.add_argument("--minutes", type=float, default=12)
    ap.add_argument("--drift", type=float, default=35.0, help="dérive de l'horloge BIOPAC (ppm)")
    ap.add_argument("--avance", type=float, default=42.7, help="le BIOPAC démarre N s avant Unity")
    ap.add_argument("--fs", type=float, default=1000)
    ap.add_argument("--seed", type=int, default=3)
    a = ap.parse_args()
    rng = np.random.default_rng(a.seed)
    dur = a.minutes * 60
    F = lambda x: f"{x:.6f}"

    # IMU 90 Hz (StudyClock = LSL - LSL_CLOCK)
    t_imu = np.arange(5, dur, 1 / 90) + LSL_CLOCK
    imu_cols = ["pos_x", "pos_y", "pos_z", "quat_x", "quat_y", "quat_z", "quat_w", "euler_pitch_x_deg",
                "euler_yaw_y_deg", "euler_roll_z_deg", "angvel_x_rad_s", "angvel_y_rad_s", "angvel_z_rad_s",
                "accel_x_m_s2", "accel_y_m_s2", "accel_z_m_s2", "angvel_derived_x_rad_s", "angvel_derived_y_rad_s",
                "angvel_derived_z_rad_s", "accel_derived_x_m_s2", "accel_derived_y_m_s2", "accel_derived_z_m_s2",
                "tracked", "block", "trial_in_block", "stimulus_active", "stimulus_index"]
    imu = np.zeros((t_imu.size, len(imu_cols)), np.float32)
    imu[:, 1] = 1.6
    imu[:, 8] = 10 * np.sin(2 * np.pi * 0.1 * t_imu)
    imu[:, 22] = 1

    # essais TNT : 3 s par calcul à partir de 20 s
    ev_cols = ["unix_ms", "t_s", "event", "block", "detail"]
    tr_cols = ["participant", "condition", "block", "trial", "operation", "onset_t_s", "result", "is_target",
               "responded", "rt_ms", "outcome"]
    ev_ts, ev_v, tr_ts, tr_v = [], [], [], []
    t = 20.0
    for i in range(int((dur - 40) / 3)):
        blk, trial = i // 20 + 1, i % 20
        op = f"{rng.integers(2, 9) * 5} + {rng.integers(2, 9) * 5}"
        ev_ts.append(t + LSL_CLOCK)
        ev_v.append(",".join([F(1.8e12 + t * 1000), F(t), "calc_onset", str(blk), f"\"trial={trial};calc={op}\""]))
        resp = rng.random() < 0.3
        rt = rng.uniform(400, 1200) if resp else ""
        tr_ts.append(t + LSL_CLOCK)
        tr_v.append(",".join(["P007", "FrontSound", str(blk), str(trial), op, F(t), "50", "0", str(int(resp)),
                              f"{rt:.1f}" if resp else "", "false_alarm" if resp else "correct_rejection"]))
        t += 3.0

    # sync_log : impulsions de synchro (canal 4) toutes les 8 à 12 s, 2 stimuli (canal 5)
    sl_cols = ["event", "kind", "mask", "label", "t_call_s", "t_onset_s", "t_cmd_s", "t_actual_s", "late_ms",
               "compensated", "unix_ms"]
    sends = []   # (StudyClock, masque)
    t = 6.0
    while t < dur - 2:
        sends.append((t + 0.02, 8))
        t += 10 * rng.uniform(0.8, 1.2)
    for k, ts in enumerate((dur * 0.3, dur * 0.7)):
        sends.append((ts, 16 | 32 | 64))
    sends.sort()
    sl_ts, sl_v = [], []
    for k, (ts, m) in enumerate(sends):
        kind = "sync_pulse_cmd" if m == 8 else "trigger_cmd"
        sl_ts.append(ts + LSL_CLOCK)
        sl_v.append(f"{k + 1},{kind},{m},stim,{F(ts - 0.03)},{F(ts)},{F(ts)},,,1,")
        sl_ts.append(ts + LSL_CLOCK + 0.00002)
        sl_v.append(f"-1,trigger_sent,{m},,,,{F(ts)},{F(ts + 0.00002)},0.02,1,")

    streams = [
        dict(name="VRStudy_HeadIMU", type="MoCap", cols=imu_cols, fmt="float32", ts=list(t_imu), values=list(imu)),
        dict(name="VRStudy_Events", type="Markers", cols=ev_cols, fmt="string", ts=ev_ts, values=ev_v),
        dict(name="VRStudy_Trials", type="TNT", cols=tr_cols, fmt="string", ts=tr_ts, values=tr_v),
        dict(name="VRStudy_Stimuli", type="Markers", cols=sl_cols, fmt="string", ts=sl_ts, values=sl_v),
    ]
    write_xdf(a.prefixe + ".xdf", streams)

    # BIOPAC : biopac_s = (avance + study_s) * (1 + drift), + latence USB ~1 ms
    fs, k = a.fs, a.drift * 1e-6
    N = int((a.avance + dur + 5) * fs)
    ch4 = np.full(N, 5.0, np.float32)
    ch5 = np.full(N, 5.0, np.float32)
    for ts, m in sends:
        tb = (a.avance + ts + (1.0 + rng.normal(0, 0.3)) / 1000) * (1 + k)
        i = int(round(tb * fs))
        (ch4 if m == 8 else ch5)[i:i + int(0.010 * fs)] = 0.0
    with open(a.prefixe + "_acq.txt", "w") as f:
        f.write("simulation.acq\n%g msec/sample\n2 channels\nCanal 4\nVolts\nCanal 5\nVolts\n" % (1000 / fs))
        for x, y in zip(ch4, ch5):
            f.write(f"{x:.1f}\t{y:.1f}\n")
    d0 = (a.avance - LSL_CLOCK + 0.001) * (1 + k)
    print(f"vérité : biopac_s = {d0:.6f} + lsl_s x (1 {a.drift:+.1f} ppm)  ({len(sends)} impulsions, dont 2 stimuli)")


if __name__ == "__main__":
    main()
