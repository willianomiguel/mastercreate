"""Porta 2b — Auditoria geométrica de SVG, textos e área segura em composições HyperFrames (inspirada no Archify).

Roda ANTES do `npx hyperframes render` (que leva 5–20 min) abrindo cada cena em Chromium headless 1920x1080,
avançando a timeline determinística (`window.__timelines[id]`) nos beats ativos e medindo no DOM/SVG real:

1. `runtime/erro-js`          — Erro de execução JS/GSAP na cena.
2. `layout/fora-area-segura`  — Texto, número, tag ou rótulo SVG saindo da área segura (x: 64..1856, y: 36..1036).
3. `layout/texto-cortado`     — Texto truncado por `overflow: hidden/clip` (`scrollWidth > clientWidth`).
4. `layout/colisao-texto`     — Dois textos/números visíveis sobrepostos no mesmo instante (`interseção >= 90 px²`).
5. `svg/rotulo-sobre-rota`    — Rótulo de texto atravessado por linha/seta/curva SVG sem fundo opaco (`label-to-route clearance`).

Devolve um recibo JSON estruturado (`diagnosticos[]` com `regra`, `cena`, `instante_s`, `sujeito`, `medida` e
`correcoes_suportadas`) e, opcionalmente (`--capturas`), salva quadros 1920x1080 anotados com as caixas de erro.

Uso:
    python scripts/porta_layout.py <PASTA_VIDEO_OU_EPISODIO_OU_HTML>
    python scripts/porta_layout.py episodio/video --capturas episodio/revisao/layout
"""
import argparse
import glob
import json
import os
import re
import sys
from pathlib import Path

SAFE_LEFT = 64
SAFE_RIGHT = 1856
SAFE_TOP = 36
SAFE_BOTTOM = 1036
VIEW_W = 1920
VIEW_H = 1080

GSAP_CDN = 'https://cdn.jsdelivr.net/npm/gsap@3.14.2/dist/gsap.min.js'

