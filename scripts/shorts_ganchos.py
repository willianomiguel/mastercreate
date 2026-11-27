"""Extrator Automático de Shorts 9:16 + Matriz de Ganchos A/B (MASTER CREATE).

Absorve e automatiza em Python + FFmpeg (NVENC) duas ferramentas táticas:
1. `extrair-shorts` — Pontua momentos de um episódio/vídeo bruto (rubrica 0–15, Standalone Test,
   diversidade de 3 ganchos/blocos, corte no respiro) e exporta Shorts 9:16 (1080x1920) respeitando
   a Safe Zone vertical (topo 12% = 230px, base 20% = 1536px, lados 6% = 65px) + legenda curta
   (<= 6 palavras, <= 32 chars, zero palavra órfã).
2. `variantes-gancho` — Valida a Matriz "N Ganchos (0–3s) × 1 Corpo" (pergunta, número quebrado,
   contrariano, antes/depois, resultado-primeiro) e costura variantes MP4 em segundos trocando
   apenas a abertura [0, corte_s] sem re-renderizar o corpo do vídeo.
"""
import argparse
import json
import os
import re
import subprocess
import sys

from _comum import duracao_s

ABERTURA_DEPENDENTE_RX = re.compile(
    r'^\s*(e|mas|ent[aã]o|por[eé]m|contudo|todavia|a[ií]|s[oó]\s+que|por\s+isso|'
    r'al[eé]m\s+disso|outro\s+ponto|como\s+eu\s+disse|como\s+vimos|como\s+falamos|'
    r'lembra\s+d[aoe]|nessa\s+hora|nesse\s+caso|isso\s+|essa\s+[eé]|esse\s+[eé]|n[uú]mero\s+(dois|tr[eê]s|quatro))\b',
    re.I,
)

MULETAS_INTRO_RX = re.compile(
    r'\b(neste\s+v[ií]deo|nesse\s+v[ií]deo|no\s+v[ií]deo\s+de\s+hoje|hoje\s+vamos|'
    r'ol[aá]\s+pessoal|fala\s+galera|seja\s+bem[- ]vindo|antes\s+de\s+come[cç]ar)\b',
    re.I,
)

CAUDA_FRACA_RX = re.compile(r'\b(n[eé]|sabe|entende|tipo\s+assim|digamos\s+assim)[.!?]*\s*$', re.I)

NUMEROS_EXTENSO_RX = re.compile(
    r'\b(\d+|dois|duas|tr[eê]s|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|quinze|'
    r'vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa|cem|cento|'
    r'duzentos|trezentos|quatrocentos|quinhentos|mil|milh[aã]o|milh[oõ]es|bilh[aã]o|bilh[oõ]es|'
    r'por\s+cento|quil[oô]metros|metros|segundos|graus|toneladas|quilos|vezes)\b',
    re.I,
)

TENSAO_RX = re.compile(
    r'(\?|!|\bs[oó]\s+que\b|\bo\s+problema\b|\bimposs[ií]vel\b|\bexplode\b|\bnunca\b|'
    r'\bcontra\b|\blimite\b|\bcolapso\b|\bsegredo\b|\bpare\s+de\b|\berro\b|\babsurdo\b|'
    r'\bbrutal\b|\bpior\b|\bningu[eé]m\b|\bexatamente\b)',
    re.I,
)


def _tem_nvenc() -> bool:
    r = subprocess.run(
        ['ffmpeg', '-hide_banner', '-encoders'],
        capture_output=True, text=True, encoding='utf-8', errors='replace',
    )
    return 'h264_nvenc' in (r.stdout or '')


