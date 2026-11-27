"""CLI de Gerenciamento do Acervo 3D, Fontes Externas CC0 & Motor Anti-Mesmice (MASTER CREATE).

Comandos:
  python acervo_cli.py consultar <termo> [--categoria <cat>]
  python acervo_cli.py buscar-online <termo> [--fonte todas|kenney|quaternius|toxsam|nasa|polyhaven|bootstrap_svg] [--limite 20] [--atualizar]
  python acervo_cli.py baixar-modelo <fonte> <caminho_ou_id> --nome <id> --categoria <cat> [--altura 1.0] [--max-faces 750]
  python acervo_cli.py importar-glb <arquivo_ou_url.glb> --nome <id> --categoria <cat> [--altura 1.0] [--max-faces 750]
  python acervo_cli.py importar-obj <arquivo.obj> --nome <id> --categoria <cat> [--max-faces 800]
  python acervo_cli.py svg-para-3d <arquivo_ou_url.svg> --nome <id> --categoria <cat> [--profundidade 0.22]
  python acervo_cli.py sugerir-visual [--tema <forcado>] [--estilo-video <explicativo|cartoon>]
  python acervo_cli.py registrar-uso --episodio <nome> --tema <id> --modelos m1,m2
"""
from __future__ import annotations

import argparse
import datetime
import json
import math
import os
import re
import sys
import time
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from gltf_importer import USER_AGENT, convert_gltf_to_m3d

MASTER_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, ".."))
ACERVO_DIR = os.path.join(MASTER_ROOT, "acervo")
CATALOGO_PATH = os.path.join(ACERVO_DIR, "catalogo.json")
TEMAS_PATH = os.path.join(ACERVO_DIR, "temas.json")
HISTORICO_PATH = os.path.join(ACERVO_DIR, "historico_uso.json")
CACHE_INDICES_DIR = os.path.join(ACERVO_DIR, "cache_indices")
CACHE_TTL_SECONDS = 7 * 24 * 3600


def _load_json(path: str, default):
    if not os.path.exists(path):
        return default
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def _save_json(path: str, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)


def _http_get_text(url: str) -> str:
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=30) as r:
        return r.read().decode("utf-8", errors="replace")


def _encode_github_path(rel_path: str) -> str:
    return urllib.parse.quote(rel_path.lstrip("/"), safe="/:@-._~!$&'()*+,;=")


# ==================== 1. CONSULTA INSTANTÂNEA NO CATÁLOGO LOCAL ====================
def cmd_consultar(args):
    cat = _load_json(CATALOGO_PATH, {"modelos": []})
    q = (args.termo or "").strip().lower()
    cat_filter = (args.categoria or "").strip().lower()

    hits = []
    for m in cat.get("modelos", []):
        if cat_filter and m.get("categoria", "").lower() != cat_filter:
            continue
        blob = " ".join([
            m.get("id", ""),
            m.get("nome", ""),
            m.get("categoria", ""),
            m.get("descricao", ""),
            " ".join(m.get("tags", [])),
            " ".join(m.get("pivos", [])),
        ]).lower()
        if not q or all(tok in blob for tok in q.split()):
            hits.append(m)

    if not hits:
        print(json.dumps({
            "encontrados": 0,
            "sugestao": f"Não há '{args.termo}' no catálogo local. Rode: python scripts/acervo_cli.py buscar-online {args.termo or '<termo>'}",
        }, ensure_ascii=False, indent=2))
        return 0

    print(json.dumps({"encontrados": len(hits), "modelos": hits}, ensure_ascii=False, indent=2))
    return 0


# ==================== 2. BUSCA & CACHE DE FONTES EXTERNAS CC0 ====================
def _build_index_kenney() -> list[dict]:
    tree = json.loads(_http_get_text("https://api.github.com/repos/shorepine/kenney/git/trees/main?recursive=1"))
    kits_map: dict[str, str] = {}
    try:
        tsv = _http_get_text("https://raw.githubusercontent.com/shorepine/kenney/main/3d/kits.tsv")
        for line in tsv.splitlines()[1:]:
            parts = line.split("\t")
            if len(parts) >= 2:
                kits_map[parts[0].strip()] = parts[1].strip()
    except Exception as e:
        print(f"[aviso] kits.tsv do Kenney indisponível ({e!r}); modelos ficarão sem o nome do kit.", file=sys.stderr)

    items = []
    for node in tree.get("tree", []):
        p = node.get("path", "")
        if p.startswith("3d/") and p.lower().endswith(".glb"):
            parts = p.split("/")
            kit_slug = parts[1] if len(parts) >= 3 else "geral"
            fname = os.path.splitext(parts[-1])[0]
            items.append({
                "fonte": "kenney",
                "id": p,
                "nome": fname,
                "pack": kits_map.get(kit_slug, kit_slug),
                "formato": "glb",
                "licenca": "CC0-1.0",
                "url": f"https://raw.githubusercontent.com/shorepine/kenney/main/{_encode_github_path(p)}",
                "tags": f"kenney {kit_slug} {kits_map.get(kit_slug, '')} {fname}".replace("-", " ").replace("_", " "),
            })
    return items


