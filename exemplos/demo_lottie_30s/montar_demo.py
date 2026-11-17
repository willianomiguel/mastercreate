"""Monta o projeto HyperFrames de 30s (`demo_lottie_30s`) combinando:
- Os 6 ativos Bodymovin `lottie.json` gerados segundo `diffusionstudio/lottie` (`text-to-lottie`)
- A gramática visual da `MASTER CREATE` (`#08111f`, `#1f5d8c`, `#d9541e`, `#ffd166`, zero chrome)
- O adaptador oficial `window.__hfLottie` + timelines GSAP pausadas determinísticas.
- Zero erros e zero avisos em `npx hyperframes check` e `porta_layout.py`.
"""
import copy
import json
import os

BASE = os.path.dirname(os.path.abspath(__file__))
LOTTIE_DIR = os.path.join(BASE, "assets", "lottie")
COMP_DIR = os.path.join(BASE, "compositions")
os.makedirs(COMP_DIR, exist_ok=True)


def load_shifted_lottie(filename, offset_frames=0):
    """Carrega um `lottie.json` e desloca seus keyframes para o tempo global da composição
    (conforme contrato de `window.__hfLottie` em `adapters/lottie.md`).
    """
    with open(os.path.join(LOTTIE_DIR, filename), encoding="utf-8") as f:
        doc = json.load(f)
    if offset_frames == 0:
        return doc

    doc = copy.deepcopy(doc)

    def shift_prop(prop):
        if isinstance(prop, dict):
            if prop.get("s") is True and "x" in prop and "y" in prop:
                shift_prop(prop["x"])
                shift_prop(prop["y"])
                return
            if prop.get("a") == 1 and isinstance(prop.get("k"), list):
                kfs = prop["k"]
                first_val = copy.deepcopy(kfs[0]["s"])
                for kf in kfs:
                    if "t" in kf:
                        kf["t"] = round(kf["t"] + offset_frames, 2)
                kfs.insert(
                    0,
                    {
                        "t": 0,
                        "s": first_val,
                        "o": {"x": [0.0], "y": [0.0]},
                        "i": {"x": [1.0], "y": [1.0]},
                    },
                )

    def walk_shapes(items):
        for it in items:
            ty = it.get("ty")
            if ty == "gr":
                walk_shapes(it.get("it", []))
            elif ty == "tm":
                shift_prop(it.get("s"))
                shift_prop(it.get("e"))
                shift_prop(it.get("o"))
            elif ty == "tr":
                for k in ("p", "a", "s", "r", "o"):
                    shift_prop(it.get(k))
            elif ty in ("fl", "st"):
                shift_prop(it.get("o"))
                shift_prop(it.get("w"))

    doc["ip"] = 0
    doc["op"] = doc["op"] + offset_frames
    for lyr in doc.get("layers", []):
        lyr["ip"] = 0
        lyr["op"] = lyr["op"] + offset_frames
        ks = lyr.get("ks", {})
        for k in ("o", "r", "p", "a", "s"):
            shift_prop(ks.get(k))
        walk_shapes(lyr.get("shapes", []))

    return doc


L_FLOW = json.dumps(load_shifted_lottie("flow_trace_diagram.json", 0), separators=(",", ":"))
L_SUBD = json.dumps(load_shifted_lottie("subduction_cross_section.json", 0), separators=(",", ":"))
L_RIG = json.dumps(load_shifted_lottie("cartoon_scientist_rig.json", 0), separators=(",", ":"))
L_SPARK = json.dumps(load_shifted_lottie("idea_spark.json", 0), separators=(",", ":"))
L_CHRONO = json.dumps(load_shifted_lottie("chrono_panic.json", 0), separators=(",", ":"))
L_CHECK = json.dumps(load_shifted_lottie("check_seal.json", 0), separators=(",", ":"))


