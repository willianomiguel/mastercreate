"""Gera do zero 7 animações Bodymovin `lottie.json` (60 fps) para o episódio
`demo_cabos_submarinos_30s` ("Por que 99% da Internet cruza o Fundo do Oceano"),
seguindo todas as regras de `diffusionstudio/lottie` (`output-rubric.md`,
`motion-taste.md`, `svg-compatibility.md`, zero mid-scene reset, loops perfeitos).
"""
import json
import math
import os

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
    return {
        "ty": "rc",
        "d": 1,
        "s": st_prop([w, h]),
        "p": st_prop(list(p)),
        "r": st_prop(r),
        "nm": "rect",
    }


def ellipse_shape(w, h, p=(0, 0)):
    return {
        "ty": "el",
        "d": 1,
        "s": st_prop([w, h]),
        "p": st_prop(list(p)),
        "nm": "ellipse",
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
        "v": "5.7.4",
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
    path = os.path.join(OUT_DIR, filename)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))
    print(f"  Lottie salvo: {filename} ({w}x{h}, {op} frames @ {fr}fps, {os.path.getsize(path)} bytes)")


# ==============================================================================
# 1. `satellite_myth_orbit.json` (420x420, 480f = 8.0s) — Ato 1 Esquerda
# ==============================================================================
def build_satellite_myth():
    op = 480
    layers = []

    # Sinal lento pontilhado (satélite -> terra) piscando devagar
    beam = group(
        "weak_beam",
        [
            sh_path([(210, 108), (210, 292)]),
            trim(
                start=kf_series([(0, 0), (120, 30), (240, 0), (360, 30), (480, 0)]),
                end=kf_series([(0, 45), (120, 95), (240, 45), (360, 95), (480, 45)]),
            ),
            stroke("#64748b", width=3, opacity=75, dashes=[{"n": "d", "nm": "dash", "v": st_prop(8)}, {"n": "g", "nm": "gap", "v": st_prop(10)}]),
        ],
    )
    layers.append(shape_layer(1, "beam", [beam], op=op))

    # Satélite orbitando levemente no topo
    sat_shapes = [
        group("panel_l", [rect_shape(54, 22, r=4, p=(-52, 0)), fill("#1e293b"), stroke("#64748b", width=2.5)]),
        group("panel_r", [rect_shape(54, 22, r=4, p=(52, 0)), fill("#1e293b"), stroke("#64748b", width=2.5)]),
        group("body", [rect_shape(36, 40, r=6, p=(0, 0)), fill("#334155"), stroke("#94a3b8", width=3)]),
        group("dish", [sh_path([(-14, 22), (0, 32), (14, 22)]), stroke("#cbd5e1", width=3)]),
        group(
            "slow_led",
            [
                ellipse_shape(8, 8, p=(0, -4)),
                fill("#f59e0b", opacity=kf_series([(0, 25), (60, 100), (120, 25), (180, 100), (240, 25), (300, 100), (360, 25), (420, 100), (480, 25)])),
            ],
        ),
    ]
    sat_ks = ks_layer(
        p=kf_series([(0, [196, 86, 0], "settle_soft"), (240, [224, 82, 0], "settle_soft"), (480, [196, 86, 0])]),
        r=kf_series([(0, -4, "settle_soft"), (240, 4, "settle_soft"), (480, -4)]),
    )
    layers.append(shape_layer(2, "satellite", sat_shapes, ks=sat_ks, op=op))

    # Arco de órbita distante
    orbit = group(
        "orbit_arc",
        [
            sh_path([(48, 128), (210, 68), (372, 128)], in_t=[(0, 0), (-70, 0), (0, 0)], out_t=[(0, 0), (70, 0), (0, 0)]),
            stroke("#334155", width=2, dashes=[{"n": "d", "nm": "dash", "v": st_prop(6)}, {"n": "g", "nm": "gap", "v": st_prop(8)}]),
        ],
    )
    layers.append(shape_layer(3, "orbit", [orbit], op=op))

    # Calota terrestre inferior discreta
    earth = [
        group("earth_body", [ellipse_shape(168, 168, p=(210, 356)), fill("#0f172a"), stroke("#475569", width=3)]),
        group("ping_dot", [ellipse_shape(12, 12, p=(210, 286)), fill("#64748b")]),
    ]
    layers.append(shape_layer(4, "earth_cap", earth, op=op))

    save_lottie("satellite_myth_orbit.json", 420, 420, op, layers)


