"""Rebuild report and mechanical cues from the local Tactical FPS Animations SFX folder.

The source directory is supplied at bake time. Nothing from the package or the
generated mix needs to be checked into git. scipy / numpy, no realtime DSP.
"""
from pathlib import Path
import warnings
import numpy as np
from scipy import signal
from scipy.io import wavfile

HZ = 48000
MODEL = {
    'M4A1': 'TR15', 'MP7': 'MKR9', 'M1911': 'WK-11_Viper',
    'HC50': 'R08', 'M870': 'Herrington_11-87', 'Chigurh': 'Herrington_11-87',
    'KR76': 'AK105', 'MG55': 'MX68', 'SR7': 'Mk14EBR', 'Oryx': 'SRM-12',
}


def pcm(path):
    with warnings.catch_warnings():
        warnings.filterwarnings("ignore", message="Chunk .* not understood.*")
        rate, raw = wavfile.read(path)
    assert raw.dtype == np.int16, path
    x = raw.reshape(len(raw), -1).mean(axis=1) / 32768.
    if rate != HZ:
        x = signal.resample_poly(x, HZ, rate)
    return signal.sosfilt(signal.butter(2, 45, 'high', fs=HZ, output='sos'), x)


def filt(x, fc, mode, order=2):
    return signal.sosfilt(signal.butter(order, fc, mode, fs=HZ, output='sos'), x)


def retime(x, n):
    return np.interp(np.linspace(0, len(x) - 1, n), np.arange(len(x)), x)


def save(dest, x, rate=HZ):
    assert np.all(np.isfinite(x)) and abs(x).max() <= .96 and abs(x).max() >= .08, dest
    dest.parent.mkdir(parents=True, exist_ok=True)
    wavfile.write(dest, rate, np.rint(x * 32767.).astype(np.int16))


def source_clips(inputs, model):
    # Both spellings (Unsupressed and Unsuppressed) occur in the original pack.
    loud, quiet = [], []
    for key, path in sorted(inputs.items()):
        token = 'S_' + model + '_'
        if not key.startswith(token):
            continue
        part = key[len(token):].lower()
        if 'suppressed' in part and 'unsuppressed' not in part:
            quiet.append(path)
        elif any(tag in part for tag in ['with_tail', 'fire_', 'shot_', 'gunshot_', 'shotonly']):
            loud.append(path)
    expected = {'TR15': (12, 6), 'WK-11_Viper': (3, 0), 'R08': (3, 0), 'SRM-12': (1, 3)}
    assert (len(loud), len(quiet)) == expected.get(model, (3, 3)), (model, loud, quiet)
    return loud, quiet