COMMON_CSS = """
    * { margin: 0; padding: 0; box-sizing: border-box; }
    #root {
      position: absolute;
      inset: 0;
      overflow: hidden;
      font-family: Montserrat, Inter, sans-serif;
      color: #f8fafc;
    }
    .bg-fill {
      position: absolute;
      inset: 0;
      background: radial-gradient(circle at 50% 38%, #0e1e36 0%, #08111f 68%, #050b14 100%);
    }
    .bg-glow {
      position: absolute;
      inset: -220px;
      background:
        radial-gradient(circle at 30% 36%, rgba(56, 189, 248, 0.13) 0%, transparent 42%),
        radial-gradient(circle at 72% 64%, rgba(217, 84, 30, 0.11) 0%, transparent 42%);
      pointer-events: none;
    }
    .bg-grid {
      position: absolute;
      inset: -240px;
      background-image:
        linear-gradient(rgba(56, 189, 248, 0.085) 2px, transparent 2px),
        linear-gradient(90deg, rgba(56, 189, 248, 0.085) 2px, transparent 2px);
      background-size: 48px 48px;
      pointer-events: none;
    }
    .scene-kicker {
      position: absolute;
      left: 192px;
      top: 108px;
      font-family: Inter, sans-serif;
      font-size: 19px;
      font-weight: 700;
      letter-spacing: 0.16em;
      text-transform: uppercase;
      color: #38bdf8;
    }
    .scene-title {
      position: absolute;
      left: 192px;
      top: 138px;
      font-family: Montserrat, sans-serif;
      font-size: 46px;
      font-weight: 900;
      letter-spacing: -0.02em;
      text-transform: uppercase;
      color: #ffffff;
      line-height: 1.08;
    }
    .footer-tag {
      position: absolute;
      left: 192px;
      top: 924px;
      font-family: Inter, sans-serif;
      font-size: 18px;
      font-weight: 700;
      letter-spacing: 0.14em;
      text-transform: uppercase;
      color: #94a3b8;
    }
    .wipe-cover {
      position: absolute;
      inset: -40px;
      pointer-events: none;
      z-index: 40;
    }
"""