def carrega_palavras_flex(caminho_palavras: str | None, caminho_ep: str | None = None) -> list[dict]:
    """Carrega lista [{w, ini, fim}] de palavras.json ou reconstrói de episodio_resolvido.json."""
    if caminho_palavras and os.path.exists(caminho_palavras):
        raw = json.load(open(caminho_palavras, encoding='utf-8'))
        out = []
        for p in raw:
            ini = float(p.get('ini', p.get('i', 0.0)))
            fim = float(p.get('fim', p.get('f', ini + 0.15)))
            out.append({'w': str(p.get('w', '')).strip(), 'ini': ini, 'fim': fim})
        return [x for x in out if x['w']]

    if caminho_ep and os.path.exists(caminho_ep):
        doc = json.load(open(caminho_ep, encoding='utf-8'))
        cenas = doc.get('cenas', []) if isinstance(doc, dict) else doc
        out = []
        cursor = 0.0
        for c in cenas:
            ini_c = float(c.get('ini', cursor))
            if isinstance(c.get('palavras'), list) and c['palavras']:
                for p in c['palavras']:
                    pi = float(p.get('ini', p.get('i', 0.0)))
                    pf = float(p.get('fim', p.get('f', pi + 0.15)))
                    # Em episodio_resolvido.json os tempos de palavras podem ser relativos à cena ou globais
                    off = ini_c if (pi < ini_c and ini_c > 0.5 and pf <= (float(c.get('fim', ini_c + 10)) - ini_c + 0.5)) else 0.0
                    out.append({'w': str(p.get('w', '')).strip(), 'ini': round(pi + off, 3), 'fim': round(pf + off, 3)})
                cursor = float(c.get('fim', out[-1]['fim']))
            elif c.get('fala'):
                toks = str(c['fala']).split()
                dur_c = float(c.get('fim', ini_c + max(2.0, len(toks) / 2.9))) - ini_c
                passo = dur_c / max(1, len(toks))
                for idx_t, tk in enumerate(toks):
                    t0 = ini_c + idx_t * passo
                    out.append({'w': tk, 'ini': round(t0, 3), 'fim': round(t0 + passo * 0.9, 3)})
                cursor = ini_c + dur_c
        return [x for x in out if x['w']]

    raise FileNotFoundError('Informe --palavras <palavras.json> ou --episodio <episodio.json>.')


def segmenta_sentencas(palavras: list[dict]) -> list[dict]:
    """Agrupa palavras em sentenças usando pontuação terminal ou pausa >= 0.42s."""
    sents = []
    buf = []
    for idx, p in enumerate(palavras):
        buf.append(p)
        prox = palavras[idx + 1] if idx + 1 < len(palavras) else None
        gap_pos = (prox['ini'] - p['fim']) if prox else 1.0
        fim_pont = p['w'].endswith(('.', '?', '!'))
        if fim_pont or gap_pos >= 0.42 or len(buf) >= 28:
            ant = sents[-1] if sents else None
            gap_ant = (buf[0]['ini'] - ant['fim']) if ant else 0.5
            sents.append({
                'ini': buf[0]['ini'],
                'fim': buf[-1]['fim'],
                'gap_antes': round(max(0.0, gap_ant), 3),
                'gap_depois': round(max(0.0, gap_pos), 3),
                'texto': ' '.join(x['w'] for x in buf),
                'palavras': list(buf),
            })
            buf = []
    if buf:
        ant = sents[-1] if sents else None
        gap_ant = (buf[0]['ini'] - ant['fim']) if ant else 0.5
        sents.append({
            'ini': buf[0]['ini'],
            'fim': buf[-1]['fim'],
            'gap_antes': round(max(0.0, gap_ant), 3),
            'gap_depois': 0.5,
            'texto': ' '.join(x['w'] for x in buf),
            'palavras': list(buf),
        })
    return sents


def classifica_gancho(frase_inicial: str) -> str:
    s = frase_inicial.strip()
    sl = s.lower()
    if '?' in s or re.match(r'^(por\s+que|como|qual|o\s+que|quando|quem)\b', sl):
        return 'pergunta'
    if re.search(r'\b(pare\s+de|nunca|ningu[eé]m|mentira|errado|ao\s+contr[aá]rio|mito)\b', sl):
        return 'contrariano'
    if re.search(r'\b(em\s+mil\s+novecentos|em\s+dois\s+mil|no\s+dia|quando\s+um|quando\s+uma)\b', sl):
        return 'historia_cena'
    if NUMEROS_EXTENSO_RX.search(sl):
        return 'numero_prova'
    return 'afirmacao_direta'


def testa_autossuficiente(frase_inicial: str, texto_completo: str) -> tuple[bool, list[str]]:
    motivos = []
    if ABERTURA_DEPENDENTE_RX.search(frase_inicial):
        motivos.append('abre com conector/pronome sem referente interno ("E...", "Mas...", "Isso...", "Como vimos...")')
    if MULETAS_INTRO_RX.search(frase_inicial):
        motivos.append('abre com saudação/muleta ("neste vídeo", "hoje vamos", "olá")')
    if CAUDA_FRACA_RX.search(texto_completo):
        motivos.append('termina em muleta fraca ("né", "sabe", "entende") em vez de fechar na tese')
    return len(motivos) == 0, motivos


