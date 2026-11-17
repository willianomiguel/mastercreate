"""Monta o projeto HyperFrames `demo_cabos_submarinos_30s` (30.0s, 4 atos, 7 Lotties,
narração PT-BR + trilha + SFX) para servir de linha de base real contra o C# Skottie.
"""
import json
import os

BASE = os.path.dirname(os.path.abspath(__file__))
LOTTIE_DIR = os.path.join(BASE, "assets", "lottie")
COMP_DIR = os.path.join(BASE, "compositions")
os.makedirs(COMP_DIR, exist_ok=True)


def load_lottie_str(filename):
    with open(os.path.join(LOTTIE_DIR, filename), encoding="utf-8") as f:
        return json.dumps(json.load(f), separators=(",", ":"))


L_SAT = load_lottie_str("satellite_myth_orbit.json")
L_GLOBE = load_lottie_str("globe_cable_network.json")
L_CABLE = load_lottie_str("cable_armor_cutaway.json")
L_DIVER = load_lottie_str("deep_diver_rig.json")
L_SPARK = load_lottie_str("weld_arc_spark.json")
L_SONAR = load_lottie_str("sonar_radar_loop.json")
L_SEAL = load_lottie_str("optical_seal_complete.json")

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
      background: radial-gradient(circle at 50% 36%, #0b2239 0%, #061220 68%, #040a13 100%);
    }
    .bg-glow {
      position: absolute;
      inset: -220px;
      background:
        radial-gradient(circle at 28% 38%, rgba(56, 189, 248, 0.14) 0%, transparent 42%),
        radial-gradient(circle at 74% 64%, rgba(255, 123, 58, 0.11) 0%, transparent 42%);
      pointer-events: none;
    }
    .bg-grid {
      position: absolute;
      inset: -240px;
      background-image:
        linear-gradient(rgba(56, 189, 248, 0.08) 2px, transparent 2px),
        linear-gradient(90deg, rgba(56, 189, 248, 0.08) 2px, transparent 2px);
      background-size: 48px 48px;
      pointer-events: none;
    }
    .scene-kicker {
      position: absolute;
      left: 192px;
      top: 106px;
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
      top: 136px;
      font-family: Montserrat, sans-serif;
      font-size: 45px;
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

S01_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s01-div {{ position: absolute; left: 816px; top: 232px; width: 2px; height: 640px; background: rgba(255,255,255,0.14); }}
    #s01-left {{ position: absolute; left: 192px; top: 236px; width: 580px; height: 636px; }}
    #s01-right {{ position: absolute; left: 868px; top: 236px; width: 860px; height: 636px; }}
    .col-tag {{ font-family: Montserrat, sans-serif; font-size: 28px; font-weight: 800; margin-bottom: 8px; }}
    .col-sub {{ font-family: Inter, sans-serif; font-size: 28px; color: #cbd5e1; line-height: 1.28; margin-bottom: 16px; }}
    #s01-sat-box {{ width: 420px; height: 420px; margin-left: 40px; }}
    #s01-globe-wrap {{ position: relative; width: 740px; height: 460px; }}
    #s01-globe-box {{ width: 740px; height: 460px; }}
    .hub-lbl {{ position: absolute; font-family: Inter, sans-serif; font-size: 15px; font-weight: 700; letter-spacing: 0.1em; color: #e2e8f0; }}
  </style>
  <div id="root" data-composition-id="s01" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s01-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s01-grid" class="bg-grid" data-layout-ignore></div>
    <div id="s01-kicker" class="scene-kicker" data-layout-ignore>INFRAESTRUTURA INVISÍVEL · ATO 01</div>
    <h1 id="s01-title" class="scene-title">SATÉLITE NO ESPAÇO × CABOS NO OCEANO</h1>
    <div id="s01-div" data-layout-ignore></div>
    <div id="s01-left">
      <div id="s01-lt" class="col-tag" style="color: #94a3b8;">MITO · ESPAÇO (0,4%)</div>
      <div id="s01-ls" class="col-sub">Sinal distante e latência alta.</div>
      <div id="s01-sat-box" data-layout-ignore></div>
    </div>
    <div id="s01-right">
      <div id="s01-rt" class="col-tag" style="color: #38bdf8;">REALIDADE · FUNDO DO MAR (99%)</div>
      <div id="s01-rs" class="col-sub">Feixes de luz cruzando bacias oceânicas.</div>
      <div id="s01-globe-wrap" data-layout-ignore>
        <div id="s01-globe-box"></div>
        <div id="s01-h1" class="hub-lbl" style="left: 92px; top: 96px;">NOVA YORK</div>
        <div id="s01-h2" class="hub-lbl" style="left: 168px; top: 332px; color: #ff8c5a;">FORTALEZA</div>
        <div id="s01-h3" class="hub-lbl" style="left: 382px; top: 108px; color: #7dd3fc;">LISBOA</div>
        <div id="s01-h4" class="hub-lbl" style="left: 598px; top: 214px; color: #ffd166;">TÓQUIO</div>
      </div>
    </div>
    <div id="s01-footer" class="footer-tag" data-layout-ignore>TELEGEOGRAPHY · 99% DO TRÁFEGO INTERCONTINENTAL VIA FIBRA SUBMARINA</div>
    <div id="s01-wipe" class="wipe-cover" style="background: #0c4a6e;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var a1 = lottie.loadAnimation({{ container: document.getElementById("s01-sat-box"), renderer: "svg", loop: false, autoplay: false, animationData: {L_SAT} }});
        var a2 = lottie.loadAnimation({{ container: document.getElementById("s01-globe-box"), renderer: "svg", loop: false, autoplay: false, animationData: {L_GLOBE} }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(a1, a2);
      }}
      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s01-grid", {{ x: 0, y: 0 }}, {{ x: -192, y: -144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s01-glow", {{ x: -110, y: 50 }}, {{ x: 110, y: -50, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s01-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power3.out" }}, 0.05);
      tl.fromTo("#s01-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.12);
      tl.fromTo("#s01-div", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.5, ease: "power2.out" }}, 0.18);
      tl.fromTo(["#s01-lt", "#s01-ls"], {{ opacity: 0, x: -18 }}, {{ opacity: 1, x: 0, duration: 0.4, stagger: 0.08, ease: "power2.out" }}, 0.22);
      tl.fromTo(["#s01-rt", "#s01-rs"], {{ opacity: 0, x: 18 }}, {{ opacity: 1, x: 0, duration: 0.4, stagger: 0.08, ease: "power2.out" }}, 0.28);
      tl.fromTo("#s01-globe-wrap", {{ scale: 0.97, y: 8 }}, {{ scale: 1.03, y: -6, duration: 7.5, ease: "none" }}, 0.2);
      tl.fromTo(["#s01-h1", "#s01-h2", "#s01-h3", "#s01-h4"], {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.32, stagger: 0.3, ease: "power2.out" }}, 0.4);
      tl.fromTo("#s01-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4 }}, 0.6);
      tl.fromTo("#s01-wipe", {{ x: 2020 }}, {{ x: 0, duration: 0.34, ease: "power3.in" }}, 7.66);
      window.__timelines["s01"] = tl;
    }})();
  </script>
</template>
"""

S02_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s02-stage {{ position: absolute; left: 164px; top: 224px; width: 980px; height: 620px; }}
    #s02-cable-box {{ width: 980px; height: 620px; }}
    .layer-lbl {{ position: absolute; font-family: Inter, sans-serif; font-size: 17px; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; }}
    #s02-metrics {{ position: absolute; left: 1204px; top: 266px; width: 524px; }}
    .m-row {{ display: flex; align-items: center; gap: 16px; }}
    #s02-num {{ font-family: Montserrat, sans-serif; font-size: 98px; font-weight: 900; letter-spacing: -0.03em; line-height: 1; color: #ffffff; }}
    #s02-unit {{ font-family: Montserrat, sans-serif; font-size: 32px; font-weight: 800; letter-spacing: 0.08em; color: #38bdf8; }}
    #s02-desc {{ margin-top: 14px; font-family: Inter, sans-serif; font-size: 28px; color: #cbd5e1; line-height: 1.3; }}
    #s02-line {{ margin: 34px 0 30px; width: 100%; height: 1px; background: rgba(255,255,255,0.16); transform-origin: left center; }}
    #s02-sec {{ font-family: Montserrat, sans-serif; font-size: 68px; font-weight: 900; line-height: 1; color: #ff7b3a; }}
    #s02-secd {{ margin-top: 12px; font-family: Inter, sans-serif; font-size: 28px; color: #cbd5e1; line-height: 1.3; }}
  </style>
  <div id="root" data-composition-id="s02" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s02-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s02-grid" class="bg-grid" data-layout-ignore></div>
    <div id="s02-kicker" class="scene-kicker" style="color: #ffd166;" data-layout-ignore>ENGENHARIA ABISSAL · ATO 02</div>
    <h1 id="s02-title" class="scene-title">BLINDAGEM EM CORTE PARA UM FIO DE VIDRO</h1>
    <div id="s02-stage" data-layout-ignore>
      <div id="s02-cable-box"></div>
      <div id="s02-l1" class="layer-lbl" style="left: 62px; top: 138px; color: #cbd5e1;">CAPA E AÇO TRANÇADO</div>
      <div id="s02-l2" class="layer-lbl" style="left: 382px; top: 472px; color: #fdba74;">TUBO DE COBRE ENERGIZADO</div>
      <div id="s02-l3" class="layer-lbl" style="left: 678px; top: 118px; color: #38bdf8;">FIBRAS DE SÍLICA PURA</div>
    </div>
    <div id="s02-metrics">
      <div class="m-row">
        <span id="s02-num">0</span>
        <span id="s02-unit">M</span>
      </div>
      <div id="s02-desc">Profundidade no leito abissal escuro.</div>
      <div id="s02-line" data-layout-ignore></div>
      <div id="s02-sec">17 MM</div>
      <div id="s02-secd">Fino como mangueira de jardim em alto-mar.</div>
    </div>
    <div id="s02-footer" class="footer-tag" data-layout-ignore>CORTE TELESCÓPICO MULTICAMADAS · PULSOS ÓPTICOS CONTÍNUOS A 60 FPS</div>
    <div id="s02-wipe-in" class="wipe-cover" style="background: #0c4a6e;" data-layout-ignore></div>
    <div id="s02-wipe-out" class="wipe-cover" style="background: #d9541e;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var anim = lottie.loadAnimation({{ container: document.getElementById("s02-cable-box"), renderer: "svg", loop: false, autoplay: false, animationData: {L_CABLE} }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(anim);
      }}
      var numEl = document.getElementById("s02-num");
      var cnt = {{ val: 0 }};
      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s02-grid", {{ x: 0, y: 0 }}, {{ x: -192, y: 144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s02-glow", {{ x: 120, y: -60 }}, {{ x: -120, y: 60, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s02-wipe-in", {{ x: 0 }}, {{ x: -2020, duration: 0.38, ease: "power3.out" }}, 0.0);
      tl.fromTo("#s02-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.22);
      tl.fromTo("#s02-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.28);
      tl.fromTo("#s02-stage", {{ scale: 0.96, x: -10 }}, {{ scale: 1.03, x: 10, duration: 7.6, ease: "none" }}, 0.15);
      tl.fromTo(["#s02-l1", "#s02-l2", "#s02-l3"], {{ opacity: 0, y: 8 }}, {{ opacity: 1, y: 0, duration: 0.35, stagger: 0.45, ease: "power2.out" }}, 0.55);
      tl.fromTo(["#s02-num", "#s02-unit", "#s02-desc"], {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.42, stagger: 0.08, ease: "power3.out" }}, 0.85);
      tl.fromTo(cnt, {{ val: 0 }}, {{ val: 8000, duration: 1.55, ease: "power2.out", onUpdate: function () {{ numEl.textContent = Math.round(cnt.val).toLocaleString("pt-BR"); }} }}, 0.90);
      tl.fromTo("#s02-line", {{ scaleX: 0 }}, {{ scaleX: 1, duration: 0.5, ease: "power3.out" }}, 2.75);
      tl.fromTo(["#s02-sec", "#s02-secd"], {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, stagger: 0.1, ease: "power3.out" }}, 2.95);
      tl.fromTo("#s02-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4 }}, 0.7);
      tl.fromTo("#s02-wipe-out", {{ x: 2020 }}, {{ x: 0, duration: 0.34, ease: "power3.in" }}, 7.66);
      window.__timelines["s02"] = tl;
    }})();
  </script>
</template>
"""

S03_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s03-floor {{ position: absolute; left: 192px; top: 842px; width: 1536px; height: 2px; background: rgba(255,255,255,0.16); }}
    #s03-rov {{ position: absolute; left: 154px; top: 198px; width: 660px; height: 660px; }}
    #s03-spark {{ position: absolute; left: 504px; top: 404px; width: 260px; height: 260px; }}
    #s03-sonar {{ position: absolute; left: 856px; top: 492px; width: 240px; height: 240px; }}
    #s03-speech {{ position: absolute; left: 424px; top: 222px; padding: 16px 26px; border-radius: 20px; background: #ffffff; color: #0f172a; font-family: Montserrat, sans-serif; font-size: 28px; font-weight: 900; }}
    #s03-calls {{ position: absolute; left: 1152px; top: 258px; width: 576px; }}
    .c-step {{ margin-bottom: 34px; }}
    .c-badge {{ font-family: Inter, sans-serif; font-size: 16px; font-weight: 800; letter-spacing: 0.14em; margin-bottom: 6px; }}
    .c-head {{ font-family: Montserrat, sans-serif; font-size: 33px; font-weight: 800; color: #ffffff; margin-bottom: 6px; }}
    .c-copy {{ font-family: Inter, sans-serif; font-size: 28px; color: #cbd5e1; line-height: 1.26; }}
  </style>
  <div id="root" data-composition-id="s03" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s03-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s03-grid" class="bg-grid" data-layout-ignore></div>
    <div id="s03-kicker" class="scene-kicker" data-layout-ignore>REPARO ROBÓTICO · ATO 03</div>
    <h1 id="s03-title" class="scene-title">CIRURGIA ÓPTICA NO ESCURO DO ABISMO</h1>
    <div id="s03-floor" data-layout-ignore></div>
    <div id="s03-rov" data-layout-ignore></div>
    <div id="s03-spark" data-layout-ignore></div>
    <div id="s03-sonar" data-layout-ignore></div>
    <div id="s03-speech">FIBRA SOLDADA!</div>
    <div id="s03-calls">
      <div id="s03-st1" class="c-step">
        <div class="c-badge" style="color: #38bdf8;">01 · ROBÔ ROV ARTICULADO</div>
        <div class="c-head">Chassi → Braço → Garra</div>
        <div class="c-copy">Localiza o rompimento de âncora ou mordida.</div>
      </div>
      <div id="s03-st2" class="c-step">
        <div class="c-badge" style="color: #ffd166;">02 · FUSÃO A ARCO VOLTAICO</div>
        <div class="c-head">Precisão de Mícron</div>
        <div class="c-copy">Reconecta o vidro e restaura o pulso laser.</div>
      </div>
      <div id="s03-st3" class="c-step">
        <div class="c-badge" style="color: #ff8c5a;">03 · VARREDURA SONAR CONTÍNUA</div>
        <div class="c-head">Monitoramento 24/7</div>
        <div class="c-copy">Detecta atenuação óptica em milissegundos.</div>
      </div>
    </div>
    <div id="s03-footer" class="footer-tag" data-layout-ignore>RIG HIERÁRQUICO ROV + ARCO PLASMA + SONAR LOOP SEM COSTURA</div>
    <div id="s03-wipe-in" class="wipe-cover" style="background: #d9541e;" data-layout-ignore></div>
    <div id="s03-wipe-out" class="wipe-cover" style="background: #0f172a;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var r1 = lottie.loadAnimation({{ container: document.getElementById("s03-rov"), renderer: "svg", loop: false, autoplay: false, animationData: {L_DIVER} }});
        var r2 = lottie.loadAnimation({{ container: document.getElementById("s03-spark"), renderer: "svg", loop: false, autoplay: false, animationData: {L_SPARK} }});
        var r3 = lottie.loadAnimation({{ container: document.getElementById("s03-sonar"), renderer: "svg", loop: true, autoplay: false, animationData: {L_SONAR} }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(r1, r2, r3);
      }}
      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s03-grid", {{ x: -192, y: 0 }}, {{ x: 0, y: -144, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s03-glow", {{ x: -110, y: -60 }}, {{ x: 110, y: 60, duration: 8.0, ease: "none" }}, 0.0);
      tl.fromTo("#s03-wipe-in", {{ x: 0 }}, {{ x: -2020, duration: 0.38, ease: "power3.out" }}, 0.0);
      tl.fromTo("#s03-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.22);
      tl.fromTo("#s03-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }}, 0.28);
      tl.fromTo("#s03-floor", {{ scaleX: 0 }}, {{ scaleX: 1, duration: 0.5, ease: "power2.out" }}, 0.25);
      tl.fromTo("#s03-st1", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 0.55);
      tl.fromTo("#s03-speech", {{ opacity: 0, scale: 0.78, y: 14 }}, {{ opacity: 1, scale: 1, y: 0, duration: 0.34, ease: "back.out(1.6)" }}, 2.65);
      tl.fromTo("#s03-st2", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 2.70);
      tl.fromTo("#s03-sonar", {{ opacity: 0, scale: 0.65, y: 24 }}, {{ opacity: 1, scale: 1, y: 0, duration: 0.42, ease: "back.out(1.5)" }}, 4.45);
      tl.fromTo("#s03-st3", {{ opacity: 0, x: 24 }}, {{ opacity: 1, x: 0, duration: 0.45, ease: "power3.out" }}, 4.55);
      tl.fromTo("#s03-calls", {{ y: 6 }}, {{ y: -8, duration: 7.5, ease: "none" }}, 0.3);
      tl.fromTo("#s03-footer", {{ opacity: 0 }}, {{ opacity: 1, duration: 0.4 }}, 0.7);
      tl.fromTo("#s03-wipe-out", {{ y: 1160 }}, {{ y: 0, duration: 0.34, ease: "power3.in" }}, 7.66);
      window.__timelines["s03"] = tl;
    }})();
  </script>
</template>
"""

S04_HTML = f"""<template>
  <style>
{COMMON_CSS}
    #s04-seal {{ position: absolute; left: 192px; top: 226px; width: 180px; height: 180px; }}
    #s04-head {{ position: absolute; left: 400px; top: 246px; width: 1328px; }}
    #s04-big {{ font-family: Montserrat, sans-serif; font-size: 50px; font-weight: 900; letter-spacing: -0.02em; color: #ffffff; line-height: 1.08; }}
    #s04-sub {{ margin-top: 12px; font-family: Inter, sans-serif; font-size: 28px; color: #cbd5e1; }}
    #s04-triad {{ position: absolute; left: 192px; top: 486px; width: 1536px; display: grid; grid-template-columns: 1fr 1px 1fr 1px 1fr; column-gap: 52px; }}
    .t-sep {{ width: 1px; height: 300px; background: rgba(255,255,255,0.16); transform-origin: top center; }}
    .t-val {{ font-family: Montserrat, sans-serif; font-size: 70px; font-weight: 900; letter-spacing: -0.03em; line-height: 1; margin-bottom: 18px; }}
    .t-tit {{ font-family: Montserrat, sans-serif; font-size: 28px; font-weight: 800; color: #ffffff; margin-bottom: 10px; }}
    .t-dsc {{ font-family: Inter, sans-serif; font-size: 27px; color: #94a3b8; line-height: 1.3; }}
  </style>
  <div id="root" data-composition-id="s04" data-width="1920" data-height="1080">
    <div class="bg-fill"></div>
    <div id="s04-glow" class="bg-glow" data-layout-ignore></div>
    <div id="s04-grid" class="bg-grid" data-layout-ignore></div>
    <div id="s04-kicker" class="scene-kicker" style="color: #ffd166;" data-layout-ignore>ESCALA PLANETÁRIA · ATO 04</div>
    <h1 id="s04-title" class="scene-title">A REDE FÍSICA QUE SUSTENTA A NUVEM</h1>
    <div id="s04-seal" data-layout-ignore></div>
    <div id="s04-head">
      <div id="s04-big">1,4 MILHÃO DE KM NO LEITO MARINHO</div>
      <div id="s04-sub">Mais de 550 cabos ativos transmitindo terabits na velocidade da luz.</div>
    </div>
    <div id="s04-triad">
      <div id="s04-c1">
        <div class="t-val" style="color: #38bdf8;">99%</div>
        <div class="t-tit">DADOS GLOBAIS</div>
        <div class="t-dsc">Vídeos, Pix e nuvem cruzando oceanos.</div>
      </div>
      <div id="s04-sp1" class="t-sep" data-layout-ignore></div>
      <div id="s04-c2">
        <div class="t-val" style="color: #ff7b3a;">380 Tbps</div>
        <div class="t-tit">POR CABO NOVO</div>
        <div class="t-dsc">Capacidade óptica em pares de sílica.</div>
      </div>
      <div id="s04-sp2" class="t-sep" data-layout-ignore></div>
      <div id="s04-c3">
        <div class="t-val" style="color: #ffd166;">35 VOLTAS</div>
        <div class="t-tit">NA TERRA</div>
        <div class="t-dsc">Extensão somada da malha submarina.</div>
      </div>
    </div>
    <div id="s04-footer" class="footer-tag" data-layout-ignore>MASTER CREATE · EPISÓDIO INÉDITO 30S DO ZERO (VOZ + 7 LOTTIES + SKOTTIE)</div>
    <div id="s04-wipe-in" class="wipe-cover" style="background: #0f172a;" data-layout-ignore></div>
  </div>
  <script>
    (function () {{
      if (typeof lottie !== "undefined") {{
        var anim = lottie.loadAnimation({{ container: document.getElementById("s04-seal"), renderer: "svg", loop: false, autoplay: false, animationData: {L_SEAL} }});
        window.__hfLottie = window.__hfLottie || [];
        window.__hfLottie.push(anim);
      }}
      var tl = gsap.timeline({{ paused: true }});
      tl.fromTo("#s04-grid", {{ x: 0, y: 0 }}, {{ x: -144, y: -96, duration: 6.0, ease: "none" }}, 0.0);
      tl.fromTo("#s04-glow", {{ x: 100, y: 50 }}, {{ x: -100, y: -50, duration: 6.0, ease: "none" }}, 0.0);
      tl.fromTo("#s04-wipe-in", {{ y: 0 }}, {{ y: -1160, duration: 0.40, ease: "power3.out" }}, 0.0);
      tl.fromTo("#s04-kicker", {{ opacity: 0, y: 12 }}, {{ opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }}, 0.20);
      tl.fromTo("#s04-title", {{ opacity: 0, y: 18 }}, {{ opacity: 1, y: 0, duration: 0.42, ease: "power3.out" }}, 0.26);
      tl.fromTo(["#s04-big", "#s04-sub"], {{ opacity: 0, x: 22 }}, {{ opacity: 1, x: 0, duration: 0.48, stagger: 0.08, ease: "power3.out" }}, 0.38);
      tl.fromTo("#s04-c1", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 0.72);
      tl.fromTo("#s04-sp1", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.42, ease: "power2.out" }}, 0.86);
      tl.fromTo("#s04-c2", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 0.98);
      tl.fromTo("#s04-sp2", {{ scaleY: 0 }}, {{ scaleY: 1, duration: 0.42, ease: "power2.out" }}, 1.12);
      tl.fromTo("#s04-c3", {{ opacity: 0, y: 26 }}, {{ opacity: 1, y: 0, duration: 0.48, ease: "power3.out" }}, 1.24);
      tl.fromTo("#s04-triad", {{ scale: 0.99, y: 4 }}, {{ scale: 1.02, y: -4, duration: 5.5, ease: "none" }}, 0.5);
      tl.fromTo("#s04-seal", {{ scale: 1.0, rotation: 0 }}, {{ scale: 1.05, rotation: 6, duration: 4.4, ease: "sine.inOut" }}, 1.5);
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
    <title>Cabos Submarinos 30s — HyperFrames Baseline</title>
    <script src="https://cdn.jsdelivr.net/npm/gsap@3.14.2/dist/gsap.min.js"></script>
    <script src="https://cdn.jsdelivr.net/npm/lottie-web@5.12.2/build/player/lottie_light.min.js"></script>
    <style>
      * { margin: 0; padding: 0; box-sizing: border-box; }
      html, body { width: 100%; height: 100%; overflow: hidden; background: #061220; }
      #root { position: relative; width: 100%; height: 100%; }
      .bg-base { position: absolute; inset: 0; background: #061220; }
    </style>
  </head>
  <body>
    <div id="root" data-composition-id="main" data-start="0" data-duration="30" data-width="1920" data-height="1080">
      <div class="bg-base" data-layout-ignore></div>

      <div id="s01" data-composition-id="s01" data-composition-src="compositions/s01.html" data-start="0" data-duration="8" data-track-index="1" data-track-kind="graphics" data-width="1920" data-height="1080" style="z-index: 2"></div>
      <div id="s02" data-composition-id="s02" data-composition-src="compositions/s02.html" data-start="8" data-duration="8" data-track-index="1" data-track-kind="graphics" data-width="1920" data-height="1080" style="z-index: 3"></div>
      <div id="s03" data-composition-id="s03" data-composition-src="compositions/s03.html" data-start="16" data-duration="8" data-track-index="1" data-track-kind="graphics" data-width="1920" data-height="1080" style="z-index: 4"></div>
      <div id="s04" data-composition-id="s04" data-composition-src="compositions/s04.html" data-start="24" data-duration="6" data-track-index="1" data-track-kind="graphics" data-width="1920" data-height="1080" style="z-index: 5"></div>

      <!-- Narração PT-BR (Track 2) -->
      <audio id="voz-01" class="clip" src="assets/voz/ato01.wav" data-start="0.28" data-duration="6.36" data-track-index="2" data-volume="1.0"></audio>
      <audio id="voz-02" class="clip" src="assets/voz/ato02.wav" data-start="8.34" data-duration="6.87" data-track-index="2" data-volume="1.0"></audio>
      <audio id="voz-03" class="clip" src="assets/voz/ato03.wav" data-start="16.34" data-duration="6.33" data-track-index="2" data-volume="1.0"></audio>
      <audio id="voz-04" class="clip" src="assets/voz/ato04.wav" data-start="24.28" data-duration="4.60" data-track-index="2" data-volume="1.0"></audio>

      <!-- Trilha BGM ducked sob a voz (Track 3) -->
      <audio id="bgm" class="clip" src="assets/audio/bgm_abyss_30s.wav" data-start="0" data-duration="30" data-track-index="3" data-volume="0.22" data-fade-in="0.5" data-fade-out="1.4"></audio>

      <!-- SFX Transições (Track 4) -->
      <audio id="sfx-w1" class="clip" src="assets/audio/sfx_whoosh.wav" data-start="7.65" data-duration="0.55" data-track-index="4" data-volume="0.38"></audio>
      <audio id="sfx-h1" class="clip" src="assets/audio/sfx_sub_hit.wav" data-start="8.90" data-duration="1.10" data-track-index="4" data-volume="0.34"></audio>
      <audio id="sfx-w2" class="clip" src="assets/audio/sfx_whoosh.wav" data-start="15.65" data-duration="0.55" data-track-index="4" data-volume="0.38"></audio>
      <audio id="sfx-h2" class="clip" src="assets/audio/sfx_sub_hit.wav" data-start="24.02" data-duration="1.10" data-track-index="4" data-volume="0.36"></audio>

      <!-- SFX Micro-eventos sincronizados com os Lotties (Track 5) -->
      <audio id="sfx-p1" class="clip" src="assets/audio/sfx_laser_pop.wav" data-start="0.88" data-duration="0.32" data-track-index="5" data-volume="0.30"></audio>
      <audio id="sfx-p2" class="clip" src="assets/audio/sfx_laser_pop.wav" data-start="9.15" data-duration="0.32" data-track-index="5" data-volume="0.30"></audio>
      <audio id="sfx-weld" class="clip" src="assets/audio/sfx_weld_spark.wav" data-start="18.65" data-duration="0.65" data-track-index="5" data-volume="0.36"></audio>
      <audio id="sfx-sonar" class="clip" src="assets/audio/sfx_sonar_ping.wav" data-start="20.48" data-duration="0.90" data-track-index="5" data-volume="0.30"></audio>
      <audio id="sfx-seal" class="clip" src="assets/audio/sfx_laser_pop.wav" data-start="24.95" data-duration="0.32" data-track-index="5" data-volume="0.32"></audio>
    </div>
    <script>
      window.__timelines["main"] = gsap.timeline({ paused: true });
    </script>
  </body>
</html>
"""

HYPERFRAMES_JSON = {
    "$schema": "https://hyperframes.heygen.com/schema/hyperframes.json",
    "registry": "https://raw.githubusercontent.com/heygen-com/hyperframes/main/registry",
    "paths": {"blocks": "compositions", "components": "compositions/components", "assets": "assets"},
    "media": {"autoProxy": True},
    "authoringSkill": "hyperframes",
}

PACKAGE_JSON = {
    "name": "demo_cabos_submarinos_30s",
    "private": True,
    "type": "module",
    "scripts": {
        "check": "npx --yes hyperframes@0.9.41 check",
        "render": "npx --yes hyperframes@0.9.41 render",
    },
}

for fn, content in [("s01.html", S01_HTML), ("s02.html", S02_HTML), ("s03.html", S03_HTML), ("s04.html", S04_HTML)]:
    with open(os.path.join(COMP_DIR, fn), "w", encoding="utf-8") as f:
        f.write(content)

with open(os.path.join(BASE, "index.html"), "w", encoding="utf-8") as f:
    f.write(INDEX_HTML)
with open(os.path.join(BASE, "hyperframes.json"), "w", encoding="utf-8") as f:
    json.dump(HYPERFRAMES_JSON, f, indent=2)
with open(os.path.join(BASE, "package.json"), "w", encoding="utf-8") as f:
    json.dump(PACKAGE_JSON, f, indent=2)

print("Projeto HyperFrames demo_cabos_submarinos_30s montado!")
