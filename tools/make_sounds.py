#!/usr/bin/env python3
"""Synthesises AVAWolfCastle's sound effects and tunes into ../src/AVAWolfCastle/Sounds as 16-bit mono WAV.

Nothing is sampled: every effect is built here from square, triangle and
noise voices, and the tunes are new compositions. Run it from anywhere:
    python3 tools/make_sounds.py
"""
import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AVAWolfCastle", "Sounds")
RNG = random.Random(2026)


def write(name, samples, volume=0.7):
    peak = max(1e-9, max(abs(s) for s in samples))
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(s / peak * volume * 32767)) for s in samples))


def voice(kind, phase):
    p = phase % 1.0
    if kind == "square":
        return 1.0 if p < 0.5 else -1.0
    if kind == "pulse":
        return 1.0 if p < 0.25 else -1.0
    if kind == "tri":
        return 4 * p - 1 if p < 0.5 else 3 - 4 * p
    if kind == "saw":
        return 2 * p - 1
    return RNG.uniform(-1, 1)


def tone(seconds, f0, f1=None, kind="square", attack=0.004, release=1.0, vibrato=0.0, vib_rate=8.0, gain=1.0):
    """A note gliding from f0 to f1 (exponentially), with a short attack and a shaped decay."""
    n = int(RATE * seconds)
    f1 = f1 or f0
    out, phase, held = [], 0.0, 0.0
    for i in range(n):
        t = i / RATE
        f = f0 * (f1 / f0) ** (i / max(1, n - 1))
        if vibrato:
            f *= 1 + vibrato * math.sin(2 * math.pi * vib_rate * t)
        phase += f / RATE
        if kind == "noise":
            # Noise re-sampled at the voice's rate: a lower 'pitch' sounds rougher.
            if int(phase) != int(phase - f / RATE):
                held = RNG.uniform(-1, 1)
            s = held
        else:
            s = voice(kind, phase)
        env = min(1.0, t / attack) * (1 - i / n) ** release
        out.append(s * env * gain)
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def cat(*parts):
    out = []
    for p in parts:
        out.extend(p)
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    out = [0.0] * n
    for p in parts:
        for i, v in enumerate(p):
            out[i] += v
    return out


NOTES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def hz(note):
    n = NOTES[note[0]]
    rest = note[1:]
    while rest and rest[0] in "#b":
        n += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((12 * (int(rest) + 1) + n - 69) / 12)


def tune(bpm, lead, bass, kind="pulse"):
    """Two voices: a lead and a bass line, as (note, beats) lists; '-' is a rest."""
    beat = 60.0 / bpm

    def line(notes, k, gain, release):
        out = []
        for note, beats in notes:
            d = beats * beat
            out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=k, release=release, gain=gain))
        return out

    return mix(line(lead, kind, 0.55, 0.6), line(bass, "tri", 0.6, 0.3))


