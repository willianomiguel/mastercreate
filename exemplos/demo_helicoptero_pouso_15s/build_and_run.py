import os
import subprocess
import sys
import time
import wave
import numpy as np

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
MASTER_ROOT = os.path.abspath(os.path.join(BASE_DIR, "..", ".."))
SR = 48000
DUR = 15.0
N = int(SR * DUR)


def smoothstep(e0, e1, x):
    u = np.clip((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


def make_helicopter_audio(raw_wav: str, final_wav: str):
    t = np.linspace(0.0, DUR, N, endpoint=False, dtype=np.float64)
    rng = np.random.default_rng(202611)

    # Rotação física do rotor: 100% até t=11.0s, desacelerando suave até 14% em t=15.0s
    u_spool = smoothstep(11.0, 15.0, t)
    rpm_norm = 1.0 - 0.84 * u_spool

    # Frequência de passagem das 4 pás (~25.5 batidas/s em voo -> cai até ~4 batidas/s ao desligar)
    blade_freq = 25.5 * rpm_norm
    blade_phase = 2.0 * np.pi * np.cumsum(blade_freq) / SR

    # 1. Batida grave/média característica das pás ("wop-wop-wop") + pico no flare de frenagem (1.8s..4.2s)
    flare_boost = 1.0 + 0.55 * np.exp(-0.5 * ((t - 2.9) / 0.85) ** 2)
    airborne_env = 1.0 - 0.45 * smoothstep(10.6, 11.6, t)
    chop_env = np.maximum(0.0, np.sin(blade_phase * 0.5)) ** 5.5

    # Sub-harmônicos aerodinâmicos sincronizados com cada pá
    low_thump = (
        0.65 * np.sin(blade_phase)
        + 0.32 * np.sin(2.0 * blade_phase + 0.4)
        + 0.16 * np.sin(3.0 * blade_phase + 0.9)
    )

    # Sopro rítmico de ar cortado por cada pá (ruído filtrado em janela móvel)
    white = rng.standard_normal(N)
    kernel_chop = np.hanning(96)
    kernel_chop /= kernel_chop.sum()
    air_slice = np.convolve(white, kernel_chop, mode="same")

    rotor_mono = (0.34 * low_thump + 0.28 * air_slice * chop_env) * flare_boost * airborne_env * (0.25 + 0.75 * rpm_norm)

    # 2. Assobio sutil da turbina (turboshaft ~920 Hz + 1840 Hz desacelerando após o pouso)
    turb_freq = 920.0 * (0.42 + 0.58 * rpm_norm)
    turb_phase = 2.0 * np.pi * np.cumsum(turb_freq) / SR
    turb_env = (1.0 - 0.70 * smoothstep(11.2, 14.9, t)) * smoothstep(0.0, 0.5, t)
    turbine = (0.028 * np.sin(turb_phase) + 0.012 * np.sin(2.0 * turb_phase)) * turb_env

    # 3. Vento de efeito solo (downwash no heliporto entre 4.2s e 10.8s)
    k_wind = np.hanning(340)
    k_wind /= k_wind.sum()
    deep_wind = np.convolve(rng.standard_normal(N), k_wind, mode="same")
    downwash_env = smoothstep(3.8, 5.8, t) * (1.0 - smoothstep(10.5, 12.2, t))
    downwash = 0.22 * deep_wind * downwash_env

    # 4. Toque amortecido dos esquis metálicos na laje em t = 10.60s
    thud = np.zeros(N, dtype=np.float64)
    idx_touch = int(10.60 * SR)
    thud_len = int(0.32 * SR)
    tt = np.linspace(0.0, 0.32, thud_len, endpoint=False)
    thud_wave = (
        0.55 * np.sin(2.0 * np.pi * (115.0 * np.exp(-tt * 14.0)) * tt) * np.exp(-tt * 16.0)
        + 0.18 * rng.standard_normal(thud_len) * np.exp(-tt * 38.0)
    )
    thud[idx_touch:idx_touch + thud_len] += thud_wave

    # Panorama estéreo espacial: entra pela esquerda (-0.55) e estabiliza levemente à direita no heliporto (+0.14)
    pan = -0.55 + 0.69 * smoothstep(0.0, 5.2, t)
    gain_l = np.sqrt(0.5 * (1.0 - pan))
    gain_r = np.sqrt(0.5 * (1.0 + pan))

    fade_edges = smoothstep(0.0, 0.25, t) * (1.0 - smoothstep(14.65, 15.0, t))
    sig_mono = (rotor_mono + turbine + thud) * fade_edges
    left = sig_mono * gain_l + downwash * fade_edges * 0.95
    right = sig_mono * gain_r + np.roll(downwash, 19) * fade_edges * 1.05

    stereo = np.stack([left, right], axis=1)
    peak = np.max(np.abs(stereo)) + 1e-9
    stereo_i16 = np.clip(stereo / peak * 26000.0, -32767, 32767).astype(np.int16)

    with wave.open(raw_wav, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(stereo_i16.tobytes())

    subprocess.run(
        [
            "ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
            "-i", raw_wav,
            "-af", "loudnorm=I=-16:TP=-1.8:LRA=9",
            "-ar", str(SR), "-ac", "2", final_wav,
        ],
        check=True,
    )


def main():
    t0 = time.perf_counter()
    raw_wav = os.path.join(BASE_DIR, "heli_raw.wav")
    final_wav = os.path.join(BASE_DIR, "heli_audio.wav")
    out_mp4 = os.path.join(BASE_DIR, "pouso_heliporto_15s.mp4")

    t_aud0 = time.perf_counter()
    make_helicopter_audio(raw_wav, final_wav)
    t_aud = time.perf_counter() - t_aud0

    t_bld0 = time.perf_counter()
    subprocess.run(
        ["dotnet", "build", os.path.join(BASE_DIR, "HeliPouso.csproj"), "-c", "Release", "--nologo", "-v", "quiet"],
        check=True,
    )
    t_bld = time.perf_counter() - t_bld0

    exe_path = os.path.join(BASE_DIR, "bin", "Release", "net8.0", "HeliPouso.exe")
    t_ren0 = time.perf_counter()
    subprocess.run([exe_path, BASE_DIR, final_wav, out_mp4], check=True)
    t_ren = time.perf_counter() - t_ren0

    print(f"\n[TEMPOS PC] Audio SFX: {t_aud:.2f}s | Build C#: {t_bld:.2f}s | Render GPU+NVENC: {t_ren:.2f}s | Total PC: {time.perf_counter() - t0:.2f}s")

    for tag, sec in [("f01_flare", "2.7"), ("f02_hover", "6.0"), ("f03_descida", "9.3"), ("f04_pousado", "13.2")]:
        subprocess.run(
            ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-ss", sec, "-i", out_mp4, "-frames:v", "1", os.path.join(BASE_DIR, f"{tag}.png")],
            check=True,
        )

    portas_py = os.path.join(MASTER_ROOT, "scripts", "portas.py")
    subprocess.run([sys.executable, portas_py, out_mp4, "--alvo", "15", "--fundo-escuro"], check=True)


if __name__ == "__main__":
    main()
