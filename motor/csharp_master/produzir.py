"""Orquestrador 1-Comando do MASTER CREATE (`produzir.py`).

A IA escreve APENAS um `episodio.json` curto (~60 linhas, ~10s de geração) e roda:
    python "D:/Desktop/MASTER CREATE/motor/csharp_master/produzir.py" <episodio.json> --portas

Etapas automáticas em paralelo no PC:
1. TTS assíncrono simultâneo (`asyncio.gather` com `edge-tts`) para todas as cenas.
2. Trilha procedural estéreo + SFX nos cortes + mixagem calibrada em -16 LUFS (`mix_master.wav`).
3. Renderização direta no executável pré-compilado `MasterRenderer.exe` (GPU Skia 4x MSAA + NV12 + NVENC).
4. Validação física opcional na `portas.py`.
"""
import argparse
import asyncio
import json
import os
import subprocess
import sys
import time
import numpy as np
import scipy.io.wavfile as wavfile
import edge_tts

SR = 48000
MOTOR_DIR = os.path.dirname(os.path.abspath(__file__))
MASTER_ROOT = os.path.abspath(os.path.join(MOTOR_DIR, "..", ".."))
EXE_PATH = os.path.join(MOTOR_DIR, "bin", "Release", "net8.0", "MasterRenderer.exe")
TTS_TENTATIVAS = 3
MP3_MIN_BYTES = 256


def _exe_desatualizado() -> bool:
    """True se o .exe não existe ou algum fonte do motor é mais novo que ele."""
    if not os.path.exists(EXE_PATH):
        return True
    t_exe = os.path.getmtime(EXE_PATH)
    fontes = [os.path.join(MOTOR_DIR, "Program.cs"), os.path.join(MOTOR_DIR, "MasterRenderer.csproj")]
    pasta_tpl = os.path.join(MOTOR_DIR, "template_animacao_livre")
    fontes += [os.path.join(pasta_tpl, f) for f in ("GpuVideoHost.cs", "ShowhowEngine.cs")]
    return any(os.path.getmtime(f) > t_exe for f in fontes if os.path.exists(f))


