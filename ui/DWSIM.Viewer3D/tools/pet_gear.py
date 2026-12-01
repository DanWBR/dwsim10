# Readies an animal of the Quaternius packs (CC0) as it comes, with its own mesh, weights and
# animations, to be the plant's mascot: it gets the high-visibility vest (the node "Vest", a band
# round the trunk skinned to the bones of the trunk, as tools/rig_animal.py gives a rigged pet) and
# <name>.json with the scale to metres and where the hard hat and the collar go. The paws, which
# hang on the feet of the IK chains, are given to the lower legs, so that they follow the legs when
# the window makes the dog sit or lie down. The pack's animals are low-poly and flat-shaded:
# --subdivide rounds the body by steps of Loop subdivision (the eyes stay as they are), carrying
# the weights along, and the body gets smooth normals.
#
#   python -I pet_gear.py <ShibaInu.glb> <out.glb> --front +z --height 0.45 [--subdivide 1]
import argparse
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402
from rig_animal import TURN, VEST_MATERIALS, feet, head_top, load_skeleton, neck_place, vest, vest_weights  # noqa: E402


def loop_step(P, T, W):
    """One step of Loop subdivision: P points, T triangles, W the weights per point (each new
    point on an edge takes the mean of the weights at its ends). Each triangle becomes four, in
    order: the three at the corners, then the middle one."""
    n = len(P)
    e = np.sort(np.vstack([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), axis=1)
    opp = np.concatenate([T[:, 2], T[:, 0], T[:, 1]])
    keys, inv, count = np.unique(e, axis=0, return_inverse=True, return_counts=True)
    inv = inv.ravel()
    a, b = keys[:, 0], keys[:, 1]
    far = np.zeros((len(keys), 3))
    np.add.at(far, inv, P[opp])
    inner = count == 2
    EP = np.where(inner[:, None], 0.375 * (P[a] + P[b]) + 0.125 * far, 0.5 * (P[a] + P[b]))
    EW = 0.5 * (W[a] + W[b])
    near = np.zeros((n, 3))
    deg = np.zeros(n)
    np.add.at(near, a, P[b])
    np.add.at(near, b, P[a])
    np.add.at(deg, a, 1)
    np.add.at(deg, b, 1)
    edge = np.zeros(n, bool)
    edge[a[~inner]] = True
    edge[b[~inner]] = True
    beta = np.where(deg > 3, 3.0 / (8.0 * np.maximum(deg, 1)), 3.0 / 16.0)
    VP = np.where((edge | (deg == 0))[:, None], P, (1 - deg * beta)[:, None] * P + beta[:, None] * near)
    m = inv.reshape(3, -1).T + n
    t0, t1, t2 = T[:, 0], T[:, 1], T[:, 2]
    e01, e12, e20 = m[:, 0], m[:, 1], m[:, 2]
    NT = np.vstack([np.column_stack([t0, e01, e20]), np.column_stack([t1, e12, e01]),
                    np.column_stack([t2, e20, e12]), np.column_stack([e01, e12, e20])])
    return np.vstack([VP, EP]), NT, np.vstack([W, EW])


def smooth_normals(P, T):
    fn = np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]])
    N = np.zeros_like(P)
    for c in range(3):
        np.add.at(N, T[:, c], fn)
    return N / np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-12)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('animal')
    ap.add_argument('out')
    ap.add_argument('--front', choices=sorted(TURN), required=True, help='where the animal faces')
    ap.add_argument('--height', type=float, required=True, help='its height in metres, ears included')
    ap.add_argument('--subdivide', type=int, default=1, help='steps of Loop subdivision of the body')
    a = ap.parse_args()
    S = load_skeleton(a.animal, a.front)
    Q, qb, G, joints, col, ibm = S['Q'], S['qb'], S['G'], S['joints'], S['col'], S['ibm']
    MP, MW, Rs, mesh_node = S['MP'], S['MW'], S['Rs'], S['mesh_node']
    lo, hi = MP.min(0), MP.max(0)
    kp = [lo[0], *feet(MP, lo, hi), hi[0]]

    out = json.loads(json.dumps(Q))
    w = glb.Writer(out)
    w.blob = bytearray(qb)
    # the body: its parts welded where they meet, subdivided and given smooth normals, each part
    # (material) a primitive again; the eyes stay as they are. The weights have the paws on the
    # lower legs.
    mesh = out['meshes'][Q['nodes'][mesh_node]['mesh']]
    prims = mesh['primitives']
    keep, Ps, Ts, Ws, mats = [], [], [], [], []
    start = 0
    base = 0
    for p, n in zip(prims, S['counts']):
        dense = MW[start:start + n]
        start += n
        name = out['materials'][p['material']].get('name', '') if 'material' in p else ''
        if name.startswith('Eyes') or a.subdivide <= 0:
            top = np.argsort(-dense, axis=1)[:, :4]
            tw = np.take_along_axis(dense, top, 1)
            tw /= np.maximum(tw.sum(1, keepdims=True), 1e-9)
            p['attributes']['JOINTS_0'] = w.accessor(top.astype(np.uint16), 5123, 'VEC4', 34962)
            p['attributes']['WEIGHTS_0'] = w.accessor(tw.astype(np.float32), 5126, 'VEC4', 34962)
            keep.append(p)
            continue
        pos = glb.accessor(Q, qb, p['attributes']['POSITION']).astype(np.float64)
        tri = glb.accessor(Q, qb, p['indices']).reshape(-1, 3).astype(np.int64)
        Ps.append(pos)
        Ws.append(dense)
        Ts.append(tri + base)
        mats += [p.get('material', 0)] * len(tri)
        base += len(pos)
    body = []
    if Ps:
        P, W = np.vstack(Ps), np.vstack(Ws)
        T, mat = np.vstack(Ts), np.array(mats)
        _, first, weld = np.unique(np.round(P / 1e-5).astype(np.int64), axis=0, return_index=True, return_inverse=True)
        P, W, T = P[first], W[first], weld.ravel()[T]
        for _ in range(a.subdivide):
            P, T, W = loop_step(P, T, W)
            mat = np.tile(mat, 4)
        N = smooth_normals(P, T)
        top = np.argsort(-W, axis=1)[:, :4]
        tw = np.take_along_axis(W, top, 1)
        tw /= np.maximum(tw.sum(1, keepdims=True), 1e-9)
        attrs = {'POSITION': w.accessor(P.astype(np.float32), 5126, 'VEC3', 34962, True),
                 'NORMAL': w.accessor(N.astype(np.float32), 5126, 'VEC3', 34962),
                 'JOINTS_0': w.accessor(top.astype(np.uint16), 5123, 'VEC4', 34962),
                 'WEIGHTS_0': w.accessor(tw.astype(np.float32), 5126, 'VEC4', 34962)}
        for m in np.unique(mat):
            body.append({'attributes': dict(attrs), 'material': int(m),
                         'indices': w.accessor(T[mat == m].astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)})
    mesh['primitives'] = body + keep
    # the vest fits the body as it now is (the subdivision draws the surface in a little)
    k = col.get('Back', 0)
    to_rest = G[joints[k]] @ ibm[k]
    VP, VW = MP, MW
    if Ps:
        VP = ((to_rest[:3, :3] @ P.T).T + to_rest[:3, 3]) @ Rs.T
        VW = W
    # the vest, in the frame the body is bound in (the bind of the hips: the same for every bone
    # at rest)
    # the pack's animals are low-poly: wide sectors and thick rings find their surface
    (VV, VN, VT), (SV, SN, ST) = vest(VP, lo, hi, kp, 0.03 * (hi[1] - lo[1]), sector=25.0, slab=3.0, least=2)
    bind = np.linalg.inv(to_rest)
    m0 = len(out['materials'])
    out['materials'] += json.loads(json.dumps(VEST_MATERIALS))
    prims = []
    for V, Nv, T, m in ((VV, VN, VT, m0), (SV, SN, ST, m0 + 1)):
        J, Wt = vest_weights(VP, VW, col, V)
        Vg = V @ Rs
        Vb = (bind[:3, :3] @ Vg.T).T + bind[:3, 3]
        Nb = (bind[:3, :3] @ (Nv @ Rs).T).T
        Nb /= np.maximum(np.linalg.norm(Nb, axis=1, keepdims=True), 1e-9)
        prims.append({'attributes': {
            'POSITION': w.accessor(Vb.astype(np.float32), 5126, 'VEC3', 34962, True),
            'NORMAL': w.accessor(Nb.astype(np.float32), 5126, 'VEC3', 34962),
            'JOINTS_0': w.accessor(J.astype(np.uint16), 5123, 'VEC4', 34962),
            'WEIGHTS_0': w.accessor(Wt.astype(np.float32), 5126, 'VEC4', 34962)},
            'material': m, 'indices': w.accessor(T.astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)})
    out['meshes'].append({'name': 'Vest', 'primitives': prims})
    out['nodes'].append({'name': 'Vest', 'mesh': len(out['meshes']) - 1, 'skin': Q['nodes'][mesh_node]['skin']})
    holder = next((i for i, n in enumerate(out['nodes']) if mesh_node in n.get('children', [])), None)
    if holder is None:
        out['scenes'][0]['nodes'].append(len(out['nodes']) - 1)
    else:
        out['nodes'][holder]['children'].append(len(out['nodes']) - 1)
    size = w.save(a.out)
    # where the gear goes, in the animal's units with it facing +x (see tools/rig_animal.py)
    neck = neck_place(G, joints, col, Rs)
    info = {'scale': [round(a.height / float(hi[1] - lo[1]), 6)] * 3, 'skeleton_front': a.front,
            'head_top': head_top(MP, kp, lo, hi), 'neck': neck if neck is not None else MP.mean(0).tolist()}
    with open(a.out[:-4] + '.json', 'w') as f:
        json.dump(info, f, indent=1)
    print(json.dumps({'vertices': len(MP), 'triangles': sum(out['accessors'][p['indices']]['count'] // 3 for p in mesh['primitives']),
                      'scale': info['scale'], 'bytes': size}))


if __name__ == '__main__':
    main()
