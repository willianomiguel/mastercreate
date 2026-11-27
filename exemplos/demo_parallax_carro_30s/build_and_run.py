"""Produz o demo Parallax Carro 30s: build C# -> timeline -> áudio sincronizado -> render GPU -> frames -> portas.

O áudio é gerado a partir da timeline.json exportada pelo próprio C# (velocidade, distância da câmera, pan, farol),
então motor, pneu e efeitos acompanham a mesma cena que a imagem mostra, take a take.
"""
import json
import os
import subprocess
import sys
import time
import wave

import numpy as np

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
MASTER_ROOT = os.path.abspath(os.path.join(BASE_DIR, "..", ".."))
EXE = os.path.join(BASE_DIR, "bin", "Release", "net8.0", "ParallaxCarro.exe")
SR = 48000
DUR = 30.0
N = int(SR * DUR)


def ss(e0, e1, x):
    u = np.clip((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


def lowpass(x, k):
    ker = np.hanning(k)
    ker /= ker.sum()
    return np.convolve(x, ker, mode="same")


def make_audio(timeline_path: str, raw_wav: str, final_wav: str):
    tl = json.load(open(timeline_path, encoding="utf-8"))
    rows = np.array(tl["linhas"], dtype=np.float64)
    t = np.arange(N) / SR
    col = {name: np.interp(t, rows[:, 0], rows[:, i]) for i, name in enumerate(tl["colunas"])}
    vel, pan, dist, farol, alto = col["vel"], col["pan"], col["dist"], col["farol"], col["alto"]
    rng = np.random.default_rng(3030)

    # Proximidade da câmera ao carro (closes = motor mais presente), suavizada para não estalar no corte
    prox = np.clip(1.0 / (1.0 + dist / 5.0), 0.12, 0.75)
    prox = lowpass(prox, 960) / 0.75

    # 1) Motor: fundamental pela rotação, harmônicos e aspereza na arrancada
    accel = np.gradient(vel) * SR
    rpm = 38.0 + 2.9 * vel + 6.0 * np.clip(accel, 0, None)
    ph = 2 * np.pi * np.cumsum(rpm) / SR
    engine = (0.55 * np.sin(ph) + 0.30 * np.sin(2 * ph + 0.3) + 0.18 * np.sin(3 * ph + 1.1) + 0.10 * np.sin(4.5 * ph))
    rasp = lowpass(rng.standard_normal(N), 24) * (0.5 + 0.5 * np.sin(ph * 0.5)) * (0.15 + 0.9 * np.clip(accel / 3.5, 0, 1))
    engine = (0.32 * engine + 0.18 * rasp) * prox

    # 2) Pneu na pista (ruído grave ~ velocidade)
    road = lowpass(rng.standard_normal(N), 160) * (vel / 21.0) * (0.35 + 0.65 * prox) * 0.9

    # 3) Vento / ambiente da cidade ao entardecer
    amb = lowpass(rng.standard_normal(N), 900) * 0.9 + lowpass(rng.standard_normal(N), 60) * 0.025

    # 4) Trilha: pad suave (Lá menor -> Fá -> Dó -> Sol), ataque lento
    chords = [(220.0, 261.63, 329.63), (174.61, 220.0, 261.63), (130.81, 196.0, 261.63), (196.0, 246.94, 293.66)]
    pad = np.zeros(N)
    seg = DUR / 8
    for i in range(8):
        f = chords[i % 4]
        env = ss(i * seg - 0.6, i * seg + 1.2, t) * (1 - ss((i + 1) * seg - 0.2, (i + 1) * seg + 1.4, t))
        for k, fr in enumerate(f):
            pad += env * (np.sin(2 * np.pi * fr * t + k) + 0.3 * np.sin(2 * np.pi * fr * 2.003 * t)) / 3
    bass_f = np.array([110.0, 87.31, 65.41, 98.0])[(np.floor(t / seg).astype(int)) % 4]
    pulse = 0.5 + 0.5 * np.cos(2 * np.pi * t * 1.6)  # pulso calmo ~96 bpm
    pad = 0.11 * pad + 0.07 * np.sin(2 * np.pi * np.cumsum(bass_f) / SR) * pulse ** 2

    # 5) Efeitos: clique do farol (piscadas + acender), batida na junta, clique do farol alto
    sfx = np.zeros(N)

    def hit(t0, length, fn):
        i0 = int(t0 * SR)
        n = int(length * SR)
        tt = np.arange(n) / SR
        sfx[i0:i0 + n] += fn(tt)[: max(0, min(n, N - i0))]

    for tc in (6.05, 6.20):
        hit(tc, 0.08, lambda tt: 0.35 * rng.standard_normal(len(tt)) * np.exp(-tt * 90))
    hit(6.36, 0.9, lambda tt: 0.10 * np.sin(2 * np.pi * (180 + 300 * tt) * tt) * np.exp(-tt * 4) * ss(0, 0.05, tt))
    for tb in tl["batidas"]:
        hit(tb, 0.35, lambda tt: 0.75 * np.sin(2 * np.pi * 70 * np.exp(-tt * 9) * tt) * np.exp(-tt * 13)
            + 0.25 * rng.standard_normal(len(tt)) * np.exp(-tt * 45))
    for tc in (24.45, 25.10):
        hit(tc, 0.06, lambda tt: 0.28 * rng.standard_normal(len(tt)) * np.exp(-tt * 110))
    # sopro curto em cada corte (whoosh de troca de câmera, bem baixo)
    for tc in tl["cortes"]:
        hit(max(0, tc - 0.18), 0.4, lambda tt: 0.06 * lowpass(rng.standard_normal(len(tt)), 30) * np.sin(np.pi * tt / 0.4) ** 2)

    # Pan estéreo do carro conforme a posição na tela
    p = np.clip(lowpass(pan, 480), -1, 1) * 0.8
    gl, gr = np.sqrt(0.5 * (1 - p)), np.sqrt(0.5 * (1 + p))
    car = engine + road
    fade = ss(0.0, 0.6, t) * (1 - ss(DUR - 1.2, DUR, t))
    left = (car * gl + 0.6 * amb + pad + sfx) * fade
    right = (car * gr + 0.6 * np.roll(amb, 37) + pad + sfx) * fade

    st = np.stack([left, right], axis=1)
    st = np.clip(st / (np.max(np.abs(st)) + 1e-9) * 26000, -32767, 32767).astype(np.int16)
    with wave.open(raw_wav, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(st.tobytes())
    subprocess.run(["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", raw_wav,
                    "-af", "loudnorm=I=-16:TP=-1.5:LRA=11", "-ar", str(SR), "-ac", "2", final_wav], check=True)


def main():
    t0 = time.perf_counter()
    subprocess.run(["dotnet", "build", os.path.join(BASE_DIR, "ParallaxCarro.csproj"), "-c", "Release", "--nologo", "-v", "quiet"], check=True)
    subprocess.run([EXE, "export", BASE_DIR], check=True)

    raw_wav = os.path.join(BASE_DIR, "carro_raw.wav")
    final_wav = os.path.join(BASE_DIR, "carro_audio.wav")
    make_audio(os.path.join(BASE_DIR, "timeline.json"), raw_wav, final_wav)

    out_mp4 = os.path.join(BASE_DIR, "parallax_carro_30s.mp4")
    subprocess.run([EXE, "render", out_mp4, final_wav], check=True)
    print(f"[TEMPO] total {time.perf_counter() - t0:.1f}s")

    frames = os.path.join(BASE_DIR, "frames")
    os.makedirs(frames, exist_ok=True)
    cenas = json.load(open(os.path.join(BASE_DIR, "cenas.json"), encoding="utf-8"))["cenas"]
    for c in cenas:
        mid = 0.5 * (c["ini"] + c["fim"])
        subprocess.run(["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-ss", f"{mid:.2f}", "-i", out_mp4,
                        "-frames:v", "1", os.path.join(frames, f"{c['id']}.png")], check=True)
    from PIL import Image  # prancha 5x2 com o frame do meio de cada take
    thumbs = [Image.open(os.path.join(frames, f"{c['id']}.png")).resize((480, 270)) for c in cenas]
    sheet = Image.new("RGB", (480 * 5, 270 * 2))
    for k, im in enumerate(thumbs):
        sheet.paste(im, ((k % 5) * 480, (k // 5) * 270))
    sheet.save(os.path.join(BASE_DIR, "prancha_takes.png"))

    subprocess.run([sys.executable, os.path.join(MASTER_ROOT, "scripts", "portas.py"), out_mp4, "--alvo", "30"], check=True)


if __name__ == "__main__":
    main()
