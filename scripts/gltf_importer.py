"""Importador & Normalizador puro Python+NumPy+PIL de .GLB / .glTF 2.0 para .m3d.json.

Recursos:
- Suporta binário (.glb) e ASCII (.gltf + .bin + texturas externas / HTTP / data URI).
- Resolve hierarquia de nós (translation, rotation quaternion, scale, matrix) e preserva pivôs rígidos.
- Extrai cor real via pbrMetallicRoughness.baseColorFactor (linear -> sRGB), COLOR_0 e amostragem de baseColorTexture nos UVs via PIL.
- Ignora cascas de contorno invertidas (materiais 'outline') comuns em packs cel-shaded (ex.: ToxSam).
- Dizima malhas densas (ex.: NASA, Poly Haven) via Vertex Clustering em NumPy para caber no orçamento do Painter's Algorithm (<= max_faces).
- Normaliza altura total (base em y = 0, centro XZ = 0) pronta para MeshAssetIO.LoadM3dJson() no C#.
"""
from __future__ import annotations

import base64
import io
import json
import math
import os
import re
import struct
import sys
import urllib.parse
import urllib.request
from typing import Any

import numpy as np
from PIL import Image

USER_AGENT = "MasterCreate-Acervo/1.0"

_COMP_DTYPES = {
    5120: np.int8,
    5121: np.uint8,
    5122: np.int16,
    5123: np.uint16,
    5125: np.uint32,
    5126: np.float32,
}

_TYPE_COUNTS = {
    "SCALAR": 1,
    "VEC2": 2,
    "VEC3": 3,
    "VEC4": 4,
    "MAT2": 4,
    "MAT3": 9,
    "MAT4": 16,
}


def _fetch_bytes(uri_or_path: str, base_uri: str | None = None, uri_map: dict[str, str] | None = None) -> bytes:
    if uri_map and uri_or_path in uri_map:
        uri_or_path = uri_map[uri_or_path]

    if uri_or_path.startswith("data:"):
        _, b64 = uri_or_path.split(",", 1)
        return base64.b64decode(b64)

    parsed = urllib.parse.urlparse(uri_or_path)
    if parsed.scheme in ("http", "https"):
        req = urllib.request.Request(uri_or_path, headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(req, timeout=45) as r:
            return r.read()

    if base_uri:
        bp = urllib.parse.urlparse(base_uri)
        if bp.scheme in ("http", "https"):
            rel_encoded = urllib.parse.quote(uri_or_path, safe="/:@-._~!$&'()*+,;=")
            resolved = urllib.parse.urljoin(base_uri, rel_encoded)
            req = urllib.request.Request(resolved, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(req, timeout=45) as r:
                return r.read()
        local = os.path.join(os.path.dirname(base_uri), uri_or_path)
        with open(local, "rb") as f:
            return f.read()

    with open(uri_or_path, "rb") as f:
        return f.read()


def _mat4_identity() -> np.ndarray:
    return np.eye(4, dtype=np.float64)


def _node_local_matrix(node: dict[str, Any]) -> np.ndarray:
    if "matrix" in node:
        # glTF stores column-major 4x4
        return np.array(node["matrix"], dtype=np.float64).reshape((4, 4)).T

    t = np.array(node.get("translation", [0.0, 0.0, 0.0]), dtype=np.float64)
    q = np.array(node.get("rotation", [0.0, 0.0, 0.0, 1.0]), dtype=np.float64)  # x, y, z, w
    s = np.array(node.get("scale", [1.0, 1.0, 1.0]), dtype=np.float64)

    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w)
    if n > 1e-8:
        x, y, z, w = x / n, y / n, z / n, w / n
    else:
        x, y, z, w = 0.0, 0.0, 0.0, 1.0

    R = np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), 0.0],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w), 0.0],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y), 0.0],
        [0.0, 0.0, 0.0, 1.0],
    ], dtype=np.float64)
    S = np.diag([s[0], s[1], s[2], 1.0])
    T = np.eye(4, dtype=np.float64)
    T[:3, 3] = t
    return T @ R @ S


def _linear_to_srgb_byte(c: float) -> int:
    c = max(0.0, min(1.0, float(c)))
    if c <= 0.0031308:
        s = c * 12.92
    else:
        s = 1.055 * (c ** (1.0 / 2.4)) - 0.055
    return int(round(max(0.0, min(1.0, s)) * 255.0))