# ==============================================================================
# 2. `globe_cable_network.json` (740x460, 480f = 8.0s) — Ato 1 Direita
# ==============================================================================
def build_globe_cable_network():
    op = 480
    layers = []

    # Nós intercontinentais: NY(148, 138), Fortaleza(236, 304), Lisboa(418, 152), Cidade do Cabo(458, 358), Tóquio(638, 184)
    hubs = [
        ("ny", 148, 138, "#38bdf8", 8),
        ("for", 236, 304, "#ff7b3a", 22),
        ("lis", 418, 152, "#38bdf8", 38),
        ("cpt", 458, 358, "#ffd166", 56),
        ("tyo", 638, 184, "#ff7b3a", 72),
    ]

    routes = [
        # (name, pts, in_t, out_t, col, draw_start, draw_end)
        ("r_ny_lis", [(148, 138), (284, 96), (418, 152)], [(0, 0), (-45, 0), (0, 0)], [(0, 0), (45, 0), (0, 0)], "#38bdf8", 10, 52),
        ("r_ny_for", [(148, 138), (168, 232), (236, 304)], [(0, 0), (-14, -30), (0, 0)], [(0, 0), (14, 30), (0, 0)], "#38bdf8", 18, 60),
        ("r_for_lis", [(236, 304), (318, 212), (418, 152)], [(0, 0), (-30, 26), (0, 0)], [(0, 0), (30, -26), (0, 0)], "#ff7b3a", 30, 78),
        ("r_for_cpt", [(236, 304), (346, 366), (458, 358)], [(0, 0), (-40, 0), (0, 0)], [(0, 0), (40, 0), (0, 0)], "#ffd166", 44, 92),
        ("r_lis_tyo", [(418, 152), (532, 118), (638, 184)], [(0, 0), (-44, 0), (0, 0)], [(0, 0), (44, 0), (0, 0)], "#ff7b3a", 58, 108),
    ]

    ind = 1
    # Anéis de pulso nos hubs
    for hname, hx, hy, hcol, hst in hubs:
        ring_ks = ks_layer(
            p=(hx, hy, 0),
            a=(0, 0, 0),
            s=kf_series([
                (0, [40, 40, 100]),
                (hst, [40, 40, 100], "entrance_sharp"),
                (hst + 55, [190, 190, 100]),
                (hst + 56, [55, 55, 100], "entrance_sharp"),
                (hst + 150, [205, 205, 100]),
                (hst + 151, [55, 55, 100], "entrance_sharp"),
                (hst + 260, [205, 205, 100]),
                (hst + 261, [55, 55, 100], "entrance_sharp"),
                (479, [205, 205, 100]),
            ]),
            o=kf_series([
                (0, 0),
                (hst, 85),
                (hst + 55, 0),
                (hst + 56, 80),
                (hst + 150, 0),
                (hst + 151, 80),
                (hst + 260, 0),
                (hst + 261, 80),
                (479, 0),
            ]),
        )
        layers.append(shape_layer(ind, f"pulse_{hname}", [group("r", [ellipse_shape(28, 28), stroke(hcol, width=2.2)])], ks=ring_ks, op=op))
        ind += 1

        core_ks = ks_layer(
            p=(hx, hy, 0),
            s=kf_series([(0, [0, 0, 100]), (hst, [0, 0, 100], "expressive_pop"), (hst + 22, [108, 108, 100], "settle_soft"), (hst + 36, [100, 100, 100])]),
        )
        layers.append(
            shape_layer(
                ind,
                f"hub_{hname}",
                [
                    group("outer", [ellipse_shape(22, 22), fill("#08111f"), stroke(hcol, width=3.5)]),
                    group("inner", [ellipse_shape(9, 9), fill("#ffffff")]),
                ],
                ks=core_ks,
                op=op,
            )
        )
        ind += 1

    # Pacotes de luz correndo continuamente pelas 5 rotas submarinas
    for idx, (rname, pts, in_t, out_t, rcol, ds, de) in enumerate(routes):
        # Pacotes laser repetidos ao longo dos 480 frames
        pkt_stops_s = [(0, 0), (de, 0)]
        pkt_stops_e = [(0, 0), (de, 14)]
        t_cur = de
        while t_cur + 56 <= 480:
            pkt_stops_s.extend([(t_cur, 0, "linear"), (t_cur + 54, 86), (t_cur + 55, 0)])
            pkt_stops_e.extend([(t_cur, 14, "linear"), (t_cur + 54, 100), (t_cur + 55, 14)])
            t_cur += 62

        pkt_grp = group(
            f"pkt_{rname}",
            [
                sh_path(pts, in_t=in_t, out_t=out_t),
                trim(start=kf_series(pkt_stops_s), end=kf_series(pkt_stops_e)),
                stroke("#ffffff", width=6.5, opacity=kf_series([(0, 0), (de - 2, 0), (de + 4, 100)])),
            ],
        )
        layers.append(shape_layer(ind, f"packet_{rname}", [pkt_grp], op=op))
        ind += 1

        # Rota base com flow-trace trim-path
        base_grp = group(
            f"line_{rname}",
            [
                sh_path(pts, in_t=in_t, out_t=out_t),
                trim(start=0, end=kf_series([(0, 0), (ds, 0, "entrance_sharp"), (de, 100)])),
                stroke(rcol, width=3.8, opacity=92),
            ],
        )
        layers.append(shape_layer(ind, f"route_{rname}", [base_grp], op=op))
        ind += 1

    # Silhueta estilizada das bacias oceânicas / grade esférica
    globe_bg = [
        group("sphere", [ellipse_shape(692, 412, p=(370, 236)), fill("#071526", opacity=85), stroke("#1e3a5f", width=2.5)]),
        group("lat1", [sh_path([(48, 165), (370, 142), (692, 165)], in_t=[(0, 0), (-110, 0), (0, 0)], out_t=[(0, 0), (110, 0), (0, 0)]), stroke("#1e3a5f", width=1.4, opacity=65)]),
        group("lat2", [sh_path([(36, 240), (370, 240), (704, 240)]), stroke("#1e3a5f", width=1.4, opacity=65)]),
        group("lat3", [sh_path([(54, 316), (370, 338), (686, 316)], in_t=[(0, 0), (-110, 0), (0, 0)], out_t=[(0, 0), (110, 0), (0, 0)]), stroke("#1e3a5f", width=1.4, opacity=65)]),
    ]
    layers.append(shape_layer(ind, "ocean_basin", globe_bg, op=op))
    save_lottie("globe_cable_network.json", 740, 460, op, layers)


