"""Bake the licensed shot library for local and spatial playback. Requires numpy and scipy."""
from pathlib import Path
import numpy as np
from scipy import signal
from scipy.io import wavfile

ASSETS = Path(__file__).resolve().parents[1] / "Assets"
MIX = ASSETS / "TacOps/Audio/FieldMix"
RAW = ASSETS / "Resources/FieldShots"
DEST = ASSETS / "Resources/FieldReports"
RATE = 48000
# Internal weapon id, donor, body resonance, crack band, body decay, rate, reflection delay.
VOICES = [
    ("M4A1", "Shot_M4A1", 174, 3320, .032, 1.00, .082),
    ("MP7", "Shot_MP7", 226, 4180, .019, 1.02, .061),
    ("M1911", "Shot_M1911", 203, 3710, .023, .98, .074),
    ("M870", "Breach_ShotM870", 128, 2750, .046, .96, .092),
    ("KR76", "KR76_Fire", 148, 2430, .036, .98, .094),
    ("MG55", "MG55_Fire", 116, 2100, .042, .97, .087),
    ("SR7", "SR7_Fire", 141, 3950, .039, 1.00, .118),
    ("HC50", "HC50_Fire", 124, 3020, .036, .99, .103),
    ("Chigurh", "Breach_ShotM870", 168, 4670, .029, 1.075, .076),
    ("Oryx", None, 101, 3440, .054, 1.0, .153),
]


def read(path):
    hz, pcm = wavfile.read(path)
    assert hz == RATE and pcm.dtype == np.int16, path
    x = pcm.astype(float).reshape(len(pcm), -1).mean(axis=1) / 32768
    start = max(0, np.flatnonzero(abs(x) >= .012)[0] - 9)
    x = x[start:start + int(1.55 * RATE)]
    x[-3600:] *= np.linspace(1, 0, 3600)
    return x / np.sqrt(np.mean(x[:4800]**2)) * .224


def band(x, lo, hi):
    return signal.sosfilt(signal.butter(2, [lo, hi], fs=RATE, btype="band", output="sos"), x)


def write(folder, index, y):
    y[:12] *= np.linspace(0, 1, 12)
    y[-180:] *= np.linspace(1, 0, 180)
    y = np.tanh(y * 1.22)
    y *= .87 / max(.001, np.max(abs(y)))
    if index < 10:
        assert np.flatnonzero(abs(y) > .01)[0] < RATE * .002
    wavfile.write(folder / f"{index:02d}.wav", RATE, np.rint(y * 32767).astype(np.int16))


def stretch(x, rate):
    return np.interp(np.arange(0, len(x)-1, rate), np.arange(len(x)), x)


def bake(name, src, hz, center, decay, rate, delay):
    rng = np.random.default_rng(sum(ord(c) << (i * 7) for i, c in enumerate(name)))
    folder = DEST / name
    folder.mkdir(parents=True, exist_ok=True)
    loud = [read(p) for p in sorted(MIX.glob(f"Mix_{src}_*.wav"))] if src else [read(RAW / "S_SRM-12_ShotWithBolt.wav")]
    quiet = [read(p) for p in sorted(RAW.glob("S_SRM-12_Fire_Suppressed_*.wav" if name == "Oryx" else "S_Herrington_11-87_Suppressed_*.wav"))] if name in ("Oryx", "Chigurh") else [read(p) for p in sorted(MIX.glob("Mix_Shot_Suppressed_*.wav"))]
    assert loud and quiet
    for i in range(10):
        sup = i >= 6
        # Preserve the timing of the embedded bolt. Only the blast is revoiced.
        dry = stretch(loud[i % len(loud)], 1 if not src else rate * rng.uniform(.981, 1.019))
        if sup:
            y = stretch(quiet[(i-6) % len(quiet)], np.clip((hz / 170)**.28, .89, 1.1) * rng.uniform(.99, 1.01))
            n = min(len(y), len(dry), 9600)
            y[:n] += .39 * band(dry[:n], 120, 2300) * np.exp(-np.arange(n) / 1680)
        else:
            y = dry
        t = np.arange(len(y)) / RATE
        f = hz * rng.uniform(.93, 1.07)
        noise = rng.normal(size=len(t))
        body = np.sin(2*np.pi*f*(t*.74 + .009*(1-np.exp(-t/.011)))) * np.exp(-t/decay)
        crack = band(noise, .51*center, 1.8*center) * np.exp(-t/rng.uniform(.004, .009))
        air = band(noise, f, 7*f) * np.exp(-t/decay)
        y += (.65 if sup else 1.) * (.123*body + .191*crack + .21*air)
        d = int(RATE * rng.uniform(.007, .017))
        y[d:] += band(y[:-d], 550, center) * (.12 if sup else .22) * np.exp(-t[:-d]/.055)
        write(folder, i, y)
    # Separate near-ear snap and diffuse outdoor return. Runtime controls each independently.
    t = np.arange(2550) / RATE
    edge = band(rng.normal(size=len(t)), center*.69, center*2.35) * np.exp(-t/.0042)
    edge += .52 * np.sin(2*np.pi*t*center*.42) * np.exp(-t/.0035)
    write(folder, 10, edge)
    t = np.arange(int(RATE * (delay + .48))) / RATE
    tail = np.zeros_like(t)
    for dt, gain in [(delay, .92), (delay+.031, .49), (delay*1.9, .28), (delay*2.2, .21)]:
        d = int(dt*RATE)
        n = min(len(loud[0]), len(t)-d)
        tail[d:d+n] += gain * band(loud[0][:n], 285, center*.73) * np.exp(-t[:n]/.069)
    tail += .22 * band(rng.normal(size=len(t)), 330, 1880) * np.where(t > delay, np.exp(-(t-delay)/.127), 0)
    write(folder, 11, tail)


