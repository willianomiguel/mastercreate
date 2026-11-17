"""Portas do vídeo pronto (Etapa 11).

Uso:
    python scripts/portas.py VIDEO.mp4 --alvo 600
    python scripts/portas.py VIDEO.mp4 --alvo 600 --fundo-escuro --projeto ./video

Reprova (código 1) quando algum limite do bloco LIMITES abaixo é violado: áudio ausente ou mudo,
trecho preto, quadro parado, loudness/pico, duração fora do alvo, voz de rascunho, ou falha da
porta de movimento. Com `--projeto`, também reprova se `npx hyperframes check` acusar erro.
"""
import argparse
import json
import os
import re
import subprocess
import sys

from _comum import duracao_s, tem_audio

LIMITES = {
    'lufs_alvo': -16.0,
    'lufs_tolerancia': 1.0,
    'pico_max_dbfs': -1.0,
    'parado_pct_max': 20.0,
    'parado_trecho_max_s': 2.5,
    'duracao_tolerancia': 0.10,
    'piloto_janela_s': (50.0, 85.0),
}
PRETO_LIMIARES = {
    'normal': {'pix_th': '0.08', 'pic_th': '0.98'},
    'fundo_escuro': {'pix_th': '0.015', 'pic_th': '0.995'},
}


def ff(args):
    return subprocess.run(
        ['ffmpeg', '-hide_banner', '-nostats', *args, '-f', 'null', '-'],
        capture_output=True, text=True, encoding='utf-8', errors='replace',
    ).stderr


def extrai_lufs_e_pico(lo):
    m_i = re.findall(r'I:\s+([+-]?[\d.]+|-inf)\s+LUFS', lo)
    m_p = re.findall(r'Peak:\s+([+-]?[\d.]+|-inf)\s+dBFS', lo)
    lufs = float('-inf') if (not m_i or m_i[-1] == '-inf') else float(m_i[-1])
    pico = float('-inf') if (not m_p or m_p[-1] == '-inf') else float(m_p[-1])
    return lufs, pico


def roda_hyperframes_check(pasta_projeto):
    npx = 'npx.cmd' if os.name == 'nt' else 'npx'
    r = subprocess.run(
        [npx, 'hyperframes', 'check', '.'],
        cwd=pasta_projeto, capture_output=True, text=True, encoding='utf-8', errors='replace',
    )
    return r.returncode == 0, (r.stdout + '\n' + r.stderr).strip()[-500:]