def _build_index_quaternius() -> list[dict]:
    tree = json.loads(_http_get_text("https://api.github.com/repos/trebeljahr/quaternius-showcase/git/trees/main?recursive=1"))
    items = []
    for node in tree.get("tree", []):
        p = node.get("path", "")
        if p.startswith("public/glb/") and p.lower().endswith(".glb"):
            parts = p.split("/")
            pack = parts[2] if len(parts) >= 4 else "geral"
            fname = os.path.splitext(parts[-1])[0]
            items.append({
                "fonte": "quaternius",
                "id": p,
                "nome": fname,
                "pack": pack,
                "formato": "glb",
                "licenca": "CC0-1.0",
                "url": f"https://raw.githubusercontent.com/trebeljahr/quaternius-showcase/main/{_encode_github_path(p)}",
                "tags": f"quaternius {pack} {fname}".replace("-", " ").replace("_", " "),
            })
    return items


def _build_index_toxsam() -> list[dict]:
    projects = json.loads(_http_get_text("https://raw.githubusercontent.com/ToxSam/open-source-3D-assets/main/data/projects.json"))
    items = []
    for proj in projects:
        adf = proj.get("asset_data_file")
        if not adf:
            continue
        try:
            assets = json.loads(_http_get_text(f"https://raw.githubusercontent.com/ToxSam/open-source-3D-assets/main/data/{adf}"))
        except Exception as e:
            print(f"[aviso] projeto ToxSam {adf!r} ignorado ({e!r}).", file=sys.stderr)
            continue
        for a in assets:
            murl = a.get("model_file_url", "")
            if not murl:
                continue
            attrs = " ".join(str(at.get("value", "")) for at in a.get("metadata", {}).get("attributes", []))
            items.append({
                "fonte": "toxsam",
                "id": a.get("id") or a.get("name"),
                "nome": a.get("name", ""),
                "pack": proj.get("name", proj.get("id", "")),
                "formato": (a.get("format") or "GLB").lower(),
                "licenca": proj.get("license", "CC0"),
                "url": murl,
                "tags": f"toxsam {proj.get('name', '')} {a.get('name', '')} {attrs}".replace("-", " ").replace("_", " "),
            })
    return items


def _build_index_nasa() -> list[dict]:
    tree = json.loads(_http_get_text("https://api.github.com/repos/nasa/NASA-3D-Resources/git/trees/master?recursive=1"))
    items = []
    for node in tree.get("tree", []):
        p = node.get("path", "")
        if p.lower().endswith((".glb", ".gltf")):
            parts = p.split("/")
            folder = parts[1] if len(parts) >= 3 else "nasa"
            fname = os.path.splitext(parts[-1])[0]
            items.append({
                "fonte": "nasa",
                "id": p,
                "nome": fname,
                "pack": folder,
                "formato": os.path.splitext(p)[1].lstrip(".").lower(),
                "licenca": "NASA-Public-Domain",
                "url": f"https://raw.githubusercontent.com/nasa/NASA-3D-Resources/master/{_encode_github_path(p)}",
                "tags": f"nasa space ciencia {folder} {fname}".replace("-", " ").replace("_", " "),
            })
    return items


def _build_index_polyhaven() -> list[dict]:
    data = json.loads(_http_get_text("https://api.polyhaven.com/assets?t=models"))
    items = []
    for asset_id, meta in data.items():
        cats = " ".join(meta.get("categories", []))
        tags = " ".join(meta.get("tags", []))
        items.append({
            "fonte": "polyhaven",
            "id": asset_id,
            "nome": meta.get("name", asset_id),
            "pack": meta.get("category", cats),
            "formato": "gltf",
            "licenca": "CC0-1.0",
            "url": f"https://api.polyhaven.com/files/{asset_id}",
            "polycount": meta.get("polycount", 0),
            "tags": f"polyhaven {asset_id} {meta.get('name', '')} {cats} {tags}".replace("-", " ").replace("_", " "),
        })
    return items


def _build_index_bootstrap_svg() -> list[dict]:
    tree = json.loads(_http_get_text("https://api.github.com/repos/twbs/icons/git/trees/main?recursive=1"))
    items = []
    for node in tree.get("tree", []):
        p = node.get("path", "")
        if p.startswith("icons/") and p.lower().endswith(".svg"):
            fname = os.path.splitext(os.path.basename(p))[0]
            items.append({
                "fonte": "bootstrap_svg",
                "id": fname,
                "nome": fname,
                "pack": "bootstrap-icons-filled" if fname.endswith("-fill") else "bootstrap-icons",
                "formato": "svg",
                "licenca": "MIT",
                "url": f"https://raw.githubusercontent.com/twbs/icons/main/{_encode_github_path(p)}",
                "tags": f"svg icon bootstrap {fname}".replace("-", " "),
            })
    return items


_INDEX_BUILDERS = {
    "kenney": _build_index_kenney,
    "quaternius": _build_index_quaternius,
    "toxsam": _build_index_toxsam,
    "nasa": _build_index_nasa,
    "polyhaven": _build_index_polyhaven,
    "bootstrap_svg": _build_index_bootstrap_svg,
}


