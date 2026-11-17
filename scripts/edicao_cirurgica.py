"""Edição Cirúrgica sem Re-render Completo (MASTER CREATE).

Dois fluxos oficiais para corrigir vídeo longo ou curto em minutos (sem re-renderizar 15 minutos no HyperFrames
e sem gerar imagens novas quando basta editar):

1. `janelas-corte` — Corrige objetos duplicados / cenas pontuais em um vídeo já renderizado:
   - Calcula automaticamente as menores micro-janelas `[de, ate]` cercadas por transições secas (`corte`)
     ao redor das cenas alteradas.
   - Emenda os trechos re-renderizados com os trechos intocados do `video.mp4` em 30fps CFR limpo (`video_limpo.mp4`).

2. `renarrar` — Refaz roteiro + narração + ritmo em cima de um vídeo já renderizado (Zero Re-render):
   - Remove pausas mortas > 0.38s das caudas de cenas em `corte` do vídeo original.
   - Mapeia cada cena monotonicamente às novas âncoras em `palavras.json`.
   - Retima o vídeo cena a cena em lotes leves de 25 cenas (`ffmpeg trim + setpts`), preservando 100% da animação,
     junta com o novo `mix.wav` e exporta `.srt` sincronizado.

Uso:
    # Descobrir micro-janelas de corte ou costurar janelas corrigidas em video_limpo.mp4:
    python scripts/edicao_cirurgica.py janelas-corte --eventos eventos.json --cenas a4,b3c21,b8c18

    # Re-narrar vídeo pronto (piloto de 1 min ou vídeo completo) sem re-renderizar HyperFrames:
    python scripts/edicao_cirurgica.py renarrar \\
        --video-fonte video_limpo.mp4 --eventos-orig eventos.json --palavras-orig palavras_antigas.json \\
        --palavras-novo nova_voz/palavras.json --ancoras ancoras.json --audio-final nova_voz/mix.wav \\
        --saida publicar/video-editado.mp4 --srt publicar/legenda.srt
"""
import argparse
import json
import os
import re
import subprocess
import sys
import unicodedata


def norm(s: str) -> str:
    s = unicodedata.normalize('NFKD', str(s).lower()).encode('ascii', 'ignore').decode()
    return re.sub(r'[^a-z0-9]+', '', s)


def calcula_janelas_corte(cenas_ev: list[dict], ids_alvo: set[str]) -> list[tuple[float, float, list[str]]]:
    n_c = len(cenas_ev)
    marcar = [False] * n_c
    for k, c in enumerate(cenas_ev):
        if c['id'] in ids_alvo:
            ini = k
            while ini > 0 and cenas_ev[ini].get('trans', 'corte') != 'corte':
                ini -= 1
            fim = k
            while fim + 1 < n_c and cenas_ev[fim + 1].get('trans', 'corte') != 'corte':
                fim += 1
            for m in range(ini, fim + 1):
                marcar[m] = True

    janelas = []
    k = 0
    while k < n_c:
        if marcar[k]:
            j = k
            while j + 1 < n_c and marcar[j + 1]:
                j += 1
            janelas.append((float(cenas_ev[k]['a']), float(cenas_ev[j]['z']), [cenas_ev[m]['id'] for m in range(k, j + 1)]))
            k = j + 1
        else:
            k += 1
    return janelas


def costura_janelas(video_orig: str, dur_total: float, janelas_mp4: list[tuple[float, float, str]], saida_mp4: str):
    pasta_tmp = os.path.join(os.path.dirname(os.path.abspath(saida_mp4)), '.cirurgia_corte_tmp')
    os.makedirs(pasta_tmp, exist_ok=True)
    partes = []
    cursor = 0.0
    for de, ate, arq_novo in sorted(janelas_mp4, key=lambda x: x[0]):
        if de > cursor + 0.02:
            partes.append(('orig', cursor, de, None))
        partes.append(('novo', de, ate, arq_novo))
        cursor = ate
    if dur_total > cursor + 0.02:
        partes.append(('orig', cursor, dur_total, None))

    segs = []
    for idx, (tipo, t0, t1, arq_n) in enumerate(partes):
        seg = os.path.join(pasta_tmp, f'seg_{idx:03d}.mp4')
        if tipo == 'novo':
            subprocess.run([
                'ffmpeg', '-y', '-loglevel', 'error', '-i', arq_n,
                '-an', '-c:v', 'libx264', '-preset', 'fast', '-crf', '17', '-pix_fmt', 'yuv420p', '-r', '30', seg,
            ], check=True)
        else:
            subprocess.run([
                'ffmpeg', '-y', '-loglevel', 'error', '-ss', f'{t0:.3f}', '-to', f'{t1:.3f}', '-i', video_orig,
                '-an', '-c:v', 'libx264', '-preset', 'fast', '-crf', '17', '-pix_fmt', 'yuv420p', '-r', '30', seg,
            ], check=True)
        segs.append(seg)

    concat_txt = os.path.join(pasta_tmp, 'concat.txt')
    open(concat_txt, 'w', encoding='utf-8').write(''.join(f"file '{os.path.basename(p)}'\n" for p in segs))
    subprocess.run([
        'ffmpeg', '-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', concat_txt,
        '-c:v', 'copy', '-movflags', '+faststart', os.path.abspath(saida_mp4),
    ], cwd=pasta_tmp, check=True)


