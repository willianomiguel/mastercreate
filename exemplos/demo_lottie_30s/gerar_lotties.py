"""Gera 6 animações Lottie/Bodymovin JSON puras seguindo a especificação do
repositório `diffusionstudio/lottie` (`text-to-lottie`: `lottie-spec-map.md`,
`motion-taste.md`, `design-taste.md` e `recipe-diagram-technical.md`), 100%
compatíveis com `lottie-web` (`renderer: "svg"`) + `window.__hfLottie` no HyperFrames.
"""
import json
import math
import os

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "assets", "lottie")
os.makedirs(OUT_DIR, exist_ok=True)

# Âncoras de easing oficiais de `skills/text-to-lottie/references/motion-taste.md`
EASES = {
    "entrance_sharp": ([0.20], [0.75], [0.34], [0.94]),
    "settle_soft": ([0.00], [0.65], [0.51], [0.99]),
    "kinetic_ui": ([0.85], [0.46], [0.14], [0.53]),
    "expressive_pop": ([0.94], [0.75], [0.34], [0.94]),
    "travel_balanced": ([1.00], [0.49], [0.00], [0.55]),
    "exit_accelerate": ([1.00], [0.02], [0.54], [0.42]),
    "linear": ([0.0], [0.0], [1.0], [1.0]),
}


def hex_rgb(h):
    h = h.lstrip("#")
    return [round(int(h[i : i + 2], 16) / 255.0, 4) for i in (0, 2, 4)] + [1]


def st_prop(val):
    return {"a": 0, "k": val}


def kf_series(stops):
    """Converte [(frame, val_list, ease_to_next), ...] em keyframes Lottie válidos."""
    out = []
    for idx, item in enumerate(stops):
        t, val = item[0], item[1]
        ease_name = item[2] if len(item) > 2 else "linear"
        v = val if isinstance(val, list) else [val]
        node = {"t": round(float(t), 2), "s": v}
        if idx < len(stops) - 1:
            ox, oy, ix, iy = EASES[ease_name]
            node["o"] = {"x": ox, "y": oy}
            # No Lottie, `i` fica no keyframe de destino ou no próprio segmento:
            # Em lottie-web 5.x (formato padrão Bodymovin v5.7+), cada keyframe k[n]
            # define o intervalo [k[n].t -> k[n+1].t] usando k[n].o e k[n].i!
            node["i"] = {"x": ix, "y": iy}
        out.append(node)
    return {"a": 1, "k": out}


def tr_group(p=(0, 0), a=(0, 0), s=(100, 100), r=0, o=100):
    return {
        "ty": "tr",
        "p": p if isinstance(p, dict) else st_prop(list(p)),
        "a": a if isinstance(a, dict) else st_prop(list(a)),
        "s": s if isinstance(s, dict) else st_prop(list(s)),
        "r": r if isinstance(r, dict) else st_prop(r),
        "o": o if isinstance(o, dict) else st_prop(o),
        "sk": st_prop(0),
        "sa": st_prop(0),
    }


def ks_layer(p=(0, 0, 0), a=(0, 0, 0), s=(100, 100, 100), r=0, o=100):
    def wrap3(v):
        if isinstance(v, dict):
            return v
        lst = list(v)
        return st_prop(lst if len(lst) == 3 else lst + [0])

    def wrap_s3(v):
        if isinstance(v, dict):
            return v
        lst = list(v)
        return st_prop(lst if len(lst) == 3 else lst + [100])

    return {
        "o": o if isinstance(o, dict) else st_prop(o),
        "r": r if isinstance(r, dict) else st_prop(r),
        "p": wrap3(p),
        "a": wrap3(a),
        "s": wrap_s3(s),
    }


def sh_path(pts, in_t=None, out_t=None, closed=False):
    n = len(pts)
    in_t = in_t or [[0, 0] for _ in range(n)]
    out_t = out_t or [[0, 0] for _ in range(n)]
    return {
        "ty": "sh",
        "ks": st_prop(
            {
                "c": closed,
                "v": [[round(x, 2), round(y, 2)] for x, y in pts],
                "i": [[round(x, 2), round(y, 2)] for x, y in in_t],
                "o": [[round(x, 2), round(y, 2)] for x, y in out_t],
            }
        ),
    }


def fill(color_hex, opacity=100):
    return {
        "ty": "fl",
        "c": st_prop(hex_rgb(color_hex)),
        "o": opacity if isinstance(opacity, dict) else st_prop(opacity),
        "r": 1,
        "nm": "fill",
    }


def stroke(color_hex, width=4, opacity=100, lc=2, lj=2, dashes=None):
    st = {
        "ty": "st",
        "c": st_prop(hex_rgb(color_hex)),
        "o": opacity if isinstance(opacity, dict) else st_prop(opacity),
        "w": width if isinstance(width, dict) else st_prop(width),
        "lc": lc,
        "lj": lj,
        "nm": "stroke",
    }
    if dashes:
        st["d"] = dashes
    return st


def trim(start=0, end=100, offset=0):
    return {
        "ty": "tm",
        "s": start if isinstance(start, dict) else st_prop(start),
        "e": end if isinstance(end, dict) else st_prop(end),
        "o": offset if isinstance(offset, dict) else st_prop(offset),
        "m": 1,
        "nm": "trim",
    }


def shape_layer(ind, nm, shapes, ks=None, ip=0, op=480, parent=None):
    lyr = {
        "ddd": 0,
        "ind": ind,
        "ty": 4,
        "nm": nm,
        "sr": 1,
        "ks": ks or ks_layer(),
        "ao": 0,
        "shapes": shapes,
        "ip": ip,
        "op": op,
        "st": 0,
        "bm": 0,
    }
    if parent is not None:
        lyr["parent"] = parent
    return lyr


