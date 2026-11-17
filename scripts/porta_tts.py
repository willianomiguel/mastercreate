"""Porta de Qualidade de Narração/TTS — detecta gagueiras, repetições de palavras/frases, palavras inventadas ou engolidas pelo TTS comparando roteiro.txt x transcript.json."""
import argparse
import difflib
import json
import os
import re
import sys
import unicodedata

NUMEROS = set(
    'e zero um uma dois duas tres quatro cinco seis sete oito nove dez onze doze treze '
    'quatorze catorze quinze dezesseis dezessete dezoito dezenove vinte trinta quarenta '
    'cinquenta sessenta setenta oitenta noventa cem cento '
    'duzentos duzentas trezentos trezentas quatrocentos quatrocentas quinhentos quinhentas '
    'seiscentos seiscentas setecentos setecentas oitocentos oitocentas novecentos novecentas '
    'mil milhao milhoes bilhao bilhoes trilhao trilhoes '
    'primeiro primeira segundo segunda terceiro terceira quarto quarta quinto quinta '
    'sexto sexta setimo setima oitavo oitava nono nona decimo decima '
    'vigesimo vigesima trigesimo trigesima quadragesimo quadragesima meia meio'.split()
)
CURTAS_IGNORAR = {'a', 'o', 'e', 'de', 'do', 'da', 'em', 'no', 'na', 'que', 'se', 'um', 'uma', 'por', 'para', 'pra', 'pro', 'com', 'sem', 'mas'}
CANON = {'pra': 'para', 'ta': 'esta', 'tava': 'estava', 'tavam': 'estavam'}


def norm(w: str) -> str:
    w = unicodedata.normalize('NFD', str(w).lower())
    s = re.sub(r'[^a-z0-9]', '', ''.join(c for c in w if unicodedata.category(c) != 'Mn'))
    return CANON.get(s, s)


def eh_num(tok: str) -> bool:
    return bool(tok) and (tok[0].isdigit() or tok in NUMEROS)


def tokeniza_norm(texto: str) -> tuple[list[str], list[str]]:
    # Expande 'pro'/'pros'/'pras'/'num'/'numa' para não dar falso diff de tamanho quando o ASR escreve 'para o' / 'em um'
    exp = re.sub(r'\bpro\b', 'para o', texto, flags=re.IGNORECASE)
    exp = re.sub(r'\bpros\b', 'para os', exp, flags=re.IGNORECASE)
    exp = re.sub(r'\bpras\b', 'para as', exp, flags=re.IGNORECASE)
    raw = [w for w in re.split(r'[\s\-]+', exp) if norm(w)]
    return raw, [norm(w) for w in raw]


