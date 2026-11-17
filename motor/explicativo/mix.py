"""Mixagem automática do estilo Explicativo (Etapa 10):
- Voz normalizada dinamicamente para -16 LUFS
- UMA trilha contínua do começo ao fim (com loop limpo `-stream_loop -1` para vídeos de 10–20+ min nunca ficarem mudos!)
- Música 17 dB abaixo da voz, respirando antes de revelações e subindo na tela final
- Efeitos sonoros lidos de `06-mapa-de-cenas.json` (ou automáticos nas trocas de mundo)

Saída: `video/assets/mix.wav` e `mix.log.json`.
Uso:
    python mix.py --ep CAMINHO_DO_EPISODIO [--musica musica/trilha.ogg]
"""
import argparse
import json
import os
import re
import subprocess
import unicodedata

SR = 48000
SFX_PADRAO = 'D:/Desktop/MaestriChannel/estudio/blocos/edicao/sfx'


def resolve_ep(arg_ep):
    if arg_ep:
        return os.path.abspath(arg_ep)
    aqui = os.path.dirname(os.path.abspath(__file__))
    if os.path.basename(aqui).lower() in ('video', 'voz'):
        return os.path.dirname(aqui)
    return aqui


def norm(s):
    s = unicodedata.normalize('NFD', str(s).lower())
    return ''.join(c for c in s if unicodedata.category(c) != 'Mn' and c.isalnum())


def lufs(arq):
    out = subprocess.run(
        ['ffmpeg', '-hide_banner', '-nostats', '-i', arq, '-af', 'ebur128', '-f', 'null', '-'],
        capture_output=True, text=True, encoding='utf-8', errors='replace',
    ).stderr
    m = re.findall(r'I:\s+([+-]?[\d.]+)\s+LUFS', out)
    if not m:
        raise RuntimeError(f'Não foi possível medir LUFS de {arq}')
    return float(m[-1])


def acha_musica(ep, arg_mus):
    if arg_mus and os.path.exists(arg_mus):
        return arg_mus
    for sub in ('musica', os.path.join('musica', 'v2'), 'assets'):
        p = os.path.join(ep, sub)
        if os.path.isdir(p):
            for fn in sorted(os.listdir(p)):
                if fn.lower().endswith(('.ogg', '.mp3', '.wav', '.flac')) and not fn.startswith('_'):
                    return os.path.join(p, fn)
    raise FileNotFoundError(f'Nenhuma trilha musical encontrada em {ep}/musica/. Passe --musica ARQUIVO.')


