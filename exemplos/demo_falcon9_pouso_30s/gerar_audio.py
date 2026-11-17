"""Gera do zero em paralelo todos os ativos sonoros de `demo_falcon9_pouso_30s`:
1. 4 blocos de narração conversada PT-BR (`edge-tts` `pt-BR-AntonioNeural` via `asyncio.gather`)
2. Trilha aeroespacial/orbital estéreo de 30,0s (`bgm_orbital_30s.wav`)
3. 5 efeitos sonoros estéreo procedurais (`sfx_whoosh.wav`, `sfx_sonic_boom.wav`, `sfx_thruster_roar.wav`, `sfx_servo_lock.wav`, `sfx_radar_ping.wav`)
"""
import asyncio
import json
import os
import subprocess
import time
import numpy as np
import scipy.io.wavfile as wavfile
import edge_tts

BASE = os.path.dirname(os.path.abspath(__file__))
AUDIO_DIR = os.path.join(BASE, "assets", "audio")
VOZ_DIR = os.path.join(BASE, "assets", "voz")
os.makedirs(AUDIO_DIR, exist_ok=True)
os.makedirs(VOZ_DIR, exist_ok=True)

SR = 48000

FALAS = [
    (
        "ato01",
        0.26,
        "Imagine um prédio de quatorze andares caindo do espaço a cinco mil quilômetros por hora e guiando o próprio corpo com aletas de titânio.",
    ),
    (
        "ato02",
        8.32,
        "Como o motor é forte demais para pairar no ar, o computador espera o último segundo para frear e zerar a velocidade exatamente no chão.",
    ),
    (
        "ato03",
        16.32,
        "No meio do oceano agitado, quatro pernas de carbono se abrem em segundos e cravam o pouso no centro de um barco autônomo.",
    ),
    (
        "ato04",
        24.26,
        "Reutilizar o mesmo foguete dezenas de vezes derrubou em dez vezes o custo de ir ao espaço.",
    ),
]


