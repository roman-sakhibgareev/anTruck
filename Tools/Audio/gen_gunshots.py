"""Synthesized gunshot banks for Sfx.cs (see Docs/Design/SFX_AND_LICENSES.md).

Each shot is built from the parts a real gun recording has, instead of a pitched-up "pop":
  - supersonic crack (N-wave + bright burst) for rifle-calibre guns,
  - muzzle blast: hard-attack noise whose brightness falls fast (bright -> dull),
  - low "thump" with a falling pitch (the chest punch, deeper and longer for big guns),
  - ground reflection a few ms later, soft saturation for punch,
  - mechanical clack (automatics) / breech ring (cannons),
  - separate outdoor tail clip: discrete echoes + diffuse low-passed rumble (played rate-limited by Sfx.cs).

Usage: python -I Tools/Audio/gen_gunshots.py <out_dir>   (writes .ogg via ffmpeg, mono 44.1 kHz)
"""
import os
import subprocess
import sys
import tempfile
import wave

import numpy as np
from scipy.signal import butter, sosfilt

SR = 44100


def t_axis(sec):
    return np.arange(int(sec * SR)) / SR


def onepole_lp_sweep(x, fc):
    """One-pole low-pass with a per-sample cutoff (Hz array)."""
    a = np.exp(-2.0 * np.pi * np.asarray(fc) / SR)
    y = np.empty_like(x)
    s = 0.0
    for i in range(len(x)):
        s = (1.0 - a[i]) * x[i] + a[i] * s
        y[i] = s
    return y


def lp2_sweep(x, fc):
    return onepole_lp_sweep(onepole_lp_sweep(x, fc), fc)


def filt(x, kind, f, order=2):
    sos = butter(order, f, btype=kind, fs=SR, output="sos")
    return sosfilt(sos, x)


def delay(x, sec, n):
    d = int(sec * SR)
    out = np.zeros(n)
    m = min(len(x), n - d)
    if m > 0:
        out[d:d + m] = x[:m]
    return out


def fade_out(x, sec):
    n = min(len(x), int(sec * SR))
    x[-n:] *= np.linspace(1.0, 0.0, n) ** 2
    return x


def normalize(x, peak=0.9):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def blast(rng, n, tau, fc_start, fc_end, sweep_tau, slow=0.25):
    t = np.arange(n) / SR
    noise = rng.uniform(-1, 1, n)
    fc = fc_end + (fc_start - fc_end) * np.exp(-t / sweep_tau)
    env = (1 - np.exp(-t / 0.0003)) * (np.exp(-t / tau) + slow * np.exp(-t / (tau * 4)))
    return lp2_sweep(noise, fc) * env * 3.0


def thump(n, f0, f1, glide, tau, rng):
    t = np.arange(n) / SR
    f = f1 + (f0 - f1) * np.exp(-t / glide)
    phase = 2 * np.pi * np.cumsum(f) / SR + rng.uniform(0, 0.5)
    env = (1 - np.exp(-t / 0.001)) * np.exp(-t / tau)
    return np.sin(phase) * env


def crack(rng, n, width):
    out = np.zeros(n)
    w = max(4, int(width * SR))
    out[:w] = np.linspace(1, -1, w)
    k = int(0.006 * SR)
    burst = filt(rng.uniform(-1, 1, k), "highpass", 2500) * np.exp(-np.arange(k) / SR / 0.0012)
    out[:k] += burst * 0.8
    return out


def ring(n, freqs, tau, at, rng):
    t = np.arange(n) / SR
    out = np.zeros(n)
    for f in freqs:
        f = f * rng.uniform(0.96, 1.04)
        out += np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-t / tau)
    return delay(out / len(freqs), at, n)


def body(rng, p):
    n = int(p["len"] * SR)
    j = lambda v, s=0.08: v * rng.uniform(1 - s, 1 + s)
    x = blast(rng, n, j(p["tau"]), j(p["fc0"]), j(p["fc1"]), j(p["sweep"]), p.get("slow", 0.25))
    x += thump(n, j(p["f0"]), j(p["f1"]), p["glide"], j(p["ttau"]), rng) * p["tgain"]
    if p.get("crack", 0) > 0:
        x += crack(rng, n, p["crack_w"]) * p["crack"]
    if p.get("clack", 0) > 0:
        x += ring(n, [2300, 3700, 5200], 0.004, rng.uniform(0.008, 0.014), rng) * p["clack"]
    if p.get("breech", 0) > 0:
        x += ring(n, [610, 1440, 2330, 3100], 0.07, 0.002, rng) * p["breech"]
    # Ground bounce: dull copy a few ms later.
    x += delay(filt(x, "lowpass", 2500), rng.uniform(0.005, 0.011), n) * 0.45
    x = np.tanh(x * p["drive"]) / np.tanh(p["drive"])
    x = filt(x, "highpass", 28)
    return normalize(fade_out(x, min(0.05, p["len"] * 0.3)))