# ==============================================================================
# 3. `cable_armor_cutaway.json` (980x620, 480f = 8.0s) — Ato 2 Corte Telescópico
# ==============================================================================
def build_cable_armor_cutaway():
    op = 480
    layers = []
    ind = 1

    # Feixes ópticos saindo da ponta direita (x=665 -> 935) disparando pulsos laser a 60fps
    fiber_ys = [258, 278, 298, 318, 338, 358]
    fiber_cols = ["#38bdf8", "#ffd166", "#ff7b3a", "#38bdf8", "#ffd166", "#38bdf8"]
    for idx, (fy, fcol) in enumerate(zip(fiber_ys, fiber_cols)):
        spread_y = 205 + idx * 42
        pts = [(640, 308 + (idx - 2.5) * 9), (755, (fy + spread_y) * 0.5), (924, spread_y)]
        in_t = [(0, 0), (-36, 0), (0, 0)]
        out_t = [(0, 0), (36, 0), (0, 0)]

        # Pulso laser contínuo
        phase = 48 + idx * 9
        ps = [(0, 0), (phase, 0)]
        pe = [(0, 0), (phase, 18)]
        tc = phase
        while tc + 42 <= 480:
            ps.extend([(tc, 0, "linear"), (tc + 40, 82), (tc + 41, 0)])
            pe.extend([(tc, 18, "linear"), (tc + 40, 100), (tc + 41, 18)])
            tc += 46

        layers.append(
            shape_layer(
                ind,
                f"laser_pulse_{idx}",
                [
                    group(
                        "lp",
                        [
                            sh_path(pts, in_t=in_t, out_t=out_t),
                            trim(start=kf_series(ps), end=kf_series(pe)),
                            stroke("#ffffff", width=5.5, opacity=kf_series([(0, 0), (phase - 2, 0), (phase + 4, 100)])),
                        ],
                    )
                ],
                op=op,
            )
        )
        ind += 1

        layers.append(
            shape_layer(
                ind,
                f"fiber_strand_{idx}",
                [
                    group(
                        "fs",
                        [
                            sh_path(pts, in_t=in_t, out_t=out_t),
                            trim(start=0, end=kf_series([(0, 0), (34 + idx * 4, 0, "entrance_sharp"), (68 + idx * 4, 100)])),
                            stroke(fcol, width=3.2, opacity=92),
                        ],
                    )
                ],
                op=op,
            )
        )
        ind += 1

    # Camada 4 (interna): Tubo núcleo óptico (x=535..650, h=76)
    core_ks = ks_layer(
        p=kf_series([(0, [480, 308, 0]), (24, [480, 308, 0], "entrance_sharp"), (58, [592, 308, 0])]),
        o=kf_series([(0, 0), (22, 0), (42, 100)]),
    )
    layers.append(
        shape_layer(
            ind,
            "inner_poly_tube",
            [
                group("tube", [rect_shape(124, 72, r=14, p=(0, 0)), fill("#0c4a6e"), stroke("#38bdf8", width=3.2)]),
                group("cap", [ellipse_shape(24, 72, p=(62, 0)), fill("#082f49"), stroke("#7dd3fc", width=2.5)]),
            ],
            ks=core_ks,
            op=op,
        )
    )
    ind += 1

    # Camada 3: Condutor de Cobre Energizado (x=395..545, h=118)
    copper_ks = ks_layer(
        p=kf_series([(0, [360, 308, 0]), (16, [360, 308, 0], "entrance_sharp"), (50, [468, 308, 0])]),
        o=kf_series([(0, 0), (14, 0), (34, 100)]),
    )
    layers.append(
        shape_layer(
            ind,
            "copper_sleeve",
            [
                group("cu_body", [rect_shape(156, 118, r=18, p=(0, 0)), fill("#9a3412"), stroke("#fb923c", width=3.5)]),
                group("cu_shine", [rect_shape(140, 22, r=8, p=(-4, -30)), fill("#fdba74", opacity=45)]),
                group("cu_cap", [ellipse_shape(30, 118, p=(78, 0)), fill("#7c2d12"), stroke("#fdba74", width=2.5)]),
            ],
            ks=copper_ks,
            op=op,
        )
    )
    ind += 1

    # Camada 2: Armadura de Fios de Aço Trançados (x=240..410, h=168)
    steel_items = [
        group("st_body", [rect_shape(182, 168, r=22, p=(0, 0)), fill("#334155"), stroke("#94a3b8", width=3.5)]),
    ]
    for sy in (-56, -28, 0, 28, 56):
        steel_items.append(group(f"wire_{sy}", [sh_path([(-82, sy - 10), (82, sy + 10)]), stroke("#cbd5e1", width=4.2, opacity=80)]))
    steel_items.append(group("st_cap", [ellipse_shape(34, 168, p=(91, 0)), fill("#1e293b"), stroke("#cbd5e1", width=2.8)]))

    steel_ks = ks_layer(
        p=kf_series([(0, [250, 308, 0]), (8, [250, 308, 0], "entrance_sharp"), (42, [324, 308, 0])]),
        o=kf_series([(0, 0), (6, 0), (26, 100)]),
    )
    layers.append(shape_layer(ind, "steel_armor", steel_items, ks=steel_ks, op=op))
    ind += 1

    # Camada 1 (externa): Capa Preta Abissal de Polietileno (x=66..258, h=216)
    outer_ks = ks_layer(
        p=(162, 308, 0),
        s=kf_series([(0, [88, 88, 100], "entrance_sharp"), (30, [100, 100, 100])]),
    )
    layers.append(
        shape_layer(
            ind,
            "outer_jacket",
            [
                group("jk_body", [rect_shape(192, 214, r=26, p=(0, 0)), fill("#0f172a"), stroke("#475569", width=4)]),
                group("jk_stripe", [rect_shape(172, 16, r=6, p=(-4, -72)), fill("#1e293b")]),
                group("jk_cap", [ellipse_shape(38, 214, p=(96, 0)), fill("#090f1c"), stroke("#64748b", width=3)]),
            ],
            ks=outer_ks,
            op=op,
        )
    )
    ind += 1

    # Anéis de pressão abissal pulsando sutilmente ao redor do cabo
    press_ks = ks_layer(
        p=(330, 308, 0),
        s=kf_series([(0, [96, 96, 100], "settle_soft"), (120, [104, 104, 100], "settle_soft"), (240, [96, 96, 100], "settle_soft"), (360, [104, 104, 100], "settle_soft"), (480, [96, 96, 100])]),
        o=kf_series([(0, 35), (120, 68), (240, 35), (360, 68), (480, 35)]),
    )
    layers.append(
        shape_layer(
            ind,
            "abyss_pressure_ring",
            [group("pr", [ellipse_shape(560, 360), stroke("#1e3a5f", width=2, dashes=[{"n": "d", "nm": "dash", "v": st_prop(10)}, {"n": "g", "nm": "gap", "v": st_prop(12)}])])],
            ks=press_ks,
            op=op,
        )
    )
    save_lottie("cable_armor_cutaway.json", 980, 620, op, layers)