def pontua_candidato(sents_fatia: list[dict], min_s: float, max_s: float) -> dict:
    ini = sents_fatia[0]['ini']
    fim = sents_fatia[-1]['fim']
    dur = round(fim - ini, 2)
    primeira = sents_fatia[0]['texto']
    texto_total = ' '.join(s['texto'] for s in sents_fatia)
    pals = [p for s in sents_fatia for p in s['palavras']]

    ok_auto, motivos_auto = testa_autossuficiente(primeira, texto_total)
    n_pal_abertura = len(primeira.split())
    if not ok_auto:
        n_auto = 0
    elif n_pal_abertura <= 16:
        n_auto = 3
    elif n_pal_abertura <= 24:
        n_auto = 2
    else:
        n_auto = 1

    qtd_esp = len(NUMEROS_EXTENSO_RX.findall(texto_total))
    n_esp = 3 if qtd_esp >= 3 else (2 if qtd_esp >= 1 else 0)

    qtd_tens = len(TENSAO_RX.findall(texto_total))
    n_tens = 3 if qtd_tens >= 3 else (2 if qtd_tens >= 2 else (1 if qtd_tens == 1 else 0))

    centro_min = min_s + (max_s - min_s) * 0.18
    centro_max = max_s - (max_s - min_s) * 0.12
    if centro_min <= dur <= centro_max:
        n_dur = 3
    elif min_s <= dur <= max_s:
        n_dur = 2
    else:
        n_dur = 1

    g_in = sents_fatia[0]['gap_antes']
    g_out = sents_fatia[-1]['gap_depois']
    fim_limpo = sents_fatia[-1]['texto'].rstrip().endswith(('.', '!', '?')) and not CAUDA_FRACA_RX.search(texto_total)
    if g_in >= 0.18 and g_out >= 0.20 and fim_limpo:
        n_io = 3
    elif (g_in >= 0.12 or ini < 0.2) and fim_limpo:
        n_io = 2
    else:
        n_io = 1

    total = n_auto + n_esp + n_tens + n_dur + n_io
    return {
        'ini_fala': round(ini, 3),
        'fim_fala': round(fim, 3),
        'in_corte': round(max(0.0, ini - 0.32), 3),
        'out_corte': round(fim + 0.24, 3),
        'duracao_s': dur,
        'score_15': total,
        'criterios': {
            'autossuficiente': n_auto,
            'especificidade': n_esp,
            'tensao_emocao': n_tens,
            'duracao_ideal': n_dur,
            'respiro_in_out': n_io,
        },
        'autossuficiente_ok': ok_auto,
        'avisos_standalone': motivos_auto,
        'tipo_gancho': classifica_gancho(primeira),
        'hook_linha': primeira,
        'texto': texto_total,
        'palavras': pals,
    }


def seleciona_shorts_diversos(
    palavras: list[dict],
    qtd: int = 3,
    min_s: float = 18.0,
    max_s: float = 58.0,
    dist_min_s: float | None = None,
    piso_score: int = 11,
) -> list[dict]:
    sents = segmenta_sentencas(palavras)
    if not sents:
        return []

    dur_ep = palavras[-1]['fim'] - palavras[0]['ini']
    # Para episódios curtos (< 90s), adapta janela automaticamente se necessário
    if dur_ep < min_s:
        cands = [pontua_candidato(sents, max(4.0, dur_ep * 0.5), max(15.0, dur_ep + 2.0))]
        return cands[:1]

    cands = []
    n = len(sents)
    for i in range(n):
        for j in range(i, n):
            d = sents[j]['fim'] - sents[i]['ini']
            if d < min_s:
                continue
            if d > max_s:
                break
            cands.append(pontua_candidato(sents[i:j + 1], min_s, max_s))

    if not cands:
        # Fallback: pega fatia mais próxima de min_s
        cands.append(pontua_candidato(sents, min_s, max_s))

    # Prioriza candidatos que passam no Standalone Test e atingem piso >= 11/15
    limpos = [c for c in cands if c['autossuficiente_ok'] and c['score_15'] >= piso_score]
    pool = limpos or [c for c in cands if c['autossuficiente_ok']] or cands

    sep_min = dist_min_s if dist_min_s is not None else min(300.0, max(0.0, (dur_ep - qtd * min_s) / max(1, qtd)))

    escolhidos: list[dict] = []
    tipos_usados: set[str] = set()

    for relax in (1.0, 0.5, 0.0):
        sep_atual = sep_min * relax
        while len(escolhidos) < qtd:
            melhor = None
            melhor_val = -1e9
            for c in pool:
                # Proíbe sobreposição de tempo entre Shorts escolhidos
                sobrepoe = any(not (c['out_corte'] <= e['in_corte'] or c['in_corte'] >= e['out_corte']) for e in escolhidos)
                if sobrepoe:
                    continue
                longe_ok = all(
                    abs(c['ini_fala'] - e['ini_fala']) >= sep_atual
                    for e in escolhidos
                )
                if not longe_ok:
                    continue
                bonus_tipo = 1.6 if c['tipo_gancho'] not in tipos_usados else 0.0
                val = c['score_15'] + bonus_tipo
                if val > melhor_val:
                    melhor_val = val
                    melhor = c
            if melhor is None:
                break
            escolhidos.append(melhor)
            tipos_usados.add(melhor['tipo_gancho'])
        if len(escolhidos) >= qtd:
            break

    escolhidos.sort(key=lambda x: x['in_corte'])
    return escolhidos


