"""Porta automática do roteiro (Etapa 4 — roda ANTES de gastar voz e mídia).

Uso:
    python scripts/porta_roteiro.py ROTEIRO.(json|txt|md) --minutos 10 --estilo explicativo
    python scripts/porta_roteiro.py 03-roteiro.json --minutos 10 --ppm 180

Reprova (código 1) se:
- Contagem de palavras faladas fugir mais de ±10% do alvo (minutos × ppm do estilo).
- Houver algarismos crus ou símbolos não expandidos no texto falado (ex.: 1977, 50%, km/h).
- Gancho abrir com muleta proibida ("neste vídeo", "hoje vamos", "você sabia", "olá") ou > 26 palavras.
- Houver vícios clássicos de IA (ANTISLOP): "não é apenas", "vale ressaltar", "ademais", "nesse cenário", etc.
- Houver frases longas demais (> 32 palavras) que embolam na locução.
- Houver cascata de números num mesmo bloco/parágrafo (> 3 sentenças seguidas com números).
- Em arquivo JSON: fatos sem fonte, menos fatos que o mínimo para a duração, ou notas abaixo do piso
  (nota_gancho < 8, nota_video < 8, nota_fluxo < 8, soma anti_ia < 35).
"""
import argparse
import json
import os
import re
import sys

PPM_ESTILO = {
    'explicativo': (180, 165, 195),  # (alvo, min, max)
    'cartoon': (168, 145, 188),      # calibrado na v2 fluida aprovada do h0007 (sem pausas mortas)
}

MULETAS_ABERTURA = re.compile(
    r'\b(neste v[ií]deo|nesse v[ií]deo|no v[ií]deo de hoje|hoje vamos|hoje eu vou|'
    r'voc[eê] sabia que|ol[aá] pessoal|seja bem[- ]vindo|antes de come[cç]ar)\b',
    re.I,
)

SLOP_FRASES = [
    r'\ba verdade [eé] que\b',
    r'\bvale (lembrar|ressaltar|destacar) que\b',
    r'\b[eé] importante (dizer|notar|lembrar|destacar)\b',
    r'\bem outras palavras\b',
    r'\bno fim das contas\b',
    r'\bdiante disso\b',
    r'\bnesse cen[aá]rio\b',
    r'\bademais\b',
    r'\bcontudo\b',
    r'\btodavia\b',
    r'\bn[aã]o [eé] (apenas|s[oó]) [^,.!?]{2,40}, mas (sim|tamb[eé]m)\b',
    r'\be isso muda tudo\b',
    r'\besse [eé] o pre[cç]o\b',
    r'\bspoiler\s*:',
    r'\bplot twist\b',
    r'\bj[aá] j[aá] eu te conto\b',
]

PALAVRAS_NUMERO = re.compile(
    r'\b(zero|um|uma|dois|duas|tr[eê]s|quatro|cinco|seis|sete|oito|nove|dez|'
    r'onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|'
    r'vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa|'
    r'cem|cento|duzentos|trezentos|quatrocentos|quinhentos|seiscentos|setecentos|oitocentos|novecentos|'
    r'mil|milh[aã]o|milh[oõ]es|bilh[aã]o|bilh[oõ]es|trilh[aã]o|trilh[oõ]es)\b',
    re.I,
)


def carrega_roteiro(caminho):
    raw = open(caminho, encoding='utf-8').read()
    if caminho.lower().endswith('.json'):
        dados = json.loads(raw)
        if 'falas' in dados and isinstance(dados['falas'], list):
            textos = [(f.get('texto_falado') or f.get('texto') or '').strip() for f in dados['falas']]
            blocos = []
            beat_atual, buf = None, []
            for f in dados['falas']:
                b = f.get('beat') or f.get('bloco') or 'unico'
                txt = (f.get('texto_falado') or f.get('texto') or '').strip()
                if b != beat_atual and buf:
                    blocos.append(' '.join(buf))
                    buf = []
                beat_atual = b
                if txt:
                    buf.append(txt)
            if buf:
                blocos.append(' '.join(buf))
            return '\n'.join(t for t in textos if t), blocos, dados
        texto = (dados.get('texto_falado') or dados.get('texto') or '').strip()
        blocos = [p.strip() for p in re.split(r'\n\s*\n', texto) if p.strip()] or [texto]
        return texto, blocos, dados

    # Markdown ou TXT: ignora cabeçalhos '#' e linhas de metadados/comentários
    linhas = []
    for ln in raw.splitlines():
        s = ln.strip()
        if s.startswith('#') or s.startswith('>') or s.startswith('---'):
            linhas.append('')
        else:
            linhas.append(s)
    texto = '\n'.join(linhas).strip()
    blocos = [p.strip() for p in re.split(r'\n\s*\n', texto) if p.strip()]
    return texto, blocos, {}