def gera_srt(pal: list[dict], caminho_srt: str):
    def fmt_t(s: float) -> str:
        ms = int(round(max(0.0, s) * 1000))
        hh, rem = divmod(ms, 3600000)
        mm, rem = divmod(rem, 60000)
        ss, mmm = divmod(rem, 1000)
        return f'{hh:02d}:{mm:02d}:{ss:02d},{mmm:03d}'

    blocos_srt, buf = [], []
    for w in pal:
        wi = float(w.get('i', w.get('ini', 0.0)))
        wf = float(w.get('f', w.get('fim', wi)))
        item_w = {'w': str(w['w']), 'i': wi, 'f': wf}
        buf.append(item_w)
        pont_fim = item_w['w'].endswith(('.', '?', '!'))
        if len(buf) >= 9 or (pont_fim and len(buf) >= 4) or (buf[-1]['f'] - buf[0]['i'] >= 3.6):
            blocos_srt.append((buf[0]['i'], buf[-1]['f'], ' '.join(x['w'] for x in buf)))
            buf = []
    if buf:
        blocos_srt.append((buf[0]['i'], buf[-1]['f'], ' '.join(x['w'] for x in buf)))

    os.makedirs(os.path.dirname(os.path.abspath(caminho_srt)), exist_ok=True)
    open(caminho_srt, 'w', encoding='utf-8').write(
        '\n'.join(f'{i}\n{fmt_t(t0)} --> {fmt_t(t1)}\n{txt}\n' for i, (t0, t1, txt) in enumerate(blocos_srt, 1))
    )


def cmd_janelas_corte(a):
    ev = json.load(open(a.eventos, encoding='utf-8'))
    cenas_ev = ev['cenas'] if isinstance(ev, dict) else ev
    ids = {x.strip() for x in a.cenas.split(',') if x.strip()}
    janelas = calcula_janelas_corte(cenas_ev, ids)
    dur_total = float(ev.get('dur', cenas_ev[-1]['z'])) if isinstance(ev, dict) else float(cenas_ev[-1]['z'])

    if a.costurar_de and a.video_orig and a.saida:
        pares = []
        for idx, (de, ate, _) in enumerate(janelas):
            arq = os.path.join(a.costurar_de, f'janela_{idx:02d}.mp4')
            if not os.path.exists(arq):
                raise RuntimeError(f'Clipe da janela {idx} não encontrado: {arq}')
            pares.append((de, ate, arq))
        costura_janelas(a.video_orig, dur_total, pares, a.saida)

    tot_s = sum(ate - de for de, ate, _ in janelas)
    print(json.dumps({
        'cenas_alvo': sorted(ids),
        'janelas_qtd': len(janelas),
        'segundos_rerender': round(tot_s, 2),
        'segundos_totais': round(dur_total, 2),
        'economia_render_pct': round(100.0 * (1.0 - tot_s / max(0.1, dur_total)), 1),
        'janelas': [{'idx': i, 'de': round(d, 3), 'ate': round(z, 3), 'cenas': cs} for i, (d, z, cs) in enumerate(janelas)],
        'video_limpo': a.saida if (a.costurar_de and a.saida) else None,
    }, ensure_ascii=False, indent=1))


