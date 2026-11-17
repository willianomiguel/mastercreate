"""Gera do zero 7 animações Bodymovin `lottie.json` (60 fps) para
`demo_falcon9_pouso_30s` ("Como um Foguete de 14 Andares Pousa de Ré no Mar"):
1. `booster_reentry_plume.json` (440x580, 480f) — Estágio 1 descendo com onda de plasma + jatos RCS
2. `grid_fin_actuator.json` (480x380, 480f) — Aleta hipersônica de titânio desviando linhas supersônicas
3. `suicide_burn_curve.json` (940x560, 480f) — Curva Altitude x Velocidade do Hoverslam (Suicide Burn)
4. `merlin_gimbal_plume.json` (260x340, 480f) — Bocal Merlin em gimbal vetorial + diamantes de Mach
5. `droneship_landing_rig.json` (720x640, 480f) — Rig hierárquico: Barco-drone + abertura das 4 pernas + pouso
6. `radar_altimeter_loop.json` (220x220, 120f) — Loop sem costura 360° do radar altímetro
7. `reuse_orbit_seal.json` (190x190, 360f) — Anel orbital de reutilização + selo de missão cumprida
"""
import json
import math
import os
import time

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "assets", "lottie")
os.makedirs(OUT_DIR, exist_ok=True)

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
    out = []
    for idx, item in enumerate(stops):
        t, val = item[0], item[1]
        ease_name = item[2] if len(item) > 2 else "linear"
        v = val if isinstance(val, list) else [val]
        node = {"t": round(float(t), 2), "s": v}
        if idx < len(stops) - 1:
            ox, oy, ix, iy = EASES[ease_name]
            node["o"] = {"x": ox, "y": oy}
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


def rect_shape(w, h, r=0, p=(0, 0)):
    return {"ty": "rc", "d": 1, "s": st_prop([w, h]), "p": st_prop(list(p)), "r": st_prop(r), "nm": "rect"}


def ellipse_shape(w, h, p=(0, 0)):
    return {"ty": "el", "d": 1, "s": st_prop([w, h]), "p": st_prop(list(p)), "nm": "ellipse"}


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


def group(name, items, tr=None):
    return {"ty": "gr", "nm": name, "it": items + [tr or tr_group()]}


