"""Procedural sound design for the station / submarine prototype. Sounds are synthesized here (noise, oscillators,
FFT-domain filters, convolution reverb from a generated impulse response). Playtest pass E1 (AU-001) layers recorded CC0
material under the synthesis where a real contact sells it (boots, metal hits, hatches, clamps, hull knocks): Kenney's
Impact Sounds, decoded to Art/AudioSource/cc0/ by convert_cc0.py (see Docs/Credits.md). It also adds the diver's
helmet breathing loops (AU-004).

Run with Blender's bundled Python (has numpy):  "<blender>/python/bin/python.exe" Art/AudioSource/make_audio.py [nav]
("nav" writes only the navigation cues: the transponder ping, the homing bell and the proximity tick; "chapel" only the
milestone 2 dive: the anchor, the collar, the airlock valve, flood and pump, and boots on silt and stone; "air" only
milestone 3's air banks: the recall horn, the helmets' air cut off, the bottle's valve and the bottle and laboured breathing;
"congregation" only milestone 4's: the stone figures' grinding and their take, the flare's strike and its burn; "manual"
only the diver's manual's: a leaf turning, the boards opening and closing).
Outputs: Assets/Audio/Sfx/<SfxId>_NN.wav (one-shots, file prefix = SfxId enum name) and Assets/Audio/Loops/*.wav.
"""
import os
import wave

import numpy as np

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SFX = os.path.join(ROOT, "Assets", "Audio", "Sfx")
LOOPS = os.path.join(ROOT, "Assets", "Audio", "Loops")
CC0 = os.path.join(ROOT, "Art", "AudioSource", "cc0", "kenney_impact")
rng = np.random.default_rng(1234)
_recorded = {}


def rec(group, k, pitch=1.0, gain=1.0):
    """A recorded CC0 hit (group, take 0-4), pitched by resampling (0.8 = lower and longer, i.e. heavier)."""
    name = f"{group}_{k % 5:03d}"
    if name not in _recorded:
        with wave.open(os.path.join(CC0, name + ".wav"), "rb") as w:
            raw = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float64) / 32767.0
        _recorded[name] = raw
    x = _recorded[name]
    if pitch != 1.0:
        x = np.interp(np.arange(0, len(x) - 1, pitch), np.arange(len(x)), x)
    return x * gain


# ----------------------------------------------------------------------------------------------------------------------
# primitives
# ----------------------------------------------------------------------------------------------------------------------

def t_axis(seconds):
    return np.arange(int(seconds * SR)) / SR


def noise(seconds):
    return rng.standard_normal(int(seconds * SR))


def env_exp(seconds, decay, attack=0.002):
    t = t_axis(seconds)
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    return a * np.exp(-t / decay)


def env_ad(seconds, attack, release_start, release):
    t = t_axis(seconds)
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    r = np.clip(1 - (t - release_start) / max(release, 1e-4), 0, 1)
    return a * np.where(t < release_start, 1.0, r)


def sine(freq, seconds, phase=0.0):
    t = t_axis(seconds)
    if np.ndim(freq) == 0:
        return np.sin(2 * np.pi * freq * t + phase)
    return np.sin(2 * np.pi * np.cumsum(freq) / SR + phase)


def glide(f0, f1, seconds, curve=1.0):
    t = t_axis(seconds) / seconds
    return f0 + (f1 - f0) * t ** curve


def spectral(x, response):
    """Zero-phase filter in the frequency domain; response(freqs) -> gain."""
    n = len(x)
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(n, 1 / SR)
    return np.fft.irfft(spec * response(f), n)


def bandpass(x, center, width_oct=1.0):
    def r(f):
        lf = np.log2(np.maximum(f, 1.0) / center)
        return np.exp(-0.5 * (lf / (width_oct * 0.5)) ** 2)
    return spectral(x, r)


def lowpass(x, cutoff, order=2):
    return spectral(x, lambda f: 1.0 / (1.0 + (f / cutoff) ** (2 * order)) ** 0.5)


def highpass(x, cutoff, order=2):
    return spectral(x, lambda f: 1.0 / (1.0 + (cutoff / np.maximum(f, 1e-3)) ** (2 * order)) ** 0.5)


def resonator(x, freqs, decays, gains=None):
    """Excite a bank of decaying sinusoids (modal synthesis) with x via convolution."""
    seconds = max(decays) * 5
    t = t_axis(seconds)
    ir = np.zeros_like(t)
    gains = gains or [1.0] * len(freqs)
    for f, d, g in zip(freqs, decays, gains):
        ir += g * np.sin(2 * np.pi * f * t) * np.exp(-t / d)
    return convolve(x, ir)


def convolve(x, ir):
    n = len(x) + len(ir) - 1
    size = 1 << int(np.ceil(np.log2(n)))
    y = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)[:n]
    return y


def reverb(x, seconds=1.6, damp=4000.0, wet=0.35, predelay=0.012):
    t = t_axis(seconds)
    ir = rng.standard_normal(len(t)) * np.exp(-t / (seconds / 6.9))
    ir = lowpass(ir, damp, 1)
    ir[: int(predelay * SR)] = 0
    ir /= np.sqrt(np.sum(ir ** 2)) + 1e-9
    wet_sig = convolve(x, ir)
    dry = np.pad(x, (0, len(wet_sig) - len(x)))
    return dry * (1 - wet) + wet_sig * wet * 3.0


def pad_to(x, seconds):
    n = int(seconds * SR)
    return np.pad(x, (0, max(0, n - len(x))))[:n] if len(x) < n else x


def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[: len(p)] += p
    return out


def at(x, delay):
    return np.pad(x, (int(delay * SR), 0))


def normalize(x, peak=0.89):
    m = np.max(np.abs(x)) + 1e-9
    return x / m * peak


def fade_out(x, seconds=0.02):
    n = min(len(x), int(seconds * SR))
    x = x.copy()
    x[-n:] *= np.linspace(1, 0, n)
    return x


def trim(x, threshold=1e-3):
    idx = np.where(np.abs(x) > threshold * np.max(np.abs(x)))[0]
    return x[: idx[-1] + 1] if len(idx) else x


CAPS = {"HullImpactHeavy": 7.0, "HullImpactLight": 3.5, "ClampsRelease": 6.0, "ClampsEngage": 5.0, "DoorSlideOpen": 3.0,
        "DoorSlideClose": 3.0, "HatchOpen": 4.0, "HatchClose": 4.0, "UpgradeInstall": 3.0, "LandHeavy": 1.8}
DEFAULT_CAP = 9.0


def write(path, x, peak=0.89, cap=DEFAULT_CAP):
    x = trim(normalize(x, peak), 3e-3)
    n = int(cap * SR)
    if len(x) > n:
        x = x[:n].copy()
        f = int(min(0.6, cap * 0.3) * SR)
        x[-f:] *= np.linspace(1, 0, f) ** 2
    x = fade_out(x)
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())


def sfx(name, variants, maker, peak=0.89):
    for i in range(variants):
        write(os.path.join(SFX, f"{name}_{i:02d}.wav"), maker(i), peak, CAPS.get(name, DEFAULT_CAP))


def jitter(base, spread):
    return base * (1 + rng.uniform(-spread, spread))


# ----------------------------------------------------------------------------------------------------------------------
# building blocks for the setting: riveted iron, brass, water, pressure
# ----------------------------------------------------------------------------------------------------------------------