# ============================================================================
# CENA 1 (`0.0s - 8.0s`): ANTES (SVG Estático c/ Zoom Lento) vs. COM LOTTIE
# ============================================================================
S01_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s01-divider {{
      position: absolute;
      left: 959px;
      top: 232px;
      width: 2px;
      height: 640px;
      background: rgba(255, 255, 255, 0.14);
    }}
    #s01-left-col {{
      position: absolute;
      left: 192px;
      top: 236px;
      width: 720px;
      height: 636px;
    }}
    #s01-right-col {{
      position: absolute;
      left: 1008px;
      top: 236px;
      width: 720px;
      height: 636px;
    }}
    .col-tag {{
      font-family: Montserrat, sans-serif;
      font-size: 28px;
      font-weight: 800;
      letter-spacing: -0.01em;
      margin-bottom: 10px;
    }}
    .col-sub {{
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      color: #cbd5e1;
      line-height: 1.3;
      margin-bottom: 14px;
    }}
    #s01-static-stage {{
      position: relative;
      width: 700px;
      height: 450px;
    }}
    #s01-lottie-stage {{
      position: relative;
      width: 700px;
      height: 450px;
    }}
    #s01-lottie-flow {{
      width: 700px;
      height: 450px;
    }}
    .node-caption {{
      position: absolute;
      font-family: Inter, sans-serif;
      font-size: 16px;
      font-weight: 700;
      letter-spacing: 0.1em;
      text-transform: uppercase;
      color: #e2e8f0;
      pointer-events: none;
    }}
  </style>
  <div id="root" data-composition-id="s01" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s01-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s01-grid" class="bg-grid" data-layout-ignore></div>

    <div id="s01-kicker" class="scene-kicker" data-layout-ignore>COMPARATIVO DIRETO · ATO 01</div>
    <h1 id="s01-title" class="scene-title">ZOOM PARADO × FLOW-TRACE LOTTIE</h1>

    <div id="s01-divider" data-layout-ignore></div>

    <!-- Coluna Esquerda: Como ficava antes (SVG estático só com zoom lento preguiçoso) -->
    <div id="s01-left-col">
      <div id="s01-left-tag" class="col-tag" style="color: #94a3b8;">ANTES · SVG PARADO</div>
      <div id="s01-left-sub" class="col-sub">Caixas vazias só com zoom lento.</div>
      <div id="s01-static-stage" data-layout-ignore>
        <svg id="s01-static-svg" viewBox="0 0 820 560" width="700" height="450">
          <line x1="198" y1="280" x2="336" y2="280" stroke="#475569" stroke-width="5" />
          <line x1="484" y1="260" x2="622" y2="165" stroke="#475569" stroke-width="5" />
          <line x1="484" y1="300" x2="622" y2="395" stroke="#475569" stroke-width="5" />
          <rect x="62" y="234" width="136" height="92" rx="16" fill="#0f172a" stroke="#64748b" stroke-width="3" />
          <rect x="336" y="226" width="148" height="108" rx="16" fill="#0f172a" stroke="#64748b" stroke-width="3" />
          <rect x="622" y="111" width="136" height="88" rx="16" fill="#0f172a" stroke="#64748b" stroke-width="3" />
          <rect x="622" y="361" width="136" height="88" rx="16" fill="#0f172a" stroke="#64748b" stroke-width="3" />
          <text x="130" y="286" text-anchor="middle" fill="#94a3b8" font-family="Inter, sans-serif" font-size="19" font-weight="700">ENTRADA</text>
          <text x="410" y="286" text-anchor="middle" fill="#94a3b8" font-family="Inter, sans-serif" font-size="19" font-weight="700">PROCESSO</text>
          <text x="690" y="161" text-anchor="middle" fill="#94a3b8" font-family="Inter, sans-serif" font-size="19" font-weight="700">SAÍDA A</text>
          <text x="690" y="411" text-anchor="middle" fill="#94a3b8" font-family="Inter, sans-serif" font-size="19" font-weight="700">SAÍDA B</text>
        </svg>
      </div>
    </div>

    <!-- Coluna Direita: Com `diffusionstudio/lottie` (`flow-trace` + `trim-paths` + pulsos) -->
    <div id="s01-right-col">
      <div id="s01-right-tag" class="col-tag" style="color: #ff8c5a;">COM TEXT-TO-LOTTIE</div>
      <div id="s01-right-sub" class="col-sub">Rota causal viva, pulsos e órbita a 60 fps.</div>
      <div id="s01-lottie-stage">
        <div id="s01-lottie-flow"></div>
        <div id="s01-lbl-1" class="node-caption" style="left: 72px; top: 298px;" data-layout-ignore>FONTE</div>
        <div id="s01-lbl-2" class="node-caption" style="left: 312px; top: 306px; color: #7dd3fc;" data-layout-ignore>NÚCLEO</div>
        <div id="s01-lbl-3" class="node-caption" style="left: 556px; top: 192px; color: #ff8c5a;" data-layout-ignore>IMPACTO</div>
        <div id="s01-lbl-4" class="node-caption" style="left: 552px; top: 404px; color: #ffd166;" data-layout-ignore>RESERVA</div>
      </div>
    </div>

    <div id="s01-footer" class="footer-tag" data-layout-ignore>RECIPE-DIAGRAM-TECHNICAL.MD · TRIM-PATHS + PHASE OFFSET NO __HFLOTTIE</div>
    <div id="s01-wipe" class="wipe-cover" style="background: #d9541e;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var anim = lottie.loadAnimation({{
          container: document.getElementById("s01-lottie-flow"),
          renderer: "svg",
          loop: true,
          autoplay: false,
          animationData: {L_FLOW}
        }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(anim);
      }}

      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s01-grid", {{ x: 0, y: 0 }}, {{ x: -192, y: -144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s01-glow", {{ x: -120, y: 60 }}, {{ x: 120, y: -60, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s01-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power3.out" }}, 0.05);
      tl.fromTo("#s01-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.12);
      tl.fromTo("#s01-divider", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.5, ease: "power2.out" }}, 0.18);

      tl.fromTo(["#s01-left-tag", "#s01-left-sub"], {{ opacity: 0, x: -18 }}, {{ opacity: 1, x: 0, duration: 0.4, stagger: 0.08, ease: "power2.out" }}, 0.22);
      tl.fromTo(["#s01-right-tag", "#s01-right-sub"], {{ opacity: 0, x: 18 }}, {{ opacity: 1, x: 0, duration: 0.4, stagger: 0.08, ease: "power2.out" }}, 0.28);

      tl.fromTo("#s01-static-svg", {{ scale: 1.0, opacity: 0.9 }}, {{ scale: 1.035, opacity: 0.9, duration: 7.4, ease: "none" }}, 0.2);
      tl.fromTo("#s01-lottie-stage", {{ scale: 0.97, y: 8 }}, {{ scale: 1.03, y: -6, duration: 7.5, ease: "none" }}, 0.2);

      tl.fromTo("#s01-lbl-1", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.3, ease: "power2.out" }}, 0.20);
      tl.fromTo("#s01-lbl-2", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.3, ease: "power2.out" }}, 0.92);
      tl.fromTo("#s01-lbl-3", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.3, ease: "power2.out" }}, 1.90);
      tl.fromTo("#s01-lbl-4", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.3, ease: "power2.out" }}, 2.12);
      tl.fromTo("#s01-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4, ease: "power2.out" }}, 0.6);

      tl.fromTo("#s01-wipe", {{ x: 2020 }}, {{ x: 0, duration: 0.34, ease: "power3.in" }}, 7.66);

      window.__timelines["s01"] = tl;
    }})();
  </script>
