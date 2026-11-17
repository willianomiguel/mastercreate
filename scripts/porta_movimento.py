"""Porta de Movimento, Fluidez, Transições e Palco Pelado (`porta_movimento.py`).

Portado e adaptado de `sirioberati/showhow` (`motion.py` + `joins.py` + `check.py`) para a MASTER CREATE,
suportando automaticamente vídeos horizontais (16:9 -> 192x108) e verticais (9:16 -> 108x192) a 60 fps.

Detecta defeitos que o `freezedetect`/`blackdetect` comuns deixam passar:
1. Chicote / movimento rápido demais para o olho acompanhar em janela de 0,25s (`speed > max_quarter`).
2. Quase-congelamento (< 1.0) seguido de pulo brusco (> 8.0) no segundo seguinte.
3. Snap / corte seco isolado de 1 frame (`diff > 30` e `> 2.5x` vizinhos) dentro de mundo contínuo ou fora de cortes declarados.
4. Transição espremida: grande mudança em 1s com >= 75% concentrada em apenas 10 frames (em vez de diluída em 40-60 frames).
5. Palco pelado na transição: faixa central da tela lisa (`std < 2.0`) por > 2 frames quando uma cena some antes da outra entrar.
6. Troca de cena fora de silêncio (< 0,12s entre frases) ou cena curta demais (< 2,0s) quando `--palavras` traz `cenas[]`.
7. Gera opcionalmente Prancha de Transições JPEG (`--prancha transicoes.jpg`) classificando cada junção em
   `seamless`, `soft`, `dip` ou `CUT`.

Uso:
    python "D:/Desktop/MASTER CREATE/scripts/porta_movimento.py" video.mp4 --mundo-continuo
    python "D:/Desktop/MASTER CREATE/scripts/porta_movimento.py" video.mp4 --palavras palavras.json --prancha revisao/transicoes.jpg
"""
import argparse
import json
import os
import subprocess
import sys

import numpy as np

MAX_QUARTER = 12.0
FREEZE_SEC = 1.0
JUMP_SEC = 8.0
STILL_THRESH = 0.05
STILL_MAX_S = 1.6
CUT_ABS = 26.0
CUT_RATIO = 2.5
PACKED_CHANGE = 62.0
PACKED_RATIO = 0.75
MIN_SILENCE_S = 0.12
MIN_SCENE_S = 2.0


def obter_dimensoes(mp4: str) -> tuple[int, int]:
    out = subprocess.run(
        [
            "ffprobe", "-v", "error", "-select_streams", "v:0",
            "-show_entries", "stream=width,height", "-of", "csv=p=0:s=x", mp4,
        ],
        capture_output=True, text=True, check=True,
    ).stdout.strip()
    partes = out.split("x")
    return int(partes[0]), int(partes[1])


def extrair_frames_cinza_60fps(mp4: str) -> tuple[np.ndarray, int, int]:
    vw, vh = obter_dimensoes(mp4)
    if vw >= vh:
        w, h = 192, 108
    else:
        w, h = 108, 192
    cmd = [
        "ffmpeg", "-v", "error", "-i", mp4,
        "-vf", f"fps=60,scale={w}:{h}:flags=area,format=gray",
        "-f", "rawvideo", "-",
    ]
    raw = subprocess.run(cmd, capture_output=True, check=True, stdin=subprocess.DEVNULL).stdout
    frames = np.frombuffer(raw, np.uint8).reshape(-1, h, w).astype(np.float32)
    return frames, w, h


