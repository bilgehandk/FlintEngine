#!/usr/bin/env python3
"""Writes the looping theme of the Ember Run sample game (standard library only).

Eight bars of a square wave melody over a triangle bass in A minor. Every note fades in and out, so the file starts and
ends in silence and loops without a click.
"""
import math
import os
import struct
import wave

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(ROOT, "Assets/Game/Audio/theme.wav")
RATE = 22050
BEAT = 0.25  # seconds of an eighth note
# Note names to semitones from A4.
NOTES = {"A2": -24, "F2": -28, "G2": -26, "E2": -29, "C3": -21,
         "A4": 0, "B4": 2, "C5": 3, "D5": 5, "E5": 7, "G4": -2, "F4": -4, "E4": -5, ".": None}
MELODY = ("A4 C5 E5 C5 A4 C5 E5 .  "
          "F4 A4 C5 A4 F4 A4 C5 .  "
          "G4 B4 D5 B4 G4 B4 D5 .  "
          "E4 G4 B4 G4 E5 D5 C5 B4").split()
BASS = ["A2", "F2", "G2", "E2"]


def frequency(name):
    return 440.0 * 2 ** (NOTES[name] / 12)


def tone(buffer, start, length, name, volume, shape):
    if NOTES[name] is None:
        return
    pitch = frequency(name)
    first, count = int(start * RATE), int(length * RATE)
    attack, release = int(0.008 * RATE), int(0.05 * RATE)
    for i in range(count):
        phase = (i * pitch / RATE) % 1
        if shape == "square":
            value = 1.0 if phase < 0.5 else -1.0
        else:
            value = 4 * abs(phase - 0.5) - 1
        envelope = min(1.0, i / attack, (count - 1 - i) / release)
        buffer[first + i] += value * envelope * volume


def render():
    buffer = [0.0] * int(len(MELODY) * BEAT * RATE)
    for i, name in enumerate(MELODY):
        tone(buffer, i * BEAT, BEAT, name, 0.16, "square")
    for bar, name in enumerate(BASS):
        for beat in range(4):
            tone(buffer, (bar * 8 + beat * 2) * BEAT, BEAT * 1.8, name, 0.32, "triangle")
    return buffer


def main():
    samples = render()
    with wave.open(TARGET, "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s)) * 32767)) for s in samples))
    print(f"{TARGET}: {len(samples) / RATE:.1f} s, peak {max(abs(s) for s in samples):.2f}")


if __name__ == "__main__":
    main()
