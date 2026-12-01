# Gives a static character (a textured mesh standing in an A-pose or a T-pose, such as a model
# generated with Meshy) the skeleton of the mannequin of the Quaternius Universal Animation Library
# (CC0), so the animations of that library play on it unchanged.
#
#   python -I rig_person.py <UAL1_Standard.glb> <character.glb> <out.glb> [--tex 1024]
#
# 1. The character is moved and scaled into the mannequin's space: its feet on the floor, centred,
#    and its crotch at the height of the mannequin's.
# 2. The mannequin's arms and legs are turned to the character's pose (the upper arm toward the
#    hand tip, the thigh toward the middle of the sole), and its mesh is skinned into that pose.
# 3. Every vertex of the character takes the bone weights of the nearest vertices of the posed
#    mannequin that face the same way. The weights are made equal on the UAL seams (the same
#    position) and smoothed over the character's edges, and each vertex keeps its four main bones.
# 4. The output keeps the mannequin's node tree (Armature, root, pelvis...), so the tracks of the
#    library's animations find the same bones. Its bind matrices are those of the posed skeleton.
#    The textures are scaled down and saved as JPEG files next to it, and the measures the window
#    needs (the mean colours of the coverall and of the skin, the nose, the width of the head) go
#    to <name>.json.
import argparse
import os
import sys
import io
import json

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402


def rot_between(a, b):
    a = a / np.linalg.norm(a)
    b = b / np.linalg.norm(b)
    v = np.cross(a, b)
    s = np.linalg.norm(v)
    if s < 1e-9:
        return np.eye(3)
    k = v / s
    K = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
    ang = np.arctan2(s, float(a @ b))
    return np.eye(3) + np.sin(ang) * K + (1 - np.cos(ang)) * K @ K