JS_MEDIR_CENA = r"""
(cfg) => {
  const SAFE = cfg.safe;
  const W = 1920, H = 1080;

  function visivel(el) {
    let cur = el;
    let opAcum = 1.0;
    while (cur && cur.nodeType === 1) {
      const st = window.getComputedStyle(cur);
      if (st.display === 'none' || st.visibility === 'hidden') return false;
      opAcum *= parseFloat(st.opacity || '1');
      if (opAcum < 0.22) return false;
      cur = cur.parentElement;
    }
    return true;
  }

  function temFundoOpacoProprio(el) {
    let cur = el;
    for (let k = 0; k < 2 && cur && cur.nodeType === 1 && cur.id !== 'root'; k++) {
      const st = window.getComputedStyle(cur);
      const bg = st.backgroundColor || '';
      const m = bg.match(/rgba?\((\d+),\s*(\d+),\s*(\d+)(?:,\s*([\d.]+))?\)/);
      if (m) {
        const a = m[4] === undefined ? 1.0 : parseFloat(m[4]);
        if (a >= 0.65) return true;
      }
      cur = cur.parentElement;
    }
    return false;
  }

  function idCurto(el) {
    if (el.id) return '#' + el.id;
    const tag = el.tagName.toLowerCase();
    const cls = (typeof el.className === 'string' && el.className.trim())
      ? '.' + el.className.trim().split(/\s+/).join('.')
      : '';
    const txt = (el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 28);
    return `${tag}${cls}["${txt}"]`;
  }

  function ehRodapeCredito(el) {
    const idc = ((el.id || '') + ' ' + (typeof el.className === 'string' ? el.className : '')).toLowerCase();
    return idc.includes('credit') || idc.includes('rodape');
  }

  // 1) Coleta caixas atômicas de texto (HTML + SVG <text>)
  const textos = [];
  const candidatos = Array.from(document.querySelectorAll('#root *'));

  for (const el of candidatos) {
    const tag = el.tagName.toLowerCase();
    if (['script', 'style', 'svg', 'g', 'defs', 'lineargradient', 'radialgradient', 'clippath', 'mask', 'canvas', 'video', 'img', 'tspan'].includes(tag)) {
      continue;
    }
    if (!visivel(el)) continue;

    let ehFolhaTexto = false;
    if (tag === 'text') {
      ehFolhaTexto = (el.textContent || '').trim().length > 0;
    } else {
      let textoDireto = '';
      for (const n of el.childNodes) {
        if (n.nodeType === 3) textoDireto += n.nodeValue;
      }
      const filhosElementos = Array.from(el.children);
      const soSpansInline = filhosElementos.length > 0 && filhosElementos.every(
        f => ['SPAN', 'B', 'STRONG', 'EM', 'I', 'SMALL', 'SUP', 'SUB'].includes(f.tagName)
          && window.getComputedStyle(f).position === 'static'
      );
      if (textoDireto.trim().length > 0 || soSpansInline) {
        // Evita duplicar span filho se o pai já agrupa spans inline (ex.: #s01-title ou contador numérico)
        const pai = el.parentElement;
        if (pai && pai.id !== 'root') {
          const filhosPai = Array.from(pai.children);
          const paiAgrupaInline = filhosPai.length > 0 && filhosPai.every(
            f => ['SPAN', 'B', 'STRONG', 'EM', 'I', 'SMALL', 'SUP', 'SUB'].includes(f.tagName)
              && window.getComputedStyle(f).position === 'static'
          );
          if (paiAgrupaInline && ['SPAN', 'B', 'STRONG', 'EM', 'I', 'SMALL', 'SUP', 'SUB'].includes(el.tagName)) {
            continue;
          }
        }
        ehFolhaTexto = (el.textContent || '').trim().length > 0;
      }
    }

    if (!ehFolhaTexto) continue;
    const r = el.getBoundingClientRect();
    if (r.width < 3 || r.height < 3) continue;

    const st = window.getComputedStyle(el);
    const ovX = st.overflowX || st.overflow || 'visible';
    const ovY = st.overflowY || st.overflow || 'visible';
    const cortado = (
      ((ovX === 'hidden' || ovX === 'clip') && el.scrollWidth > el.clientWidth + 6) ||
      ((ovY === 'hidden' || ovY === 'clip') && el.scrollHeight > el.clientHeight + 6)
    );

    textos.push({
      sel: idCurto(el),
      texto: (el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 60),
      tag,
      x: Math.round(r.left * 10) / 10,
      y: Math.round(r.top * 10) / 10,
      w: Math.round(r.width * 10) / 10,
      h: Math.round(r.height * 10) / 10,
      right: Math.round(r.right * 10) / 10,
      bottom: Math.round(r.bottom * 10) / 10,
      fundoOpaco: temFundoOpacoProprio(el),
      credito: ehRodapeCredito(el),
      cortado,
      scrollW: el.scrollWidth || 0,
      clientW: el.clientWidth || 0,
    });
  }

  // 2) Coleta rotas/setas/conectores SVG (<path>, <line>, <polyline>) para checar clearance contra rótulos
  const rotas = [];
  const geomEls = Array.from(document.querySelectorAll('#root svg path, #root svg line, #root svg polyline'));
  for (const g of geomEls) {
    if (!visivel(g)) continue;
    if (g.getAttribute('data-decorativo') === '1') continue;
    const st = window.getComputedStyle(g);
    const stroke = st.stroke;
    const sw = parseFloat(st.strokeWidth || '0');
    if (!stroke || stroke === 'none' || sw <= 0.4) continue;

    const fill = st.fill;
    const ehRotaExplicita = g.getAttribute('data-rota') === '1';
    const r = g.getBoundingClientRect();
    if (r.width < 2 && r.height < 2) continue;

    // Ignora polígonos/camadas preenchidas grandes (ex.: manto, oceano, bloco de rocha), a menos que marcados data-rota="1"
    const temFill = fill && fill !== 'none' && fill !== 'rgba(0, 0, 0, 0)' && fill !== 'transparent';
    if (temFill && !ehRotaExplicita && (r.width * r.height > 6500)) continue;

    if (typeof g.getTotalLength !== 'function') continue;
    let totalLen = 0;
    try { totalLen = g.getTotalLength(); } catch (e) { continue; }
    if (!isFinite(totalLen) || totalLen < 18) continue;

    const ctm = g.getScreenCTM();
    if (!ctm) continue;

    // Verifica se o path é fechado (ex.: círculo/caixa decorativa grande)
    const pIni = g.getPointAtLength(0).matrixTransform(ctm);
    const pFim = g.getPointAtLength(totalLen).matrixTransform(ctm);
    const fechado = Math.hypot(pFim.x - pIni.x, pFim.y - pIni.y) < 3.0;
    if (fechado && !ehRotaExplicita && (r.width > 50 && r.height > 50)) continue;

    const passo = Math.max(6, Math.min(14, totalLen / 80));
    const pts = [];
    for (let d = 0; d <= totalLen; d += passo) {
      const pt = g.getPointAtLength(d).matrixTransform(ctm);
      pts.push([Math.round(pt.x * 10) / 10, Math.round(pt.y * 10) / 10]);
    }
    const pLast = g.getPointAtLength(totalLen).matrixTransform(ctm);
    pts.push([Math.round(pLast.x * 10) / 10, Math.round(pLast.y * 10) / 10]);

    rotas.push({
      sel: idCurto(g),
      strokeWidth: sw,
      bbox: { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) },
      pts,
    });
  }

  const diags = [];

  // Regra A: Fora da área segura 1920x1080
  for (const t of textos) {
    const limTop = SAFE.top;
    const limBot = t.credito ? 1068 : SAFE.bottom;
    const limLeft = t.credito ? 24 : SAFE.left;
    const limRight = t.credito ? 1896 : SAFE.right;

    const violacoes = [];
    const fixes = {};
    if (t.x < limLeft) {
      violacoes.push(`x=${t.x} < ${limLeft}`);
      fixes.mover_x_min = limLeft;
    }
    if (t.right > limRight) {
      violacoes.push(`right=${t.right} > ${limRight}`);
      fixes.mover_x_para = Math.max(limLeft, Math.round(t.x - (t.right - limRight) - 12));
      fixes.ou_reduzir_max_width_px = Math.max(200, Math.round(limRight - Math.max(limLeft, t.x)));
    }
    if (t.y < limTop) {
      violacoes.push(`y=${t.y} < ${limTop}`);
      fixes.mover_y_min = limTop;
    }
    if (t.bottom > limBot) {
      violacoes.push(`bottom=${t.bottom} > ${limBot}`);
      fixes.mover_y_para = Math.max(limTop, Math.round(t.y - (t.bottom - limBot) - 12));
    }
    if (violacoes.length) {
      diags.push({
        regra: 'layout/fora-area-segura',
        sujeito: t.sel,
        texto: t.texto,
        caixa: { x: t.x, y: t.y, w: t.w, h: t.h, right: t.right, bottom: t.bottom },
        medida: violacoes.join(', '),
        correcoes_suportadas: fixes,
      });
    }

    if (t.cortado) {
      diags.push({
        regra: 'layout/texto-cortado',
        sujeito: t.sel,
        texto: t.texto,
        caixa: { x: t.x, y: t.y, w: t.w, h: t.h },
        medida: `scrollWidth=${t.scrollW}px > clientWidth=${t.clientW}px`,
        correcoes_suportadas: { aumentar_largura_px: t.scrollW + 16, ou_reduzir_fonte: true },
      });
    }
  }

  // Regra B: Colisão texto × texto
  for (let i = 0; i < textos.length; i++) {
    for (let j = i + 1; j < textos.length; j++) {
      const a = textos[i], b = textos[j];
      const ix0 = Math.max(a.x, b.x);
      const iy0 = Math.max(a.y, b.y);
      const ix1 = Math.min(a.right, b.right);
      const iy1 = Math.min(a.bottom, b.bottom);
      const iw = ix1 - ix0, ih = iy1 - iy0;
      if (iw > 4 && ih > 4 && (iw * ih) >= 90) {
        const moverB_abaixo = Math.round(a.bottom + 14);
        const moverB_acima = Math.round(a.y - b.h - 14);
        diags.push({
          regra: 'layout/colisao-texto',
          sujeito: `${a.sel} × ${b.sel}`,
          texto: `"${a.texto}" sobre "${b.texto}"`,
          caixa: { x: ix0, y: iy0, w: Math.round(iw), h: Math.round(ih) },
          caixa_a: { x: a.x, y: a.y, w: a.w, h: a.h },
          caixa_b: { x: b.x, y: b.y, w: b.w, h: b.h },
          medida: `interseção de ${Math.round(iw)}×${Math.round(ih)}px (${Math.round(iw * ih)} px²)`,
          correcoes_suportadas: {
            mover_segundo_y_abaixo: moverB_abaixo <= SAFE.bottom - b.h ? moverB_abaixo : undefined,
            mover_segundo_y_acima: moverB_acima >= SAFE.top ? moverB_acima : undefined,
            separacao_minima_px: 14,
          },
        });
      }
    }
  }

  // Regra C: Rótulo sobre rota/seta SVG (Archify label-to-route clearance)
  for (const t of textos) {
    if (t.fundoOpaco) continue; // pílula/tag com fundo sólido protege a leitura
    const pad = 3;
    const rx0 = t.x - pad, ry0 = t.y - pad, rx1 = t.right + pad, ry1 = t.bottom + pad;

    for (const rt of rotas) {
      // Filtro rápido de bbox
      if (rt.bbox.x > rx1 + 8 || (rt.bbox.x + rt.bbox.w) < rx0 - 8 ||
          rt.bbox.y > ry1 + 8 || (rt.bbox.y + rt.bbox.h) < ry0 - 8) {
        continue;
      }
      const ptsDentro = rt.pts.filter(p => p[0] >= rx0 && p[0] <= rx1 && p[1] >= ry0 && p[1] <= ry1);
      // Exige pelo menos 2 amostras (ou cruzamento real do interior) para não acusar ponta de linha que apenas aponta para a borda do rótulo
      const ptsMiolo = rt.pts.filter(
        p => p[0] >= t.x + 4 && p[0] <= t.right - 4 && p[1] >= t.y + 4 && p[1] <= t.bottom - 4
      );
      if (ptsDentro.length >= 2 && ptsMiolo.length >= 1) {
        const pCol = ptsMiolo[Math.floor(ptsMiolo.length / 2)];
        diags.push({
          regra: 'svg/rotulo-sobre-rota',
          sujeito: `${t.sel} × ${rt.sel}`,
          texto: t.texto,
          caixa: { x: t.x, y: t.y, w: t.w, h: t.h },
          ponto_colisao: { x: pCol[0], y: pCol[1] },
          medida: `linha/seta ${rt.sel} atravessa o miolo do texto "${t.texto}" em (${pCol[0]}, ${pCol[1]}) sem fundo opaco`,
          correcoes_suportadas: {
            deslocar_rotulo_y_acima_da_rota: Math.max(SAFE.top, Math.round(pCol[1] - t.h - 18)),
            deslocar_rotulo_y_abaixo_da_rota: Math.min(SAFE.bottom - t.h, Math.round(pCol[1] + 18)),
            deslocar_rotulo_x_direita_da_rota: Math.min(SAFE.right - t.w, Math.round(pCol[0] + 24)),
            ou_adicionar_pilula_fundo: 'rgba(8, 17, 31, 0.88)',
          },
        });
      }
    }
  }

  return { qtd_textos: textos.length, qtd_rotas_svg: rotas.length, diagnosticos: diags };
}
"""