def carregar_metadados_palavras(caminho_json: str | None, mp4_path: str | None = None) -> tuple[list[dict], list[dict]]:
    palavras: list[dict] = []
    cenas: list[dict] = []
    if caminho_json and os.path.exists(caminho_json):
        dados = json.load(open(caminho_json, encoding="utf-8"))
        if isinstance(dados, list):
            palavras = dados
        else:
            palavras = dados.get("palavras") or dados.get("words") or []
            cenas = dados.get("cenas") or dados.get("scenes") or []

    # Se cenas não veio em palavras.json, tenta descobrir automaticamente na pasta do vídeo
    if not cenas and mp4_path:
        pasta = os.path.dirname(os.path.abspath(mp4_path))
        for cand in (
            os.path.join(pasta, "episodio_resolvido.json"),
            os.path.join(pasta, "episodio.json"),
            os.path.join(pasta, "06-mapa-de-cenas.json"),
            os.path.join(pasta, "cenas.json"),
            os.path.join(os.path.dirname(pasta), "06-mapa-de-cenas.json"),
            os.path.join(os.path.dirname(pasta), "cenas.json"),
        ):
            if os.path.exists(cand):
                try:
                    d2 = json.load(open(cand, encoding="utf-8"))
                    lista = d2 if isinstance(d2, list) else (d2.get("cenas") or d2.get("scenes") or [])
                    if isinstance(lista, list) and lista:
                        cenas = lista
                        break
                except Exception:
                    pass
    return palavras, cenas


def gerar_prancha_transicoes(mp4: str, juncoes: list[dict], caminho_saida: str, vw: int, vh: int) -> str | None:
    if not juncoes:
        return None
    from PIL import Image, ImageDraw

    offs = [-0.80, -0.30, -0.05, 0.02, 0.25, 0.65]
    tw = 240 if vw >= vh else 160
    th = max(90, int(round(tw * vh / vw)))
    pad_top = 30
    img = Image.new("RGB", (tw * len(offs), (th + pad_top) * len(juncoes)), (14, 18, 28))
    dr = ImageDraw.Draw(img)

    for r, j in enumerate(juncoes):
        y = r * (th + pad_top)
        cor_nota = (255, 95, 95) if j["classificacao"] == "CUT" else (110, 235, 165)
        titulo = (
            f"{j['de']} -> {j['para']} @ {j['t_s']:.2f}s | "
            f"salto={j['salto']:.1f} mov={j['mov_vizinho']:.1f} [{j['classificacao']}]"
        )
        dr.text((8, y + 7), titulo, fill=cor_nota)
        for k, o in enumerate(offs):
            ts = max(0.0, j["t_s"] + o)
            raw = subprocess.run(
                [
                    "ffmpeg", "-loglevel", "error", "-ss", f"{ts:.3f}", "-i", mp4,
                    "-frames:v", "1", "-vf", f"scale={tw}:{th}",
                    "-f", "rawvideo", "-pix_fmt", "rgb24", "-",
                ],
                capture_output=True, stdin=subprocess.DEVNULL,
            ).stdout
            if len(raw) == tw * th * 3:
                quadro = Image.frombytes("RGB", (tw, th), raw)
                img.paste(quadro, (k * tw, y + pad_top))
            dr.rectangle((k * tw + 3, y + pad_top + th - 19, k * tw + 56, y + pad_top + th - 3), fill=(8, 12, 20))
            dr.text((k * tw + 6, y + pad_top + th - 17), f"{o:+.2f}s", fill=(235, 242, 255))

    os.makedirs(os.path.dirname(os.path.abspath(caminho_saida)), exist_ok=True)
    img.save(caminho_saida, quality=88)
    return caminho_saida


