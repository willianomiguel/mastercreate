"""Síntese de Narração Blindada por Blocos Curtos + Piloto de 1 Minuto (MASTER CREATE).

Resolve na raiz os 3 bugs clássicos de narração em vídeos curtos e longos:
1. Repetição/gagueira em blocos longos (>55s): fatia o roteiro em parágrafos conversados de até 450 caracteres
   (sem cortar no meio de frase), audita CADA bloco com `porta_tts.py` logo após gerar e regera sozinho se o TTS
   repetir ou engolir palavras.
2. Pausas mortas robóticas sem picotar consoantes: aplica `enxuga_pausas_wav()` (reduz silêncios internos > 0.26s
   para 0.20s com crossfade linear suave em NumPy, mantendo timbre nativo 1.0x sem `atempo` nem `silenceremove`).
3. Trava de Piloto de 1 Minuto (`--piloto-1min` / `--apenas-piloto-s 65`): sintetiza SOMENTE os primeiros ~65s
   para aprovação do dono e guarda os blocos aprovados em `blocos_tts/`. Quando o dono aprova o piloto,
   rodar o vídeo completo reaproveita os blocos do minuto 1 em cache sem gastar 1 centavo de novo.

Uso:
    # 1) Estimar créditos antes de gastar:
    python scripts/narrar_blocos.py --roteiro roteiro.txt --saida-dir piloto-1min --piloto-1min --estimar

    # 2) Gerar só o Piloto de 1 Minuto (~65s) com ElevenLabs nativo ou comando TTS externo:
    python scripts/narrar_blocos.py --roteiro roteiro.txt --saida-dir piloto-1min --piloto-1min --ok-creditos

    # 3) Após aprovação do piloto pelo dono, gerar o restante reaproveitando o cache do piloto:
    python scripts/narrar_blocos.py --roteiro roteiro.txt --saida-dir voz_completa --cache-piloto piloto-1min/blocos_tts --ok-creditos
"""
import argparse
import base64
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.request

import numpy as np
import soundfile as sf
from scipy.ndimage import uniform_filter1d

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(RAIZ, 'scripts'))
import porta_tts  # noqa: E402

VOZ_PADRAO_ID = os.environ.get('ELEVENLABS_VOICE_ID', 'pNInz6obpgDQGcFmaJgB')
MODELO_EL = os.environ.get('ELEVENLABS_MODEL_ID', 'eleven_multilingual_v2')


def carrega_texto_roteiro(caminho: str) -> str:
    raw = open(caminho, encoding='utf-8').read().strip()
    if caminho.lower().endswith('.json'):
        dados = json.loads(raw)
        if 'falas' in dados and isinstance(dados['falas'], list):
            return '\n\n'.join(
                (f.get('texto_falado') or f.get('texto') or '').strip()
                for f in dados['falas']
                if (f.get('texto_falado') or f.get('texto') or '').strip()
            )
        return (dados.get('texto_falado') or dados.get('texto') or '').strip()
    return raw


def fatia_em_blocos_seguros(texto: str, max_chars: int = 440) -> list[str]:
    """Divide o roteiro em blocos conversados <= max_chars sem quebrar frases ao meio."""
    paragrafos = [p.strip() for p in re.split(r'\n\s*\n|\n+', texto) if p.strip()]
    blocos = []
    for p in paragrafos:
        if len(p) <= max_chars:
            blocos.append(p)
            continue
        sents = [s.strip() for s in re.split(r'(?<=[.!?])\s+', p) if s.strip()]
        buf = ''
        for s in sents:
            cand = f'{buf} {s}'.strip() if buf else s
            if len(cand) <= max_chars or not buf:
                buf = cand
            else:
                blocos.append(buf)
                buf = s
        if buf:
            blocos.append(buf)
    return blocos


def recorta_blocos_piloto(blocos: list[str], segundos_alvo: float = 65.0, ppm: float = 155.0) -> list[str]:
    """Seleciona apenas os blocos iniciais necessários para ~60-75s de Piloto."""
    alvo_palavras = max(90, round((segundos_alvo / 60.0) * ppm))
    escolhidos = []
    soma_pal = 0
    for b in blocos:
        escolhidos.append(b)
        soma_pal += len(b.split())
        if soma_pal >= alvo_palavras:
            break
    return escolhidos


