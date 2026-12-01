# Makes the light version of a tree: crossed cards (2 by default, or 4 for a fuller crown), each a
# picture of the full model seen across it, cut out by its alpha, as games draw trees in numbers.
# The pictures are drawn here from the full model (a packed glb in metres, standing on y = 0), with
# a soft light from above, into one RGBA atlas next to the cards: <name>_card.webp, the pictures
# side by side. Each card has a back face of its own. A last picture, the crown seen from above, goes
# on a level card (the node "Shadow") that the window draws only into the shadows, so a tree casts
# the round shadow of its crown and not the cross of its cards.
#
#   python -I tree_cards.py <tree-full.glb> <tree.glb> [--views 2] [--px 1024]
#   python -I tree_cards.py --pictures <prefix> <tree.glb>
#
# A model too big to draw here (millions of triangles) is drawn by tools/bake_cards.gd on the
# graphics card: --pictures takes its <prefix>_<k>.png, <prefix>_top.png and <prefix>.json.
import argparse
import io
import json
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402


def load(path):
    g, b = glb.read(path)
    p = g['meshes'][0]['primitives'][0]
    P = glb.accessor(g, b, p['attributes']['POSITION']).astype(np.float64)
    N = glb.accessor(g, b, p['attributes']['NORMAL']).astype(np.float64)
    UV = glb.accessor(g, b, p['attributes']['TEXCOORD_0']).astype(np.float64)
    I = glb.accessor(g, b, p['indices']).reshape(-1, 3)
    m = g['materials'][p['material']]
    src = g['textures'][m['pbrMetallicRoughness']['baseColorTexture']['index']]['source']
    tex = Image.open(io.BytesIO(glb.image_bytes(g, b, src, os.path.dirname(path)))).convert('RGB')
    return P, N, UV, I, np.asarray(tex, np.float64) / 255


def draw(P, N, UV, I, tex, angle, W, H, half_w, height):
    """The model seen across the card at an angle about the vertical (0: from +z, the front; 90 deg:
    from +x, the side), the ground at the bottom of the picture: colour with a soft light, and the
    alpha where the model is."""
    c, s = np.cos(angle), np.sin(angle)
    X = P[:, 0] * c - P[:, 2] * s
    Z = P[:, 0] * s + P[:, 2] * c
    sx = W / (2 * half_w)
    sy = H / height
    X = (X + half_w) * sx
    Y = H - P[:, 1] * sy
    light = np.array([0.3, 0.85, 0.45])
    light /= np.linalg.norm(light)
    shade = 0.55 + 0.45 * np.abs(N @ light)
    img = np.zeros((H, W, 3))
    alpha = np.zeros((H, W))
    zb = np.full((H, W), -1e9)
    th, tw = tex.shape[:2]
    for a, b, d in I:
        xs_ = (X[a], X[b], X[d])
        ys_ = (Y[a], Y[b], Y[d])
        x0, x1 = int(max(0, np.floor(min(xs_)))), int(min(W - 1, np.ceil(max(xs_))))
        y0, y1 = int(max(0, np.floor(min(ys_)))), int(min(H - 1, np.ceil(max(ys_))))
        if x0 > x1 or y0 > y1:
            continue
        den = (Y[b] - Y[d]) * (X[a] - X[d]) + (X[d] - X[b]) * (Y[a] - Y[d])
        if abs(den) < 1e-12:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((Y[b] - Y[d]) * (xs - X[d]) + (X[d] - X[b]) * (ys - Y[d])) / den
        w1 = ((Y[d] - Y[a]) * (xs - X[d]) + (X[a] - X[d]) * (ys - Y[d])) / den
        w2 = 1 - w0 - w1
        inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        if not inside.any():
            continue
        z = w0 * Z[a] + w1 * Z[b] + w2 * Z[d]
        sub = zb[y0:y1 + 1, x0:x1 + 1]
        up = inside & (z > sub)
        if not up.any():
            continue
        sub[up] = z[up]
        u = w0 * UV[a, 0] + w1 * UV[b, 0] + w2 * UV[d, 0]
        v = w0 * UV[a, 1] + w1 * UV[b, 1] + w2 * UV[d, 1]
        col = tex[np.clip((v * th).astype(int), 0, th - 1), np.clip((u * tw).astype(int), 0, tw - 1)]
        s = w0 * shade[a] + w1 * shade[b] + w2 * shade[d]
        img[y0:y1 + 1, x0:x1 + 1][up] = (col * s[..., None])[up]
        alpha[y0:y1 + 1, x0:x1 + 1][up] = 1.0
    return img, alpha