def _rgb_to_hex(rgb: tuple[int, int, int]) -> str:
    return f"#{rgb[0]:02x}{rgb[1]:02x}{rgb[2]:02x}"


def _quantize_rgb(rgb: tuple[int, int, int], step: int = 16) -> tuple[int, int, int]:
    def q(v: int) -> int:
        if v <= 12:
            return 0
        if v >= 244:
            return 255
        return max(0, min(255, int(round(v / step) * step)))

    return (q(rgb[0]), q(rgb[1]), q(rgb[2]))


class _GltfDoc:
    def __init__(self, gltf: dict[str, Any], bin_chunks: list[bytes], source_uri: str, uri_map: dict[str, str] | None = None):
        self.gltf = gltf
        self.buffers: list[bytes] = []
        self.source_uri = source_uri
        self.uri_map = uri_map
        self._images_cache: dict[int, Image.Image | None] = {}

        for i, buf in enumerate(gltf.get("buffers", [])):
            if "uri" in buf:
                self.buffers.append(_fetch_bytes(buf["uri"], source_uri, uri_map))
            elif i < len(bin_chunks):
                self.buffers.append(bin_chunks[i])
            else:
                self.buffers.append(b"")

    def read_accessor(self, acc_idx: int) -> np.ndarray:
        acc = self.gltf["accessors"][acc_idx]
        comp_type = acc["componentType"]
        dtype = np.dtype(_COMP_DTYPES[comp_type]).newbyteorder("<")
        n_comp = _TYPE_COUNTS[acc["type"]]
        count = acc["count"]
        acc_offset = acc.get("byteOffset", 0)

        if "bufferView" not in acc:
            arr = np.zeros((count, n_comp) if n_comp > 1 else (count,), dtype=np.float64)
            return arr

        bv = self.gltf["bufferViews"][acc["bufferView"]]
        buf = self.buffers[bv.get("buffer", 0)]
        bv_offset = bv.get("byteOffset", 0)
        stride = bv.get("byteStride") or (dtype.itemsize * n_comp)
        start = bv_offset + acc_offset

        if stride == dtype.itemsize * n_comp:
            arr = np.frombuffer(buf, dtype=dtype, count=count * n_comp, offset=start)
            if n_comp > 1:
                arr = arr.reshape((count, n_comp))
        else:
            item_bytes = dtype.itemsize * n_comp
            raw = bytearray(count * item_bytes)
            for k in range(count):
                s = start + k * stride
                raw[k * item_bytes:(k + 1) * item_bytes] = buf[s:s + item_bytes]
            arr = np.frombuffer(bytes(raw), dtype=dtype)
            if n_comp > 1:
                arr = arr.reshape((count, n_comp))

        arr = arr.astype(np.float64)
        if acc.get("normalized"):
            if comp_type == 5121:
                arr /= 255.0
            elif comp_type == 5123:
                arr /= 65535.0
            elif comp_type == 5120:
                arr = np.maximum(arr / 127.0, -1.0)
            elif comp_type == 5122:
                arr = np.maximum(arr / 32767.0, -1.0)
        return arr

    def get_image(self, img_idx: int) -> Image.Image | None:
        if img_idx in self._images_cache:
            return self._images_cache[img_idx]
        images = self.gltf.get("images", [])
        if img_idx < 0 or img_idx >= len(images):
            self._images_cache[img_idx] = None
            return None
        img_def = images[img_idx]
        raw_bytes: bytes | None = None
        try:
            if "bufferView" in img_def:
                bv = self.gltf["bufferViews"][img_def["bufferView"]]
                buf = self.buffers[bv.get("buffer", 0)]
                off = bv.get("byteOffset", 0)
                length = bv["byteLength"]
                raw_bytes = buf[off:off + length]
            elif "uri" in img_def:
                raw_bytes = _fetch_bytes(img_def["uri"], self.source_uri, self.uri_map)
        except Exception as e:
            print(f"[aviso] textura {img_idx} não carregada ({e!r}); modelo seguirá sem ela.", file=sys.stderr)
            raw_bytes = None

        if not raw_bytes:
            self._images_cache[img_idx] = None
            return None
        try:
            im = Image.open(io.BytesIO(raw_bytes)).convert("RGB")
            self._images_cache[img_idx] = im
            return im
        except Exception as e:
            print(f"[aviso] textura {img_idx} ilegível ({e!r}); modelo seguirá sem ela.", file=sys.stderr)
            self._images_cache[img_idx] = None
            return None