def null_layer(ind, nm, ks, ip=0, op=480, parent=None):
    lyr = {
        "ddd": 0,
        "ind": ind,
        "ty": 3,
        "nm": nm,
        "sr": 1,
        "ks": ks,
        "ao": 0,
        "ip": ip,
        "op": op,
        "st": 0,
        "bm": 0,
    }
    if parent is not None:
        lyr["parent"] = parent
    return lyr


def save_lottie(filename, doc):
    path = os.path.join(OUT_DIR, filename)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))
    print(f"OK: {filename} ({os.path.getsize(path):,} bytes)")


# ============================================================================
# 1. `flow_trace_diagram.json` — Cena 1 (Direita: Flow-Trace 60fps vs Estático)
# ============================================================================
def build_flow_trace():
    W, H, OP = 820, 560, 480
    layers = []

    # Nós: entrada (130, 280) -> hub central (410, 280) -> saída sup (690, 155) e inf (690, 405)
    # Camadas no Lottie empilham de CIMA para BAIXO (índice 0 na lista fica na FRENTE).
    # Vamos construir de trás para frente e inverter no final!
    back_to_front = []

    # Trilhas-guia escuras de fundo (sempre visíveis para estrutura limpa)
    guide_shapes = [
        {
            "ty": "gr",
            "nm": "guides",
            "it": [
                sh_path([(130, 280), (410, 280)]),
                sh_path([(410, 280), (530, 280), (575, 155), (690, 155)],
                        in_t=[[0, 0], [-35, 0], [-35, 0], [0, 0]],
                        out_t=[[0, 0], [35, 0], [35, 0], [0, 0]]),
                sh_path([(410, 280), (530, 280), (575, 405), (690, 405)],
                        in_t=[[0, 0], [-35, 0], [-35, 0], [0, 0]],
                        out_t=[[0, 0], [35, 0], [35, 0], [0, 0]]),
                stroke("#1e3a5f", width=4, opacity=55),
                tr_group(),
            ],
        }
    ]
    back_to_front.append(shape_layer(10, "guide-rails", guide_shapes, op=OP))

    # Rota 1: Entrada -> Hub (frames 12..54) com Trim Path `entrance_sharp`
    r1 = [
        {
            "ty": "gr",
            "nm": "route-in",
            "it": [
                sh_path([(130, 280), (410, 280)]),
                trim(0, kf_series([(0, [0]), (12, [0], "entrance_sharp"), (54, [100]), (OP, [100])])),
                stroke("#38bdf8", width=6, opacity=100),
                tr_group(),
            ],
        }
    ]
    back_to_front.append(shape_layer(11, "trace-in", r1, op=OP))

    # Rota 2: Hub -> Saída Superior (frames 64..115, laranja magma)
    r2 = [
        {
            "ty": "gr",
            "nm": "route-top",
            "it": [
                sh_path([(410, 280), (530, 280), (575, 155), (690, 155)],
                        in_t=[[0, 0], [-38, 0], [-38, 0], [0, 0]],
                        out_t=[[0, 0], [38, 0], [38, 0], [0, 0]]),
                trim(0, kf_series([(0, [0]), (64, [0], "entrance_sharp"), (116, [100]), (OP, [100])])),
                stroke("#e8551a", width=6, opacity=100),
                tr_group(),
            ],
        }
    ]
    back_to_front.append(shape_layer(12, "trace-top", r2, op=OP))

    # Rota 3: Hub -> Saída Inferior (frames 74..128, âmbar)
    r3 = [
        {
            "ty": "gr",
            "nm": "route-bot",
            "it": [
                sh_path([(410, 280), (530, 280), (575, 405), (690, 405)],
                        in_t=[[0, 0], [-38, 0], [-38, 0], [0, 0]],
                        out_t=[[0, 0], [38, 0], [38, 0], [0, 0]]),
                trim(0, kf_series([(0, [0]), (74, [0], "entrance_sharp"), (128, [100]), (OP, [100])])),
                stroke("#ffd166", width=5, opacity=95),
                tr_group(),
            ],
        }
    ]
    back_to_front.append(shape_layer(13, "trace-bot", r3, op=OP))

    # Pacotes de energia contínuos percorrendo as rotas com Trim-Window (s..e curtos) em múltiplos ciclos!
    for cyc in range(6):
        t0 = 70 + cyc * 64
        if t0 + 50 > OP:
            break
        pkt_in = [
            {
                "ty": "gr",
                "nm": f"pkt-in-{cyc}",
                "it": [
                    sh_path([(130, 280), (410, 280)]),
                    trim(
                        kf_series([(0, [0]), (t0, [0], "travel_balanced"), (t0 + 36, [88]), (t0 + 44, [100])]),
                        kf_series([(0, [0]), (t0, [12], "travel_balanced"), (t0 + 36, [100]), (t0 + 44, [100])]),
                    ),
                    stroke("#ffffff", width=9, opacity=kf_series([(0, [0]), (t0 - 2, [0]), (t0 + 4, [100]), (t0 + 38, [100]), (t0 + 45, [0])])),
                    tr_group(),
                ],
            }
        ]
        back_to_front.append(shape_layer(20 + cyc * 2, f"packet-in-{cyc}", pkt_in, op=OP))

        t1 = t0 + 28
        if t1 + 48 <= OP:
            pkt_out = [
                {
                    "ty": "gr",
                    "nm": f"pkt-top-{cyc}",
                    "it": [
                        sh_path([(410, 280), (530, 280), (575, 155), (690, 155)],
                                in_t=[[0, 0], [-38, 0], [-38, 0], [0, 0]],
                                out_t=[[0, 0], [38, 0], [38, 0], [0, 0]]),
                        trim(
                            kf_series([(0, [0]), (t1, [0], "travel_balanced"), (t1 + 38, [86]), (t1 + 46, [100])]),
                            kf_series([(0, [0]), (t1, [14], "travel_balanced"), (t1 + 38, [100]), (t1 + 46, [100])]),
                        ),
                        stroke("#ffd166", width=9, opacity=kf_series([(0, [0]), (t1 - 2, [0]), (t1 + 4, [100]), (t1 + 40, [100]), (t1 + 47, [0])])),
                        tr_group(),
                    ],
                }
            ]
            back_to_front.append(shape_layer(21 + cyc * 2, f"packet-top-{cyc}", pkt_out, op=OP))

    # Anel orbital girando em torno do Hub Central (410, 280) + satélites
    orbit_ks = ks_layer(
        p=(410, 280, 0),
        r=kf_series([(0, [0], "linear"), (OP, [360])]),
        s=kf_series([(0, [60, 60, 100]), (50, [60, 60, 100], "settle_soft"), (86, [100, 100, 100]), (OP, [100, 100, 100])]),
        o=kf_series([(0, [0]), (48, [0], "entrance_sharp"), (75, [90]), (OP, [90])]),
    )
    orbit_shapes = [
        {
            "ty": "gr",
            "nm": "ring",
            "it": [
                {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([186, 186])},
                stroke("#38bdf8", width=2.2, opacity=55, dashes=[
                    {"n": "d", "nm": "dash", "v": st_prop(10)},
                    {"n": "g", "nm": "gap", "v": st_prop(10)},
                ]),
                tr_group(),
            ],
        },
        {
            "ty": "gr",
            "nm": "sat-1",
            "it": [
                {"ty": "el", "d": 1, "p": st_prop([93, 0]), "s": st_prop([14, 14])},
                fill("#e8551a"),
                tr_group(),
            ],
        },
        {
            "ty": "gr",
            "nm": "sat-2",
            "it": [
                {"ty": "el", "d": 1, "p": st_prop([-93, 0]), "s": st_prop([12, 12])},
                fill("#38bdf8"),
                tr_group(),
            ],
        },
    ]
    back_to_front.append(shape_layer(40, "hub-orbit", orbit_shapes, ks=orbit_ks, op=OP))

    # Ondas de pulso no Hub Central com phase-offset
    for p_idx in range(4):
        pf = 58 + p_idx * 95
        pulse_ks = ks_layer(
            p=(410, 280, 0),
            s=kf_series([(0, [55, 55, 100]), (pf, [55, 55, 100], "settle_soft"), (pf + 70, [165, 165, 100]), (OP, [165, 165, 100])]),
            o=kf_series([(0, [0]), (pf, [75], "settle_soft"), (pf + 70, [0]), (OP, [0])]),
        )
        pulse_sh = [
            {
                "ty": "gr",
                "nm": "pulse",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([130, 130])},
                    stroke("#38bdf8", width=3, opacity=100),
                    tr_group(),
                ],
            }
        ]
        back_to_front.append(shape_layer(45 + p_idx, f"hub-pulse-{p_idx}", pulse_sh, ks=pulse_ks, op=OP))

    # Função auxiliar p/ criar cada Nó rico (interior com barras vivas, não caixa vazia!)
    def make_node(ind, nm, cx, cy, w, h, hit_frame, accent_hex):
        ks = ks_layer(
            p=(cx, cy, 0),
            s=kf_series([
                (0, [82, 82, 100]),
                (max(0, hit_frame - 2), [82, 82, 100], "expressive_pop"),
                (hit_frame + 16, [104, 104, 100], "settle_soft"),
                (hit_frame + 30, [100, 100, 100]),
                (OP, [100, 100, 100]),
            ]),
            o=kf_series([
                (0, [32]),
                (max(0, hit_frame - 2), [32], "entrance_sharp"),
                (hit_frame + 14, [100]),
                (OP, [100]),
            ]),
        )
        # Barras internas animadas mostrando estado vivo dentro do nó (`recipe-diagram-technical.md`)
        b1_w = kf_series([(0, [12]), (hit_frame + 6, [12], "settle_soft"), (hit_frame + 40, [w * 0.56]), (hit_frame + 140, [w * 0.42], "travel_balanced"), (hit_frame + 240, [w * 0.62]), (OP, [w * 0.56])])
        shapes = [
            # Ponto de status vivo no canto superior esquerdo
            {
                "ty": "gr",
                "nm": "status-dot",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([-w * 0.32, -h * 0.22]), "s": st_prop([12, 12])},
                    fill(accent_hex),
                    tr_group(),
                ],
            },
            # Barra de telemetria interna animada
            {
                "ty": "gr",
                "nm": "bar-fill",
                "it": [
                    sh_path([(-w * 0.34, h * 0.18), (w * 0.32, h * 0.18)]),
                    trim(0, kf_series([(0, [0]), (hit_frame + 8, [0], "settle_soft"), (hit_frame + 46, [100]), (hit_frame + 160, [68], "travel_balanced"), (hit_frame + 280, [96]), (OP, [92])])),
                    stroke(accent_hex, width=8, opacity=100),
                    tr_group(),
                ],
            },
            # Trilha da barra interna
            {
                "ty": "gr",
                "nm": "bar-bg",
                "it": [
                    sh_path([(-w * 0.34, h * 0.18), (w * 0.32, h * 0.18)]),
                    stroke("#1e3a5f", width=8, opacity=80),
                    tr_group(),
                ],
            },
            # Linha secundária interna
            {
                "ty": "gr",
                "nm": "line-top",
                "it": [
                    sh_path([(-w * 0.16, -h * 0.22), (w * 0.28, -h * 0.22)]),
                    stroke("#94a3b8", width=5, opacity=75),
                    tr_group(),
                ],
            },
            # Corpo do nó
            {
                "ty": "gr",
                "nm": "card-body",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, 0]), "s": st_prop([w, h]), "r": st_prop(16)},
                    stroke(accent_hex, width=3, opacity=95),
                    fill("#0c1c33", opacity=98),
                    tr_group(),
                ],
            },
        ]
        return shape_layer(ind, nm, shapes, ks=ks, op=OP)

    back_to_front.append(make_node(60, "node-source", 130, 280, 136, 92, 6, "#38bdf8"))
    back_to_front.append(make_node(61, "node-hub", 410, 280, 148, 108, 52, "#38bdf8"))
    back_to_front.append(make_node(62, "node-top", 690, 155, 136, 88, 112, "#e8551a"))
    back_to_front.append(make_node(63, "node-bot", 690, 405, 136, 88, 124, "#ffd166"))

    layers = list(reversed(back_to_front))
    save_lottie(
        "flow_trace_diagram.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "flow-trace-diagram", "ddd": 0, "assets": [], "layers": layers},
    )


