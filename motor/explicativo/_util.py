"""Funções compartilhadas por gen.py e mix.py: normalização de âncoras, pasta do episódio e leitura de palavras.json."""
import json
import os
import unicodedata


def norm(s):
    s = unicodedata.normalize('NFD', str(s).lower())
    return ''.join(c for c in s if unicodedata.category(c) != 'Mn' and c.isalnum())


def resolve_ep(arg_ep, qui_e_subpasta=('video', 'voz')):
    """Pasta do episódio: o argumento, ou a pasta pai quando o script roda de dentro de `video/` ou `voz/`."""
    if arg_ep:
        return os.path.abspath(arg_ep)
    aqui = os.path.dirname(os.path.abspath(__file__))
    if os.path.basename(aqui).lower() in qui_e_subpasta:
        return os.path.dirname(aqui)
    return aqui


def carrega_palavras(ep):
    """Lista de {w, ini, fim}. Aceita `voz/palavras.json` como lista (narrar.py) ou como {"palavras": [...]} (produzir.py)."""
    dados = json.load(open(os.path.join(ep, 'voz', 'palavras.json'), encoding='utf-8'))
    return dados['palavras'] if isinstance(dados, dict) else dados