def _load_gltf_or_glb(source_uri: str, uri_map: dict[str, str] | None = None) -> _GltfDoc:
    data = _fetch_bytes(source_uri, uri_map=uri_map)
    if len(data) >= 12 and data[:4] == b"glTF":
        magic, version, total_len = struct.unpack_from("<III", data, 0)
        offset = 12
        gltf_json: dict[str, Any] = {}
        bin_chunks: list[bytes] = []
        while offset + 8 <= len(data):
            chunk_len, chunk_type = struct.unpack_from("<II", data, offset)
            offset += 8
            chunk_data = data[offset:offset + chunk_len]
            offset += chunk_len
            if chunk_type == 0x4E4F534A:  # JSON
                gltf_json = json.loads(chunk_data.decode("utf-8"))
            elif chunk_type == 0x004E4942:  # BIN
                bin_chunks.append(chunk_data)
        return _GltfDoc(gltf_json, bin_chunks, source_uri, uri_map)

    gltf_json = json.loads(data.decode("utf-8"))
    return _GltfDoc(gltf_json, [], source_uri, uri_map)


def _decimate_mesh_numpy(
    verts: np.ndarray,
    tris: np.ndarray,
    tri_colors: list[str],
    max_faces: int,
) -> tuple[np.ndarray, np.ndarray, list[str]]:
    """Dizima malha por Spatial Vertex Clustering mantendo melhor orçamento <= max_faces."""
    if len(tris) <= max_faces or len(tris) == 0:
        return verts, tris, tri_colors

    vmin = verts.min(axis=0)
    vmax = verts.max(axis=0)
    extent = np.maximum(vmax - vmin, 1e-6)
    max_ext = float(extent.max())

    def cluster_at(grid_res: int):
        cell_size = max_ext / max(2, grid_res)
        q = np.floor((verts - vmin) / cell_size).astype(np.int64)
        # Compact 3D key
        unique_cells, inverse = np.unique(q, axis=0, return_inverse=True)
        # Média das posições dentro de cada célula
        new_verts = np.zeros((len(unique_cells), 3), dtype=np.float64)
        counts = np.bincount(inverse)
        for d in range(3):
            new_verts[:, d] = np.bincount(inverse, weights=verts[:, d]) / counts

        t_mapped = inverse[tris]
        valid = (t_mapped[:, 0] != t_mapped[:, 1]) & (t_mapped[:, 1] != t_mapped[:, 2]) & (t_mapped[:, 2] != t_mapped[:, 0])
        t_valid = t_mapped[valid]
        # Remove triângulos com área nula no novo cluster
        v0 = new_verts[t_valid[:, 0]]
        v1 = new_verts[t_valid[:, 1]]
        v2 = new_verts[t_valid[:, 2]]
        area2 = np.linalg.norm(np.cross(v1 - v0, v2 - v0), axis=1)
        nz = area2 > 1e-9
        t_final = t_valid[nz]
        c_idx = np.nonzero(valid)[0][nz]
        return new_verts, t_final, [tri_colors[int(i)] for i in c_idx]

    # Busca binária na resolução do grid para maximizar detalhe sem passar max_faces
    lo, hi = 6, 96
    best = None
    for _ in range(9):
        mid = (lo + hi) // 2
        nv, nt, nc = cluster_at(mid)
        if len(nt) <= max_faces:
            best = (nv, nt, nc)
            lo = mid + 1
        else:
            hi = mid - 1

    if best is None or len(best[1]) == 0:
        nv, nt, nc = cluster_at(6)
        if len(nt) > max_faces:
            step = max(1, len(nt) // max_faces)
            nt = nt[::step][:max_faces]
            nc = nc[::step][:max_faces]
        return nv, nt, nc

    return best


def convert_gltf_to_m3d(
    source_uri: str,
    nome: str,
    categoria: str,
    altura: float = 1.0,
    max_faces: int = 750,
    tematico: bool = False,
    uri_map: dict[str, str] | None = None,
) -> dict[str, Any]:
    doc = _load_gltf_or_glb(source_uri, uri_map=uri_map)
    gltf = doc.gltf
    nodes = gltf.get("nodes", [])
    meshes = gltf.get("meshes", [])
    materials = gltf.get("materials", [])
    textures = gltf.get("textures", [])
    scenes = gltf.get("scenes", [])

    if not meshes:
        raise ValueError("Arquivo GLB/glTF não contém malhas.")

    # Detecta nós que são juntas de skeleton (não devem empurrar nós pais se houver skin)
    joint_nodes: set[int] = set()
    for sk in gltf.get("skins", []):
        joint_nodes.update(sk.get("joints", []))

    # Calcula matrizes globais da cena
    world_mats: dict[int, np.ndarray] = {}
    root_indices = scenes[gltf.get("scene", 0)].get("nodes", []) if scenes else list(range(len(nodes)))

    def walk(idx: int, parent_m: np.ndarray):
        node = nodes[idx]
        m = parent_m @ _node_local_matrix(node)
        world_mats[idx] = m
        for ch in node.get("children", []):
            walk(ch, m)

    for r in root_indices:
        walk(r, _mat4_identity())

    # Coleta nós com mesh; se nenhum nó tiver mesh, percorre meshes direto com identidade
    mesh_instances: list[tuple[str, int, np.ndarray]] = []
    for idx, node in enumerate(nodes):
        if "mesh" in node and idx in world_mats:
            m_mat = world_mats[idx]
            mesh_instances.append((node.get("name") or f"parte_{idx}", node["mesh"], m_mat))

    non_helper = [mi for mi in mesh_instances if not any(k in mi[0].lower() for k in ("collider", "collision", "hitbox"))]
    if non_helper:
        mesh_instances = non_helper

    if not mesh_instances:
        for mi in range(len(meshes)):
            mesh_instances.append((f"malha_{mi}", mi, _mat4_identity()))

    # Extrai vértices, triângulos, cores por triângulo e nome do nó de origem
    all_verts_parts: list[np.ndarray] = []
    all_tris_parts: list[np.ndarray] = []
    all_tri_colors: list[str] = []
    all_tri_nodes: list[str] = []
    node_pivots_world: dict[str, np.ndarray] = {}
    vert_offset = 0

    for node_name, mesh_idx, wmat in mesh_instances:
        mesh = meshes[mesh_idx]
        prims = mesh.get("primitives", [])
        if not prims:
            continue

        # Filtra casca inverted-hull tipo 'BlackOutline' se houver outras primitivas reais
        non_outline_prims = []
        for p in prims:
            mi = p.get("material")
            mname = (materials[mi].get("name", "") if mi is not None and mi < len(materials) else "").lower()
            if "outline" not in mname:
                non_outline_prims.append(p)
        use_prims = non_outline_prims if non_outline_prims else prims

        node_pivots_world[node_name] = wmat[:3, 3].copy()

        for prim in use_prims:
            mode = prim.get("mode", 4)
            if mode not in (4, 5, 6):
                continue
            attrs = prim.get("attributes", {})
            draco_ext = prim.get("extensions", {}).get("KHR_draco_mesh_compression")

            if draco_ext is not None:
                try:
                    import DracoPy
                except ImportError as exc:
                    raise RuntimeError(
                        "Modelo usa compressão KHR_draco_mesh_compression. Instale: pip install DracoPy"
                    ) from exc
                bv = doc.gltf["bufferViews"][draco_ext["bufferView"]]
                buf = doc.buffers[bv.get("buffer", 0)]
                off = bv.get("byteOffset", 0)
                raw_draco = buf[off:off + bv["byteLength"]]
                dmesh = DracoPy.decode(raw_draco)
                pos = np.asarray(dmesh.points, dtype=np.float64).reshape((-1, 3))
                n_v = len(pos)
                tri_idx = np.asarray(dmesh.faces, dtype=np.int64).reshape((-1, 3))
                uvs = (
                    np.asarray(dmesh.tex_coord, dtype=np.float64).reshape((-1, 2))
                    if getattr(dmesh, "tex_coord", None) is not None and len(dmesh.tex_coord) > 0
                    else None
                )
                vcols = (
                    np.asarray(dmesh.colors, dtype=np.float64)
                    if getattr(dmesh, "colors", None) is not None and len(dmesh.colors) > 0
                    else None
                )
                if vcols is not None and vcols.max() > 1.0:
                    vcols = vcols / 255.0
            else:
                if "POSITION" not in attrs:
                    continue

                pos = doc.read_accessor(attrs["POSITION"])[:, :3]
                n_v = len(pos)
                uvs = doc.read_accessor(attrs["TEXCOORD_0"])[:, :2] if "TEXCOORD_0" in attrs else None
                vcols = doc.read_accessor(attrs["COLOR_0"]) if "COLOR_0" in attrs else None

                if "indices" in prim:
                    raw_idx = doc.read_accessor(prim["indices"]).astype(np.int64).ravel()
                else:
                    raw_idx = np.arange(n_v, dtype=np.int64)

                if mode == 4:
                    n_tri = len(raw_idx) // 3
                    tri_idx = raw_idx[:n_tri * 3].reshape((n_tri, 3))
                elif mode == 5:  # TRIANGLE_STRIP
                    t_list = []
                    for k in range(len(raw_idx) - 2):
                        if k % 2 == 0:
                            t_list.append([raw_idx[k], raw_idx[k + 1], raw_idx[k + 2]])
                        else:
                            t_list.append([raw_idx[k + 1], raw_idx[k], raw_idx[k + 2]])
                    tri_idx = np.array(t_list, dtype=np.int64) if t_list else np.zeros((0, 3), dtype=np.int64)
                else:  # TRIANGLE_FAN
                    t_list = [[raw_idx[0], raw_idx[k], raw_idx[k + 1]] for k in range(1, len(raw_idx) - 1)]
                    tri_idx = np.array(t_list, dtype=np.int64) if t_list else np.zeros((0, 3), dtype=np.int64)

            if len(tri_idx) == 0 or n_v == 0:
                continue

            # Transforma posições para world space
            ones = np.ones((n_v, 1), dtype=np.float64)
            pos_h = np.hstack([pos, ones])
            pos_w = (pos_h @ wmat.T)[:, :3]

            # Resolve material base color & texture
            mat_idx = prim.get("material")
            mat = materials[mat_idx] if (mat_idx is not None and mat_idx < len(materials)) else {}
            pbr = mat.get("pbrMetallicRoughness", {})
            bcf = pbr.get("baseColorFactor", [1.0, 1.0, 1.0, 1.0])
            base_rgb = (
                _linear_to_srgb_byte(bcf[0]),
                _linear_to_srgb_byte(bcf[1]),
                _linear_to_srgb_byte(bcf[2]),
            )

            tex_img: Image.Image | None = None
            bct = pbr.get("baseColorTexture")
            if bct is not None and "index" in bct:
                ti = bct["index"]
                if 0 <= ti < len(textures) and "source" in textures[ti]:
                    tex_img = doc.get_image(textures[ti]["source"])

            # Calcula cor por triângulo
            if tex_img is not None and uvs is not None:
                tw, th = tex_img.size
                px_arr = np.asarray(tex_img)
                uv_c = (uvs[tri_idx[:, 0]] + uvs[tri_idx[:, 1]] + uvs[tri_idx[:, 2]]) / 3.0
                # Wrap repeat [0, 1)
                u = np.mod(uv_c[:, 0], 1.0)
                v = np.mod(uv_c[:, 1], 1.0)
                ix = np.clip((u * (tw - 1)).astype(np.int64), 0, tw - 1)
                iy = np.clip((v * (th - 1)).astype(np.int64), 0, th - 1)
                sampled = px_arr[iy, ix]  # RGB 0..255
                # Multiplica por baseColorFactor se diferente de branco
                if base_rgb != (255, 255, 255):
                    sampled = (sampled.astype(np.float64) * np.array(base_rgb) / 255.0).clip(0, 255).astype(np.uint8)
                tri_hexs = [_rgb_to_hex(_quantize_rgb((int(r), int(g), int(b)), step=16)) for r, g, b in sampled]
            elif vcols is not None:
                vc_c = (vcols[tri_idx[:, 0]] + vcols[tri_idx[:, 1]] + vcols[tri_idx[:, 2]]) / 3.0
                tri_hexs = [
                    _rgb_to_hex(_quantize_rgb((
                        _linear_to_srgb_byte(c[0] * bcf[0]),
                        _linear_to_srgb_byte(c[1] * bcf[1]),
                        _linear_to_srgb_byte(c[2] * bcf[2]),
                    ), step=16))
                    for c in vc_c
                ]
            else:
                hex_c = _rgb_to_hex(base_rgb)
                tri_hexs = [hex_c] * len(tri_idx)

            all_verts_parts.append(pos_w)
            all_tris_parts.append(tri_idx + vert_offset)
            all_tri_colors.extend(tri_hexs)
            all_tri_nodes.extend([node_name] * len(tri_idx))
            vert_offset += n_v

    if not all_verts_parts or not all_tris_parts:
        raise ValueError("Nenhuma geometria triangular válida extraída do GLB/glTF.")

    verts = np.vstack(all_verts_parts)
    tris = np.vstack(all_tris_parts)

    # Normaliza altura = `altura`, base em Y = 0, centro XZ = 0 ANTES da dizimação
    vmin = verts.min(axis=0)
    vmax = verts.max(axis=0)
    cx = 0.5 * (vmin[0] + vmax[0])
    cz = 0.5 * (vmin[2] + vmax[2])
    min_y = vmin[1]
    h = max(1e-5, float(vmax[1] - min_y))
    scale = float(altura) / h

    verts[:, 0] = (verts[:, 0] - cx) * scale
    verts[:, 1] = (verts[:, 1] - min_y) * scale
    verts[:, 2] = (verts[:, 2] - cz) * scale

    for k, p in list(node_pivots_world.items()):
        node_pivots_world[k] = np.array([
            round((p[0] - cx) * scale, 4),
            round((p[1] - min_y) * scale, 4),
            round((p[2] - cz) * scale, 4),
        ])

    # Se muitos nós distintos existirem (ex: armature bones), consolida se > max_faces global
    # Dizima mantendo cores
    if len(tris) > max_faces:
        # Preserva tags combinadas nó|cor quando poucos nós; senão apenas cor
        use_node_tags = len(set(all_tri_nodes)) <= 12
        combined_tags = [f"{n}||{c}" if use_node_tags else f"corpo||{c}" for n, c in zip(all_tri_nodes, all_tri_colors)]
        verts, tris, dec_tags = _decimate_mesh_numpy(verts, tris, combined_tags, max_faces=max_faces)
        tri_pairs = [t.split("||", 1) for t in dec_tags]
    else:
        use_node_tags = len(set(all_tri_nodes)) <= 16
        tri_pairs = [(n if use_node_tags else "corpo", c) for n, c in zip(all_tri_nodes, all_tri_colors)]

    # Agrupa faces por (node_name, color_hex) em partes enxutas
    grouped: dict[tuple[str, str], list[list[int]]] = {}
    for tri, (n_name, c_hex) in zip(tris, tri_pairs):
        grouped.setdefault((n_name, c_hex), []).append([int(tri[0]), int(tri[1]), int(tri[2])])

    # Ordena roles se tematico=True
    theme_roles = ["primary", "secondary", "accent", "metal", "dark", "glass"]
    sorted_groups = sorted(grouped.items(), key=lambda kv: -len(kv[1]))
    # Limita a no máximo 32 grupos (fundindo cores muito minoritárias no grupo mais próximo se passar de 32)
    if len(sorted_groups) > 32:
        top = dict(sorted_groups[:31])
        rest_faces = [fc for _, fcs in sorted_groups[31:] for fc in fcs]
        first_key = sorted_groups[0][0]
        top[first_key] = top[first_key] + rest_faces
        sorted_groups = list(top.items())

    partes: list[dict[str, Any]] = []
    used_names: dict[str, int] = {}
    for idx_g, ((n_name, c_hex), faces) in enumerate(sorted_groups):
        used_v = sorted({i for fc in faces for i in fc})
        remap = {old: new for new, old in enumerate(used_v)}
        p_verts = [[round(float(verts[old, 0]), 5), round(float(verts[old, 1]), 5), round(float(verts[old, 2]), 5)] for old in used_v]
        p_faces = [[remap[i] for i in fc] for fc in faces]

        clean_n = re.sub(r"[^a-zA-Z0-9_]", "_", n_name).strip("_") or "parte"
        cnt = used_names.get(clean_n, 0)
        used_names[clean_n] = cnt + 1
        final_name = clean_n if cnt == 0 else f"{clean_n}_{cnt}"

        piv = node_pivots_world.get(n_name, np.array([0.0, 0.0, 0.0]))
        partes.append({
            "nome": final_name,
            "pai": "",
            "role": theme_roles[idx_g % len(theme_roles)] if tematico else "raw",
            "cor": "" if tematico else c_hex,
            "pivot": [float(piv[0]), float(piv[1]), float(piv[2])],
            "pos": [0.0, 0.0, 0.0],
            "double_sided": False,
            "verts": p_verts,
            "faces": p_faces,
        })

    return {
        "nome": nome,
        "categoria": categoria,
        "altura_m": float(altura),
        "origem_faces_brutas": int(len(tris)),
        "partes": partes,
    }
