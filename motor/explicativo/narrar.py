"""Narração alinhada palavra por palavra (Etapa 5).

Padrão de produção: ElevenLabs (voz Marcelo Costa, alinhamento nativo de caracteres -> palavras),
exigindo estimativa prévia de créditos e confirmação `--ok-creditos` (regra de ouro do SKILL.md).
Modo opcional `--rascunho-gratis`: usa edge-tts APENAS para testar tempos antes de gastar créditos
(grava trava `.rascunho_voz` para impedir publicação acidental com voz robótica).

Saída em `<EP>/voz/`: `voz.wav` (tratada a -16 LUFS), `palavras.json`, `falas.json`.

Uso:
    python narrar.py --ep CAMINHO_DO_EPISODIO --estimar
    python narrar.py --ep CAMINHO_DO_EPISODIO --ok-creditos
    python narrar.py --ep CAMINHO_DO_EPISODIO --rascunho-gratis
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import urllib.request

SR = 48000
GAP = 0.26      # pausa curta entre falas do mesmo bloco
RESPIRO = 0.65  # respiro nas viradas de bloco/beat
VOZ_PADRAO_ID = os.environ.get('ELEVENLABS_VOICE_ID', 'pNInz6obpgDQGcFmaJgB')  # sobrescreva com o ID do Marcelo Costa no .env
MODELO_EL = os.environ.get('ELEVENLABS_MODEL_ID', 'eleven_multilingual_v2')


def dur(f):
    return float(
        subprocess.check_output(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', f])
        .decode()
        .strip()
    )


def caracteres_para_palavras(chars, inis, fims):
    palavras = []
    buf, t0, t1 = [], None, None
    for ch, ini, fim in zip(chars, inis, fims):
        if ch.strip():
            if t0 is None:
                t0 = float(ini)
            t1 = float(fim)
            buf.append(ch)
        elif buf:
            palavras.append({'w': ''.join(buf), 'ini': round(t0, 3), 'fim': round(t1, 3)})
            buf, t0, t1 = [], None, None
    if buf:
        palavras.append({'w': ''.join(buf), 'ini': round(t0, 3), 'fim': round(t1, 3)})
    return palavras


def sintetiza_elevenlabs(texto, mp3_out, voice_id, api_key, velocidade=1.05):
    url = f'https://api.elevenlabs.io/v1/text-to-speech/{voice_id}/with-timestamps'
    corpo = {
        'text': texto,
        'model_id': MODELO_EL,
        'voice_settings': {'stability': 0.52, 'similarity_boost': 0.78, 'speed': velocidade},
    }
    req = urllib.request.Request(
        url,
        data=json.dumps(corpo).encode('utf-8'),
        headers={'Content-Type': 'application/json', 'xi-api-key': api_key},
    )
    resp = json.loads(urllib.request.urlopen(req, timeout=120).read().decode('utf-8'))
    open(mp3_out, 'wb').write(base64.b64decode(resp['audio_base64']))
    al = resp.get('alignment') or {}
    return caracteres_para_palavras(
        al.get('characters', []),
        al.get('character_start_times_seconds', []),
        al.get('character_end_times_seconds', []),
    )


def sintetiza_edge_rascunho(texto, mp3_out, rate='+12%'):
    import asyncio
    import edge_tts

    async def _run():
        c = edge_tts.Communicate(texto, 'pt-BR-AntonioNeural', rate=rate, boundary='WordBoundary')
        pals = []
        with open(mp3_out, 'wb') as f:
            async for ch in c.stream():
                if ch['type'] == 'audio':
                    f.write(ch['data'])
                elif ch['type'] == 'WordBoundary':
                    pals.append({'w': ch['text'], 'ini': round(ch['offset'] / 1e7, 3), 'fim': round((ch['offset'] + ch['duration']) / 1e7, 3)})
        return pals

    return asyncio.run(_run())


def main():
    ap = argparse.ArgumentParser(description='Narração alinhada (ElevenLabs produção / edge-tts rascunho).')
    ap.add_argument('--ep', required=True, help='Pasta raiz do episódio')
    ap.add_argument('--roteiro', help='Caminho de 03-roteiro.json (padrão: <EP>/03-roteiro.json)')
    ap.add_argument('--voice-id', default=VOZ_PADRAO_ID, help='Voice ID da ElevenLabs (Marcelo Costa)')
    ap.add_argument('--velocidade', type=float, default=1.05, help='Velocidade na ElevenLabs (1.05 ≈ ~180 ppm no explicativo)')
    ap.add_argument('--estimar', action='store_true', help='Apenas calcula caracteres/créditos e sai sem gastar nada')
    ap.add_argument('--ok-creditos', action='store_true', help='Confirma autorização do dono para gastar créditos ElevenLabs')
    ap.add_argument('--rascunho-gratis', action='store_true', help='Usa edge-tts APENAS para rascunho de tempo (proibido publicar)')
    a = ap.parse_args()

    ep = os.path.abspath(a.ep)
    arq_rot = a.roteiro or os.path.join(ep, '03-roteiro.json')
    rot = json.load(open(arq_rot, encoding='utf-8'))
    falas_in = rot['falas']
    total_chars = sum(len((x.get('texto_falado') or x.get('texto') or '').strip()) for x in falas_in)
    total_pals = sum(len((x.get('texto_falado') or x.get('texto') or '').split()) for x in falas_in)

    if a.estimar:
        print(json.dumps({
            'falas': len(falas_in),
            'palavras': total_pals,
            'caracteres_creditos_estimados': total_chars,
            'duracao_estimada_min': round(total_pals / 180.0, 2),
        }, ensure_ascii=False, indent=1))
        return

    if not a.rascunho_gratis and not a.ok_creditos:
        sys.stderr.write(
            f'TRAVA DE CRÉDITO: esta narração consumirá ~{total_chars} caracteres na ElevenLabs.\n'
            f'Mostre a estimativa ao dono e rode novamente com `--ok-creditos` (ou use `--rascunho-gratis` só p/ teste).\n'
        )
        sys.exit(2)

    api_key = os.environ.get('ELEVENLABS_API_KEY', '')
    if not a.rascunho_gratis and not api_key:
        sys.stderr.write('ERRO: defina ELEVENLABS_API_KEY no ambiente para gerar a voz oficial.\n')
        sys.exit(1)

    pasta_voz = os.path.join(ep, 'voz')
    os.makedirs(os.path.join(pasta_voz, 'falas'), exist_ok=True)

    t, lista_wavs, todas_palavras, falas_out, beat_ant = 0.0, [], [], [], None
    for i, x in enumerate(falas_in):
        texto = (x.get('texto_falado') or x.get('texto') or '').strip()
        mp3 = os.path.join(pasta_voz, 'falas', f"{x['id']}.mp3")
        wav = mp3[:-4] + '.wav'
        if a.rascunho_gratis:
            pal = sintetiza_edge_rascunho(texto, mp3)
        else:
            pal = sintetiza_elevenlabs(texto, mp3, a.voice_id, api_key, a.velocidade)
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', mp3, '-ar', str(SR), '-ac', '1', wav], check=True)
        beat = x.get('beat') or x.get('bloco') or 'corpo'
        if i:
            t += RESPIRO if beat != beat_ant else GAP
        d = dur(wav)
        falas_out.append({'id': x['id'], 'beat': beat, 'ini': round(t, 3), 'fim': round(t + d, 3), 'texto': x.get('texto', texto)})
        for p in pal:
            todas_palavras.append({'f': x['id'], 'w': p['w'], 'ini': round(t + p['ini'], 3), 'fim': round(t + p['fim'], 3)})
        lista_wavs.append((t, wav))
        t += d
        beat_ant = beat

    ins, flt = [], []
    for k, (ini, wav) in enumerate(lista_wavs):
        ins += ['-i', wav]
        ms = int(ini * 1000)
        flt.append(f'[{k}]adelay={ms}|{ms}[a{k}]')
    # Trata a voz: corta subgrave (<80Hz), atenua sibilância, comprime de leve e normaliza a -16 LUFS
    cadeia_voz = 'highpass=f=80,acompressor=threshold=-18dB:ratio=2.5:attack=8:release=120,loudnorm=I=-16:TP=-1.5:LRA=9'
    flt.append(''.join(f'[a{k}]' for k in range(len(lista_wavs))) + f'amix=inputs={len(lista_wavs)}:normalize=0,{cadeia_voz},apad=pad_dur=0.1[o]')

    saida_wav = os.path.join(pasta_voz, 'voz.wav')
    subprocess.run(
        ['ffmpeg', '-v', 'error', '-y', *ins, '-filter_complex', ';'.join(flt), '-map', '[o]', '-t', f'{t + 0.08:.3f}', '-ar', str(SR), '-ac', '1', saida_wav],
        check=True,
    )
    json.dump(todas_palavras, open(os.path.join(pasta_voz, 'palavras.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    json.dump(falas_out, open(os.path.join(pasta_voz, 'falas.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)

    trava_rascunho = os.path.join(pasta_voz, '.rascunho_voz')
    if a.rascunho_gratis:
        open(trava_rascunho, 'w', encoding='utf-8').write('edge-tts rascunho: NAO PUBLICAR\n')
    elif os.path.exists(trava_rascunho):
        os.remove(trava_rascunho)

    ppm = len(todas_palavras) / max(0.01, t / 60.0)
    print(json.dumps({'duracao_s': round(t, 2), 'palavras': len(todas_palavras), 'ppm': round(ppm, 1), 'rascunho': a.rascunho_gratis}, ensure_ascii=False))


if __name__ == '__main__':
    main()