def _get_source_index(source_id: str, force_refresh: bool = False) -> list[dict]:
    os.makedirs(CACHE_INDICES_DIR, exist_ok=True)
    cache_file = os.path.join(CACHE_INDICES_DIR, f"{source_id}.json")
    if not force_refresh and os.path.exists(cache_file):
        age = time.time() - os.path.getmtime(cache_file)
        if age < CACHE_TTL_SECONDS:
            return _load_json(cache_file, [])
    builder = _INDEX_BUILDERS[source_id]
    print(f"[indice] Baixando índice de '{source_id}' (cache local em acervo/cache_indices/)...", file=sys.stderr)
    items = builder()
    _save_json(cache_file, items)
    return items


def cmd_buscar_online(args):
    sources = list(_INDEX_BUILDERS.keys()) if args.fonte == "todas" else [args.fonte]
    tokens = [t.lower() for t in re.split(r"\s+", (args.termo or "").strip()) if t]

    hits = []
    counts_by_source: dict[str, int] = {}
    for src in sources:
        if src not in _INDEX_BUILDERS:
            print(f"Fonte desconhecida: {src}. Use: {', '.join(_INDEX_BUILDERS.keys())}", file=sys.stderr)
            return 1
        try:
            items = _get_source_index(src, force_refresh=args.atualizar)
            counts_by_source[src] = len(items)
        except Exception as e:
            print(f"[aviso] Falha ao indexar '{src}': {e}", file=sys.stderr)
            continue

        for it in items:
            blob = f"{it.get('id', '')} {it.get('nome', '')} {it.get('pack', '')} {it.get('tags', '')}".lower()
            if not tokens or all(tok in blob for tok in tokens):
                score = 0
                name_low = it.get("nome", "").lower()
                if tokens and all(tok in name_low for tok in tokens):
                    score += 10
                if it.get("fonte") == "bootstrap_svg" and name_low.endswith("-fill"):
                    score += 5
                hits.append((score, it))

    hits.sort(key=lambda x: (-x[0], x[1].get("fonte", ""), x[1].get("nome", "")))
    limited = []
    for _, it in hits[:args.limite]:
        slug = re.sub(r"[^a-zA-Z0-9_]+", "_", it["nome"].lower()).strip("_") or "modelo"
        limited.append({
            "fonte": it["fonte"],
            "id": it["id"],
            "nome": it["nome"],
            "pack": it["pack"],
            "formato": it["formato"],
            "licenca": it["licenca"],
            "url": it["url"],
            "comando_baixar": f'python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo {it["fonte"]} "{it["id"]}" --nome {slug} --categoria geral',
        })

    print(json.dumps({
        "termo": args.termo,
        "fontes_consultadas": counts_by_source,
        "total_encontrados": len(hits),
        "exibindo": len(limited),
        "resultados": limited,
    }, ensure_ascii=False, indent=2))
    return 0


def _resolve_polyhaven_gltf_pkg(asset_id: str) -> tuple[str, dict[str, str]]:
    files = json.loads(_http_get_text(f"https://api.polyhaven.com/files/{asset_id}"))
    gltf_map = files.get("gltf", {})
    for res in ("1k", "2k", "4k"):
        if res in gltf_map and "gltf" in gltf_map[res]:
            pkg = gltf_map[res]["gltf"]
            uri_map = {k: v["url"] for k, v in pkg.get("include", {}).items() if isinstance(v, dict) and "url" in v}
            return pkg["url"], uri_map
    raise ValueError(f"Poly Haven asset '{asset_id}' não possui pacote glTF.")


def cmd_baixar_modelo(args):
    src = args.fonte.lower()
    if src not in _INDEX_BUILDERS:
        print(f"Fonte inválida: {src}. Use: {', '.join(_INDEX_BUILDERS.keys())}", file=sys.stderr)
        return 1

    items = _get_source_index(src, force_refresh=False)
    target = args.caminho_ou_id
    match = next((it for it in items if it["id"] == target or it["nome"].lower() == target.lower()), None)
    if match is None:
        # Busca parcial caso o usuário passe substring exata única
        cands = [it for it in items if target.lower() in it["id"].lower() or target.lower() in it["nome"].lower()]
        if not cands:
            print(f"Erro: item '{target}' não encontrado na fonte '{src}'. Rode buscar-online primeiro.", file=sys.stderr)
            return 1
        match = cands[0]

    url = match["url"]
    if src == "bootstrap_svg":
        args.arquivo = url
        args.profundidade = getattr(args, "profundidade", 0.22)
        args.origem_override = f"bootstrap_svg:{match['id']} ({match['licenca']}) | {url}"
        return cmd_svg_para_3d(args)

    uri_map = None
    if src == "polyhaven":
        url, uri_map = _resolve_polyhaven_gltf_pkg(match["id"])

    args.arquivo = url
    args.uri_map_override = uri_map
    args.origem_override = f"{src}:{match['id']} ({match['licenca']}) | {url}"
    return cmd_importar_glb(args)