# ==============================================================================
# 4. `deep_diver_rig.json` (660x660, 480f = 8.0s) — Ato 3 Robô Submarino Articulado
# ==============================================================================
def build_deep_diver_rig():
    op = 480
    layers = []

    # 1. Null raiz: Chassis Hovering (parent=None, ind=1)
    chassis_ks = ks_layer(
        p=kf_series([
            (0, [215, 355, 0], "entrance_sharp"),
            (55, [285, 338, 0], "settle_soft"),
            (150, [292, 326, 0], "settle_soft"),
            (260, [286, 340, 0], "settle_soft"),
            (370, [292, 328, 0], "settle_soft"),
            (480, [286, 338, 0]),
        ]),
        a=(0, 0, 0),
    )
    layers.append(null_layer(1, "rov_chassis_root", ks=chassis_ks, op=op))

    # 2. Braço Soldador Articulado: Antebraço + Tocha (ind=2, parent=3)
    forearm_ks = ks_layer(
        p=(92, 0, 0),
        a=(0, 0, 0),
        r=kf_series([
            (0, 24),
            (115, 22, "kinetic_ui"),
            (142, 38, "expressive_pop"),   # antecipação
            (160, -14, "settle_soft"),     # estica na solda em t=2.66s (f=160)!
            (230, -8, "settle_soft"),
            (330, -16, "settle_soft"),
            (480, -10),
        ]),
    )
    forearm_shapes = [
        group("arm_tube", [rect_shape(86, 22, r=10, p=(40, 0)), fill("#38bdf8"), stroke("#08111f", width=4)]),
        group("claw_top", [sh_path([(80, -8), (104, -16), (114, -6)]), stroke("#ffd166", width=5)]),
        group("claw_bot", [sh_path([(80, 8), (104, 16), (114, 6)]), stroke("#ffd166", width=5)]),
        group(
            "torch_tip",
            [
                ellipse_shape(16, 16, p=(114, 0)),
                fill("#ffffff", opacity=kf_series([(0, 40), (154, 40), (160, 100), (220, 85), (480, 95)])),
            ],
        ),
    ]
    layers.append(shape_layer(2, "rov_forearm_welder", forearm_shapes, ks=forearm_ks, op=op, parent=3))

    # 3. Braço Superior (ind=3, parent=4)
    upper_arm_ks = ks_layer(
        p=(64, 18, 0),
        a=(0, 0, 0),
        r=kf_series([
            (0, 34),
            (115, 28, "kinetic_ui"),
            (142, 42, "expressive_pop"),
            (160, -8, "settle_soft"),
            (260, -4, "settle_soft"),
            (380, -10, "settle_soft"),
            (480, -6),
        ]),
    )
    upper_arm_shapes = [
        group("shoulder_joint", [ellipse_shape(30, 30, p=(0, 0)), fill("#ff7b3a"), stroke("#08111f", width=4)]),
        group("upper_bar", [rect_shape(96, 26, r=12, p=(46, 0)), fill("#0284c7"), stroke("#08111f", width=4)]),
        group("elbow_joint", [ellipse_shape(24, 24, p=(92, 0)), fill("#ffd166"), stroke("#08111f", width=4)]),
    ]
    layers.append(shape_layer(3, "rov_upper_arm", upper_arm_shapes, ks=upper_arm_ks, op=op, parent=4))

    # 4. Corpo / Cápsula do ROV + Visor Piscando + Farol Cônico (ind=4, parent=1)
    hull_ks = ks_layer(
        p=(0, 0, 0),
        a=(0, 0, 0),
        r=kf_series([(0, -4, "settle_soft"), (160, 3, "settle_soft"), (320, -2, "settle_soft"), (480, 0)]),
        s=kf_series([(0, [96, 104, 100], "settle_soft"), (60, [100, 100, 100]), (158, [103, 97, 100], "settle_soft"), (190, [100, 100, 100])]),
    )
    hull_shapes = [
        # Feixe do farol submarino
        group(
            "headlamp_cone",
            [
                sh_path([(78, -42), (260, -95), (260, 25)], closed=True),
                fill("#38bdf8", opacity=kf_series([(0, 14), (160, 26), (320, 16), (480, 22)])),
            ],
        ),
        # Flutuador superior amarelo
        group("top_buoy", [rect_shape(164, 48, r=20, p=(-6, -78)), fill("#ffd166"), stroke("#08111f", width=5)]),
        # Casco principal branco/azul
        group("main_hull", [rect_shape(172, 128, r=32, p=(0, -6)), fill("#f8fafc"), stroke("#08111f", width=5)]),
        # Domo visor frontal escuro + olhos digitais piscando
        group("visor_glass", [ellipse_shape(88, 76, p=(36, -12)), fill("#0f172a"), stroke("#38bdf8", width=4)]),
        group(
            "eye_l",
            [
                ellipse_shape(14, 18, p=(22, -14)),
                fill("#38bdf8"),
            ],
            tr=tr_group(p=(22, -14), a=(22, -14), s=kf_series([(0, [100, 100]), (92, [100, 100]), (97, [100, 12]), (103, [100, 100]), (290, [100, 100]), (295, [100, 12]), (301, [100, 100]), (480, [100, 100])])),
        ),
        group(
            "eye_r",
            [
                ellipse_shape(14, 18, p=(52, -14)),
                fill("#38bdf8"),
            ],
            tr=tr_group(p=(52, -14), a=(52, -14), s=kf_series([(0, [100, 100]), (92, [100, 100]), (97, [100, 12]), (103, [100, 100]), (290, [100, 100]), (295, [100, 12]), (301, [100, 100]), (480, [100, 100])])),
        ),
        # Propulsor traseiro + esquis inferiores
        group("thruster", [rect_shape(34, 52, r=8, p=(-98, -6)), fill("#475569"), stroke("#08111f", width=4)]),
        group("skid", [rect_shape(156, 16, r=8, p=(0, 74)), fill("#64748b"), stroke("#08111f", width=4)]),
    ]
    layers.append(shape_layer(4, "rov_hull", hull_shapes, ks=hull_ks, op=op, parent=1))

    # 5. Cabo submarino no leito marinho sendo reparado (y=528) — acende quando soldado em f=160!
    cable_bed = [
        group("left_cable", [sh_path([(36, 540), (310, 505), (476, 336)], in_t=[(0, 0), (-55, 18), (0, 0)], out_t=[(0, 0), (55, -18), (0, 0)]), stroke("#475569", width=14)]),
        group("right_cable", [sh_path([(482, 336), (568, 496), (636, 540)], in_t=[(0, 0), (-24, -40), (0, 0)], out_t=[(0, 0), (24, 40), (0, 0)]), stroke("#475569", width=14)]),
        group(
            "healed_core_glow",
            [
                sh_path([(36, 540), (310, 505), (480, 336), (568, 496), (636, 540)]),
                trim(start=0, end=kf_series([(0, 44), (158, 44, "entrance_sharp"), (205, 100)])),
                stroke("#38bdf8", width=5, opacity=kf_series([(0, 45), (158, 50), (165, 100)])),
            ],
        ),
    ]
    layers.append(shape_layer(5, "seabed_cable", cable_bed, op=op))

    save_lottie("deep_diver_rig.json", 660, 660, op, layers)