def descobre_cenas(alvo: str):
    """Aceita pasta de episódio, pasta `video/`, pasta `compositions/` ou um `.html` direto."""
    p = os.path.abspath(alvo)
    if os.path.isfile(p) and p.lower().endswith('.html'):
        base_dir = os.path.dirname(p)
        if os.path.basename(base_dir).lower() == 'compositions':
            base_dir = os.path.dirname(base_dir)
        return base_dir, [{'id': Path(p).stem, 'arquivo': p, 'dur': None}]

    # Se apontou para a raiz do episódio, desce para `video/` se existir
    if os.path.isdir(os.path.join(p, 'video')):
        p = os.path.join(p, 'video')

    idx = os.path.join(p, 'index.html')
    comp_dir = os.path.join(p, 'compositions') if os.path.isdir(os.path.join(p, 'compositions')) else p

    duracoes = {}
    if os.path.isfile(idx):
        html_idx = open(idx, encoding='utf-8', errors='replace').read()
        for m in re.finditer(
            r'data-composition-src=["\']([^"\']+)["\'][^>]*?data-duration=["\']([\d.]+)["\']',
            html_idx,
        ):
            src_rel, dur_s = m.group(1), float(m.group(2))
            duracoes[os.path.normpath(os.path.join(p, src_rel))] = dur_s

    arqs = sorted(glob.glob(os.path.join(comp_dir, '*.html')))
    cenas = []
    for arq in arqs:
        nome = Path(arq).stem
        if nome.lower() == 'index':
            continue
        cenas.append({
            'id': nome,
            'arquivo': os.path.normpath(arq),
            'dur': duracoes.get(os.path.normpath(arq)),
        })
    return p, cenas