def agrupa_legendas_curtas(palavras: list[dict], offset_zero_s: float) -> list[tuple[float, float, str]]:
    """Regras 9:16: <= 6 palavras, <= 32 chars por linha (máx 2 linhas), >= 0.85s, zero palavra órfã."""
    paginas_brutas: list[list[dict]] = []
    buf: list[dict] = []
    for p in palavras:
        pi = max(0.0, p['ini'] - offset_zero_s)
        pf = max(pi + 0.08, p['fim'] - offset_zero_s)
        item = {'w': p['w'], 'i': pi, 'f': pf}
        texto_tent = ' '.join(x['w'] for x in (buf + [item]))
        if buf and (len(buf) >= 6 or len(texto_tent) > 56 or (buf[-1]['w'].endswith(('.', '?', '!')) and len(buf) >= 3)):
            paginas_brutas.append(buf)
            buf = [item]
        else:
            buf.append(item)
    if buf:
        # Evita página final órfã de 1 palavra: absorve na anterior ou puxa 1 palavra da anterior
        if len(buf) == 1 and paginas_brutas:
            if len(paginas_brutas[-1]) < 6:
                paginas_brutas[-1].append(buf[0])
            else:
                emprestada = paginas_brutas[-1].pop()
                paginas_brutas.append([emprestada, buf[0]])
        else:
            paginas_brutas.append(buf)

    saida: list[tuple[float, float, str]] = []
    for idx, pg in enumerate(paginas_brutas):
        t0 = pg[0]['i']
        t1 = pg[-1]['f']
        if t1 - t0 < 0.85:
            prox_ini = paginas_brutas[idx + 1][0]['i'] if idx + 1 < len(paginas_brutas) else (t0 + 0.95)
            t1 = max(t1, min(prox_ini - 0.02, t0 + 0.90))
        pal_txt = [x['w'] for x in pg]
        unido = ' '.join(pal_txt)
        if len(unido) <= 32 or len(pal_txt) <= 2:
            txt_fmt = unido
        else:
            # Quebra equilibrada em 2 linhas sem deixar 1 palavra órfã na 2ª linha
            meio = max(1, min(len(pal_txt) - 2, len(pal_txt) // 2)) if len(pal_txt) >= 4 else (2 if len(pal_txt) == 3 else 1)
            l1 = ' '.join(pal_txt[:meio])
            l2 = ' '.join(pal_txt[meio:])
            txt_fmt = f'{l1}\n{l2}'
        saida.append((round(t0, 3), round(t1, 3), txt_fmt))
    return saida


def salva_srt_e_ass_9x16(blocos: list[tuple[float, float, str]], caminho_srt: str, caminho_ass: str | None = None):
    def fmt_srt(s: float) -> str:
        ms = int(round(max(0.0, s) * 1000))
        hh, r = divmod(ms, 3600000)
        mm, r = divmod(r, 60000)
        ss, mmm = divmod(r, 1000)
        return f'{hh:02d}:{mm:02d}:{ss:02d},{mmm:03d}'

    def fmt_ass(s: float) -> str:
        cs = int(round(max(0.0, s) * 100))
        hh, r = divmod(cs, 360000)
        mm, r = divmod(r, 6000)
        ss, cc = divmod(r, 100)
        return f'{hh}:{mm:02d}:{ss:02d}.{cc:02d}'

    os.makedirs(os.path.dirname(os.path.abspath(caminho_srt)), exist_ok=True)
    open(caminho_srt, 'w', encoding='utf-8').write(
        '\n'.join(f'{i}\n{fmt_srt(t0)} --> {fmt_srt(t1)}\n{txt}\n' for i, (t0, t1, txt) in enumerate(blocos, 1))
    )

    if caminho_ass:
        # PlayRes 1080x1920 com MarginV=420 (mantém legendas acima dos 20% inferiores = y <= 1500 <= 1536 Safe Zone!)
        cab = (
            '[Script Info]\nScriptType: v4.00+\nPlayResX: 1080\nPlayResY: 1920\nWrapStyle: 2\n\n'
            '[V4+ Styles]\n'
            'Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, '
            'Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, '
            'Alignment, MarginL, MarginR, MarginV, Encoding\n'
            'Style: Safe916,Segoe UI,54,&H00FFFFFF,&H0038BDF8,&H00140C06,&H96140C06,-1,0,0,0,100,100,0.5,0,1,4.2,2.0,2,72,72,420,1\n\n'
            '[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n'
        )
        evs = [
            f"Dialogue: 0,{fmt_ass(t0)},{fmt_ass(t1)},Safe916,,0,0,0,,{txt.replace(chr(10), '\\N')}"
            for t0, t1, txt in blocos
        ]
        open(caminho_ass, 'w', encoding='utf-8').write(cab + '\n'.join(evs) + '\n')


def renderiza_short_9x16(
    video_orig: str,
    in_s: float,
    out_s: float,
    saida_mp4: str,
    modo_reframe: str = 'palco',
    caminho_ass: str | None = None,
):
    dur_orig = duracao_s(video_orig)
    t0 = max(0.0, in_s)
    t1 = min(dur_orig, out_s) if dur_orig > 0 else out_s
    dur_clip = max(0.8, t1 - t0)

    os.makedirs(os.path.dirname(os.path.abspath(saida_mp4)), exist_ok=True)
    usa_nvenc = _tem_nvenc()
    vcodec = ['-c:v', 'h264_nvenc', '-preset', 'p4', '-cq', '20'] if usa_nvenc else ['-c:v', 'libx264', '-preset', 'fast', '-crf', '19']

    ass_filtro = ''
    if caminho_ass and os.path.exists(caminho_ass):
        # Escapa caminho Windows para filtro subtitles/ass do FFmpeg
        esc = os.path.abspath(caminho_ass).replace('\\', '/').replace(':', r'\:')
        ass_filtro = f",ass='{esc}'"

    if modo_reframe == 'crop':
        # Crop vertical ancorado na altura de 40% (olhos/centro de ação)
        vf = f"[0:v]crop=ih*9/16:ih:(iw-ih*9/16)/2:0,scale=1080:1920{ass_filtro}[vout]"
    else:
        # Modo 'palco' (padrão ideal p/ 3D Pinhole / diagramas 16:9): preserva 100% do quadro 16:9 no centro da Safe Zone 9:16 sobre fundo ambiente desfocado
        vf = (
            "[0:v]split=2[bg][fg];"
            "[bg]scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,"
            "boxblur=24:3,eq=brightness=-0.24:saturation=0.85[bg2];"
            "[fg]scale=1080:608:force_original_aspect_ratio=decrease,pad=1080:608:(ow-iw)/2:(oh-ih)/2:color=#08111f[fg2];"
            f"[bg2][fg2]overlay=0:630{ass_filtro}[vout]"
        )

    cmd = [
        'ffmpeg', '-y', '-hide_banner', '-loglevel', 'error',
        '-ss', f'{t0:.3f}', '-t', f'{dur_clip:.3f}', '-i', video_orig,
        '-filter_complex', vf,
        '-map', '[vout]', '-map', '0:a?',
        *vcodec, '-pix_fmt', 'yuv420p',
        '-af', 'loudnorm=I=-16:TP=-1.5:LRA=11',
        '-c:a', 'aac', '-b:a', '192k', '-movflags', '+faststart',
        os.path.abspath(saida_mp4),
    ]
    subprocess.run(cmd, check=True)


def cmd_extrair_shorts(a):
    palavras = carrega_palavras_flex(a.palavras, a.episodio)
    escolhidos = seleciona_shorts_diversos(
        palavras,
        qtd=a.qtd,
        min_s=a.min_s,
        max_s=a.max_s,
        dist_min_s=a.dist_min_s,
        piso_score=a.piso_score,
    )

    pasta = os.path.abspath(a.pasta_saida) if a.pasta_saida else None
    if pasta:
        os.makedirs(pasta, exist_ok=True)

    rel_shorts = []
    for idx, ch in enumerate(escolhidos, 1):
        sid = f'short_{idx:02d}'
        blocos_leg = agrupa_legendas_curtas(ch['palavras'], ch['in_corte'])
        arq_srt = os.path.join(pasta, f'{sid}.srt') if pasta else None
        arq_ass = os.path.join(pasta, f'{sid}.ass') if (pasta and a.queimar_legenda) else None
        arq_mp4 = os.path.join(pasta, f'{sid}_9x16.mp4') if (pasta and a.video) else None

        if arq_srt:
            salva_srt_e_ass_9x16(blocos_leg, arq_srt, arq_ass)
        if arq_mp4 and a.video:
            renderiza_short_9x16(
                a.video,
                ch['in_corte'],
                ch['out_corte'],
                arq_mp4,
                modo_reframe=a.modo_reframe,
                caminho_ass=arq_ass,
            )

        rel_shorts.append({
            'id': sid,
            'in_s': ch['in_corte'],
            'out_s': ch['out_corte'],
            'duracao_s': round(ch['out_corte'] - ch['in_corte'], 2),
            'score_15': ch['score_15'],
            'criterios': ch['criterios'],
            'autossuficiente_ok': ch['autossuficiente_ok'],
            'tipo_gancho': ch['tipo_gancho'],
            'hook_linha': ch['hook_linha'],
            'legendas_paginas': len(blocos_leg),
            'srt': arq_srt,
            'mp4_9x16': arq_mp4,
        })

    tipos_distintos = len({s['tipo_gancho'] for s in rel_shorts})
    saida = {
        'passou': len(rel_shorts) > 0 and all(s['autossuficiente_ok'] for s in rel_shorts),
        'shorts_selecionados': len(rel_shorts),
        'tipos_gancho_distintos': tipos_distintos,
        'safe_zone_9x16': {'w': 1080, 'h': 1920, 'top_px': 230, 'bottom_px': 1536, 'sides_px': 65},
        'selects': rel_shorts,
    }
    if pasta:
        open(os.path.join(pasta, 'plano_shorts.json'), 'w', encoding='utf-8').write(
            json.dumps(saida, ensure_ascii=False, indent=2)
        )
    print(json.dumps(saida, ensure_ascii=False, indent=1))


def audita_matriz_ganchos(ganchos: list[dict]) -> dict:
    """Valida a regra '1 eixo por teste: N ganchos (0-3s) × 1 corpo'."""
    avaliados = []
    falhas_g = []
    tipos = set()

    for idx, g in enumerate(ganchos, 1):
        gid = g.get('id', f'H{idx}')
        fala = str(g.get('fala') or g.get('texto_falado') or '').strip()
        tela = str(g.get('texto_tela') or g.get('first_3s_text') or '').strip()
        tipo = g.get('tipo') or classifica_gancho(fala)
        tipos.add(tipo)

        erros_item = []
        pals_fala = fala.split()
        if not fala:
            erros_item.append('fala vazia')
        elif len(pals_fala) > 15:
            erros_item.append(f'fala do gancho longa demais ({len(pals_fala)} palavras > 15; alvo <= 2,5s)')
        if ':' in fala:
            erros_item.append('contém ":" na fala (causa gagueira no TTS)')
        if re.search(r'\b\d+\b', fala):
            erros_item.append('contém algarismos crus na fala (escreva por extenso)')
        ok_st, mot_st = testa_autossuficiente(fala, fala)
        if not ok_st:
            erros_item.extend(mot_st)
        if tela and len(tela.split()) > 8:
            erros_item.append(f'texto_tela acima de 8 palavras ({len(tela.split())} palavras)')

        for e in erros_item:
            falhas_g.append(f'[{gid}] {e}')

        avaliados.append({
            'id': gid,
            'tipo': tipo,
            'palavras_fala': len(pals_fala),
            'duracao_estimada_s': round(len(pals_fala) / 2.9, 2),
            'fala': fala,
            'texto_tela': tela or ' '.join(pals_fala[:6]).upper(),
            'hipotese': g.get('hipotese') or f'Gancho {tipo} eleva retenção dos primeiros 3s sobre o controle',
            'valido': len(erros_item) == 0,
            'erros': erros_item,
        })

    if len(avaliados) >= 3 and len(tipos) < 2:
        falhas_g.append('baixa diversidade: todos os ganchos usam o mesmo tipo retórico (misture pergunta, numero_prova, contrariano, historia_cena)')

    return {
        'passou': len(falhas_g) == 0,
        'qtd_ganchos': len(avaliados),
        'tipos_distintos': sorted(tipos),
        'regra_teste': 'min_amostra >= 1.000 impressoes ou >= 50 conversoes por variante; vencedor >= controle * 1.20',
        'variantes': avaliados,
        'falhas': falhas_g,
    }


def costura_variantes_gancho(video_corpo: str, corte_s: float, ganchos_mp4: list[tuple[str, str]], pasta_saida: str) -> list[str]:
    """Troca apenas os primeiros [0, corte_s] segundos do vídeo-corpo por cada clipe de gancho em segundos."""
    os.makedirs(pasta_saida, exist_ok=True)
    pasta_tmp = os.path.join(pasta_saida, '.ganchos_tmp')
    os.makedirs(pasta_tmp, exist_ok=True)

    # Descobre resolução e fps do corpo para normalizar cada gancho perfeitamente
    pr = subprocess.run(
        ['ffprobe', '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height,r_frame_rate', '-of', 'json', video_corpo],
        capture_output=True, text=True, check=True,
    )
    st = (json.loads(pr.stdout).get('streams') or [{}])[0]
    w, h = int(st.get('width', 1920)), int(st.get('height', 1080))
    r_fr = st.get('r_frame_rate', '30/1')
    num, den = (int(x) for x in r_fr.split('/')) if '/' in r_fr else (int(float(r_fr)), 1)
    fps = max(24, round(num / max(1, den)))

    usa_nvenc = _tem_nvenc()
    vcodec = ['-c:v', 'h264_nvenc', '-preset', 'p4', '-cq', '19'] if usa_nvenc else ['-c:v', 'libx264', '-preset', 'fast', '-crf', '18']

    cauda_mp4 = os.path.join(pasta_tmp, 'corpo_cauda.mp4')
    subprocess.run([
        'ffmpeg', '-y', '-hide_banner', '-loglevel', 'error',
        '-ss', f'{corte_s:.3f}', '-i', video_corpo,
        *vcodec, '-pix_fmt', 'yuv420p', '-r', str(fps),
        '-c:a', 'aac', '-b:a', '192k', '-ar', '48000', '-ac', '2',
        cauda_mp4,
    ], check=True)

    gerados = []
    for gid, arq_g in ganchos_mp4:
        g_norm = os.path.join(pasta_tmp, f'{gid}_norm.mp4')
        subprocess.run([
            'ffmpeg', '-y', '-hide_banner', '-loglevel', 'error',
            '-i', arq_g,
            '-vf', f'scale={w}:{h}:force_original_aspect_ratio=decrease,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:color=#08111f,fps={fps}',
            *vcodec, '-pix_fmt', 'yuv420p',
            '-c:a', 'aac', '-b:a', '192k', '-ar', '48000', '-ac', '2',
            g_norm,
        ], check=True)

        concat_f = os.path.join(pasta_tmp, f'concat_{gid}.txt')
        open(concat_f, 'w', encoding='utf-8').write(
            f"file '{os.path.basename(g_norm)}'\nfile '{os.path.basename(cauda_mp4)}'\n"
        )
        out_v = os.path.join(pasta_saida, f'variante_{gid}.mp4')
        subprocess.run([
            'ffmpeg', '-y', '-hide_banner', '-loglevel', 'error',
            '-f', 'concat', '-safe', '0', '-i', concat_f,
            '-c', 'copy', '-movflags', '+faststart',
            os.path.abspath(out_v),
        ], cwd=pasta_tmp, check=True)
        gerados.append(os.path.abspath(out_v))

    return gerados


def cmd_variantes_gancho(a):
    ganchos_lista = []
    if a.matriz and os.path.exists(a.matriz):
        doc = json.load(open(a.matriz, encoding='utf-8'))
        ganchos_lista = doc.get('ganchos_variantes') or doc.get('variantes') or (doc if isinstance(doc, list) else [])
    elif a.ganchos:
        for idx, txt in enumerate([x.strip() for x in a.ganchos.split('|') if x.strip()], 1):
            ganchos_lista.append({'id': f'H{idx}', 'fala': txt})

    rel = audita_matriz_ganchos(ganchos_lista) if ganchos_lista else {'passou': True, 'qtd_ganchos': 0, 'variantes': [], 'falhas': []}

    arquivos_costurados = []
    if a.video_corpo and a.ganchos_mp4 and a.pasta_saida:
        pares = []
        for idx, item in enumerate([x.strip() for x in a.ganchos_mp4.split(',') if x.strip()], 1):
            if '=' in item:
                gid, pth = item.split('=', 1)
            else:
                gid, pth = f'H{idx}', item
            pares.append((gid.strip(), pth.strip()))
        arquivos_costurados = costura_variantes_gancho(a.video_corpo, a.corte_s, pares, a.pasta_saida)
        rel['arquivos_variantes'] = arquivos_costurados

    print(json.dumps(rel, ensure_ascii=False, indent=1))
    if not rel['passou']:
        sys.exit(1)


def registra_subparsers(sub):
    p_sh = sub.add_parser('extrair-shorts', help='Seleciona os melhores momentos autossuficientes (0-15) e exporta Shorts 9:16 em Safe Zone')
    p_sh.add_argument('--palavras', help='Caminho do palavras.json alinhado à narração')
    p_sh.add_argument('--episodio', help='Alternativa: episodio_resolvido.json ou episodio.json')
    p_sh.add_argument('--video', help='Vídeo 16:9 pronto opcional para já cortar e reenquadrar em 9:16 (1080x1920)')
    p_sh.add_argument('--pasta-saida', help='Pasta onde salvar plano_shorts.json, .srt e os .mp4 9:16')
    p_sh.add_argument('--qtd', type=int, default=3, help='Quantidade de Shorts diversos a extrair (padrão: 3)')
    p_sh.add_argument('--min-s', type=float, default=18.0, help='Duração mínima de cada Short em segundos (padrão: 18)')
    p_sh.add_argument('--max-s', type=float, default=58.0, help='Duração máxima de cada Short em segundos (padrão: 58)')
    p_sh.add_argument('--dist-min-s', type=float, help='Distância mínima em segundos entre inícios de Shorts')
    p_sh.add_argument('--piso-score', type=int, default=11, help='Nota mínima na rubrica 0-15 (padrão: 11)')
    p_sh.add_argument('--modo-reframe', choices=['palco', 'crop'], default='palco', help='palco = preserva quadro 3D/16:9 íntegro sobre fundo 9:16; crop = recorte vertical central')
    p_sh.add_argument('--queimar-legenda', action='store_true', help='Queima legendas curtas (<=6 palavras) acima dos 20%% inferiores da Safe Zone 9:16')
    p_sh.set_defaults(func=cmd_extrair_shorts)

    p_vg = sub.add_parser('variantes-gancho', help='Audita Matriz "N Ganchos (0-3s) × 1 Corpo" e costura variantes MP4 sem re-renderizar o corpo')
    p_vg.add_argument('--matriz', help='JSON contendo ganchos_variantes[] ({id, fala, texto_tela, tipo, hipotese})')
    p_vg.add_argument('--ganchos', help='Alternativa rápida: falas de gancho separadas por "|" para auditar na hora')
    p_vg.add_argument('--video-corpo', help='MP4 completo já renderizado cujo início [0, corte-s] será trocado')
    p_vg.add_argument('--corte-s', type=float, default=4.5, help='Segundo exato onde termina a abertura no vídeo-corpo')
    p_vg.add_argument('--ganchos-mp4', help='Clipes MP4 dos novos ganchos separados por vírgula (ex.: H1=g1.mp4,H2=g2.mp4)')
    p_vg.add_argument('--pasta-saida', help='Pasta onde salvar variante_H1.mp4, variante_H2.mp4...')
    p_vg.set_defaults(func=cmd_variantes_gancho)


def main():
    ap = argparse.ArgumentParser(description='Extrator de Shorts 9:16 e Matriz de Ganchos A/B (MASTER CREATE).')
    sub = ap.add_subparsers(dest='modo', required=True)
    registra_subparsers(sub)
    a = ap.parse_args()
    a.func(a)


if __name__ == '__main__':
    main()