def draw_top(P, UV, I, tex, W, half_w):
    """The model seen from above (x to the right, -z up the picture): only its outline matters."""
    X = (P[:, 0] + half_w) * W / (2 * half_w)
    Y = (P[:, 2] + half_w) * W / (2 * half_w)
    alpha = np.zeros((W, W))
    for a, b, d in I:
        xs_ = (X[a], X[b], X[d])
        ys_ = (Y[a], Y[b], Y[d])
        x0, x1 = int(max(0, np.floor(min(xs_)))), int(min(W - 1, np.ceil(max(xs_))))
        y0, y1 = int(max(0, np.floor(min(ys_)))), int(min(W - 1, np.ceil(max(ys_))))
        if x0 > x1 or y0 > y1:
            continue
        den = (Y[b] - Y[d]) * (X[a] - X[d]) + (X[d] - X[b]) * (Y[a] - Y[d])
        if abs(den) < 1e-12:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((Y[b] - Y[d]) * (xs - X[d]) + (X[d] - X[b]) * (ys - Y[d])) / den
        w1 = ((Y[d] - Y[a]) * (xs - X[d]) + (X[a] - X[d]) * (ys - Y[d])) / den
        inside = (w0 >= 0) & (w1 >= 0) & (1 - w0 - w1 >= 0)
        alpha[y0:y1 + 1, x0:x1 + 1][inside] = 1.0
    return alpha