# ============================================================================
# 2. `subduction_cross_section.json` — Cena 2 (Explicativo: Subducção + Magma)
# ============================================================================
def build_subduction():
    W, H, OP = 1120, 720, 480
    b2f = []

    # 1. Manto profundo quente (base)
    mantle_pts = [(40, 390), (1080, 390), (1080, 680), (40, 680)]
    b2f.append(
        shape_layer(
            1,
            "mantle-base",
            [{"ty": "gr", "nm": "m", "it": [sh_path(mantle_pts, closed=True), fill("#2b1410", opacity=95), tr_group()]}],
            op=OP,
        )
    )

    # 2. Oceano profundo azul (#1f5d8c da GRAMATICA.md) com leve ondulação na superfície
    ocean_pts = [(40, 150), (545, 150), (490, 295), (40, 245)]
    b2f.append(
        shape_layer(
            2,
            "ocean-water",
            [
                {
                    "ty": "gr",
                    "nm": "oc",
                    "it": [
                        sh_path(ocean_pts, closed=True),
                        stroke("#4cc9f0", width=2.5, opacity=80),
                        fill("#1f5d8c", opacity=88),
                        tr_group(),
                    ],
                }
            ],
            ks=ks_layer(o=kf_series([(0, [0]), (24, [100], "settle_soft"), (OP, [100])])),
            op=OP,
        )
    )

    # 3. Placa Oceânica mergulhando (subducção)
    slab_pts = [(40, 245), (490, 295), (855, 650), (745, 680), (435, 375), (40, 330)]
    b2f.append(
        shape_layer(
            3,
            "oceanic-slab",
            [
                {
                    "ty": "gr",
                    "nm": "slab",
                    "it": [
                        sh_path(slab_pts, closed=True),
                        stroke("#94a3b8", width=2.5, opacity=75),
                        fill("#3b4958", opacity=98),
                        tr_group(),
                    ],
                }
            ],
            ks=ks_layer(
                p=kf_series([(0, [-30, -12, 0], "settle_soft"), (38, [0, 0, 0]), (OP, [8, 8, 0])]),
                o=kf_series([(0, [0]), (22, [100]), (OP, [100])]),
            ),
            op=OP,
        )
    )

    # 4. Placa Continental + Cone Vulcânico à direita
    cont_pts = [(495, 292), (650, 235), (760, 128), (795, 128), (890, 235), (1080, 235), (1080, 415), (630, 415)]
    b2f.append(
        shape_layer(
            4,
            "continental-crust",
            [
                {
                    "ty": "gr",
                    "nm": "crust",
                    "it": [
                        sh_path(cont_pts, closed=True),
                        stroke("#a88968", width=2.5, opacity=85),
                        fill("#6b5642", opacity=98),
                        tr_group(),
                    ],
                }
            ],
            ks=ks_layer(o=kf_series([(0, [0]), (28, [100], "settle_soft"), (OP, [100])])),
            op=OP,
        )
    )

    # 5. Fluxos de água infiltrando pela falha de subducção (Trim Paths azuis brilhantes!)
    fault_line_1 = [(260, 210), (492, 294), (675, 478), (790, 595)]
    fault_line_2 = [(350, 235), (508, 308), (690, 492)]
    b2f.append(
        shape_layer(
            10,
            "water-infiltration-main",
            [
                {
                    "ty": "gr",
                    "nm": "wflow",
                    "it": [
                        sh_path(fault_line_1,
                                in_t=[[0, 0], [-30, -10], [-25, -25], [0, 0]],
                                out_t=[[30, 10], [25, 25], [25, 25], [0, 0]]),
                        trim(0, kf_series([(0, [0]), (25, [0], "entrance_sharp"), (110, [100]), (OP, [100])])),
                        stroke("#38bdf8", width=6, opacity=95),
                        tr_group(),
                    ],
                }
            ],
            op=OP,
        )
    )

    # Pacotes de água descendo ciclicamente na falha (mostra claramente o movimento interno contínuo!)
    for idx in range(7):
        st_f = 45 + idx * 54
        if st_f + 62 > OP:
            break
        b2f.append(
            shape_layer(
                12 + idx,
                f"water-pulse-{idx}",
                [
                    {
                        "ty": "gr",
                        "nm": "wp",
                        "it": [
                            sh_path(fault_line_1,
                                    in_t=[[0, 0], [-30, -10], [-25, -25], [0, 0]],
                                    out_t=[[30, 10], [25, 25], [25, 25], [0, 0]]),
                            trim(
                                kf_series([(0, [0]), (st_f, [0], "travel_balanced"), (st_f + 54, [86]), (st_f + 62, [100])]),
                                kf_series([(0, [0]), (st_f, [14], "travel_balanced"), (st_f + 54, [100]), (st_f + 62, [100])]),
                            ),
                            stroke("#e0f2fe", width=9, opacity=kf_series([(0, [0]), (st_f - 2, [0]), (st_f + 5, [100]), (st_f + 54, [100]), (st_f + 62, [0])])),
                            tr_group(),
                        ],
                    }
                ],
                op=OP,
            )
        )

    # 6. Ondas sísmicas concêntricas na zona de pressão a 180 km (cx=655, cy=465)
    for s_idx in range(6):
        sf = 82 + s_idx * 62
        if sf + 75 > OP:
            break
        b2f.append(
            shape_layer(
                30 + s_idx,
                f"seismic-ring-{s_idx}",
                [
                    {
                        "ty": "gr",
                        "nm": "sring",
                        "it": [
                            {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([150, 150])},
                            stroke("#ffd166", width=3.2, opacity=100),
                            tr_group(),
                        ],
                    }
                ],
                ks=ks_layer(
                    p=(655, 465, 0),
                    s=kf_series([(0, [18, 18, 100]), (sf, [18, 18, 100], "settle_soft"), (sf + 72, [155, 155, 100]), (OP, [155, 155, 100])]),
                    o=kf_series([(0, [0]), (sf - 1, [0]), (sf + 4, [92], "settle_soft"), (sf + 72, [0]), (OP, [0])]),
                ),
                op=OP,
            )
        )

    # 7. Plumas de magma ascendentes (#d9541e -> #ffd166) subindo do manto hidratado até o vulcão (777, 128)!
    plume_main = [(695, 500), (745, 395), (768, 265), (777, 128)]
    plume_side = [(640, 445), (725, 345), (768, 235), (777, 128)]
    for p_i, pts in enumerate([plume_main, plume_side]):
        t_start = 112 + p_i * 22
        b2f.append(
            shape_layer(
                45 + p_i,
                f"magma-channel-{p_i}",
                [
                    {
                        "ty": "gr",
                        "nm": "mc",
                        "it": [
                            sh_path(pts,
                                    in_t=[[0, 0], [-10, 35], [-6, 35], [0, 0]],
                                    out_t=[[10, -35], [6, -35], [4, -25], [0, 0]]),
                            trim(0, kf_series([(0, [0]), (t_start, [0], "entrance_sharp"), (t_start + 74, [100]), (OP, [100])])),
                            stroke("#d9541e" if p_i == 0 else "#ff7b3a", width=11 if p_i == 0 else 6, opacity=95),
                            tr_group(),
                        ],
                    }
                ],
                op=OP,
            )
        )

    # Bolsas incandescentes de magma subindo continuamente até a cratera
    for m_idx in range(6):
        mf = 140 + m_idx * 52
        if mf + 58 > OP:
            break
        b2f.append(
            shape_layer(
                52 + m_idx,
                f"magma-surge-{m_idx}",
                [
                    {
                        "ty": "gr",
                        "nm": "ms",
                        "it": [
                            sh_path(plume_main,
                                    in_t=[[0, 0], [-10, 35], [-6, 35], [0, 0]],
                                    out_t=[[10, -35], [6, -35], [4, -25], [0, 0]]),
                            trim(
                                kf_series([(0, [0]), (mf, [0], "travel_balanced"), (mf + 48, [85]), (mf + 56, [100])]),
                                kf_series([(0, [0]), (mf, [16], "travel_balanced"), (mf + 48, [100]), (mf + 56, [100])]),
                            ),
                            stroke("#ffd166", width=10, opacity=kf_series([(0, [0]), (mf - 2, [0]), (mf + 5, [100]), (mf + 48, [100]), (mf + 56, [0])])),
                            tr_group(),
                        ],
                    }
                ],
                op=OP,
            )
        )

    # Brilho pulsante na cratera do vulcão (777, 124) quando o magma chega!
    b2f.append(
        shape_layer(
            70,
            "crater-glow",
            [
                {
                    "ty": "gr",
                    "nm": "cg",
                    "it": [
                        {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([44, 24])},
                        fill("#ffd166", opacity=95),
                        tr_group(),
                    ],
                },
                {
                    "ty": "gr",
                    "nm": "cg-outer",
                    "it": [
                        {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([84, 46])},
                        fill("#d9541e", opacity=55),
                        tr_group(),
                    ],
                },
            ],
            ks=ks_layer(
                p=(777, 124, 0),
                s=kf_series([
                    (0, [20, 20, 100]),
                    (178, [20, 20, 100], "expressive_pop"),
                    (198, [120, 120, 100], "settle_soft"),
                    (240, [92, 92, 100], "travel_balanced"),
                    (300, [125, 125, 100], "travel_balanced"),
                    (360, [95, 95, 100], "travel_balanced"),
                    (420, [122, 122, 100], "settle_soft"),
                    (OP, [105, 105, 100]),
                ]),
                o=kf_series([(0, [0]), (176, [0]), (192, [100]), (OP, [100])]),
            ),
            op=OP,
        )
    )

    save_lottie(
        "subduction_cross_section.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "subduction-cross-section", "ddd": 0, "assets": [], "layers": list(reversed(b2f))},
    )