def metal_hit(size=1.0, brightness=1.0, decay=0.25):
    """Struck iron plate: noise exciter into inharmonic modes. size scales pitch down, brightness the exciter."""
    exc = noise(0.02) * env_exp(0.02, 0.004 * size)
    exc = lowpass(exc, 6000 * brightness)
    base = jitter(420 / size, 0.08)
    ratios = [1.0, 1.59, 2.14, 2.65, 3.6, 4.2, 5.4]
    freqs = [base * r for r in ratios]
    decays = [decay * size / (1 + 0.35 * k) for k in range(len(ratios))]
    gains = [1.0, 0.7, 0.55, 0.4, 0.3, 0.2, 0.12]
    return resonator(exc, freqs, decays, gains)


def thump(freq=70, seconds=0.25, decay=0.07):
    return sine(glide(freq * 1.6, freq, seconds, 0.3), seconds) * env_exp(seconds, decay)


def creak(seconds=1.6, pitch=1.0, rough=1.0):
    """Stick-slip friction: an irregular impulse train through hull resonances, rate wandering."""
    n = int(seconds * SR)
    x = np.zeros(n)
    tpos = 0.0
    rate0 = jitter(38 * pitch, 0.2)
    while tpos < seconds:
        prog = tpos / seconds
        rate = rate0 * (0.6 + 0.8 * np.sin(np.pi * prog) + 0.25 * np.sin(17 * prog)) * (1 + rng.uniform(-0.25, 0.25) * rough)
        i = int(tpos * SR)
        if i < n:
            x[i] += rng.uniform(0.5, 1.0) * np.sin(np.pi * prog) ** 0.5
        tpos += 1.0 / max(rate, 4)
    body = resonator(x, [jitter(220 * pitch, 0.1), jitter(570 * pitch, 0.1), jitter(1130 * pitch, 0.1), 2150 * pitch],
                     [0.06, 0.04, 0.03, 0.02], [1.0, 0.8, 0.5, 0.3])
    return body


def bubbles(seconds=0.8, count=12, fmin=300, fmax=1300):
    out = np.zeros(int(seconds * SR) + SR)
    for _ in range(count):
        d = rng.uniform(0.012, 0.05)
        f0 = rng.uniform(fmin, fmax)
        b = sine(glide(f0, f0 * rng.uniform(1.3, 1.9), d, 0.6), d) * env_exp(d, d * 0.4, 0.001)
        start = int(rng.uniform(0, seconds) * SR)
        out[start: start + len(b)] += b * rng.uniform(0.3, 1.0)
    return out


def hiss(seconds, center=3500, width=2.0, attack=0.05, release=0.3):
    return bandpass(noise(seconds), center, width) * env_ad(seconds, attack, seconds - release, release)


def underwater(x, cutoff=900):
    return lowpass(x, cutoff, 2)


# ----------------------------------------------------------------------------------------------------------------------
# one-shots
# ----------------------------------------------------------------------------------------------------------------------

