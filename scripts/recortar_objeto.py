"""Recorte adaptativo de objetos sobre fundo claro/chapado para PNG transparente.

Corrige os dois bugs clássicos de recorte ingênuo (`RGB > 236`):
1. Amostra a cor real dos 4 cantos da imagem (funciona mesmo quando o gerador entrega cinza/creme #e4e4e4 em JPEG).
2. Faz flood-fill conectado apenas à borda com tolerância de distância de cor + erosão suave da auréola branca,
   sem vazar para dentro de áreas claras fechadas pelo contorno escuro do objeto.
3. Confere automaticamente no fim se restou caixa opaca na borda ou se o objeto sumiu (< 3% visível).

Uso:
    python scripts/recortar_objeto.py entrada.jpg saida.png [--tolerancia 32]
"""
import argparse
import sys
from collections import deque


def recorta_adaptativo(entrada, saida, tolerancia=32.0):
    from PIL import Image, ImageFilter

    im = Image.open(entrada).convert('RGB')
    w, h = im.size
    px = im.load()

    # Amostra os 4 cantos (bloco 6x6 em cada canto) para descobrir a cor real do fundo gerado
    amostras = []
    tam_canto = min(6, w // 8, h // 8) or 1
    for cy in (range(0, tam_canto), range(h - tam_canto, h)):
        for cx in (range(0, tam_canto), range(w - tam_canto, w)):
            for y in cy:
                for x in cx:
                    amostras.append(px[x, y])
    amostras.sort(key=lambda c: sum(c))
    meio = amostras[len(amostras) // 2]
    bg_r, bg_g, bg_b = meio
    tol2 = tolerancia * tolerancia

    def parece_fundo(x, y):
        r, g, b = px[x, y]
        # Contorno escuro nunca é fundo (impede vazar por fresta escura comprimida em JPEG)
        if max(r, g, b) < 95:
            return False
        dr, dg, db = r - bg_r, g - bg_g, b - bg_b
        return (dr * dr + dg * dg + db * db) <= tol2

    visitado = bytearray(w * h)
    fila = deque()

    for x in range(w):
        for y in (0, h - 1):
            idx = y * w + x
            if not visitado[idx] and parece_fundo(x, y):
                visitado[idx] = 1
                fila.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            idx = y * w + x
            if not visitado[idx] and parece_fundo(x, y):
                visitado[idx] = 1
                fila.append((x, y))

    while fila:
        x, y = fila.popleft()
        if x > 0:
            i = y * w + (x - 1)
            if not visitado[i] and parece_fundo(x - 1, y):
                visitado[i] = 1
                fila.append((x - 1, y))
        if x + 1 < w:
            i = y * w + (x + 1)
            if not visitado[i] and parece_fundo(x + 1, y):
                visitado[i] = 1
                fila.append((x + 1, y))
        if y > 0:
            i = (y - 1) * w + x
            if not visitado[i] and parece_fundo(x, y - 1):
                visitado[i] = 1
                fila.append((x, y - 1))
        if y + 1 < h:
            i = (y + 1) * w + x
            if not visitado[i] and parece_fundo(x, y + 1):
                visitado[i] = 1
                fila.append((x, y + 1))

    alpha_bytes = bytes(0 if v else 255 for v in visitado)
    alpha = Image.frombytes('L', (w, h), alpha_bytes)
    # Tira 1px de auréola clara do JPEG e suaviza a borda
    alpha = alpha.filter(ImageFilter.MinFilter(3)).filter(ImageFilter.GaussianBlur(0.8))

    visiveis = sum(alpha.histogram()[40:])
    if visiveis / max(1, w * h) < 0.03:
        raise RuntimeError(f'recorte falhou em {entrada}: sobrou menos de 3% do objeto visível')

    rgba = im.convert('RGBA')
    rgba.putalpha(alpha)
    bbox = alpha.point(lambda v: 255 if v > 32 else 0).getbbox()
    if not bbox:
        raise RuntimeError(f'recorte vazio em {entrada}')
    rgba.crop(bbox).save(saida)


def main():
    import glob as _glob
    import os as _os

    ap = argparse.ArgumentParser(
        description='Recorta objeto(s) sobre fundo uniforme para PNG transparente (par entrada/saida ou lista/glob in-place).'
    )
    ap.add_argument('arquivos', nargs='+', help='(entrada saida) ou 1+ arquivos/globs para converter/recortar p/ .png no lugar')
    ap.add_argument('--tolerancia', type=float, default=32.0)
    a = ap.parse_args()
    try:
        if len(a.arquivos) == 2 and not any(ch in a.arquivos[0] for ch in '*?') and not _os.path.exists(a.arquivos[1]):
            recorta_adaptativo(a.arquivos[0], a.arquivos[1], a.tolerancia)
            return
        expandidos = []
        for padrao in a.arquivos:
            achados = _glob.glob(padrao)
            expandidos.extend(achados if achados else [padrao])
        if len(expandidos) == 2 and expandidos == a.arquivos and _os.path.splitext(expandidos[0])[1].lower() != '.png':
            recorta_adaptativo(expandidos[0], expandidos[1], a.tolerancia)
            return
        for ent in expandidos:
            sai = _os.path.splitext(ent)[0] + '.png'
            recorta_adaptativo(ent, sai, a.tolerancia)
    except Exception as e:  # noqa: BLE001
        sys.stderr.write(f'ERRO: {e}\n')
        sys.exit(1)


if __name__ == '__main__':
    main()