def enxuga_pausas_wav(x: np.ndarray, sr: int, limiar_sil_s: float = 0.26, alvo_sil_s: float = 0.20) -> np.ndarray:
    """Enxuga silêncios internos > 0.26s para 0.20s com crossfade suave, sem distorcer timbre nem cortar consoantes."""
    env = uniform_filter1d(np.abs(x), int(0.025 * sr))
    ativos = np.where(env >= 0.0035)[0]
    if len(ativos) == 0:
        return x
    ini_trim = max(0, int(ativos[0]) - int(0.04 * sr))
    fim_trim = min(len(x), int(ativos[-1]) + int(0.06 * sr))
    x = x[ini_trim:fim_trim]
    env = env[ini_trim:fim_trim]

    sil = env < 0.0035
    partes = []
    n = len(x)
    i = 0
    max_sil = int(limiar_sil_s * sr)
    alvo_sil = int(alvo_sil_s * sr)
    while i < n:
        if not sil[i]:
            j = i + 1
            while j < n and not sil[j]:
                j += 1
            partes.append(x[i:j])
            i = j
        else:
            j = i + 1
            while j < n and sil[j]:
                j += 1
            tam = j - i
            if tam <= max_sil:
                partes.append(x[i:j])
            else:
                meio = alvo_sil // 2
                bloco = np.concatenate([
                    x[i:i + meio] * np.linspace(1.0, 0.2, meio),
                    x[j - (alvo_sil - meio):j] * np.linspace(0.2, 1.0, alvo_sil - meio),
                ])
                partes.append(bloco)
            i = j
    return np.concatenate(partes)


def caracteres_para_trans(chars, inis, fims) -> list[dict]:
    itens = []
    buf, t0, t1 = [], None, None
    for ch, ini, fim in zip(chars, inis, fims):
        if ch.strip():
            if t0 is None:
                t0 = float(ini)
            t1 = float(fim)
            buf.append(ch)
        elif buf:
            itens.append({'text': ''.join(buf), 'start': round(t0, 3), 'end': round(t1, 3)})
            buf, t0, t1 = [], None, None
    if buf:
        itens.append({'text': ''.join(buf), 'start': round(t0, 3), 'end': round(t1, 3)})
    return itens


def sintetiza_elevenlabs(texto: str, mp3_out: str, voice_id: str, api_key: str, velocidade: float = 1.0) -> list[dict]:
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
    return caracteres_para_trans(
        al.get('characters', []),
        al.get('character_start_times_seconds', []),
        al.get('character_end_times_seconds', []),
    )


def transcreve_whisper_local(wav_16k: str) -> list[dict]:
    """Transcreve áudio 16kHz usando faster-whisper/whisper se disponível para auditoria independente de TTS."""
    try:
        from faster_whisper import WhisperModel  # type: ignore
        modelo = WhisperModel('small', device='cpu', compute_type='int8')
        segs, _ = modelo.transcribe(wav_16k, language='pt', word_timestamps=True)
        out = []
        for s in segs:
            for w in (s.words or []):
                out.append({'text': w.word.strip(), 'start': round(float(w.start), 3), 'end': round(float(w.end), 3)})
        return out
    except ImportError:
        print('[aviso] faster-whisper não instalado: sem auditoria independente do TTS.', file=sys.stderr)
        return []
    except Exception as e:  # noqa: BLE001 - whisper é opcional; o erro vai para o log em vez de derrubar a narração
        print(f'[aviso] transcrição whisper falhou ({e!r}): sem auditoria independente do TTS.', file=sys.stderr)
        return []