def monta_html_hospedeiro(html_cena: str, base_dir: str, sid: str) -> str:
    """Envolve um `<template>` HyperFrames (ou HTML puro) num palco 1920x1080 idêntico ao renderer."""
    base_uri = Path(base_dir).resolve().as_uri().rstrip('/') + '/'
    m = re.search(r'<template[^>]*>(.*)</template>', html_cena, flags=re.S | re.I)
    miolo = m.group(1) if m else html_cena

    # Se for documento HTML completo sem <template>, injeta apenas base se necessário
    if not m and '<html' in html_cena.lower():
        if '<base ' not in html_cena.lower():
            return re.sub(r'(<head[^>]*>)', rf'\1<base href="{base_uri}">', html_cena, count=1, flags=re.I)
        return html_cena

    return f"""<!doctype html>
<html lang="pt-BR">
<head>
  <meta charset="UTF-8">
  <base href="{base_uri}">
  <script src="{GSAP_CDN}"></script>
  <style>
    * {{ margin: 0; padding: 0; box-sizing: border-box; }}
    html, body {{ width: 1920px; height: 1080px; overflow: hidden; background: #08111f; }}
    #hf-stage {{ position: relative; width: 1920px; height: 1080px; overflow: hidden; }}
  </style>
  <script>
    window.__timelines = window.__timelines || {{}};
    window.__hf = window.__hf || {{ buildReady: {{}} }};
  </script>
</head>
<body>
  <div id="hf-stage" data-sid="{sid}">
    {miolo}
  </div>
</body>
</html>"""


