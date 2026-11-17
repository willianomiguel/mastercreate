"""Gera do zero todos os ativos sonoros de `demo_cabos_submarinos_30s`:
1. Narração conversada em PT-BR (`edge-tts` `pt-BR-AntonioNeural`, 4 atos sincronizados, zero picote)
2. Trilha sonora estéreo abissal/tecnológica procedural (`bgm_abyss_30s.wav`)
3. 5 efeitos sonoros procedurais em estéreo (`sfx_whoosh.wav`, `sfx_sub_hit.wav`, `sfx_laser_pop.wav`, `sfx_weld_spark.wav`, `sfx_sonar_ping.wav`)
"""
import asyncio
import json
import os
import subprocess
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
        0.28,
        "Quase todo mundo acha que a internet vem do espaço, mas noventa e nove por cento dos dados cruzam o fundo escuro do oceano.",
    ),
    (
        "ato02",
        8.34,
        "A oito mil metros de profundidade, um cabo fino como mangueira usa aço e cobre para proteger fios de vidro da espessura de um cabelo.",
    ),
    (
        "ato03",
        16.34,
        "Quando uma âncora ou até um tubarão curioso danifica a linha, robôs submarinos pescam o cabo no escuro para soldar a fibra.",
    ),
    (
        "ato04",
        24.28,
        "São quase um milhão e meio de quilômetros conectando os continentes na velocidade da luz.",
    ),
]


