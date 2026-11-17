"""Gerador de Voz + Alinhamento Palavra-por-Palavra (`palavras.json`) + Enxugamento de Silêncios (`tighten`) + Mix -16 LUFS.

Ideal para animações sob medida (Modo 2 `GpuVideoHost.cs` + `ShowhowEngine.cs`):
1. Sintetiza locução com `edge-tts` capturando `WordBoundary` (tempo exato de cada palavra).
2. Enxuga silêncios internos longos (> 0,26s -> 0,18s) com crossfade suave em NumPy (estilo `tighten.py` + Porta 1b),
   recalculando o timestamp exato (`ini`, `fim`) de CADA palavra para que nenhuma sílaba seja cortada nem desalinhe!
3. Mixa trilha espacial/pulso sutil + impacto/SFX opcional e normaliza em `-16 LUFS` (`mix_master.wav`).
4. Salva `palavras.json` pronto para `WordTimeline.Load("palavras.json")` no C# (`Cue("palavra")`).

Uso:
    python "D:/Desktop/MASTER CREATE/scripts/gerar_voz_cues.py" --texto "Solto no vazio..." --saida-dir pasta_demo --alvo-s 10
"""
import argparse
import asyncio
import json
import os
import subprocess
import numpy as np
import scipy.io.wavfile as wavfile
from scipy.ndimage import uniform_filter1d
import edge_tts

SR = 48000


async def sintetizar_com_palavras(texto: str, mp3_out: str, voz: str, rate: str) -> list[dict]:
    comm = edge_tts.Communicate(texto, voice=voz, rate=rate, boundary="WordBoundary")
    palavras = []
    with open(mp3_out, "wb") as f:
        async for ch in comm.stream():
            if ch["type"] == "audio":
                f.write(ch["data"])
            elif ch["type"] == "WordBoundary":
                ini = ch["offset"] / 1e7
                fim = (ch["offset"] + ch["duration"]) / 1e7
                palavras.append({"w": ch["text"], "ini": ini, "fim": fim})
    return palavras


def enxugar_silencios_e_remapear(arr: np.ndarray, palavras: list[dict], max_sil_s: float = 0.26, alvo_sil_s: float = 0.18) -> tuple[np.ndarray, list[dict]]:
    """Corta pontas mudas e enxuga pausas internas > max_sil_s para alvo_sil_s no meio do silêncio real,
    remapeando todos os timestamps de `palavras` com precisão de amostra!"""
    mono = np.abs(arr).mean(axis=1) if arr.ndim == 2 else np.abs(arr)
    win = max(1, int(0.02 * SR))
    env = uniform_filter1d(mono, size=win)
    sil = env < 0.0045

    # Protege todas as janelas onde há palavra falada (+35ms de margem antes/depois)
    margem = int(0.035 * SR)
    for p in palavras:
        a = max(0, int(p["ini"] * SR) - margem)
        b = min(len(sil), int(p["fim"] * SR) + margem)
        sil[a:b] = False

    # Encontra trechos contínuos de silêncio
    mudancas = np.diff(sil.astype(np.int8), prepend=0, append=0)
    inis = np.where(mudancas == 1)[0]
    fims = np.where(mudancas == -1)[0]

    partes = []
    mapa_cortes = []  # (amostra_original_fim_corte, amostras_removidas_acumuladas)
    removido_acum = 0
    cursor = 0
    xfade = int(0.012 * SR)

    for s0, s1 in zip(inis, fims):
        dur_sil = (s1 - s0) / SR
        eh_ponta = (s0 == 0) or (s1 == len(arr))
        alvo = 0.04 if eh_ponta else alvo_sil_s
        limiar = 0.08 if eh_ponta else max_sil_s

        if dur_sil > limiar:
            manter = int(alvo * SR)
            metade = manter // 2
            corte_ini = s0 + (0 if s0 == 0 else metade)
            corte_fim = s1 - (0 if s1 == len(arr) else (manter - metade))
            if corte_fim > corte_ini + xfade:
                seg_antes = arr[cursor:corte_ini]
                partes.append(seg_antes)
                removido_acum += (corte_fim - corte_ini)
                mapa_cortes.append((corte_fim, removido_acum))
                cursor = corte_fim

    partes.append(arr[cursor:])
    # Crossfade leve nas emendas
    if len(partes) == 1:
        novo_arr = partes[0]
    else:
        acum = partes[0]
        for seg in partes[1:]:
            if len(acum) > xfade and len(seg) > xfade:
                w_out = np.linspace(1.0, 0.0, xfade, dtype=np.float32)[:, None]
                w_in = 1.0 - w_out
                emenda = acum[-xfade:] * w_out + seg[:xfade] * w_in
                acum = np.concatenate([acum[:-xfade], emenda, seg[xfade:]], axis=0)
                removido_acum += xfade
                mapa_cortes.append((len(arr), removido_acum))
            else:
                acum = np.concatenate([acum, seg], axis=0)
        novo_arr = acum

    def remap_t(t_orig: float) -> float:
        samp = t_orig * SR
        rem = 0
        for cf, rac in mapa_cortes:
            if samp >= cf:
                rem = rac
            else:
                break
        return max(0.0, (samp - rem) / SR)

    novas_pals = []
    for p in palavras:
        ni = remap_t(p["ini"])
        nf = max(ni + 0.04, remap_t(p["fim"]))
        novas_pals.append({"w": p["w"], "ini": round(ni, 3), "fim": round(nf, 3)})

    return novo_arr, novas_pals