# ============================================================================
# 3. `cartoon_scientist_rig.json` — Cena 3 (Boneco Articulado Hierárquico)
# ============================================================================
def build_cartoon_rig():
    W, H, OP = 760, 760, 480
    # Hierarquia de parentesco Lottie:
    # 1: hip (null) -> 2: torso -> 3: head -> 4: eyes
    #               -> 5: arm_r_upper -> 6: arm_r_fore (aponta p/ direita c/ antecipação + overshoot!)
    #               -> 7: arm_l_upper -> 8: arm_l_fore
    # 1: hip        -> 9: leg_l, 10: leg_r

    # Hip entra caminhando com bounce nos primeiros 96 frames (1.6s), planta os pés, faz squash na ideia (frame 145) e no alarme (frame 270)
    hip_stops_x = [(0, [130], "settle_soft"), (96, [350]), (OP, [350])]
    hip_y_pts = []
    for f in range(0, 97, 12):
        up = (f // 12) % 2 == 1
        hip_y_pts.append((f, [468 if up else 484], "travel_balanced"))
    hip_y_pts += [
        (136, [484], "entrance_sharp"),
        (146, [498], "expressive_pop"),  # squash de antecipação!
        (160, [466], "settle_soft"),     # salto curto na ideia!
        (178, [484]),
        (268, [484], "entrance_sharp"),
        (278, [496], "expressive_pop"),
        (292, [474], "settle_soft"),
        (312, [484]),
        (OP, [484]),
    ]

    hip = null_layer(
        1,
        "hip",
        ks={
            "o": st_prop(100),
            "r": st_prop(0),
            "p": {"s": True, "x": kf_series(hip_stops_x), "y": kf_series(hip_y_pts)},
            "a": st_prop([0, 0, 0]),
            "s": st_prop([100, 100, 100]),
        },
        op=OP,
    )

    torso = shape_layer(
        2,
        "torso",
        [
            # Jaleco / gravata laranja
            {
                "ty": "gr",
                "nm": "tie",
                "it": [
                    sh_path([(-10, -142), (10, -142), (14, -68), (0, -52), (-14, -68)], closed=True),
                    fill("#e8551a"),
                    tr_group(),
                ],
            },
            {
                "ty": "gr",
                "nm": "coat",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, -88]), "s": st_prop([124, 176]), "r": st_prop(52)},
                    stroke("#0f172a", width=7),
                    fill("#f8fafc"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(0, 0, 0),
            r=kf_series([
                (0, [5], "settle_soft"),
                (96, [0]),
                (138, [0], "entrance_sharp"),
                (148, [-6], "expressive_pop"),
                (164, [4], "settle_soft"),
                (186, [0]),
                (270, [0], "kinetic_ui"),
                (284, [-5], "settle_soft"),
                (310, [1]),
                (OP, [0]),
            ]),
            s=kf_series([
                (0, [100, 100, 100]),
                (138, [100, 100, 100], "entrance_sharp"),
                (148, [106, 94, 100], "expressive_pop"),
                (162, [96, 105, 100], "settle_soft"),
                (180, [100, 100, 100]),
                (240, [100, 102, 100], "travel_balanced"),
                (320, [100, 99, 100], "travel_balanced"),
                (400, [100, 102, 100], "travel_balanced"),
                (OP, [100, 100, 100]),
            ]),
        ),
        op=OP,
        parent=1,
    )

    head = shape_layer(
        3,
        "head",
        [
            # Sorriso / boca expressiva
            {
                "ty": "gr",
                "nm": "mouth",
                "it": [
                    sh_path([(-18, -38), (0, -26), (22, -40)],
                            in_t=[[0, 0], [-10, 0], [0, 0]],
                            out_t=[[0, 0], [10, 0], [0, 0]]),
                    stroke("#0f172a", width=6),
                    tr_group(),
                ],
            },
            # Cabeça cartoon limpa com contorno forte
            {
                "ty": "gr",
                "nm": "skull",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([4, -68]), "s": st_prop([148, 142])},
                    stroke("#0f172a", width=7),
                    fill("#fde68a"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(0, -166, 0),
            r=kf_series([
                (0, [-3], "travel_balanced"),
                (48, [3], "travel_balanced"),
                (96, [0]),
                (140, [0], "entrance_sharp"),
                (152, [-8], "expressive_pop"),
                (170, [5], "settle_soft"),
                (195, [2]),
                (272, [2], "kinetic_ui"),
                (288, [-6], "settle_soft"),
                (320, [0]),
                (OP, [0]),
            ]),
        ),
        op=OP,
        parent=2,
    )

    # Olhos com piscadas naturais nos frames 54, 198, 360
    eyes = shape_layer(
        4,
        "eyes",
        [
            {
                "ty": "gr",
                "nm": "eye-l",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([-14, -76]), "s": st_prop([18, 24])},
                    fill("#0f172a"),
                    tr_group(),
                ],
            },
            {
                "ty": "gr",
                "nm": "eye-r",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([30, -76]), "s": st_prop([18, 24])},
                    fill("#0f172a"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(0, 0, 0),
            s=kf_series([
                (0, [100, 100, 100]),
                (52, [100, 100, 100]), (55, [100, 12, 100]), (59, [100, 100, 100]),
                (150, [100, 100, 100]), (158, [115, 118, 100], "settle_soft"), (185, [100, 100, 100]),
                (198, [100, 100, 100]), (201, [100, 12, 100]), (205, [100, 100, 100]),
                (358, [100, 100, 100]), (361, [100, 12, 100]), (365, [100, 100, 100]),
                (OP, [100, 100, 100]),
            ]),
        ),
        op=OP,
        parent=3,
    )

    # Braço direito (na frente): balança ao andar, puxa antecipação no frame 142 e APONTA p/ os ativos Lottie no frame 156!
    arm_r_up = shape_layer(
        5,
        "arm-r-upper",
        [
            {
                "ty": "gr",
                "nm": "upper",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, 38]), "s": st_prop([34, 90]), "r": st_prop(17)},
                    stroke("#0f172a", width=7),
                    fill("#38bdf8"),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(
            p=(28, -142, 0),
            r=kf_series([
                (0, [24], "travel_balanced"), (24, [-22], "travel_balanced"),
                (48, [24], "travel_balanced"), (72, [-20], "travel_balanced"),
                (96, [-6]),
                (136, [-6], "entrance_sharp"),
                (146, [22], "expressive_pop"),     # antecipação p/ trás!
                (158, [-112], "settle_soft"),      # overshoot apontando p/ cima-direita!
                (172, [-102]),
                (268, [-102], "travel_balanced"),
                (286, [-74], "settle_soft"),       # aponta p/ o cronômetro ao lado!
                (360, [-78]),
                (OP, [-76]),
            ]),
        ),
        op=OP,
        parent=2,
    )

    arm_r_fore = shape_layer(
        6,
        "arm-r-fore",
        [
            {
                "ty": "gr",
                "nm": "hand",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 78]), "s": st_prop([36, 36])},
                    stroke("#0f172a", width=7),
                    fill("#fde68a"),
                    tr_group(),
                ],
            },
            {
                "ty": "gr",
                "nm": "fore",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, 36]), "s": st_prop([30, 82]), "r": st_prop(15)},
                    stroke("#0f172a", width=7),
                    fill("#38bdf8"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(0, 72, 0),
            r=kf_series([
                (0, [-18]),
                (96, [-24]),
                (138, [-24], "entrance_sharp"),
                (148, [-48], "expressive_pop"),
                (160, [8], "settle_soft"),
                (174, [0]),
                (270, [0], "kinetic_ui"),
                (286, [-14], "settle_soft"),
                (OP, [-10]),
            ]),
        ),
        op=OP,
        parent=5,
    )

    # Braço esquerdo (atrás do tronco)
    arm_l = shape_layer(
        7,
        "arm-l",
        [
            {
                "ty": "gr",
                "nm": "al",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, 56]), "s": st_prop([32, 128]), "r": st_prop(16)},
                    stroke("#0f172a", width=7),
                    fill("#1e3a5f"),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(
            p=(-34, -140, 0),
            r=kf_series([
                (0, [-22], "travel_balanced"), (24, [22], "travel_balanced"),
                (48, [-22], "travel_balanced"), (72, [20], "travel_balanced"),
                (96, [12]),
                (148, [26], "settle_soft"),
                (175, [14]),
                (275, [32], "settle_soft"),
                (310, [16]),
                (OP, [16]),
            ]),
        ),
        op=OP,
        parent=2,
    )

    # Pernas caminhando nos primeiros 96 frames e depois firmes no chão
    def make_leg(ind, nm, ox, sign, color):
        r_stops = [
            (0, [26 * sign], "travel_balanced"),
            (24, [-26 * sign], "travel_balanced"),
            (48, [26 * sign], "travel_balanced"),
            (72, [-24 * sign], "travel_balanced"),
            (96, [0]),
            (OP, [0]),
        ]
        return shape_layer(
            ind,
            nm,
            [
                {
                    "ty": "gr",
                    "nm": "shoe",
                    "it": [
                        {"ty": "rc", "d": 1, "p": st_prop([14, 152]), "s": st_prop([64, 28]), "r": st_prop(14)},
                        stroke("#0f172a", width=6),
                        fill("#e8551a"),
                        tr_group(),
                    ],
                },
                {
                    "ty": "gr",
                    "nm": "limb",
                    "it": [
                        {"ty": "rc", "d": 1, "p": st_prop([0, 76]), "s": st_prop([38, 152]), "r": st_prop(18)},
                        stroke("#0f172a", width=7),
                        fill(color),
                        tr_group(),
                    ],
                },
            ],
            ks=ks_layer(p=(ox, -10, 0), r=kf_series(r_stops)),
            op=OP,
            parent=1,
        )

    leg_l = make_leg(9, "leg-back", -20, -1, "#1e293b")
    leg_r = make_leg(10, "leg-front", 20, 1, "#334155")

    # Ordem frente -> fundo no array `layers` do Lottie:
    layers = [arm_r_fore, arm_r_up, eyes, head, torso, leg_r, leg_l, arm_l, hip]
    save_lottie(
        "cartoon_scientist_rig.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "cartoon-scientist-rig", "ddd": 0, "assets": [], "layers": layers},
    )