async def _gerar_uma_voz(nome: str, inicio_s: float, texto: str) -> dict:
    mp3_raw = os.path.join(VOZ_DIR, f"{nome}_raw.mp3")
    wav_clean = os.path.join(VOZ_DIR, f"{nome}.wav")
    comm = edge_tts.Communicate(texto, voice="pt-BR-AntonioNeural", rate="+7%")
    await comm.save(mp3_raw)

    subprocess.run(
        [
            "ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
            "-i", mp3_raw,
            "-af", "silenceremove=start_periods=1:start_threshold=-46dB,areverse,silenceremove=start_periods=1:start_threshold=-46dB,areverse",
            "-ar", str(SR), "-ac", "2", wav_clean,
        ],
        check=True,
    )
    _, data = wavfile.read(wav_clean)
    arr = data.astype(np.float32) / 32768.0
    fade_n = min(int(0.025 * SR), len(arr) // 4)
    if fade_n > 0:
        env = np.linspace(0.0, 1.0, fade_n, dtype=np.float32)[:, None]
        arr[:fade_n] *= env
        arr[-fade_n:] *= env[::-1]
    wavfile.write(wav_clean, SR, np.clip(arr * 32767.0, -32768, 32767).astype(np.int16))
    os.remove(mp3_raw)

    dur_s = round(len(arr) / SR, 3)
    return {
        "id": nome,
        "start_s": inicio_s,
        "dur_s": dur_s,
        "end_s": round(inicio_s + dur_s, 3),
        "text": texto,
    }


async def gerar_vozes():
    resultados = await asyncio.gather(*[_gerar_uma_voz(n, s, tx) for n, s, tx in FALAS])
    for r in resultados:
        print(f"  Voz {r['id']}: {r['start_s']:.2f}s -> {r['end_s']:.2f}s (dur={r['dur_s']:.2f}s)")
    with open(os.path.join(VOZ_DIR, "vozes_meta.json"), "w", encoding="utf-8") as f:
        json.dump(resultados, f, ensure_ascii=False, indent=2)


def save_stereo(path: str, left: np.ndarray, right: np.ndarray, peak: float = 0.84):
    stereo = np.stack([left, right], axis=-1).astype(np.float32)
    mx = np.max(np.abs(stereo)) + 1e-8
    stereo = stereo / mx * peak
    wavfile.write(path, SR, np.clip(stereo * 32767.0, -32768, 32767).astype(np.int16))


def gerar_bgm_e_sfx():
    rng = np.random.default_rng(99)

    # 1. Trilha BGM Aeroespacial / Telemetria Orbital (30.0s, 128 BPM)
    dur = 30.0
    t = np.linspace(0, dur, int(SR * dur), endpoint=False)
    # Progressão Ré menor -> Si bemol -> Sol menor -> Lá7sus4
    roots = [73.42, 58.27, 49.00, 55.00, 73.42, 58.27, 65.41, 73.42]
    left = np.zeros_like(t)
    right = np.zeros_like(t)

    for idx, f0 in enumerate(roots):
        t0 = idx * 4.0
        t1 = min(dur, (idx + 1) * 4.0)
        mask = (t >= t0) & (t < t1)
        lt = t[mask] - t0
        env = np.sin(np.pi * np.clip(lt / (t1 - t0), 0, 1)) ** 0.32
        pad_l = (
            0.44 * np.sin(2 * np.pi * f0 * lt)
            + 0.25 * np.sin(2 * np.pi * (f0 * 1.498) * lt + 0.25)
            + 0.16 * np.sin(2 * np.pi * (f0 * 2.002) * lt)
        )
        pad_r = (
            0.44 * np.sin(2 * np.pi * f0 * lt)
            + 0.25 * np.sin(2 * np.pi * (f0 * 1.502) * lt - 0.25)
            + 0.16 * np.sin(2 * np.pi * (f0 * 1.998) * lt + 0.45)
        )
        left[mask] += pad_l * env * 0.44
        right[mask] += pad_r * env * 0.44

    # Pulso sintético de telemetria (semicolcheias / colcheias a 0.234375s)
    arp_notes = [293.66, 349.23, 440.00, 587.33, 440.00, 349.23, 329.63, 440.00]
    step_s = 0.234375
    for i in range(int(dur / step_s)):
        st = i * step_s
        i0 = int(st * SR)
        i1 = min(len(t), i0 + int(0.22 * SR))
        lt = np.arange(i1 - i0) / SR
        freq = arp_notes[i % len(arp_notes)]
        a_env = np.exp(-lt * 12.5) * (1.0 - np.exp(-lt * 190.0))
        sig = np.sin(2 * np.pi * freq * lt) + 0.28 * np.sin(2 * np.pi * freq * 2.0 * lt)
        pan = 0.35 + 0.30 * ((i % 2) * 2 - 1)
        left[i0:i1] += sig * a_env * 0.21 * (1.0 - pan * 0.3)
        right[i0:i1] += sig * a_env * 0.21 * (0.7 + pan * 0.3)

    # Sub-pulse rítmico a cada 0.46875s
    beat_s = 0.46875
    for i in range(int(dur / beat_s)):
        i0 = int(i * beat_s * SR)
        i1 = min(len(t), i0 + int(0.19 * SR))
        lt = np.arange(i1 - i0) / SR
        f_sweep = 46.0 + 82.0 * np.exp(-lt * 36.0)
        phase = 2 * np.pi * np.cumsum(f_sweep) / SR
        kick = np.sin(phase) * np.exp(-lt * 15.0) * 0.34
        left[i0:i1] += kick
        right[i0:i1] += kick

    fi, fo = int(0.45 * SR), int(1.35 * SR)
    left[:fi] *= np.linspace(0, 1, fi)
    right[:fi] *= np.linspace(0, 1, fi)
    left[-fo:] *= np.linspace(1, 0, fo)
    right[-fo:] *= np.linspace(1, 0, fo)
    save_stereo(os.path.join(AUDIO_DIR, "bgm_orbital_30s.wav"), left, right, peak=0.72)

    # 2. SFX Whoosh Hipersônico (0.50s)
    tw = np.linspace(0, 0.50, int(SR * 0.50), endpoint=False)
    noise = rng.standard_normal(len(tw))
    env_w = np.sin(np.pi * (tw / 0.50)) ** 1.7
    sw_l = (np.convolve(noise, np.ones(14) / 14, mode="same") * 0.68 + 0.32 * np.sin(2 * np.pi * (180 + 520 * tw) * tw)) * env_w
    save_stereo(os.path.join(AUDIO_DIR, "sfx_whoosh.wav"), sw_l, np.roll(sw_l, 190), peak=0.80)

    # 3. SFX Sonic Boom Duplo (0.95s)
    tb = np.linspace(0, 0.95, int(SR * 0.95), endpoint=False)
    fb1 = 42.0 + 130.0 * np.exp(-tb * 28.0)
    tb2 = np.clip(tb - 0.14, 0, None)
    fb2 = 38.0 + 115.0 * np.exp(-tb2 * 28.0)
    boom1 = np.sin(2 * np.pi * np.cumsum(fb1) / SR) * np.exp(-tb * 6.5)
    boom2 = (tb >= 0.14) * np.sin(2 * np.pi * np.cumsum(fb2) / SR) * np.exp(-tb2 * 6.8) * 0.82
    boom = boom1 + boom2
    save_stereo(os.path.join(AUDIO_DIR, "sfx_sonic_boom.wav"), boom, np.roll(boom, 120), peak=0.86)

    # 4. SFX Thruster Ignition Roar (1.15s)
    tr = np.linspace(0, 1.15, int(SR * 1.15), endpoint=False)
    r_noise = np.convolve(rng.standard_normal(len(tr)), np.ones(26) / 26, mode="same")
    r_sub = np.sin(2 * np.pi * (58.0 + 25.0 * np.exp(-tr * 8.0)) * tr)
    r_env = (1.0 - np.exp(-tr * 35.0)) * np.exp(-tr * 2.6)
    roar = (0.58 * r_noise + 0.42 * r_sub) * r_env
    save_stereo(os.path.join(AUDIO_DIR, "sfx_thruster_roar.wav"), roar, np.roll(roar, 160), peak=0.80)

    # 5. SFX Servo / Landing Legs Lock (0.48s)
    ts = np.linspace(0, 0.48, int(SR * 0.48), endpoint=False)
    whir = np.sin(2 * np.pi * (380 + 440 * ts) * ts) * np.exp(-ts * 5.0) * 0.45
    clunk_t = np.clip(ts - 0.24, 0, None)
    clunk = (ts >= 0.24) * np.sin(2 * np.pi * (95.0 + 210.0 * np.exp(-clunk_t * 40.0)) * clunk_t) * np.exp(-clunk_t * 18.0) * 0.85
    servo = whir + clunk
    save_stereo(os.path.join(AUDIO_DIR, "sfx_servo_lock.wav"), servo, np.roll(servo, 110), peak=0.82)

    # 6. SFX Radar Altimeter Ping (0.70s)
    tp = np.linspace(0, 0.70, int(SR * 0.70), endpoint=False)
    ping = (np.sin(2 * np.pi * 1480.0 * tp) + 0.28 * np.sin(2 * np.pi * 2960.0 * tp)) * np.exp(-tp * 6.2) * (1.0 - np.exp(-tp * 240.0))
    save_stereo(os.path.join(AUDIO_DIR, "sfx_radar_ping.wav"), ping * 0.94, np.roll(ping, 280), peak=0.78)


if __name__ == "__main__":
    t0 = time.perf_counter()
    asyncio.run(gerar_vozes())
    gerar_bgm_e_sfx()
    print(f"  [Áudio Completo Gerado do Zero em {time.perf_counter() - t0:.2f}s]")