# ==============================================================================
# 5. `weld_arc_spark.json` (260x260, 480f = 8.0s) — Explosão da Solda em f=160
# ==============================================================================
def build_weld_arc_spark():
    op = 480
    layers = []
    cx, cy = 130, 130

    # 10 raios radiais disparando em t=2.65s (frame 159)
    rays = []
    for i in range(10):
        ang = (2 * math.pi * i) / 10.0
        x1 = cx + math.cos(ang) * 24
        y1 = cy + math.sin(ang) * 24
        x2 = cx + math.cos(ang) * 108
        y2 = cy + math.sin(ang) * 108
        col = "#38bdf8" if i % 2 == 0 else "#ffd166"
        rays.append(
            group(
                f"ray_{i}",
                [
                    sh_path([(x1, y1), (x2, y2)]),
                    trim(
                        start=kf_series([(0, 0), (158, 0, "entrance_sharp"), (188, 100)]),
                        end=kf_series([(0, 0), (156, 0, "expressive_pop"), (174, 100)]),
                    ),
                    stroke(col, width=5.0),
                ],
            )
        )
    layers.append(shape_layer(1, "weld_rays", rays, op=op))

    # Estrela central de plasma que acende em f=158 e pulsa suavemente até o fim
    star_pts = []
    for i in range(8):
        ang = (math.pi * i) / 4.0
        rad = 44 if i % 2 == 0 else 16
        star_pts.append((cx + math.cos(ang) * rad, cy + math.sin(ang) * rad))

    star_ks = ks_layer(
        p=(cx, cy, 0),
        a=(cx, cy, 0),
        s=kf_series([
            (0, [0, 0, 100]),
            (156, [0, 0, 100], "expressive_pop"),
            (168, [125, 125, 100], "settle_soft"),
            (186, [78, 78, 100], "settle_soft"),
            (280, [92, 92, 100], "settle_soft"),
            (380, [76, 76, 100], "settle_soft"),
            (480, [88, 88, 100]),
        ]),
        r=kf_series([(156, 0), (480, 95)]),
    )
    layers.append(
        shape_layer(
            2,
            "plasma_core",
            [group("st", [sh_path(star_pts, closed=True), fill("#ffffff"), stroke("#38bdf8", width=4)])],
            ks=star_ks,
            op=op,
        )
    )
    save_lottie("weld_arc_spark.json", 260, 260, op, layers)


