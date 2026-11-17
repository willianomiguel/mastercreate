"""Gera do zero a cinemática articulada completa (60 fps) do boneco andando e dando mortal:
1. `assets/lottie/boneco_mortal_rig.json` (1280x660, 492f @ 60fps = 8.20s) — Rig hierárquico `parent/ind` de 14 camadas (Pelvis -> Coxas -> Canelas -> Pés + Tronco -> Cabeça -> Braços -> Antebraços)
2. `assets/lottie/boneco_loop_transferidor.json` (560x560, 204f @ 60fps = 3.40s loop) — Boneco executando o mortal contínuo no centro do Transferidor 360° (Ato 2)
3. `assets/lottie/impacto_pouso_burst.json` (320x160, 90f @ 60fps) — Ondas de impacto no pouso cravado de 360°
4. `assets/lottie/telemetria_mortal.json` — Coordenadas exatas das articulações e ângulos (`giro_deg`, `quadril_deg`, `joelho_deg`, `decolagem_deg`) quadro a quadro para os arcos de transferidor ao vivo no Skia.
"""
import json
import math
import os
import time

BASE = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(BASE, "assets", "lottie")
os.makedirs(OUT_DIR, exist_ok=True)

FPS = 60
Y_FLOOR = 568.0

# Proporções anatômicas (em px no canvas 1280x660)
L_THIGH = 58.0
L_SHIN = 56.0
FOOT_H = 8.0
L_FOOT = 24.0
L_TORSO = 72.0
NECK_LEN = 24.0
HEAD_R = 16.5
L_UARM = 46.0
L_FARM = 44.0


def clamp(v: float, lo: float, hi: float) -> float:
    return max(lo, min(hi, v))