def make_all():
    # Diver: weighted boots on tread plate / grating
    # Lead boots: a recorded heel strike pitched down (heavier) over the synthesized plate ring.
    sfx("FootstepMetal", 6, lambda i: reverb(mix(thump(jitter(85, 0.1), 0.2, 0.05) * 0.55,
                                                  metal_hit(jitter(2.2, 0.15), 0.7, 0.05) * 0.3,
                                                  bandpass(noise(0.06), 2500, 1.5) * env_exp(0.06, 0.012) * 0.2,
                                                  lowpass(rec("footstep_concrete", i, 0.78, 0.9), 5000),
                                                  rec("impactMetal_light", i + 2, 0.72, 0.16)), 0.9, 3500, 0.18))
    sfx("FootstepGrate", 6, lambda i: reverb(mix(thump(jitter(95, 0.1), 0.18, 0.04) * 0.45,
                                                  metal_hit(jitter(1.4, 0.15), 1.2, 0.07) * 0.3,
                                                  at(metal_hit(jitter(1.2, 0.15), 1.3, 0.05) * 0.15, jitter(0.016, 0.3)),
                                                  lowpass(rec("footstep_concrete", i + 1, 0.82, 0.7), 5500),
                                                  rec("impactPlate_light", i, 0.85, 0.45)), 1.0, 4500, 0.2))
    sfx("LandHeavy", 3, lambda i: reverb(mix(thump(60, 0.5, 0.12), metal_hit(2.6, 0.7, 0.18) * 0.4,
                                              lowpass(noise(0.2), 1200) * env_exp(0.2, 0.04) * 0.3,
                                              rec("impactMetal_heavy", i, 0.8, 0.55), rec("footstep_concrete", i + 3, 0.7, 0.8)), 1.4, 3000, 0.25))
    sfx("Jump", 3, lambda i: mix(lowpass(noise(0.25), 1800) * env_ad(0.25, 0.05, 0.12, 0.13) * 0.6, thump(110, 0.15, 0.04) * 0.4))
    sfx("Splash", 3, lambda i: mix(spectral(noise(1.2), lambda f: np.exp(-f / 2500.0) * (f > 80)) * env_exp(1.2, 0.25, 0.01),
                                   bubbles(1.0, 30, 250, 1100) * 0.5, thump(55, 0.4, 0.1) * 0.5))
    sfx("SwimStroke", 4, lambda i: mix(underwater(noise(0.7), 700) * env_ad(0.7, 0.2, 0.35, 0.35), bubbles(0.5, 4) * 0.15))
    sfx("SeatCreak", 3, lambda i: reverb(creak(jitter(0.6, 0.2), 1.6, 0.6), 0.8, 3000, 0.15))
    sfx("PickUp", 4, lambda i: mix(metal_hit(jitter(0.55, 0.2), 1.3, 0.12) * 0.45,
                                   bandpass(noise(0.25), 3000, 2.0) * env_ad(0.25, 0.02, 0.08, 0.17) * 0.2,
                                   rec("impactGeneric_light", i, 0.9, 0.7)))
    sfx("Drop", 3, lambda i: reverb(mix(metal_hit(jitter(0.8, 0.2), 1.0, 0.2) * 0.7, at(metal_hit(jitter(0.75, 0.2), 0.9, 0.12) * 0.3, 0.09),
                                        thump(140, 0.15, 0.03) * 0.4, rec("impactMetal_medium", i, 0.9, 0.8),
                                        at(rec("impactMetal_light", i + 1, 1.0, 0.35), 0.09)), 1.2, 3500, 0.25))

    # UI: brass instrument-panel clicks and chimes
    sfx("UiHover", 2, lambda i: sine(jitter(2400, 0.03), 0.03) * env_exp(0.03, 0.006) * 0.4)
    sfx("UiClick", 3, lambda i: mix(sine(1500, 0.05) * env_exp(0.05, 0.01), sine(3100, 0.04) * env_exp(0.04, 0.006) * 0.5,
                                    bandpass(noise(0.02), 4000, 1) * env_exp(0.02, 0.003) * 0.5))
    sfx("UiBack", 2, lambda i: sine(glide(1400, 800, 0.08), 0.08) * env_exp(0.08, 0.025))
    sfx("UiOpen", 1, lambda i: mix(lowpass(noise(0.25), 3000) * env_ad(0.25, 0.15, 0.17, 0.08) * 0.3,
                                   at(sine(1800, 0.06) * env_exp(0.06, 0.015), 0.16)))
    sfx("UiClose", 1, lambda i: mix(sine(1200, 0.06) * env_exp(0.06, 0.015), at(lowpass(noise(0.2), 2000) * env_exp(0.2, 0.05) * 0.25, 0.03)))
    chime = lambda f: sum(sine(f * r, 1.2) * env_exp(1.2, 0.5 / (1 + k)) * g for k, (r, g) in enumerate([(1, 1), (2.76, 0.5), (5.4, 0.25), (8.9, 0.12)]))
    sfx("UiBuy", 2, lambda i: reverb(mix(chime(880) * 0.5, at(chime(1320) * 0.5, 0.09), coins(0.5) * 0.4), 1.0, 5000, 0.2))
    sfx("UiSell", 2, lambda i: reverb(mix(register(), at(coins(0.8) * 0.6, 0.1)), 1.0, 5000, 0.2))
    sfx("UiDeny", 2, lambda i: lowpass(np.sign(sine(115, 0.22)) * env_ad(0.22, 0.005, 0.15, 0.07), 1800) * 0.7, 0.45)

    # Station services
    sfx("FuelPump", 1, lambda i: mix(motor(1.6, 48, 0.4), at(bubbles(1.2, 40, 150, 600) * 0.5, 0.3),
                                     at(metal_hit(1.6, 0.8, 0.2) * 0.4, 1.45)))
    sfx("Register", 1, lambda i: register())
    sfx("Repair", 1, lambda i: reverb(mix(*[at(metal_hit(jitter(0.9, 0.1), 1.4, 0.18), 0.12 + k * 0.28) for k in range(4)],
                                          at(hiss(0.9, 5000, 1.5, 0.02, 0.4) * 0.4, 1.2)), 1.5, 4000, 0.3))
    sfx("UpgradeInstall", 1, lambda i: reverb(mix(*[at(click_hard() * 0.5, k * 0.07) for k in range(8)],
                                                  at(metal_hit(1.9, 0.8, 0.3), 0.75), at(thump(70, 0.4, 0.1), 0.75)), 1.5, 3500, 0.3))

    # Submarine mechanisms
    sfx("LeverClunk", 3, lambda i: reverb(mix(thump(jitter(90, 0.1), 0.3, 0.06), metal_hit(jitter(1.3, 0.1), 0.8, 0.12) * 0.5,
                                              at(click_hard() * 0.4, 0.035), rec("impactMetal_medium", i + 2, 0.75, 0.6)), 0.9, 3000, 0.22))
    sfx("SwitchClick", 3, lambda i: mix(click_hard(), at(click_hard() * 0.4, jitter(0.03, 0.2))))
    sfx("DoorSlideOpen", 2, lambda i: door_slide(1.2, True))
    sfx("DoorSlideClose", 2, lambda i: door_slide(1.1, False))
    sfx("HatchOpen", 2, lambda i: reverb(mix(wheel_squeal(0.9), at(hiss(0.8, 2500, 2.5, 0.01, 0.5) * 0.6, 0.85),
                                             at(metal_hit(2.4, 0.7, 0.35) * 0.7, 0.95), at(thump(55, 0.5, 0.12), 0.95),
                                             at(rec("impactMetal_heavy", i, 0.62, 0.7), 0.95)), 1.6, 3000, 0.3))
    sfx("HatchClose", 2, lambda i: reverb(mix(metal_hit(2.6, 0.7, 0.4) * 0.7, thump(50, 0.6, 0.14), at(wheel_squeal(0.6) * 0.7, 0.35),
                                              at(click_hard() * 0.6, 1.0), rec("impactMetal_heavy", i + 2, 0.58, 0.8)), 1.6, 3000, 0.3))
    sfx("ClampsRelease", 1, lambda i: reverb(mix(hiss(1.6, 1800, 2.5, 0.02, 0.9) * 0.6, at(metal_hit(4.5, 0.5, 0.8) * 0.7, 0.25),
                                                 at(thump(38, 1.2, 0.35), 0.25), at(creak(1.5, 0.6, 0.6) * 0.4, 0.6),
                                                 at(rec("impactMetal_heavy", 1, 0.5, 0.8), 0.25)), 2.4, 2000, 0.4))
    sfx("ClampsEngage", 1, lambda i: reverb(mix(metal_hit(4.0, 0.5, 0.7) * 0.7, thump(42, 1.0, 0.3), at(hiss(0.8, 1800, 2.0, 0.05, 0.5) * 0.4, 0.3),
                                                rec("impactMetal_heavy", 3, 0.5, 0.85)), 2.2, 2000, 0.4))
    # Hull knocks are heard from inside: the recorded plate hit lowpassed through the hull, under the synthesized boom.
    sfx("HullImpactLight", 4, lambda i: reverb(mix(metal_hit(jitter(3.0, 0.15), 0.5, 0.35) * 0.8, thump(jitter(60, 0.1), 0.5, 0.1),
                                                   lowpass(rec("impactPlate_heavy", i, 0.55, 0.8), 2500)), 1.8, 2200, 0.35))
    sfx("HullImpactHeavy", 3, lambda i: reverb(mix(metal_hit(jitter(5.0, 0.1), 0.4, 1.0) * 0.8, thump(34, 1.6, 0.4) * 1.2,
                                                   at(creak(2.0, 0.45, 1.0) * 0.6, 0.4), lowpass(noise(0.4), 600) * env_exp(0.4, 0.1),
                                                   lowpass(rec("impactMetal_heavy", i + 1, 0.42, 1.0), 1800)), 3.0, 1600, 0.45))
    sfx("MetalCreak", 6, lambda i: reverb(creak(jitter(1.8, 0.3), jitter(0.8, 0.25), 1.0), 2.0, 2500, 0.35), 0.8)
    sfx("MetalGroan", 4, lambda i: reverb(groan(jitter(3.2, 0.2)), 2.8, 1500, 0.45), 0.85)
    sfx("SonarPing", 2, lambda i: reverb(sine(glide(1480, 1440, 1.6), 1.6) * env_exp(1.6, 0.35, 0.003)
                                         + sine(2960, 1.6) * env_exp(1.6, 0.12, 0.003) * 0.15, 3.2, 3000, 0.45))
    sfx("Bubbles", 3, lambda i: bubbles(1.2, 26))
    sfx("Alarm", 1, lambda i: lowpass(np.concatenate([np.sign(sine(f, 0.45)) * env_ad(0.45, 0.01, 0.4, 0.05) for f in (620, 470, 620, 470)]), 2500) * 0.6, 0.5)
    sfx("Drip", 5, lambda i: reverb(drip(), 1.4, 4000, 0.4), 0.7)
    sfx("EngineStart", 1, lambda i: motor(2.4, 38, 1.0, rising=True))
    sfx("EngineStop", 1, lambda i: motor(2.6, 38, 1.0, rising=False))
    sfx("Spark", 3, lambda i: highpass(np.where(rng.random(int(0.35 * SR)) > 0.985, rng.standard_normal(int(0.35 * SR)), 0.0), 2500) * env_ad(0.35, 0.002, 0.15, 0.2))

    # Ambience one-shots (things out there)
    sfx("DistantMoan", 4, lambda i: underwater(reverb(moan(jitter(5.0, 0.2), jitter(70, 0.25)), 5.0, 900, 0.6), 600), 0.8)
    sfx("DistantKnock", 3, lambda i: underwater(reverb(mix(*[at(metal_hit(4.0, 0.4, 0.4) * rng.uniform(0.5, 1), k * jitter(0.7, 0.2)) for k in range(3)]), 4.0, 900, 0.65), 700), 0.7)
    sfx("WhaleCall", 3, lambda i: underwater(reverb(moan(jitter(5.5, 0.15), jitter(210, 0.25), wide=True), 5.5, 1500, 0.6), 1400), 0.75)