def cmd_importar_glb(args):
    src = args.arquivo
    is_url = urllib.parse.urlparse(src).scheme in ("http", "https")
    if not is_url:
        src = os.path.abspath(src)
        if not os.path.exists(src):
            print(f"Erro: arquivo não encontrado: {src}", file=sys.stderr)
            return 1

    doc = convert_gltf_to_m3d(
        source_uri=src,
        nome=args.nome,
        categoria=args.categoria,
        altura=float(args.altura),
        max_faces=int(args.max_faces),
        tematico=bool(getattr(args, "tematico", False)),
        uri_map=getattr(args, "uri_map_override", None),
    )

    rel_dir = os.path.join("modelos", args.categoria)
    out_dir = os.path.join(ACERVO_DIR, rel_dir)
    os.makedirs(out_dir, exist_ok=True)
    out_file = os.path.join(out_dir, f"{args.nome}.m3d.json")
    _save_json(out_file, doc)

    total_faces = sum(len(p["faces"]) for p in doc["partes"])
    pivos = [p["nome"] for p in doc["partes"]]
    extra_tags = [t.strip() for t in (args.tags or "").split(",") if t.strip()]
    origem = getattr(args, "origem_override", None) or (src if is_url else f"glb:{os.path.basename(src)}")

    _upsert_catalogo({
        "id": args.nome,
        "nome": args.nome.replace("_", " ").title(),
        "categoria": args.categoria,
        "formato": "m3d.json",
        "arquivo": os.path.join(rel_dir, f"{args.nome}.m3d.json").replace("\\", "/"),
        "origem": origem,
        "faces": total_faces,
        "pivos": pivos[:16],
        "tags": sorted(set([args.categoria, "glb", "importado"] + extra_tags)),
        "descricao": args.descricao or f"Modelo 3D normalizado ({total_faces} faces, {len(doc['partes'])} partes) de {origem}.",
    })
    print(f"[OK] GLB/glTF -> {out_file} ({total_faces} faces, {len(doc['partes'])} partes)")
    return 0


# ==================== 3. IMPORTADOR & NORMALIZADOR .OBJ -> .M3D.JSON ====================
MTL_COLOR_MAP = {
    "metal": ("metal", "#94a3b8"),
    "dark": ("dark", "#1e293b"),
    "solar": ("secondary", "#2563eb"),
    "gold": ("accent", "#f59e0b"),
    "accent": ("accent", "#38bdf8"),
    "glass": ("glass", "#7dd3fc"),
    "red": ("accent", "#ef4444"),
    "orange": ("accent", "#f97316"),
    "green": ("secondary", "#22c55e"),
}


def _map_mtl(mtl_name: str) -> tuple[str, str]:
    low = mtl_name.lower()
    if low.startswith("#") and len(low) in (7, 9):
        return ("raw", mtl_name)
    for k, v in MTL_COLOR_MAP.items():
        if k in low:
            return v
    return ("primary", "#cbd5e1")


