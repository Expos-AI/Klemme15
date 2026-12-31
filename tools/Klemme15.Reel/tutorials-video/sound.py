#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""
The soundtrack, made from nothing but maths, so nobody else owns any of it: a calm four-chord beat at 96 a minute and
the small sounds that go with the picture. Writes music.wav and effects.wav. sound.py <page.json> <out folder>
"""
import json
import os
import sys
import wave

import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

from plan import APP, BAR, DEMO, END, FPS, HOOK, JOBS, LENGTH, PAGE, POINTS, TESTS

R = 48000
N = int(LENGTH * R)
BEAT = BAR / 4
rng = np.random.default_rng(15)


def t(sec):
    return np.arange(int(sec * R)) / R


def low(x, hz, order=2):
    return sosfilt(butter(order, hz, "low", fs=R, output="sos"), x)


def high(x, hz, order=2):
    return sosfilt(butter(order, hz, "high", fs=R, output="sos"), x)


def add(bus, x, at, gain=1.0, pan=0.0):
    i = int(at * R)
    if i >= N or i < 0:
        return
    x = x[: N - i]
    bus[0, i:i + len(x)] += x * gain * min(1, 1 - pan)
    bus[1, i:i + len(x)] += x * gain * min(1, 1 + pan)


def hz(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def saw(f, sec):
    """A saw with only the harmonics that fit, so it doesn't hiss."""
    x, out = t(sec), 0
    for k in range(1, min(24, int(9000 / f)) + 1):
        out = out + np.sin(2 * np.pi * f * k * x + k) / k
    return out


def pluck(note, sec=0.9):
    x, f = t(sec), hz(note)
    body = sum(np.sin(2 * np.pi * f * k * x) * np.exp(-x * (5 + 3.2 * k)) / k ** 1.3 for k in range(1, 7))
    return body * np.minimum(1, x / 0.003)


def kick():
    x = t(0.32)
    return np.sin(2 * np.pi * (46 * x + 5.2 * (1 - np.exp(-x * 28)))) * np.exp(-x * 11) + high(rng.normal(size=len(x)), 2500) * np.exp(-x * 260) * 0.15


def clap():
    x = t(0.24)
    n = high(low(rng.normal(size=len(x)), 7500), 900)
    env = sum(np.where(x >= d, np.exp(-(x - d) * r), 0) for d, r in ((0, 190), (0.011, 190), (0.022, 24)))
    return n * env * 0.5


def hat(long=False):
    x = t(0.2 if long else 0.06)
    return high(rng.normal(size=len(x)), 7500, 4) * np.exp(-x * (22 if long else 75))


# Am9, F(add9), C(add9), G6: open, unhurried, never fighting a voice in the middle.
CHORDS = [(45, [57, 60, 64, 71]), (41, [53, 57, 60, 67]), (48, [55, 60, 62, 64]), (43, [55, 59, 62, 64])]
ARP = [0, 2, 1, 3, 2, 1, 3, 2]
drums, pads, bass, keys = (np.zeros((2, N)) for _ in range(4))
K, C, H1, H2 = kick(), clap(), hat(), hat(True)
duck = np.ones(N)
bars = int(LENGTH / BAR)
for b in range(bars):
    at = b * BAR
    root, notes = CHORDS[(b + 1) % 4]  # so it ends on the home chord, C
    last = b == bars - 1
    hook, demo, end = at < APP, DEMO <= at < END, at >= END
    x = t(BAR + 0.5)
    env = np.minimum(1, x / 0.5) * np.minimum(1, np.maximum(0, (BAR + 0.5 - x) / 0.5))
    for i, note in enumerate(notes):
        for side, cents in ((-0.6, -6), (0.6, 6)):
            voice = low(saw(hz(note) * 2 ** (cents / 1200), BAR + 0.5), 620 if hook else 1000)
            add(pads, voice * env, at, 0.045, side)
    if last:
        for note in [root, root + 12, *notes, notes[0] + 12]:
            add(keys, pluck(note, 2.4), at, 0.16)
        break
    for s in range(8):
        note = notes[ARP[s]] + 12
        gain = 0.10 if hook or demo else 0.13
        for echo, g in ((0, 1), (0.469, 0.35), (0.938, 0.14)):
            add(keys, pluck(note), at + s * BEAT / 2 + echo, gain * g, 0.35 if (s + (echo > 0)) % 2 else -0.35)
    if hook:
        continue
    for s in ((0, 1.5, 2.5) if not demo else (0,)):
        xb = t(BEAT * (1.4 if not demo else 3.5))
        f = hz(root - 12 if root > 45 else root)
        tone = np.sin(2 * np.pi * f * xb) + 0.35 * np.sin(4 * np.pi * f * xb) + 0.1 * np.sin(6 * np.pi * f * xb)
        add(bass, tone * np.minimum(1, xb / 0.008) * np.exp(-xb * 1.6) * np.minimum(1, (xb[-1] - xb) / 0.03), at + s * BEAT, 0.22)
    if demo and b % 2 == 0:
        continue
    for s in (0, 2, 2.5) if b % 2 else (0, 2):
        add(drums, K, at + s * BEAT, 0.55)
        i = int((at + s * BEAT) * R)
        d = t(0.28)
        duck[i:i + len(d)] = np.minimum(duck[i:i + len(d)], 0.45 + 0.55 * d / 0.28)[: N - i]
    for s in (1, 3):
        add(drums, C, at + s * BEAT, 0.30)
    for s in range(8):
        add(drums, H1, at + s * BEAT / 2 + (0.018 if s % 2 else 0), 0.085 if s % 2 else 0.05, 0.25)
    add(drums, H2, at + 3.5 * BEAT, 0.05, -0.25)