# ============================================================================
# 4. `idea_spark.json` — Micro-ativo transparente c/ Trim-Path Burst (Cena 3)
# ============================================================================
def build_idea_spark():
    W, H, OP = 360, 360, 480
    layers = []

    # Dispara explosão luminosa nos frames 152 (junto com o apontar do boneco) e de novo no 330!
    for burst_idx, bf in enumerate([152, 330]):
        # 8 raios radiais desenhando e sumindo pela cauda (Trim s & e)
        ray_items = []
        for k in range(8):
            ang = k * (math.pi / 4.0)
            r0, r1 = 58, 148
            ray_items.append(
                sh_path([
                    (180 + math.cos(ang) * r0, 180 + math.sin(ang) * r0),
                    (180 + math.cos(ang) * r1, 180 + math.sin(ang) * r1),
                ])
            )
        ray_items += [
            trim(
                kf_series([(0, [0]), (bf + 6, [0], "entrance_sharp"), (bf + 34, [100]), (OP, [100])]),
                kf_series([(0, [0]), (bf, [0], "expressive_pop"), (bf + 22, [100]), (OP, [100])]),
            ),
            stroke("#ffd166", width=9, opacity=100),
            tr_group(),
        ]
        layers.append(shape_layer(10 + burst_idx, f"rays-{burst_idx}", [{"ty": "gr", "nm": "r", "it": ray_items}], op=OP))

    # Estrela / Lâmpada central com squash & overshoot
    core_ks = ks_layer(
        p=(180, 180, 0),
        r=kf_series([
            (0, [-25]),
            (150, [-25], "expressive_pop"),
            (168, [8], "settle_soft"),
            (190, [0]),
            (328, [0], "expressive_pop"),
            (348, [12], "settle_soft"),
            (372, [0]),
            (OP, [0]),
        ]),
        s=kf_series([
            (0, [0, 0, 100]),
            (150, [0, 0, 100], "expressive_pop"),
            (164, [124, 124, 100], "settle_soft"),
            (178, [96, 96, 100], "settle_soft"),
            (192, [104, 104, 100]),
            (328, [100, 100, 100], "expressive_pop"),
            (342, [122, 122, 100], "settle_soft"),
            (360, [100, 100, 100]),
            (OP, [100, 100, 100]),
        ]),
    )
    star_pts = []
    for i in range(8):
        ang = i * (math.pi / 4.0) - math.pi / 2
        rad = 64 if i % 2 == 0 else 26
        star_pts.append((math.cos(ang) * rad, math.sin(ang) * rad))

    core_shapes = [
        {
            "ty": "gr",
            "nm": "star",
            "it": [
                sh_path(star_pts, closed=True),
                stroke("#e8551a", width=6),
                fill("#ffd166"),
                tr_group(),
            ],
        }
    ]
    layers.insert(0, shape_layer(1, "spark-core", core_shapes, ks=core_ks, op=OP))

    save_lottie(
        "idea_spark.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "idea-spark", "ddd": 0, "assets": [], "layers": layers},
    )