def cmd_renarrar(a):
    ev_orig = json.load(open(a.eventos_orig, encoding='utf-8'))
    pal_orig = json.load(open(a.palavras_orig, encoding='utf-8'))
    pal_novo = json.load(open(a.palavras_novo, encoding='utf-8'))
    ancoras_raw = json.load(open(a.ancoras, encoding='utf-8'))
    ancoras = [(x['id'], x.get('de')) if isinstance(x, dict) else (x[0], x[1]) for x in ancoras_raw]

    if a.ate_cena:
        corte_anc = []
        for cid, de in ancoras:
            corte_anc.append((cid, de))
            if cid == a.ate_cena:
                break
        ancoras = corte_anc

    ev_cenas = ev_orig['cenas'] if isinstance(ev_orig, dict) else ev_orig
    tempos_orig = {}
    for idx_c, c_ev in enumerate(ev_cenas):
        cid = c_ev['id']
        ta, tz = float(c_ev['a']), float(c_ev['z'])
        prox_trans = ev_cenas[idx_c + 1].get('trans', 'corte') if idx_c + 1 < len(ev_cenas) else 'corte'
        if cid in ('fim', 'tela_final'):
            tempos_orig[cid] = (ta, tz)
            continue
        fims_pal = [
            float(w.get('f', w.get('fim', 0.0)))
            for w in pal_orig
            if ta - 0.05 <= (float(w.get('i', w.get('ini', 0.0))) + float(w.get('f', w.get('fim', 0.0)))) / 2.0 < tz - 0.02
        ]
        if prox_trans == 'corte' and fims_pal:
            ult_f = max(fims_pal)
            z_limpo = max(ta + 1.10, min(tz - 0.02, ult_f + 0.16)) if (tz - ult_f > 0.38) else tz
        else:
            z_limpo = tz
        tempos_orig[cid] = (ta, z_limpo)

    pal_norm = [norm(w['w']) for w in pal_novo]
    cursor = 0
    inicios_novos = []
    for cid, frase_anc in ancoras:
        if frase_anc is None:
            inicios_novos.append(0.0)
            continue
        alvos = [norm(x) for x in str(frase_anc).split() if norm(x)]
        achou = None
        for n_try in (len(alvos), max(1, len(alvos) - 1), 2, 1):
            sub = alvos[:n_try]
            for k in range(cursor, len(pal_norm) - len(sub) + 1):
                if pal_norm[k:k + len(sub)] == sub:
                    achou = k
                    break
            if achou is not None:
                break
        if achou is None:
            raise RuntimeError(f'Âncora {frase_anc!r} da cena {cid} não encontrada em palavras_novo a partir do índice {cursor}')
        cursor = achou + 1
        t_ini = float(pal_novo[achou].get('i', pal_novo[achou].get('ini', 0.0)))
        inicios_novos.append(max(0.0, t_ini - 0.04))

    dur_audio = float(subprocess.check_output([
        'ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', a.audio_final,
    ]).decode().strip())
    fim_fala = float(pal_novo[-1].get('f', pal_novo[-1].get('fim', dur_audio))) + 0.35

    segmentos = []
    for idx, (cid, _) in enumerate(ancoras):
        tv_a, tv_z = tempos_orig[cid]
        tn_a = inicios_novos[idx]
        tn_z = inicios_novos[idx + 1] if idx + 1 < len(ancoras) else min(dur_audio, fim_fala)
        if tn_z <= tn_a + 0.20:
            tn_z = tn_a + 0.45
        segmentos.append((cid, tv_a, tv_z, tn_a, tn_z))

    if not a.ate_cena and 'fim' in tempos_orig and dur_audio > fim_fala + 1.0:
        tv_fa, tv_fz = tempos_orig['fim']
        segmentos.append(('fim', tv_fa, tv_fz, fim_fala, dur_audio))

    pasta_lotes = os.path.join(os.path.dirname(os.path.abspath(a.saida)), '.lotes_renarrar_tmp')
    os.makedirs(pasta_lotes, exist_ok=True)
    tam_lote = 25
    arqs_lotes = []
    n_lotes = (len(segmentos) + tam_lote - 1) // tam_lote

    for b_idx in range(n_lotes):
        sub_segs = segmentos[b_idx * tam_lote:(b_idx + 1) * tam_lote]
        lote_mp4 = os.path.join(pasta_lotes, f'lote_{b_idx:02d}.mp4')
        t_ini_lote = max(0.0, sub_segs[0][1] - 0.5)
        dur_janela = (sub_segs[-1][2] - t_ini_lote) + 1.0
        flt, ins = [], []
        for k, (_, tv_a, tv_z, tn_a, tn_z) in enumerate(sub_segs):
            rel_a, rel_z = tv_a - t_ini_lote, tv_z - t_ini_lote
            pts_mult = (tn_z - tn_a) / max(0.05, tv_z - tv_a)
            flt.append(f'[0:v]trim=start={rel_a:.3f}:end={rel_z:.3f},setpts=({pts_mult:.6f})*(PTS-STARTPTS),fps=30[v{k}]')
            ins.append(f'[v{k}]')
        flt.append(f'{"".join(ins)}concat=n={len(sub_segs)}:v=1:a=0[vout]')
        arq_flt = os.path.join(pasta_lotes, f'flt_{b_idx:02d}.txt')
        open(arq_flt, 'w', encoding='utf-8').write(';\n'.join(flt))

        subprocess.run([
            'ffmpeg', '-y', '-loglevel', 'error',
            '-ss', f'{t_ini_lote:.3f}', '-t', f'{dur_janela:.3f}', '-i', a.video_fonte,
            '-filter_complex_script', arq_flt,
            '-map', '[vout]', '-an',
            '-c:v', 'libx264', '-preset', 'fast', '-crf', '18', '-pix_fmt', 'yuv420p',
            lote_mp4,
        ], check=True)
        arqs_lotes.append(lote_mp4)

    concat_txt = os.path.join(pasta_lotes, 'concat_lotes.txt')
    open(concat_txt, 'w', encoding='utf-8').write(''.join(f"file '{os.path.basename(x)}'\n" for x in arqs_lotes))
    os.makedirs(os.path.dirname(os.path.abspath(a.saida)), exist_ok=True)
    subprocess.run([
        'ffmpeg', '-y', '-loglevel', 'error',
        '-f', 'concat', '-safe', '0', '-i', concat_txt,
        '-i', os.path.abspath(a.audio_final),
        '-map', '0:v', '-map', '1:a',
        '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k', '-shortest', '-movflags', '+faststart',
        os.path.abspath(a.saida),
    ], cwd=pasta_lotes, check=True)

    if a.srt:
        gera_srt(pal_novo, a.srt)

    vels = [(tv_z - tv_a) / max(0.05, tn_z - tn_a) for cid, tv_a, tv_z, tn_a, tn_z in segmentos if cid != 'fim']
    print(json.dumps({
        'passou': True,
        'cenas_retimadas': len(segmentos),
        'duracao_final_s': round(dur_audio, 2),
        'vel_min': round(min(vels), 2) if vels else 1.0,
        'vel_max': round(max(vels), 2) if vels else 1.0,
        'saida_mp4': os.path.abspath(a.saida),
        'srt': os.path.abspath(a.srt) if a.srt else None,
    }, ensure_ascii=False, indent=1))