# ==============================================================================
# 6. `sonar_radar_loop.json` (240x240, 120f = 2.0s loop) — Radar Sonar Abissal
# ==============================================================================
def build_sonar_radar_loop():
    op = 120
    cx, cy = 120, 120
    layers = []

    # Ponteiro de varredura girando 360 graus exatos em 120 frames (loop sem costura!)
    sweep_ks = ks_layer(p=(cx, cy, 0), a=(0, 0, 0), r=kf_series([(0, 0, "linear"), (120, 360)]))
    sweep_shapes = [
        group("wedge", [sh_path([(0, 0), (0, -86), (58, -64)], closed=True), fill("#38bdf8", opacity=28)]),
        group("needle", [sh_path([(0, 0), (0, -88)]), stroke("#38bdf8", width=4)]),
        group("center_cap", [ellipse_shape(12, 12), fill("#ffffff")]),
    ]
    layers.append(shape_layer(1, "sonar_sweep", sweep_shapes, ks=sweep_ks, op=op))

    # Alvo detectado piscando sincronizado com a passagem do ponteiro (por volta de 45 graus -> f=15)
    blip_ks = ks_layer(
        p=(cx + 42, cy - 38, 0),
        a=(0, 0, 0),
        s=kf_series([(0, [75, 75, 100]), (14, [135, 135, 100], "settle_soft"), (65, [75, 75, 100]), (120, [75, 75, 100])]),
        o=kf_series([(0, 35), (14, 100), (85, 35), (120, 35)]),
    )
    layers.append(shape_layer(2, "cable_blip", [group("b", [ellipse_shape(16, 16), fill("#ff7b3a"), stroke("#ffd166", width=2.5)])], ks=blip_ks, op=op))

    # Moldura circular do sonar
    dial = [
        group("outer", [ellipse_shape(188, 188, p=(cx, cy)), fill("#071526"), stroke("#38bdf8", width=4.5)]),
        group("ring_mid", [ellipse_shape(124, 124, p=(cx, cy)), stroke("#1e3a5f", width=2)]),
        group("ring_in", [ellipse_shape(62, 62, p=(cx, cy)), stroke("#1e3a5f", width=2)]),
        group("cross_h", [sh_path([(cx - 88, cy), (cx + 88, cy)]), stroke("#1e3a5f", width=1.5)]),
        group("cross_v", [sh_path([(cx, cy - 88), (cx, cy + 88)]), stroke("#1e3a5f", width=1.5)]),
    ]
    layers.append(shape_layer(3, "sonar_dial", dial, op=op))
    save_lottie("sonar_radar_loop.json", 240, 240, op, layers)