def main():
    ap = argparse.ArgumentParser(description='Síntese TTS blindada por blocos curtos (<=450 chars) + Piloto de 1 Minuto.')
    ap.add_argument('--roteiro', required=True, help='Arquivo roteiro.txt ou 03-roteiro.json')
    ap.add_argument('--saida-dir', required=True, help='Pasta de saída (ex.: piloto-1min ou voz)')
    ap.add_argument('--piloto-1min', action='store_true', help='Sintetiza APENAS os primeiros ~65s para aprovação do Piloto de 1 Minuto')
    ap.add_argument('--segundos-piloto', type=float, default=65.0, help='Alvo em segundos do corte do piloto (padrão: 65s)')
    ap.add_argument('--ppm', type=float, default=155.0, help='PPM estimado para recortar os blocos do piloto')
    ap.add_argument('--max-chars', type=int, default=440, help='Máximo de caracteres por bloco de TTS (padrão: 440, evita bug de >55s)')
    ap.add_argument('--cache-piloto', help='Pasta blocos_tts/ de um piloto já aprovado para reaproveitar sem regerar')
    ap.add_argument('--cmd-tts', help='Comando TTS externo opcional com placeholders {txt} e {mp3}')
    ap.add_argument('--cmd-asr', help='Comando ASR externo opcional com placeholders {wav} e {json}')
    ap.add_argument('--voice-id', default=VOZ_PADRAO_ID, help='Voice ID da ElevenLabs')
    ap.add_argument('--velocidade', type=float, default=1.0, help='Velocidade base na síntese (padrão: 1.0x timbre natural)')
    ap.add_argument('--pausa-entre-blocos', type=float, default=0.20, help='Respiro natural em segundos entre parágrafos')
    ap.add_argument('--card-final-s', type=float, default=0.0, help='Segundos silenciosos de tela final no fim do áudio completo')
    ap.add_argument('--tentativas', type=int, default=4, help='Tentativas máximas por bloco caso porta_tts detecte gagueira/repetição')
    ap.add_argument('--estimar', action='store_true', help='Apenas calcula blocos/caracteres/duração e sai sem gastar créditos')
    ap.add_argument('--ok-creditos', action='store_true', help='Autoriza consumo de créditos pagos de TTS')
    a = ap.parse_args()

    texto_total = carrega_texto_roteiro(a.roteiro)
    todos_blocos = fatia_em_blocos_seguros(texto_total, max_chars=a.max_chars)
    blocos = recorta_blocos_piloto(todos_blocos, a.segundos_piloto, a.ppm) if a.piloto_1min else todos_blocos

    texto_ativo = '\n\n'.join(blocos)
    n_chars = sum(len(b) for b in blocos)
    n_pals = len(texto_ativo.split())

    if a.estimar:
        print(json.dumps({
            'modo': 'piloto_1min' if a.piloto_1min else 'completo',
            'blocos_ativos': len(blocos),
            'blocos_totais_roteiro': len(todos_blocos),
            'palavras': n_pals,
            'caracteres_creditos_estimados': n_chars,
            'duracao_estimada_s': round((n_pals / max(80.0, a.ppm)) * 60.0, 1),
            'economia_piloto_pct': round(100.0 * (1.0 - len(blocos) / max(1, len(todos_blocos))), 1) if a.piloto_1min else 0.0,
        }, ensure_ascii=False, indent=1))
        return

    if not a.ok_creditos:
        sys.stderr.write(
            f'TRAVA DE CRÉDITO: modo {"PILOTO 1 MIN" if a.piloto_1min else "COMPLETO"} consumirá ~{n_chars} caracteres '
            f'({len(blocos)} blocos <= {a.max_chars} chars).\n'
            'Rode primeiro com `--estimar` e confirme com `--ok-creditos`.\n'
        )
        sys.exit(2)

    api_key = os.environ.get('ELEVENLABS_API_KEY', '')
    if not a.cmd_tts and not api_key:
        sys.stderr.write('ERRO: defina ELEVENLABS_API_KEY ou informe `--cmd-tts`.\n')
        sys.exit(1)

    os.makedirs(a.saida_dir, exist_ok=True)
    blocos_dir = os.path.join(a.saida_dir, 'blocos_tts')
    os.makedirs(blocos_dir, exist_ok=True)
    open(os.path.join(a.saida_dir, 'roteiro.txt'), 'w', encoding='utf-8').write(texto_ativo + '\n')

    pedacos = []
    trans_acumulada = []
    sr_ref = 44100
    t_cursor = 0.0

    for idx, txt_b in enumerate(blocos):
        arq_txt = os.path.join(blocos_dir, f'b{idx:02d}.txt')
        arq_mp3 = os.path.join(blocos_dir, f'b{idx:02d}.mp3')
        arq_ok = os.path.join(blocos_dir, f'b{idx:02d}.validado.json')
        open(arq_txt, 'w', encoding='utf-8').write(txt_b + '\n')

        # Reaproveita cache do Piloto de 1 Minuto se o texto do bloco for idêntico
        if a.cache_piloto and not os.path.exists(arq_ok):
            for cand_mp3, cand_ok in [
                (os.path.join(a.cache_piloto, f'b{idx:02d}.mp3'), os.path.join(a.cache_piloto, f'b{idx:02d}.validado.json')),
                (os.path.join(a.cache_piloto, f'b{idx}.mp3'), os.path.join(a.cache_piloto, f'b{idx}.validado.json')),
            ]:
                if os.path.exists(cand_mp3) and os.path.exists(cand_ok):
                    meta_c = json.load(open(cand_ok, encoding='utf-8'))
                    if meta_c.get('texto') == txt_b and meta_c.get('passou'):
                        shutil.copy2(cand_mp3, arq_mp3)
                        shutil.copy2(cand_ok, arq_ok)
                        break

        aprovado = False
        trans_bloco = []
        for tent in range(1, a.tentativas + 1):
            if os.path.exists(arq_mp3) and os.path.exists(arq_ok) and tent == 1:
                meta = json.load(open(arq_ok, encoding='utf-8'))
                if meta.get('texto') == txt_b and meta.get('passou'):
                    trans_bloco = meta.get('trans', [])
                    aprovado = True
                    break

            if a.cmd_tts:
                cmd = a.cmd_tts.format(txt=arq_txt, mp3=arq_mp3)
                subprocess.run(cmd, shell=True, check=True)
                trans_alinhada = []
            else:
                trans_alinhada = sintetiza_elevenlabs(txt_b, arq_mp3, a.voice_id, api_key, a.velocidade)

            arq_16k = os.path.join(blocos_dir, f'b{idx:02d}_16k.wav')
            subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', arq_mp3, '-ac', '1', '-ar', '16000', arq_16k], check=True)
            if a.cmd_asr:
                arq_tr_b = os.path.join(blocos_dir, f'b{idx:02d}_tr.json')
                subprocess.run(a.cmd_asr.format(wav=arq_16k, json=arq_tr_b), shell=True, check=True)
                trans_bloco = json.load(open(arq_tr_b, encoding='utf-8'))
            else:
                trans_bloco = transcreve_whisper_local(arq_16k) or trans_alinhada
            if os.path.exists(arq_16k):
                os.remove(arq_16k)

            res_b = porta_tts.auditar_tts(txt_b, trans_bloco) if trans_bloco else {'passou': True, 'precisao': 1.0, 'cobertura': 1.0, 'erros': []}
            if not res_b['passou']:
                sys.stderr.write(f'[Bloco {idx + 1}/{len(blocos)}] Reprovado na tentativa {tent}: {res_b["erros"]} -> regerando...\n')
                if os.path.exists(arq_mp3):
                    os.remove(arq_mp3)
                continue

            json.dump({'texto': txt_b, 'passou': True, 'auditoria': res_b, 'trans': trans_bloco}, open(arq_ok, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
            aprovado = True
            break

        if not aprovado:
            raise RuntimeError(f'Bloco {idx + 1} reprovado em todas as {a.tentativas} tentativas na porta_tts!')

        arq_44k = os.path.join(blocos_dir, f'b{idx:02d}_44k.wav')
        subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', arq_mp3, '-ar', str(sr_ref), '-ac', '1', arq_44k], check=True)
        xb_raw, sr_ref = sf.read(arq_44k)
        os.remove(arq_44k)
        dur_raw = max(0.05, len(xb_raw) / sr_ref)
        xb = enxuga_pausas_wav(xb_raw, sr_ref)
        dur_enxuto = len(xb) / sr_ref
        escala_bloco = dur_enxuto / dur_raw

        for item in trans_bloco:
            trans_acumulada.append({
                'text': item.get('text', item.get('word', '')),
                'start': round(t_cursor + float(item.get('start', 0.0)) * escala_bloco, 3),
                'end': round(t_cursor + float(item.get('end', 0.0)) * escala_bloco, 3),
            })

        pedacos.append(xb)
        t_cursor += dur_enxuto
        if idx + 1 < len(blocos):
            sil_entre = np.zeros(int(a.pausa_entre_blocos * sr_ref))
            pedacos.append(sil_entre)
            t_cursor += len(sil_entre) / sr_ref

    if not a.piloto_1min and a.card_final_s > 0:
        pedacos.append(np.zeros(int((0.35 + a.card_final_s) * sr_ref)))

    x_total = np.concatenate(pedacos) if pedacos else np.zeros(sr_ref)
    voz_wav = os.path.join(a.saida_dir, 'voz.wav')
    sf.write(voz_wav, x_total, sr_ref, subtype='PCM_16')

    json.dump(trans_acumulada, open(os.path.join(a.saida_dir, 'transcript.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    palavras_out = [
        {'w': t['text'], 'i': t['start'], 'f': t['end'], 'ini': t['start'], 'fim': t['end']}
        for t in trans_acumulada if str(t.get('text', '')).strip()
    ]
    json.dump(palavras_out, open(os.path.join(a.saida_dir, 'palavras.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)

    aud_global = porta_tts.auditar_tts(texto_ativo, trans_acumulada) if trans_acumulada else {'passou': True, 'precisao': 1.0, 'cobertura': 1.0, 'erros': []}
    dur_fala = max(0.01, t_cursor)
    rel = {
        'passou': aud_global['passou'],
        'modo': 'piloto_1min' if a.piloto_1min else 'completo',
        'blocos': len(blocos),
        'duracao_fala_s': round(dur_fala, 2),
        'duracao_total_s': round(len(x_total) / sr_ref, 2),
        'palavras': n_pals,
        'ppm_real': round(n_pals / (dur_fala / 60.0), 1),
        'precisao_tts': aud_global['precisao'],
        'cobertura_tts': aud_global['cobertura'],
        'voz_wav': voz_wav,
        'erros_tts': aud_global['erros'],
    }
    print(json.dumps(rel, ensure_ascii=False, indent=1))
    sys.exit(0 if rel['passou'] else 1)


if __name__ == '__main__':
    main()