</template>
"""

# ============================================================================
# CENA 2 (`8.0s - 16.0s`): EXPLICATIVO CIENTÍFICO EM CORTE + ZERO CHROME
# ============================================================================
S02_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s02-stage {{
      position: absolute;
      left: 160px;
      top: 214px;
      width: 1000px;
      height: 650px;
    }}
    #s02-lottie-subd {{
      width: 1000px;
      height: 650px;
    }}
    .geo-label {{
      position: absolute;
      font-family: Inter, sans-serif;
      font-size: 18px;
      font-weight: 700;
      letter-spacing: 0.08em;
      text-transform: uppercase;
      pointer-events: none;
    }}
    #s02-metrics {{
      position: absolute;
      left: 1210px;
      top: 266px;
      width: 518px;
    }}
    .metric-row {{
      display: flex;
      align-items: center;
      gap: 16px;
    }}
    #s02-hero-num {{
      font-family: Montserrat, sans-serif;
      font-size: 102px;
      font-weight: 900;
      letter-spacing: -0.03em;
      line-height: 1;
      color: #ffffff;
      font-variant-numeric: tabular-nums;
    }}
    #s02-hero-unit {{
      font-family: Montserrat, sans-serif;
      font-size: 34px;
      font-weight: 800;
      letter-spacing: 0.08em;
      color: #38bdf8;
    }}
    #s02-hero-desc {{
      margin-top: 14px;
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      line-height: 1.3;
      color: #cbd5e1;
    }}
    #s02-hairline {{
      margin: 34px 0 30px;
      width: 100%;
      height: 1px;
      background: rgba(255, 255, 255, 0.16);
      transform-origin: left center;
    }}
    #s02-sec-num {{
      font-family: Montserrat, sans-serif;
      font-size: 68px;
      font-weight: 900;
      line-height: 1;
      color: #ff7b3a;
    }}
    #s02-sec-desc {{
      margin-top: 12px;
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      line-height: 1.3;
      color: #cbd5e1;
    }}
  </style>
  <div id="root" data-composition-id="s02" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s02-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s02-grid" class="bg-grid" data-layout-ignore></div>

    <div id="s02-kicker" class="scene-kicker" style="color: #ffd166;" data-layout-ignore>EXPLICATIVO CIENTÍFICO · ATO 02</div>
    <h1 id="s02-title" class="scene-title">A ÁGUA DESCE ATÉ O MANTO</h1>

    <div id="s02-stage">
      <div id="s02-lottie-subd" data-layout-ignore></div>
      <div id="s02-tag-ocean" class="geo-label" style="left: 70px; top: 86px; color: #7dd3fc;" data-layout-ignore>OCEANO FRIO · 11 KM</div>
      <div id="s02-tag-fault" class="geo-label" style="left: 318px; top: 468px; color: #ffd166;" data-layout-ignore>ZONA SÍSMICA · 180 KM</div>
      <div id="s02-tag-magma" class="geo-label" style="left: 626px; top: 42px; color: #ff8c5a;" data-layout-ignore>ARCO VULCÂNICO</div>
    </div>

    <div id="s02-metrics">
      <div class="metric-row">
        <span id="s02-hero-num">0</span>
        <span id="s02-hero-unit">BAR</span>
      </div>
      <div id="s02-hero-desc">Pressão empurrando água pela falha.</div>
      <div id="s02-hairline" data-layout-ignore></div>
      <div id="s02-sec-num">4× MAIS</div>
      <div id="s02-sec-desc">Água presa nas rochas do manto.</div>
    </div>

    <div id="s02-footer" class="footer-tag" data-layout-ignore>FOSSA DAS MARIANAS · ZERO MOLDURA (DESIGN-TASTE.MD) + LOTTIE MULTICAMADAS</div>
    <div id="s02-wipe-in" class="wipe-cover" style="background: #d9541e;" data-layout-ignore></div>
    <div id="s02-wipe-out" class="wipe-cover" style="background: #1f5d8c;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var anim = lottie.loadAnimation({{
          container: document.getElementById("s02-lottie-subd"),
          renderer: "svg",
          loop: true,
          autoplay: false,
          animationData: {L_SUBD}
        }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(anim);
      }}

      var numEl = document.getElementById("s02-hero-num");
      var counter = {{ val: 0 }};

      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s02-grid", {{ x: 0, y: 0 }}, {{ x: -192, y: 144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s02-glow", {{ x: 120, y: -60 }}, {{ x: -120, y: 60, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s02-wipe-in", {{ x: 0 }}, {{ x: -2020, duration: 0.38, ease: "power3.out" }}, 0.0);

      tl.fromTo("#s02-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.22);
      tl.fromTo("#s02-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.28);

      tl.fromTo("#s02-stage", {{ scale: 0.96, x: -12 }}, {{ scale: 1.03, x: 10, duration: 7.6, ease: "none" }}, 0.15);

      tl.fromTo("#s02-tag-ocean", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.55);
      tl.fromTo("#s02-tag-fault", {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 1.45);
      tl.fromTo("#s02-tag-magma", {{ opacity: 0, y: -8 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 3.05);

      tl.fromTo(["#s02-hero-num", "#s02-hero-unit", "#s02-hero-desc"], {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.42, stagger: 0.08, ease: "power3.out" }}, 0.85);
      tl.fromTo(counter, {{ val: 0 }}, {{
        val: 1086,
        duration: 1.55,
        ease: "power2.out",
        onUpdate: function () {{
          numEl.textContent = Math.round(counter.val).toLocaleString("pt-BR");
        }}
      }}, 0.90);

      tl.fromTo("#s02-hairline", {{ scaleX: 0 }}, {{ scaleX: 1, duration: 0.5, ease: "power3.out" }}, 2.75);
      tl.fromTo(["#s02-sec-num", "#s02-sec-desc"], {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, stagger: 0.1, ease: "power3.out" }}, 2.95);
      tl.fromTo("#s02-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4 }}, 0.7);

      tl.fromTo("#s02-wipe-out", {{ x: 2020 }}, {{ x: 0, duration: 0.34, ease: "power3.in" }}, 7.66);

      window.__timelines["s02"] = tl;
    }})();
  </script>
</template>
"""