def gerar_ambiente_e_sfx(dur_s: float, t_impacto_s: float | None = None, t_orbita_s: float | None = None) -> np.ndarray:
    n = int(round(dur_s * SR))
    t = np.arange(n, dtype=np.float32) / SR
    # Pad atmosférico grave sutil + pulso técnico 120 BPM
    pulso = 0.5 + 0.5 * np.sin(2.0 * np.pi * (t * 2.0 - 0.25)) ** 6
    pad_l = 0.075 * np.sin(2.0 * np.pi * 55.0 * t) + 0.035 * np.sin(2.0 * np.pi * 110.0 * t) * pulso
    pad_r = 0.075 * np.sin(2.0 * np.pi * 55.2 * t) + 0.035 * np.sin(2.0 * np.pi * 109.8 * t) * pulso
    shimmer = 0.018 * np.sin(2.0 * np.pi * 330.0 * t) * (0.5 + 0.5 * np.sin(2.0 * np.pi * 0.5 * t))
    bgm = np.stack([pad_l + shimmer, pad_r + shimmer * 0.9], axis=-1)

    # SFX físico cravado no frame de impacto (sub-drop + transiente metálico suave)
    if t_impacto_s is not None and 0.1 < t_impacto_s < dur_s - 0.2:
        i0 = int(t_impacto_s * SR)
        ln = min(int(0.55 * SR), n - i0)
        st = np.linspace(0.0, ln / SR, ln, dtype=np.float32)
        env = np.exp(-st * 7.5)
        freq = 48.0 + 95.0 * np.exp(-st * 18.0)
        thud = 0.34 * np.sin(2.0 * np.pi * freq * st) * env
        click = 0.14 * np.exp(-st * 55.0) * np.sin(2.0 * np.pi * 620.0 * st)
        sfx = (thud + click)[:, None]
        bgm[i0:i0 + ln] += sfx

    # Whoosh espacial sutil no início da órbita
    if t_orbita_s is not None and 0.1 < t_orbita_s < dur_s - 0.3:
        i0 = max(0, int((t_orbita_s - 0.08) * SR))
        ln = min(int(0.48 * SR), n - i0)
        st = np.linspace(0.0, 1.0, ln, dtype=np.float32)
        w_env = np.sin(np.pi * st) ** 2
        rng = np.random.default_rng(77)
        sw = (rng.normal(0, 0.055, ln).astype(np.float32) + 0.05 * np.sin(2 * np.pi * (160 + 260 * st) * st)) * w_env
        bgm[i0:i0 + ln, 0] += sw * 0.8
        bgm[i0:i0 + ln, 1] += sw * 1.0

    fi, fo = min(int(0.25 * SR), n // 5), min(int(0.65 * SR), n // 4)
    bgm[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)[:, None]
    bgm[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)[:, None]
    return bgm


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--texto", required=True, help="Texto falado da narração")
    ap.add_argument("--saida-dir", required=True, help="Pasta onde salvar mix_master.wav e palavras.json")
    ap.add_argument("--voz", default="pt-BR-AntonioNeural")
    ap.add_argument("--rate", default="+8%")
    ap.add_argument("--alvo-s", type=float, default=10.0, help="Duração mínima/alvo do áudio final em segundos")
    ap.add_argument("--lead-in", type=float, default=0.22, help="Respiro inicial antes da primeira palavra (s)")
    ap.add_argument("--cue-impacto", default="impacto", help="Palavra que aciona SFX de impacto físico")
    ap.add_argument("--cue-orbita", default="orbita", help="Palavra que aciona whoosh sutil de órbita")
    args = ap.parse_args()

    os.makedirs(args.saida_dir, exist_ok=True)
    mp3_raw = os.path.join(args.saida_dir, "_voz_raw.mp3")
    wav_raw = os.path.join(args.saida_dir, "_voz_raw.wav")

    pals_raw = asyncio.run(sintetizar_com_palavras(args.texto, mp3_raw, args.voz, args.rate))
    subprocess.run(
        ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", mp3_raw, "-ar", str(SR), "-ac", "2", wav_raw],
        check=True,
    )
    _, data = wavfile.read(wav_raw)
    arr = data.astype(np.float32) / 32768.0
    for tmp in (mp3_raw, wav_raw):
        if os.path.exists(tmp):
            os.remove(tmp)

    arr_tight, pals_tight = enxugar_silencios_e_remapear(arr, pals_raw)
    lead_samples = int(round(args.lead_in * SR))
    dur_fala_total = args.lead_in + len(arr_tight) / SR + 0.35
    dur_final = max(args.alvo_s, round(dur_fala_total, 2))

    palavras_finais = []
    for p in pals_tight:
        ini = round(p["ini"] + args.lead_in, 3)
        fim = round(p["fim"] + args.lead_in, 3)
        palavras_finais.append({
            "w": p["w"],
            "ini": ini,
            "fim": fim,
            "frame_ini_60": int(round(ini * 60)),
            "frame_fim_60": int(round(fim * 60)),
        })

    def achar_cue(termo: str) -> float | None:
        import unicodedata
        norm = lambda s: "".join(c for c in unicodedata.normalize("NFD", s.lower()) if unicodedata.category(c) != "Mn" and c.isalnum())
        q = norm(termo)
        for p in palavras_finais:
            if norm(p["w"]).startswith(q):
                return p["ini"]
        return None

    t_imp = achar_cue(args.cue_impacto)
    t_orb = achar_cue(args.cue_orbita)

    n_total = int(round(dur_final * SR))
    bgm = gerar_ambiente_e_sfx(dur_final, t_imp, t_orb)
    mix = bgm.copy()
    i1 = min(n_total, lead_samples + len(arr_tight))
    seg_len = i1 - lead_samples
    if seg_len > 0:
        mix[lead_samples:i1] *= 0.44
        mix[lead_samples:i1] += arr_tight[:seg_len] * 1.15

    mix_pre = os.path.join(args.saida_dir, "_mix_pre.wav")
    mix_out = os.path.join(args.saida_dir, "mix_master.wav")
    mx = np.max(np.abs(mix)) + 1e-8
    wavfile.write(mix_pre, SR, np.clip(mix / mx * 0.86 * 32767.0, -32768, 32767).astype(np.int16))
    subprocess.run(
        [
            "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", mix_pre,
            "-af", "loudnorm=I=-16:TP=-1.8:LRA=8", "-ar", str(SR), "-ac", "2", mix_out,
        ],
        check=True,
    )
    if os.path.exists(mix_pre):
        os.remove(mix_pre)

    meta = {
        "duracao_s": dur_final,
        "fps_base": 60,
        "texto": args.texto,
        "palavras": palavras_finais,
    }
    pal_json = os.path.join(args.saida_dir, "palavras.json")
    with open(pal_json, "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)

    print(json.dumps({
        "audio_wav": mix_out,
        "palavras_json": pal_json,
        "duracao_s": dur_final,
        "total_palavras": len(palavras_finais),
        "cue_impacto_s": t_imp,
        "cue_orbita_s": t_orb,
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
