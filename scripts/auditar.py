"""Auditor completo de episódio ou vídeo avulso da MASTER CREATE ("Tá pronto pra postar?").

Aceita TANTO uma pasta de episódio (qualquer estilo/estrutura) QUANTO um arquivo .mp4 direto:
    python scripts/auditar.py "D:/Desktop/MaestriChannel/estudio/episodios/historias/h0007-fome-13min"
    python scripts/auditar.py "D:/caminho/meu_video.mp4" --estilo explicativo

Executa automaticamente todas as portas aplicáveis (Roteiro, Mídia/Cenas/Recortes, MP4 final e Pacote de Publicação)
e devolve o veredito objetivo + lista priorizada do que bloqueia postagem vs. o que dá para lapidar.
"""
import argparse
import glob
import json
import os
import re
import subprocess
import sys

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def acha_primeiro(caminhos):
    for p in caminhos:
        if p and os.path.exists(p):
            return p
    return None


def duracao_mp4(caminho):
    r = subprocess.run(
        ['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', caminho],
        capture_output=True, text=True,
    )
    try:
        return float((r.stdout or '0').strip())
    except ValueError:
        return 0.0


def roda_json(args_py):
    r = subprocess.run(
        [sys.executable, *args_py],
        cwd=RAIZ, capture_output=True, text=True, encoding='utf-8', errors='replace',
    )
    try:
        dados = json.loads(r.stdout)
    except Exception:  # noqa: BLE001
        dados = {'passou': r.returncode == 0, 'bruto': (r.stdout + '\n' + r.stderr).strip()}
    return r.returncode == 0, dados


def audita_pacote(ep_dir, titulo_roteiro=''):
    pub = os.path.join(ep_dir, 'publicar')
    avisos, bloqueios = [], []
    info = {'pasta_publicar': os.path.exists(pub)}
    if not os.path.exists(pub):
        avisos.append('pasta publicar/ ainda não existe (sem capa, descrição e legenda .srt empacotadas)')
        return info, bloqueios, avisos

    capa = acha_primeiro([os.path.join(pub, 'capa.jpg'), os.path.join(pub, 'capa.png')])
    desc = acha_primeiro([os.path.join(pub, 'descricao.md'), os.path.join(pub, 'descricao.txt')])
    srt = acha_primeiro(glob.glob(os.path.join(pub, '*.srt')))
    info.update({'capa': bool(capa), 'descricao': bool(desc), 'srt': bool(srt)})

    if not capa:
        avisos.append('sem capa (capa.jpg/png) em publicar/')
    if not srt:
        avisos.append('sem legenda externa (.srt) em publicar/')
    if not desc:
        avisos.append('sem descrição em publicar/')
    else:
        txt_d = open(desc, encoding='utf-8', errors='replace').read()
        links = re.findall(r'https?://\S+', txt_d)
        caps = re.findall(r'(?m)^\d{1,2}:\d{2}\s+\S+', txt_d)
        info['fontes_na_descricao'] = len(links)
        info['capitulos_na_descricao'] = len(caps)
        if len(links) == 0:
            bloqueios.append('descrição sem links de fontes/créditos')
        if len(caps) < 3:
            avisos.append(f'descrição com poucos capítulos marcados ({len(caps)})')

    # Checa se texto da capa repete literalmente o título
    capa_json = os.path.join(ep_dir, 'capa.json')
    if os.path.exists(capa_json) and titulo_roteiro:
        try:
            cj = json.load(open(capa_json, encoding='utf-8'))
            placas = [it.get('txt', '') for it in cj.get('itens', []) if it.get('t') == 'placa']
            if placas:
                pal_t = {w[:4] for w in re.findall(r'[a-záàâãéêíóôõúç]{4,}', titulo_roteiro.lower())}
                pal_c = {w[:4] for w in re.findall(r'[a-záàâãéêíóôõúç]{4,}', ' '.join(placas).lower())}
                if pal_c and pal_c <= pal_t:
                    avisos.append(
                        f'texto da capa ({placas[0]!r}) repete as mesmas raízes do título ({titulo_roteiro!r}) — '
                        'regra da Etapa 1 recomenda complementar em vez de repetir'
                    )
        except Exception:  # noqa: BLE001
            pass

    return info, bloqueios, avisos


