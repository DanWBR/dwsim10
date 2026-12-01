# Makes the light version of a tree: two crossed cards (8 triangles, front and back) with pictures of the full model
# seen from the front and from the side, cut out by their alpha, as games draw trees in numbers.
# The pictures are drawn here from the full model (a packed glb in metres, standing on y = 0), with
# a soft light from above, into one RGBA atlas next to the card: <name>_card.png.
#
#   python -I tree_cards.py <tree-hi.glb> <tree.glb> [--px 1024]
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


def draw(P, N, UV, I, tex, axis, W, H, half_w, height):
    """The model seen along -z (axis 0, the front) or along -x (axis 1, the side), the ground at the
    bottom of the picture: colour with a soft light, and the alpha where the model is."""
    if axis == 0:
        X, Z = P[:, 0], P[:, 2]
    else:
        X, Z = -P[:, 2], P[:, 0]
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
    ap.add_argument('full')
    ap.add_argument('out')
    ap.add_argument('--px', type=int, default=1024, help='height of the atlas; each card is half its width')
    a = ap.parse_args()
    P, N, UV, I, tex = load(a.full)
    height = float(P[:, 1].max())
    half_w = float(max(np.abs(P[:, 0]).max(), np.abs(P[:, 2]).max())) * 1.02
    H = a.px * 2
    W = a.px
    pics = []
    for axis in (0, 1):
        img, al = draw(P, N, UV, I, tex, axis, W, H, half_w, height)
        img = bleed(img, al)
        rgba = np.dstack([np.clip(img, 0, 1), al])
        pics.append(Image.fromarray((rgba * 255).astype(np.uint8), 'RGBA').resize((a.px // 2, a.px), Image.LANCZOS))
    atlas = Image.new('RGBA', (a.px, a.px))
    atlas.paste(pics[0], (0, 0))
    atlas.paste(pics[1], (a.px // 2, 0))
    stem = os.path.splitext(a.out)[0]
    atlas.save(stem + '_card.png', optimize=True)

    # the two cards: the front one in the xy plane, the side one in the zy plane
    hw, h = half_w, height
    pos = np.array([[-hw, 0, 0], [hw, 0, 0], [hw, h, 0], [-hw, h, 0],
                    [0, 0, hw], [0, 0, -hw], [0, h, -hw], [0, h, hw]], np.float32)
    uv = np.array([[0, 1], [0.5, 1], [0.5, 0], [0, 0], [0.5, 1], [1, 1], [1, 0], [0.5, 0]], np.float32)
    nor = np.tile(np.array([0, 1, 0], np.float32), (8, 1))
    # each card has a back face of its own with the same upward normal: a double-sided material
    # would turn the normal down on the back and leave that side of the tree dark
    front = np.array([0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7], np.uint32)
    idx = np.concatenate([front, front.reshape(-1, 3)[:, ::-1].reshape(-1)])
    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/tree_cards.py'}, 'scene': 0,
           'scenes': [{'nodes': [0]}], 'nodes': [{'name': 'Cards', 'mesh': 0}], 'samplers': [{}],
           'textures': [], 'materials': []}
    w = glb.Writer(out)
    out['textures'].append({'source': w.image_file(os.path.basename(stem + '_card.png')), 'sampler': 0})
    out['materials'].append({'name': 'Cards', 'alphaMode': 'MASK', 'alphaCutoff': 0.5,
                             'pbrMetallicRoughness': {'baseColorTexture': {'index': 0}, 'metallicFactor': 0.0,
                                                      'roughnessFactor': 0.9}})
    out['meshes'] = [{'name': 'Cards', 'primitives': [{'attributes': {
        'POSITION': w.accessor(pos, 5126, 'VEC3', 34962, True), 'NORMAL': w.accessor(nor, 5126, 'VEC3', 34962),
        'TEXCOORD_0': w.accessor(uv, 5126, 'VEC2', 34962)}, 'material': 0,
        'indices': w.accessor(idx, 5125, 'SCALAR', 34963)}]}]
    print(json.dumps({'height_m': round(height, 2), 'half_width_m': round(hw, 2), 'bytes': w.save(a.out)}))


if __name__ == '__main__':
    main()
