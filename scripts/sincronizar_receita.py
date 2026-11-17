"""Gera `receita/ETAPAS.md` a partir de `receita/receita.json` para manter os dois 100% sincronizados.

Uso:
    python scripts/sincronizar_receita.py
"""
import json
import os

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
JSON_PATH = os.path.join(RAIZ, 'receita', 'receita.json')
MD_PATH = os.path.join(RAIZ, 'receita', 'ETAPAS.md')


def main():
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

    open(MD_PATH, 'w', encoding='utf-8').write('\n'.join(linhas))
    print(f'Sincronizado: {MD_PATH}')


if __name__ == '__main__':
    main()
