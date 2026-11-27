"""Porta automática de mídia, cenas e âncoras (Etapas 6, 7 e 8 — roda ANTES do render).

Pega exatamente os bugs que estragam fotos e cenas na hora do run:
1. Arquivo de imagem/vídeo ausente, vazio (0 bytes), corrompido ou com extensão trocada (bg_ pedindo .png / ob_ pedindo .jpg).
2. Duplicatas por hash MD5 (quando gerador em paralelo troca ou repete imagens).
3. Recorte bugado em PNG de objeto (`ob_*.png`): detecta "quadrado branco/cinza esquecido na borda" ou objeto furado/vazio (>96% transparente).
4. Palavra-âncora fora da própria cena (que fazia foto/número nunca aparecer na cena e disparar minutos depois) ou ausente na transcrição.
5. Buracos entre cenas ou cena estourando o teto do estilo (`MAX_DUR_ESTILO`).
6. Opcional (`--gerar-pranchas`): gera pranchas visuais paginadas de no máximo 12 imagens por arquivo (1600px) para a IA conferir no olho sem perder resolução.

Uso:
    python scripts/porta_midia.py --cenas 06-mapa-de-cenas.json --palavras voz/palavras.json --assets video/assets --estilo explicativo
    python scripts/porta_midia.py --cenas cenas.json --palavras palavras.json --assets assets --estilo cartoon --gerar-pranchas revisao/pranchas
"""
import argparse
import hashlib
import json
import math
import os
import re
import subprocess
import sys
import unicodedata

from _comum import duracao_s

MAX_DUR_ESTILO = {
    'explicativo': 15.5,
    'cartoon': 8.2,
}

# Regras anti-duplicata visual: impede sobrepor prop recortado (`ob_*`) em um `bg_*` que já traz o mesmo móvel/veículo desenhado
COLISOES_FUNDO_OBJ = [
    (
        re.compile(r'^bg_(quarto|anatomia|enfermaria|uti)(?!.*vazi)', re.I),
        re.compile(r'^ob_(cama|maca)', re.I),
        'cama/maca recortada sobre fundo que já tem cama/maca desenhada (remova o ob_* ou use palco {cor, oval} / fundo vazio)',
    ),
    (
        re.compile(r'^bg_sala_(?!vazia|aula|reuniao|raio_x)', re.I),
        re.compile(r'^ob_(sofa|poltrona|televisao|tv(?:_|$))', re.I),
        'sofá/TV recortado sobre sala já mobiliada (troque o fundo por bg_sala_vazia ou palco {cor, oval})',
    ),
    (
        re.compile(r'^bg_.*raio_x', re.I),
        re.compile(r'^ob_.*raio_x', re.I),
        'máquina de raio-X recortada sobre sala que já possui aparelho de raio-X ao fundo',
    ),
    (
        re.compile(r'^bg_porto', re.I),
        re.compile(r'^ob_(navio|guindaste|cargueiro|barco)', re.I),
        'navio/guindaste recortado sobre fundo de porto que já tem navios/guindastes (remova o ob_* ou use palco {cor, oval})',
    ),
    (
        re.compile(r'^bg_(pista_cargueiro|aeroporto|hangar)', re.I),
        re.compile(r'^ob_aviao', re.I),
        'avião recortado sobre pista/aeroporto que já tem avião desenhado ao fundo',
    ),
    (
        re.compile(r'^bg_cozinha(?!.*vazi)', re.I),
        re.compile(r'^ob_(geladeira|fogao)', re.I),
        'eletrodoméstico grande recortado sobre cozinha que já o contém ao fundo',
    ),
]


def checa_colisao_fundo_obj(cid, ref_fundo, refs_obj):
    if not ref_fundo or not refs_obj:
        return []
    bf = os.path.splitext(os.path.basename(str(ref_fundo)))[0]
    erros_col = []
    for rx_bg, rx_ob, motivo in COLISOES_FUNDO_OBJ:
        if rx_bg.search(bf):
            for ro in refs_obj:
                bo = os.path.splitext(os.path.basename(str(ro)))[0]
                if rx_ob.search(bo):
                    erros_col.append(f'cena {cid}: duplicata visual "{bf}" + "{bo}" — {motivo}')
    return erros_col


