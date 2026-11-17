"""Leitura de metadados de mídia e raiz do projeto, compartilhadas pelos scripts de `scripts/`."""
import os
import subprocess

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

_SEM_PADRAO = object()


def duracao_s(caminho, padrao=_SEM_PADRAO):
    """Duração em segundos via ffprobe. Sem `padrao`, falha com RuntimeError; com `padrao`, devolve-o."""
    r = subprocess.run(
        ['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', caminho],
        capture_output=True, text=True,
    )
    try:
        return float(r.stdout.strip())
    except ValueError:
        if padrao is _SEM_PADRAO:
            raise RuntimeError(f'ffprobe não conseguiu ler a duração de {caminho}') from None
        return padrao


def tem_audio(caminho):
    out = subprocess.run(
        ['ffprobe', '-v', 'error', '-select_streams', 'a', '-show_entries', 'stream=index', '-of', 'csv=p=0', caminho],
        capture_output=True, text=True,
    ).stdout.strip()
    return bool(out)