def cmd_importar_obj(args):
    obj_path = os.path.abspath(args.arquivo)
    if not os.path.exists(obj_path):
        print(f"Erro: arquivo não encontrado: {obj_path}", file=sys.stderr)
        return 1

    verts: list[list[float]] = []
    groups: dict[str, list[list[int]]] = {}
    cur_mtl = "default"

    with open(obj_path, "r", encoding="utf-8", errors="ignore") as f:
        for raw in f:
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split()
            if parts[0] == "v" and len(parts) >= 4:
                verts.append([float(parts[1]), float(parts[2]), float(parts[3])])
            elif parts[0] == "usemtl" and len(parts) >= 2:
                cur_mtl = parts[1]
            elif parts[0] == "f" and len(parts) >= 4:
                idx = []
                for tok in parts[1:]:
                    vi = int(tok.split("/")[0])
                    idx.append(vi - 1 if vi > 0 else len(verts) + vi)
                groups.setdefault(cur_mtl, []).append(idx)

    if not verts or not groups:
        print("Erro: .obj sem vértices ou faces válidas.", file=sys.stderr)
        return 1

    xs = [v[0] for v in verts]
    ys = [v[1] for v in verts]
    zs = [v[2] for v in verts]
    cx = 0.5 * (min(xs) + max(xs))
    cz = 0.5 * (min(zs) + max(zs))
    min_y = min(ys)
    h = max(1e-5, max(ys) - min_y)
    scale = float(args.altura) / h
    norm_verts = [[round((v[0] - cx) * scale, 5), round((v[1] - min_y) * scale, 5), round((v[2] - cz) * scale, 5)] for v in verts]

    partes = []
    total_faces = 0
    for mtl, faces in groups.items():
        if args.max_faces and len(faces) > args.max_faces:
            step = max(1, len(faces) // args.max_faces)
            faces = faces[::step]
        used = sorted({i for fc in faces for i in fc})
        remap = {old: new for new, old in enumerate(used)}
        p_verts = [norm_verts[old] for old in used]
        p_faces = [[remap[i] for i in fc] for fc in faces]
        role, cor = _map_mtl(mtl)
        partes.append({
            "nome": re.sub(r"[^a-zA-Z0-9_]", "_", mtl) or "corpo",
            "pai": "",
            "role": role,
            "cor": cor,
            "pivot": [0, 0, 0],
            "pos": [0, 0, 0],
            "double_sided": False,
            "verts": p_verts,
            "faces": p_faces,
        })
        total_faces += len(p_faces)

    rel_dir = os.path.join("modelos", args.categoria)
    out_dir = os.path.join(ACERVO_DIR, rel_dir)
    os.makedirs(out_dir, exist_ok=True)
    out_file = os.path.join(out_dir, f"{args.nome}.m3d.json")
    doc = {
        "nome": args.nome,
        "categoria": args.categoria,
        "altura_m": float(args.altura),
        "partes": partes,
    }
    _save_json(out_file, doc)

    _upsert_catalogo({
        "id": args.nome,
        "nome": args.nome.replace("_", " ").title(),
        "categoria": args.categoria,
        "formato": "m3d.json",
        "arquivo": os.path.join(rel_dir, f"{args.nome}.m3d.json").replace("\\", "/"),
        "origem": f"obj:{os.path.basename(obj_path)}",
        "faces": total_faces,
        "pivos": [p["nome"] for p in partes],
        "tags": [args.categoria, "obj", "importado"] + [t for t in (args.tags or "").split(",") if t],
        "descricao": args.descricao or f"Modelo 3D normalizado ({total_faces} faces) importado de {os.path.basename(obj_path)}.",
    })
    print(f"[OK] Importado {args.nome} -> {out_file} ({total_faces} faces, {len(partes)} partes)")
    return 0


# ==================== 4. CONVERSOR SVG 2D -> SÓLIDO 3D EXTRUDADO ====================
def _parse_svg_subpaths(d: str) -> list[list[tuple[float, float]]]:
    tokens = re.findall(r"[A-Za-z]|[-+]?\d*\.?\d+(?:[eE][-+]?\d+)?", d)
    subpaths: list[list[tuple[float, float]]] = []
    pts: list[tuple[float, float]] = []
    cx, cy = 0.0, 0.0
    sx, sy = 0.0, 0.0
    last_c2x, last_c2y = 0.0, 0.0
    last_cmd = ""
    cmd = "M"
    i = 0

    def num() -> float:
        nonlocal i
        v = float(tokens[i])
        i += 1
        return v

    def finish_subpath():
        nonlocal pts
        if len(pts) > 2 and math.hypot(pts[0][0] - pts[-1][0], pts[0][1] - pts[-1][1]) < 1e-4:
            pts.pop()
        if len(pts) >= 3:
            subpaths.append(pts)
        pts = []

    while i < len(tokens):
        t = tokens[i]
        if t.isalpha():
            cmd = t
            i += 1
            if cmd in ("Z", "z"):
                cx, cy = sx, sy
                finish_subpath()
                last_cmd = cmd
            continue

        if cmd == "M":
            if pts:
                finish_subpath()
            cx, cy = num(), num()
            sx, sy = cx, cy
            pts.append((cx, cy))
            cmd = "L"
        elif cmd == "m":
            if pts:
                finish_subpath()
            cx += num()
            cy += num()
            sx, sy = cx, cy
            pts.append((cx, cy))
            cmd = "l"
        elif cmd == "L":
            cx, cy = num(), num()
            pts.append((cx, cy))
        elif cmd == "l":
            cx += num()
            cy += num()
            pts.append((cx, cy))
        elif cmd == "H":
            cx = num()
            pts.append((cx, cy))
        elif cmd == "h":
            cx += num()
            pts.append((cx, cy))
        elif cmd == "V":
            cy = num()
            pts.append((cx, cy))
        elif cmd == "v":
            cy += num()
            pts.append((cx, cy))
        elif cmd in ("C", "c"):
            rel = cmd == "c"
            ox, oy = (cx, cy) if rel else (0.0, 0.0)
            c1x, c1y = ox + num(), oy + num()
            c2x, c2y = ox + num(), oy + num()
            ex, ey = ox + num(), oy + num()
            x0, y0 = cx, cy
            for s in range(1, 5):
                u = s / 4.0
                iu = 1.0 - u
                bx = iu**3 * x0 + 3 * iu**2 * u * c1x + 3 * iu * u**2 * c2x + u**3 * ex
                by = iu**3 * y0 + 3 * iu**2 * u * c1y + 3 * iu * u**2 * c2y + u**3 * ey
                pts.append((bx, by))
            last_c2x, last_c2y = c2x, c2y
            cx, cy = ex, ey
        elif cmd in ("S", "s"):
            rel = cmd == "s"
            ox, oy = (cx, cy) if rel else (0.0, 0.0)
            c1x = 2 * cx - last_c2x if last_cmd in ("C", "c", "S", "s") else cx
            c1y = 2 * cy - last_c2y if last_cmd in ("C", "c", "S", "s") else cy
            c2x, c2y = ox + num(), oy + num()
            ex, ey = ox + num(), oy + num()
            x0, y0 = cx, cy
            for s in range(1, 5):
                u = s / 4.0
                iu = 1.0 - u
                bx = iu**3 * x0 + 3 * iu**2 * u * c1x + 3 * iu * u**2 * c2x + u**3 * ex
                by = iu**3 * y0 + 3 * iu**2 * u * c1y + 3 * iu * u**2 * c2y + u**3 * ey
                pts.append((bx, by))
            last_c2x, last_c2y = c2x, c2y
            cx, cy = ex, ey
        elif cmd in ("Q", "q"):
            rel = cmd == "q"
            ox, oy = (cx, cy) if rel else (0.0, 0.0)
            qx, qy = ox + num(), oy + num()
            ex, ey = ox + num(), oy + num()
            x0, y0 = cx, cy
            for s in range(1, 5):
                u = s / 4.0
                iu = 1.0 - u
                bx = iu**2 * x0 + 2 * iu * u * qx + u**2 * ex
                by = iu**2 * y0 + 2 * iu * u * qy + u**2 * ey
                pts.append((bx, by))
            cx, cy = ex, ey
        elif cmd in ("A", "a"):
            # Consome parâmetros de arco elíptico e aproxima por reta ao destino (ou segmentos simples)
            rel = cmd == "a"
            _rx, _ry, _rot, _laf, _sf = num(), num(), num(), num(), num()
            ex = (cx if rel else 0.0) + num()
            ey = (cy if rel else 0.0) + num()
            pts.append((ex, ey))
            cx, cy = ex, ey
        else:
            i += 1
        last_cmd = cmd

    if pts:
        finish_subpath()
    return subpaths


def _signed_area(pts: list[tuple[float, float]]) -> float:
    return 0.5 * sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))