def checa_variedade_cenas(tempos_resolvidos: list, estrito: bool = False) -> tuple[list[str], list[str]]:
    """Variety Audit: impede repetição mecânica de mesmo tipo/câmera em cenas adjacentes e janelas monótonas."""
    falhas_v: list[str] = []
    avisos_v: list[str] = []
    tipadas = [
        (cid, c)
        for cid, _, _, c in tempos_resolvidos
        if c.get('tipo') and c.get('tipo') not in ('tela_final', 'fim')
    ]
    if len(tipadas) < 2:
        return falhas_v, avisos_v

    # 1) Cenas adjacentes: 3+ seguidas do mesmo tipo bloqueia sempre; 2 seguidas com mesma câmera/cor avisa (ou bloqueia em --estrito-variedade)
    run_len = 1
    for i in range(1, len(tipadas)):
        cid_ant, c_ant = tipadas[i - 1]
        cid_atu, c_atu = tipadas[i]
        t_ant, t_atu = str(c_ant.get('tipo')), str(c_atu.get('tipo'))
        if t_atu == t_ant:
            run_len += 1
            cam_ant = c_ant.get('camera') or c_ant.get('preset_camera') or ''
            cam_atu = c_atu.get('camera') or c_atu.get('preset_camera') or ''
            cor_ant = c_ant.get('cor_acento') or ''
            cor_atu = c_atu.get('cor_acento') or ''
            if run_len == 3:
                falhas_v.append(
                    f'variedade/cenas-repetidas: 3+ cenas seguidas com o mesmo tipo "{t_atu}" (até {cid_atu}) — alterne com comparacao_3d, queda_impacto_3d, curva_fisica, globo ou mídia real'
                )
            elif run_len == 2:
                msg_adj = f'variedade/adjacente: cenas seguidas {cid_ant} -> {cid_atu} repetem o tipo "{t_atu}"'
                if (cam_ant and cam_ant == cam_atu) or (cor_ant and cor_ant == cor_atu) or estrito:
                    destino = falhas_v if estrito else avisos_v
                    destino.append(msg_adj + ' sem variar câmera/acento (use presets distintos ou alterne o tipo)')
                else:
                    avisos_v.append(msg_adj)
        else:
            run_len = 1

    # 2) Janela deslizante de 5 cenas: exige pelo menos 3 tipos visuais distintos
    if len(tipadas) >= 5:
        for i in range(0, len(tipadas) - 4):
            janela = tipadas[i:i + 5]
            distintos = {str(c.get('tipo')) for _, c in janela}
            if len(distintos) < 3:
                ids_j = f'{janela[0][0]}..{janela[-1][0]}'
                msg_j = (
                    f'variedade/janela-monotona ({ids_j}): apenas {len(distintos)} tipo(s) visual(is) {sorted(distintos)} em 5 cenas seguidas (mínimo recomendado: 3)'
                )
                if estrito:
                    falhas_v.append(msg_j)
                else:
                    avisos_v.append(msg_j)
                break

    return falhas_v, avisos_v


def norm(s):
    s = unicodedata.normalize('NFD', str(s).lower())
    return re.sub(r'[^a-z0-9]', '', ''.join(c for c in s if unicodedata.category(c) != 'Mn'))


def extrai_tempo_palavra(p):
    ini = p.get('ini', p.get('i', 0.0))
    fim = p.get('fim', p.get('f', ini))
    return float(ini), float(fim), str(p.get('w', ''))