def extract(path):
    # Some takes have up to 55 ms of dead space at their head, and tails
    # lasting 10 s. Separate the direct field from the room return.
    x = pcm(path)
    attack = np.flatnonzero(np.abs(x) > .044 * np.max(np.abs(x[:HZ//4])))[0]
    x = x[max(0, attack - 9):][:HZ]
    return x / np.sqrt(np.mean(x[:4800] ** 2))


def voice(inputs, dest, settings):
    name, _, bass, presence, decay, _, delay = settings
    loud, quiet = source_clips(inputs, MODEL[name])
    main = [extract(p) for p in loud]
    suppressed = [extract(p) for p in quiet]
    # R08 and Viper have no suppressed takes. Preserve *their* attacks rather
    # than borrowing another receiver's recording.
    if not suppressed:
        for x in main:
            t = np.arange(len(x)) / HZ
            suppressed.append(filt(x, 3000, 'low') * .8 + .22 * x * np.exp(-t/.018))
    target = dest / name
    rng = np.random.default_rng(1724 + sum(i * ord(v) for i, v in enumerate(name)))
    for slot in range(18 if name == 'M4A1' else 10):
        # Retain the original 00-11 resource names. Extra TR15 takes occupy 12-19.
        quiet_shot = 6 <= slot < 10 or slot >= 16
        alt = (slot - 12 if quiet_shot else slot - 4) if slot >= 10 else (slot - 6 if quiet_shot else slot)
        group = suppressed if quiet_shot else main
        dry = group[alt % len(group)]
        rate = rng.uniform(.976, 1.018) if alt >= len(group) else 1.
        n = int(HZ * min(.86, .34 + decay * 8.4))
        x = retime(dry[:int(rate * n)], n)
        t = np.arange(n) / HZ
        # Keep the transient and receiver noise, trim the baked-in distant
        # wash before the indoor reflections/return are added by the mixer.
        split = .12 if quiet_shot else .15
        back = .087 if quiet_shot else .143
        envelope = np.exp(-np.maximum(0, t - split) / back)
        weight = filt(x, [bass * .45, bass * 1.68], 'band')
        edge = filt(x, [presence * .59, presence * 1.95], 'band')
        y = x + weight * .20 * np.exp(-t/.082) + edge * .27 * np.exp(-t/.043)
        y *= envelope
        y[:9] *= np.linspace(0., 1., 9)
        y[-1200:] *= np.linspace(1., 0., 1200)
        # Similar early RMS across all firing modes. Level difference for a
        # suppressor is applied only at runtime, so we don't duck it twice.
        ref = .247 if quiet_shot else (.284 if bass <= 150 else .266)
        ref *= rng.uniform(.98, 1.02)
        y *= ref / np.sqrt(np.mean(y[:4800]**2))
        for _ in range(3):
            clean = .895 * np.tanh(y / .895)
            y *= ref / np.sqrt(np.mean(clean[:4800]**2))
        assert np.flatnonzero(abs(clean) > .01)[0] < HZ * .002
        index = slot if slot < 10 else slot + 2
        save(target / f'{index:02d}.wav', clean)
    # Render near-ear snap and exterior reflection from the same mic/take.
    # Each remains on a separate bus so indoor, full-auto and hit ducking work.
    attack = filt(main[0][:2600], [presence * .51, presence * 2.12], 'band')
    attack *= np.exp(-np.arange(len(attack)) / (HZ * .008))
    attack[:8] *= np.linspace(0, 1, 8)
    save(target / '10.wav', .81 * attack / np.max(abs(attack)))
    tail = np.zeros(int(HZ * (delay + .54)))
    for ix, (offset, gain) in enumerate(((delay, 1.), (delay+.03, .51), (delay*1.76, .29))):
        d = int(offset * HZ)
        n = len(tail) - d
        y = filt(main[ix % len(main)][:n], [280, presence * .89], 'band')
        y *= np.exp(-np.arange(n) / (HZ * .121))
        y[:96] *= np.linspace(0, 1, 96)
        tail[d:] += gain * y
    tail[-480:] *= np.linspace(1, 0, 480)
    save(target / '11.wav', .82 * tail / np.max(abs(tail)))
    return set(loud + quiet)


def grip(x, duration):
    # Cut a fast presentation from the authored cloth lead and hard stop.
    # This keeps a short hand movement from pitching a 2 s track up by 8x.
    x = x / np.max(np.abs(x))
    length = int(HZ * duration)
    side = length // 3
    hot = np.argmax(abs(x))
    left = np.clip(hot - side, 0, max(0, len(x) - length))
    detail = x[left:left+length].copy()
    onset = np.flatnonzero(abs(x) > .024)[0]
    bed = retime(x[max(0, onset - 500):], len(detail))
    return detail + .24 * bed


def handling(inputs, dest):
    folder = dest / 'Handling'
    keys = set()
    def render(key, source, duration=None):
        if key in keys:
            return
        keys.add(key)
        x = pcm(inputs['S_' + source])
        if duration:
            x = grip(x, duration)
        else:
            # Keep normalized timing of reload-independent hand contacts,
            # including the catch at the end of a magazine check.
            if len(x) > 7.2 * HZ:
                x = retime(x, int(7.2 * HZ))
        x = signal.resample_poly(x, 1, 2)
        x[:80] *= np.linspace(0., 1., 80)
        x[-420:] *= np.linspace(1., 0., 420)
        x = np.tanh(1.76 * x / np.max(abs(x)))
        save(folder / (key + '.wav'), .82 * x, HZ//2)
    for weapon, model in MODEL.items():
        if weapon == 'Chigurh':
            continue  # shares the Herrington action set
        for action, duration in [('Draw',.225), ('Holster',.166), ('Inspect',None), ('Check',None)]:
            if action == 'Check':
                if weapon in ('MG55', 'M870'):
                    continue
                suffix = next(n for n in ('MagCheck','Mag_Check','AmmoCheck') if 'S_'+model+'_'+n in inputs)
            elif weapon == 'MG55' and action == 'Draw':
                suffix = 'Equip'
            else:
                suffix = action
            render(weapon + '_' + action, model + '_' + suffix, duration)
    render('MP7_Equip', 'MKR9_Equip')
    render('QuickDraw', 'DrawPistolWithoutHolster', .162)
    render('QuickHolster', 'HolsterPistolWithoutHolster', .131)
    render('Attach', 'Herrington_11-87_Attach_Suppressor')
    render('Detach', 'Herrington_11-87_Detach_Suppressor')
    render('BipodDeploy', 'SRM-12_BipodDeploy')
    render('BipodStow', 'SRM-12_BipodStow')
    render('Pickup', 'Pickup', .38)
    render('AimIn', 'Aim_In', .206)
    render('AimOut', 'Aim_Out', .18)
    render('FireMode', 'FireMode', .156)
    return len(keys)


def bake(root, dest, voices):
    inputs = {p.stem: p for p in root.rglob('*') if p.suffix.lower()=='.wav'}
    if len(inputs) != 149:
        raise RuntimeError(f"Expected Tactical FPS Animations 4.1.1 SFX folder, found {len(inputs)} WAV names")
    sources = set()
    for settings in voices:
        sources.update(voice(inputs, dest, settings))
    count = handling(inputs, dest)
    print(f"Baked {len(sources)} distinct source reports, 128 player/AI cues, {count} handling cues")


if __name__ == '__main__':
    import argparse
    from BakeFieldReports import DEST, VOICES
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sfx", type=Path)
    parser.add_argument("--dest", type=Path, default=DEST)
    args = parser.parse_args()
    bake(args.sfx, args.dest, VOICES)