def anota_captura_png(caminho_png: str, diags_cena: list, sid: str):
    """Desenha moldura da área segura + caixas vermelhas/âmbar dos problemas detectados."""
    from PIL import Image, ImageDraw, ImageFont

    with Image.open(caminho_png) as im:
        rgba = im.convert('RGBA')
    over = Image.new('RGBA', rgba.size, (0, 0, 0, 0))
    dr = ImageDraw.Draw(over)
    try:
        fnt = ImageFont.truetype('C:/Windows/Fonts/consolab.ttf', 22)
    except Exception:  # noqa: BLE001
        fnt = ImageFont.load_default()

    # Área segura pontilhada sutil
    dr.rectangle([SAFE_LEFT, SAFE_TOP, SAFE_RIGHT, SAFE_BOTTOM], outline=(56, 189, 248, 120), width=2)

    cores = {
        'svg/rotulo-sobre-rota': (249, 115, 22, 235),
        'layout/colisao-texto': (239, 68, 68, 235),
        'layout/fora-area-segura': (234, 179, 8, 235),
        'layout/texto-cortado': (236, 72, 153, 235),
    }
    for idx, d in enumerate(diags_cena, 1):
        cor = cores.get(d['regra'], (239, 68, 68, 235))
        cx = d.get('caixa')
        if cx:
            x0, y0 = int(cx['x']), int(cx['y'])
            x1, y1 = int(cx['x'] + cx['w']), int(cx['y'] + cx['h'])
            dr.rectangle([x0 - 4, y0 - 4, x1 + 4, y1 + 4], fill=(cor[0], cor[1], cor[2], 48), outline=cor, width=4)
            etiqueta = f"#{idx} {d['regra']}"
            ty = max(8, y0 - 32)
            tx = max(8, min(x0, VIEW_W - 380))
            dr.rectangle([tx, ty, tx + min(420, len(etiqueta) * 13 + 16), ty + 28], fill=(8, 17, 31, 235), outline=cor, width=2)
            dr.text((tx + 8, ty + 3), etiqueta, fill=(255, 255, 255, 255), font=fnt)
        pt = d.get('ponto_colisao')
        if pt:
            px, py = int(pt['x']), int(pt['y'])
            dr.ellipse([px - 10, py - 10, px + 10, py + 10], fill=(249, 115, 22, 220), outline=(255, 255, 255, 255), width=3)

    status_cor = (34, 197, 94, 230) if not diags_cena else (239, 68, 68, 230)
    selo = f"{sid} · {'APROVADO (0 colisões)' if not diags_cena else f'REPROVADO ({len(diags_cena)} falha(s))'}"
    dr.rectangle([20, 14, 28 + len(selo) * 13, 48], fill=(8, 17, 31, 230), outline=status_cor, width=2)
    dr.text((30, 19), selo, fill=(255, 255, 255, 255), font=fnt)

    comp = Image.alpha_composite(rgba, over).convert('RGB')
    comp.save(caminho_png, quality=92)