def main():
    ap = argparse.ArgumentParser(description='Audita um vídeo (.mp4) ou pasta de episódio pelas portas da MASTER CREATE.')
    ap.add_argument('alvo', help='Pasta do episódio ou arquivo .mp4')
    ap.add_argument('--estilo', choices=['cartoon', 'explicativo'], help='Força estilo (senão detecta automático)')
    ap.add_argument('--alvo-s', type=float, help='Duração esperada em segundos (senão usa duração real do vídeo)')
    ap.add_argument('--pular-mp4', action='store_true', help='Roda só auditoria rápida de roteiro, mídia, recortes e pacote (<2s)')
    ap.add_argument('--gerar-pranchas', help='Gera pranchas visuais de até 12 imagens para conferência no olho')
    a = ap.parse_args()

    caminho = os.path.abspath(a.alvo)
    if not os.path.exists(caminho):
        print(json.dumps({'erro': f'caminho não encontrado: {caminho}'}, ensure_ascii=False))
        sys.exit(1)

    eh_pasta = os.path.isdir(caminho)
    ep_dir = caminho if eh_pasta else os.path.dirname(caminho)

    # Detecta vídeo MP4 principal
    if not eh_pasta:
        mp4 = caminho
    else:
        editados = glob.glob(os.path.join(ep_dir, 'publicar', '*-editado.mp4'))
        pubs = [p for p in glob.glob(os.path.join(ep_dir, 'publicar', '*.mp4')) if p not in editados]
        mp4 = acha_primeiro([
            *editados,
            *pubs,
            os.path.join(ep_dir, 'video_final.mp4'),
            os.path.join(ep_dir, 'video.mp4'),
            os.path.join(ep_dir, 'video', 'out.mp4'),
        ])

    # Detecta estilo automaticamente
    estilo = a.estilo
    if not estilo:
        if os.path.exists(os.path.join(ep_dir, '06-mapa-de-cenas.json')) or 'explicativo' in ep_dir.lower():
            estilo = 'explicativo'
        else:
            estilo = 'cartoon'

    dur_s = a.alvo_s or (duracao_mp4(mp4) if mp4 else 600.0)
    bloqueios, melhorias = [], []
    etapas = {}

    # 1. Roteiro
    roteiro = acha_primeiro([
        os.path.join(ep_dir, '03-roteiro.json'),
        os.path.join(ep_dir, 'roteiro.json'),
        os.path.join(ep_dir, 'roteiro.txt'),
    ]) if eh_pasta else None

    titulo_rot = ''
    if roteiro:
        if roteiro.endswith('.json'):
            try:
                titulo_rot = json.load(open(roteiro, encoding='utf-8')).get('titulo', '')
            except Exception:  # noqa: BLE001
                pass
        aval = acha_primeiro([os.path.join(ep_dir, '04-direcao.json'), os.path.join(ep_dir, 'aprovacao.json')])
        cmd_r = ['scripts/porta_roteiro.py', roteiro, '--alvo-s', str(dur_s), '--estilo', estilo]
        if aval:
            cmd_r += ['--avaliacao', aval]
        ok_r, res_r = roda_json(cmd_r)
        etapas['porta_1_roteiro'] = res_r
        for f in res_r.get('falhas', []):
            # Se as fontes estão na descrição de publicar/ em vez do JSON legado, rebaixa para aviso
            if 'poucos fatos verificados (0)' in f and os.path.exists(os.path.join(ep_dir, 'publicar', 'descricao.md')):
                melhorias.append('roteiro.json legado sem lista `fatos` embutida (fontes estão só em publicar/descricao.md)')
            else:
                bloqueios.append(f'[Roteiro] {f}')

    # 1b. Narração / TTS (gagueiras, repetições de frase, omissões)
    if eh_pasta and os.path.exists(os.path.join(ep_dir, 'roteiro.txt')) and os.path.exists(os.path.join(ep_dir, 'transcript.json')):
        ok_tts, res_tts = roda_json(['scripts/porta_tts.py', ep_dir])
        etapas['porta_1b_tts'] = res_tts
        for e in res_tts.get('erros', []):
            bloqueios.append(f'[Narração/TTS] {e}')
        for av in res_tts.get('avisos', []):
            melhorias.append(f'[Narração/TTS] {av}')

    # 2. Mídia, Cenas, Âncoras e Recortes PNG
    cenas = acha_primeiro([
        os.path.join(ep_dir, '06-mapa-de-cenas.json'),
        os.path.join(ep_dir, 'cenas.json'),
    ]) if eh_pasta else None
    palavras = acha_primeiro([
        os.path.join(ep_dir, 'voz', 'palavras.json'),
        os.path.join(ep_dir, 'palavras.json'),
    ]) if eh_pasta else None
    assets = acha_primeiro([
        os.path.join(ep_dir, 'video', 'assets'),
        os.path.join(ep_dir, 'assets'),
    ]) if eh_pasta else None

    if cenas and palavras and assets:
        cmd_m = ['scripts/porta_midia.py', '--cenas', cenas, '--palavras', palavras, '--assets', assets, '--estilo', estilo]
        if a.gerar_pranchas:
            cmd_m += ['--gerar-pranchas', a.gerar_pranchas]
        ok_m, res_m = roda_json(cmd_m)
        etapas['porta_2_midia'] = res_m
        for f in res_m.get('falhas', []):
            if 'acima do teto do estilo' in f:
                melhorias.append(f'[Ritmo/Cena] {f}')
            else:
                bloqueios.append(f'[Mídia/Cena] {f}')

    # 2b. Geometria DOM/SVG das composições HyperFrames (antes ou junto do MP4)
    comp_dir = acha_primeiro([
        os.path.join(ep_dir, 'video', 'compositions'),
        os.path.join(ep_dir, 'compositions'),
    ]) if eh_pasta else None
    if comp_dir:
        ok_l, res_l = roda_json(['scripts/porta_layout.py', os.path.dirname(comp_dir)])
        etapas['porta_2b_layout'] = res_l
        for f in res_l.get('falhas', []):
            bloqueios.append(f'[Layout/SVG] {f}')

    # 3. MP4 Final (inclui automaticamente porta_movimento.py via portas.py)
    if mp4 and not a.pular_mp4:
        cmd_v = ['scripts/portas.py', mp4, '--alvo', str(dur_s)]
        if estilo == 'explicativo':
            cmd_v.append('--fundo-escuro')
        if palavras:
            cmd_v += ['--palavras', palavras]
        ok_v, res_v = roda_json(cmd_v)
        etapas['porta_3_video'] = res_v
        for f in res_v.get('falhas', []):
            bloqueios.append(f'[Vídeo MP4] {f}')
    elif not mp4:
        bloqueios.append('nenhum arquivo .mp4 renderizado encontrado')

    # 4. Pacote de Publicação
    if eh_pasta:
        info_pub, bloq_pub, av_pub = audita_pacote(ep_dir, titulo_rot)
        etapas['pacote_publicacao'] = info_pub
        bloqueios.extend(f'[Publicação] {b}' for b in bloq_pub)
        melhorias.extend(f'[Publicação] {m}' for m in av_pub)

    veredito = 'PRONTO_PRA_POSTAR' if not bloqueios and not melhorias else (
        'PRONTO_COM_RESSALVAS' if not bloqueios else 'PRECISA_CORRECAO_ANTES_DE_POSTAR'
    )
    saida = {
        'alvo': caminho,
        'video_avaliado': mp4,
        'estilo': estilo,
        'duracao_s': round(dur_s, 2),
        'veredito': veredito,
        'bloqueios_criticos': bloqueios,
        'pontos_de_melhoria': melhorias,
        'detalhes': etapas,
    }
    print(json.dumps(saida, ensure_ascii=False, indent=1))
    sys.exit(0 if not bloqueios else 1)


if __name__ == '__main__':
    main()