def analisar_movimento(
    mp4: str,
    caminho_palavras: str | None = None,
    mundo_continuo: bool = False,
    cortes_manuais: list[float] | None = None,
    max_quarter: float = MAX_QUARTER,
    prancha_saida: str | None = None,
) -> dict:
    frames, w, h = extrair_frames_cinza_60fps(mp4)
    vw, vh = obter_dimensoes(mp4)
    if len(frames) < 4:
        return {"passou": False, "falhas": ["vídeo curto demais (< 4 frames) para medir movimento"]}

    diff = np.abs(np.diff(frames, axis=0)).mean(axis=(1, 2))
    # Se fonte original for 30 fps lida a 60 fps, suaviza pares duplicados
    if np.mean(diff[1::2] < 1e-6) > 0.9 or np.mean(diff[0::2] < 1e-6) > 0.9:
        diff = np.convolve(diff, [0.5, 0.5], mode="same")

    dur_s = len(frames) / 60.0
    palavras, cenas = carregar_metadados_palavras(caminho_palavras, mp4)
    falhas: list[str] = []
    avisos: list[str] = []

    # Determina tempos de troca de cena
    trocas_info: list[tuple[str, str, float, bool]] = []  # (de, para, t_s, eh_continua)
    if cenas and len(cenas) >= 2:
        for prev, nxt in zip(cenas, cenas[1:]):
            id_a = str(prev.get("id", "cena_a"))
            id_b = str(nxt.get("id", "cena_b"))
            if "ini" in nxt:
                t_corte = float(nxt["ini"])
            elif "firstWord" in nxt and palavras:
                fw = int(nxt["firstWord"])
                t_ant = float(palavras[max(0, fw - 1)].get("fim", palavras[max(0, fw - 1)].get("e", 0.0)))
                t_prox = float(palavras[fw].get("ini", palavras[fw].get("t", t_ant)))
                t_corte = 0.5 * (t_ant + t_prox)
            else:
                continue
            tr_nome = str(prev.get("transicao", "")).lower()
            continua = mundo_continuo or bool(prev.get("continuo") or prev.get("keep")) or tr_nome in ("continua", "sem_corte")
            trocas_info.append((id_a, id_b, t_corte, continua))

            # Checa duração mínima de leitura da cena
            if "ini" in prev and "fim" in prev:
                dc = float(prev["fim"]) - float(prev["ini"])
                if dc < MIN_SCENE_S:
                    falhas.append(f"cena '{id_a}' dura apenas {dc:.2f}s (mínimo {MIN_SCENE_S:.1f}s para leitura)")

        # Checa se a troca de cena ocorre em silêncio real da locução
        if palavras:
            for id_a, id_b, t_corte, _ in trocas_info:
                pals_antes = [p for p in palavras if float(p.get("ini", p.get("t", 0))) < t_corte]
                pals_depois = [p for p in palavras if float(p.get("ini", p.get("t", 0))) >= t_corte]
                if pals_antes and pals_depois:
                    fim_ant = float(pals_antes[-1].get("fim", pals_antes[-1].get("e", 0)))
                    ini_prox = float(pals_depois[0].get("ini", pals_depois[0].get("t", 0)))
                    gap = ini_prox - fim_ant
                    if gap < MIN_SILENCE_S:
                        avisos.append(
                            f"troca '{id_a}' -> '{id_b}' em {t_corte:.2f}s tem respiro vocal curto ({gap:.2f}s < {MIN_SILENCE_S:.2f}s)"
                        )

    if cortes_manuais:
        for idx, tc in enumerate(cortes_manuais):
            trocas_info.append((f"p{idx+1}", f"p{idx+2}", float(tc), mundo_continuo))

    # Se não é mundo contínuo e nenhum mapa de cenas foi encontrado (MP4 avulso), infere cortes/wipes de cena para não falso-positivar
    abs_delta = np.abs(np.diff(frames, axis=0))
    diff_p90 = np.percentile(abs_delta, 90, axis=(1, 2))
    if not mundo_continuo and not trocas_info:
        ult_corte_inf = -99.0
        for k in range(6, len(diff) - 6):
            tk = (k + 1) / 60.0
            if diff[k] > 14.0 and (tk - ult_corte_inf) > 1.2:
                ult_corte_inf = tk
                trocas_info.append((f"c{len(trocas_info)+1}", f"c{len(trocas_info)+2}", tk, False))

    cortes_permitidos = [t for _, _, t, cont in trocas_info if not cont]
    perto_de_corte_permitido = lambda t0, t1: any(t0 < c + 0.45 and t1 > c - 0.45 for c in cortes_permitidos)

    # 1. Velocidade por quarto de segundo (15 frames) e por segundo (60 frames)
    quarters = [float(diff[i:i + 15].mean()) for i in range(0, len(diff), 15)]
    secs = [float(diff[i:i + 60].mean()) for i in range(0, len(diff), 60)]

    for i, m in enumerate(quarters):
        t0 = i * 0.25
        if m > max_quarter and not perto_de_corte_permitido(t0, t0 + 0.25):
            falhas.append(f"{t0:.2f}-{t0 + 0.25:.2f}s: movimento/chicote rápido demais ({m:.1f} > limite {max_quarter:.1f})")

    # 2. Quase-congelamento seguido de pulo brusco
    for i in range(len(secs) - 1):
        if secs[i] < FREEZE_SEC and secs[i + 1] > JUMP_SEC and not perto_de_corte_permitido(i, i + 2):
            falhas.append(
                f"{i:.0f}-{i + 2:.0f}s: quase-parada ({secs[i]:.2f}) seguida de pulo brusco ({secs[i + 1]:.1f})"
            )

    # 3. Snap / corte seco isolado de 1 frame (usa tanto média global quanto P90 espacial p/ fundos escuros 16:9!)
    snaps = []
    for k in range(1, len(diff) - 1):
        tk = (k + 1) / 60.0
        viz = max(float(diff[k - 1]), float(diff[k + 1]), 0.45)
        viz_p90 = max(float(diff_p90[k - 1]), float(diff_p90[k + 1]), 1.5)
        eh_cut_global = (diff[k] > CUT_ABS and diff[k] > CUT_RATIO * max(viz, 1.0)) or (diff[k] > 8.5 and diff[k] > 5.5 * viz)
        eh_cut_p90 = diff_p90[k] > 28.0 and diff_p90[k] > 3.2 * viz_p90
        if eh_cut_global or eh_cut_p90:
            if mundo_continuo or not perto_de_corte_permitido(tk - 0.08, tk + 0.08):
                snaps.append({"t_s": round(tk, 3), "salto": round(float(diff[k]), 2), "salto_p90": round(float(diff_p90[k]), 1), "vizinho": round(viz, 2)})
                msg_snap = f"{tk:.2f}s: corte seco / snap de 1 frame (salto médio {diff[k]:.1f}, P90 {diff_p90[k]:.1f} vs vizinhos {diff[k-1]:.1f}, {diff[k+1]:.1f})"
                if mundo_continuo:
                    falhas.append(msg_snap)
                else:
                    avisos.append(msg_snap)

    # 4. Transição espremida (muita mudança concentrada em <= 10 frames dentro de 1s)
    ultimo_pack = -999
    gap_fn = lambda a_, b_: float(np.percentile(np.abs(frames[a_] - frames[b_]), 92))
    for i in range(60, len(frames), 6):
        t_ini, t_fim = (i - 60) / 60.0, i / 60.0
        if perto_de_corte_permitido(t_ini, t_fim):
            continue
        d60 = gap_fn(i, i - 60)
        if d60 < (35.0 if mundo_continuo else PACKED_CHANGE):
            continue
        d10 = max(gap_fn(j, j - 10) for j in range(i - 50, i + 1, 2))
        if d10 >= PACKED_RATIO * d60 and (i - ultimo_pack) > 60:
            ultimo_pack = i
            falhas.append(
                f"{t_ini:.2f}-{t_fim:.2f}s: transição espremida ({d10 / d60:.0%} da mudança em só 10 frames; dilua em 35-60 frames)"
            )

    # 5. Parada absoluta prolongada (> STILL_MAX_S, exceto cauda final)
    run_parado = 0
    for i, d in enumerate(diff):
        run_parado = run_parado + 1 if d < STILL_THRESH else 0
        if run_parado == int(STILL_MAX_S * 60) + 1 and i < len(diff) - 15:
            t_par = (i - run_parado + 1) / 60.0
            falhas.append(f"{t_par:.2f}s: imagem 100% imóvel por mais de {STILL_MAX_S:.1f}s")

    # 6. Palco pelado e classificação de junções (joins.py)
    faixa_miolo = frames[:, int(h * 0.22):int(h * 0.78), int(w * 0.18):int(w * 0.82)]
    juncoes_relatorio = []
    pontos_inspecao = list(trocas_info)
    if not pontos_inspecao and snaps:
        for idx, sn in enumerate(snaps[:8]):
            pontos_inspecao.append((f"antes_{idx+1}", f"depois_{idx+1}", sn["t_s"], mundo_continuo))

    for id_a, id_b, tc, continua in pontos_inspecao:
        c = int(round(tc * 60))
        lo_w, hi_w = max(1, c - 15), min(len(diff), c + 16)
        lo_a, hi_a = max(1, c - 45), min(len(diff), c + 46)
        janela = diff[lo_w:hi_w]
        redor = np.sort(diff[lo_a:hi_a])
        salto = float(janela.max()) if len(janela) else 0.0
        mov = float(redor[len(redor) // 2]) if len(redor) else 0.0
        brilho_max = float(frames[max(0, c - 15):min(len(frames), c + 16)].mean(axis=(1, 2)).max())

        if salto < mov + 3.0:
            nota = "seamless"
        elif salto < 3.0 * mov + 6.0:
            nota = "soft"
        elif brilho_max > 205.0 and salto < 40.0:
            nota = "white_dip"
        else:
            nota = "CUT"

        # Checa palco pelado na janela +-0.35s (estrito >3f em handover contínuo; >18f em wipe escuro comum)
        lo_b, hi_b = max(0, c - 21), min(len(faixa_miolo), c + 22)
        pelados = [k for k in range(lo_b, hi_b) if float(faixa_miolo[k].std()) < 2.0]
        seq_pelado = 0
        if pelados:
            grupos = np.split(pelados, np.where(np.diff(pelados) != 1)[0] + 1)
            seq_pelado = max(len(g) for g in grupos)
        limite_pelado = 3 if continua else 18
        if seq_pelado > limite_pelado:
            falhas.append(
                f"transição '{id_a}' -> '{id_b}' em {tc:.2f}s deixou palco vazio por {seq_pelado} frames (std < 2.0)"
            )
        if continua and nota == "CUT":
            msg_j = f"junção '{id_a}' -> '{id_b}' em {tc:.2f}s quebrou continuidade (CUT: salto {salto:.1f}, mov {mov:.1f})"
            if not any(msg_j in f for f in falhas):
                falhas.append(msg_j)

        juncoes_relatorio.append({
            "de": id_a,
            "para": id_b,
            "t_s": round(tc, 2),
            "salto": round(salto, 2),
            "mov_vizinho": round(mov, 2),
            "frames_palco_vazio": int(seq_pelado),
            "classificacao": nota,
        })

    prancha_gerada = None
    if prancha_saida and juncoes_relatorio:
        prancha_gerada = gerar_prancha_transicoes(mp4, juncoes_relatorio, prancha_saida, vw, vh)

    return {
        "duracao_s": round(dur_s, 2),
        "resolucao_analise": f"{w}x{h}@60fps",
        "pico_025s": round(max(quarters, default=0.0), 2),
        "media_movimento": round(float(diff.mean()), 2),
        "snaps_detectados": len(snaps),
        "juncoes": juncoes_relatorio,
        "prancha_transicoes": prancha_gerada,
        "avisos": avisos,
        "passou": len(falhas) == 0,
        "falhas": falhas,
    }


def main():
    ap = argparse.ArgumentParser(description="Audita fluidez visual, excesso de velocidade, snaps e junções de cena.")
    ap.add_argument("video", help="Caminho do arquivo .mp4")
    ap.add_argument("--palavras", help="Caminho opcional de palavras.json (com palavras e/ou cenas)")
    ap.add_argument("--mundo-continuo", action="store_true", help="Exige zero cortes secos do início ao fim (handover contínuo)")
    ap.add_argument("--cortes", help="Tempos de cortes intencionais em segundos separados por vírgula (ex: 3.5,7.2)")
    ap.add_argument("--max-quarter", type=float, default=MAX_QUARTER, help="Velocidade máxima em 0,25s (padrão 12.0)")
    ap.add_argument("--prancha", help="Salva prancha JPEG das transições/cortes (ex: revisao/transicoes.jpg)")
    args = ap.parse_args()

    cortes = [float(x) for x in args.cortes.split(",") if x.strip()] if args.cortes else None
    res = analisar_movimento(
        args.video,
        caminho_palavras=args.palavras,
        mundo_continuo=args.mundo_continuo,
        cortes_manuais=cortes,
        max_quarter=args.max_quarter,
        prancha_saida=args.prancha,
    )
    print(json.dumps(res, ensure_ascii=False, indent=2))
    sys.exit(0 if res["passou"] else 1)


if __name__ == "__main__":
    main()