def bleed(img, alpha, passes=24):
    """Spreads the colour of the cut-out into the empty texels round it, so the mipmaps of the card
    do not darken its edges."""
    rgb = img * alpha[..., None]
    w = alpha.copy()

    def blur(x):
        acc = x.copy()
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dx or dy:
                    acc += np.roll(np.roll(x, dy, 0), dx, 1)
        return acc / 9.0
    for _ in range(passes):
        rgb_b = blur(rgb)
        w_b = blur(w)
        empty = alpha < 0.5
        rgb[empty] = rgb_b[empty]
        w[empty] = w_b[empty]
    out = rgb / np.maximum(w, 1e-6)[..., None]
    out[alpha > 0] = img[alpha > 0]
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('full', help='the full model, or with --pictures the prefix of the pictures')
    ap.add_argument('out')
    ap.add_argument('--pictures', action='store_true', help='take the pictures of tools/bake_cards.gd')
    ap.add_argument('--tone', type=float, default=1.0, help='scales the colours of the pictures (the window lights the cards again)')
    ap.add_argument('--views', type=int, default=2, help='cards, spread over half a turn')
    ap.add_argument('--px', type=int, default=1024, help='height of the atlas')
    a = ap.parse_args()
    if a.pictures:
        with open(a.full + '.json') as f:
            meta = json.load(f)
        height, half_w, views = float(meta['height']), float(meta['half_width']), int(meta['views'])
        angles = [np.pi * k / views for k in range(views)]
        pics = []
        for k in range(views):
            im = np.asarray(Image.open('%s_%d.png' % (a.full, k)).convert('RGBA'), np.float64) / 255
            al = (im[..., 3] > 0.5).astype(np.float64)
            img = bleed(im[..., :3] * a.tone, al)
            pics.append(Image.fromarray((np.dstack([np.clip(img, 0, 1), im[..., 3]]) * 255).astype(np.uint8), 'RGBA'))
        # no taller than --px
        f = min(1.0, a.px / pics[0].size[1])
        cw, ch = max(16, int(round(pics[0].size[0] * f))), max(16, int(round(pics[0].size[1] * f)))
        pics = [p.resize((cw, ch), Image.LANCZOS) for p in pics]
        top_a = np.asarray(Image.open(a.full + '_top.png').convert('RGBA'))[..., 3]
        top_pic = Image.fromarray(np.dstack([np.full(top_a.shape + (3,), 40, np.uint8), top_a]), 'RGBA').resize((cw, cw), Image.LANCZOS)
    else:
        P, N, UV, I, tex = load(a.full)
        height = float(P[:, 1].max())
        half_w = float(np.sqrt(P[:, 0] ** 2 + P[:, 2] ** 2).max()) * 1.02
        angles = [np.pi * k / a.views for k in range(a.views)]
        ch = a.px
        cw = max(16, int(round(ch * 2 * half_w / height)))
        pics = []
        for ang in angles:
            img, al = draw(P, N, UV, I, tex, ang, cw * 2, ch * 2, half_w, height)
            img = bleed(img, al)
            rgba = np.dstack([np.clip(img, 0, 1), al])
            pics.append(Image.fromarray((rgba * 255).astype(np.uint8), 'RGBA').resize((cw, ch), Image.LANCZOS))
        # the crown from above, in a square cell after the cards (only its alpha is used)
        top = draw_top(P, UV, I, tex, cw * 2, half_w)
        top_pic = Image.fromarray(np.dstack([np.full(top.shape + (3,), 40.0), top * 255]).astype(np.uint8), 'RGBA').resize((cw, cw), Image.LANCZOS)
    aw, ah = cw * (len(pics) + 1), max(ch, cw)
    atlas = Image.new('RGBA', (aw, ah))
    for k, pic in enumerate(pics):
        atlas.paste(pic, (k * cw, 0))
    atlas.paste(top_pic, (len(pics) * cw, 0))
    stem = os.path.splitext(a.out)[0]
    # lossy WebP keeps the alpha at a tenth of the size of a PNG of these pictures
    atlas.save(stem + '_card.webp', 'WEBP', quality=90, method=6, alpha_quality=90)

    # one card per picture, through the trunk, across the direction it was seen from
    hw, h = half_w, height
    pos, uv, idx = [], [], []
    for k, ang in enumerate(angles):
        d = np.array([np.cos(ang), 0.0, -np.sin(ang)])
        u0, u1 = k * cw / aw, (k + 1) * cw / aw
        base = len(pos)
        pos += [-hw * d, hw * d, hw * d + [0, h, 0], -hw * d + [0, h, 0]]
        uv += [[u0, ch / ah], [u1, ch / ah], [u1, 0], [u0, 0]]
        idx += [base, base + 1, base + 2, base, base + 2, base + 3,
                base, base + 2, base + 1, base, base + 3, base + 2]
    pos = np.array(pos, np.float32)
    uv = np.array(uv, np.float32)
    idx = np.array(idx, np.uint32)
    # the normals point up on both faces: a double-sided material would turn them down on the back
    nor = np.tile(np.array([0, 1, 0], np.float32), (len(pos), 1))
    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/tree_cards.py'}, 'scene': 0,
           'scenes': [{'nodes': [0, 1]}], 'nodes': [{'name': 'Cards', 'mesh': 0}, {'name': 'Shadow', 'mesh': 1}],
           'samplers': [{}], 'textures': [], 'materials': []}
    w = glb.Writer(out)
    out['textures'].append({'source': w.image_file(os.path.basename(stem + '_card.webp')), 'sampler': 0})
    out['materials'].append({'name': 'Cards', 'alphaMode': 'MASK', 'alphaCutoff': 0.5,
                             'pbrMetallicRoughness': {'baseColorTexture': {'index': 0}, 'metallicFactor': 0.0,
                                                      'roughnessFactor': 0.9}})
    out['meshes'] = [{'name': 'Cards', 'primitives': [{'attributes': {
        'POSITION': w.accessor(pos, 5126, 'VEC3', 34962, True), 'NORMAL': w.accessor(nor, 5126, 'VEC3', 34962),
        'TEXCOORD_0': w.accessor(uv, 5126, 'VEC2', 34962)}, 'material': 0,
        'indices': w.accessor(idx, 5125, 'SCALAR', 34963)}]}]
    # the level card of the shadow, at the middle of the crown, facing down and up
    ys = 0.6 * h
    spos = np.array([[-hw, ys, -hw], [hw, ys, -hw], [hw, ys, hw], [-hw, ys, hw]], np.float32)
    t0 = len(pics) * cw / aw
    suv = np.array([[t0, 0], [1, 0], [1, cw / ah], [t0, cw / ah]], np.float32)
    sidx = np.array([0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3], np.uint32)
    out['meshes'].append({'name': 'Shadow', 'primitives': [{'attributes': {
        'POSITION': w.accessor(spos, 5126, 'VEC3', 34962, True),
        'NORMAL': w.accessor(np.tile(np.array([0, 1, 0], np.float32), (4, 1)), 5126, 'VEC3', 34962),
        'TEXCOORD_0': w.accessor(suv, 5126, 'VEC2', 34962)}, 'material': 0,
        'indices': w.accessor(sidx, 5125, 'SCALAR', 34963)}]})
    print(json.dumps({'height_m': round(height, 2), 'half_width_m': round(hw, 2), 'atlas': atlas.size,
                      'bytes': w.save(a.out)}))


if __name__ == '__main__':
    main()