def coins(seconds):
    out = np.zeros(int(seconds * SR) + SR)
    for _ in range(9):
        f = rng.uniform(2800, 5200)
        c = sum(sine(f * r, 0.3) * env_exp(0.3, 0.06 / (1 + k)) for k, r in enumerate((1, 1.48, 2.3)))
        s = int(rng.uniform(0, seconds) * SR)
        out[s: s + len(c)] += c * rng.uniform(0.2, 0.6)
    return out


def register():
    bell = sum(sine(2100 * r, 1.0) * env_exp(1.0, 0.35 / (1 + k)) * g for k, (r, g) in enumerate([(1, 1), (2.4, 0.4), (3.9, 0.2)]))
    return mix(click_hard(), at(click_hard() * 0.7, 0.06), at(thump(160, 0.2, 0.04) * 0.6, 0.08), at(bell * 0.7, 0.12))


def click_hard():
    return mix(bandpass(noise(0.015), 3500, 1.2) * env_exp(0.015, 0.002), metal_hit(0.35, 1.5, 0.02) * 0.3)


def motor(seconds, fundamental, level, rising=None):
    t = t_axis(seconds)
    if rising is None:
        f = np.full_like(t, fundamental)
        amp = env_ad(seconds, 0.15, seconds - 0.3, 0.3)
    elif rising:
        f = fundamental * (0.25 + 0.75 * (1 - np.exp(-t * 2.0)))
        amp = np.clip(t / 0.4, 0, 1)
    else:
        f = fundamental * (0.2 + 0.8 * np.exp(-t * 1.4))
        amp = np.exp(-t * 0.9)
    phase = 2 * np.pi * np.cumsum(f) / SR
    sig = sum(np.sin(phase * h) / h ** 0.7 for h in range(1, 9))
    sig += lowpass(noise(seconds), 400) * 0.3
    return lowpass(sig * amp, 1800) * level


def door_slide(seconds, opening):
    t = t_axis(seconds)
    roll = lowpass(noise(seconds), 500) * env_ad(seconds, 0.1, seconds - 0.25, 0.2)
    ticks = np.zeros_like(t)
    for k in range(int(seconds * 18)):
        i = int((k / 18 + rng.uniform(0, 0.02)) * SR)
        if i < len(ticks):
            ticks[i] = rng.uniform(0.3, 1.0)
    ticks = resonator(ticks, [900, 1700], [0.01, 0.006]) * 0.15
    end = at(metal_hit(2.0 if opening else 2.4, 0.7, 0.3) * 0.8, seconds - 0.12)
    return reverb(mix(roll, ticks, end, at(thump(70, 0.3, 0.07), seconds - 0.12)), 1.2, 3000, 0.25)


def wheel_squeal(seconds):
    f = glide(jitter(900, 0.1), jitter(700, 0.1), seconds) * (1 + 0.02 * sine(9, seconds))
    return mix(creak(seconds, 2.2, 0.4) * 0.6, sine(f, seconds) * env_ad(seconds, 0.05, seconds - 0.2, 0.2) * 0.15)


def drip():
    d = 0.06
    plink = sine(glide(jitter(1400, 0.2), jitter(2800, 0.2), d, 0.5), d) * env_exp(d, 0.012, 0.0005)
    return mix(plink, bandpass(noise(0.02), 5000, 1.5) * env_exp(0.02, 0.003) * 0.2)


def groan(seconds):
    t = t_axis(seconds)
    f = jitter(46, 0.2) * (1 + 0.18 * np.sin(2 * np.pi * 0.31 * t) + 0.06 * np.sin(2 * np.pi * 2.3 * t))
    phase = 2 * np.pi * np.cumsum(f) / SR
    saw = sum(np.sin(phase * h) / h for h in range(1, 14))
    body = resonator(saw * env_ad(seconds, 0.6, seconds - 1.2, 1.2) * 0.02, [180, 410, 760], [0.15, 0.1, 0.06])
    return mix(body, creak(seconds, 0.35, 1.2) * 0.35)


def moan(seconds, base, wide=False):
    t = t_axis(seconds)
    shape = np.sin(np.pi * np.clip(t / seconds, 0, 1)) ** 1.5
    f = base * (1 + (0.6 if wide else 0.25) * np.sin(np.pi * t / seconds * (1.5 if wide else 1.0)) + 0.015 * np.sin(2 * np.pi * 5.2 * t))
    phase = 2 * np.pi * np.cumsum(f) / SR
    tone = sum(np.sin(phase * h) * (0.6 ** h) for h in range(1, 7))
    formant = bandpass(tone, base * 3.2, 1.6) + bandpass(tone, base * 6.5, 1.2) * 0.4
    return formant * shape


# ----------------------------------------------------------------------------------------------------------------------
# loops (seamless: render long, crossfade tail into head)
# ----------------------------------------------------------------------------------------------------------------------

