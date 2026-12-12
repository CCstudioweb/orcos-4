"""Rebuild the original short, mono effects used by PlaytestHUD and SalouFooting.
Run from any folder with Python 3 and NumPy. No sample library is required.
"""
from pathlib import Path
import wave
import numpy as np

OUT = Path(__file__).resolve().parents[1] / "Assets/Resources/Audio"
SR = 32000
rng = np.random.default_rng(4130)


def time(duration):
    return np.arange(round(duration * SR)) / SR


def noise(t, center, width):
    freqs = np.fft.rfftfreq(len(t), 1 / SR)
    band = np.exp(-0.5 * ((freqs - center) / width) ** 2)
    band[:3] = 0
    signal = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t))) * band, n=len(t))
    return signal / np.std(signal)


def env(t, delay, attack, decay):
    u = np.maximum(0, t - delay)
    return (1 - np.exp(-u / attack)) * np.exp(-u / decay)


def tone(t, hz):
    return np.sin(2 * np.pi * t * hz)


def save(name, y):
    y = np.tanh(y)
    y -= y.mean()
    y[-256:] *= np.linspace(1, 0, 256)
    y[:24] *= np.linspace(0, 1, 24)
    samples = (26000 * y / max(.05, np.abs(y).max())).astype("<i2")
    with wave.open(str(OUT / ("SFX_" + name + ".wav")), "wb") as stream:
        stream.setparams((1, 2, SR, 0, "NONE", "not compressed"))
        stream.writeframes(samples.tobytes())


def boot(wood, variant):
    t = time(.34 if wood else .24)
    pitch = [.95, 1.08, .995][variant]
    y = noise(t, 2300, 1420) * env(t, 0, .0009, .009) * .19
    y += noise(t, 130, 77) * env(t, 0, .0017, .031) * .53
    y += noise(t, 510, 270) * env(t, .003, .0015, .019) * .23
    toe = [.053, .038, .046][variant]
    y += noise(t, 680, 460) * env(t, toe, .002, .023) * .19
    if wood:
        for hz, amp in [(137, .38), (241, .33), (405, .18), (730, .10), (1040, .06)]:
            y += amp * tone(t, hz * pitch) * (env(t, 0, .001, .057) + .4 * env(t, toe, .001, .05))
    else:
        y += noise(t, 4300, 1980) * env(t, .013, .018, .049) * .049
        for delay in rng.uniform(.033, .12, 12):
            y += noise(t, rng.uniform(900, 6000), 1200) * env(t, delay, .0004, .003) * .027
    save(("Deck" if wood else "Stone") + str(variant + 1), y)


for i in range(3):
    boot(True, i)
    boot(False, i)

t = time(.32)
y = noise(t, 375, 260) * env(t, 0, .103, .061)
y += noise(t, 1720, 1050) * env(t, .045, .066, .04) * .33
save("Dodge", y)

t = time(.86)
y = noise(t, 179, 105) * env(t, 0, .008, .076) * .6
y += noise(t, 2600, 1600) * env(t, .025, .04, .121) * .21
y += noise(t, 610, 364) * env(t, .025, .034, .155) * .29
for delay, freq in zip(rng.uniform(.045, .61, 93), rng.uniform(408, 2700, 93)):
    u = np.maximum(0, t - delay)
    y += tone(u, freq * (1 + 11 * u)) * env(t, delay, .0013, .007) * .094 * (1 - delay)
save("HarborSplash", y)


def chime(name, notes, spacing, length):
    t = time(len(notes) * spacing + length)
    y = np.zeros_like(t)
    for idx, f in enumerate(notes):
        at = idx * spacing
        for ratio, amp in [(1, .52), (2, .14), (3.03, .048), (4.11, .069)]:
            y += amp * tone(t - at, f * ratio) * env(t, at, .002, length / (4.6 + ratio))
        y += .055 * noise(t, 1200, 720) * env(t, at, .001, .012)
    save(name, y)


chime("Countdown", [523.25], .04, .26)
chime("Wave", [523.25, 784], .07, .54)
chime("Victory", [392, 493.88, 587.33, 783.99, 987.77, 1174.66], .109, 1.69)
chime("Defeat", [329.63, 293.66, 246.94, 164.81], .16, 1.54)