def shape_layer(ind, name, shapes, ks=None, ip=0, op=480, parent=None):
    lyr = {
        "ddd": 0,
        "ind": ind,
        "ty": 4,
        "nm": name,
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


def null_layer(ind, name, ks=None, ip=0, op=480, parent=None):
    lyr = {
        "ddd": 0,
        "ind": ind,
        "ty": 3,
        "nm": name,
        "sr": 1,
        "ks": ks or ks_layer(),
        "ao": 0,
        "ip": ip,
        "op": op,
        "st": 0,
        "bm": 0,
    }
    if parent is not None:
        lyr["parent"] = parent
    return lyr


def save_lottie(filename, w, h, op, layers, fr=60):
    doc = {
        "v": "5.7.8",
        "fr": fr,
        "ip": 0,
        "op": op,
        "w": w,
        "h": h,
        "nm": filename.replace(".json", ""),
        "ddd": 0,
        "assets": [],
        "layers": layers,
    }
    with open(os.path.join(OUT_DIR, filename), "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))


# 1. ATO 01 ESQ — BOOSTER EM REENTRADA + ONDA DE PLASMA + JATOS RCS (440x580, 480f)
def make_booster_reentry():
    layers = []
    # Root null com micro-correção de atitude
    root_r = kf_series([
        (0, [-7, 0, 0], "entrance_sharp"),
        (90, [4, 0, 0], "settle_soft"),
        (190, [-3, 0, 0], "travel_balanced"),
        (300, [2.5, 0, 0], "travel_balanced"),
        (400, [-1.5, 0, 0], "settle_soft"),
        (480, [0, 0, 0]),
    ])
    root_p = kf_series([
        (0, [220, 250, 0], "entrance_sharp"),
        (60, [220, 290, 0], "settle_soft"),
        (240, [220, 282, 0], "travel_balanced"),
        (480, [220, 292, 0]),
    ])
    layers.append(null_layer(1, "booster_root", ks=ks_layer(p=root_p, r=root_r)))

    # Jatos de gás frio RCS (topo esq e topo dir disparando em contratempo)
    rcs_l_op = kf_series([(0, 0), (50, 95), (95, 10), (260, 0), (285, 90), (330, 0), (480, 0)])
    layers.append(
        shape_layer(
            2,
            "rcs_puff_left",
            [
                group(
                    "puff_l",
                    [
                        sh_path([(-24, -142), (-96, -162), (-96, -122)], closed=True),
                        fill("#7dd3fc", opacity=75),
                    ],
                )
            ],
            ks=ks_layer(o=rcs_l_op),
            parent=1,
        )
    )
    rcs_r_op = kf_series([(0, 0), (145, 0), (170, 95), (220, 0), (365, 0), (390, 88), (435, 0), (480, 0)])
    layers.append(
        shape_layer(
            3,
            "rcs_puff_right",
            [
                group(
                    "puff_r",
                    [
                        sh_path([(24, -142), (96, -162), (96, -122)], closed=True),
                        fill("#7dd3fc", opacity=75),
                    ],
                )
            ],
            ks=ks_layer(o=rcs_r_op),
            parent=1,
        )
    )

    # Corpo do Booster (14 andares: interstage preto + tanque branco + pernas recolhidas + 2 grid fins)
    layers.append(
        shape_layer(
            4,
            "booster_body",
            [
                group("gridfin_l", [rect_shape(28, 12, r=3, p=(-36, -124)), fill("#94a3b8"), stroke("#e2e8f0", 2)]),
                group("gridfin_r", [rect_shape(28, 12, r=3, p=(36, -124)), fill("#94a3b8"), stroke("#e2e8f0", 2)]),
                group("interstage", [rect_shape(46, 46, r=4, p=(0, -132)), fill("#1e293b"), stroke("#64748b", 2)]),
                group("tank", [rect_shape(46, 220, r=4, p=(0, 0)), fill("#f8fafc"), stroke("#cbd5e1", 2)]),
                group("raceway", [rect_shape(6, 210, r=2, p=(0, 2)), fill("#334155")]),
                group("legs_folded_l", [sh_path([(-23, 110), (-15, 42), (-23, 48)], closed=True), fill("#0f172a"), stroke("#475569", 2)]),
                group("legs_folded_r", [sh_path([(23, 110), (15, 42), (23, 48)], closed=True), fill("#0f172a"), stroke("#475569", 2)]),
                group("octaweb", [rect_shape(50, 22, r=4, p=(0, 116)), fill("#0f172a"), stroke("#64748b", 2)]),
            ],
            ks=ks_layer(o=kf_series([(0, 0), (22, 100), (480, 100)])),
            parent=1,
        )
    )

    # Onda de Choque de Plasma Hipersônico (abaixo dos motores)
    bow_sc = kf_series([
        (0, [75, 75, 100], "entrance_sharp"),
        (45, [104, 106, 100], "settle_soft"),
        (120, [96, 94, 100], "travel_balanced"),
        (200, [105, 108, 100], "travel_balanced"),
        (290, [95, 92, 100], "travel_balanced"),
        (380, [103, 105, 100], "travel_balanced"),
        (480, [98, 98, 100]),
    ])
    layers.append(
        shape_layer(
            5,
            "plasma_bow_shock",
            [
                group(
                    "shock_arc_outer",
                    [
                        sh_path(
                            [(-148, 110), (0, 198), (148, 110)],
                            in_t=[[0, 0], [-74, 0], [0, 0]],
                            out_t=[[0, 0], [74, 0], [0, 0]],
                            closed=False,
                        ),
                        stroke("#ff6b2c", 12, opacity=75),
                    ],
                ),
                group(
                    "shock_arc_core",
                    [
                        sh_path(
                            [(-102, 126), (0, 182), (102, 126)],
                            in_t=[[0, 0], [-52, 0], [0, 0]],
                            out_t=[[0, 0], [52, 0], [0, 0]],
                            closed=False,
                        ),
                        stroke("#ffd166", 7, opacity=95),
                    ],
                ),
                group(
                    "entry_plume",
                    [
                        sh_path([(-18, 128), (0, 232), (18, 128)], closed=True),
                        fill("#ff8c42", opacity=88),
                    ],
                ),
            ],
            ks=ks_layer(s=bow_sc, o=kf_series([(0, 0), (28, 100), (480, 100)])),
            parent=1,
        )
    )

    # Linhas verticais de vento supersônico subindo ao redor
    for idx, x_off in enumerate([-135, -88, 88, 135]):
        st_f = idx * 24
        layers.append(
            shape_layer(
                10 + idx,
                f"air_streak_{idx}",
                [
                    group(
                        "streak",
                        [
                            sh_path([(x_off, 520), (x_off, 60)], closed=False),
                            trim(
                                start=kf_series([(st_f, 0), (st_f + 90, 75), (st_f + 91, 0), (st_f + 190, 75), (st_f + 191, 0), (480, 85)]),
                                end=kf_series([(st_f, 18), (st_f + 90, 100), (st_f + 91, 18), (st_f + 190, 100), (st_f + 191, 18), (480, 100)]),
                            ),
                            stroke("#38bdf8", 3, opacity=48),
                        ],
                    )
                ],
                ks=ks_layer(p=(220, 0, 0)),
            )
        )

    save_lottie("booster_reentry_plume.json", 440, 580, 480, layers)


# 2. ATO 01 DIR — ALETA EM GRADE DE TITÂNIO (GRID FIN) + FLUXO SUPERSÔNICO (480x380, 480f)
def make_grid_fin():
    layers = []
    # Linhas de fluxo aerodinâmico desviadas
    for i, y0 in enumerate([88, 148, 232, 292]):
        defl = -24 if y0 < 190 else 24
        d_st = 10 + i * 16
        layers.append(
            shape_layer(
                20 + i,
                f"flow_line_{i}",
                [
                    group(
                        "stream",
                        [
                            sh_path(
                                [(28, y0), (220, y0), (452, y0 + defl)],
                                in_t=[[0, 0], [-55, 0], [-65, 0]],
                                out_t=[[55, 0], [55, defl * 0.35], [0, 0]],
                                closed=False,
                            ),
                            trim(
                                start=kf_series([(0, 0), (d_st, 0), (d_st + 110, 58), (d_st + 111, 0), (d_st + 240, 58), (d_st + 241, 0), (480, 62)]),
                                end=kf_series([(0, 0), (d_st + 35, 42, "entrance_sharp"), (d_st + 110, 100), (d_st + 111, 38), (d_st + 240, 100), (d_st + 241, 38), (480, 100)]),
                            ),
                            stroke("#38bdf8" if i % 2 == 0 else "#ffd166", 4, opacity=82),
                        ],
                    )
                ],
            )
        )

    # Eixo hidráulico fixo + Aleta waffle inclinável
    fin_rot = kf_series([
        (0, [-18, 0, 0], "entrance_sharp"),
        (80, [14, 0, 0], "settle_soft"),
        (185, [-12, 0, 0], "travel_balanced"),
        (295, [11, 0, 0], "travel_balanced"),
        (400, [-8, 0, 0], "settle_soft"),
        (480, [6, 0, 0]),
    ])
    grid_items = [
        rect_shape(164, 164, r=14, p=(0, 0)),
        fill("#0f172a", opacity=85),
        stroke("#e2e8f0", 6),
    ]
    waffle_groups = [group("frame", grid_items)]
    for off in [-42, 0, 42]:
        waffle_groups.append(group(f"v_{off}", [sh_path([(off, -78), (off, 78)]), stroke("#94a3b8", 4)]))
        waffle_groups.append(group(f"h_{off}", [sh_path([(-78, off), (78, off)]), stroke("#94a3b8", 4)]))
    waffle_groups.append(group("hub_pin", [ellipse_shape(28, 28, p=(0, 0)), fill("#ff6b2c"), stroke("#ffffff", 3)]))

    layers.append(
        shape_layer(
            1,
            "titanium_waffle",
            waffle_groups,
            ks=ks_layer(
                p=(240, 190, 0),
                r=fin_rot,
                s=kf_series([(0, [70, 70, 100], "expressive_pop"), (36, [100, 100, 100]), (480, [100, 100, 100])]),
                o=kf_series([(0, 0), (24, 100), (480, 100)]),
            ),
        )
    )
    save_lottie("grid_fin_actuator.json", 480, 380, 480, layers)


# 3. ATO 02 — CURVA DE DESACELERAÇÃO SUICIDE BURN / HOVERSLAM (940x560, 480f)
def make_suicide_burn_curve():
    layers = []
    # Eixos Altitude (Y) x Velocidade/Tempo (X)
    layers.append(
        shape_layer(
            10,
            "axes_grid",
            [
                group("grid_h1", [sh_path([(96, 150), (860, 150)]), stroke("#334155", 2, opacity=65, dashes=[{"n": "d", "nm": "dash", "v": st_prop(8)}, {"n": "g", "nm": "gap", "v": st_prop(8)}])]),
                group("grid_h2", [sh_path([(96, 295), (860, 295)]), stroke("#334155", 2, opacity=65, dashes=[{"n": "d", "nm": "dash", "v": st_prop(8)}, {"n": "g", "nm": "gap", "v": st_prop(8)}])]),
                group("sea_level", [sh_path([(96, 456), (874, 456)]), stroke("#38bdf8", 4, opacity=90)]),
                group("axis_y", [sh_path([(96, 68), (96, 456)]), stroke("#94a3b8", 4, opacity=85)]),
            ],
            ks=ks_layer(o=kf_series([(0, 0), (26, 100), (480, 100)])),
        )
    )

    # Curva Vermelha Tracejada (Sem Ignição -> Impacto no Mar)
    layers.append(
        shape_layer(
            8,
            "ballistic_crash_curve",
            [
                group(
                    "crash_line",
                    [
                        sh_path(
                            [(112, 92), (340, 240), (515, 456)],
                            in_t=[[0, 0], [-75, -52], [-50, -82]],
                            out_t=[[85, 45], [70, 50], [0, 0]],
                            closed=False,
                        ),
                        trim(end=kf_series([(15, 0, "entrance_sharp"), (110, 100), (480, 100)])),
                        stroke("#ef4444", 5, opacity=72, dashes=[{"n": "d", "nm": "dash", "v": st_prop(12)}, {"n": "g", "nm": "gap", "v": st_prop(10)}]),
                    ],
                )
            ],
        )
    )

    # Curva Hoverslam Dourada/Verde (Ignição exata em X=340, Y=240 -> Tangente suave v=0 em Y=456, X=812)
    layers.append(
        shape_layer(
            6,
            "hoverslam_curve",
            [
                group(
                    "burn_path",
                    [
                        sh_path(
                            [(112, 92), (340, 240), (580, 412), (812, 456)],
                            in_t=[[0, 0], [-75, -52], [-90, -56], [-115, 0]],
                            out_t=[[85, 45], [85, 62], [88, 36], [0, 0]],
                            closed=False,
                        ),
                        trim(end=kf_series([(24, 0, "entrance_sharp"), (96, 36, "travel_balanced"), (220, 100, "settle_soft"), (480, 100)])),
                        stroke("#ffd166", 8, opacity=100),
                    ],
                )
            ],
        )
    )

    # Anel pulsante no Ponto Crítico de Ignição (340, 240)
    layers.append(
        shape_layer(
            4,
            "ignition_node",
            [
                group(
                    "pulse_ring",
                    [ellipse_shape(58, 58), stroke("#ff6b2c", 4, opacity=kf_series([(75, 0), (96, 95), (190, 20), (280, 90), (380, 25), (480, 85)]))],
                    tr=tr_group(s=kf_series([(75, [50, 50]), (190, [135, 135]), (191, [55, 55]), (380, [135, 135]), (381, [55, 55]), (480, [120, 120])])),
                ),
                group("dot_core", [ellipse_shape(24, 24), fill("#ff6b2c"), stroke("#ffffff", 4)]),
            ],
            ks=ks_layer(
                p=(340, 240, 0),
                s=kf_series([(75, [0, 0, 100], "expressive_pop"), (104, [100, 100, 100]), (480, [100, 100, 100])]),
            ),
        )
    )

    # Ponto Verde Cravado no Touchdown (v = 0 km/h, h = 0,0 m em 812, 456)
    layers.append(
        shape_layer(
            2,
            "zero_zero_touchdown",
            [
                group("td_glow", [ellipse_shape(52, 52), fill("#22c55e", opacity=kf_series([(205, 0), (232, 38), (350, 16), (480, 34)]))]),
                group("td_dot", [ellipse_shape(26, 26), fill("#22c55e"), stroke("#ffffff", 4)]),
            ],
            ks=ks_layer(
                p=(812, 456, 0),
                s=kf_series([(205, [0, 0, 100], "expressive_pop"), (236, [100, 100, 100]), (480, [100, 100, 100])]),
            ),
        )
    )

    save_lottie("suicide_burn_curve.json", 940, 560, 480, layers)


# 4. ATO 02 AUX — BOCAL MERLIN EM GIMBAL VETORIAL + DIAMANTES DE MACH (260x340, 480f)
def make_merlin_gimbal():
    gimbal_r = kf_series([
        (0, [-9, 0, 0], "settle_soft"),
        (75, [9, 0, 0], "travel_balanced"),
        (155, [-7, 0, 0], "travel_balanced"),
        (240, [8, 0, 0], "travel_balanced"),
        (330, [-6, 0, 0], "travel_balanced"),
        (410, [5, 0, 0], "settle_soft"),
        (480, [0, 0, 0]),
    ])
    plume_sy = kf_series([
        (0, [85, 80]),
        (40, [102, 114]),
        (90, [94, 92]),
        (150, [104, 116]),
        (220, [95, 90]),
        (300, [103, 115]),
        (390, [96, 94]),
        (480, [100, 106]),
    ])
    layers = [
        shape_layer(
            1,
            "gimbal_assembly",
            [
                group("mount", [rect_shape(76, 22, r=5, p=(0, -12)), fill("#334155"), stroke("#94a3b8", 3)]),
                group("bell", [sh_path([(-24, 0), (-46, 68), (46, 68), (24, 0)], closed=True), fill("#1e293b"), stroke("#cbd5e1", 4)]),
                group(
                    "plume_outer",
                    [
                        sh_path([(-38, 70), (0, 232), (38, 70)], closed=True),
                        fill("#ff6b2c", opacity=92),
                    ],
                    tr=tr_group(a=(0, 70), p=(0, 70), s=plume_sy),
                ),
                group(
                    "mach_diamonds",
                    [
                        sh_path([(0, 82), (16, 112), (0, 142), (-16, 112)], closed=True),
                        sh_path([(0, 146), (11, 172), (0, 198), (-11, 172)], closed=True),
                        fill("#fffbeb", opacity=95),
                    ],
                    tr=tr_group(a=(0, 70), p=(0, 70), s=plume_sy),
                ),
            ],
            ks=ks_layer(
                p=(130, 62, 0),
                r=gimbal_r,
                o=kf_series([(0, 0), (25, 100), (480, 100)]),
            ),
        )
    ]
    save_lottie("merlin_gimbal_plume.json", 260, 340, 480, layers)


# 5. ATO 03 — RIG HIERÁRQUICO POUSO NO BARCO-DRONE + ABERTURA DAS 4 PERNAS (720x640, 480f)
def make_droneship_landing_rig():
    layers = []

    # Null do Barco-Drone balançando levemente nas ondas (centro 360, 534)
    ship_r = kf_series([
        (0, [-2.2, 0, 0], "travel_balanced"),
        (120, [2.0, 0, 0], "travel_balanced"),
        (240, [-1.2, 0, 0], "settle_soft"),
        (360, [0.8, 0, 0], "settle_soft"),
        (480, [-0.5, 0, 0]),
    ])
    layers.append(null_layer(10, "droneship_root", ks=ks_layer(p=(360, 534, 0), r=ship_r)))

    # Convés do Barco-Drone ("Of Course I Still Love You")
    layers.append(
        shape_layer(
            11,
            "droneship_hull",
            [
                group("deck_top", [rect_shape(420, 14, r=4, p=(0, -14)), fill("#334155"), stroke("#38bdf8", 3)]),
                group("bullseye_ring", [ellipse_shape(130, 16, p=(0, -14)), stroke("#ffd166", 3)]),
                group("hull_body", [sh_path([(-200, -7), (-176, 36), (176, 36), (200, -7)], closed=True), fill("#0f172a"), stroke("#64748b", 3)]),
                group("thruster_pod_l", [rect_shape(26, 16, r=4, p=(-142, 42)), fill("#38bdf8", opacity=80)]),
                group("thruster_pod_r", [rect_shape(26, 16, r=4, p=(142, 42)), fill("#38bdf8", opacity=80)]),
            ],
            parent=10,
        )
    )

    # Ondas oceânicas suaves na base
    layers.append(
        shape_layer(
            12,
            "ocean_swell",
            [
                group(
                    "wave_line",
                    [
                        sh_path(
                            [(40, 574), (200, 560), (360, 576), (520, 560), (680, 574)],
                            in_t=[[0, 0], [-50, 0], [-50, 0], [-50, 0], [-50, 0]],
                            out_t=[[50, 0], [50, 0], [50, 0], [50, 0], [0, 0]],
                            closed=False,
                        ),
                        stroke("#38bdf8", 4, opacity=55),
                    ],
                )
            ],
        )
    )

    # Root Null do Booster descendo e pousando exatamente em Y=454 (onde pernas tocam convés Y=520)
    booster_p = kf_series([
        (0, [378, 128, 0], "entrance_sharp"),
        (95, [365, 255, 0], "travel_balanced"),
        (185, [360, 368, 0], "settle_soft"),
        (252, [360, 442, 0], "settle_soft"),  # Touchdown cravado em t=4.20s (252f)!
        (268, [360, 446, 0], "settle_soft"),  # Amortecimento hidráulico das pernas
        (480, [360, 445, 0]),
    ])
    booster_r = kf_series([
        (0, [6.5, 0, 0], "entrance_sharp"),
        (110, [-3.0, 0, 0], "travel_balanced"),
        (210, [1.2, 0, 0], "settle_soft"),
        (252, [0.0, 0, 0]),
        (480, [0.0, 0, 0]),
    ])
    layers.append(null_layer(1, "landing_booster_root", ks=ks_layer(p=booster_p, r=booster_r)))

    # Chama do Motor Central (apaga suavemente logo após touchdown em f=255)
    flame_op = kf_series([(0, 95), (248, 100), (272, 0), (480, 0)])
    flame_sc = kf_series([
        (0, [100, 115, 100]),
        (80, [94, 95, 100]),
        (160, [108, 128, 100]),
        (245, [115, 92, 100]),
        (272, [40, 10, 100]),
        (480, [40, 10, 100]),
    ])
    layers.append(
        shape_layer(
            5,
            "landing_plume",
            [
                group("outer_fire", [sh_path([(-18, 0), (0, 112), (18, 0)], closed=True), fill("#ff6b2c")]),
                group("inner_core", [sh_path([(-9, 0), (0, 74), (9, 0)], closed=True), fill("#fffbeb")]),
            ],
            ks=ks_layer(p=(0, 36, 0), s=flame_sc, o=flame_op),
            parent=1,
        )
    )

    # Perna Esquerda Articulada (abre de recolhida vertical para diagonal em f=132..195 -> t=2.2s..3.25s)
    # Pivot na base esquerda do tanque (-22, 28)
    leg_l_rot = kf_series([
        (0, [0, 0, 0]),
        (126, [0, 0, 0], "entrance_sharp"),
        (192, [-118, 0, 0], "expressive_pop"),
        (252, [-118, 0, 0]),
        (268, [-121, 0, 0], "settle_soft"),
        (480, [-120, 0, 0]),
    ])
    layers.append(
        shape_layer(
            2,
            "carbon_leg_left",
            [
                group(
                    "strut_l",
                    [
                        sh_path([(0, 0), (4, -92), (-8, -92)], closed=True),
                        fill("#1e293b"),
                        stroke("#e2e8f0", 3),
                    ],
                ),
                group("pad_l", [ellipse_shape(16, 8, p=(-2, -92)), fill("#ffd166")]),
            ],
            ks=ks_layer(p=(-22, 28, 0), r=leg_l_rot),
            parent=1,
        )
    )

    # Perna Direita Articulada (simétrica, pivot em +22, 28)
    leg_r_rot = kf_series([
        (0, [0, 0, 0]),
        (126, [0, 0, 0], "entrance_sharp"),
        (192, [118, 0, 0], "expressive_pop"),
        (252, [118, 0, 0]),
        (268, [121, 0, 0], "settle_soft"),
        (480, [120, 0, 0]),
    ])
    layers.append(
        shape_layer(
            3,
            "carbon_leg_right",
            [
                group(
                    "strut_r",
                    [
                        sh_path([(0, 0), (-4, -92), (8, -92)], closed=True),
                        fill("#1e293b"),
                        stroke("#e2e8f0", 3),
                    ],
                ),
                group("pad_r", [ellipse_shape(16, 8, p=(2, -92)), fill("#ffd166")]),
            ],
            ks=ks_layer(p=(22, 28, 0), r=leg_r_rot),
            parent=1,
        )
    )

    # Corpo Principal do Booster (acima das pernas: -220..+34)
    layers.append(
        shape_layer(
            4,
            "booster_hull",
            [
                group("gf_l", [rect_shape(24, 10, r=2, p=(-32, -196)), fill("#94a3b8"), stroke("#e2e8f0", 2)]),
                group("gf_r", [rect_shape(24, 10, r=2, p=(32, -196)), fill("#94a3b8"), stroke("#e2e8f0", 2)]),
                group("interstage", [rect_shape(44, 42, r=3, p=(0, -204)), fill("#0f172a"), stroke("#64748b", 2)]),
                group("tank", [rect_shape(44, 206, r=3, p=(0, -80)), fill("#f8fafc"), stroke("#cbd5e1", 2)]),
                group("soot_band", [rect_shape(42, 74, r=0, p=(0, -24)), fill("#334155", opacity=55)]),
                group("octaweb", [rect_shape(48, 20, r=3, p=(0, 26)), fill("#0f172a"), stroke("#94a3b8", 2)]),
                group("center_leg_pod", [rect_shape(10, 62, r=4, p=(0, 8)), fill("#1e293b"), stroke("#cbd5e1", 2)]),
            ],
            parent=1,
        )
    )

    save_lottie("droneship_landing_rig.json", 720, 640, 480, layers)


# 6. ATO 03 AUX — LOOP SEM COSTURA 360° DO RADAR ALTÍMETRO (220x220, 120f)
def make_radar_loop():
    layers = [
        shape_layer(
            3,
            "radar_rings",
            [
                group("outer", [ellipse_shape(192, 192), fill("#06101f", opacity=86), stroke("#38bdf8", 3, opacity=80)]),
                group("mid", [ellipse_shape(126, 126), stroke("#38bdf8", 2, opacity=42)]),
                group("inner", [ellipse_shape(62, 62), stroke("#38bdf8", 2, opacity=35)]),
                group("cross_h", [sh_path([(-92, 0), (92, 0)]), stroke("#38bdf8", 1.5, opacity=30)]),
                group("cross_v", [sh_path([(0, -92), (0, 92)]), stroke("#38bdf8", 1.5, opacity=30)]),
            ],
            ks=ks_layer(p=(110, 110, 0)),
            op=120,
        ),
        shape_layer(
            2,
            "radar_sweep",
            [
                group("wedge", [sh_path([(0, 0), (0, -92), (65, -65)], closed=True), fill("#38bdf8", opacity=32)]),
                group("needle", [sh_path([(0, 0), (0, -92)]), stroke("#ffd166", 4, opacity=95)]),
            ],
            ks=ks_layer(p=(110, 110, 0), r=kf_series([(0, [0, 0, 0]), (120, [360, 0, 0])])),
            op=120,
        ),
        shape_layer(
            1,
            "target_blip",
            [
                group(
                    "blip",
                    [
                        ellipse_shape(16, 16, p=(28, -36)),
                        fill("#22c55e", opacity=kf_series([(0, 30), (18, 100), (75, 25), (120, 30)])),
                    ],
                )
            ],
            ks=ks_layer(p=(110, 110, 0)),
            op=120,
        ),
    ]
    save_lottie("radar_altimeter_loop.json", 220, 220, 120, layers)


# 7. ATO 04 — ANEL ORBITAL DE REUTILIZAÇÃO + CHECK DE MISSÃO (190x190, 360f)
def make_reuse_seal():
    layers = [
        shape_layer(
            1,
            "check_mark",
            [
                group(
                    "check",
                    [
                        sh_path([(-28, 2), (-8, 22), (30, -18)], closed=False),
                        trim(end=kf_series([(0, 0), (24, 0, "entrance_sharp"), (56, 100), (360, 100)])),
                        stroke("#ffffff", 9),
                    ],
                )
            ],
            ks=ks_layer(p=(95, 95, 0)),
            op=360,
        ),
        shape_layer(
            2,
            "core_ring",
            [
                group(
                    "ring_draw",
                    [
                        ellipse_shape(128, 128),
                        fill("#0b192c", opacity=90),
                        trim(end=kf_series([(0, 0, "entrance_sharp"), (42, 100), (360, 100)])),
                        stroke("#22c55e", 7),
                    ],
                )
            ],
            ks=ks_layer(
                p=(95, 95, 0),
                s=kf_series([(0, [68, 68, 100], "expressive_pop"), (38, [100, 100, 100]), (360, [100, 100, 100])]),
            ),
            op=360,
        ),
        shape_layer(
            3,
            "orbit_dashed",
            [
                group(
                    "orbit",
                    [
                        ellipse_shape(166, 166),
                        stroke("#38bdf8", 3, opacity=55, dashes=[{"n": "d", "nm": "dash", "v": st_prop(10)}, {"n": "g", "nm": "gap", "v": st_prop(8)}]),
                    ],
                ),
                group("sat_a", [ellipse_shape(14, 14, p=(83, 0)), fill("#ffd166")]),
                group("sat_b", [ellipse_shape(12, 12, p=(-83, 0)), fill("#38bdf8")]),
            ],
            ks=ks_layer(p=(95, 95, 0), r=kf_series([(0, [0, 0, 0]), (360, [180, 0, 0])])),
            op=360,
        ),
    ]
    save_lottie("reuse_orbit_seal.json", 190, 190, 360, layers)


if __name__ == "__main__":
    t0 = time.perf_counter()
    make_booster_reentry()
    make_grid_fin()
    make_suicide_burn_curve()
    make_merlin_gimbal()
    make_droneship_landing_rig()
    make_radar_loop()
    make_reuse_seal()
    print(f"  [7 Lotties 60fps Gerados do Zero em {time.perf_counter() - t0:.2f}s]")