def crotch_height(P):
    """The lowest height, above a fifth of the body, where the body crosses the middle plane."""
    floor = P[:, 1].min()
    ys = P[np.abs(P[:, 0]) < 0.01][:, 1]
    ys = ys[ys > floor + 0.2 * (P[:, 1].max() - floor)]
    return float(ys.min())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('ual')
    ap.add_argument('char')
    ap.add_argument('out')
    ap.add_argument('--tex', type=int, default=1024)
    ap.add_argument('--k', type=int, default=8, help='mannequin vertices blended per vertex')
    ap.add_argument('--smooth', type=int, default=3, help='smoothing passes over the edges')
    a = ap.parse_args()

    U, ub = glb.read(a.ual)
    G = glb.global_matrices(U)
    names = [n.get('name') for n in U['nodes']]
    joints = U['skins'][0]['joints']
    ibm = glb.accessor(U, ub, U['skins'][0]['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)
    mesh_node = next(i for i, n in enumerate(U['nodes']) if 'mesh' in n and 'skin' in n)
    MP, MN, MW = [], [], []
    for p in U['meshes'][U['nodes'][mesh_node]['mesh']]['primitives']:
        pos = glb.accessor(U, ub, p['attributes']['POSITION']).astype(np.float64)
        jj = glb.accessor(U, ub, p['attributes']['JOINTS_0']).astype(np.int64)
        ww = glb.accessor(U, ub, p['attributes']['WEIGHTS_0']).astype(np.float64)
        dense = np.zeros((len(pos), len(joints)))
        for c in range(4):
            np.add.at(dense, (np.arange(len(pos)), jj[:, c]), ww[:, c])
        MP.append(pos)
        MN.append(glb.accessor(U, ub, p['attributes']['NORMAL']).astype(np.float64))
        MW.append(dense / dense.sum(1, keepdims=True))
    MP, MN, MW = np.vstack(MP), np.vstack(MN), np.vstack(MW)

    C, cb = glb.read(a.char)
    prim = C['meshes'][0]['primitives'][0]
    CP = glb.accessor(C, cb, prim['attributes']['POSITION']).astype(np.float64)
    CN = glb.accessor(C, cb, prim['attributes']['NORMAL']).astype(np.float64)
    CUV = glb.accessor(C, cb, prim['attributes']['TEXCOORD_0']).astype(np.float64)
    CI = glb.accessor(C, cb, prim['indices']).reshape(-1, 3).astype(np.int64)
    # the character's node may carry a transform of its own (a Meshy rig scales by 0.01, say)
    cnode = next(n for n in C['nodes'] if n.get('mesh') == 0)
    if 'skin' not in cnode:
        M = glb.local_matrix(cnode)
        CP = CP @ M[:3, :3].T + M[:3, 3]
        CN = CN @ np.linalg.inv(M[:3, :3])
        CN /= np.linalg.norm(CN, axis=1, keepdims=True)
    # When the character's node is mirrored, or its exporter winds the triangles the other way,
    # the triangles face inward. Godot culls the back faces, so the character would be drawn
    # inside out (seen from the front, the inside of its back shows); the winding is turned to
    # agree with the normals.
    g = np.cross(CP[CI[:, 1]] - CP[CI[:, 0]], CP[CI[:, 2]] - CP[CI[:, 0]])
    if (np.einsum('ij,ij->i', g, CN[CI].sum(1)) < 0).mean() > 0.5:
        CI = CI[:, [0, 2, 1]]

    m_floor = MP[:, 1].min()
    c_floor = CP[:, 1].min()
    s = (crotch_height(MP) - m_floor) / (crotch_height(CP) - c_floor)
    CP = (CP - [(CP[:, 0].min() + CP[:, 0].max()) / 2, c_floor, np.median(CP[:, 2])]) * s \
        + [0.0, m_floor, np.median(MP[:, 2])]

    Gp = {j: G[j].copy() for j in G}

    def turn(bone, tip_now, target):
        """Turns a bone and everything under it about the bone's head, so tip_now goes toward target."""
        b = names.index(bone)
        head = Gp[b][:3, 3]
        R = rot_between(tip_now - head, target - head)
        T = np.eye(4)
        T[:3, :3] = R
        T[:3, 3] = head - R @ head
        stack = [b]
        while stack:
            i = stack.pop()
            Gp[i] = T @ Gp[i]
            stack.extend(U['nodes'][i].get('children', []))
        return float(np.degrees(np.arccos(np.clip(np.trace(R) * 0.5 - 0.5, -1, 1))))

    report = {'scale': s}
    for side, sx in (('l', 1.0), ('r', -1.0)):
        mside = MP[:, 0] * sx > 0
        cside = CP[:, 0] * sx > 0
        # in an A-pose or a T-pose the hands are the widest points
        report['arm_' + side] = turn('upperarm_' + side, MP[mside][np.argmax(MP[mside][:, 0] * sx)],
                                     CP[cside][np.argmax(CP[cside][:, 0] * sx)])
        report['leg_' + side] = turn('thigh_' + side, MP[mside & (MP[:, 1] < m_floor + 0.03)].mean(0),
                                     CP[cside & (CP[:, 1] < m_floor + 0.03)].mean(0))
    skin = np.stack([Gp[j] @ ibm[k] for k, j in enumerate(joints)])
    PP = np.einsum('vj,jab,vb->va', MW, skin, np.hstack([MP, np.ones((len(MP), 1))]))[:, :3]
    PN = np.einsum('vj,jab,vb->va', MW, skin[:, :3, :3], MN)
    PN /= np.linalg.norm(PN, axis=1, keepdims=True)

    W = np.zeros((len(CP), len(joints)))
    for c0 in range(0, len(CP), 2048):
        q = CP[c0:c0 + 2048]
        d2 = ((q[:, None, :] - PP[None, :, :]) ** 2).sum(-1)
        d2 = np.where((CN[c0:c0 + 2048] @ PN.T) > -0.3, d2, d2 + 1.0)
        nn = np.argpartition(d2, a.k, axis=1)[:, :a.k]
        w = 1.0 / (np.sqrt(np.take_along_axis(d2, nn, 1)) + 1e-3) ** 2
        W[c0:c0 + 2048] = np.einsum('vk,vkj->vj', w / w.sum(1, keepdims=True), MW[nn])
    _, grp = np.unique(np.round(CP / 1e-5).astype(np.int64), axis=0, return_inverse=True)
    grp = grp.ravel()
    ng = grp.max() + 1
    Wg = np.zeros((ng, len(joints)))
    cnt = np.zeros(ng)
    np.add.at(Wg, grp, W)
    np.add.at(cnt, grp, 1)
    Wg /= cnt[:, None]
    e = grp[np.vstack([CI[:, [0, 1]], CI[:, [1, 2]], CI[:, [2, 0]]])]
    e = np.unique(np.vstack([e, e[:, ::-1]]), axis=0)
    e = e[e[:, 0] != e[:, 1]]
    for _ in range(a.smooth):
        acc = np.zeros_like(Wg)
        deg = np.zeros(ng)
        np.add.at(acc, e[:, 0], Wg[e[:, 1]])
        np.add.at(deg, e[:, 0], 1)
        Wg = 0.5 * Wg + 0.5 * acc / np.maximum(deg, 1)[:, None]
    W = Wg[grp]
    top = np.argsort(-W, axis=1)[:, :4]
    tw = np.take_along_axis(W, top, 1)
    tw /= tw.sum(1, keepdims=True)

    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/rig_person.py'}, 'scene': 0,
           'scenes': [{'name': 'Scene', 'nodes': U['scenes'][0]['nodes']}],
           'nodes': json.loads(json.dumps(U['nodes'])), 'samplers': [{}], 'textures': [], 'materials': []}
    w = glb.Writer(out)
    mat = C['materials'][prim['material']] if 'material' in prim else {}
    pbr = mat.get('pbrMetallicRoughness', {})
    out['materials'].append(glb.write_material(w, out, C, cb, os.path.dirname(a.char), mat, a.out, a.tex))
    attrs = {
        'POSITION': w.accessor(CP.astype(np.float32), 5126, 'VEC3', 34962, True),
        'NORMAL': w.accessor(CN.astype(np.float32), 5126, 'VEC3', 34962),
        'TEXCOORD_0': w.accessor(CUV.astype(np.float32), 5126, 'VEC2', 34962),
        'JOINTS_0': w.accessor(top.astype(np.uint16), 5123, 'VEC4', 34962),
        'WEIGHTS_0': w.accessor(tw.astype(np.float32), 5126, 'VEC4', 34962),
    }
    out['meshes'] = [{'name': 'Body', 'primitives': [{'attributes': attrs, 'material': 0,
                      'indices': w.accessor(CI.astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)}]}]
    ibm_new = np.stack([np.linalg.inv(Gp[j]) for j in joints])
    out['skins'] = [{'joints': joints, 'inverseBindMatrices':
                     w.accessor(ibm_new.transpose(0, 2, 1).reshape(-1, 16).astype(np.float32), 5126, 'MAT4')}]
    out['nodes'][mesh_node] = {'name': 'Body', 'mesh': 0, 'skin': 0}
    report.update({'vertices': len(CP), 'triangles': len(CI), 'height': float(CP[:, 1].max() - m_floor),
                   'bytes': w.save(a.out)})
    bare = {k for k, j in enumerate(joints) if names[j] in ('Head', 'neck_01') or names[j].startswith(
        ('hand_', 'thumb_', 'index_', 'middle_', 'ring_', 'pinky_'))}
    if pbr.get('baseColorTexture') is not None:
        base = Image.open(io.BytesIO(glb.image_bytes(C, cb, C['textures'][pbr['baseColorTexture']['index']]['source'],
                                                     os.path.dirname(a.char))))
        report.update(paint_mask(base.convert('RGB'), CUV, CI, np.isin(top[:, 0], list(bare)),
                                 a.out[:-4] + '_mask.png', max(512, a.tex // 2)))
    report.update(face_of(CP))
    # the measures the window reads (people.gd): next to the model, as <name>.json
    keep = {k: report[k] for k in ('cloth_mean', 'skin_mean', 'nose', 'head_half_width', 'top') if k in report}
    with open(a.out[:-4] + '.json', 'w') as f:
        json.dump(keep, f, indent=1)
    print(json.dumps(report, indent=1))


def paint_mask(base, uv, tris, bare, path, size=512):
    """The recolouring mask of the base colour map: red where the clothing is (the saturated colour
    that covers most of the body), green where the bare skin is (skin-coloured texels of the faces
    and hands). The mean colours of both go in the report, for the shader that recolours them."""
    img = np.asarray(base.resize((size, size), Image.LANCZOS), np.float64) / 255.0
    mx, mn = img.max(2), img.min(2)
    v = mx
    s = np.where(mx > 0, (mx - mn) / np.maximum(mx, 1e-6), 0)
    r, g, b = img[..., 0], img[..., 1], img[..., 2]
    d = np.maximum(mx - mn, 1e-6)
    h = np.where(mx == r, ((g - b) / d) % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 60.0
    # the texels of the faces and hands, from the triangles whose vertices hang on those bones
    region = np.zeros((size, size), bool)
    px = uv * [size, size]
    for t in tris[bare[tris].all(1)]:
        p = px[t]
        x0, y0 = np.floor(p.min(0)).astype(int)
        x1, y1 = np.ceil(p.max(0)).astype(int)
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, size - 1), min(y1, size - 1)
        if x0 > x1 or y0 > y1:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = p
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12:
            continue
        w0 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
        w1 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
        inside = (w0 >= -0.02) & (w1 >= -0.02) & (1 - w0 - w1 >= -0.02)
        region[y0:y1 + 1, x0:x1 + 1] |= inside
    # the clothing: the most common hue of the strongly coloured texels of the body
    strong = (s > 0.6) & (v > 0.25) & ~region
    hist = np.histogram(h[strong], bins=36, range=(0, 360))[0]
    hue = (np.argmax(hist) + 0.5) * 10.0
    dh = np.abs((h - hue + 180) % 360 - 180)
    core = (dh < 16) & (s > 0.55) & (v > 0.2)
    cloth = (dh < 22) & (s > 0.3) & (v > 0.35)
    skin = region & ((h < 45) | (h > 340)) & (s > 0.12) & (s < 0.62) & (v > 0.3) & ~((dh < 22) & (s > 0.55))
    # the clothing grows by a texel, so the soft edges of its islands and of the reflective
    # stripes take the new colour too
    from PIL import ImageFilter
    grown = Image.fromarray((cloth * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3))
    cloth = (np.asarray(grown) > 0) & ~skin
    soft = Image.fromarray(np.dstack([cloth * 255, skin * 255, np.zeros_like(v)]).astype(np.uint8))
    soft = soft.filter(ImageFilter.GaussianBlur(0.5))
    soft.save(path, optimize=True)

    def mean(m):
        return [round(float(x), 3) for x in img[m].mean(0)] if m.any() else [0.5, 0.5, 0.5]
    return {'mask': path, 'cloth_hue': hue, 'cloth_texels': int(cloth.sum()), # the mean of the plain cloth, without its soft edges
            'cloth_mean': mean(core),
            'skin_texels': int(skin.sum()), 'skin_mean': mean(skin)}


def face_of(P):
    """Where the face is, in the rest pose: the tip of the nose (the most forward point of the head
    below the brim of a hat) and the half width of the head at that height."""
    top = P[:, 1].max()
    head = P[(P[:, 1] > top - 0.33) & (P[:, 1] < top - 0.16) & (np.abs(P[:, 0]) < 0.12)]
    nose = head[np.argmax(head[:, 2])]
    ring = P[(np.abs(P[:, 1] - nose[1]) < 0.02) & (np.abs(P[:, 0]) < 0.15)]
    return {'nose': [0.0, round(float(nose[1]), 3), round(float(nose[2]), 3)],
            'head_half_width': round(float(np.abs(ring[:, 0]).max()), 3), 'top': round(float(top), 3)}


if __name__ == '__main__':
    main()