def main():
    os.makedirs(OUT, exist_ok=True)
    # Guns: the agent's pistol crack, the guards' heavier rifles, a dry click, a whine off the stone.
    write("Shot.wav", mix(tone(0.12, 2400, 300, "noise", release=1.6), tone(0.08, 300, 120, "square", release=1.4, gain=0.6)), 0.7)
    write("GuardShot.wav", mix(tone(0.18, 1500, 160, "noise", release=1.3), tone(0.12, 180, 70, "tri", release=1.2, gain=0.8)), 0.7)
    write("Empty.wav", cat(tone(0.015, 3000, 2500, "square", release=2), silence(0.04), tone(0.015, 2600, 2400, "square", release=2)), 0.3)
    write("Ricochet.wav", cat(tone(0.02, 3000, 2000, "noise"), tone(0.22, 2800, 1400, "tri", release=1.2, vibrato=0.02, vib_rate=30)), 0.3)
    # Bodies: a guard hit, the agent hurt, a guard falling, the agent falling.
    write("Hit.wav", tone(0.1, 500, 200, "square", release=1.5), 0.4)
    write("Hurt.wav", cat(tone(0.08, 220, 160, "saw", release=0.8), tone(0.18, 160, 90, "saw", release=1.2)), 0.55)
    write("GuardDown.wav", cat(tone(0.14, 400, 120, "square", release=1.0), tone(0.2, 160, 60, "noise", release=1.4, gain=0.6)), 0.5)
    write("Die.wav", cat(*[tone(0.12, hz(n), kind="square", release=0.7) for n in ["E4", "D#4", "D4", "C#4"]], tone(0.5, hz("C4"), hz("A2"), "square", release=1.0)), 0.5)
    # Guards: hands up (a falling two-note), the alarm (a klaxon), a suspicious grunt.
    write("Yield.wav", cat(tone(0.12, hz("G5"), kind="tri", release=0.6), tone(0.25, hz("D5"), kind="tri", release=0.9)), 0.45)
    write("Alarm.wav", cat(*[tone(0.18, f0, f1, "saw", attack=0.01, release=0.2) for f0, f1 in [(500, 800), (500, 800), (500, 800)]]), 0.45)
    write("Huh.wav", tone(0.22, 180, 260, "saw", attack=0.03, release=0.8, vibrato=0.03, vib_rate=12), 0.4)
    write("Step.wav", tone(0.04, 300, 150, "noise", release=1.6), 0.25)
    # Grenades: the throw, and the blast.
    write("Throw.wav", tone(0.18, 300, 900, "noise", attack=0.02, release=0.6), 0.25)
    write("Boom.wav", mix(tone(0.9, 900, 30, "noise", release=0.8), tone(0.7, 120, 30, "tri", release=0.9, gain=0.9)), 0.9)
    # Searching: the lock picked, the rummage, things found.
    write("Searching.wav", cat(*[cat(tone(0.03, RNG.uniform(1500, 2500), None, "square", release=1.5, gain=0.5), silence(0.07)) for _ in range(4)]), 0.25)
    write("Unlock.wav", cat(tone(0.04, 1800, 1700, "square", release=1.2), silence(0.05), tone(0.08, 900, 600, "square", release=1.0)), 0.35)
    write("Pickup.wav", cat(tone(0.05, hz("A5"), kind="pulse", release=0.6), tone(0.1, hz("E6"), kind="pulse", release=0.8)), 0.4)
    write("Treasure.wav", cat(*[tone(0.06, hz(n), kind="tri", release=0.5) for n in ["E6", "G6", "B6", "E7"]], tone(0.3, hz("B6"), kind="tri", release=1.0)), 0.4)
    write("Uniform.wav", cat(tone(0.1, 400, 600, "noise", attack=0.02, release=0.8), tone(0.1, 600, 400, "noise", attack=0.02, release=0.8)), 0.3)
    write("Door.wav", cat(tone(0.25, 140, 110, "saw", attack=0.05, release=0.6, vibrato=0.04, vib_rate=20), tone(0.08, 90, 70, "noise", release=1.5)), 0.4)

    # Tunes, written for this game. The plans in hand: a short rising fanfare in D minor.
    write("Plans.wav", tune(150,
        [("D5", 0.5), ("F5", 0.5), ("A5", 0.5), ("D6", 1.0), ("C6", 0.5), ("D6", 1.5)],
        [("D3", 1), ("A2", 1), ("Bb2", 1), ("A2", 1)], kind="pulse"), 0.6)
    # Out of the gate: a quick, bright march.
    write("Escape.wav", tune(160,
        [("G4", 0.5), ("C5", 0.5), ("E5", 0.5), ("G5", 0.75), ("E5", 0.25), ("G5", 0.5), ("C6", 1.5), ("-", 0.5)],
        [("C3", 1), ("G2", 1), ("C3", 1), ("G2", 0.5), ("C3", 1.5)], kind="square"), 0.6)
    # Captured: slow and low.
    write("GameOver.wav", tune(66,
        [("A4", 1), ("G4", 1), ("E4", 1), ("F4", 1), ("D4", 1), ("C#4", 1), ("D4", 2)],
        [("D2", 2), ("A1", 2), ("Bb1", 2), ("D2", 2)], kind="tri"), 0.6)
    # The war won: a longer fanfare in C.
    write("Victory.wav", tune(140,
        [("C5", 0.5), ("E5", 0.5), ("G5", 0.5), ("C6", 1), ("B5", 0.5), ("A5", 0.5), ("G5", 0.5), ("E5", 0.5), ("F5", 0.5), ("A5", 0.5), ("C6", 0.5), ("E6", 2)],
        [("C3", 1), ("G2", 1), ("A2", 1), ("E2", 1), ("F2", 1), ("G2", 1), ("C3", 2)]), 0.65)
    print("sounds written to", os.path.normpath(OUT))


if __name__ == "__main__":
    main()