def smoothstep(a: float, b: float, x: float) -> float:
    if b <= a:
        return 1.0 if x >= b else 0.0
    u = clamp((x - a) / (b - a), 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


def ease_out_cubic(u: float) -> float:
    u = clamp(u, 0.0, 1.0)
    return 1.0 - (1.0 - u) ** 3


def ease_in_out_sine(u: float) -> float:
    u = clamp(u, 0.0, 1.0)
    return -(math.cos(math.pi * u) - 1.0) * 0.5


def lerp(a: float, b: float, u: float) -> float:
    return a + (b - a) * u


def hex_rgb(h: str):
    h = h.lstrip("#")
    return [round(int(h[i : i + 2], 16) / 255.0, 4) for i in (0, 2, 4)] + [1]


def st_prop(val):
    return {"a": 0, "k": val}


def kf_linear(stops):
    """Lista de (frame, val_or_list) com interpolação linear densa."""
    out = []
    for idx, (fr, val) in enumerate(stops):
        v = val if isinstance(val, list) else [round(float(val), 2)]
        node = {"t": round(float(fr), 2), "s": v}
        if idx < len(stops) - 1:
            node["o"] = {"x": [0.0], "y": [0.0]}
            node["i"] = {"x": [1.0], "y": [1.0]}
        out.append(node)
    return {"a": 1, "k": out}


def rot_vec(vx: float, vy: float, deg_cw: float):
    rad = math.radians(deg_cw)
    c, s = math.cos(rad), math.sin(rad)
    return vx * c - vy * s, vx * s + vy * c


def angle_between_deg(ax: float, ay: float, bx: float, by: float) -> float:
    na = math.hypot(ax, ay)
    nb = math.hypot(bx, by)
    if na < 1e-6 or nb < 1e-6:
        return 180.0
    dot = clamp((ax * bx + ay * by) / (na * nb), -1.0, 1.0)
    return math.degrees(math.acos(dot))


def screen_angle_deg(vx: float, vy: float) -> float:
    """Ângulo padrão atan2(vy, vx) em graus [-180, 180] para SKPath.AddArc."""
    return math.degrees(math.atan2(vy, vx))


def compute_walk_pose(phase_turns: float):
    """Retorna ângulos locais relativos à pelve vertical para um ciclo de caminhada natural.
    Convenção (olhando para +X direita):
    - Pelvis `r_pelvis = 0`:
      - Tronco vai de (0,0) para (0, -L_TORSO): `r_torso > 0` inclina p/ frente (+X).
      - Membros descem de (0,0) para (0, +L): `r < 0` avança p/ frente (+X), `r > 0` vai p/ trás (-X).
      - Joelho humano dobra para trás (`r_shin_rel >= 0`).
      - Cotovelo humano dobra para frente (`r_farm_rel <= 0`).
    """
    w = 2.0 * math.pi * phase_turns
    # Perna direita (frente em sin > 0) e esquerda (defasada 180°)
    s_r = math.sin(w)
    s_l = math.sin(w + math.pi)

    thigh_r = -27.0 * s_r - 3.0
    thigh_l = -27.0 * s_l - 3.0

    # Joelho dobra mais na passagem aérea (quando perna vem de trás p/ frente: cos > 0) + leve flexão no impacto
    swing_r = max(0.0, math.cos(w - 0.35))
    swing_l = max(0.0, math.cos(w + math.pi - 0.35))
    shin_rel_r = 8.0 + 38.0 * (swing_r ** 1.5)
    shin_rel_l = 8.0 + 38.0 * (swing_l ** 1.5)

    # Tornozelo mantém o pé próximo da horizontal no apoio e levanta levemente a ponta no balanço
    foot_rel_r = -(thigh_r + shin_rel_r) * 0.65 - 6.0 * swing_r
    foot_rel_l = -(thigh_l + shin_rel_l) * 0.65 - 6.0 * swing_l

    # Braços balançam em oposição às pernas!
    uarm_r = 24.0 * s_r + 6.0
    uarm_l = 24.0 * s_l + 6.0
    farm_rel_r = -22.0 - 16.0 * max(0.0, -s_r)
    farm_rel_l = -22.0 - 16.0 * max(0.0, -s_l)

    torso_rel = 5.5 + 1.8 * math.sin(2.0 * w)
    return {
        "torso": torso_rel,
        "thigh_r": thigh_r,
        "shin_r": shin_rel_r,
        "foot_r": foot_rel_r,
        "thigh_l": thigh_l,
        "shin_l": shin_rel_l,
        "foot_l": foot_rel_l,
        "uarm_r": uarm_r,
        "farm_r": farm_rel_r,
        "uarm_l": uarm_l,
        "farm_l": farm_rel_l,
    }


# Keyframes de postura corporal (relativos à pelve) para a sequência acrobática (3.00s -> 6.85s)
STAND_POSE = {
    "torso": 4.0,
    "thigh_r": -4.0, "shin_r": 8.0, "foot_r": -4.0,
    "thigh_l": 4.0, "shin_l": 8.0, "foot_l": -12.0,
    "uarm_r": 8.0, "farm_r": -18.0,
    "uarm_l": -4.0, "farm_l": -18.0,
}

# 3.48s: Agachamento profundo (Countermovement — Joelho ~86°, Quadril ~90°, braços armados p/ trás!)
CROUCH_POSE = {
    "torso": 38.0,
    "thigh_r": -52.0, "shin_r": 94.0, "foot_r": -42.0,
    "thigh_l": -46.0, "shin_l": 90.0, "foot_l": -44.0,
    "uarm_r": 64.0, "farm_r": -24.0,
    "uarm_l": 56.0, "farm_l": -24.0,
}

# 3.85s: Decolagem Explosiva (Impulsão 78° do solo -> tronco quase vertical -12° p/ trás, joelhos estendidos 174°, braços lançados ao alto!)
TAKEOFF_POSE = {
    "torso": -12.0,
    "thigh_r": 8.0, "shin_r": 6.0, "foot_r": 22.0,
    "thigh_l": 12.0, "shin_l": 6.0, "foot_l": 22.0,
    "uarm_r": -162.0, "farm_r": -14.0,
    "uarm_l": -154.0, "farm_l": -14.0,
}

# 4.80s..5.25s: Grupamento Máximo no Ápice (180° invertido — Quadril ~46°, Joelho ~44°, mãos puxando canelas!)
TUCK_POSE = {
    "torso": 26.0,
    "thigh_r": -110.0, "shin_r": 136.0, "foot_r": 18.0,
    "thigh_l": -104.0, "shin_l": 134.0, "foot_l": 18.0,
    "uarm_r": -54.0, "farm_r": -52.0,
    "uarm_l": -48.0, "farm_l": -52.0,
}

# 5.75s: Abertura Aérea aos 270° (Kick-out — Quadril abre p/ ~144° freando o giro, pernas buscando o chão!)
OPEN_270_POSE = {
    "torso": 16.0,
    "thigh_r": -22.0, "shin_r": 26.0, "foot_r": 6.0,
    "thigh_l": -16.0, "shin_l": 26.0, "foot_l": 6.0,
    "uarm_r": -88.0, "farm_r": -22.0,
    "uarm_l": -78.0, "farm_l": -22.0,
}

# 6.25s: Contato Inicial de Pouso (360° cravado)
TOUCHDOWN_POSE = {
    "torso": 18.0,
    "thigh_r": -20.0, "shin_r": 34.0, "foot_r": -14.0,
    "thigh_l": -14.0, "shin_l": 30.0, "foot_l": -16.0,
    "uarm_r": -52.0, "farm_r": -28.0,
    "uarm_l": -42.0, "farm_l": -28.0,
}

# 6.50s: Amortecimento Elástico no Pouso (Joelho ~104°, Quadril ~106°, braços à frente p/ equilíbrio)
LAND_SQUAT_POSE = {
    "torso": 30.0,
    "thigh_r": -44.0, "shin_r": 76.0, "foot_r": -32.0,
    "thigh_l": -38.0, "shin_l": 72.0, "foot_l": -34.0,
    "uarm_r": -74.0, "farm_r": -20.0,
    "uarm_l": -64.0, "farm_l": -20.0,
}


def blend_poses(p1: dict, p2: dict, u: float) -> dict:
    return {k: lerp(p1[k], p2[k], u) for k in p1}


def eval_fk(px: float, py: float, r_pelvis: float, pose: dict):
    """Calcula posições globais das articulações dada a posição/rotação da pelve e ângulos locais."""
    ang_torso_w = r_pelvis + pose["torso"]
    sh_dx, sh_dy = rot_vec(0.0, -L_TORSO, ang_torso_w)
    shoulder = (px + sh_dx, py + sh_dy)

    hd_dx, hd_dy = rot_vec(0.0, -(L_TORSO + NECK_LEN), ang_torso_w)
    head = (px + hd_dx, py + hd_dy)

    def leg_fk(th_rel, sh_rel, ft_rel):
        a_th = r_pelvis + th_rel
        kx, ky = rot_vec(0.0, L_THIGH, a_th)
        knee = (px + kx, py + ky)
        a_sh = a_th + sh_rel
        ax, ay = rot_vec(0.0, L_SHIN, a_sh)
        ankle = (knee[0] + ax, knee[1] + ay)
        a_ft = a_sh + ft_rel
        tx, ty = rot_vec(L_FOOT, 0.0, a_ft)
        toe = (ankle[0] + tx, ankle[1] + ty)
        return knee, ankle, toe, a_th, a_sh

    knee_r, ankle_r, toe_r, ath_r, ash_r = leg_fk(pose["thigh_r"], pose["shin_r"], pose["foot_r"])
    knee_l, ankle_l, toe_l, ath_l, ash_l = leg_fk(pose["thigh_l"], pose["shin_l"], pose["foot_l"])

    return {
        "pelvis": (px, py),
        "shoulder": shoulder,
        "head": head,
        "knee_r": knee_r,
        "ankle_r": ankle_r,
        "toe_r": toe_r,
        "knee_l": knee_l,
        "ankle_l": ankle_l,
        "toe_l": toe_l,
        "ang_torso_w": ang_torso_w,
        "ang_thigh_r_w": ath_r,
        "ang_shin_r_w": ash_r,
    }


def grounded_pelvis_y(r_pelvis: float, pose: dict) -> float:
    fk0 = eval_fk(0.0, 0.0, r_pelvis, pose)
    lowest_y = max(fk0["ankle_r"][1], fk0["ankle_l"][1], fk0["toe_r"][1] - 2.0, fk0["toe_l"][1] - 2.0)
    return (Y_FLOOR - FOOT_H) - lowest_y


def simulate_stage_act1():
    """Simula os 492 quadros (0.00s..8.20s a 60 fps) com travamento exato de solo e parábola física no voo."""
    total_f = 492
    T_WALK_END = 3.00
    T_CROUCH = 3.48
    T_TAKEOFF = 3.85
    T_LAND = 6.25
    T_SQUAT = 6.50
    T_RECOVER = 6.88

    # Calcula Y exato na decolagem (t=3.85s) e no toque de pouso (t=6.25s) para a parábola encaixar sem salto!
    y_takeoff = grounded_pelvis_y(0.0, TAKEOFF_POSE)
    y_touchdown = grounded_pelvis_y(-360.0, TOUCHDOWN_POSE)
    H_APEX = 222.0  # Elevação máxima do centro de massa no salto!

    frames_data = []
    for f in range(total_f):
        t = f / FPS

        if t < T_WALK_END:
            # 2,5 ciclos de caminhada (5 passos) de x=220 até x=620
            u_w = t / T_WALK_END
            px = lerp(220.0, 620.0, u_w)
            w_pose = compute_walk_pose(u_w * 2.25)
            # Nos últimos 0,25s da caminhada, transiciona suave p/ base junta
            blend_stand = smoothstep(T_WALK_END - 0.26, T_WALK_END, t)
            pose = blend_poses(w_pose, STAND_POSE, blend_stand)
            r_pelvis = 0.0
            py = grounded_pelvis_y(r_pelvis, pose)
            phase_id = 1
            giro_deg = 0.0

        elif t < T_TAKEOFF:
            # Pré-impulsão (agachamento) -> Extensão explosiva de decolagem
            if t < T_CROUCH:
                u = ease_in_out_sine((t - T_WALK_END) / (T_CROUCH - T_WALK_END))
                pose = blend_poses(STAND_POSE, CROUCH_POSE, u)
                px = lerp(620.0, 632.0, u)
                r_pelvis = lerp(0.0, 4.0, u)
            else:
                u = ease_out_cubic((t - T_CROUCH) / (T_TAKEOFF - T_CROUCH))
                pose = blend_poses(CROUCH_POSE, TAKEOFF_POSE, u)
                px = lerp(632.0, 650.0, u)
                r_pelvis = lerp(4.0, -8.0, u)
            py = grounded_pelvis_y(r_pelvis, pose)
            phase_id = 2
            giro_deg = max(0.0, -r_pelvis)

        elif t < T_LAND:
            # VOO DO MORTAL 360° (Câmera lenta técnica: 3.85s -> 6.25s = 2.40s no ar)
            u_air = clamp((t - T_TAKEOFF) / (T_LAND - T_TAKEOFF), 0.0, 1.0)
            px = lerp(650.0, 815.0, u_air)
            py = lerp(y_takeoff, y_touchdown, u_air) - 4.0 * H_APEX * u_air * (1.0 - u_air)

            # Curva física do giro: acelera forte quando agrupa no meio (momento de inércia menor!) e desacelera ao abrir aos 270°!
            # Usamos combinação suave de linear + S-curve p/ velocidade angular maior entre 90° e 250°
            spin_prog = 0.35 * u_air + 0.65 * ease_in_out_sine(u_air)
            r_pelvis = lerp(-8.0, -360.0, spin_prog)
            giro_deg = clamp(-r_pelvis, 0.0, 360.0)

            # Evolução da postura no ar: Decolagem -> Grupamento (Tuck) -> Abertura (270°) -> Preparação de Pouso
            if u_air < 0.32:
                pose = blend_poses(TAKEOFF_POSE, TUCK_POSE, ease_out_cubic(u_air / 0.32))
            elif u_air < 0.62:
                pose = dict(TUCK_POSE)
            elif u_air < 0.84:
                pose = blend_poses(TUCK_POSE, OPEN_270_POSE, ease_in_out_sine((u_air - 0.62) / 0.22))
            else:
                pose = blend_poses(OPEN_270_POSE, TOUCHDOWN_POSE, ease_in_out_sine((u_air - 0.84) / 0.16))
            phase_id = 3

        elif t < T_RECOVER:
            # Amortecimento elástico no solo (360° cravado!) e subida estável
            r_pelvis = -360.0
            giro_deg = 360.0
            if t < T_SQUAT:
                u = ease_out_cubic((t - T_LAND) / (T_SQUAT - T_LAND))
                pose = blend_poses(TOUCHDOWN_POSE, LAND_SQUAT_POSE, u)
                px = lerp(815.0, 824.0, u)
            else:
                u = ease_in_out_sine((t - T_SQUAT) / (T_RECOVER - T_SQUAT))
                pose = blend_poses(LAND_SQUAT_POSE, STAND_POSE, u)
                px = lerp(824.0, 834.0, u)
            py = grounded_pelvis_y(r_pelvis, pose)
            phase_id = 4

        else:
            # Segue caminhando firme após cravar o mortal (6.88s -> 8.20s)
            r_pelvis = -360.0
            giro_deg = 360.0
            u_out = (t - T_RECOVER) / (8.20 - T_RECOVER)
            px = lerp(834.0, 1055.0, u_out)
            w_pose = compute_walk_pose(u_out * 1.35)
            blend_in = smoothstep(T_RECOVER, T_RECOVER + 0.22, t)
            pose = blend_poses(STAND_POSE, w_pose, blend_in)
            py = grounded_pelvis_y(r_pelvis, pose)
            phase_id = 4

        fk = eval_fk(px, py, r_pelvis, pose)

        # Cálculo exato dos ângulos anatômicos p/ telemetria e arcos de transferidor
        p_pt = fk["pelvis"]
        sh_pt = fk["shoulder"]
        kn_pt = fk["knee_r"]
        an_pt = fk["ankle_r"]

        v_torso = (sh_pt[0] - p_pt[0], sh_pt[1] - p_pt[1])
        v_thigh = (kn_pt[0] - p_pt[0], kn_pt[1] - p_pt[1])
        v_thigh_up = (p_pt[0] - kn_pt[0], p_pt[1] - kn_pt[1])
        v_shin = (an_pt[0] - kn_pt[0], an_pt[1] - kn_pt[1])

        quadril_deg = angle_between_deg(v_torso[0], v_torso[1], v_thigh[0], v_thigh[1])
        joelho_deg = angle_between_deg(v_thigh_up[0], v_thigh_up[1], v_shin[0], v_shin[1])

        frames_data.append(
            {
                "f": f,
                "t": round(t, 4),
                "phase": phase_id,
                "px": round(px, 2),
                "py": round(py, 2),
                "r_pelvis": round(r_pelvis, 2),
                "pose": pose,
                "giro_deg": round(giro_deg, 1),
                "quadril_deg": round(quadril_deg, 1),
                "joelho_deg": round(joelho_deg, 1),
                "pelvis": [round(p_pt[0], 2), round(p_pt[1], 2)],
                "shoulder": [round(sh_pt[0], 2), round(sh_pt[1], 2)],
                "head": [round(fk["head"][0], 2), round(fk["head"][1], 2)],
                "knee": [round(kn_pt[0], 2), round(kn_pt[1], 2)],
                "ankle": [round(an_pt[0], 2), round(an_pt[1], 2)],
                "hip_a0": round(screen_angle_deg(v_torso[0], v_torso[1]), 2),
                "hip_a1": round(screen_angle_deg(v_thigh[0], v_thigh[1]), 2),
                "knee_a0": round(screen_angle_deg(v_thigh_up[0], v_thigh_up[1]), 2),
                "knee_a1": round(screen_angle_deg(v_shin[0], v_shin[1]), 2),
            }
        )

    return frames_data


def simulate_protractor_loop():
    """Simula 204 quadros (3.40s @ 60fps) do boneco girando no centro (280, 280) do Transferidor 360° no Ato 2."""
    total_f = 204
    cx, cy = 280.0, 280.0
    out = []
    for f in range(total_f):
        u = f / (total_f - 1)
        # Pausa brevemente em 0° nos primeiros/últimos quadros p/ loop limpo
        if u < 0.12:
            k = u / 0.12
            pose = blend_poses(CROUCH_POSE, TAKEOFF_POSE, ease_out_cubic(k))
            r_pelvis = lerp(0.0, -8.0, k)
            giro_deg = max(0.0, -r_pelvis)
        elif u < 0.88:
            ua = (u - 0.12) / 0.76
            spin_prog = 0.35 * ua + 0.65 * ease_in_out_sine(ua)
            r_pelvis = lerp(-8.0, -360.0, spin_prog)
            giro_deg = clamp(-r_pelvis, 0.0, 360.0)
            if ua < 0.32:
                pose = blend_poses(TAKEOFF_POSE, TUCK_POSE, ease_out_cubic(ua / 0.32))
            elif ua < 0.62:
                pose = dict(TUCK_POSE)
            elif ua < 0.85:
                pose = blend_poses(TUCK_POSE, OPEN_270_POSE, ease_in_out_sine((ua - 0.62) / 0.23))
            else:
                pose = blend_poses(OPEN_270_POSE, TOUCHDOWN_POSE, ease_in_out_sine((ua - 0.85) / 0.15))
        else:
            k = (u - 0.88) / 0.12
            pose = blend_poses(TOUCHDOWN_POSE, CROUCH_POSE, ease_in_out_sine(k))
            r_pelvis = -360.0
            giro_deg = 360.0

        # Centraliza o centro geométrico aproximado (meio do tronco) em (cx, cy)
        off_x, off_y = rot_vec(0.0, -L_TORSO * 0.42, r_pelvis + pose["torso"])
        px, py = cx - off_x, cy - off_y
        fk = eval_fk(px, py, r_pelvis, pose)

        p_pt, sh_pt, kn_pt, an_pt = fk["pelvis"], fk["shoulder"], fk["knee_r"], fk["ankle_r"]
        v_torso = (sh_pt[0] - p_pt[0], sh_pt[1] - p_pt[1])
        v_thigh = (kn_pt[0] - p_pt[0], kn_pt[1] - p_pt[1])
        v_thigh_up = (p_pt[0] - kn_pt[0], p_pt[1] - kn_pt[1])
        v_shin = (an_pt[0] - kn_pt[0], an_pt[1] - kn_pt[1])

        out.append(
            {
                "f": f,
                "px": round(px, 2),
                "py": round(py, 2),
                "r_pelvis": round(r_pelvis, 2),
                "pose": pose,
                "giro_deg": round(giro_deg, 1),
                "quadril_deg": round(angle_between_deg(v_torso[0], v_torso[1], v_thigh[0], v_thigh[1]), 1),
                "joelho_deg": round(angle_between_deg(v_thigh_up[0], v_thigh_up[1], v_shin[0], v_shin[1]), 1),
                "pelvis": [round(p_pt[0], 2), round(p_pt[1], 2)],
                "knee": [round(kn_pt[0], 2), round(kn_pt[1], 2)],
                "hip_a0": round(screen_angle_deg(v_torso[0], v_torso[1]), 2),
                "hip_a1": round(screen_angle_deg(v_thigh[0], v_thigh[1]), 2),
                "knee_a0": round(screen_angle_deg(v_thigh_up[0], v_thigh_up[1]), 2),
                "knee_a1": round(screen_angle_deg(v_shin[0], v_shin[1]), 2),
            }
        )
    return out


# Helpers Bodymovin para construir o Rig Hierárquico de 14 Camadas
def tr_default():
    return {
        "ty": "tr",
        "p": st_prop([0, 0]),
        "a": st_prop([0, 0]),
        "s": st_prop([100, 100]),
        "r": st_prop(0),
        "o": st_prop(100),
        "sk": st_prop(0),
        "sa": st_prop(0),
    }


def grp(nm, items):
    return {"ty": "gr", "nm": nm, "it": items + [tr_default()]}


def seg_line(x0, y0, x1, y1, color, width):
    return grp(
        "seg",
        [
            {
                "ty": "sh",
                "ks": st_prop({"c": False, "v": [[x0, y0], [x1, y1]], "i": [[0, 0], [0, 0]], "o": [[0, 0], [0, 0]]}),
            },
            {"ty": "st", "c": st_prop(hex_rgb(color)), "o": st_prop(100), "w": st_prop(width), "lc": 2, "lj": 2, "nm": "st"},
        ],
    )


def joint_dot(cx, cy, diam, fill_hex, stroke_hex="#ffffff", sw=2.5):
    return grp(
        "jnt",
        [
            {"ty": "el", "d": 1, "s": st_prop([diam, diam]), "p": st_prop([cx, cy]), "nm": "el"},
            {"ty": "fl", "c": st_prop(hex_rgb(fill_hex)), "o": st_prop(100), "r": 1, "nm": "fl"},
            {"ty": "st", "c": st_prop(hex_rgb(stroke_hex)), "o": st_prop(100), "w": st_prop(sw), "lc": 2, "lj": 2, "nm": "st"},
        ],
    )


def build_rig_lottie(filename: str, w: int, h: int, sim_frames: list, step: int = 1):
    total_f = len(sim_frames)
    sampled = [sim_frames[i] for i in range(0, total_f, step)]
    if sampled[-1]["f"] != total_f - 1:
        sampled.append(sim_frames[-1])

    p_pelvis = kf_linear([(d["f"], [d["px"], d["py"], 0]) for d in sampled])
    r_pelvis = kf_linear([(d["f"], d["r_pelvis"]) for d in sampled])

    def rot_kf(key):
        return kf_linear([(d["f"], d["pose"][key]) for d in sampled])

    def mk_layer(ind, nm, shapes, p_static, r_anim, parent=None):
        lyr = {
            "ddd": 0,
            "ind": ind,
            "ty": 4,
            "nm": nm,
            "sr": 1,
            "ks": {
                "o": st_prop(100),
                "r": r_anim,
                "p": p_static if isinstance(p_static, dict) else st_prop([p_static[0], p_static[1], 0]),
                "a": st_prop([0, 0, 0]),
                "s": st_prop([100, 100, 100]),
            },
            "ao": 0,
            "shapes": shapes,
            "ip": 0,
            "op": total_f,
            "st": 0,
            "bm": 0,
        }
        if parent is not None:
            lyr["parent"] = parent
        return lyr

    # Ordem das camadas em Bodymovin (índice 0 da lista = FRENTE; final da lista = FUNDO):
    # Frente: Braço Direito -> Perna Direita -> Cabeça/Tronco -> Pelve -> Perna Esquerda (escura) -> Braço Esquerdo (escuro)
    layers = [
        # --- FRENTE (Lado Direito do Boneco — Branco/Ciano/Laranja Vivo) ---
        mk_layer(14, "forearm_R", [seg_line(0, 0, 0, L_FARM, "#f8fafc", 11), joint_dot(0, L_FARM, 12, "#ffd166", "#0f172a", 2)], (0, L_UARM), rot_kf("farm_r"), parent=13),
        mk_layer(13, "upper_arm_R", [seg_line(0, 0, 0, L_UARM, "#e2e8f0", 12), joint_dot(0, 0, 13, "#38bdf8", "#0f172a", 2.5)], (0, -L_TORSO), rot_kf("uarm_r"), parent=2),
        mk_layer(12, "foot_R", [seg_line(-4, 0, L_FOOT, 0, "#ff6b2c", 11)], (0, L_SHIN), rot_kf("foot_r"), parent=11),
        mk_layer(11, "shin_R", [seg_line(0, 0, 0, L_SHIN, "#f8fafc", 13), joint_dot(0, 0, 14, "#ffd166", "#0f172a", 2.5), joint_dot(0, L_SHIN, 11, "#38bdf8", "#0f172a", 2)], (0, L_THIGH), rot_kf("shin_r"), parent=10),
        mk_layer(10, "thigh_R", [seg_line(0, 0, 0, L_THIGH, "#ffffff", 15)], (0, 0), rot_kf("thigh_r"), parent=1),

        # --- CENTRO (Cabeça com Visor Direcional + Tronco + Quadril) ---
        mk_layer(
            3,
            "head_visor",
            [
                # Visor apontando para +X (mostra instantaneamente para onde o rosto aponta durante o giro!)
                grp(
                    "visor",
                    [
                        {"ty": "rc", "d": 1, "s": st_prop([18, 9]), "p": st_prop([10, -2]), "r": st_prop(4), "nm": "rc"},
                        {"ty": "fl", "c": st_prop(hex_rgb("#38bdf8")), "o": st_prop(100), "r": 1, "nm": "fl"},
                    ],
                ),
                joint_dot(0, 0, HEAD_R * 2.0, "#f8fafc", "#38bdf8", 3.5),
                grp(
                    "visor_front",
                    [
                        {"ty": "rc", "d": 1, "s": st_prop([16, 8]), "p": st_prop([9, -2]), "r": st_prop(4), "nm": "rc"},
                        {"ty": "fl", "c": st_prop(hex_rgb("#0284c7")), "o": st_prop(100), "r": 1, "nm": "fl"},
                    ],
                ),
            ],
            (0, -L_TORSO - NECK_LEN),
            st_prop(0),
            parent=2,
        ),
        mk_layer(
            2,
            "torso_spine",
            [
                seg_line(0, -L_TORSO, 0, -L_TORSO - NECK_LEN + 8, "#cbd5e1", 9),
                seg_line(0, 0, 0, -L_TORSO, "#f8fafc", 18),
                seg_line(0, -10, 0, -L_TORSO + 10, "#38bdf8", 5),
            ],
            (0, 0),
            rot_kf("torso"),
            parent=1,
        ),
        mk_layer(1, "pelvis_root", [joint_dot(0, 0, 18, "#ff6b2c", "#ffffff", 3)], p_pelvis, r_pelvis, parent=None),

        # --- FUNDO (Lado Esquerdo do Boneco — Azul-Ardósia p/ Leitura 3D Limpa) ---
        mk_layer(7, "foot_L", [seg_line(-4, 0, L_FOOT, 0, "#c2410c", 10)], (0, L_SHIN), rot_kf("foot_l"), parent=6),
        mk_layer(6, "shin_L", [seg_line(0, 0, 0, L_SHIN, "#64748b", 12), joint_dot(0, 0, 11, "#94a3b8", "#0f172a", 2)], (0, L_THIGH), rot_kf("shin_l"), parent=5),
        mk_layer(5, "thigh_L", [seg_line(0, 0, 0, L_THIGH, "#475569", 14)], (0, 0), rot_kf("thigh_l"), parent=1),
        mk_layer(9, "forearm_L", [seg_line(0, 0, 0, L_FARM, "#64748b", 10)], (0, L_UARM), rot_kf("farm_l"), parent=8),
        mk_layer(8, "upper_arm_L", [seg_line(0, 0, 0, L_UARM, "#475569", 11)], (0, -L_TORSO), rot_kf("uarm_l"), parent=2),
    ]

    doc = {
        "v": "5.7.8",
        "fr": FPS,
        "ip": 0,
        "op": total_f,
        "w": w,
        "h": h,
        "nm": filename.replace(".json", ""),
        "ddd": 0,
        "assets": [],
        "layers": layers,
    }
    with open(os.path.join(OUT_DIR, filename), "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))


def make_landing_burst():
    """Lottie de ondas de absorção de impacto quando o boneco crava os 360° no solo."""
    layers = [
        {
            "ddd": 0,
            "ind": 1,
            "ty": 4,
            "nm": "ring_expand",
            "sr": 1,
            "ks": {
                "o": kf_linear([(0, 95), (42, 0), (90, 0)]),
                "r": st_prop(0),
                "p": st_prop([160, 110, 0]),
                "a": st_prop([0, 0, 0]),
                "s": kf_linear([(0, [25, 25, 100]), (42, [135, 110, 100]), (90, [135, 110, 100])]),
            },
            "ao": 0,
            "shapes": [
                grp(
                    "el",
                    [
                        {"ty": "el", "d": 1, "s": st_prop([210, 44]), "p": st_prop([0, 0]), "nm": "e"},
                        {"ty": "st", "c": st_prop(hex_rgb("#22c55e")), "o": st_prop(100), "w": st_prop(6), "lc": 2, "lj": 2, "nm": "s"},
                    ],
                )
            ],
            "ip": 0,
            "op": 90,
            "st": 0,
            "bm": 0,
        }
    ]
    doc = {"v": "5.7.8", "fr": 60, "ip": 0, "op": 90, "w": 320, "h": 160, "nm": "impacto_pouso_burst", "ddd": 0, "assets": [], "layers": layers}
    with open(os.path.join(OUT_DIR, "impacto_pouso_burst.json"), "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))


if __name__ == "__main__":
    t0 = time.perf_counter()
    act1_frames = simulate_stage_act1()
    act2_loop = simulate_protractor_loop()

    build_rig_lottie("boneco_mortal_rig.json", 1280, 660, act1_frames, step=1)
    build_rig_lottie("boneco_loop_transferidor.json", 560, 560, act2_loop, step=1)
    make_landing_burst()

    # Extrai snapshots fantasmas nos marcos exatos (Decolagem, 90°, 180°, 270°)
    def pick_closest_giro(target_deg):
        air = [d for d in act1_frames if d["phase"] == 3]
        return min(air, key=lambda d: abs(d["giro_deg"] - target_deg))

    milestones = [
        act1_frames[int(3.85 * FPS)],  # Decolagem 78°
        pick_closest_giro(90.0),
        pick_closest_giro(180.0),
        pick_closest_giro(270.0),
    ]

    telemetria = {
        "fps": FPS,
        "y_floor": Y_FLOOR,
        "act1_frames": [
            {
                k: d[k]
                for k in (
                    "f", "t", "phase", "giro_deg", "quadril_deg", "joelho_deg",
                    "pelvis", "shoulder", "head", "knee", "ankle",
                    "hip_a0", "hip_a1", "knee_a0", "knee_a1",
                )
            }
            for d in act1_frames
        ],
        "milestones": milestones,
        "act2_loop": [
            {
                k: d[k]
                for k in (
                    "f", "giro_deg", "quadril_deg", "joelho_deg",
                    "pelvis", "knee", "hip_a0", "hip_a1", "knee_a0", "knee_a1",
                )
            }
            for d in act2_loop
        ],
    }
    with open(os.path.join(OUT_DIR, "telemetria_mortal.json"), "w", encoding="utf-8") as f:
        json.dump(telemetria, f, separators=(",", ":"))

    print(f"  [Rigs Lottie 60fps + Telemetria Angular Gerados em {time.perf_counter() - t0:.2f}s]")