# ============================================================================
# 5. `chrono_panic.json` — Loop Seamless 120 frames (`loop: true` no HyperFrames!)
# ============================================================================
def build_chrono_panic():
    W, H, OP = 320, 320, 120  # 2.0s loop perfeito: frame 0 == frame 120!

    # Ponteiro rápido dá 2 voltas inteiras (0 -> 720 graus) p/ emenda invisível
    hand_fast = shape_layer(
        1,
        "hand-fast",
        [
            {
                "ty": "gr",
                "nm": "hf",
                "it": [
                    sh_path([(0, 10), (0, -68)]),
                    stroke("#e8551a", width=9),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(p=(160, 174, 0), r=kf_series([(0, [0], "linear"), (OP, [720])])),
        op=OP,
    )

    # Ponteiro lento dá 1 volta inteira (0 -> 360 graus)
    hand_slow = shape_layer(
        2,
        "hand-slow",
        [
            {
                "ty": "gr",
                "nm": "hs",
                "it": [
                    sh_path([(0, 6), (0, -44)]),
                    stroke("#0f172a", width=8),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(p=(160, 174, 0), r=kf_series([(0, [0], "linear"), (OP, [360])])),
        op=OP,
    )

    # Campainha superior vibrando em ciclo fechado (frame 0 == frame 120)
    bell_stops = []
    for f in range(0, OP + 1, 10):
        ang = 0 if (f in (0, OP)) else (14 if (f // 10) % 2 == 0 else -14)
        bell_stops.append((f, [ang], "travel_balanced"))

    bell = shape_layer(
        3,
        "top-bell",
        [
            {
                "ty": "gr",
                "nm": "b",
                "it": [
                    {"ty": "rc", "d": 1, "p": st_prop([0, -108]), "s": st_prop([66, 24]), "r": st_prop(12)},
                    stroke("#0f172a", width=6),
                    fill("#ffd166"),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(p=(160, 174, 0), r=kf_series(bell_stops)),
        op=OP,
    )

    # Corpo do relógio com pulsação suave periódica (100% -> 105% -> 100%)
    body = shape_layer(
        4,
        "watch-body",
        [
            {
                "ty": "gr",
                "nm": "ring-accent",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([154, 154])},
                    trim(0, kf_series([(0, [15], "travel_balanced"), (60, [92], "travel_balanced"), (OP, [15])])),
                    stroke("#e8551a", width=8, opacity=90),
                    tr_group(),
                ],
            },
            {
                "ty": "gr",
                "nm": "face",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([188, 188])},
                    stroke("#0f172a", width=8),
                    fill("#f8fafc"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(160, 174, 0),
            s=kf_series([(0, [100, 100, 100], "travel_balanced"), (30, [105, 96, 100], "travel_balanced"), (60, [100, 100, 100], "travel_balanced"), (90, [96, 105, 100], "travel_balanced"), (OP, [100, 100, 100])]),
        ),
        op=OP,
    )

    save_lottie(
        "chrono_panic.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "chrono-panic-loop", "ddd": 0, "assets": [], "layers": [hand_fast, hand_slow, bell, body]},
    )


# ============================================================================
# 6. `check_seal.json` — Cena 4 (Selo `check-complete` + anel orbital)
# ============================================================================
def build_check_seal():
    W, H, OP = 280, 280, 360

    check_mark = shape_layer(
        1,
        "check-stroke",
        [
            {
                "ty": "gr",
                "nm": "chk",
                "it": [
                    sh_path([(96, 144), (128, 176), (188, 110)]),
                    trim(0, kf_series([(0, [0]), (26, [0], "entrance_sharp"), (62, [100]), (OP, [100])])),
                    stroke("#38bdf8", width=14),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(
            p=(140, 140, 0),
            a=(140, 140, 0),
            s=kf_series([(0, [85, 85, 100]), (26, [85, 85, 100], "expressive_pop"), (64, [106, 106, 100], "settle_soft"), (84, [100, 100, 100]), (OP, [100, 100, 100])]),
        ),
        op=OP,
    )

    inner_ring = shape_layer(
        2,
        "inner-ring",
        [
            {
                "ty": "gr",
                "nm": "ir",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([176, 176])},
                    trim(0, kf_series([(0, [0], "entrance_sharp"), (46, [100]), (OP, [100])])),
                    stroke("#e8551a", width=7),
                    fill("#0c1c33", opacity=95),
                    tr_group(),
                ],
            }
        ],
        ks=ks_layer(p=(140, 140, 0)),
        op=OP,
    )

    outer_orbit = shape_layer(
        3,
        "outer-orbit",
        [
            {
                "ty": "gr",
                "nm": "oo",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([0, 0]), "s": st_prop([226, 226])},
                    stroke("#38bdf8", width=2.5, opacity=60, dashes=[
                        {"n": "d", "nm": "dash", "v": st_prop(12)},
                        {"n": "g", "nm": "gap", "v": st_prop(10)},
                    ]),
                    tr_group(),
                ],
            },
            {
                "ty": "gr",
                "nm": "dot",
                "it": [
                    {"ty": "el", "d": 1, "p": st_prop([113, 0]), "s": st_prop([12, 12])},
                    fill("#ffd166"),
                    tr_group(),
                ],
            },
        ],
        ks=ks_layer(
            p=(140, 140, 0),
            r=kf_series([(0, [0], "linear"), (OP, [240])]),
            o=kf_series([(0, [0]), (20, [90], "settle_soft"), (OP, [90])]),
        ),
        op=OP,
    )

    save_lottie(
        "check_seal.json",
        {"v": "5.7.4", "fr": 60, "ip": 0, "op": OP, "w": W, "h": H, "nm": "check-seal", "ddd": 0, "assets": [], "layers": [check_mark, inner_ring, outer_orbit]},
    )


if __name__ == "__main__":
    build_flow_trace()
    build_subduction()
    build_cartoon_rig()
    build_idea_spark()
    build_chrono_panic()
    build_check_seal()