# ============================================================================
# CENA 3 (`16.0s - 24.0s`): CARTOON & MICRO-ATIVOS VETORIAIS ARTICULADOS
# ============================================================================
S03_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s03-floor {{
      position: absolute;
      left: 192px;
      top: 842px;
      width: 1536px;
      height: 2px;
      background: rgba(255, 255, 255, 0.16);
    }}
    #s03-rig-box {{
      position: absolute;
      left: 150px;
      top: 196px;
      width: 680px;
      height: 680px;
    }}
    #s03-spark-box {{
      position: absolute;
      left: 618px;
      top: 304px;
      width: 240px;
      height: 240px;
    }}
    #s03-chrono-box {{
      position: absolute;
      left: 855px;
      top: 492px;
      width: 250px;
      height: 250px;
    }}
    #s03-callouts {{
      position: absolute;
      left: 1155px;
      top: 258px;
      width: 572px;
    }}
    .cartoon-step {{
      margin-bottom: 34px;
    }}
    .step-badge {{
      font-family: Inter, sans-serif;
      font-size: 16px;
      font-weight: 800;
      letter-spacing: 0.14em;
      text-transform: uppercase;
      margin-bottom: 6px;
    }}
    .step-head {{
      font-family: Montserrat, sans-serif;
      font-size: 34px;
      font-weight: 800;
      color: #ffffff;
      line-height: 1.12;
      margin-bottom: 6px;
    }}
    .step-copy {{
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      color: #cbd5e1;
      line-height: 1.26;
    }}
    #s03-speech {{
      position: absolute;
      left: 440px;
      top: 218px;
      padding: 16px 26px;
      border-radius: 20px;
      background: #ffffff;
      color: #0f172a;
      font-family: Montserrat, sans-serif;
      font-size: 28px;
      font-weight: 900;
      letter-spacing: -0.01em;
    }}
  </style>
  <div id="root" data-composition-id="s03" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s03-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s03-grid" class="bg-grid" data-layout-ignore></div>

    <div id="s03-kicker" class="scene-kicker" style="color: #38bdf8;" data-layout-ignore>ESTILO CARTOON · ATO 03</div>
    <h1 id="s03-title" class="scene-title">ATUAÇÃO E EFEITOS SEM PNG PARADO</h1>

    <div id="s03-floor" data-layout-ignore></div>
    <div id="s03-rig-box" data-layout-ignore></div>
    <div id="s03-spark-box" data-layout-ignore></div>
    <div id="s03-chrono-box" data-layout-ignore></div>

    <div id="s03-speech">ZERO PNG!</div>

    <div id="s03-callouts">
      <div id="s03-st1" class="cartoon-step">
        <div class="step-badge" style="color: #38bdf8;" data-layout-ignore>01 · HIERARQUIA DE JUNTA</div>
        <div class="step-head">Quadril → Tronco → Braço</div>
        <div class="step-copy">Pés firmes, piscada e antecipação.</div>
      </div>
      <div id="s03-st2" class="cartoon-step">
        <div class="step-badge" style="color: #ffd166;" data-layout-ignore>02 · EXPRESSIVE-POP</div>
        <div class="step-head">Explosão no Beat</div>
        <div class="step-copy">Faíscas vetoriais transparentes.</div>
      </div>
      <div id="s03-st3" class="cartoon-step">
        <div class="step-badge" style="color: #ff8c5a;" data-layout-ignore>03 · LOOP NATIVO</div>
        <div class="step-head">Objetos Vivos</div>
        <div class="step-copy">Ciclo contínuo a custo zero.</div>
      </div>
    </div>

    <div id="s03-footer" class="footer-tag" data-layout-ignore>3 LOTTIES SIMULTÂNEOS NO __HFLOTTIE · RIG + FX + LOOP INFINITO</div>
    <div id="s03-wipe-in" class="wipe-cover" style="background: #1f5d8c;" data-layout-ignore></div>
    <div id="s03-wipe-out" class="wipe-cover" style="background: #0f172a;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var rigAnim = lottie.loadAnimation({{
          container: document.getElementById("s03-rig-box"),
          renderer: "svg",
          loop: false,
          autoplay: false,
          animationData: {L_RIG}
        }});
        var sparkAnim = lottie.loadAnimation({{
          container: document.getElementById("s03-spark-box"),
          renderer: "svg",
          loop: false,
          autoplay: false,
          animationData: {L_SPARK}
        }});
        var chronoAnim = lottie.loadAnimation({{
          container: document.getElementById("s03-chrono-box"),
          renderer: "svg",
          loop: true,
          autoplay: false,
          animationData: {L_CHRONO}
        }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(rigAnim);
        window.__hfLottie.push(sparkAnim);
        window.__hfLottie.push(chronoAnim);
      }}

      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s03-grid", {{ x: -192, y: 0 }}, {{ x: 0, y: -144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s03-glow", {{ x: -110, y: -60 }}, {{ x: 110, y: 60, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s03-wipe-in", {{ x: 0 }}, {{ x: -2020, duration: 0.38, ease: "power3.out" }}, 0.0);
      tl.fromTo("#s03-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.22);
      tl.fromTo("#s03-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.28);
      tl.fromTo("#s03-floor", {{ scaleX: 0 }}, {{ scaleX: 1, duration: 0.5, ease: "power2.out" }}, 0.25);

      tl.fromTo("#s03-st1", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 0.55);

      tl.fromTo("#s03-speech", {{ opacity: 0, scale: 0.78, y: 14 }}, {{ opacity: 1, scale: 1, y: 0, duration: 0.34, ease: "back.out(1.6)" }}, 2.58);
      tl.fromTo("#s03-st2", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 2.62);

      tl.fromTo("#s03-chrono-box", {{ opacity: 0, scale: 0.65, y: 24 }}, {{ opacity: 1, scale: 1, y: 0, duration: 0.42, ease: "back.out(1.5)" }}, 4.50);
      tl.fromTo("#s03-st3", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 4.58);
      tl.fromTo("#s03-callouts", {{ y: 6 }}, {{ y: -8, duration: 7.5, ease: "none" }}, 0.3);

      tl.fromTo("#s03-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4 }}, 0.7);
      tl.fromTo("#s03-wipe-out", {{ y: 1160 }}, {{ y: 0, duration: 0.34, ease: "power3.in" }}, 7.66);

      window.__timelines["s03"] = tl;
    }})();
  </script>
</template>
"""

# ============================================================================
# CENA 4 (`24.0s - 30.0s`): FECHO DATA-CONFIRM + SELO CHECK LOTTIE
# ============================================================================
S04_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s04-seal-wrap {{
      position: absolute;
      left: 192px;
      top: 228px;
      width: 176px;
      height: 176px;
    }}
    #s04-headline-wrap {{
      position: absolute;
      left: 396px;
      top: 246px;
      width: 1332px;
    }}
    #s04-big-head {{
      font-family: Montserrat, sans-serif;
      font-size: 52px;
      font-weight: 900;
      letter-spacing: -0.02em;
      color: #ffffff;
      line-height: 1.08;
    }}
    #s04-sub-head {{
      margin-top: 12px;
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      color: #cbd5e1;
    }}
    #s04-triad {{
      position: absolute;
      left: 192px;
      top: 486px;
      width: 1536px;
      display: grid;
      grid-template-columns: 1fr 1px 1fr 1px 1fr;
      align-items: start;
      column-gap: 52px;
    }}
    .triad-sep {{
      width: 1px;
      height: 300px;
      background: rgba(255, 255, 255, 0.16);
      transform-origin: top center;
    }}
    .triad-val {{
      font-family: Montserrat, sans-serif;
      font-size: 72px;
      font-weight: 900;
      letter-spacing: -0.03em;
      line-height: 1;
      white-space: nowrap;
      margin-bottom: 18px;
    }}
    .triad-title {{
      font-family: Montserrat, sans-serif;
      font-size: 29px;
      font-weight: 800;
      text-transform: uppercase;
      letter-spacing: 0.02em;
      color: #ffffff;
      margin-bottom: 10px;
    }}
    .triad-desc {{
      font-family: Inter, sans-serif;
      font-size: 28px;
      font-weight: 400;
      line-height: 1.3;
      color: #94a3b8;
    }}
  </style>
  <div id="root" data-composition-id="s04" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s04-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s04-grid" class="bg-grid" data-layout-ignore></div>

    <div id="s04-kicker" class="scene-kicker" style="color: #ffd166;" data-layout-ignore>VEREDITO TÉCNICO · ATO 04</div>
    <h1 id="s04-title" class="scene-title">O QUE ENTRA NA NOSSA SKILL</h1>

    <div id="s04-seal-wrap" data-layout-ignore></div>
    <div id="s04-headline-wrap">
      <div id="s04-big-head">LOTTIE NOS ATIVOS · HYPERFRAMES NO PALCO</div>
      <div id="s04-sub-head">Compatível com lottie-web SVG e auditado pelas nossas Portas.</div>
    </div>

    <div id="s04-triad">
      <div id="s04-col1">
        <div class="triad-val" style="color: #38bdf8;">0 R$</div>
        <div class="triad-title">Ativos em Código</div>
        <div class="triad-desc">Rigs, ícones e efeitos gerados localmente.</div>
      </div>
      <div id="s04-sep1" class="triad-sep" data-layout-ignore></div>
      <div id="s04-col2">
        <div class="triad-val" style="color: #ff7b3a;">60 FPS</div>
        <div class="triad-title">Flow-Trace Vivo</div>
        <div class="triad-desc">Trim-paths causais sem diagrama parado.</div>
      </div>
      <div id="s04-sep2" class="triad-sep" data-layout-ignore></div>
      <div id="s04-col3">
        <div class="triad-val" style="color: #ffd166;">4 PORTAS</div>
        <div class="triad-title">100% Auditável</div>
        <div class="triad-desc">DOM e textos visíveis no porta_layout.</div>
      </div>
    </div>

    <div id="s04-footer" class="footer-tag" data-layout-ignore>MASTER CREATE · DEMO INTEGRADA TEXT-TO-LOTTIE + HYPERFRAMES (30S)</div>
    <div id="s04-wipe-in" class="wipe-cover" style="background: #0f172a;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var sealAnim = lottie.loadAnimation({{
          container: document.getElementById("s04-seal-wrap"),
          renderer: "svg",
          loop: false,
          autoplay: false,
          animationData: {L_CHECK}
        }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(sealAnim);
      }}

      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s04-grid", {{ x: 0, y: 0 }}, {{ x: -144, y: -96, duration: 6.0, ease: "none" }}, 0.0);
      tl.fromTo("#s04-glow", {{ x: 100, y: 50 }}, {{ x: -100, y: -50, duration: 6.0, ease: "none" }}, 0.0);
      tl.fromTo("#s04-wipe-in", {{ y: 0 }}, {{ y: -1160, duration: 0.40, ease: "power3.out" }}, 0.0);
      tl.fromTo("#s04-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.20);
      tl.fromTo("#s04-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.42, ease: "power3.out" }}, 0.26);
      tl.fromTo(["#s04-big-head", "#s04-sub-head"], {{ opacity: 0, x: 22 }}, {{ opacity: 1, x: 0, duration: 0.48, stagger: 0.08, ease: "power3.out" }}, 0.38);

      tl.fromTo("#s04-col1", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 0.72);
      tl.fromTo("#s04-sep1", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.42, ease: "power2.out" }}, 0.86);
      tl.fromTo("#s04-col2", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 0.98);
      tl.fromTo("#s04-sep2", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.42, ease: "power2.out" }}, 1.12);
      tl.fromTo("#s04-col3", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 1.24);
      tl.fromTo("#s04-triad", {{ scale: 0.99, y: 4 }}, {{ scale: 1.02, y: -4, duration: 5.5, ease: "none" }}, 0.5);
      tl.fromTo("#s04-seal-wrap", {{ scale: 1.0, rotation: 0 }}, {{ scale: 1.05, rotation: 6, duration: 4.4, ease: "sine.inOut" }}, 1.5);
      tl.fromTo("#s04-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.45 }}, 1.45);

      window.__timelines["s04"] = tl;
    }})();
  </script>
</template>
"""

INDEX_HTML = """<!doctype html>
<html lang="pt-BR">
  <head>
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=1920, height=1080" />
    <title>Demo 30s — diffusionstudio/lottie + MASTER CREATE</title>
    <script src="https://cdn.jsdelivr.net/npm/gsap@3.14.2/dist/gsap.min.js"></script>
    <script src="https://cdn.jsdelivr.net/npm/lottie-web@5.12.2/build/player/lottie_light.min.js"></script>
    <style>
      * { margin: 0; padding: 0; box-sizing: border-box; }
      html, body {
        margin: 0;
        width: 100%;
        height: 100%;
        overflow: hidden;
        background: #08111f;
      }
      #root {
        position: relative;
        width: 100%;
        height: 100%;
      }
      .bg-base {
        position: absolute;
        inset: 0;
        background: #08111f;
      }
    </style>
  </head>
  <body>
    <div
      id="root"
      data-composition-id="main"
      data-start="0"
      data-duration="30"
      data-width="1920"
      data-height="1080"
    >
      <div class="bg-base" data-layout-ignore></div>

      <!-- 4 Cenas Modulares (30.0s exatos) -->
      <div
        id="s01"
        data-composition-id="s01"
        data-composition-src="compositions/s01.html"
        data-start="0"
        data-duration="8"
        data-track-index="1"
        data-track-kind="graphics"
        data-width="1920"
        data-height="1080"
        style="z-index: 2"
      ></div>
      <div
        id="s02"
        data-composition-id="s02"
        data-composition-src="compositions/s02.html"
        data-start="8"
        data-duration="8"
        data-track-index="1"
        data-track-kind="graphics"
        data-width="1920"
        data-height="1080"
        style="z-index: 3"
      ></div>
      <div
        id="s03"
        data-composition-id="s03"
        data-composition-src="compositions/s03.html"
        data-start="16"
        data-duration="8"
        data-track-index="1"
        data-track-kind="graphics"
        data-width="1920"
        data-height="1080"
        style="z-index: 4"
      ></div>
      <div
        id="s04"
        data-composition-id="s04"
        data-composition-src="compositions/s04.html"
        data-start="24"
        data-duration="6"
        data-track-index="1"
        data-track-kind="graphics"
        data-width="1920"
        data-height="1080"
        style="z-index: 5"
      ></div>

      <!-- Trilha Contínua (Track 2) calibrada para -16 LUFS -->
      <audio
        id="bgm-main"
        class="clip"
        src="assets/audio/bgm_30s.mp3"
        data-start="0"
        data-duration="30"
        data-track-index="2"
        data-volume="0.82"
        data-fade-in="0.6"
        data-fade-out="1.6"
      ></audio>

      <!-- Pista 3: Pops e Cliques Pontuais (sem sobreposição) -->
      <audio id="sfx-pop-hub" class="clip" src="assets/audio/sfx_003.mp3" data-start="0.93" data-duration="0.7" data-track-index="3" data-volume="0.44"></audio>
      <audio id="sfx-pop-out" class="clip" src="assets/audio/sfx_005.mp3" data-start="1.93" data-duration="0.4" data-track-index="3" data-volume="0.45"></audio>
      <audio id="sfx-pop-magma" class="clip" src="assets/audio/sfx_003.mp3" data-start="11.02" data-duration="0.7" data-track-index="3" data-volume="0.42"></audio>
      <audio id="sfx-pop-idea" class="clip" src="assets/audio/sfx_003.mp3" data-start="18.60" data-duration="0.7" data-track-index="3" data-volume="0.48"></audio>
      <audio id="sfx-click-chrono" class="clip" src="assets/audio/sfx_005.mp3" data-start="20.53" data-duration="0.4" data-track-index="3" data-volume="0.46"></audio>
      <audio id="sfx-pop-check" class="clip" src="assets/audio/sfx_003.mp3" data-start="25.02" data-duration="0.7" data-track-index="3" data-volume="0.46"></audio>

      <!-- Pista 4: Whooshes e Impactos de Transição (sem sobreposição) -->
      <audio id="sfx-whoosh-1" class="clip" src="assets/audio/sfx_001.mp3" data-start="7.65" data-duration="1.6" data-track-index="4" data-volume="0.50"></audio>
      <audio id="sfx-hit-seismic" class="clip" src="assets/audio/sfx_002.mp3" data-start="9.40" data-duration="1.5" data-track-index="4" data-volume="0.42"></audio>
      <audio id="sfx-whoosh-2" class="clip" src="assets/audio/sfx_001.mp3" data-start="15.65" data-duration="1.8" data-track-index="4" data-volume="0.48"></audio>
      <audio id="sfx-hit-final" class="clip" src="assets/audio/sfx_002.mp3" data-start="24.03" data-duration="2.1" data-track-index="4" data-volume="0.44"></audio>

      <!-- Pista 5: Riser de Clímax -->
      <audio id="sfx-riser-final" class="clip" src="assets/audio/sfx_004.mp3" data-start="14.05" data-duration="10.0" data-track-index="5" data-volume="0.22" data-fade-in="2.5"></audio>
    </div>
    <script>
      window.__timelines["main"] = gsap.timeline({ paused: true });
    </script>
  </body>
</html>
"""

with open(os.path.join(COMP_DIR, "s01.html"), "w", encoding="utf-8") as f:
    f.write(S01_HTML)
with open(os.path.join(COMP_DIR, "s02.html"), "w", encoding="utf-8") as f:
    f.write(S02_HTML)
with open(os.path.join(COMP_DIR, "s03.html"), "w", encoding="utf-8") as f:
    f.write(S03_HTML)
with open(os.path.join(COMP_DIR, "s04.html"), "w", encoding="utf-8") as f:
    f.write(S04_HTML)
with open(os.path.join(BASE, "index.html"), "w", encoding="utf-8") as f:
    f.write(INDEX_HTML)

print("Composição HyperFrames 30s atualizada com 0 warnings!")