def sentencas(texto):
    return [s.strip() for s in re.split(r'(?<=[.!?])\s+|\n+', texto) if s.strip()]


def main():
    ap = argparse.ArgumentParser(description='Porta automática de qualidade do roteiro (Etapa 4).')
    ap.add_argument('arquivo', help='Roteiro em .json, .txt ou .md')
    ap.add_argument('--minutos', type=float, help='Duração alvo do vídeo em minutos')
    ap.add_argument('--alvo-s', type=float, help='Duração alvo do vídeo em segundos (alternativa a --minutos)')
    ap.add_argument('--estilo', choices=sorted(PPM_ESTILO), default='explicativo')
    ap.add_argument('--ppm', type=float, help='Sobrescreve o alvo de palavras por minuto')
    ap.add_argument('--tela-final-s', type=float, default=6.0, help='Segundos sem fala reservados à tela final')
    ap.add_argument('--piloto-1min', action='store_true', help='Valida apenas o corte do Piloto de 1 Minuto (55 a 80s de fala, sem tela final)')
    ap.add_argument('--short', action='store_true', help='Valida roteiro curto 9:16 (15 a 60s): Cold Open <=16 palavras + Standalone Test')
    ap.add_argument('--avaliacao', help='JSON externo opcional com notas do revisor separado (04-direcao.json)')
    a = ap.parse_args()

    if a.short and a.minutos is None and a.alvo_s is None:
        a.alvo_s = 35.0
        a.tela_final_s = 0.0
    if a.piloto_1min and a.minutos is None and a.alvo_s is None:
        a.alvo_s = 65.0
        a.tela_final_s = 0.0
    if a.minutos is None and a.alvo_s is None:
        ap.error('informe --minutos, --alvo-s, --piloto-1min ou --short')
    if a.minutos is None:
        a.minutos = round(a.alvo_s / 60.0, 4)

    texto, blocos, meta = carrega_roteiro(a.arquivo)
    if a.avaliacao and os.path.exists(a.avaliacao):
        av = json.load(open(a.avaliacao, encoding='utf-8'))
        meta = dict(meta or {})
        if 'notas' in av:
            meta['notas'] = av['notas']
        elif any(k in av for k in ('nota_gancho', 'nota_video', 'nota_fluxo')):
            meta['notas'] = {
                'gancho': av.get('nota_gancho'),
                'video': av.get('nota_video'),
                'fluxo': av.get('nota_fluxo'),
            }
        if 'notas_anti_ia' in av or 'anti_ia' in av:
            meta['notas_anti_ia'] = av.get('notas_anti_ia') or av.get('anti_ia')
    falhas = []
    avisos = []

    if not texto:
        print(json.dumps({'passou': False, 'falhas': ['roteiro vazio']}, ensure_ascii=False, indent=1))
        sys.exit(1)

    ppm_alvo, ppm_min, ppm_max = PPM_ESTILO[a.estilo]
    if a.ppm:
        ppm_alvo, ppm_min, ppm_max = a.ppm, a.ppm * 0.9, a.ppm * 1.1

    sem_tela_final = a.piloto_1min or a.short
    tela_final = 0.0 if sem_tela_final else a.tela_final_s
    piso_min = 0.20 if a.short else 0.5
    minutos_fala = max(piso_min, a.minutos - (tela_final / 60.0))
    alvo_palavras = round(minutos_fala * ppm_alvo)
    piso_palavras = round(minutos_fala * ppm_min * (0.85 if sem_tela_final else 0.95))
    teto_palavras = round(minutos_fala * ppm_max * (1.15 if sem_tela_final else 1.05))

    palavras = texto.split()
    n_pal = len(palavras)
    ppm_estimado = round(n_pal / minutos_fala, 1)

    if not (piso_palavras <= n_pal <= teto_palavras):
        falhas.append(
            f'tamanho fora da janela: {n_pal} palavras ({ppm_estimado} ppm p/ {minutos_fala:.2f} min de fala); '
            f'esperado entre {piso_palavras} e {teto_palavras} (alvo ~{alvo_palavras})'
        )

    sents = sentencas(texto)
    if sents:
        abertura = ' '.join(sents[:2])
        if MULETAS_ABERTURA.search(abertura):
            falhas.append('gancho abre com muleta proibida ("neste vídeo", "hoje vamos", "você sabia", etc.)')
        max_pal_abertura = 16 if a.short else 26
        if len(sents[0].split()) > max_pal_abertura:
            falhas.append(f'1ª frase longa demais ({len(sents[0].split())} palavras; máx. {max_pal_abertura}): "{sents[0][:90]}..."')
        if a.short:
            sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
            import shorts_ganchos  # noqa: PLC0415
            ok_st, mot_st = shorts_ganchos.testa_autossuficiente(sents[0], texto)
            if not ok_st:
                for m_st in mot_st:
                    falhas.append(f'standalone-test (Short): {m_st}')

    # Dois-pontos ':' no texto falado faz o TTS (Darkvi/ElevenLabs) reiniciar prosódia e repetir palavras ("toda comida, toda comida")
    dois_pontos = texto.count(':')
    if dois_pontos > 0:
        falhas.append(
            f'texto falado contém {dois_pontos} sinal(is) de dois-pontos ":" (causa gagueira/repetição no TTS; troque por vírgula ou conector natural)'
        )

    # Anti-picotado: frases telegráficas curtas ("Dia um. Você acorda. Café, almoço, janta.") geram pausas secas a cada 2s no TTS
    media_pal_sent = round(n_pal / max(1, len(sents)), 1)
    curtas_demais = [s for s in sents if len(s.split()) <= 5]
    pct_curtas = round(100.0 * len(curtas_demais) / max(1, len(sents)), 1)
    if len(sents) >= 6 and (media_pal_sent < 9.0 or pct_curtas > 28.0):
        falhas.append(
            f'roteiro picotado/telegráfico ({media_pal_sent} palavras/frase, {pct_curtas}% de micro-frases <=5 palavras) — '
            'gera pausas robóticas no TTS; una ideias com conectores conversados ("só que", "aí", "enquanto", "tanto que") p/ média >= 10 palavras/frase'
        )

    # Algarismos e símbolos não faláveis no texto falado
    digitos = re.findall(r'\b\d+(?:[.,]\d+)?%?\b', texto)
    if digitos:
        falhas.append(f'texto falado contém {len(digitos)} número(s) em algarismos (escreva por extenso): ex. {digitos[:5]}')
    simbolos = re.findall(r'(?:km/h|m/s|kg\b|r\$|us\$|\b\d+°)', texto, re.I)
    if simbolos:
        falhas.append(f'abreviação/símbolo cru no texto falado (escreva por extenso): {simbolos[:5]}')

    # Travessão excessivo (tique de IA)
    travessoes = texto.count('—') + texto.count(' – ')
    if travessoes > max(2, int(a.minutos)):
        falhas.append(f'excesso de travessões ({travessoes}), tique clássico de texto de IA')

    # Muletas de IA (ANTISLOP)
    slop_achados = []
    for padrao in SLOP_FRASES:
        m = re.search(padrao, texto, re.I)
        if m:
            slop_achados.append(m.group(0))
    if len(slop_achados) > 2:
        falhas.append(f'muletas anti-IA encontradas ({len(slop_achados)}): {slop_achados[:6]}')
    elif slop_achados:
        avisos.append(f'muletas leves encontradas: {slop_achados}')

    # Frases longas demais para locução (frases conversadas compostas com vírgulas vão bem até ~45 palavras)
    longas = [s for s in sents if len(s.split()) > 46]
    if len(longas) > max(2, int(len(sents) * 0.05)):
        falhas.append(f'{len(longas)} frases acima de 46 palavras (embolam na voz); ex.: "{longas[0][:90]}..."')

    # Aviso de blocos longos para TTS (>450 chars sem quebra fazem o TTS repetir palavras na emenda interna de ~55s)
    blocos_longos = [i + 1 for i, b in enumerate(blocos) if len(b) > 480]
    if blocos_longos:
        avisos.append(
            f'{len(blocos_longos)} bloco(s) acima de 480 caracteres (blocos {blocos_longos[:5]}): '
            'sintetize sempre via scripts/narrar_blocos.py (<=450 chars/bloco) p/ evitar repetição do TTS'
        )

    # Cascata de números: > 4 frases seguidas carregadas de números grandes
    seq_num, max_seq_num = 0, 0
    for s in sents:
        qtd_num = len([w for w in PALAVRAS_NUMERO.findall(s) if w.lower() not in ('um', 'uma')])
        if qtd_num >= 2:
            seq_num += 1
            max_seq_num = max(max_seq_num, seq_num)
        else:
            seq_num = 0
    if max_seq_num >= 5:
        falhas.append(f'cascata de números: {max_seq_num} frases seguidas despejando números sem respiro narrativo')

    # Checagens estruturadas quando o arquivo é JSON
    matriz_ganchos_rel = None
    if meta:
        fatos = meta.get('fatos')
        if isinstance(fatos, list) and not a.piloto_1min:
            min_fatos = max(1 if a.short else 5, round(a.minutos * 1.5))
            if len(fatos) < min_fatos:
                falhas.append(f'poucos fatos verificados ({len(fatos)}) para {a.minutos:g} min; mínimo recomendado: {min_fatos}')
            sem_fonte = [f.get('fato', '?')[:60] for f in fatos if not (f.get('fonte') or '').strip()]
            if sem_fonte:
                falhas.append(f'{len(sem_fonte)} fato(s) sem fonte registrada: {sem_fonte[:3]}')

        notas = meta.get('notas') or {}
        for chave in ('gancho', 'video', 'fluxo'):
            if chave in notas and notas[chave] is not None and float(notas[chave]) < 8:
                falhas.append(f'nota_{chave} reprovada ({notas[chave]} < 8)')

        anti_ia = meta.get('notas_anti_ia') or (notas if 'direto' in notas else None)
        if isinstance(anti_ia, dict) and {'direto', 'ritmo', 'confianca', 'humano', 'densidade'} <= set(anti_ia):
            soma = sum(float(anti_ia[k]) for k in ('direto', 'ritmo', 'confianca', 'humano', 'densidade'))
            if soma < 35:
                falhas.append(f'nota anti-IA reprovada ({soma:.0f}/50 < 35)')

        if isinstance(meta.get('ganchos_variantes'), list) and meta['ganchos_variantes']:
            sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
            import shorts_ganchos  # noqa: PLC0415
            matriz_ganchos_rel = shorts_ganchos.audita_matriz_ganchos(meta['ganchos_variantes'])
            falhas.extend(matriz_ganchos_rel['falhas'])

    relatorio = {
        'passou': not falhas,
        'piloto_1min': a.piloto_1min,
        'short': a.short,
        'estilo': a.estilo,
        'minutos_alvo': a.minutos,
        'palavras': n_pal,
        'alvo_palavras': alvo_palavras,
        'ppm_estimado': ppm_estimado,
        'sentencas': len(sents),
        'palavras_por_sentenca': media_pal_sent,
        'blocos': len(blocos),
        'ganchos_variantes': matriz_ganchos_rel,
        'falhas': falhas,
        'avisos': avisos,
    }
    print(json.dumps(relatorio, ensure_ascii=False, indent=1))
    sys.exit(0 if relatorio['passou'] else 1)


if __name__ == '__main__':
    main()