async def _sintetizar_fala(cid: str, texto: str, voz: str, rate: str, pasta_voz: str) -> tuple[str, np.ndarray, list[dict]]:
    mp3_raw = os.path.join(pasta_voz, f"{cid}_raw.mp3")
    wav_clean = os.path.join(pasta_voz, f"{cid}.wav")
    ok_edge = False
    pals_raw: list[dict] = []
    ultimo_erro: Exception | None = None
    for tent in range(TTS_TENTATIVAS):
        try:
            pals_raw = []
            comm = edge_tts.Communicate(texto, voice=voz, rate=rate, boundary="WordBoundary")
            with open(mp3_raw, "wb") as f_mp3:
                async for ch in comm.stream():
                    if ch["type"] == "audio":
                        f_mp3.write(ch["data"])
                    elif ch["type"] == "WordBoundary":
                        ini = ch["offset"] / 1e7
                        fim = (ch["offset"] + ch["duration"]) / 1e7
                        pals_raw.append({"w": ch["text"], "ini": ini, "fim": fim})
            if os.path.exists(mp3_raw) and os.path.getsize(mp3_raw) > MP3_MIN_BYTES:
                ok_edge = True
                break
        except Exception as e:
            ultimo_erro = e
            await asyncio.sleep(0.35 * (tent + 1))

    if ok_edge:
        subprocess.run(
            [
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", mp3_raw,
                "-ar", str(SR), "-ac", "2", wav_clean,
            ],
            check=True,
        )
        os.remove(mp3_raw)
    else:
        print(
            f"[AVISO] edge-tts falhou na cena {cid} após {TTS_TENTATIVAS} tentativas ({ultimo_erro!r}); "
            "usando voz local SAPI, sem tempos de palavra: os Cue dessa cena caem no fallback.",
            file=sys.stderr,
        )
        wav_sapi = os.path.join(pasta_voz, f"{cid}_sapi.wav")
        ps_cmd = (
            "Add-Type -AssemblyName System.Speech; "
            "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; "
            "$v = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'pt-BR*' } | Select-Object -First 1; "
            "if ($v) { $s.SelectVoice($v.VoiceInfo.Name) }; "
            "$s.Rate = 1; "
            f"$s.SetOutputToWaveFile('{wav_sapi}'); "
            f"$s.Speak({json.dumps(texto)}); $s.Dispose()"
        )
        subprocess.run(["powershell", "-NoProfile", "-Command", ps_cmd], check=True)
        subprocess.run(
            [
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", wav_sapi,
                "-ar", str(SR), "-ac", "2", wav_clean,
            ],
            check=True,
        )
        os.remove(wav_sapi)

    _, data = wavfile.read(wav_clean)
    arr = data.astype(np.float32) / 32768.0
    # Corta silêncio nas pontas em NumPy mantendo o offset exato para não deslocar palavras!
    mono = np.abs(arr).mean(axis=1) if arr.ndim == 2 else np.abs(arr)
    ativos = np.where(mono > 0.005)[0]
    lead_s = 0.0
    if len(ativos) > 0:
        i_ini = max(0, int(ativos[0]) - int(0.02 * SR))
        i_fim = min(len(arr), int(ativos[-1]) + int(0.03 * SR))
        lead_s = i_ini / SR
        arr = arr[i_ini:i_fim]
    dur_arr = len(arr) / SR
    pals_ajust = [
        {
            "w": p["w"],
            "ini": round(max(0.0, p["ini"] - lead_s), 3),
            "fim": round(min(dur_arr, max(0.04, p["fim"] - lead_s)), 3),
        }
        for p in pals_raw
    ]
    fn = min(int(0.025 * SR), len(arr) // 4)
    if fn > 0:
        env = np.linspace(0.0, 1.0, fn, dtype=np.float32)[:, None]
        arr[:fn] *= env
        arr[-fn:] *= env[::-1]
    return cid, arr, pals_ajust


def _gerar_trilha_e_sfx(dur_s: float, cortes_s: list[float], bpm: float = 126.0) -> tuple[np.ndarray, np.ndarray]:
    n = int(round(dur_s * SR))
    t = np.arange(n, dtype=np.float32) / SR
    beat = 60.0 / bpm
    pulso = 0.5 + 0.5 * np.sin(2.0 * np.pi * (t / beat - 0.25)) ** 4
    baixo_l = 0.12 * np.sin(2.0 * np.pi * 55.0 * t) * pulso + 0.06 * np.sin(2.0 * np.pi * 110.2 * t)
    baixo_r = 0.12 * np.sin(2.0 * np.pi * 55.0 * t) * pulso + 0.06 * np.sin(2.0 * np.pi * 109.8 * t)
    arp = 0.035 * np.sin(2.0 * np.pi * 440.0 * t) * (np.sin(2.0 * np.pi * (t / (beat * 0.5))) ** 6)
    left = baixo_l + arp
    right = baixo_r + arp * 0.9

    fi, fo = min(int(0.4 * SR), n // 4), min(int(1.1 * SR), n // 3)
    left[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)
    right[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)
    left[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)
    right[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)

    rng = np.random.default_rng(42)
    wl = int(0.32 * SR)
    wt = np.linspace(0.0, 1.0, wl, dtype=np.float32)
    w_env = np.sin(np.pi * wt) ** 2
    whoosh = rng.normal(0, 0.14, wl).astype(np.float32) * w_env + 0.10 * np.sin(2 * np.pi * (180 + 420 * wt) * wt) * w_env
    for cs in cortes_s:
        i0 = max(0, int((cs - 0.16) * SR))
        i1 = min(n, i0 + wl)
        seg = i1 - i0
        if seg > 0:
            left[i0:i1] += whoosh[:seg] * 0.65
            right[i0:i1] += whoosh[:seg] * 0.75
    return left, right


def main():
    t_all = time.perf_counter()
    ap = argparse.ArgumentParser()
    ap.add_argument("json_ep", help="Arquivo episodio.json declarativo")
    ap.add_argument("--portas", action="store_true", help="Executa auditoria portas.py ao final")
    args = ap.parse_args()

    json_path = os.path.abspath(args.json_ep)
    ep_dir = os.path.dirname(json_path)
    spec = json.load(open(json_path, encoding="utf-8"))

    pasta_voz = os.path.join(ep_dir, "voz_temp")
    os.makedirs(pasta_voz, exist_ok=True)

    voz_nome = spec.get("voz", "pt-BR-AntonioNeural")
    voz_rate = spec.get("voz_rate", "+9%")
    cenas = spec["cenas"]

    # 1. TTS paralelo de todas as cenas de uma só vez
    t_tts0 = time.perf_counter()
    async def _rodar_tts():
        return await asyncio.gather(*[
            _sintetizar_fala(c.get("id", f"s{i+1:02d}"), c["fala"], voz_nome, voz_rate, pasta_voz)
            for i, c in enumerate(cenas) if c.get("fala")
        ])

    tts_res = asyncio.run(_rodar_tts()) if any(c.get("fala") for c in cenas) else []
    pares_voz = {cid: arr for cid, arr, _ in tts_res}
    pals_por_cena = {cid: pals for cid, _, pals in tts_res}
    t_tts = time.perf_counter() - t_tts0

    # 2. Resolve tempos das cenas automaticamente se não vierem fixos, ou encaixa na duração alvo
    alvo_total = float(spec.get("duracao_total", 0))
    if all("ini" in c and "fim" in c for c in cenas) and alvo_total > 0:
        dur_total = alvo_total
    else:
        cursor = 0.0
        for i, c in enumerate(cenas):
            cid = c.get("id", f"s{i+1:02d}")
            dur_fala = len(pares_voz[cid]) / SR if cid in pares_voz else 3.5
            dur_cena = max(float(c.get("dur_min", 0.0)), round(dur_fala + 0.55, 2))
            c["ini"] = round(cursor, 2)
            cursor = round(cursor + dur_cena, 2)
            c["fim"] = cursor
        if alvo_total > 0 and cursor < alvo_total:
            cenas[-1]["fim"] = round(alvo_total, 2)
            dur_total = alvo_total
        else:
            dur_total = cursor
        spec["duracao_total"] = dur_total

    # 3. Monta mix estéreo + normaliza em -16 LUFS + exporta palavras.json global
    t_mix0 = time.perf_counter()
    n_samples = int(round(dur_total * SR))
    cortes = [float(c["fim"]) for c in cenas[:-1]]
    bgm_l, bgm_r = _gerar_trilha_e_sfx(dur_total, cortes)
    mix = np.stack([bgm_l, bgm_r], axis=-1)
    palavras_globais: list[dict] = []
    cenas_meta: list[dict] = []

    for i, c in enumerate(cenas):
        cid = c.get("id", f"s{i+1:02d}")
        cenas_meta.append({
            "id": cid,
            "ini": float(c["ini"]),
            "fim": float(c["fim"]),
        })
        if cid not in pares_voz:
            continue
        arr = pares_voz[cid]
        ini_s = float(c["ini"]) + 0.16
        fim_disp = float(c["fim"]) - 0.14
        for p in pals_por_cena.get(cid, []):
            pi = round(ini_s + p["ini"], 3)
            pf = round(min(fim_disp, ini_s + p["fim"]), 3)
            if pi < fim_disp:
                palavras_globais.append({"w": p["w"], "ini": pi, "fim": max(pi + 0.04, pf), "cena": cid})
        i0 = int(round(ini_s * SR))
        max_len = max(1, int(round((fim_disp - ini_s) * SR)))
        if len(arr) > max_len:
            arr = arr[:max_len]
        i1 = min(n_samples, i0 + len(arr))
        if i1 > i0:
            mix[i0:i1] *= 0.42
            mix[i0:i1] += arr[: i1 - i0] * 1.12

    palavras_path = os.path.join(ep_dir, "palavras.json")
    with open(palavras_path, "w", encoding="utf-8") as fp:
        json.dump({"duracao_s": dur_total, "cenas": cenas_meta, "palavras": palavras_globais}, fp, ensure_ascii=False, indent=2)

    raw_wav = os.path.join(pasta_voz, "mix_raw.wav")
    final_wav = os.path.join(ep_dir, "mix_master.wav")
    mx = np.max(np.abs(mix)) + 1e-8
    wavfile.write(raw_wav, SR, np.clip(mix / mx * 0.85 * 32767.0, -32768, 32767).astype(np.int16))
    subprocess.run(
        [
            "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", raw_wav,
            "-af", "loudnorm=I=-16:TP=-1.8:LRA=8", "-ar", str(SR), "-ac", "2", final_wav,
        ],
        check=True,
    )
    t_mix = time.perf_counter() - t_mix0

    spec["audio_wav"] = final_wav
    spec["palavras_json"] = palavras_path
    resolvido_path = os.path.join(ep_dir, "episodio_resolvido.json")
    with open(resolvido_path, "w", encoding="utf-8") as f:
        json.dump(spec, f, ensure_ascii=False, indent=2)

    # 4. Chama MasterRenderer.exe, recompilando só se um fonte do motor for mais novo que ele
    if _exe_desatualizado():
        subprocess.run(["dotnet", "build", os.path.join(MOTOR_DIR, "MasterRenderer.csproj"), "-c", "Release", "--nologo", "-v", "quiet"], check=True)

    t_ren0 = time.perf_counter()
    subprocess.run([EXE_PATH, resolvido_path], check=True)
    t_ren = time.perf_counter() - t_ren0

    mp4_out = spec.get("saida_mp4", "video_final.mp4")
    if not os.path.isabs(mp4_out):
        mp4_out = os.path.join(ep_dir, mp4_out)

    t_total = time.perf_counter() - t_all
    print(f"\n[RESUMO PRODUZIR.PY] TTS Paralelo: {t_tts:.2f}s | Mix -16 LUFS: {t_mix:.2f}s | Render GPU+NVENC: {t_ren:.2f}s | TOTAL PC: {t_total:.2f}s")

    if args.portas:
        portas_py = os.path.join(MASTER_ROOT, "scripts", "portas.py")
        cmd_p = [sys.executable, portas_py, mp4_out, "--alvo", str(dur_total), "--fundo-escuro", "--palavras", palavras_path]
        subprocess.run(cmd_p, check=True)


if __name__ == "__main__":
    main()