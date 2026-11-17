"""Gera do zero todos os ativos de áudio para `demo_boneco_mortal_15s` (15,0s exatos):
1. 2 blocos de narração conversada PT-BR (`edge-tts` `pt-BR-AntonioNeural` em paralelo)
2. Trilha instrumental estéreo cinemática/esportiva de 15,0s (`bgm_mortal_15s.wav`)
3. Efeitos sonoros procedurais sincronizados ao quadro (`sfx_step.wav`, `sfx_jump_launch.wav`, `sfx_angle_tick.wav`, `sfx_land_thud.wav`, `sfx_whoosh_wipe.wav`)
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
        0.18,
        "Olha a mecânica do mortal: ele ganha embalo andando, carrega o joelho, salta a setenta e oito graus e fecha no ar até cravar trezentos e sessenta.",
    ),
    (
        "ato02",
        8.42,
        "No raio-x dos ângulos, agrupar a quarenta e seis graus dobra o giro, e abrir aos duzentos e setenta prepara o pouso.",
    ),
]


async def _gerar_voz(nome: str, inicio_s: float, texto: str) -> dict:
    mp3_raw = os.path.join(VOZ_DIR, f"{nome}_raw.mp3")
    wav_clean = os.path.join(VOZ_DIR, f"{nome}.wav")
    comm = edge_tts.Communicate(texto, voice="pt-BR-AntonioNeural", rate="+10%")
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
    return {"id": nome, "start_s": inicio_s, "dur_s": dur_s, "end_s": round(inicio_s + dur_s, 3)}


async def gerar_vozes():
    res = await asyncio.gather(*[_gerar_voz(n, s, tx) for n, s, tx in FALAS])
    for r in res:
        print(f"  Voz {r['id']}: {r['start_s']:.2f}s -> {r['end_s']:.2f}s (dur={r['dur_s']:.2f}s)")
    with open(os.path.join(VOZ_DIR, "vozes_meta.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, ensure_ascii=False, indent=2)


def save_stereo(path: str, left: np.ndarray, right: np.ndarray, peak: float = 0.84):
    stereo = np.stack([left, right], axis=-1).astype(np.float32)
    mx = np.max(np.abs(stereo)) + 1e-8
    stereo = stereo / mx * peak
    wavfile.write(path, SR, np.clip(stereo * 32767.0, -32768, 32767).astype(np.int16))


def gerar_bgm_e_sfx():
    rng = np.random.default_rng(2026)

    # 1. BGM Cinemática / Telemetria Esportiva (15.0s, 132 BPM)
    dur = 15.0
    t = np.linspace(0, dur, int(SR * dur), endpoint=False)
    roots = [82.41, 65.41, 73.42, 82.41]  # Mi menor -> Dó -> Ré -> Mi menor
    left = np.zeros_like(t)
    right = np.zeros_like(t)

    for idx, f0 in enumerate(roots):
        t0 = idx * 3.75
        t1 = min(dur, (idx + 1) * 3.75)
        mask = (t >= t0) & (t < t1)
        lt = t[mask] - t0
        env = np.sin(np.pi * np.clip(lt / (t1 - t0), 0, 1)) ** 0.30
        pad_l = 0.45 * np.sin(2 * np.pi * f0 * lt) + 0.24 * np.sin(2 * np.pi * (f0 * 1.5) * lt + 0.2)
        pad_r = 0.45 * np.sin(2 * np.pi * f0 * lt) + 0.24 * np.sin(2 * np.pi * (f0 * 1.497) * lt - 0.2)
        left[mask] += pad_l * env * 0.44
        right[mask] += pad_r * env * 0.44

    # Arpejo sintético preciso
    arp = [329.63, 392.00, 493.88, 659.25, 493.88, 392.00, 369.99, 493.88]
    step_s = 60.0 / 132.0 / 2.0  # colcheias
    for i in range(int(dur / step_s)):
        st = i * step_s
        # Durante o slow-motion aéreo (3.85s..6.25s), suaviza o arpejo para destacar os ticks de ângulo
        duck = 0.45 if (3.85 <= st <= 6.25) else 1.0
        i0 = int(st * SR)
        i1 = min(len(t), i0 + int(0.20 * SR))
        lt = np.arange(i1 - i0) / SR
        freq = arp[i % len(arp)]
        a_env = np.exp(-lt * 13.0) * (1.0 - np.exp(-lt * 200.0))
        sig = (np.sin(2 * np.pi * freq * lt) + 0.26 * np.sin(2 * np.pi * freq * 2.0 * lt)) * duck
        pan = 0.35 + 0.30 * ((i % 2) * 2 - 1)
        left[i0:i1] += sig * a_env * 0.22 * (1.0 - pan * 0.3)
        right[i0:i1] += sig * a_env * 0.22 * (0.7 + pan * 0.3)

    # Kick rítmico
    beat_s = 60.0 / 132.0
    for i in range(int(dur / beat_s)):
        st = i * beat_s
        if 4.0 <= st <= 6.1:
            continue  # Pausa dramática da batida no ar durante o bullet-time!
        i0 = int(st * SR)
        i1 = min(len(t), i0 + int(0.18 * SR))
        lt = np.arange(i1 - i0) / SR
        f_sw = 48.0 + 86.0 * np.exp(-lt * 38.0)
        kick = np.sin(2 * np.pi * np.cumsum(f_sw) / SR) * np.exp(-lt * 15.0) * 0.36
        left[i0:i1] += kick
        right[i0:i1] += kick

    fi, fo = int(0.35 * SR), int(0.95 * SR)
    left[:fi] *= np.linspace(0, 1, fi)
    right[:fi] *= np.linspace(0, 1, fi)
    left[-fo:] *= np.linspace(1, 0, fo)
    right[-fo:] *= np.linspace(1, 0, fo)
    save_stereo(os.path.join(AUDIO_DIR, "bgm_mortal_15s.wav"), left, right, peak=0.72)

    # 2. SFX Passo Firme no Tatame/Solo (0.14s)
    ts = np.linspace(0, 0.14, int(SR * 0.14), endpoint=False)
    thump = np.sin(2 * np.pi * (85 + 140 * np.exp(-ts * 55.0)) * ts) * np.exp(-ts * 32.0)
    scuff = np.convolve(rng.standard_normal(len(ts)), np.ones(8) / 8, mode="same") * np.exp(-ts * 45.0) * 0.35
    step_sig = thump + scuff
    save_stereo(os.path.join(AUDIO_DIR, "sfx_step.wav"), step_sig, np.roll(step_sig, 45), peak=0.75)

    # 3. SFX Impulsão Explosiva + Entrada em Bullet-Time (0.65s)
    tj = np.linspace(0, 0.65, int(SR * 0.65), endpoint=False)
    whoosh_up = np.sin(2 * np.pi * (160 + 620 * (tj / 0.65) ** 1.4) * tj) * np.sin(np.pi * (tj / 0.65)) ** 1.4
    air_j = np.convolve(rng.standard_normal(len(tj)), np.ones(12) / 12, mode="same") * np.sin(np.pi * (tj / 0.65)) ** 1.6 * 0.65
    launch = 0.55 * whoosh_up + 0.45 * air_j
    save_stereo(os.path.join(AUDIO_DIR, "sfx_jump_launch.wav"), launch, np.roll(launch, 160), peak=0.84)

    # 4. SFX Tick Digital de Ângulo (90°, 180°, 270°) (0.18s)
    tk = np.linspace(0, 0.18, int(SR * 0.18), endpoint=False)
    tick = (np.sin(2 * np.pi * 1560.0 * tk) + 0.35 * np.sin(2 * np.pi * 3120.0 * tk)) * np.exp(-tk * 26.0)
    save_stereo(os.path.join(AUDIO_DIR, "sfx_angle_tick.wav"), tick, np.roll(tick, 90), peak=0.76)

    # 5. SFX Pouso Cravado 360° (Impacto + Acorde Sub) (0.75s)
    tl = np.linspace(0, 0.75, int(SR * 0.75), endpoint=False)
    f_land = 40.0 + 145.0 * np.exp(-tl * 32.0)
    impact = np.sin(2 * np.pi * np.cumsum(f_land) / SR) * np.exp(-tl * 7.5)
    chime = (np.sin(2 * np.pi * 659.25 * tl) + 0.5 * np.sin(2 * np.pi * 987.77 * tl)) * np.exp(-tl * 6.0) * 0.32
    land_sig = impact * 0.8 + chime
    save_stereo(os.path.join(AUDIO_DIR, "sfx_land_thud.wav"), land_sig, np.roll(land_sig, 110), peak=0.88)

    # 6. SFX Transição Wipe para Ato 2 (0.42s)
    tw = np.linspace(0, 0.42, int(SR * 0.42), endpoint=False)
    w_env = np.sin(np.pi * (tw / 0.42)) ** 1.8
    w_sig = (np.convolve(rng.standard_normal(len(tw)), np.ones(14) / 14, mode="same") * 0.7 + 0.3 * np.sin(2 * np.pi * (220 + 480 * tw) * tw)) * w_env
    save_stereo(os.path.join(AUDIO_DIR, "sfx_whoosh_wipe.wav"), w_sig, np.roll(w_sig, 180), peak=0.80)


if __name__ == "__main__":
    t0 = time.perf_counter()
    asyncio.run(gerar_vozes())
    gerar_bgm_e_sfx()
    print(f"  [Áudio 15s Gerado do Zero em {time.perf_counter() - t0:.2f}s]")