def make_loop(name, seconds, maker, xfade=1.0, peak=0.8):
    total = maker(seconds + xfade)
    n, x = int(seconds * SR), int(xfade * SR)
    loop = total[:n].copy()
    ramp = np.linspace(0, 1, x)
    loop[:x] = loop[:x] * ramp + total[n: n + x] * (1 - ramp)
    loop = loop / (np.max(np.abs(loop)) + 1e-9) * peak
    data = (np.clip(loop, -1, 1) * 32767).astype(np.int16)
    os.makedirs(LOOPS, exist_ok=True)
    with wave.open(os.path.join(LOOPS, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())


def engine_loop(seconds):
    t = t_axis(seconds)
    f = 38 * (1 + 0.004 * np.sin(2 * np.pi * 0.21 * t))
    phase = 2 * np.pi * np.cumsum(f) / SR
    sig = sum(np.sin(phase * h + h) / h ** 0.6 for h in range(1, 12))
    knock = (np.sin(phase * 0.5) > 0.96).astype(float)
    knock = resonator(knock, [140, 330], [0.02, 0.012]) * 0.08
    return lowpass(sig + knock[: len(sig)] + lowpass(noise(seconds), 300) * 0.4, 1400)


def hum_loop(seconds):
    t = t_axis(seconds)
    sig = sine(50, seconds) * 0.6 + sine(100, seconds) * 0.4 + sine(150, seconds) * 0.25 + sine(250, seconds) * 0.08
    buzz = bandpass(noise(seconds), 3800, 1.0) * 0.04 * (1 + 0.3 * np.sin(2 * np.pi * 0.13 * t))
    return sig + buzz


def prop_loop(seconds):
    t = t_axis(seconds)
    wash = lowpass(noise(seconds), 650) * (0.75 + 0.25 * np.sin(2 * np.pi * 7.6 * t) ** 2)
    return (wash + lowpass(bubbles(seconds, int(seconds * 25), 120, 500), 900)[: len(wash)] * 0.25)


def flow_loop(seconds):
    t = t_axis(seconds)
    return bandpass(noise(seconds), 900, 2.5) * (0.8 + 0.2 * np.sin(2 * np.pi * 0.17 * t))


def station_ambience(seconds):
    t = t_axis(seconds)
    room = lowpass(noise(seconds), 140) * 1.2 + sine(60, seconds) * 0.08
    machinery = lowpass(sum(np.sin(2 * np.pi * f * t) for f in (31, 47, 93)) * 0.1, 400)
    events = np.zeros_like(t)
    for _ in range(int(seconds / 3)):
        e = reverb(drip(), 1.4, 4000, 0.5) * 0.15 if rng.random() < 0.6 else reverb(creak(1.2, 0.7), 2.0, 2000, 0.5) * 0.12
        s = int(rng.uniform(0, seconds - 3) * SR)
        events[s: s + len(e)] += e[: len(events) - s]
    return reverb(room + machinery, 2.5, 1200, 0.3)[: len(t)] + events


def breathing(seconds, per_minute, depth=1.0, fear=0.0, seed=0):
    """Breathing inside a copper free-flow helmet: inhale through the air supply (bright hiss), exhale lower and softer
    with a little voice in it, the exhaust valve burbling bubbles outside, all through the helmet's small cavity (a short
    comb). fear makes the rhythm uneven, adds tremor and the odd catch. Cycle length = 60 / per_minute."""
    local = np.random.default_rng(seed)
    n = int(seconds * SR)
    cycle = 60.0 / per_minute
    out = np.zeros(n + int(2 * cycle * SR))

    def add(start, x):
        end = min(len(out), start + len(x))
        if end > start:
            out[start:end] += x[: end - start]

    tpos = 0.0
    k = 0
    while tpos < seconds:
        c = cycle * (1 + fear * local.uniform(-0.12, 0.12))       # calm and exertion keep exact cycles (animation sync)
        tin, tout = c * 0.38, c * 0.48
        amp = depth * (1 + local.uniform(-0.08, 0.08))
        inh = bandpass(local.standard_normal(int(tin * SR)), 1900, 2.2) * np.sin(np.pi * np.linspace(0, 1, int(tin * SR))) ** 1.5
        if fear > 0:
            inh *= 1 + 0.35 * fear * np.sin(2 * np.pi * 7.0 * np.arange(len(inh)) / SR)
        exh_n = int(tout * SR)
        env = np.sin(np.pi * np.linspace(0, 1, exh_n) ** 0.7) ** 1.2
        voice = sine(glide(118, 96, tout), tout)[:exh_n] * 0.05
        exh = (bandpass(local.standard_normal(exh_n), 850, 2.6) * 0.75 + lowpass(voice, 600)) * env
        s0 = int(tpos * SR)
        add(s0, inh * 0.55 * amp)
        s1 = s0 + len(inh) + int(0.04 * c * SR)
        add(s1, exh * 0.45 * amp)
        add(s1 + int(exh_n * 0.55), lowpass(bubbles(0.45, 9, 180, 650), 1200) * 0.18 * amp)
        if fear > 0.5 and k % 3 == 2:
            add(s0 + int(0.6 * len(inh)), bandpass(local.standard_normal(int(0.12 * SR)), 2600, 1.5) * env_exp(0.12, 0.03) * 0.35 * fear)
        tpos += c
        k += 1
    x = out[:n]
    flow = bandpass(noise(seconds), 3200, 2.0)[:n] * 0.035      # the free-flow supply never stops
    x = x + flow
    d = int(0.0023 * SR)                                          # helmet cavity: a 2.3 ms comb
    y = x.copy()
    y[d:] += 0.35 * x[:-d]
    return lowpass(y, 6500)


def deep_ambience(seconds):
    t = t_axis(seconds)
    rumble = lowpass(noise(seconds), 90) * 1.5
    swell = 0.7 + 0.3 * np.sin(2 * np.pi * t / seconds * 2)
    tones = sum(sine(f, seconds) * 0.03 for f in (41, 61.5))
    return (rumble + tones) * swell


# ----------------------------------------------------------------------------------------------------------------------
# navigation (2026-10 playtest feedback: the open water was too hard to find a way through)
# ----------------------------------------------------------------------------------------------------------------------

def transponder(i):
    """The ruin's old pinger through the hydrophone: two thin pips a sixth of a second apart, wavering a little like
    an ageing crystal, down a long dark tail. Higher, thinner and drier than the boat's own 1.48 kHz sonar ping."""
    f = 2620.0 * (1.0 + 0.006 * i)

    def pip(seconds, level):
        t = t_axis(seconds)
        return sine(f * (1.0 + 0.003 * np.sin(2 * np.pi * 7.0 * t)), seconds) * env_ad(seconds, 0.003, seconds * 0.55, seconds * 0.45) * level

    x = mix(pip(0.11, 1.0), at(pip(0.11, 0.8), 0.17), sine(f / 2.0, 0.3) * env_exp(0.3, 0.08, 0.004) * 0.12)
    return lowpass(reverb(x, 3.8, 2200, 0.5, 0.03), 4200)


def homing_bell(i):
    """Hadal Rest's homing bell, heard on the way back: a struck bronze bell under water (inharmonic partials over a
    523 Hz strike tone), warm and slow to die. The one sound out there that means home."""
    f = 523.0 * (1.0 - 0.01 * i)
    partials = [(0.5, 0.6, 1.4), (1.0, 1.0, 1.0), (1.19, 0.5, 0.7), (1.5, 0.35, 0.5), (2.0, 0.3, 0.45), (2.51, 0.15, 0.3)]
    x = sum(sine(f * r, 2.8) * env_exp(2.8, d, 0.004) * g for r, g, d in partials)
    x = mix(x, bandpass(noise(0.03), 2500, 1.5) * env_exp(0.03, 0.006) * 0.3)
    return underwater(reverb(x, 3.0, 2000, 0.4), 2200)


def echo_tick(i):
    """The proximity sounder on the dash: a dry tick with a tiny 3 kHz pip, repeated faster as something closes in."""
    x = sine(3150.0 * (1.0 + 0.02 * (i - 1)), 0.03) * env_exp(0.03, 0.006, 0.0008)
    x = mix(x, highpass(noise(0.008), 2500) * env_exp(0.008, 0.0015) * 0.5)
    return reverb(x, 0.25, 6000, 0.12)


def make_nav():
    """Run last, on its own seed, so adding these left every earlier clip byte-identical (and "nav" alone matches)."""
    global rng
    rng = np.random.default_rng(2610)
    sfx("TransponderPing", 2, transponder, 0.8)
    sfx("HomingBell", 2, homing_bell, 0.8)
    sfx("EchoTick", 3, echo_tick, 0.7)


# ----------------------------------------------------------------------------------------------------------------------
# milestone 2: the dive (the anchor, the collar, the airlock, boots on the bottom)
# ----------------------------------------------------------------------------------------------------------------------

def anchor_chain(i):
    """Chain running through the hawse pipe, heard through the hull: a quick train of struck links over a rattle and the
    windlass motor, ending on the anchor's thump."""
    s = 2.6
    ticks = np.zeros(int(s * SR))
    tpos, rate = 0.05, jitter(13, 0.1)
    while tpos < s - 0.45:
        ticks[int(tpos * SR)] += rng.uniform(0.4, 1.0)
        tpos += 1.0 / (rate * rng.uniform(0.8, 1.2))
    links = resonator(ticks, [jitter(760, 0.1), 1430, 2280, 3150], [0.03, 0.02, 0.012, 0.008], [1.0, 0.6, 0.35, 0.2])
    rattle = bandpass(noise(s), 1800, 2.0) * env_ad(s, 0.05, s - 0.5, 0.4) * 0.15
    end = at(mix(metal_hit(3.2, 0.5, 0.5) * 0.7, thump(46, 0.6, 0.15), rec("impactMetal_heavy", i, 0.5, 0.5)), s - 0.35)
    return reverb(lowpass(mix(links * 0.6, rattle, motor(s, 31, 0.45), end), 2600), 1.8, 2200, 0.35)


def collar_latch(i):
    """The boat drawn up against the quay and made fast: stone and steel meeting, then the collar's latch."""
    return reverb(lowpass(mix(thump(38, 1.1, 0.32), metal_hit(4.6, 0.4, 0.75) * 0.6, lowpass(noise(0.5), 500) * env_exp(0.5, 0.12) * 0.4,
                              at(mix(click_hard() * 0.5, metal_hit(1.2, 1.0, 0.12) * 0.45), 0.45),
                              rec("impactMetal_heavy", i + 3, 0.45, 0.7)), 2400), 2.6, 1800, 0.4)


def valve_turn(i):
    """The airlock's flood valve: a stiff wheel squealing round, and the gate giving."""
    return reverb(mix(wheel_squeal(jitter(0.75, 0.1)) * 0.8, at(metal_hit(1.0, 0.9, 0.12) * 0.5, 0.62),
                      at(rec("impactMetal_light", i, 0.7, 0.4), 0.62)), 0.9, 3000, 0.22)


def airlock_equalize(i):
    """The water reaches the top (or the floor): the pressure meets with a deep knock, a hiss and a last gurgle."""
    return reverb(mix(thump(52, 0.7, 0.16), metal_hit(2.8, 0.5, 0.4) * 0.5, at(hiss(1.3, 1500, 2.0, 0.02, 0.9) * 0.45, 0.05),
                      at(bubbles(0.9, 18, 180, 700) * 0.4, 0.12)), 1.6, 2400, 0.32)


def footstep_silt(i):
    """A lead boot coming down in silt: a soft, heavy thud and a puff of grit, already under water."""
    return underwater(mix(thump(jitter(68, 0.1), 0.28, 0.08) * 0.7,
                          lowpass(noise(0.3), 900) * env_ad(0.3, 0.012, 0.06, 0.22) * 0.5,
                          lowpass(rec("footstep_concrete", i, 0.68, 0.45), 1500)), 1200)


def footstep_stone(i):
    """A lead boot on flagstone: a hard heel and the grit under it."""
    return reverb(mix(thump(jitter(82, 0.1), 0.2, 0.05) * 0.6, lowpass(rec("footstep_concrete", i + 2, 0.74, 0.9), 3500),
                      bandpass(noise(0.05), 1800, 1.5) * env_exp(0.05, 0.01) * 0.15), 0.8, 3000, 0.16)


def flood_loop(seconds):
    """The sea coming into the airlock: a low rush, churning water and bubbles."""
    t = t_axis(seconds)
    rush = spectral(noise(seconds), lambda f: (f > 60) * np.exp(-f / 1800.0)) * (0.85 + 0.15 * np.sin(2 * np.pi * 0.23 * t))
    churn = bandpass(noise(seconds), 400, 1.5) * (0.6 + 0.4 * np.sin(2 * np.pi * 1.7 * t) ** 2) * 0.5
    bub = lowpass(bubbles(seconds, int(seconds * 40), 150, 700), 1500)[: len(rush)] * 0.5
    return rush + churn + bub


def pump_loop(seconds):
    """The bilge pump drawing the airlock down: a steady motor, the piston's knock and the drain gurgling."""
    t = t_axis(seconds)
    phase = 2 * np.pi * 44.0 * t
    hum = lowpass(sum(np.sin(phase * h + h) / h ** 0.8 for h in range(1, 9)), 1200) * 0.5
    knock = np.zeros_like(t)
    for k in range(int(seconds / 0.5)):
        knock[int(k * 0.5 * SR)] = 1.0
    knock = resonator(knock, [70, 160], [0.06, 0.03])[: len(t)] * 0.35
    gurgle = lowpass(bubbles(seconds, int(seconds * 22), 90, 380), 900)[: len(t)] * 0.45
    return hum + knock + gurgle


def make_chapel():
    """Run last, on its own seed, so adding these left every earlier clip byte-identical (and "chapel" alone matches)."""
    global rng
    rng = np.random.default_rng(2611)
    sfx("AnchorChain", 2, anchor_chain, 0.85)
    sfx("CollarLatch", 2, collar_latch, 0.85)
    sfx("ValveTurn", 3, valve_turn, 0.8)
    sfx("AirlockEqualize", 2, airlock_equalize, 0.85)
    sfx("FootstepSilt", 6, footstep_silt, 0.8)
    sfx("FootstepStone", 6, footstep_stone, 0.85)
    make_loop("Loop_AirlockFlood", 8.0, flood_loop, peak=0.75)
    make_loop("Loop_AirlockPump", 6.0, pump_loop, peak=0.7)


# ----------------------------------------------------------------------------------------------------------------------
# milestone 3: the air banks (the recall horn, the helmets' air running out, the bail-out bottle)
# ----------------------------------------------------------------------------------------------------------------------

def recall_horn(i):
    """The boat's recall horn: a diaphone's long low blast with the grunt at the end as the air drops, heard through the
    hull and the water around the ruin. Rich in harmonics so it carries; the sea takes the top off."""
    s = 2.4
    t = t_axis(s)
    f0 = 132.0 * (1.0 - 0.025 * i)
    grunt = np.clip((t - (s - 0.45)) / 0.45, 0, 1)
    freq = f0 * (1.0 + 0.004 * np.sin(2 * np.pi * 5.3 * t)) * (1.0 - 0.32 * grunt ** 1.6)
    phase = 2 * np.pi * np.cumsum(freq) / SR
    tone = sum(np.sin(k * phase) / k ** 0.9 for k in range(1, 18))
    env = env_ad(s, 0.18, s - 0.32, 0.32)
    breath = bandpass(noise(s), 900, 1.5) * env * 0.08           # the air rushing through the reed
    x = mix(tone * env * 0.35, breath)
    return underwater(reverb(lowpass(x, 2400), 3.2, 1600, 0.45, 0.02), 1700)


def air_cut_off(i):
    """The helmet's free-flow supply giving out: the hiss sputters twice and stops, and the non-return valve knocks shut."""
    s = 1.6
    flow = bandpass(noise(s), 3200, 2.0) * 0.5
    gate = np.ones(int(s * SR))
    for start, length in ((0.32, 0.07), (0.5, 0.11)):
        a, b = int((start + 0.03 * i) * SR), int((start + 0.03 * i + length) * SR)
        gate[a:b] *= 0.15
    gate *= np.clip(1.0 - (t_axis(s) - 0.75) / 0.25, 0, 1)
    knock = at(mix(click_hard() * 0.6, metal_hit(0.8, 0.8, 0.08) * 0.4), 1.0)
    return reverb(mix(flow * gate, knock), 0.3, 5000, 0.15)


def bottle_valve(i):
    """The bail-out bottle opened: a quarter turn of a stiff brass valve and the first sharp breath of compressed air."""
    hiss_burst = bandpass(noise(0.5), 4200, 1.6) * env_ad(0.5, 0.01, 0.12, 0.35) * 0.7
    turn = mix(click_hard() * 0.5, at(metal_hit(0.6, 1.1, 0.05) * 0.35, 0.05))
    return reverb(mix(turn, at(hiss_burst, 0.12 + 0.02 * i)), 0.25, 6000, 0.12)


def bottle_breathing(seconds, per_minute, seed):
    """Breathing from the bail-out bottle: no free flow now, so the helmet is quiet between breaths; each inhale opens the
    demand valve with a sharp hiss, each exhale burbles out of the exhaust. Faster and tighter than on the banks."""
    local = np.random.default_rng(seed)
    n = int(seconds * SR)
    cycle = 60.0 / per_minute
    out = np.zeros(n + int(2 * cycle * SR))

    def add(start, x):
        end = min(len(out), start + len(x))
        if end > start:
            out[start:end] += x[: end - start]

    tpos = 0.0
    while tpos < seconds:
        tin, tout = cycle * 0.34, cycle * 0.46
        m = int(tin * SR)
        crack = bandpass(local.standard_normal(int(0.06 * SR)), 5200, 1.2) * env_exp(0.06, 0.015, 0.001) * 0.6
        inh = bandpass(local.standard_normal(m), 2700, 1.8) * np.sin(np.pi * np.linspace(0, 1, m)) ** 1.2
        exh_n = int(tout * SR)
        env = np.sin(np.pi * np.linspace(0, 1, exh_n) ** 0.7) ** 1.2
        exh = bandpass(local.standard_normal(exh_n), 800, 2.4) * env
        s0 = int(tpos * SR)
        add(s0, crack)
        add(s0, inh * 0.5)
        s1 = s0 + m + int(0.05 * cycle * SR)
        add(s1, exh * 0.4)
        add(s1 + int(exh_n * 0.4), lowpass(bubbles(0.5, 11, 200, 700), 1300) * 0.28)
        tpos += cycle
    x = out[:n]
    d = int(0.0023 * SR)
    y = x.copy()
    y[d:] += 0.35 * x[:-d]
    return lowpass(y, 7000)


def labored_breathing(seconds, per_minute, seed):
    """Breathing in a stale cabin (CO2): deep, ragged and uneven, a catch every few breaths, no air moving in the helmet."""
    local = np.random.default_rng(seed)
    n = int(seconds * SR)
    cycle = 60.0 / per_minute
    out = np.zeros(n + int(2 * cycle * SR))

    def add(start, x):
        end = min(len(out), start + len(x))
        if end > start:
            out[start:end] += x[: end - start]

    tpos, k = 0.0, 0
    while tpos < seconds:
        c = cycle * (1 + local.uniform(-0.15, 0.15))
        tin, tout = c * 0.42, c * 0.46
        m = int(tin * SR)
        inh = bandpass(local.standard_normal(m), 1500, 2.4) * np.sin(np.pi * np.linspace(0, 1, m)) ** 0.9
        inh *= 1 + 0.25 * np.sin(2 * np.pi * 9.0 * np.arange(m) / SR)      # a rasp in the throat
        exh_n = int(tout * SR)
        env = np.sin(np.pi * np.linspace(0, 1, exh_n) ** 0.6) ** 1.1
        voice = lowpass(sine(glide(124, 92, tout), tout)[:exh_n], 520) * 0.09
        exh = (bandpass(local.standard_normal(exh_n), 700, 2.6) * 0.8 + voice) * env
        s0 = int(tpos * SR)
        add(s0, inh * 0.75)
        s1 = s0 + m + int(0.03 * c * SR)
        add(s1, exh * 0.6)
        if k % 3 == 1:
            add(s0 + int(0.5 * m), bandpass(local.standard_normal(int(0.1 * SR)), 2200, 1.4) * env_exp(0.1, 0.025) * 0.5)
        tpos += c
        k += 1
    x = out[:n]
    d = int(0.0023 * SR)
    y = x.copy()
    y[d:] += 0.35 * x[:-d]
    return lowpass(y, 5200)


def make_air():
    """Run last, on its own seed, so adding these left every earlier clip byte-identical (and "air" alone matches)."""
    global rng
    rng = np.random.default_rng(3107)
    sfx("RecallHorn", 2, recall_horn, 0.85)
    sfx("AirCutOff", 2, air_cut_off, 0.8)
    sfx("BottleValve", 2, bottle_valve, 0.8)
    # Whole cycles, as the other breathing loops (BreathingAudio reads the phase from the playing loop).
    make_loop("Loop_BreathBottle", 60.0 / 20 * 5, lambda s: bottle_breathing(s, 20, 4), xfade=0.25, peak=0.7)
    make_loop("Loop_BreathLabored", 60.0 / 30 * 8, lambda s: labored_breathing(s, 30, 5), xfade=0.2, peak=0.7)


# ----------------------------------------------------------------------------------------------------------------------
# milestone 4: the Congregation (stone that moves in the dark) and the flares that hold it
# ----------------------------------------------------------------------------------------------------------------------

def stone_grind(seconds):
    """A stone figure moving over the chapel's flags in the dark: a heavy base dragged in short shoves (stick-slip at a
    walking rhythm, never regular), the grit crunching under it, a low body resonance, all heard through the water."""
    n = int(seconds * SR)
    t = t_axis(seconds)
    # Shoves: about 1.6 a second (a walking pace for something that shouldn't walk), each a rising then stopping drag.
    shove = np.zeros(n)
    tpos = 0.0
    while tpos < seconds:
        length = rng.uniform(0.32, 0.55)
        a, b = int(tpos * SR), int(min(seconds, tpos + length) * SR)
        if b > a:
            k = np.linspace(0, 1, b - a)
            shove[a:b] = np.sin(np.pi * k ** 0.7) ** 1.5 * rng.uniform(0.7, 1.0)
        tpos += length + rng.uniform(0.08, 0.2)
    drag = bandpass(noise(seconds), 260, 1.6) * 0.8 + bandpass(noise(seconds), 900, 1.2) * 0.25
    # The grit: sparse hard ticks riding on the shoves.
    grit = np.zeros(n)
    for _ in range(int(seconds * 55)):
        i = int(rng.uniform(0, seconds) * SR)
        if i < n:
            grit[i] = rng.uniform(-1, 1)
    grit = bandpass(grit, 2400, 1.4) * 2.2
    body = resonator(shove * noise(seconds) * 0.3, [62, 118, 205], [0.12, 0.08, 0.05], [1.0, 0.6, 0.35])[:n] * 0.6
    x = (drag + grit) * shove + body
    return underwater(reverb(x, 1.8, 1400, 0.4, 0.02), 1500)


def stone_take(i):
    """Stone hands closing on a copper helmet: the figure's weight landing (a deep stone thud and a short grind), the
    helmet ringing dull under it, the breath knocked out in a burst of bubbles."""
    s = 2.2
    thud = thump(jitter(48, 0.06), 0.6, 0.18) * 0.9
    grind = bandpass(noise(0.5), 300, 1.6) * env_ad(0.5, 0.02, 0.2, 0.3) * 0.5
    helmet = metal_hit(jitter(1.25, 0.08), 0.55, 0.5) * 0.55
    burst = lowpass(bubbles(0.9, 26, 140, 700), 1600) * 0.6
    x = mix(thud, at(grind, 0.03), at(helmet, 0.05 + 0.01 * i), at(burst, 0.18))
    return pad_to(underwater(reverb(x, 2.4, 1200, 0.5, 0.02), 1700), s)


def flare_strike(i):
    """A magnesium flare struck under water: the cap's striker dragged across the composition, the catch, and the burn
    taking hold with a hiss and a gout of bubbles."""
    scratch = bandpass(noise(0.16), 3800, 1.4) * env_ad(0.16, 0.005, 0.1, 0.06) * (1 + 0.5 * np.sin(2 * np.pi * 70 * t_axis(0.16))) * 0.6
    catch = mix(click_hard() * 0.4, thump(140, 0.12, 0.03) * 0.25)
    take = bandpass(noise(1.0), 2600, 2.2) * env_ad(1.0, 0.06, 0.5, 0.5) * 0.55
    gout = lowpass(bubbles(1.0, 30, 250, 1100), 2600) * 0.5
    x = mix(scratch, at(catch, 0.15 + 0.01 * i), at(take, 0.17), at(gout, 0.2))
    return underwater(reverb(x, 0.9, 3500, 0.25, 0.01), 3200)


def flare_burn(seconds):
    """A flare burning under water: a fierce fizzing roar with a crackle in it, and a steady stream of bubbles."""
    n = int(seconds * SR)
    t = t_axis(seconds)
    roar = bandpass(noise(seconds), 1800, 2.6) * (0.85 + 0.15 * np.sin(2 * np.pi * 0.7 * t) * np.sin(2 * np.pi * 0.23 * t))
    crackle = np.zeros(n)
    for _ in range(int(seconds * 90)):
        k = int(rng.uniform(0, seconds) * SR)
        if k < n:
            crackle[k] = rng.uniform(-1, 1)
    crackle = bandpass(crackle, 3200, 1.6) * 1.6
    stream = lowpass(bubbles(seconds, int(seconds * 40), 300, 1400), 2400)[:n] * 0.5
    return underwater(mix(roar * 0.6, crackle * 0.35, stream), 3600)


def bell_toll(i):
    """The chapel's great bell, fallen into the crypt, struck once (milestone 4, pass 1: the Congregation wakes). A cracked
    bronze bell under water: a low hum and strike tone with its partials beating against each other (the crack), a slow
    decay, the strike's clank buried in it, everything muffled by the stone round it and the water."""
    s = 7.0
    f = 98.0 * (1.0 - 0.015 * i)
    partials = [(0.5, 0.9, 3.6), (1.0, 1.0, 2.6), (1.03, 0.55, 2.4), (1.19, 0.45, 1.6), (1.5, 0.3, 1.2), (2.0, 0.28, 0.9),
                (2.51, 0.14, 0.6), (2.67, 0.1, 0.5)]
    x = sum(sine(f * r, s) * env_exp(s, d, 0.006) * g for r, g, d in partials)
    clank = mix(metal_hit(2.6, 0.45, 0.35) * 0.35, thump(70, 0.4, 0.12) * 0.4)
    x = mix(x * 0.7, clank)
    return underwater(reverb(lowpass(x, 1800), 4.2, 900, 0.55, 0.03), 1100)


def make_congregation():
    """Run last, on its own seed, so adding these left every earlier clip byte-identical (and "congregation" alone matches)."""
    global rng
    rng = np.random.default_rng(4113)
    sfx("StoneTake", 2, stone_take, 0.85)
    sfx("FlareStrike", 2, flare_strike, 0.8)
    make_loop("Loop_StoneGrind", 5.0, stone_grind, xfade=0.6, peak=0.75)
    make_loop("Loop_FlareBurn", 6.0, flare_burn, xfade=0.8, peak=0.7)
    # Pass 1 (P1-1): last, so the clips above stay byte-identical.
    sfx("BellToll", 2, bell_toll, 0.85)


# ----------------------------------------------------------------------------------------------------------------------
# the diver's manual (D-157): an old book's leaves and boards
# ----------------------------------------------------------------------------------------------------------------------

def paper(seconds, center, width=1.4, grit=0.004):
    """Paper: band-limited noise with a dry crackle of sparse clicks riding on it."""
    n = int(SR * seconds)
    base = bandpass(noise(seconds), center, width)
    clicks = np.zeros(n)
    k = rng.random(n) < grit
    clicks[k] = rng.uniform(-1, 1, int(k.sum()))
    return base + bandpass(clicks, center * 1.5, 1.2) * 2.2


def page_turn(i):
    """A leaf lifted, carried over the spine and laid down: a swelling rustle, a soft rush of air and a flick as it lands."""
    d = jitter(0.5, 0.1)
    lift = paper(d, jitter(2600, 0.12)) * env_ad(d, 0.16, d * 0.5, d * 0.45) * 0.42
    rush = lowpass(noise(d), 650) * env_ad(d, 0.22, d * 0.4, d * 0.5) * 0.3
    flick = at(paper(0.1, jitter(4200, 0.1), 1.0, 0.01) * env_exp(0.1, 0.022) * 0.85, d * jitter(0.66, 0.06))
    return reverb(mix(lift, rush, flick), 0.45, 6500, 0.1)


def board_thump(weight):
    """A leather board meeting the page block: a dull knock with a breath of air pushed out."""
    return mix(thump(95 * weight, 0.2, 0.03) * 0.7, lowpass(noise(0.14), 900) * env_exp(0.14, 0.03) * 0.45,
               bandpass(noise(0.05), 1800, 1.0) * env_exp(0.05, 0.008) * 0.25)


def book_open(i):
    creak = bandpass(noise(0.32), 900, 0.5) * (0.6 + 0.4 * sine(23, 0.32)) * env_ad(0.32, 0.08, 0.2, 0.12) * 0.35
    fan = at(paper(0.42, 3000, 1.6, 0.006) * env_ad(0.42, 0.12, 0.25, 0.17) * 0.35, 0.1)
    return reverb(mix(creak, fan, at(board_thump(1.0), 0.38)), 0.5, 5000, 0.12)


def book_close(i):
    fan = paper(0.22, 2600, 1.6, 0.006) * env_ad(0.22, 0.12, 0.14, 0.08) * 0.3
    return reverb(mix(fan, at(board_thump(1.1) * 1.2, 0.16)), 0.5, 4500, 0.15)


def make_manual():
    sfx("PageTurn", 3, page_turn, 0.75)
    sfx("BookOpen", 1, book_open, 0.8)
    sfx("BookClose", 1, book_close, 0.85)


if __name__ == "__main__":
    import sys
    if "manual" in sys.argv[1:]:
        make_manual()
        print("manual sfx written")
        sys.exit(0)
    if "congregation" in sys.argv[1:]:
        make_congregation()
        print("congregation sfx written")
        sys.exit(0)
    if "air" in sys.argv[1:]:
        make_air()
        print("air sfx written")
        sys.exit(0)
    if "nav" in sys.argv[1:]:
        make_nav()
        print("nav sfx written")
        sys.exit(0)
    if "chapel" in sys.argv[1:]:
        make_chapel()
        print("chapel sfx written")
        sys.exit(0)
    make_all()
    make_loop("Loop_Engine", 8.0, engine_loop)
    make_loop("Loop_Hum", 6.0, hum_loop, peak=0.6)
    make_loop("Loop_Prop", 8.0, prop_loop)
    make_loop("Loop_Flow", 8.0, flow_loop)
    make_loop("Amb_Station", 24.0, station_ambience, xfade=2.0, peak=0.7)
    make_loop("Amb_Deep", 24.0, deep_ambience, xfade=2.0, peak=0.7)
    # Helmet breathing (AU-004): calm 14/min, exertion 26/min, fear 32/min. Whole cycles, so the loops stay in phase
    # with the BreathingAudio rhythm and the animation's breathing layer.
    make_loop("Loop_BreathCalm", 60.0 / 14 * 4, lambda s: breathing(s, 14, 0.8, 0.0, 1), xfade=0.3, peak=0.7)
    make_loop("Loop_BreathExert", 60.0 / 26 * 6, lambda s: breathing(s, 26, 1.0, 0.0, 2), xfade=0.25, peak=0.7)
    make_loop("Loop_BreathFear", 60.0 / 32 * 8, lambda s: breathing(s, 32, 0.9, 1.0, 3), xfade=0.2, peak=0.7)
    make_nav()
    make_chapel()
    make_air()
    make_congregation()
    make_manual()
    print("sfx:", len(os.listdir(SFX)), "files; loops:", sorted(os.listdir(LOOPS)))