def main():
    ap = argparse.ArgumentParser(description='Mixagem -16 LUFS com trilha contínua para qualquer duração.')
    ap.add_argument('--ep', help='Pasta raiz do episódio')
    ap.add_argument('--musica', help='Caminho da trilha musical única')
    ap.add_argument('--offset-musica', type=float, default=0.0, help='Segundos iniciais a pular na trilha')
    ap.add_argument('--sfx-dir', default=SFX_PADRAO, help='Pasta com efeitos sonoros (.mp3)')
    a = ap.parse_args()

    ep = resolve_ep(a.ep)
    pal = json.load(open(os.path.join(ep, 'voz', 'palavras.json'), encoding='utf-8'))
    falas = json.load(open(os.path.join(ep, 'voz', 'falas.json'), encoding='utf-8'))
    mapa_raw = json.load(open(os.path.join(ep, '06-mapa-de-cenas.json'), encoding='utf-8'))
    cenas_lista = mapa_raw['cenas'] if isinstance(mapa_raw, dict) else mapa_raw

    fim_fala = max(float(f['fim']) for f in falas)
    total_s = max(float(c.get('host', c['ini'])) + float(c.get('dur', c.get('fim', fim_fala) - c['ini'])) for c in cenas_lista)
    total_s = round(max(total_s, fim_fala + 5.0), 3)

    voz_wav = os.path.join(ep, 'voz', 'voz.wav')
    if not os.path.exists(voz_wav):
        voz_wav = os.path.join(ep, 'voz', 'bruta.wav')
    mus_arq = acha_musica(ep, a.musica)

    os.makedirs(os.path.join(ep, 'video', 'assets'), exist_ok=True)
    pasta_tmp = os.path.join(ep, 'musica')
    os.makedirs(pasta_tmp, exist_ok=True)
    tmp_mus = os.path.join(pasta_tmp, '_trilha_estendida.wav')

    # `-stream_loop -1` garante que em vídeos de 10–20 min a trilha nunca acaba no meio
    subprocess.run(
        [
            'ffmpeg', '-v', 'error', '-y',
            '-stream_loop', '-1', '-ss', str(a.offset_musica),
            '-i', mus_arq, '-t', f'{total_s + 1.0:.2f}',
            '-ar', str(SR), '-ac', '2', tmp_mus,
        ],
        check=True,
    )

    # Ajusta voz para -16 LUFS em estéreo e música para -33 LUFS (17 dB abaixo da voz)
    voz_stereo_tmp = os.path.join(pasta_tmp, '_voz_stereo.wav')
    subprocess.run(
        ['ffmpeg', '-v', 'error', '-y', '-i', voz_wav, '-af', f'aresample={SR},pan=stereo|c0=c0|c1=c0', '-ar', str(SR), '-ac', '2', voz_stereo_tmp],
        check=True,
    )
    ganho_voz = -16.0 - lufs(voz_stereo_tmp)
    ganho_mus = -33.0 - lufs(tmp_mus)

    # Efeitos e respiros musicais declarativos a partir do mapa de cenas
    efeitos = []
    dips = []
    opaca_ant = False
    ult_whoosh = -10.0
    for c in cenas_lista:
        t_cena = float(c.get('host', c['ini'])) + 0.05
        opaca = bool(c.get('opaca', c.get('tipo', 'globo') not in ('globo', 'tela_final')))
        if c.get('sfx'):
            efeitos.append((c['sfx'], t_cena, float(c.get('sfx_ganho', 0.25)), 1.0))
        elif opaca != opaca_ant and (t_cena - ult_whoosh) >= 8.0 and t_cena > 0.5:
            efeitos.append(('whoosh-short', t_cena, 0.22, 1.0))
            ult_whoosh = t_cena
        opaca_ant = opaca

        if c.get('revelacao'):
            t_rev = float(c['ini'])
            if isinstance(c['revelacao'], str):
                alvo = norm(c['revelacao'])
                for p in pal:
                    if float(c['ini']) - 0.08 <= float(p['ini']) <= float(c.get('fim', total_s)) + 0.12 and norm(p['w']) == alvo:
                        t_rev = float(p['ini'])
                        break
            dips.append(t_rev)
            efeitos.append(('impact-bass-1', t_rev, 0.36, 1.0))

    # Filtra apenas efeitos cujo arquivo .mp3 exista no disco
    efeitos = [(arq, t, g, tom) for arq, t, g, tom in efeitos if os.path.exists(os.path.join(a.sfx_dir, arq + '.mp3'))]

    expr_dip = '*'.join(f'min(1,max(0.25,(abs(t-{t - 0.3:.3f})-0.45)/0.3))' for t in dips) if dips else '1'
    expr_sobe = f'(1+1.0*min(1,max(0,(t-{fim_fala + 0.3:.2f})/1.5)))'
    flt = [
        f"[0]volume={ganho_mus:.2f}dB,afade=t=in:d=1.5,afade=t=out:st={max(0.0, total_s - 3.0):.2f}:d=3,"
        f"volume='{expr_dip}*{expr_sobe}':eval=frame[mus]"
    ]
    ins = ['-i', tmp_mus]
    fx_labels = []
    for k, (arq, t, gg, tom) in enumerate(efeitos, start=1):
        ins += ['-i', os.path.join(a.sfx_dir, arq + '.mp3')]
        ms = max(0, int(t * 1000))
        flt.append(f'[{k}]aresample={SR},asetrate={int(SR * tom)},aresample={SR},volume={gg},adelay={ms}|{ms}[x{k}]')
        fx_labels.append(f'[x{k}]')

    kv = len(efeitos) + 1
    ins += ['-i', voz_stereo_tmp]
    flt.append(f'[{kv}]volume={ganho_voz:.2f}dB[voz]')
    flt.append(f'[voz][mus]{"".join(fx_labels)}amix=inputs={2 + len(fx_labels)}:normalize=0,alimiter=limit=0.86:level=false,apad=whole_dur={total_s:.3f}[o]')

    out = os.path.join(ep, 'video', 'assets', 'mix.wav')
    subprocess.run(
        ['ffmpeg', '-v', 'error', '-y', *ins, '-filter_complex', ';'.join(flt), '-map', '[o]', '-t', f'{total_s:.3f}', '-ar', str(SR), '-ac', '2', out],
        check=True,
    )

    so_mus = os.path.join(pasta_tmp, '_so_musica.wav')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', tmp_mus, '-filter_complex', flt[0], '-map', '[mus]', '-t', f'{fim_fala:.2f}', so_mus], check=True)
    lufs_voz_final = round(lufs(voz_stereo_tmp) + ganho_voz, 2)
    lufs_mus_final = round(lufs(so_mus), 2)

    for arq_t in (tmp_mus, voz_stereo_tmp, so_mus):
        if os.path.exists(arq_t):
            os.remove(arq_t)

    log = {
        'total_s': total_s,
        'lufs_mix': round(lufs(out), 2),
        'lufs_voz': lufs_voz_final,
        'lufs_musica_sob_a_fala': lufs_mus_final,
        'voz_acima_da_musica_db': round(lufs_voz_final - lufs_mus_final, 1),
        'musica_arquivo': os.path.basename(mus_arq),
        'efeitos': len(efeitos),
    }
    json.dump(log, open(os.path.join(ep, 'mix.log.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(json.dumps(log, ensure_ascii=False))


if __name__ == '__main__':
    main()