async def gerar_vozes():
    meta = []
    for nome, inicio_s, texto in FALAS:
        mp3_raw = os.path.join(VOZ_DIR, f"{nome}_raw.mp3")
        wav_clean = os.path.join(VOZ_DIR, f"{nome}.wav")
        comm = edge_tts.Communicate(texto, voice="pt-BR-AntonioNeural", rate="+6%")
        await comm.save(mp3_raw)

        # Converte para WAV 48kHz mono->stereo e remove silêncio inicial/final excessivo
        subprocess.run(
            [
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
                "-i", mp3_raw,
                "-af", "silenceremove=start_periods=1:start_threshold=-45dB,areverse,silenceremove=start_periods=1:start_threshold=-45dB,areverse,afade=t=in:st=0:d=0.03,afade=t=out:st=0:d=0.04",
                "-ar", str(SR), "-ac", "2", wav_clean,
            ],
            check=True,
        )
        # Re-render sem afade out em st=0 (apenas trim limpo + fade suave em numpy)
        subprocess.run(
            [
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
                "-i", mp3_raw,
                "-af", "silenceremove=start_periods=1:start_threshold=-46dB,areverse,silenceremove=start_periods=1:start_threshold=-46dB,areverse",
                "-ar", str(SR), "-ac", "2", wav_clean,
            ],
            check=True,
        )
        sr_in, data = wavfile.read(wav_clean)
        arr = data.astype(np.float32) / 32768.0
        fade_n = min(int(0.025 * SR), len(arr) // 4)
        if fade_n > 0:
            env = np.linspace(0.0, 1.0, fade_n, dtype=np.float32)[:, None]
            arr[:fade_n] *= env
            arr[-fade_n:] *= env[::-1]
        wavfile.write(wav_clean, SR, np.clip(arr * 32767.0, -32768, 32767).astype(np.int16))
        os.remove(mp3_raw)

        dur_s = round(len(arr) / SR, 3)
        meta.append({"id": nome, "start_s": inicio_s, "dur_s": dur_s, "end_s": round(inicio_s + dur_s, 3), "text": texto})
        print(f"  Voz {nome}: start={inicio_s:.2f}s, dur={dur_s:.2f}s, end={inicio_s + dur_s:.2f}s")

    with open(os.path.join(VOZ_DIR, "vozes_meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)


def save_stereo(path, left, right, peak=0.85):
    stereo = np.stack([left, right], axis=-1).astype(np.float32)
    mx = np.max(np.abs(stereo)) + 1e-8
    stereo = stereo / mx * peak
    wavfile.write(path, SR, np.clip(stereo * 32767.0, -32768, 32767).astype(np.int16))


def gerar_bgm_e_sfx():
    rng = np.random.default_rng(42)

    # 1. Trilha BGM Abissal / Pulso Óptico (30.0s, 120 BPM)
    dur = 30.0
    t = np.linspace(0, dur, int(SR * dur), endpoint=False)
    # Progressão em Dó menor / Lá bemol / Fá menor / Sol7sus4 (mudando a cada 4s)
    roots = [65.41, 51.91, 43.65, 49.00, 65.41, 51.91, 58.27, 65.41]
    left = np.zeros_like(t)
    right = np.zeros_like(t)

    for idx, f0 in enumerate(roots):
        t0 = idx * 4.0
        t1 = min(dur, (idx + 1) * 4.0)
        mask = (t >= t0) & (t < t1)
        lt = t[mask] - t0
        seg_len = lt.shape[0]
        env = np.sin(np.pi * np.clip(lt / (t1 - t0), 0, 1)) ** 0.35
        pad_l = (0.42 * np.sin(2 * np.pi * f0 * lt) +
                 0.24 * np.sin(2 * np.pi * (f0 * 1.5) * lt + 0.3) +
                 0.16 * np.sin(2 * np.pi * (f0 * 2.003) * lt))
        pad_r = (0.42 * np.sin(2 * np.pi * f0 * lt) +
                 0.24 * np.sin(2 * np.pi * (f0 * 1.498) * lt - 0.3) +
                 0.16 * np.sin(2 * np.pi * (f0 * 1.997) * lt + 0.5))
        left[mask] += pad_l * env * 0.45
        right[mask] += pad_r * env * 0.45

    # Arpejo fotônico suave (colcheias a 120 BPM = 0.25s)
    arp_notes = [261.63, 311.13, 392.00, 523.25, 392.00, 311.13, 293.66, 392.00]
    step_s = 0.25
    for i in range(int(dur / step_s)):
        st = i * step_s
        i0 = int(st * SR)
        i1 = min(len(t), i0 + int(0.24 * SR))
        lt = np.arange(i1 - i0) / SR
        freq = arp_notes[i % len(arp_notes)]
        a_env = np.exp(-lt * 11.0) * (1.0 - np.exp(-lt * 180.0))
        sig = np.sin(2 * np.pi * freq * lt) + 0.3 * np.sin(2 * np.pi * freq * 2.0 * lt)
        pan = 0.35 + 0.30 * ((i % 2) * 2 - 1)
        left[i0:i1] += sig * a_env * 0.22 * (1.0 - pan * 0.3)
        right[i0:i1] += sig * a_env * 0.22 * (0.7 + pan * 0.3)

    # Kick suave a cada 0.5s
    for i in range(int(dur / 0.5)):
        i0 = int(i * 0.5 * SR)
        i1 = min(len(t), i0 + int(0.20 * SR))
        lt = np.arange(i1 - i0) / SR
        f_sweep = 48.0 + 75.0 * np.exp(-lt * 34.0)
        phase = 2 * np.pi * np.cumsum(f_sweep) / SR
        kick = np.sin(phase) * np.exp(-lt * 14.0) * 0.34
        left[i0:i1] += kick
        right[i0:i1] += kick

    # Fade-in 0.5s e fade-out 1.4s
    fi = int(0.5 * SR)
    fo = int(1.4 * SR)
    left[:fi] *= np.linspace(0, 1, fi)
    right[:fi] *= np.linspace(0, 1, fi)
    left[-fo:] *= np.linspace(1, 0, fo)
    right[-fo:] *= np.linspace(1, 0, fo)
    save_stereo(os.path.join(AUDIO_DIR, "bgm_abyss_30s.wav"), left, right, peak=0.72)

    # 2. SFX Whoosh Oceânico (0.55s)
    tw = np.linspace(0, 0.55, int(SR * 0.55), endpoint=False)
    noise = rng.standard_normal(len(tw))
    # Filtro passa-faixa varrendo por modulação AM/FM suave
    env_w = np.sin(np.pi * (tw / 0.55)) ** 1.8
    sw_l = (np.convolve(noise, np.ones(18) / 18, mode="same") * 0.7 + 0.3 * np.sin(2 * np.pi * (140 + 420 * tw) * tw)) * env_w
    sw_r = np.roll(sw_l, 220)
    save_stereo(os.path.join(AUDIO_DIR, "sfx_whoosh.wav"), sw_l, sw_r, peak=0.80)

    # 3. SFX Sub Hit Abissal (1.1s)
    th = np.linspace(0, 1.1, int(SR * 1.1), endpoint=False)
    fh = 38.0 + 95.0 * np.exp(-th * 22.0)
    hit = np.sin(2 * np.pi * np.cumsum(fh) / SR) * np.exp(-th * 4.8)
    save_stereo(os.path.join(AUDIO_DIR, "sfx_sub_hit.wav"), hit, hit * 0.98, peak=0.85)

    # 4. SFX Laser Pop / Pulso Óptico (0.32s)
    tp = np.linspace(0, 0.32, int(SR * 0.32), endpoint=False)
    fp = 520.0 + 980.0 * np.exp(-tp * 28.0)
    pop = np.sin(2 * np.pi * np.cumsum(fp) / SR) * np.exp(-tp * 16.0)
    save_stereo(os.path.join(AUDIO_DIR, "sfx_laser_pop.wav"), pop, np.roll(pop, 90), peak=0.78)

    # 5. SFX Weld Spark / Solda Submarina (0.65s)
    ts = np.linspace(0, 0.65, int(SR * 0.65), endpoint=False)
    crackle = rng.standard_normal(len(ts)) * (rng.random(len(ts)) > 0.72)
    zaps = np.sin(2 * np.pi * (920 + 600 * np.sin(45 * ts)) * ts) * np.exp(-ts * 7.5)
    spark = (crackle * 0.45 + zaps * 0.55) * np.exp(-ts * 5.0)
    save_stereo(os.path.join(AUDIO_DIR, "sfx_weld_spark.wav"), spark, np.roll(spark, 130), peak=0.80)

    # 6. SFX Sonar Ping (0.90s)
    tn = np.linspace(0, 0.90, int(SR * 0.90), endpoint=False)
    ping = (np.sin(2 * np.pi * 1320.0 * tn) + 0.25 * np.sin(2 * np.pi * 2640.0 * tn)) * np.exp(-tn * 5.2) * (1.0 - np.exp(-tn * 220.0))
    save_stereo(os.path.join(AUDIO_DIR, "sfx_sonar_ping.wav"), ping * 0.92, np.roll(ping, 340), peak=0.78)
    print("  BGM + 5 SFX estéreo gerados do zero!")


if __name__ == "__main__":
    asyncio.run(gerar_vozes())
    gerar_bgm_e_sfx()