def confere_video_ffprobe(caminho):
    r = subprocess.run(
        ['ffprobe', '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height,duration', '-of', 'json', caminho],
        capture_output=True, text=True,
    )
    if r.returncode != 0:
        return False, 'ffprobe falhou ao abrir o vídeo', 0, 0, 0.0
    try:
        st = (json.loads(r.stdout).get('streams') or [{}])[0]
        w, h = int(st.get('width', 0)), int(st.get('height', 0))
        dur = float(st.get('duration') or 0.0)
        if not dur:
            dur = duracao_s(caminho, padrao=0.0)
        if w < 200 or h < 200:
            return False, f'resolução inválida ({w}x{h})', w, h, dur
        return True, 'ok', w, h, dur
    except Exception as e:  # noqa: BLE001
        return False, f'metadado inválido: {e}', 0, 0, 0.0


def confere_imagem(caminho, esperar_recorte=False):
    try:
        from PIL import Image
    except ImportError:
        ok, msg, w, h, _ = confere_video_ffprobe(caminho)
        return ok, msg, w, h

    try:
        with Image.open(caminho) as im:
            im.verify()
        with Image.open(caminho) as im:
            w, h = im.size
            if w < 120 or h < 120:
                return False, f'imagem minúscula ({w}x{h})', w, h
            if esperar_recorte:
                rgba = im.convert('RGBA')
                px = rgba.load()
                # 1) Cantos opacos ou zero transparência = objeto nunca foi recortado (ou fundo bg_ trocado em ob_)
                cantos_alpha = [px[0, 0][3], px[w - 1, 0][3], px[0, h - 1][3], px[w - 1, h - 1][3]]
                alpha = rgba.getchannel('A')
                hist = alpha.histogram()
                total = max(1, w * h)
                transparentes = sum(hist[:20])
                if sum(1 for ca in cantos_alpha if ca > 200) >= 3 and (transparentes / total) < 0.05:
                    return False, 'objeto sem recorte transparente (cantos opacos / fundo inteiro — provável bg_ trocado ou recorte ignorado)', w, h

                # 2) Borda opaca clara = recorte falhou e deixou "caixa branca/cinza"
                amostras_borda = []
                passo_x = max(1, w // 40)
                passo_y = max(1, h // 40)
                for x in range(0, w, passo_x):
                    amostras_borda.append(px[x, 0])
                    amostras_borda.append(px[x, h - 1])
                for y in range(0, h, passo_y):
                    amostras_borda.append(px[0, y])
                    amostras_borda.append(px[w - 1, y])
                opacos_claros = sum(1 for r, g, b, al in amostras_borda if al > 220 and min(r, g, b) > 205)
                if amostras_borda and (opacos_claros / len(amostras_borda)) > 0.35:
                    return False, 'recorte falhou: borda continua com caixa branca/cinza opaca', w, h

                # 3) Objeto quase 100% transparente = flood-fill vazou e apagou o desenho
                visiveis = sum(hist[40:])
                if (visiveis / total) < 0.03:
                    return False, 'recorte apagou/furou o objeto (< 3% de pixels visíveis)', w, h
            return True, 'ok', w, h
    except Exception as e:  # noqa: BLE001
        return False, f'imagem corrompida ({e})', 0, 0


def acha_palavra_na_janela(palavras_norm, tok, ini_s, fim_s, ocorrencia=1):
    alvo = [norm(x) for x in str(tok).split() if norm(x)]
    if not alvo:
        return None
    achados = 0
    n = len(alvo)
    for k in range(0, len(palavras_norm) - n + 1):
        t0 = palavras_norm[k][0]
        if t0 < ini_s - 0.08:
            continue
        if t0 > fim_s + 0.12:
            break
        if [palavras_norm[k + j][2] for j in range(n)] == alvo:
            achados += 1
            if achados == ocorrencia:
                return t0
    return None


def gera_pranchas(arquivos_img, pasta_saida, por_prancha=12):
    from PIL import Image, ImageDraw, ImageFont

    os.makedirs(pasta_saida, exist_ok=True)
    cols = 4
    cel_w, cel_h = 390, 270
    geradas = []
    try:
        fonte = ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf', 20)
    except Exception:  # noqa: BLE001
        fonte = ImageFont.load_default()

    for idx in range(0, len(arquivos_img), por_prancha):
        lote = arquivos_img[idx:idx + por_prancha]
        linhas = math.ceil(len(lote) / cols)
        folha = Image.new('RGB', (cols * cel_w, linhas * cel_h), '#1c222b')
        draw = ImageDraw.Draw(folha)
        for k, (rotulo, arq) in enumerate(lote):
            x0, y0 = (k % cols) * cel_w, (k // cols) * cel_h
            # Xadrez atrás para enxergar transparência/caixa branca de recorte na hora
            for yy in range(y0 + 30, y0 + cel_h - 6, 16):
                for xx in range(x0 + 6, x0 + cel_w - 6, 16):
                    cor = '#323a46' if ((xx // 16 + yy // 16) % 2 == 0) else '#262d37'
                    draw.rectangle([xx, yy, min(xx + 16, x0 + cel_w - 6), min(yy + 16, y0 + cel_h - 6)], fill=cor)
            with Image.open(arq) as im:
                rgba = im.convert('RGBA')
                rgba.thumbnail((cel_w - 16, cel_h - 40))
                px = x0 + (cel_w - rgba.width) // 2
                py = y0 + 32 + (cel_h - 38 - rgba.height) // 2
                folha.paste(rgba, (px, py), rgba)
            draw.text((x0 + 8, y0 + 5), rotulo[:34], fill='#ffd166', font=fonte)
        nome_p = os.path.join(pasta_saida, f'prancha_{idx // por_prancha + 1:02d}.jpg')
        folha.save(nome_p, quality=90)
        geradas.append(nome_p)
    return geradas


def main():
    ap = argparse.ArgumentParser(description='Porta automática de mídia, variedade de cenas e âncoras.')
    ap.add_argument('--cenas', required=True, help='Mapa de cenas JSON (06-mapa-de-cenas.json, cenas.json ou episodio.json)')
    ap.add_argument('--palavras', help='Arquivo palavras.json alinhado à voz (opcional p/ episodio.json com ini/fim)')
    ap.add_argument('--assets', help='Pasta de mídia/assets do episódio (auto-detecta ao lado de --cenas se omitido)')
    ap.add_argument('--estilo', choices=sorted(MAX_DUR_ESTILO), default='explicativo')
    ap.add_argument('--max-cena', type=float, help='Sobrescreve o teto máximo de segundos por cena')
    ap.add_argument('--estrito-variedade', action='store_true', help='Eleva avisos de repetição de cenas adjacentes/janela para falha bloqueante')
    ap.add_argument('--gerar-pranchas', help='Pasta onde salvar pranchas de até 12 imagens para conferência visual')
    a = ap.parse_args()

    cenas_dir = os.path.dirname(os.path.abspath(a.cenas))
    if not a.assets:
        cand_assets = os.path.join(cenas_dir, 'assets')
        a.assets = cand_assets if os.path.isdir(cand_assets) else cenas_dir

    if not a.palavras:
        for cand_p in (
            os.path.join(cenas_dir, 'palavras.json'),
            os.path.join(cenas_dir, 'voz', 'palavras.json'),
            os.path.join(cenas_dir, 'voz_temp', 'palavras.json'),
        ):
            if os.path.exists(cand_p):
                a.palavras = cand_p
                break

    raw_cenas = json.load(open(a.cenas, encoding='utf-8'))
    cenas = raw_cenas['cenas'] if isinstance(raw_cenas, dict) and 'cenas' in raw_cenas else raw_cenas
    pal_raw = json.load(open(a.palavras, encoding='utf-8')) if (a.palavras and os.path.exists(a.palavras)) else []
    palavras = [(*extrai_tempo_palavra(p)[:2], norm(extrai_tempo_palavra(p)[2])) for p in pal_raw]

    falhas = []
    avisos = []
    midias_vistas = {}
    hashes = {}
    para_prancha = []

    def registra_midia(ref, contexto, tipo_esperado=None):
        # Resolve caminho relativo a assets
        candidatos = [os.path.join(a.assets, ref)]
        if '.' not in os.path.basename(ref):
            if tipo_esperado == 'fundo':
                candidatos = [os.path.join(a.assets, ref + '.jpg'), os.path.join(a.assets, ref + '.mp4')]
            elif tipo_esperado == 'obj':
                candidatos = [os.path.join(a.assets, ref + '.png')]
            else:
                candidatos = [os.path.join(a.assets, ref + ext) for ext in ('.jpg', '.png', '.mp4', '.webp')]

        # Pega erro clássico de prefixo trocado no cartoon (bg_ em obj ou ob_ em fundo)
        base = os.path.basename(ref)
        if tipo_esperado == 'obj' and (base.startswith('bg_') or base.startswith('ilu_')):
            falhas.append(f'{contexto}: imagem de fundo "{ref}" usada como objeto recortado (.png)')
            return
        if tipo_esperado == 'fundo' and base.startswith('ob_'):
            falhas.append(f'{contexto}: objeto "{ref}" usado como fundo de cena (.jpg)')
            return

        arq = next((c for c in candidatos if os.path.exists(c)), None)
        if not arq:
            falhas.append(f'{contexto}: mídia não encontrada em {a.assets}: "{ref}"')
            return
        if os.path.getsize(arq) == 0:
            falhas.append(f'{contexto}: arquivo vazio (0 bytes): {arq}')
            return

        if arq in midias_vistas:
            return
        midias_vistas[arq] = ref

        h = hashlib.md5(open(arq, 'rb').read()).hexdigest()
        if h in hashes and os.path.basename(hashes[h]) != os.path.basename(arq):
            falhas.append(f'mídia duplicada por MD5 (provável troca de arquivo): "{os.path.basename(arq)}" == "{os.path.basename(hashes[h])}"')
        else:
            hashes[h] = arq

        ext = os.path.splitext(arq)[1].lower()
        if ext in ('.mp4', '.webm', '.mov'):
            ok, msg, _, _, _ = confere_video_ffprobe(arq)
            if not ok:
                falhas.append(f'{contexto}: vídeo inválido "{os.path.basename(arq)}": {msg}')
        else:
            recorte = (tipo_esperado == 'obj') or (os.path.basename(arq).startswith('ob_') and ext == '.png')
            ok, msg, _, _ = confere_imagem(arq, esperar_recorte=recorte)
            if not ok:
                falhas.append(f'{contexto}: imagem inválida "{os.path.basename(arq)}": {msg}')
            else:
                para_prancha.append((os.path.basename(arq), arq))

    # Validação de tempos, buracos, durações e âncoras por cena
    max_dur = float(a.max_cena) if a.max_cena is not None else MAX_DUR_ESTILO[a.estilo]
    tempos_resolvidos = []

    if cenas and ('ini' in cenas[0] or 'fala' in cenas[0]):
        # Formato explicativo (06-mapa-de-cenas.json ou episodio.json com ini/fim ou fala)
        falas_map = {}
        arq_falas = os.path.join(os.path.dirname(os.path.abspath(a.palavras)), 'falas.json') if a.palavras else ''
        if arq_falas and os.path.exists(arq_falas):
            for f in json.load(open(arq_falas, encoding='utf-8')):
                falas_map[f['id']] = (float(f['ini']), float(f['fim']))
        else:
            for p in pal_raw:
                fid = p.get('f')
                if fid:
                    pi, pf, _ = extrai_tempo_palavra(p)
                    falas_map[fid] = (min(pi, falas_map.get(fid, (pi, pf))[0]), max(pf, falas_map.get(fid, (pi, pf))[1]))
        fim_voz = max([v[1] for v in falas_map.values()] + ([palavras[-1][1]] if palavras else [0.0]))
        inicios_exp = []
        cursor_est = 0.0
        for idx, c in enumerate(cenas):
            if 'ini' in c:
                inicios_exp.append(float(c['ini']))
                cursor_est = float(c.get('fim', float(c['ini']) + 4.5))
            elif 'fala' in c and c['fala'] in falas_map:
                inicios_exp.append(falas_map[c['fala']][0])
                cursor_est = falas_map[c['fala']][1]
            elif 'fala' in c and isinstance(c['fala'], str) and ' ' in c['fala'].strip():
                # episodio.json declarativo pré-TTS: estima duração pela fala inline (~2.9 palavras/s)
                inicios_exp.append(round(cursor_est, 3))
                dur_est = max(2.0, round(len(c['fala'].split()) / 2.9 + 0.5, 2))
                cursor_est += dur_est
            elif c.get('tipo') == 'tela_final':
                inicios_exp.append(round(max(fim_voz, cursor_est) + 0.6, 3))
            else:
                falhas.append(f'cena {c.get("id", idx)}: fala/início "{c.get("fala")}" não encontrada')
                inicios_exp.append(inicios_exp[-1] if inicios_exp else 0.0)
        fim_ref = max(fim_voz, cursor_est)
        for idx, c in enumerate(cenas):
            cid = c.get('id', f's{idx + 1:02d}')
            ini = inicios_exp[idx]
            fim = float(c.get('fim', inicios_exp[idx + 1] if idx + 1 < len(cenas) else round(fim_ref if cursor_est > fim_voz else fim_voz + 5.6, 2)))
            tempos_resolvidos.append((cid, ini, fim, c))
    else:
        # Formato cartoon (cenas.json ancorado em "de")
        cursor = 0
        inicios = []
        for idx, c in enumerate(cenas):
            cid = c.get('id', f'c{idx + 1}')
            de = c.get('de')
            if de in (None, 0):
                t0 = 0.0 if idx == 0 else (palavras[cursor][0] if palavras else 0.0)
            elif str(de).startswith('@'):
                t0 = float(str(de)[1:])
            else:
                alvo = [norm(x) for x in str(de).split() if norm(x)]
                achou = None
                for k in range(cursor, len(palavras) - len(alvo) + 1):
                    if [palavras[k + j][2] for j in range(len(alvo))] == alvo:
                        achou = k
                        break
                if achou is None:
                    falhas.append(f'cena {cid}: âncora de início "de": {de!r} não encontrada na fala')
                    t0 = palavras[cursor][0] if palavras else 0.0
                else:
                    cursor = achou
                    t0 = max(0.0, palavras[achou][0] - 0.05)
            inicios.append((cid, t0, c))
        dur_total = float(raw_cenas.get('dur', (palavras[-1][1] + 1.0) if palavras else 10.0)) if isinstance(raw_cenas, dict) else ((palavras[-1][1] + 1.0) if palavras else 10.0)
        for idx, (cid, t0, c) in enumerate(inicios):
            t1 = inicios[idx + 1][1] if idx + 1 < len(inicios) else dur_total
            tempos_resolvidos.append((cid, t0, t1, c))

    for idx, (cid, ini, fim, c) in enumerate(tempos_resolvidos):
        dur = round(fim - ini, 3)
        eh_tela_final = cid in ('fim', 'tela_final') or c.get('tipo') == 'tela_final'
        if dur <= 0.15:
            falhas.append(f'cena {cid}: duração zerada/negativa ({dur}s)')
        elif dur < 1.0 and not eh_tela_final:
            falhas.append(f'cena {cid}: cena esmagada ({dur:.2f}s < 1.0s — provável colisão da âncora de início)')
        elif dur > max_dur and not eh_tela_final:
            falhas.append(f'cena {cid}: duração {dur:.1f}s acima do teto do estilo ({max_dur}s)')
        if idx > 0 and not eh_tela_final:
            fim_ant = tempos_resolvidos[idx - 1][2]
            if ini - fim_ant > 0.15:
                falhas.append(f'buraco de {ini - fim_ant:.2f}s entre {tempos_resolvidos[idx - 1][0]} e {cid}')

        # Mídias no formato explicativo
        if c.get('arquivo'):
            registra_midia(c['arquivo'], f'cena {cid}')
            if c.get('tipo') in ('foto', 'video') and not (c.get('credito') or c.get('licenca')):
                falhas.append(f'cena {cid}: mídia real "{c["arquivo"]}" sem crédito/licença registrada')
        for elem in c.get('elementos', []):
            if elem.get('arquivo'):
                registra_midia(elem['arquivo'], f'cena {cid} elem', tipo_esperado=elem.get('tipo_midia'))
            anc = elem.get('em') or elem.get('ancora')
            if palavras and anc and not str(anc).startswith(('~', '@')) and not isinstance(anc, (int, float)):
                tok = re.sub(r'[+-]\d*\.?\d+$', '', str(anc)).strip()
                oc = int(elem.get('ocorrencia', 1))
                if acha_palavra_na_janela(palavras, tok, ini, fim, oc) is None:
                    falhas.append(f'cena {cid} [{ini:.1f}-{fim:.1f}s]: âncora "{tok}" (n={oc}) não existe DENTRO desta cena')

        # Mídias e âncoras no formato cartoon
        fundo = c.get('fundo') or {}
        ref_fundo_cena = fundo.get('img') if isinstance(fundo, dict) else None
        if not ref_fundo_cena and c.get('arquivo'):
            ref_fundo_cena = c.get('arquivo')
        refs_obj_cena = []
        if isinstance(fundo, dict) and fundo.get('img'):
            registra_midia(fundo['img'], f'cena {cid} fundo', tipo_esperado='fundo')
        for elem in c.get('elementos', []):
            if elem.get('arquivo') and os.path.basename(str(elem['arquivo'])).startswith('ob_'):
                refs_obj_cena.append(elem['arquivo'])
        for it in c.get('itens', []):
            if it.get('img'):
                registra_midia(it['img'], f'cena {cid} item {it.get("id", "")}', tipo_esperado='obj')
                refs_obj_cena.append(it['img'])
            for pega in (it.get('segura') or {}).values():
                if isinstance(pega, dict) and pega.get('img'):
                    registra_midia(pega['img'], f'cena {cid} segura', tipo_esperado='obj')
                    refs_obj_cena.append(pega['img'])
            if palavras and 'em' in it and not str(it['em']).startswith(('~', '@')) and not isinstance(it['em'], (int, float)):
                tok = re.sub(r'[+-]\d*\.?\d+$', '', str(it['em'])).strip()
                if acha_palavra_na_janela(palavras, tok, ini, fim) is None:
                    falhas.append(f'cena {cid} [{ini:.1f}-{fim:.1f}s]: item "{it.get("id", it.get("t"))}" ancora em "{tok}", que não ocorre dentro da cena')
        falhas.extend(checa_colisao_fundo_obj(cid, ref_fundo_cena, refs_obj_cena))
        for ac in c.get('acoes', []):
            if palavras and 'em' in ac and not str(ac['em']).startswith(('~', '@')) and not isinstance(ac['em'], (int, float)):
                tok = re.sub(r'[+-]\d*\.?\d+$', '', str(ac['em'])).strip()
                if acha_palavra_na_janela(palavras, tok, ini, fim) is None:
                    falhas.append(f'cena {cid} [{ini:.1f}-{fim:.1f}s]: ação ancora em "{tok}", que não ocorre dentro da cena')

    # Variety Audit: impede monotonia de tipos/câmeras em cenas seguidas
    fv, av = checa_variedade_cenas(tempos_resolvidos, estrito=a.estrito_variedade)
    falhas.extend(fv)
    avisos.extend(av)

    pranchas = []
    if a.gerar_pranchas and para_prancha:
        try:
            pranchas = gera_pranchas(para_prancha, a.gerar_pranchas)
        except Exception as e:  # noqa: BLE001
            avisos.append(f'não foi possível gerar pranchas ({e})')

    rel = {
        'passou': not falhas,
        'estilo': a.estilo,
        'cenas_verificadas': len(tempos_resolvidos),
        'midias_unicas': len(midias_vistas),
        'pranchas_geradas': pranchas,
        'falhas': falhas,
        'avisos': avisos,
    }
    print(json.dumps(rel, ensure_ascii=False, indent=1))
    sys.exit(0 if rel['passou'] else 1)


if __name__ == '__main__':
    main()
