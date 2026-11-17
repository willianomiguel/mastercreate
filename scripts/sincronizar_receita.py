"""Mantém os arquivos derivados sincronizados com a sua fonte.

Derivados (nunca edite à mão):
    receita/ETAPAS.md  <- receita/receita.json
    AGENTS.md          <- CLAUDE.md

Uso:
    python scripts/sincronizar_receita.py           # regrava os derivados
    python scripts/sincronizar_receita.py --check   # só verifica; código 1 se algum divergir
"""
import json
import os
import sys

from _comum import RAIZ

JSON_PATH = os.path.join(RAIZ, 'receita', 'receita.json')
ETAPAS_PATH = os.path.join(RAIZ, 'receita', 'ETAPAS.md')
CLAUDE_PATH = os.path.join(RAIZ, 'CLAUDE.md')
AGENTS_PATH = os.path.join(RAIZ, 'AGENTS.md')


def gerar_etapas():
    r = json.load(open(JSON_PATH, encoding='utf-8'))
    etapas_por_n = {e['n']: e for e in r['etapas']}

    linhas = [
        '# Etapas da receita (gerado de receita.json — rode `python scripts/sincronizar_receita.py`)',
        '',
        r['ideia_central'],
        '',
        '## Decisões que valem para tudo',
        '',
    ]
    for d in r['decisoes']:
        linhas.append(f'- {d}')
    linhas.append('')

    for fase in r['fases']:
        linhas.append(f'## {fase["nome"]}')
        linhas.append('')
        for n in fase['etapas']:
            e = etapas_por_n[n]
            linhas.append(f'### {e["n"]}. {e["nome"]}')
            linhas.append('')
            linhas.append(f'**Objetivo:** {e["objetivo"]}')
            linhas.append(f'**Recebe:** {e["recebe"]} · **Entrega:** {e["entrega"]}')
            linhas.append('')
            linhas.append('**Passos**')
            for idx, p in enumerate(e['passos'], 1):
                linhas.append(f'{idx}. {p}')
            linhas.append('')
            linhas.append('**Regras**')
            for reg in e['regras']:
                linhas.append(f'- {reg}')
            linhas.append('')
            linhas.append(f'**Pronto quando:** {e["pronto_quando"]}')
            linhas.append(f'**Ferramenta:** {e["ferramenta"]}')
            linhas.append(f'**Erro comum:** {e["erro_comum"]}')
            linhas.append('')

    linhas.append('## Ficha do estilo (o que cada estilo precisa preencher)')
    linhas.append('')
    linhas.append(r['ficha_do_estilo']['descricao'])
    linhas.append('')
    for campo, desc in r['ficha_do_estilo']['campos'].items():
        linhas.append(f'- **{campo}**: {desc}')
    linhas.append('')
    return '\n'.join(linhas)


def derivados():
    return {
        ETAPAS_PATH: gerar_etapas(),
        AGENTS_PATH: open(CLAUDE_PATH, encoding='utf-8', newline='').read(),
    }


def _norm(texto):
    return texto.replace('\r\n', '\n')


def main():
    verificar = '--check' in sys.argv[1:]
    divergentes = []
    for caminho, conteudo in derivados().items():
        atual = open(caminho, encoding='utf-8', newline='').read() if os.path.exists(caminho) else None
        if atual is not None and _norm(atual) == _norm(conteudo):
            continue
        divergentes.append(caminho)
        if not verificar:
            open(caminho, 'w', encoding='utf-8', newline='').write(conteudo)

    if verificar:
        for c in divergentes:
            print(f'DIVERGENTE: {os.path.relpath(c, RAIZ)} (rode `python scripts/sincronizar_receita.py`)')
        sys.exit(1 if divergentes else 0)
    for c in divergentes:
        print(f'Regravado: {os.path.relpath(c, RAIZ)}')
    if not divergentes:
        print('Tudo já estava sincronizado.')


if __name__ == '__main__':
    main()
