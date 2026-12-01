# Gives a static animal (a textured mesh standing on four legs, such as a dog or a cat made with
# Meshy) the skeleton of an animated animal of the Quaternius packs (CC0): the Shiba Inu of the
# Ultimate Animated Animal Pack, say, so that animal's animations play on it.
#
#   python -I rig_animal.py <ShibaInu.glb> <pet.glb> <out.glb> --front -x --skeleton-front +z [--height 0.28]
#
# Both animals are turned to face +x for the work, and the pet is brought to the skeleton's
# height. The two animals differ most along the body (a long dog with its legs well in, a short one
# with its legs at the ends), so the skeleton goes to the pet: each joint slides along the body,
# mapped by pieces (rump, trunk between the hind and the front feet, chest and head) and across by
# the boxes, keeping its rest orientation, so the rotations of the animations keep their meaning
# (the window drops their position tracks, but the root's). Each vertex takes the bone weights of
# the nearest vertices of the skeleton's own mesh that face the same way, found through the same map
# the other way, smoothed over the pet's edges. <name>.json holds the scale to metres.
import argparse
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402

TURN = {'+x': 0.0, '-x': np.pi, '+z': np.pi / 2, '-z': -np.pi / 2}


def head_top(P, kp, lo, hi):
    """Where a hat sits: over the middle of the head (the high part of the body ahead of the hind
    feet, in front of the trunk), a little below the highest points, which are the tips of the ears."""
    h = hi[1] - lo[1]
    top = P[(P[:, 1] > lo[1] + 0.62 * h) & (P[:, 0] > kp[1] + 0.5 * (kp[2] - kp[1]))]
    if len(top) == 0:
        top = P[P[:, 1] > lo[1] + 0.8 * h]
    return [float(np.median(top[:, 0])), float(np.percentile(top[:, 1], 90)), float(np.median(top[:, 2]))]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('skeleton')
    ap.add_argument('pet')
    ap.add_argument('out')
    ap.add_argument('--front', choices=sorted(TURN), required=True, help='where the pet faces')
    ap.add_argument('--skeleton-front', choices=sorted(TURN), default='+x', help='where the animal of the skeleton faces')
    ap.add_argument('--height', type=float, help='the height of the pet in metres, ears included')
    ap.add_argument('--tex', type=int, default=1024)
    ap.add_argument('--k', type=int, default=6)
    ap.add_argument('--smooth', type=int, default=4)
    a = ap.parse_args()

    Q, qb = glb.read(a.skeleton)
    G = glb.global_matrices(Q)
    skin = Q['skins'][0]
    joints = skin['joints']
    names = [n.get('name') for n in Q['nodes']]
    ibm = glb.accessor(Q, qb, skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1).astype(np.float64)
    mesh_node = next(i for i, n in enumerate(Q['nodes']) if 'mesh' in n and 'skin' in n)
    MP, MN, MW = [], [], []
    for p in Q['meshes'][Q['nodes'][mesh_node]['mesh']]['primitives']:
        pos = glb.accessor(Q, qb, p['attributes']['POSITION']).astype(np.float64)
        nor = glb.accessor(Q, qb, p['attributes']['NORMAL']).astype(np.float64)
        jj = glb.accessor(Q, qb, p['attributes']['JOINTS_0']).astype(np.int64)
        ww = glb.accessor(Q, qb, p['attributes']['WEIGHTS_0']).astype(np.float64)
        dense = np.zeros((len(pos), len(joints)))
        for c in range(4):
            np.add.at(dense, (np.arange(len(pos)), jj[:, c]), ww[:, c])
        dense /= np.maximum(dense.sum(1, keepdims=True), 1e-9)
        # the mesh at rest, where the bones are (the skin's own placement)
        M = np.stack([G[j] @ ibm[k] for k, j in enumerate(joints)])
        rest = np.einsum('vj,jab,vb->va', dense, M, np.hstack([pos, np.ones((len(pos), 1))]))[:, :3]
        rn = np.einsum('vj,jab,vb->va', dense, M[:, :3, :3], nor)
        rn /= np.maximum(np.linalg.norm(rn, axis=1, keepdims=True), 1e-9)
        MP.append(rest)
        MN.append(rn)
        MW.append(dense)
    MP, MN, MW = np.vstack(MP), np.vstack(MN), np.vstack(MW)
    # the paws of the Ultimate pack hang on the feet of the IK chains (FF, FFB), outside the body's
    # tree: their weight goes to the lower leg of the same leg, so the paws follow the legs in any pose
    col = {names[j]: k for k, j in enumerate(joints)}
    for k, j in enumerate(joints):
        nm = names[j]
        if nm.startswith(('IK', 'FF', 'Pole')):
            side = nm.rsplit('.', 1)[-1] if '.' in nm else ''
            to = ('BackLowerLeg.' if nm.startswith(('FFB', 'IKBack', 'PoleTargetBack')) else 'FrontLowerLeg.') + side
            if to in col:
                MW[:, col[to]] += MW[:, k]
            MW[:, k] = 0.0
    MW /= np.maximum(MW.sum(1, keepdims=True), 1e-9)
    # the work is done with both animals facing +x; Rs turns the skeleton's frame to that one
    ts = TURN[a.skeleton_front]
    Rs = np.array([[np.cos(ts), 0, np.sin(ts)], [0, 1, 0], [-np.sin(ts), 0, np.cos(ts)]])
    MP = MP @ Rs.T
    MN = MN @ Rs.T

    C, cb = glb.read(a.pet)
    prim = C['meshes'][0]['primitives'][0]
    CP = glb.accessor(C, cb, prim['attributes']['POSITION']).astype(np.float64)
    CN = glb.accessor(C, cb, prim['attributes']['NORMAL']).astype(np.float64)
    CUV = glb.accessor(C, cb, prim['attributes']['TEXCOORD_0']).astype(np.float64)
    CI = glb.accessor(C, cb, prim['indices']).reshape(-1, 3).astype(np.int64)
    t = TURN[a.front]
    R = np.array([[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]])
    CP = CP @ R.T
    CN = CN @ R.T
    # the pet at the skeleton's height, standing where the skeleton's mesh stands
    plo, phi = CP.min(0), CP.max(0)
    qlo, qhi = MP.min(0), MP.max(0)
    s0 = (qhi[1] - qlo[1]) / (phi[1] - plo[1])
    CP = (CP - [(plo[0] + phi[0]) / 2, plo[1], (plo[2] + phi[2]) / 2]) * s0         + [(qlo[0] + qhi[0]) / 2, qlo[1], (qlo[2] + qhi[2]) / 2]
    plo, phi = CP.min(0), CP.max(0)

    def feet(P, lo, hi):
        """Where the hind and the front feet are along the body (x)."""
        low = P[P[:, 1] < lo[1] + 0.06 * (hi[1] - lo[1])]
        mid = (lo[0] + hi[0]) / 2
        return low[low[:, 0] < mid][:, 0].mean(), low[low[:, 0] >= mid][:, 0].mean()
    # along the body the two animals differ most (where the legs are): map it by pieces, the rump,
    # the trunk between the feet and the chest and head, each onto its own; across, by the boxes
    kp = [plo[0], *feet(CP, plo, phi), phi[0]]
    kq = [qlo[0], *feet(MP, qlo, qhi), qhi[0]]

    def to_q(P):
        X = P.copy()
        X[:, 0] = np.interp(P[:, 0], kp, kq)
        X[:, 2] = (P[:, 2] - plo[2]) / (phi[2] - plo[2]) * (qhi[2] - qlo[2]) + qlo[2]
        return X

    def to_pet(q):
        return np.array([np.interp(q[0], kq, kp), q[1], (q[2] - qlo[2]) / (qhi[2] - qlo[2]) * (phi[2] - plo[2]) + plo[2]])
    CQ = to_q(CP)

    W = np.zeros((len(CP), len(joints)))
    for c0 in range(0, len(CP), 2048):
        q = CQ[c0:c0 + 2048]
        d2 = ((q[:, None, :] - MP[None, :, :]) ** 2).sum(-1)
        d2 = np.where((CN[c0:c0 + 2048] @ MN.T) > -0.2, d2, d2 * 4.0 + 1.0)
        nn = np.argpartition(d2, a.k, axis=1)[:, :a.k]
        w = 1.0 / (np.sqrt(np.take_along_axis(d2, nn, 1)) + 1e-3) ** 2
        W[c0:c0 + 2048] = np.einsum('vk,vkj->vj', w / w.sum(1, keepdims=True), MW[nn])
    _, grp = np.unique(np.round(CP / 1e-4).astype(np.int64), axis=0, return_inverse=True)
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

    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/rig_animal.py'}, 'scene': 0,
           'scenes': [{'name': 'Scene', 'nodes': Q['scenes'][0]['nodes']}],
           'nodes': json.loads(json.dumps(Q['nodes'])), 'samplers': [{}], 'textures': [], 'materials': []}
    w = glb.Writer(out)
    mat = C['materials'][prim['material']] if 'material' in prim else {}
    out['materials'].append(glb.write_material(w, out, C, cb, os.path.dirname(a.pet), mat, a.out, a.tex))
    # the mesh back in the skeleton's frame
    attrs = {
        'POSITION': w.accessor((CP @ Rs).astype(np.float32), 5126, 'VEC3', 34962, True),
        'NORMAL': w.accessor((CN @ Rs).astype(np.float32), 5126, 'VEC3', 34962),
        'TEXCOORD_0': w.accessor(CUV.astype(np.float32), 5126, 'VEC2', 34962),
        'JOINTS_0': w.accessor(top.astype(np.uint16), 5123, 'VEC4', 34962),
        'WEIGHTS_0': w.accessor(tw.astype(np.float32), 5126, 'VEC4', 34962),
    }
    out['meshes'] = [{'name': 'Body', 'primitives': [{'attributes': attrs, 'material': 0,
                      'indices': w.accessor(CI.astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)}]}]
    # the skeleton goes to the pet: each joint moves along the body to the pet's anatomy, keeping its
    # rest orientation, so the rotations of the animations still mean the same; its node gets the
    # new translation, and each bone binds with the inverse of its new rest transform
    Gn = {i: m.copy() for i, m in G.items()}
    for j in joints:
        Gn[j][:3, 3] = Rs.T @ to_pet(Rs @ G[j][:3, 3])
    parent = {c: i for i, n in enumerate(Q['nodes']) for c in n.get('children', [])}
    for j in joints:
        L = np.linalg.inv(Gn[parent[j]]) @ Gn[j] if j in parent else Gn[j]
        out['nodes'][j]['translation'] = L[:3, 3].tolist()
        out['nodes'][j].pop('matrix', None)
    rest_ibm = np.stack([np.linalg.inv(Gn[j]) for j in joints])
    out['skins'] = [{'joints': joints, 'inverseBindMatrices': w.accessor(
        rest_ibm.transpose(0, 2, 1).reshape(-1, 16).astype(np.float32), 5126, 'MAT4')}]
    node = {k: v for k, v in out['nodes'][mesh_node].items() if k not in ('matrix', 'translation', 'rotation', 'scale')}
    node.update({'name': 'Body', 'mesh': 0, 'skin': 0})
    out['nodes'][mesh_node] = node
    size = w.save(a.out)
    # the scale to metres (the pet keeps its own proportions)
    s = (a.height / (phi[1] - plo[1])) if a.height else 1.0
    # where the gear goes, in the pet's units with the pet facing +x ("skeleton_front" says how that
    # frame turns to the skeleton's): the top and the front of the head, the neck, and the trunk
    # (its middle, half width and top), from the vertices that
    # hang mostly on those bones
    by = {names[joints[k]]: k for k in range(len(joints))}
    main_bone = top[:, 0]

    def part(bones):
        sel = np.isin(main_bone, [by[b] for b in bones if b in by])
        return CP[sel] if sel.any() else CP
    named = 'Head' in by
    head = part(['Head'] if named else ['Bone_003'])
    neck = part(['Neck1', 'Neck2', 'Neck3'] if named else ['Bone_002'])
    trunk = part(['Body', 'Back', 'Torso', 'Torso2', 'Torso3'] if named else ['Bone', 'Bone_001'])
    info = {'scale': [round(float(s), 6)] * 3, 'skeleton_front': a.skeleton_front, 'feet_pet': [round(float(x), 4) for x in kp[1:3]],
            'feet_skeleton': [round(float(x), 4) for x in kq[1:3]],
            'head_top': head_top(CP, kp, plo, phi),
            'head_front': float(head[:, 0].max()),
            'neck': np.median(neck, 0).tolist(),
            'trunk_mid': [float((trunk[:, 0].min() + trunk[:, 0].max()) / 2), float(np.median(trunk[:, 1])), float(np.median(trunk[:, 2]))],
            'trunk_half': [float((trunk[:, 0].max() - trunk[:, 0].min()) / 2), float((trunk[:, 1].max() - trunk[:, 1].min()) / 2),
                           float((trunk[:, 2].max() - trunk[:, 2].min()) / 2)]}
    # the vest: round the trunk, from a slice between the feet nearer the hind ones (the head of a
    # small dog sits over its chest), above the legs: middle x, y, z, half height, half width, length
    span = kp[2] - kp[1]
    xc = kp[1] + 0.4 * span
    slab = CP[(np.abs(CP[:, 0] - xc) < 0.1 * span) & (CP[:, 1] > plo[1] + 0.25 * (phi[1] - plo[1]))]
    y0, y1 = np.percentile(slab[:, 1], [2, 98])
    z0, z1 = np.percentile(slab[:, 2], [2, 98])
    info['vest'] = [float(xc), float((y0 + y1) / 2), float((z0 + z1) / 2), float((y1 - y0) / 2), float((z1 - z0) / 2),
                    float(0.55 * span)]
    with open(a.out[:-4] + '.json', 'w') as f:
        json.dump(info, f, indent=1)
    print(json.dumps({'vertices': len(CP), 'triangles': len(CI), 'scale': info['scale'],
                      'feet': [info['feet_pet'], info['feet_skeleton']], 'bytes': size}))


if __name__ == '__main__':
    main()