def main():
    ap = argparse.ArgumentParser(description='Ferramentas de Edição Cirúrgica sem Re-render Completo (MASTER CREATE).')
    sub = ap.add_subparsers(dest='modo', required=True)

    p_jan = sub.add_parser('janelas-corte', help='Calcula micro-janelas cercadas por corte e costura correções pontuais')
    p_jan.add_argument('--eventos', required=True, help='eventos.json com limites e transições das cenas')
    p_jan.add_argument('--cenas', required=True, help='IDs das cenas alteradas separados por vírgula (ex.: a4,b3c21)')
    p_jan.add_argument('--video-orig', help='video.mp4 original para costurar')
    p_jan.add_argument('--costurar-de', help='Pasta contendo janela_00.mp4, janela_01.mp4... já re-renderizadas')
    p_jan.add_argument('--saida', help='Caminho de saída do video_limpo.mp4')
    p_jan.set_defaults(func=cmd_janelas_corte)

    p_ren = sub.add_parser('renarrar', help='Troca roteiro + narração sobre um MP4 já renderizado sem re-renderizar HyperFrames')
    p_ren.add_argument('--video-fonte', required=True, help='video.mp4 ou video_limpo.mp4 já renderizado')
    p_ren.add_argument('--eventos-orig', required=True, help='eventos.json do vídeo original')
    p_ren.add_argument('--palavras-orig', required=True, help='palavras.json da narração antiga')
    p_ren.add_argument('--palavras-novo', required=True, help='palavras.json da nova narração validada')
    p_ren.add_argument('--ancoras', required=True, help='JSON com lista [{"id": "a1", "de": null}, {"id": "a2", "de": "faz um chute"}, ...]')
    p_ren.add_argument('--audio-final', required=True, help='mix.wav (ou voz.wav) masterizado a -16 LUFS')
    p_ren.add_argument('--saida', required=True, help='MP4 final sincronizado')
    p_ren.add_argument('--srt', help='Caminho opcional para exportar legenda .srt sincronizada')
    p_ren.add_argument('--ate-cena', help='Opcional: processa apenas até esta cena (ex.: piloto de 1 minuto sobre vídeo existente)')
    p_ren.set_defaults(func=cmd_renarrar)

    a = ap.parse_args()
    a.func(a)


if __name__ == '__main__':
    main()