def _point_in_tri(p, a, b, c) -> bool:
    d1 = (p[0] - b[0]) * (a[1] - b[1]) - (a[0] - b[0]) * (p[1] - b[1])
    d2 = (p[0] - c[0]) * (b[1] - c[1]) - (b[0] - c[0]) * (p[1] - c[1])
    d3 = (p[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (p[1] - a[1])
    return not ((d1 < 0 or d2 < 0 or d3 < 0) and (d1 > 0 or d2 > 0 or d3 > 0))


def _ear_clip(pts: list[tuple[float, float]]) -> list[list[int]]:
    idx = list(range(len(pts)))
    tris = []
    guard = 0
    while len(idx) > 3 and guard < len(pts) ** 2 + 10:
        guard += 1
        clipped = False
        for k in range(len(idx)):
            ip, ic, ix = idx[(k - 1) % len(idx)], idx[k], idx[(k + 1) % len(idx)]
            a, b, c = pts[ip], pts[ic], pts[ix]
            if (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]) <= 1e-9:
                continue
            if any(_point_in_tri(pts[m], a, b, c) for m in idx if m not in (ip, ic, ix)):
                continue
            tris.append([ip, ic, ix])
            idx.pop(k)
            clipped = True
            break
        if not clipped:
            break
    if len(idx) == 3:
        tris.append(idx)
    return tris


def cmd_svg_para_3d(args):
    src = args.arquivo
    is_url = urllib.parse.urlparse(src).scheme in ("http", "https")
    svg_text = _http_get_text(src) if is_url else open(os.path.abspath(src), "r", encoding="utf-8").read()
    root = ET.fromstring(svg_text)
    paths = [el.attrib["d"] for el in root.iter() if el.tag.endswith("path") and "d" in el.attrib]
    if not paths:
        print("Erro: nenhum <path d='...'> encontrado no SVG.", file=sys.stderr)
        return 1

    # Para cada <path>, extrai o contorno principal (maior área absoluta) evitando buracos internos invertidos no Ear Clipping
    raw_polys: list[list[tuple[float, float]]] = []
    for d in paths:
        subs = _parse_svg_subpaths(d)
        if not subs:
            continue
        subs.sort(key=lambda p: abs(_signed_area(p)), reverse=True)
        raw_polys.append(subs[0])

    if not raw_polys:
        print("Erro: nenhum polígono fechável extraído do SVG.", file=sys.stderr)
        return 1

    all_pts = [pt for poly in raw_polys for pt in poly]
    min_x = min(p[0] for p in all_pts)
    max_x = max(p[0] for p in all_pts)
    min_y = min(p[1] for p in all_pts)
    max_y = max(p[1] for p in all_pts)
    span = max(1e-5, max(max_x - min_x, max_y - min_y))
    cx = 0.5 * (min_x + max_x)
    base_y = max_y

    depth = float(args.profundidade)
    z0, z1 = -depth * 0.5, depth * 0.5

    partes = []
    total_faces = 0
    for idx_p, poly in enumerate(raw_polys):
        norm = [((p[0] - cx) / span * float(args.altura), (base_y - p[1]) / span * float(args.altura)) for p in poly]
        # Remove vértices colineares/duplicados muito próximos
        clean: list[tuple[float, float]] = []
        for pt in norm:
            if not clean or math.hypot(pt[0] - clean[-1][0], pt[1] - clean[-1][1]) > 1e-4:
                clean.append(pt)
        if len(clean) < 3:
            continue
        if _signed_area(clean) < 0:
            clean.reverse()
        n = len(clean)
        verts = [[round(x, 5), round(y, 5), round(z1, 5)] for x, y in clean] + [[round(x, 5), round(y, 5), round(z0, 5)] for x, y in clean]
        tris = _ear_clip(clean)
        if not tris:
            continue
        faces = []
        for a, b, c in tris:
            faces.append([a, b, c])
            faces.append([n + a, n + c, n + b])
        for i in range(n):
            j = (i + 1) % n
            faces.append([i, n + i, n + j, j])
        partes.append({
            "nome": f"svg_parte_{idx_p}",
            "pai": "",
            "role": "accent" if idx_p > 0 else "primary",
            "cor": "",
            "pivot": [0, float(args.altura) * 0.5, 0],
            "pos": [0, 0, 0],
            "double_sided": False,
            "verts": verts,
            "faces": faces,
        })
        total_faces += len(faces)

    rel_dir = os.path.join("modelos", args.categoria)
    out_dir = os.path.join(ACERVO_DIR, rel_dir)
    os.makedirs(out_dir, exist_ok=True)
    out_file = os.path.join(out_dir, f"{args.nome}.m3d.json")
    _save_json(out_file, {"nome": args.nome, "categoria": args.categoria, "altura_m": float(args.altura), "partes": partes})

    origem = getattr(args, "origem_override", None) or (src if is_url else f"svg:{os.path.basename(src)}")
    _upsert_catalogo({
        "id": args.nome,
        "nome": args.nome.replace("_", " ").title(),
        "categoria": args.categoria,
        "formato": "m3d.json",
        "arquivo": os.path.join(rel_dir, f"{args.nome}.m3d.json").replace("\\", "/"),
        "origem": origem,
        "faces": total_faces,
        "pivos": [p["nome"] for p in partes],
        "tags": [args.categoria, "svg", "extrudado"] + [t for t in (args.tags or "").split(",") if t],
        "descricao": args.descricao or f"Sólido 3D extrudado de SVG ({total_faces} faces) de {origem}.",
    })
    print(f"[OK] SVG->3D {args.nome} -> {out_file} ({total_faces} faces)")
    return 0


def _upsert_catalogo(entry: dict):
    cat = _load_json(CATALOGO_PATH, {"versao": 1, "modelos": []})
    modelos = [m for m in cat.get("modelos", []) if m.get("id") != entry["id"]]
    modelos.append(entry)
    cat["modelos"] = sorted(modelos, key=lambda x: (x.get("categoria", ""), x.get("id", "")))
    _save_json(CATALOGO_PATH, cat)


# ==================== 5. SELETOR ANTI-MESMICE (HISTÓRICO DE USO + VARIETY AUDIT) ====================
CICLO_TIPOS_EXPLICATIVO = [
    ("comparacao_3d", "Colunas/prismas 3D Pinhole subindo nos Cues da fala com órbita Catmull-Rom"),
    ("queda_impacto_3d", "Queda gravitacional 9.81 m/s² cravada na palavra-âncora + onda de choque"),
    ("curva_fisica", "Trajetória/curva X-Y desenhada ao vivo com pinos de telemetria"),
    ("medidor_duplo", "Medidor dinâmico + cartões com stagger de 45ms por linha"),
    ("triade_impacto", "Três provas numéricas escalonadas sem bounce em dados"),
]


def _gerar_sequencia_variada(n_cenas: int, cams: list[dict], cam_inicial_id: str) -> list[dict]:
    if n_cenas <= 0:
        return []
    cam_ids = [c["id"] for c in cams] if cams else ["orbita_heroica", "contra_plongee", "maquete_isometrica", "flyby_dinamico"]
    start_cam = cam_ids.index(cam_inicial_id) if cam_inicial_id in cam_ids else 0
    acentos = ["#38bdf8", "#f97316", "#22c55e", "#eab308", "#a855f7"]
    seq = []
    for i in range(n_cenas):
        tipo_id, desc_tipo = CICLO_TIPOS_EXPLICATIVO[i % len(CICLO_TIPOS_EXPLICATIVO)]
        cam_id = cam_ids[(start_cam + i) % len(cam_ids)]
        seq.append({
            "ordem": i + 1,
            "id_sugerido": f"ato{i + 1:02d}",
            "tipo": tipo_id,
            "camera": cam_id,
            "cor_acento": acentos[i % len(acentos)],
            "direcao_movimento": desc_tipo,
        })
    return seq


def cmd_sugerir_visual(args):
    temas_doc = _load_json(TEMAS_PATH, {"temas": []})
    temas = temas_doc.get("temas", [])
    hist = _load_json(HISTORICO_PATH, {"ultimos_videos": []}).get("ultimos_videos", [])

    if args.tema:
        chosen = next((t for t in temas if t["id"] == args.tema), temas[0])
    else:
        recent_ids = [h.get("tema") for h in hist[-4:]]
        recent_floors = [h.get("piso") for h in hist[-3:]]
        recent_styles = [h.get("estilo_malha") for h in hist[-2:]]

        def score(t):
            s = 100.0
            if t["id"] in recent_ids:
                idx_rec = len(recent_ids) - 1 - recent_ids[::-1].index(t["id"])
                s -= (40 + idx_rec * 12)
            if t.get("piso") in recent_floors:
                s -= 20
            if t.get("estilo_malha") in recent_styles:
                s -= 15
            return s

        chosen = max(temas, key=score)

    cams = temas_doc.get("presets_camera", [])
    recent_cams = [h.get("camera") for h in hist[-2:]]
    cam_choice = next((c for c in cams if c["id"] not in recent_cams), cams[0] if cams else {"id": "orbita_heroica"})

    n_cenas = int(getattr(args, "n_cenas", 0) or 0)
    saida = {
        "tema_sugerido": chosen,
        "camera_sugerida": cam_choice,
        "regras_variedade": {
            "proibido_adjacentes_iguais": True,
            "min_tipos_a_cada_5_cenas": 3,
            "stagger_linhas_ms": 50,
            "entrada_frames_30fps": "12-18f ease-out cubic (dados sem bounce)",
            "deriva_hold_pct": "3-5% contínua (nunca congelar > 1s)",
        },
        "historico_recente": [h.get("tema") for h in hist[-4:]],
    }
    if n_cenas > 0:
        saida["sequencia_cenas_sugerida"] = _gerar_sequencia_variada(n_cenas, cams, cam_choice["id"])

    print(json.dumps(saida, ensure_ascii=False, indent=2))
    return 0


def cmd_registrar_uso(args):
    temas_doc = _load_json(TEMAS_PATH, {"temas": []})
    tema_obj = next((t for t in temas_doc.get("temas", []) if t["id"] == args.tema), {})
    hist_doc = _load_json(HISTORICO_PATH, {"ultimos_videos": []})
    hist_doc["ultimos_videos"].append({
        "data": datetime.datetime.now().isoformat(timespec="seconds"),
        "episodio": args.episodio,
        "tema": args.tema,
        "piso": tema_obj.get("piso", ""),
        "estilo_malha": tema_obj.get("estilo_malha", ""),
        "camera": args.camera or "orbita_heroica",
        "modelos": [m.strip() for m in (args.modelos or "").split(",") if m.strip()],
    })
    hist_doc["ultimos_videos"] = hist_doc["ultimos_videos"][-30:]
    _save_json(HISTORICO_PATH, hist_doc)
    print(f"[OK] Registrado uso do tema '{args.tema}' para '{args.episodio}' em {HISTORICO_PATH}")
    return 0


def main():
    ap = argparse.ArgumentParser(description="CLI do Acervo 3D + Fontes Externas + Motor Anti-Mesmice")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p_c = sub.add_parser("consultar")
    p_c.add_argument("termo", nargs="?", default="")
    p_c.add_argument("--categoria", default="")
    p_c.set_defaults(func=cmd_consultar)

    p_bo = sub.add_parser("buscar-online")
    p_bo.add_argument("termo", nargs="?", default="")
    p_bo.add_argument("--fonte", default="todas", choices=["todas", "kenney", "quaternius", "toxsam", "nasa", "polyhaven", "bootstrap_svg"])
    p_bo.add_argument("--limite", type=int, default=18)
    p_bo.add_argument("--atualizar", action="store_true")
    p_bo.set_defaults(func=cmd_buscar_online)

    p_bm = sub.add_parser("baixar-modelo")
    p_bm.add_argument("fonte", choices=["kenney", "quaternius", "toxsam", "nasa", "polyhaven", "bootstrap_svg"])
    p_bm.add_argument("caminho_ou_id")
    p_bm.add_argument("--nome", required=True)
    p_bm.add_argument("--categoria", required=True)
    p_bm.add_argument("--altura", type=float, default=1.0)
    p_bm.add_argument("--max-faces", type=int, default=750)
    p_bm.add_argument("--profundidade", type=float, default=0.22)
    p_bm.add_argument("--tematico", action="store_true")
    p_bm.add_argument("--tags", default="")
    p_bm.add_argument("--descricao", default="")
    p_bm.set_defaults(func=cmd_baixar_modelo)

    p_g = sub.add_parser("importar-glb")
    p_g.add_argument("arquivo")
    p_g.add_argument("--nome", required=True)
    p_g.add_argument("--categoria", required=True)
    p_g.add_argument("--altura", type=float, default=1.0)
    p_g.add_argument("--max-faces", type=int, default=750)
    p_g.add_argument("--tematico", action="store_true")
    p_g.add_argument("--tags", default="")
    p_g.add_argument("--descricao", default="")
    p_g.set_defaults(func=cmd_importar_glb)

    p_o = sub.add_parser("importar-obj")
    p_o.add_argument("arquivo")
    p_o.add_argument("--nome", required=True)
    p_o.add_argument("--categoria", required=True)
    p_o.add_argument("--altura", type=float, default=1.0)
    p_o.add_argument("--max-faces", type=int, default=800)
    p_o.add_argument("--tags", default="")
    p_o.add_argument("--descricao", default="")
    p_o.set_defaults(func=cmd_importar_obj)

    p_s = sub.add_parser("svg-para-3d")
    p_s.add_argument("arquivo")
    p_s.add_argument("--nome", required=True)
    p_s.add_argument("--categoria", required=True)
    p_s.add_argument("--altura", type=float, default=1.0)
    p_s.add_argument("--profundidade", type=float, default=0.22)
    p_s.add_argument("--tags", default="")
    p_s.add_argument("--descricao", default="")
    p_s.set_defaults(func=cmd_svg_para_3d)

    p_v = sub.add_parser("sugerir-visual")
    p_v.add_argument("--tema", default="")
    p_v.add_argument("--estilo-video", default="explicativo")
    p_v.add_argument("--n-cenas", type=int, default=0, help="Gera sequência sugerida de N cenas sem repetição adjacente")
    p_v.set_defaults(func=cmd_sugerir_visual)

    p_r = sub.add_parser("registrar-uso")
    p_r.add_argument("--episodio", required=True)
    p_r.add_argument("--tema", required=True)
    p_r.add_argument("--camera", default="")
    p_r.add_argument("--modelos", default="")
    p_r.set_defaults(func=cmd_registrar_uso)

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