def main():
    ap = argparse.ArgumentParser(description='Portas automáticas do arquivo de vídeo final ou Piloto de 1 Minuto (Etapa 11 / Porta Piloto).')
    ap.add_argument('video', help='Caminho do arquivo .mp4 renderizado')
    ap.add_argument('--alvo', type=float, help='Duração alvo em segundos (ex.: 600 para 10 min; opcional se usar --piloto)')
    ap.add_argument('--piloto', action='store_true', help='Valida um Piloto de 1 Minuto (janela piloto_janela_s em LIMITES)')
    ap.add_argument('--fundo-escuro', action='store_true', help='Estilo com fundo espacial quase preto: usa o limiar estrito de PRETO_LIMIARES para não confundir espaço estrelado com tela preta')
    ap.add_argument('--projeto', help='Pasta do projeto HyperFrames para validar `npx hyperframes check`')
    ap.add_argument('--voz-dir', help='Pasta voz/ do episódio para bloquear trava `.rascunho_voz`')
    ap.add_argument('--palavras', help='Caminho opcional para palavras.json (usado na checagem padrão de movimento/junções)')
    ap.add_argument('--sem-movimento', action='store_true', help='Pula auditoria de chicote, snap, transição espremida e palco pelado (porta_movimento.py)')
    ap.add_argument('--mundo-continuo', action='store_true', help='Exige zero cortes secos do início ao fim (handover 3D contínuo)')
    ap.add_argument('--prancha-transicoes', help='Gera prancha JPEG das transições de cena')
    a = ap.parse_args()

    if not a.piloto and a.alvo is None:
        ap.error('informe --alvo <SEGUNDOS> ou --piloto')

    if not os.path.exists(a.video):
        print(json.dumps({'passou': False, 'falhas': [f'arquivo não existe: {a.video}']}, ensure_ascii=False, indent=1))
        sys.exit(1)

    dur = duracao_s(a.video)
    falhas = []

    voz_candidatas = [a.voz_dir] if a.voz_dir else [
        os.path.join(os.path.dirname(os.path.abspath(a.video)), 'voz'),
        os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(a.video))), 'voz'),
    ]
    for vd in voz_candidatas:
        if vd and os.path.exists(os.path.join(vd, '.rascunho_voz')):
            falhas.append(f'voz de rascunho grátis detectada ({os.path.join(vd, ".rascunho_voz")}): gere a voz oficial antes de entregar')
            break

    lim_preto = PRETO_LIMIARES['fundo_escuro' if a.fundo_escuro else 'normal']
    preto_log = ff(['-i', a.video, '-vf', f"blackdetect=d=0.15:pic_th={lim_preto['pic_th']}:pix_th={lim_preto['pix_th']}", '-an'])
    preto = [float(x) for x in re.findall(r'black_duration:([\d.]+)', preto_log)]

    fr_log = ff(['-i', a.video, '-vf', 'scale=640:-2,freezedetect=n=0.0018:d=0.4', '-an'])
    parados = [float(x) for x in re.findall(r'freeze_duration:\s*([\d.]+)', fr_log)]

    if not tem_audio(a.video):
        lufs, pico = float('-inf'), float('-inf')
        falhas.append('vídeo sem faixa de áudio')
    else:
        lo = ff(['-i', a.video, '-vn', '-af', 'ebur128=peak=true'])
        lufs, pico = extrai_lufs_e_pico(lo)
        if lufs == float('-inf') or pico == float('-inf'):
            falhas.append('áudio completamente mudo (-inf LUFS/dBFS)')
        else:
            if abs(lufs - LIMITES['lufs_alvo']) > LIMITES['lufs_tolerancia']:
                falhas.append(f"loudness em {lufs:.1f} LUFS (alvo {LIMITES['lufs_alvo']:.0f} ±{LIMITES['lufs_tolerancia']:.0f} LUFS)")
            if pico >= LIMITES['pico_max_dbfs']:
                falhas.append(f"pico em {pico:.1f} dBFS (deve ficar abaixo de {LIMITES['pico_max_dbfs']:.0f} dBFS)")

    parado_pct = round(100 * sum(parados) / dur, 1) if dur > 0 else 100.0
    parado_maior = round(max(parados, default=0.0), 2)

    if preto:
        falhas.append(f'{len(preto)} trecho(s) preto(s), maior {max(preto):.2f}s')
    if parado_pct > LIMITES['parado_pct_max']:
        falhas.append(f"quadro parado em {parado_pct}% do vídeo (máx. {LIMITES['parado_pct_max']:.0f}%)")
    if parado_maior > LIMITES['parado_trecho_max_s']:
        falhas.append(f"trecho parado de {parado_maior}s (máx. {LIMITES['parado_trecho_max_s']}s)")
    if a.piloto and a.alvo is None:
        ini, fim = LIMITES['piloto_janela_s']
        if not (ini <= dur <= fim):
            falhas.append(f'duração do piloto ({dur:.1f}s) fora da janela de {ini:.0f}s a {fim:.0f}s')
    elif a.alvo is not None and abs(dur - a.alvo) > LIMITES['duracao_tolerancia'] * a.alvo:
        falhas.append(f"duração {dur:.1f}s fora de ±{LIMITES['duracao_tolerancia']:.0%} do alvo ({a.alvo:.1f}s)")

    hf_ok = None
    if a.projeto:
        hf_ok, hf_resumo = roda_hyperframes_check(a.projeto)
        if not hf_ok:
            falhas.append(f'hyperframes check falhou: {hf_resumo}')

    mov_res = None
    if not a.sem_movimento or a.mundo_continuo or a.prancha_transicoes:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        import porta_movimento  # noqa: PLC0415
        pal_path = a.palavras
        if not pal_path:
            vdir = os.path.dirname(os.path.abspath(a.video))
            for cand_pal in (
                os.path.join(vdir, 'palavras.json'),
                os.path.join(vdir, 'voz', 'palavras.json'),
                os.path.join(os.path.dirname(vdir), 'voz', 'palavras.json'),
            ):
                if os.path.exists(cand_pal):
                    pal_path = cand_pal
                    break
        mov_res = porta_movimento.analisar_movimento(
            a.video,
            caminho_palavras=pal_path,
            mundo_continuo=a.mundo_continuo,
            prancha_saida=a.prancha_transicoes,
        )
        if not mov_res['passou']:
            falhas.extend(mov_res['falhas'])

    r = {
        'duracao_s': round(dur, 2),
        'alvo_s': a.alvo,
        'preto_trechos': len(preto),
        'parado_pct': parado_pct,
        'parado_maior_s': parado_maior,
        'lufs': None if lufs == float('-inf') else lufs,
        'pico_dbfs': None if pico == float('-inf') else pico,
        'hyperframes_check': hf_ok,
        'movimento': mov_res,
        'passou': not falhas,
        'falhas': falhas,
    }
    print(json.dumps(r, ensure_ascii=False, indent=1))
    sys.exit(0 if r['passou'] else 1)


if __name__ == '__main__':
    main()