def debris(folder, surface, variant):
    # The contact itself already plays at t=0. These fragments and resonances follow it.
    rng = np.random.default_rng(7293 + surface*90 + variant)
    length = int(.468 * RATE)
    y = np.zeros(length)
    start = int(RATE * (rng.uniform(.069, .080) if surface < 5 else rng.uniform(.043, .048)))

    def knock(offset, gain, freq, decay, tone, width=1.0):
        pos = start + int(offset * RATE)
        t = np.arange(length - pos) / RATE
        f = freq * rng.uniform(.944, 1.052)
        n = band(rng.normal(size=len(t)), f * .4, min(f*3.7*width, 16000))
        ring = np.sin(2*np.pi*f*t) + .42*np.sin(2*np.pi*f*1.681*t)
        x = tone*ring + (1-tone)*n*2.1
        y[pos:] += gain * x * np.exp(-t/decay) * np.minimum(1, t/.00036)

    if surface == 0:   # mineral fracture, then a short cascade of grit
        knock(.0, .73, 820, .027, .16)
        for j in range(12):
            knock(.021 + j*.011+rng.uniform(0,.009), .72-j*.031,
                  rng.uniform(1170,3560), rng.uniform(.002,.008), .24)
    elif surface == 1:  # sheet resonance, with a short glancing edge
        knock(0, .58, 482, .050, .49)
        knock(.004, .75, 1380, .098, .87)
        knock(.009, .43, 3390, .057, .86)
        knock(.028, .21, 746, .047, .81)
    elif surface == 2:  # hollow stock and two uneven splitting sounds
        knock(0, .86, 372, .026, .68)
        knock(.014, .57, 1010, .011, .30)
        knock(.061, .78, 295, .029, .54)
        knock(.055, .36, 1820, .010, .16)
        knock(.105, .40, 650, .012, .41)
    elif surface == 3:  # broad low thud and granular wash
        knock(0, 1.05, 148, .037, .28)
        knock(.024, .58, 326, .046, .02)
        knock(.046, .17, 1470, .051, 0)
    elif surface == 4:  # individual ringing shards with a shrinking space between collisions
        knock(0, .47, 2600, .019, .13)
        for j in range(17):
            knock(.008+.001*j*(26-j*.56)+rng.uniform(0,.009),
                  rng.uniform(.28,.55)*(1-j/26), rng.uniform(2420,6010),
                  rng.uniform(.014,.041), .83)
    elif surface == 5:  # vest fabric, short heavy contact
        knock(.0, .84, 229, .028, .42)
        knock(.011, .47, 515, .020, .12)
        knock(.025, .27, 916, .012, .08)
    elif surface == 6:  # intact plate, compact and harder than the vest
        knock(.0, .78, 702, .034, .72)
        knock(.004, .58, 2050, .041, .67)
        knock(.019, .31, 1117, .022, .73)
    else:  # precision tap, no kill chime
        knock(.0, .58, 1740, .018, .55)
        knock(.009, .69, 3340, .032, .71)
    y = np.tanh(y * 1.24)
    y[-480:] *= np.linspace(1,0,480)
    y *= min(.86/np.max(abs(y)), .198/np.sqrt(np.mean(y[start:start+5760]**2)))
    wavfile.write(folder / f"{surface*3+variant:02d}.wav", RATE, np.rint(y*32767).astype(np.int16))


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pack-sfx", type=Path, help="Tactical FPS Animations 4.1.1 SFX directory")
    parser.add_argument("--dest", type=Path, default=DEST)
    args = parser.parse_args()
    DEST = args.dest
    if args.pack_sfx:
        from BakePackReports import bake as bake_pack
        bake_pack(args.pack_sfx, DEST, VOICES)
    elif (DEST / "M4A1/19.wav").exists() or (DEST / "Handling").exists():
        # Don't overwrite the first 12 slots of a 20-slot pack bank with legacy clips.
        print("Keeping existing tactical reports. Use --pack-sfx to rebuild them.")
    else:
        for voice in VOICES:
            bake(*voice)
        print(f"Baked {len(VOICES)} legacy weapon banks.")
    surfaces = DEST / "Surfaces"
    surfaces.mkdir(parents=True, exist_ok=True)
    for material in range(8):
        for take in range(3):
            debris(surfaces, material, take)
    print("Baked 24 impact responses.")