# ==============================================================================
# 7. `optical_seal_complete.json` (180x180, 360f = 6.0s) — Ato 4 Selo Fotônico
# ==============================================================================
def build_optical_seal():
    op = 360
    cx, cy = 90, 90
    layers = []

    # Checkmark luminoso
    chk = group(
        "check",
        [
            sh_path([(58, 92), (80, 114), (124, 68)]),
            trim(start=0, end=kf_series([(0, 0), (20, 0, "expressive_pop"), (52, 100)])),
            stroke("#38bdf8", width=10),
        ],
    )
    layers.append(shape_layer(1, "check_mark", [chk], op=op))

    # Anel interno sólido desenhado com trim-path
    ring_in = group(
        "ring_in",
        [
            ellipse_shape(128, 128, p=(cx, cy)),
            trim(start=0, end=kf_series([(0, 0), (6, 0, "entrance_sharp"), (42, 100)])),
            stroke("#ff7b3a", width=6),
        ],
    )
    layers.append(shape_layer(2, "inner_ring", [ring_in], op=op))

    # Órbita externa tracejada com fóton girando continuamente
    orb_ks = ks_layer(p=(cx, cy, 0), a=(0, 0, 0), r=kf_series([(0, 0, "linear"), (360, 180)]))
    orb_shapes = [
        group("dash_orb", [ellipse_shape(162, 162), stroke("#475569", width=2.2, dashes=[{"n": "d", "nm": "dash", "v": st_prop(7)}, {"n": "g", "nm": "gap", "v": st_prop(9)}])]),
        group("photon_a", [ellipse_shape(11, 11, p=(0, -81)), fill("#ffd166")]),
        group("photon_b", [ellipse_shape(9, 9, p=(0, 81)), fill("#38bdf8")]),
    ]
    layers.append(shape_layer(3, "photon_orbit", orb_shapes, ks=orb_ks, op=op))

    save_lottie("optical_seal_complete.json", 180, 180, op, layers)


if __name__ == "__main__":
    build_satellite_myth()
    build_globe_cable_network()
    build_cable_armor_cutaway()
    build_deep_diver_rig()
    build_weld_arc_spark()
    build_sonar_radar_loop()
    build_optical_seal()
    print("Todos os 7 Lotties gerados do zero!")