def auditar_tts(roteiro_txt: str, trans: list[dict]) -> dict:
    rot_raw, rot_n = tokeniza_norm(roteiro_txt)

    tr_items = []
    for t in trans:
        txt = t.get('text', t.get('word', ''))
        r_parts, n_parts = tokeniza_norm(txt.strip())
        for parte, nw in zip(r_parts, n_parts):
            tr_items.append({'raw': parte, 'n': nw, 'start': float(t.get('start', 0.0)), 'end': float(t.get('end', 0.0))})
    tr_n = [x['n'] for x in tr_items]

    erros = []
    avisos = []

    # 1) Alinhamento global roteiro vs transcrição (captura inserções/gagueiras e omissões)
    sm = difflib.SequenceMatcher(None, rot_n, tr_n, autojunk=False)
    for op, i1, i2, j1, j2 in sm.get_opcodes():
        if op == 'insert':
            inseridas = [tr_items[k]['raw'] for k in range(j1, j2) if not eh_num(tr_items[k]['n'])]
            if len(inseridas) >= 2 or any(len(norm(w)) >= 4 for w in inseridas):
                t0 = tr_items[j1]['start']
                t1 = tr_items[j2 - 1]['end']
                ctx = ' '.join(x['raw'] for x in tr_items[max(0, j1 - 3):min(len(tr_items), j2 + 3)])
                erros.append(
                    f'[{t0:.2f}s-{t1:.2f}s] TTS falou palavras extras/repetidas fora do roteiro: '
                    f'{" ".join(inseridas)!r} (contexto: "{ctx}")'
                )
        elif op == 'replace':
            rot_seg = [rot_n[k] for k in range(i1, i2) if not eh_num(rot_n[k])]
            tr_seg = [tr_items[k]['n'] for k in range(j1, j2) if not eh_num(tr_items[k]['n'])]
            diff_tam = len(tr_seg) - len(rot_seg)
            if diff_tam >= 2:
                t0 = tr_items[j1]['start']
                t1 = tr_items[j2 - 1]['end']
                ctx = ' '.join(x['raw'] for x in tr_items[max(0, j1 - 2):min(len(tr_items), j2 + 2)])
                erros.append(
                    f'[{t0:.2f}s-{t1:.2f}s] TTS gaguejou/inseriu {diff_tam} palavras a mais: '
                    f'roteiro="{" ".join(rot_raw[i1:i2])}" vs áudio="{" ".join(x["raw"] for x in tr_items[j1:j2])}" (contexto: "{ctx}")'
                )
            elif diff_tam <= -2:
                t0 = tr_items[min(j1, len(tr_items) - 1)]['start'] if tr_items else 0.0
                erros.append(
                    f'[{t0:.2f}s] TTS engoliu {-diff_tam} palavras do roteiro: '
                    f'roteiro="{" ".join(rot_raw[i1:i2])}" vs áudio="{" ".join(x["raw"] for x in tr_items[j1:j2])}"'
                )
        elif op == 'delete':
            omitidas = [rot_raw[k] for k in range(i1, i2) if not eh_num(rot_n[k])]
            if len(omitidas) >= 2:
                t0 = tr_items[min(j1, len(tr_items) - 1)]['start'] if tr_items else 0.0
                erros.append(f'[{t0:.2f}s] TTS pulou trecho do roteiro: {" ".join(omitidas)!r}')

    # 2) Detector direto de repetição local (mesma palavra forte repetida em janela curta sem existir igual no roteiro, ignorando algarismo vs extenso)
    rot_sem_num = ' ' + ' '.join(x for x in rot_n if not eh_num(x)) + ' '
    for k in range(len(tr_items) - 1):
        w1 = tr_items[k]['n']
        if len(w1) < 4 or w1 in CURTAS_IGNORAR or eh_num(w1):
            continue
        for m in range(k + 1, min(len(tr_items), k + 5)):
            if tr_items[m]['n'] == w1:
                trecho_tr = ' '.join(x['n'] for x in tr_items[k:m + 1] if not eh_num(x['n']))
                if f' {trecho_tr} ' not in rot_sem_num:
                    t0, t1 = tr_items[k]['start'], tr_items[m]['end']
                    frase_ouv = ' '.join(x['raw'] for x in tr_items[max(0, k - 1):min(len(tr_items), m + 3)])
                    msg = f'[{t0:.2f}s-{t1:.2f}s] Repetição suspeita na fala ("{w1}"): "{frase_ouv}"'
                    if not any(f'[{t0:.2f}s' in e for e in erros):
                        erros.append(msg)
                break

    sem_num_a = [x for x in rot_n if not eh_num(x)]
    sem_num_b = [x for x in tr_n if not eh_num(x)]
    blocos = sum(tam for *_, tam in difflib.SequenceMatcher(None, sem_num_a, sem_num_b, autojunk=False).get_matching_blocks())
    precisao = round(blocos / max(1, len(sem_num_b)), 3)
    cobertura = round(blocos / max(1, len(sem_num_a)), 3)
    if precisao < 0.94:
        avisos.append(f'Precisão global baixa ({precisao:.1%}) — áudio tem palavras divergentes do roteiro.')
    if cobertura < 0.94:
        avisos.append(f'Cobertura global baixa ({cobertura:.1%}) — áudio omitiu palavras do roteiro.')

    return {
        'passou': len(erros) == 0,
        'palavras_roteiro': len(rot_raw),
        'palavras_transcricao': len(tr_items),
        'precisao': precisao,
        'cobertura': cobertura,
        'erros': erros,
        'avisos': avisos,
    }


def main():
    ap = argparse.ArgumentParser(description='Audita narração TTS contra o roteiro para barrar gagueiras e repetições.')
    ap.add_argument('pasta', help='Pasta do episódio ou piloto contendo roteiro.txt e transcript.json')
    args = ap.parse_args()

    arq_rot = os.path.join(args.pasta, 'roteiro.txt')
    arq_tr = os.path.join(args.pasta, 'transcript.json')
    if not os.path.exists(arq_rot) or not os.path.exists(arq_tr):
        print(json.dumps({'passou': False, 'erros': ['roteiro.txt ou transcript.json ausente']}, ensure_ascii=False, indent=2))
        sys.exit(2)

    rot = open(arq_rot, encoding='utf-8').read()
    tr = json.load(open(arq_tr, encoding='utf-8'))
    res = auditar_tts(rot, tr)
    print(json.dumps(res, ensure_ascii=False, indent=2))
    sys.exit(0 if res['passou'] else 2)


if __name__ == '__main__':
    main()