def tail(rng, p):
    n = int(p["tlen"] * SR)
    t = np.arange(n) / SR
    src = blast(rng, int(0.25 * SR), p["tau"] * 1.5, 2500, p["fc1"] * 0.6, 0.02)
    src += thump(len(src), p["f0"] * 0.8, p["f1"], p["glide"], p["ttau"], rng) * p["tgain"] * 0.6
    x = np.zeros(n)
    # Discrete echoes off tree lines / hills: later = quieter and duller.
    for d in np.sort(rng.uniform(0.07, p["tlen"] * 0.45, p["echoes"])):
        e = filt(src, "lowpass", max(350, 2200 * np.exp(-d * 2.2)))
        x += delay(e, d, n) * 0.55 * np.exp(-d / (p["t60"] * 0.3)) * rng.uniform(0.4, 1.0)
    # Diffuse rolling rumble.
    noise = rng.uniform(-1, 1, n)
    fc = 300 + 1500 * np.exp(-t / (p["t60"] * 0.25))
    env = np.clip((t - 0.025) / 0.06, 0, 1) * np.exp(-t * 6.9 / p["t60"])
    flutter = np.clip(1 + 3.0 * filt(rng.uniform(-1, 1, n), "lowpass", 6), 0.3, 1.8)
    x += lp2_sweep(noise, fc) * env * flutter * p["rumble"]
    x *= np.clip(t / 0.03, 0, 1)   # body clip carries the attack
    x = filt(x, "highpass", 25)
    return normalize(fade_out(x, 0.25), 0.8)


def rocket(rng):
    n = int(1.6 * SR)
    t = np.arange(n) / SR
    pop = blast(rng, n, 0.012, 7000, 900, 0.004) * 0.8
    pop += thump(n, 120, 50, 0.02, 0.06, rng) * 0.7
    noise = rng.uniform(-1, 1, n)
    fc = 700 + 2800 * np.exp(-np.maximum(t - 0.1, 0) / 0.45)   # dulls as it flies away
    roar = lp2_sweep(noise, fc) - lp2_sweep(noise, fc * 0.08)   # band-limited hiss
    rumble = filt(noise, "lowpass", 160) * 3
    flutter = 1 + 0.25 * np.sin(2 * np.pi * rng.uniform(22, 30) * t) + 0.3 * filt(rng.uniform(-1, 1, n), "lowpass", 40) * 6
    env = np.clip((t - 0.01) / 0.05, 0, 1) * np.exp(-np.maximum(t - 0.18, 0) / 0.42)
    x = pop + (roar * 1.4 + rumble * 1.4) * env * flutter
    x = np.tanh(x * 1.5) / np.tanh(1.5)
    return normalize(fade_out(filt(x, "highpass", 30), 0.3))


CLASSES = {
    # Small arms, slow fire (rifles, single HMG shots).
    "rifle": dict(len=0.32, tau=0.010, fc0=9000, fc1=1500, sweep=0.006, f0=200, f1=90, glide=0.012, ttau=0.035, tgain=0.6,
                  crack=0.8, crack_w=0.0004, clack=0.0, drive=2.2, tlen=1.6, t60=1.6, echoes=7, rumble=0.25),
    # Machine guns / miniguns / fast autocannon: tight body, the tail is rate-limited.
    "auto": dict(len=0.17, tau=0.008, fc0=8000, fc1=1300, sweep=0.005, f0=180, f1=85, glide=0.010, ttau=0.030, tgain=0.7,
                 crack=0.55, crack_w=0.0004, clack=0.12, drive=2.4, tlen=1.3, t60=1.3, echoes=6, rumble=0.3),
    # 20-76 mm slow guns.
    "cannon": dict(len=0.6, tau=0.022, fc0=6500, fc1=500, sweep=0.010, f0=130, f1=50, glide=0.02, ttau=0.11, tgain=1.3,
                   crack=0.3, crack_w=0.0008, breech=0.07, drive=2.6, slow=0.35, tlen=2.2, t60=2.2, echoes=8, rumble=0.45),
    # 76 mm and up: heavy boom, long thunder.
    "big": dict(len=1.0, tau=0.045, fc0=5000, fc1=260, sweep=0.018, f0=95, f1=32, glide=0.035, ttau=0.24, tgain=1.6,
                crack=0.15, crack_w=0.0012, breech=0.05, drive=3.0, slow=0.45, tlen=3.0, t60=3.0, echoes=9, rumble=0.6),
}


def write_ogg(path, x):
    pcm = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    fd, tmp = tempfile.mkstemp(suffix=".wav")
    os.close(fd)
    with wave.open(tmp, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", tmp, "-c:a", "libvorbis", "-q:a", "6", path], check=True)
    os.remove(tmp)


def main(out_dir, variants=4):
    os.makedirs(out_dir, exist_ok=True)
    for ci, (name, p) in enumerate(CLASSES.items()):
        for v in range(variants):
            rng = np.random.default_rng(1000 * ci + v)
            write_ogg(os.path.join(out_dir, f"shot_{name}_{v + 1}.ogg"), body(rng, p))
        for v in range(2):
            rng = np.random.default_rng(5000 + 1000 * ci + v)
            write_ogg(os.path.join(out_dir, f"tail_{name}_{v + 1}.ogg"), tail(rng, p))
    for v in range(3):
        write_ogg(os.path.join(out_dir, f"shot_rocket_{v + 1}.ogg"), rocket(np.random.default_rng(9000 + v)))


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "Assets/Resources/Sfx")
