"""Generate the 16 first-person knife cues from scratch with NumPy and SciPy.

Run python Tools/BakeButterflyFoley.py from any directory. No sample inputs.
Each cue has its own seed so edits to one take leave the others unchanged.
"""
from pathlib import Path

import numpy as np
from scipy import signal
from scipy.io import wavfile


DEST = Path(__file__).resolve().parents[1] / 'Assets/Resources/TacticalFPS/Balisong'
HZ = 48000


def band(x, low, high):
    sos = signal.butter(2, (low, high), 'bandpass', fs=HZ, output='sos')
    return signal.sosfilt(sos, x)


def rms(x):
    return np.sqrt(np.mean(x * x))


def noise(t, rng, low, high):
    n = band(rng.standard_normal(len(t)), low, high)
    return n / rms(n)


def pulse(t, start, attack, decay):
    u = np.maximum(t - start, 0.)
    return -np.expm1(-u / attack) * np.exp(-u / decay)


def air(t, rng, at, width, brightness):
    """A moving pressure pulse, followed by eddies around the glove."""
    u = (t - at) / width
    sweep = 1.13 - .31 * np.tanh(u * 1.5)
    # Resample only the moving layer. The rush darkens as the blade passes.
    source = noise(np.arange(2 * len(t)), rng, 660 * brightness, 2350 * brightness)
    moving = np.interp(np.cumsum(sweep), np.arange(len(source)), source)
    rush = (.77 * moving + .36 * noise(t, rng, 2800, 6400)) * np.exp(-1.2 * u*u)
    body = noise(t, rng, 195, 790) * np.exp(-.82 * (u - .18)**2)
    cloth = noise(t, rng, 870, 3860) * np.exp(-.57 * (u - .62)**2)
    return rush + body * .86 + cloth * .27


def pin(t, rng, start, scale, damping):
    """Short inharmonic modes excited by a pin striking the stop."""
    age = np.maximum(0., t - start)
    snap = noise(t, rng, 1800, 8700) * pulse(t, start, .00009, .0035 * damping)
    snap += .74 * noise(t, rng, 540, 2750) * pulse(t, start, .00032, .010 * damping)
    # Modes disperse through the scales and die out quickly under a gloved grip.
    for centre, strength, decay in ((580, .62, .008), (1170, .49, .009),
                                    (2330, .51, .006), (3930, .58, .007),
                                    (5840, .33, .004)):
        for freq in centre * scale * rng.uniform(.925, 1.075, 3):
            phase = 2 * np.pi * freq * age + rng.uniform(-1, 1)
            snap += .52 * strength * np.sin(phase) * pulse(t, start, .00013, decay * damping)
    return snap


def twist(i):
    rng = np.random.default_rng(40100 + i)
    # Seconds to peak, gesture width, air colour, bearing level.
    # 04 (cloth) and 07 (flick) are shared with the fixed-blade karambit.
    at, width, colour, bearing = (
        (.062, .039, 1.02, .51), (.042, .032, 1.19, .70),
        (.051, .036, .91, .46), (.036, .027, .71, 0.),
        (.045, .029, 1.11, .64), (.056, .034, 1.03, .53),
        (.057, .041, .88, 0.), (.040, .029, 1.14, .66)
    )[i - 1]
    t = np.arange(round((at + 3.8 * width) * HZ)) / HZ
    x = air(t, rng, at, width, colour)
    if bearing:
        stop = at + width * rng.uniform(.56, 1.23)
        x += .37 * bearing * pin(t, rng, .007, 1.07, .61)
        x += bearing * pin(t, rng, stop, .91, .78)
        x += .36 * bearing * pin(t, rng, stop + .008, 1.16, .48)
    return x


def close(i):
    rng = np.random.default_rng(90700 + i)
    t = np.arange(round(HZ * .139)) / HZ
    speed = rng.uniform(.90, 1.12)
    lock = rng.uniform(.0065, .014)
    rebound = lock + rng.uniform(.013, .028)
    x = .48 * pin(t, rng, .0005, 1.17 * speed, .81)
    x += pin(t, rng, lock, speed, 1.18)
    x += .28 * pin(t, rng, rebound, 1.11 * speed, .75)
    x += .71 * noise(t, rng, 210, 750) * pulse(t, lock, .00045, .015)
    x += .17 * noise(t, rng, 650, 4650) * pulse(t, .0003, .002, .024)
    return x


def hit():
    rng = np.random.default_rng(3005)
    t = np.arange(round(HZ * .220)) / HZ
    x = .76 * pin(t, rng, .0005, .83, .89)
    x += .81 * noise(t, rng, 1040, 5280) * pulse(t, .001, .0004, .017)
    x += .91 * noise(t, rng, 270, 1050) * pulse(t, .003, .0014, .023)
    x += .80 * noise(t, rng, 95, 290) * pulse(t, .004, .0019, .032)
    x += .22 * noise(t, rng, 730, 3620) * pulse(t, .026, .0055, .033)
    return x


def bake(name, x, peak, level_db):
    # A few subdued early reflections give the metal depth without a reverb tail.
    dry = band(x, 76, 10000)
    x = dry.copy()
    for delay, gain in ((.0033, .098), (.0091, -.071), (.0169, .054)):
        n = round(HZ * delay)
        x[n:] += gain * dry[:-n]
    x[:24] *= np.linspace(0, 1, 24)
    x[-576:] *= np.linspace(1, 0, 576)
    x /= np.max(np.abs(x))
    # Keep the take-to-take loudness stable without flattening quiet attacks.
    target = 10 ** (level_db / 20)
    low, high = .01, 2.6
    for _ in range(14):
        drive = (low + high) / 2
        y = peak * np.tanh(x * drive) / np.tanh(drive)
        if rms(y) < target:
            low = drive
        else:
            high = drive
    true_peak = np.max(np.abs(signal.resample_poly(y, 4, 1)))
    if not (.073 < rms(y) < .185 and true_peak < .98 and y[0] == y[-1] == 0):
        raise ValueError(f'Check {name} levels: true peak {true_peak}, RMS {rms(y)}')
    pcm = np.rint(y * 32767).astype('<i2')
    wavfile.write(DEST / (name + '.wav'), HZ, pcm)
    print(f'{name:8s} {len(y)*1000/HZ:3.0f} ms  {20*np.log10(true_peak):5.2f} dBTP  '
          f'{20*np.log10(rms(y)):5.2f} dBFS RMS')


if __name__ == '__main__':
    for take in range(1, 9):
        bake(f'Twist{take:02}', twist(take), .73, -18.9)
    for take in range(1, 8):
        bake(f'Close{take:02}', close(take), .82, -19.1)
    bake('CloseHit', hit(), .86, -16.9)
