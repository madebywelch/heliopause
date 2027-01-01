# /// script
# dependencies = ["numpy", "scipy", "soundfile>=0.13", "pyloudnorm", "onnxruntime"]
# ///
"""Edit the cached hp-cdx8q takes. uv run Tools/Audio/film_mix.py OUT"""
import json
from pathlib import Path
import sys

import numpy as np
import pyloudnorm as pyln
import soundfile as sf
from scipy.signal import resample_poly, correlate, find_peaks, butter, sosfilt

import gate
from film_takes import folder, effects

rate = 48000
meter = pyln.Meter(rate)
out = Path(sys.argv[1])
out.mkdir(exist_ok=True, parents=True)


def load(name):
    x, r = sf.read(folder / (name + '.mp3'), always_2d=True)
    assert r == 44100
    return resample_poly(x, 160, 147, axis=0)


def segment(x, start, duration, fade_in=.005, fade_out=.04):
    i = round(start * rate)
    y = x[i:i+round(duration * rate)].copy()
    for edge, seconds in [(y, fade_in), (y[::-1], fade_out)]:
        n = round(seconds * rate)
        edge[:n] *= np.sin(np.linspace(0, np.pi/2, n))[:, None] ** 2
    return y


def gain(db):
    return 10 ** (db/20)


def level(x, db):
    return x * gain(db - meter.integrated_loudness(x))


def write(name, mix, target):
    # Stereo linked lookahead peak control with a slow release.
    from scipy.ndimage import maximum_filter1d, uniform_filter1d
    for _ in range(2):
        mix = level(mix, target)
        peak = maximum_filter1d(abs(mix).max(axis=1), 1441)
        mix *= uniform_filter1d(np.minimum(1, .82 / np.maximum(peak, .001)), 1201)[:, None]
    path = out / (name + '.wav')
    sf.write(path, mix, rate, subtype='PCM_24')
    x, r = sf.read(path)
    music = name in ('A', 'B')
    issues = gate.inspect(x, r, 'Resources/Music/'+name if music else name,
                          dict(phrase=True, prompt=name), describe=True)
    tp = 20*np.log10(abs(resample_poly(x, 4, 1, axis=0)).max())
    print(name, round(meter.integrated_loudness(x), 2), round(tp, 2), issues, flush=True)
    return x, round(float(tp), 2)


def score(name, fx):
    a = name == 'A'
    raw = load(name+'2')
    mix = np.zeros((76*rate, 2))

    def place(t, x):
        i = round(t*rate)
        mix[i:i+len(x)] += x

    place(0, level(segment(raw, 0, 14, .1, .45), -29))
    place(6.22, level(fx['breath'], -26))
    build = segment(raw, 14 if a else 26, 6, .15, .16)
    place(14, level(build, -20) * np.linspace(.25, 1.35, len(build))[:, None])
    place(16, level(fx['rise'], -23))
    place(20, level(segment(raw, 18.018 if a else 32.014, 24, .003, .06), -14))
    # Leave only a remote reflection of the opening under the held shot.
    place(44, level(segment(raw, 1, 10, .5, 2), -46))
    if a:
        place(54, level(segment(raw, 54.018, 16, .003, .04), -12))
        # Move the choir's 155/232 Hz pedal down to D/A. Two overlapping swells.
        choir = resample_poly(load('choir0'), 106, 100, axis=0)
        choir = sosfilt(butter(2, [535, 575], 'bandstop', fs=rate, output='sos'), choir, axis=0)
        for t, db in [(53.9, -21), (60.9, -18)]:
            place(t, level(segment(choir, 1, 9.5, .6, 1), db))
        place(70, level(segment(raw, 70.018, 5.95, .004, .5), -14))
    else:
        # Reprise the hook then jump over the stripped-down break.
        place(54, level(segment(raw, 48.014, 8, .003, .012), -12))
        place(62, level(segment(raw, 64.014, 8, .003, .012), -11))
        stab = level(segment(raw, 32.014, .46, .003, .2), -12)
        for i in range(13):
            place(70+i*.375, stab[:, ::-1 if i%2 else 1] * gain(-10-3*i if i else 0))
    for t, db in [(20, -19), (54, -17), (70, -13)]:
        place(t, level(fx['hit'], db))
    return mix


def cues(name, x, tp):
    def loud(start, end):
        value = meter.integrated_loudness(x[start*rate:end*rate])
        return round(float(value), 2) if np.isfinite(value) else None

    beats = []
    tempos = []
    for start, end in [(20, 44), (54, 70)]:
        y = x[start*rate:end*rate].mean(axis=1)
        # Spectral flux at 5 ms intervals. Fit the pulse to the repeating attacks.
        frames = np.lib.stride_tricks.sliding_window_view(y, 1920)[::240]
        spec = abs(np.fft.rfft(frames*np.hanning(1920)))
        flux = np.maximum(0, np.diff(spec, axis=0)).sum(1)
        z = flux - flux.mean()
        ac = correlate(z, z)[len(z)-1:]
        lag = int(np.argmax(ac[90:111])) + 90
        tempos.append(round(12000/lag, 2))
        peaks = find_peaks(flux, distance=35, prominence=np.percentile(flux, 80)*.6)[0]
        beats.extend(round(start + (int(i)+4)*.005, 3) for i in peaks if 14 < i < len(flux)-16)
        beats.append(start)
    beats.append(70)
    data = dict(seconds=76, build=14, drop=20, silence=[44, 54], **{'return':54}, last_hit=70,
                bpm=120, measured_bpm=tempos, beats=sorted(beats),
                pulse=[i/2 for i in [*range(40,88), *range(108,141)]],
                integrated_lufs=loud(0,76), true_peak_dbtp=tp,
                section_lufs={f'{i}-{j}': loud(i,j) for i,j in zip([0,14,20,44,54,70],[14,20,44,54,70,76])},
                lufs_per_second=[loud(i,i+1) for i in range(76)])
    print(name, tempos, data['section_lufs'], len(beats), flush=True)
    (out / (name+'.json')).write_text(json.dumps(data, indent=2, allow_nan=False)+'\n')


if __name__ == '__main__':
    fx = {}
    for name, take in [('hit',2), ('rise',2), ('breath',0), ('engine',0)]:
        source = load(name+str(take))
        if name == 'hit':
            source = resample_poly(source, 8, 7, axis=0)
        start = 1.22 if name == 'breath' else 0
        clip = segment(source, start, effects[name][0]-start, .004, .12)
        fx[name], _ = write(name, clip, -21 if name == 'breath' else -17)
    for name in 'AB':
        cues(name, *write(name, score(name, fx), -14))