def auditar_layout(alvo: str, pasta_capturas: str | None = None, capturar_aprovadas: bool = False) -> dict:
    from playwright.sync_api import sync_playwright

    base_dir, cenas = descobre_cenas(alvo)
    if not cenas:
        return {
            'passou': False,
            'cenas_avaliadas': 0,
            'falhas': [f'nenhuma composição HTML encontrada em {alvo}'],
            'diagnosticos': [],
        }

    if pasta_capturas:
        os.makedirs(pasta_capturas, exist_ok=True)

    todos_diags = []
    resumo_cenas = []
    capturas_geradas = []

    with sync_playwright() as pw:
        browser = pw.chromium.launch(headless=True)
        context = browser.new_context(viewport={'width': VIEW_W, 'height': VIEW_H}, device_scale_factor=1)
        page = context.new_page()

        for info in cenas:
            sid = info['id']
            arq = info['arquivo']
            erros_js = []

            def on_err(exc, bucket=erros_js):
                bucket.append(str(exc))

            page.on('pageerror', on_err)
            html_bruto = open(arq, encoding='utf-8', errors='replace').read()
            html_final = monta_html_hospedeiro(html_bruto, base_dir, sid)
            page.set_content(html_final, wait_until='load')
            page.wait_for_timeout(60)

            dur_tl = page.evaluate(
                """(sid) => {
                    const tl = (window.__timelines && (window.__timelines[sid] || Object.values(window.__timelines)[0])) || null;
                    return tl && typeof tl.duration === 'function' ? tl.duration() : 0;
                }""",
                sid,
            )
            dur = float(info['dur'] or dur_tl or 5.0)

            # Amostra 3 momentos ativos antes do crossfade de saída (XF = 0.28s)
            fim_util = max(0.25, dur - 0.36)
            instantes = sorted({
                round(min(fim_util, max(0.2, dur * 0.35)), 2),
                round(min(fim_util, max(0.3, dur * 0.68)), 2),
                round(fim_util, 2),
            })

            diags_por_chave = {}
            pior_instante = instantes[-1]
            pior_qtd = -1
            max_textos, max_rotas = 0, 0

            for t_s in instantes:
                page.evaluate(
                    """([sid, t]) => {
                        const tl = (window.__timelines && (window.__timelines[sid] || Object.values(window.__timelines)[0])) || null;
                        if (tl && typeof tl.seek === 'function') tl.seek(t, false);
                    }""",
                    [sid, t_s],
                )
                page.wait_for_timeout(20)
                med = page.evaluate(
                    JS_MEDIR_CENA,
                    {'safe': {'left': SAFE_LEFT, 'right': SAFE_RIGHT, 'top': SAFE_TOP, 'bottom': SAFE_BOTTOM}},
                )
                max_textos = max(max_textos, med['qtd_textos'])
                max_rotas = max(max_rotas, med['qtd_rotas_svg'])
                if len(med['diagnosticos']) > pior_qtd:
                    pior_qtd = len(med['diagnosticos'])
                    pior_instante = t_s

                for d in med['diagnosticos']:
                    chave = (d['regra'], d['sujeito'])
                    if chave not in diags_por_chave:
                        diags_por_chave[chave] = {'cena': sid, 'instante_s': t_s, **d}

            for ej in erros_js:
                diags_por_chave[('runtime/erro-js', ej[:80])] = {
                    'cena': sid,
                    'instante_s': 0.0,
                    'regra': 'runtime/erro-js',
                    'sujeito': arq,
                    'medida': ej,
                    'correcoes_suportadas': {'corrigir_script_cena': True},
                }

            diags_cena = list(diags_por_chave.values())
            todos_diags.extend(diags_cena)

            if pasta_capturas and (diags_cena or capturar_aprovadas):
                page.evaluate(
                    """([sid, t]) => {
                        const tl = (window.__timelines && (window.__timelines[sid] || Object.values(window.__timelines)[0])) || null;
                        if (tl && typeof tl.seek === 'function') tl.seek(t, false);
                    }""",
                    [sid, pior_instante],
                )
                page.wait_for_timeout(25)
                out_png = os.path.join(pasta_capturas, f'{sid}_layout.png')
                page.screenshot(path=out_png)
                anota_captura_png(out_png, diags_cena, sid)
                capturas_geradas.append(out_png)

            resumo_cenas.append({
                'cena': sid,
                'duracao_s': round(dur, 2),
                'textos_medidos': max_textos,
                'rotas_svg_medidas': max_rotas,
                'problemas': len(diags_cena),
            })
            page.remove_listener('pageerror', on_err)

        browser.close()

    falhas = [f"[{d['cena']} @ {d['instante_s']}s] {d['regra']} em {d['sujeito']}: {d['medida']}" for d in todos_diags]
    return {
        'passou': len(todos_diags) == 0,
        'cenas_avaliadas': len(cenas),
        'total_problemas': len(todos_diags),
        'resumo_cenas': resumo_cenas,
        'diagnosticos': todos_diags,
        'falhas': falhas,
        'capturas': capturas_geradas,
    }


def main():
    ap = argparse.ArgumentParser(description='Porta 2b — Auditoria geométrica DOM/SVG de composições HyperFrames.')
    ap.add_argument('alvo', help='Pasta do episódio, pasta `video/`, `compositions/` ou arquivo `.html`')
    ap.add_argument('--capturas', help='Salva PNGs 1920x1080 anotados com caixas de colisão/área segura')
    ap.add_argument('--capturar-aprovadas', action='store_true', help='Com --capturas, salva também o PNG das cenas aprovadas')
    a = ap.parse_args()

    if not os.path.exists(a.alvo):
        print(json.dumps({'passou': False, 'falhas': [f'caminho não existe: {a.alvo}']}, ensure_ascii=False, indent=1))
        sys.exit(1)

    res = auditar_layout(a.alvo, pasta_capturas=a.capturas, capturar_aprovadas=a.capturar_aprovadas)
    print(json.dumps(res, ensure_ascii=False, indent=1))
    sys.exit(0 if res['passou'] else 1)


if __name__ == '__main__':
    main()