room = rng.normal(size=(2, int(1.6 * R))) * np.exp(-t(1.6) * 4.2)
room = np.stack([high(low(c, 5000), 300) for c in room])
wet = np.stack([fftconvolve((keys + pads * 0.5)[c], room[c])[:N] for c in (0, 1)])
music = drums + (pads + bass) * duck + keys + wet * 0.012
music *= np.minimum(1, np.arange(N) / (0.08 * R)) * np.minimum(1, (N - np.arange(N)) / (0.9 * R))


# ---- effects
fx = np.zeros((2, N))


def key_sound():
    x = t(0.05)
    f = rng.uniform(0.9, 1.12)
    return high(rng.normal(size=len(x)), 1800) * np.exp(-x * 240) * 0.5 + np.sin(2 * np.pi * 420 * f * x) * np.exp(-x * 130) * 0.4


def click():
    x = t(0.12)
    n = high(rng.normal(size=len(x)), 2600)
    return n * np.exp(-x * 420) + np.where(x > 0.055, n * np.exp(-(x - 0.055) * 480), 0) * 0.6 + np.sin(2 * np.pi * 1500 * x) * np.exp(-x * 160) * 0.3


def whoosh(sec=0.5):
    x = t(sec)
    n, out, step = rng.normal(size=len(x)), np.zeros(len(x)), 1024
    shape = np.sin(np.pi * np.minimum(1, x / sec)) ** 2
    layers = [sosfilt(butter(2, (c * 0.6, c * 1.5), "band", fs=R, output="sos"), n) for c in (500, 1100, 2400)]
    where = x / sec * 2
    for i, l in enumerate(layers):
        out += l * np.maximum(0, 1 - np.abs(where - i))
    return out * shape


def riser(sec):
    x = t(sec)
    return high(rng.normal(size=len(x)), 1500) * (x / sec) ** 3 * 0.5


def impact():
    x = t(1.1)
    return np.sin(2 * np.pi * (38 * x + 3.5 * (1 - np.exp(-x * 16)))) * np.exp(-x * 4) + low(rng.normal(size=len(x)), 900) * np.exp(-x * 14) * 0.5


def chime(notes=(76, 83)):
    return sum(np.pad(pluck(n, 1.2), (int(i * 0.075 * R), int((len(notes) - i) * 0.075 * R)))[: int(1.2 * R)] for i, n in enumerate(notes))


def tick():
    x = t(0.03)
    return np.sin(2 * np.pi * 2100 * x) * np.exp(-x * 220)


# The counter ticks up, slower and slower.
last = -1
for f in range(int(1.7 * FPS)):
    k = 1 - (1 - f / (1.7 * FPS)) ** 3
    if int(k * 25) != last:
        last = int(k * 25)
        add(fx, tick(), HOOK + 0.35 + f / FPS, 0.10)
add(fx, chime((69, 76, 81)), HOOK + 2.1, 0.17)
add(fx, riser(1.2), APP - 1.2, 0.13)
add(fx, impact(), APP, 0.42)
for at in POINTS:
    add(fx, tick(), APP + at, 0.12)
for at in (APP, PAGE, TESTS, JOBS, DEMO, END):
    add(fx, whoosh(), at - 0.27, 0.24)
for start in (TESTS, JOBS):
    for i in range(4):
        if i:
            add(fx, whoosh(0.3), start + i * BAR - 0.17, 0.13, 0.3 if i % 2 else -0.3)
        add(fx, tick(), start + i * BAR + 0.1, 0.12)
        add(fx, chime(), start + i * BAR + 1.25, 0.075)
with open(sys.argv[1], encoding="utf-8") as fh:
    for e in json.load(fh)["events"]:
        at = PAGE + e["f"] / FPS
        if e["t"] == "key":
            add(fx, key_sound(), at, 0.26, float(rng.uniform(-0.2, 0.2)))
        elif e["t"] == "click":
            add(fx, click(), at, 0.24)
add(fx, click(), DEMO + 1.0, 0.24)
add(fx, impact(), END, 0.30)
add(fx, chime((69, 76, 81, 88)), END + 0.35, 0.16)
add(fx, chime(), END + 2.5, 0.09)
add(fx, chime(), END + 5.625, 0.09)


def save(name, x):
    x = np.tanh(x * 1.1) / 1.1
    with wave.open(os.path.join(sys.argv[2], name), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(R)
        w.writeframes((np.clip(x.T, -1, 1) * 32000).astype("<i2").tobytes())


save("music.wav", music)
save("effects.wav", fx)
print(f"music peak {np.abs(music).max():.2f} rms {np.sqrt((music ** 2).mean()):.3f}, effects peak {np.abs(fx).max():.2f}")
