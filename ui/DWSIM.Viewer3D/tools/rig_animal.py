# Gives a static animal (a textured mesh standing on four legs, such as a dog or a cat made with
# Meshy) the skeleton of an animated animal of the Quaternius packs (CC0): the Shiba Inu of the
# Ultimate Animated Animal Pack, say, so that animal's animations play on it.
#
#   python -I rig_animal.py <ShibaInu.glb> <pet.glb> <out.glb> --front -x --skeleton-front +z [--height 0.28]
#                           [--head-turn auto]
#
# Both animals are turned to face +x for the work, and the pet is brought to the skeleton's
# height. The two animals differ most along the body (a long dog with its legs well in, a short one
# with its legs at the ends, and a small one with short legs under a big head), so the skeleton
# goes to the pet: each joint moves along the body, mapped by pieces (rump, trunk between the hind
# and the front feet, chest and head), up it (legs, trunk, head) and across by the boxes, keeping
# its rest orientation, so the rotations of the animations keep their meaning (the window drops
# their position tracks, but the root's, which it moves by as much as the root moved). Each vertex
# takes the bone weights of the nearest vertices of the skeleton's own mesh that face the same way,
# found through the same map the other way, smoothed over the pet's edges. <name>.json holds the
# scale to metres.
#
# If Meshy made the pet looking aside (as in the photo it came from), --head-turn turns its head
# straight first, by the degrees given or, with "auto", by as much as puts the tips of the ears
# across the body, the snout ahead. The file also gets the pet's high-visibility vest, the node "Vest": a band
# fitted round the trunk, a little out from the fur, with two reflective stripes, skinned to the
# same bones as the body so that it bends with the dog.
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


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def head_yaw(P):
    """How far the head of a pet facing +x looks aside, in degrees, as a turn of turn_head would
    undo it: the line between the tips of the ears must lie across the body, and the snout (the
    points of the head farthest out from the middle of the skull, at the height of the eyes) must
    point ahead."""
    lo, hi = P.min(0), P.max(0)
    h = hi[1] - lo[1]
    front = P[:, 0] > (lo[0] + hi[0]) / 2
    top = P[front & (P[:, 1] > lo[1] + 0.86 * h)][:, [0, 2]]
    xz = top - top.mean(0)
    along = np.linalg.svd(xz, full_matrices=False)[2][0]
    side = xz @ along
    v = top[side >= 0].mean(0) - top[side < 0].mean(0)
    ears = np.degrees(np.arctan2(v[0], v[1]))
    c = P[front & (P[:, 1] > lo[1] + 0.62 * h)].mean(0)
    band = P[front & (P[:, 1] > lo[1] + 0.58 * h) & (P[:, 1] < lo[1] + 0.74 * h)]
    r = np.hypot(band[:, 0] - c[0], band[:, 2] - c[2])
    tip = band[r >= np.percentile(r, 97)].mean(0)
    snout = np.degrees(np.arctan2(tip[0] - c[0], tip[2] - c[2]))

    def wrap(a):
        return (a + 180.0) % 360.0 - 180.0
    # a turn adds itself to these angles: the ear line must end at 0 (or 180), the snout at 90
    turns = [wrap(-ears), wrap(180.0 - ears)]
    return min(turns, key=lambda a: abs(wrap(snout + a - 90.0)))


def turn_head(P, N, deg):
    """Turns the head of a pet facing +x by deg about the vertical through the middle of its skull
    (as the turns of TURN: positive takes +x towards -z), and brings it over the chest. The neck
    blends from the chest, which stays, to the head, which turns all the way; the back and the tail,
    behind the skull, stay as they are."""
    lo, hi = P.min(0), P.max(0)
    h = hi[1] - lo[1]
    front = P[:, 0] > (lo[0] + hi[0]) / 2
    skull = P[front & (P[:, 1] > lo[1] + 0.62 * h)]
    c = skull.mean(0)
    reach = float(np.percentile(np.hypot(skull[:, 0] - c[0], skull[:, 2] - c[2]), 95))
    chest = P[front & (np.abs(P[:, 1] - (lo[1] + 0.4 * h)) < 0.03 * h)]
    zc = (chest[:, 2].min() + chest[:, 2].max()) / 2
    # the whole head turns, the snout included (it reaches farthest from the skull); only what lies
    # behind the skull, the back, stays
    w = smoothstep(lo[1] + 0.42 * h, lo[1] + 0.6 * h, P[:, 1]) * smoothstep(c[0] - reach * 1.35, c[0] - reach, P[:, 0])
    a = np.radians(deg) * w
    ca, sa = np.cos(a), np.sin(a)
    X = P.copy()
    dx, dz = P[:, 0] - c[0], P[:, 2] - c[2]
    X[:, 0] = c[0] + ca * dx + sa * dz
    X[:, 2] = c[2] - sa * dx + ca * dz + w * (zc - c[2])
    M = N.copy()
    M[:, 0] = ca * N[:, 0] + sa * N[:, 2]
    M[:, 2] = -sa * N[:, 0] + ca * N[:, 2]
    return X, M


def vest(P, lo, hi, kp, offset, n_len=16, n_round=48, cover=118.0, sector=10.0, slab=1.6, least=5):
    """A band round the trunk, between the hind and the front legs, open under the belly: rings of
    points a little out from the fur (the 90th percentile of the pet's vertices round each ring's
    middle, in sectors, smoothed), with the stripes as bands a little further out. A coarse mesh
    needs wider sectors (sector, in degrees each side), thicker rings (slab, in ring spacings) and
    fewer points in each (least). Returns the points, normals and triangles of the vest and of the
    stripes."""
    h = hi[1] - lo[1]
    span = kp[2] - kp[1]
    xs = kp[1] + np.linspace(0.06, 0.66, n_len) * span
    th = np.radians(np.linspace(-cover, cover, n_round))
    body = P[P[:, 1] > lo[1] + 0.3 * h]
    half = 0.6 * (xs[1] - xs[0])
    mids, R = [], np.zeros((n_len, n_round))
    for i, x in enumerate(xs):
        s = body[np.abs(body[:, 0] - x) < half * slab]
        y0, y1 = np.percentile(s[:, 1], [2, 98])
        z0, z1 = np.percentile(s[:, 2], [2, 98])
        mids.append([(y0 + y1) / 2, (z0 + z1) / 2])
    mids = np.array(mids)
    # the middle of each ring, smoothed along the body
    for _ in range(3):
        mids[1:-1] = 0.25 * mids[:-2] + 0.5 * mids[1:-1] + 0.25 * mids[2:]
    for i, x in enumerate(xs):
        s = body[np.abs(body[:, 0] - x) < half * slab]
        dy, dz = s[:, 1] - mids[i, 0], s[:, 2] - mids[i, 1]
        ang = np.arctan2(dz, dy)
        rad = np.hypot(dy, dz)
        for j, a in enumerate(th):
            d = np.abs((ang - a + np.pi) % (2 * np.pi) - np.pi)
            sel = rad[d < np.radians(sector)]
            R[i, j] = np.percentile(sel, 90) if len(sel) >= least else np.nan
    # fill the gaps and smooth, round and along
    for i in range(n_len):
        ok = ~np.isnan(R[i])
        R[i] = np.interp(np.arange(n_round), np.flatnonzero(ok), R[i, ok])
    for _ in range(6):
        Rp = np.pad(R, 1, mode='edge')
        R = (4 * R + Rp[:-2, 1:-1] + Rp[2:, 1:-1] + Rp[1:-1, :-2] + Rp[1:-1, 2:]) / 8
    # the long hair of the head and the neck must not lift the front of the band: no sector stands
    # out more than a little from the same sector of the middle of the trunk
    R = np.minimum(R, 1.08 * np.median(R, axis=0))
    R += offset

    def ring(i, j, extra=0.0):
        r = R[i, j] + extra
        return [xs[i], mids[i, 0] + r * np.cos(th[j]), mids[i, 1] + r * np.sin(th[j])]

    def sheet(rows, extra):
        V = np.array([ring(i, j, extra) for i in rows for j in range(n_round)])
        nr = len(rows)
        tri = []
        for a in range(nr - 1):
            for b in range(n_round - 1):
                k = a * n_round + b
                tri += [[k, k + 1, k + n_round + 1], [k, k + n_round + 1, k + n_round]]
        tri = np.array(tri)
        # the normals from the faces, turned to point out of the band
        fn = np.cross(V[tri[:, 1]] - V[tri[:, 0]], V[tri[:, 2]] - V[tri[:, 0]])
        N = np.zeros_like(V)
        for c in range(3):
            np.add.at(N, tri[:, c], fn)
        N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-12)
        mid = np.column_stack([V[:, 0], np.repeat(mids[rows, 0], n_round), np.repeat(mids[rows, 1], n_round)])
        if (N * (V - mid)).sum() < 0:
            N = -N
            tri = tri[:, ::-1]
        return V, N, tri
    band = sheet(list(range(n_len)), 0.0)
    stripes = []
    for f in (0.3, 0.7):
        i = int(round(f * (n_len - 1)))
        stripes.append(sheet([i, i + 1], 0.25 * offset))
    V = np.vstack([s[0] for s in stripes])
    N = np.vstack([s[1] for s in stripes])
    T = np.vstack([stripes[0][2], stripes[1][2] + len(stripes[0][0])])
    return band, (V, N, T)


def load_skeleton(path, front):
    """The animal of a Quaternius pack: its mesh at rest (where the bones are) turned to face +x,
    with its normals and its weights per joint (the paws, which hang on the feet of the IK chains,
    given to the lower legs), and what the rest of the work needs of the file."""
    Q, qb = glb.read(path)
    G = glb.global_matrices(Q)
    skin = Q['skins'][0]
    joints = skin['joints']
    names = [n.get('name') for n in Q['nodes']]
    ibm = glb.accessor(Q, qb, skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1).astype(np.float64)
    mesh_node = next(i for i, n in enumerate(Q['nodes']) if 'mesh' in n and 'skin' in n)
    MP, MN, MW, counts = [], [], [], []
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
        counts.append(len(pos))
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
    ts = TURN[front]
    Rs = np.array([[np.cos(ts), 0, np.sin(ts)], [0, 1, 0], [-np.sin(ts), 0, np.cos(ts)]])
    MP = MP @ Rs.T
    MN = MN @ Rs.T
    return {'Q': Q, 'qb': qb, 'G': G, 'joints': joints, 'names': names, 'col': col, 'ibm': ibm,
            'MP': MP, 'MN': MN, 'MW': MW, 'Rs': Rs, 'mesh_node': mesh_node, 'counts': counts}



def feet(P, lo, hi):
    """Where the hind and the front feet are along the body (x)."""
    low = P[P[:, 1] < lo[1] + 0.06 * (hi[1] - lo[1])]
    mid = (lo[0] + hi[0]) / 2
    return low[low[:, 0] < mid][:, 0].mean(), low[low[:, 0] >= mid][:, 0].mean()


def vest_weights(P, W, col, V):
    """The weights of the vest's points: those of the nearest points of the body, kept to the bones
    of the trunk, so that the vest stays round the body when the legs fold."""
    trunk = [col[n] for n in ('Body', 'Back', 'Torso', 'Torso2', 'Torso3') if n in col]
    WV = W
    if trunk:
        WV = np.zeros_like(W)
        WV[:, trunk] = W[:, trunk]
        lost = WV.sum(1) < 1e-6
        WV[lost, col.get('Back', trunk[0])] = 1.0
        WV /= WV.sum(1, keepdims=True)
    J = np.zeros((len(V), 4), np.int64)
    Wt = np.zeros((len(V), 4))
    for v0 in range(0, len(V), 1024):
        d2 = ((V[v0:v0 + 1024, None, :] - P[None, :, :]) ** 2).sum(-1)
        nn = np.argpartition(d2, 8, axis=1)[:, :8]
        ww = 1.0 / (np.sqrt(np.take_along_axis(d2, nn, 1)) + 1e-3)
        dense = np.einsum('vk,vkj->vj', ww / ww.sum(1, keepdims=True), WV[nn])
        tj = np.argsort(-dense, axis=1)[:, :4]
        J[v0:v0 + 1024] = tj
        Wt[v0:v0 + 1024] = np.take_along_axis(dense, tj, 1)
    Wt /= Wt.sum(1, keepdims=True)
    return J, Wt


VEST_MATERIALS = [
    {'name': 'Vest', 'doubleSided': True, 'pbrMetallicRoughness': {
        'baseColorFactor': [1.0, 0.36, 0.02, 1.0], 'metallicFactor': 0.0, 'roughnessFactor': 0.75}},
    {'name': 'Reflective', 'doubleSided': True, 'pbrMetallicRoughness': {
        'baseColorFactor': [0.82, 0.84, 0.86, 1.0], 'metallicFactor': 0.6, 'roughnessFactor': 0.3}}]


def neck_place(G, joints, col, Rs):
    """Where the collar goes: on the neck, a third of the way from its base to the joint of the head."""
    if 'Neck1' not in col or 'Head' not in col:
        return None
    n0 = Rs @ G[joints[col['Neck1']]][:3, 3]
    n1 = Rs @ G[joints[col['Head']]][:3, 3]
    return (n0 + (n1 - n0) / 3).tolist()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('skeleton')
    ap.add_argument('pet')
    ap.add_argument('out')
    ap.add_argument('--front', choices=sorted(TURN), required=True, help='where the pet faces')
    ap.add_argument('--skeleton-front', choices=sorted(TURN), default='+x', help='where the animal of the skeleton faces')
    ap.add_argument('--height', type=float, help='the height of the pet in metres, ears included')
    ap.add_argument('--head-turn', default='0', help='degrees to turn the head straight, or auto')
    ap.add_argument('--tex', type=int, default=1024)
    ap.add_argument('--k', type=int, default=6)
    ap.add_argument('--smooth', type=int, default=4)
    a = ap.parse_args()

    S = load_skeleton(a.skeleton, a.skeleton_front)
    Q, qb, G, joints, names, col = S['Q'], S['qb'], S['G'], S['joints'], S['names'], S['col']
    MP, MN, MW, Rs, mesh_node = S['MP'], S['MN'], S['MW'], S['Rs'], S['mesh_node']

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
    head_turn = head_yaw(CP) if a.head_turn == 'auto' else float(a.head_turn)
    if head_turn:
        CP, CN = turn_head(CP, CN, head_turn)
    # the pet at the skeleton's height, standing where the skeleton's mesh stands
    plo, phi = CP.min(0), CP.max(0)
    qlo, qhi = MP.min(0), MP.max(0)
    s0 = (qhi[1] - qlo[1]) / (phi[1] - plo[1])
    CP = (CP - [(plo[0] + phi[0]) / 2, plo[1], (plo[2] + phi[2]) / 2]) * s0         + [(qlo[0] + qhi[0]) / 2, qlo[1], (qlo[2] + qhi[2]) / 2]
    plo, phi = CP.min(0), CP.max(0)

    def levels(P, lo, hi, k):
        """The heights of the ground, the belly, the back and the top (the ears), the belly and the
        back measured midway between the hind and the front feet."""
        xm = (k[1] + k[2]) / 2
        sl = P[np.abs(P[:, 0] - xm) < 0.08 * (k[2] - k[1])]
        return [lo[1], float(np.percentile(sl[:, 1], 2)), float(np.percentile(sl[:, 1], 98)), hi[1]]

    def pieces(x, xp, fp):
        """Linear by pieces through the points, and straight on past the ends."""
        y = np.interp(x, xp, fp)
        lo_s = (fp[1] - fp[0]) / (xp[1] - xp[0])
        hi_s = (fp[-1] - fp[-2]) / (xp[-1] - xp[-2])
        return np.where(x < xp[0], fp[0] + (x - xp[0]) * lo_s, np.where(x > xp[-1], fp[-1] + (x - xp[-1]) * hi_s, y))
    # the two animals differ most along the body (where the legs are) and up it (a small dog has
    # short legs under a big head): map both by pieces, along the rump, the trunk between the feet,
    # and the chest and head, and up the legs, the trunk and the head, each onto its own; across, by
    # the boxes
    kp = [plo[0], *feet(CP, plo, phi), phi[0]]
    kq = [qlo[0], *feet(MP, qlo, qhi), qhi[0]]
    hp = levels(CP, plo, phi, kp)
    hq = levels(MP, qlo, qhi, kq)

    def to_q(P):
        X = P.copy()
        X[:, 0] = pieces(P[:, 0], kp, kq)
        X[:, 1] = pieces(P[:, 1], hp, hq)
        X[:, 2] = (P[:, 2] - plo[2]) / (phi[2] - plo[2]) * (qhi[2] - qlo[2]) + qlo[2]
        return X

    def to_pet(q):
        return np.array([pieces(q[0], kq, kp), pieces(q[1], hq, hp),
                         (q[2] - qlo[2]) / (qhi[2] - qlo[2]) * (phi[2] - plo[2]) + plo[2]])
    CQ = to_q(CP)

    W = np.zeros((len(CP), len(joints)))
    for c0 in range(0, len(CP), 2048):
        q = CQ[c0:c0 + 2048]
        d2 = ((q[:, None, :] - MP[None, :, :]) ** 2).sum(-1)
        d2 = np.where((CN[c0:c0 + 2048] @ MN.T) > -0.2, d2, d2 * 4.0 + 1.0)
        nn = np.argpartition(d2, a.k, axis=1)[:, :a.k]
        w = 1.0 / (np.sqrt(np.take_along_axis(d2, nn, 1)) + 1e-3) ** 2
        W[c0:c0 + 2048] = np.einsum('vk,vkj->vj', w / w.sum(1, keepdims=True), MW[nn])
    # the rump under the root of the tail hangs on the hips, not on the tail (the tail of the
    # skeleton's animal lies over its rump, a small dog's stands up from it)
    if 'Tail1' in col and 'Back' in col:
        ty = to_pet(Rs @ G[joints[col['Tail1']]][:3, 3])[1]
        hh = phi[1] - plo[1]
        keep = smoothstep(ty - 0.08 * hh, ty - 0.02 * hh, CP[:, 1])
        tails = [k for nm, k in col.items() if nm.startswith('Tail')]
        moved = W[:, tails] * (1 - keep)[:, None]
        W[:, tails] -= moved
        W[:, col['Back']] += moved.sum(1)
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
    # a small dog's front leg is arm nearly down to the ground, with a short paw at the tip: the
    # lower bone of the front leg starts at the wrist, low over the ground ("wrist" of the legs
    # below the belly), and all of the leg above it hangs on the upper bone
    # The same holds for the hind leg, whose hock (the heel) goes inside the leg, a little higher
    # than the wrist, so that the shin is not longer than the dog's own.
    wrists = {}
    for front, share in ((True, 0.18), (False, 0.28)):
        wrist_y = hp[0] + share * (hp[1] - hp[0])
        band = 0.25 * (wrist_y - hp[0])
        for s in ('L', 'R'):
            names_ = ('FrontUpperLeg.', 'FrontLowerLeg.') if front else ('BackUpperLeg.', 'BackLowerLeg.')
            up, low = col.get(names_[0] + s), col.get(names_[1] + s)
            if up is None or low is None:
                continue
            both = W[:, up] + W[:, low]
            paw = 1.0 - smoothstep(wrist_y - band, wrist_y + band, CP[:, 1])
            W[:, low] = both * paw
            W[:, up] = both * (1.0 - paw)
            ring = (both > 0.5) & (np.abs(CP[:, 1] - wrist_y) < 2 * band)
            if ring.any():
                wrists[joints[low]] = np.array([CP[ring, 0].mean(), wrist_y, CP[ring, 2].mean()])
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
    out['meshes'] = [{'name': 'Pet', 'primitives': [{'attributes': attrs, 'material': 0,
                      'indices': w.accessor(CI.astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)}]}]
    # the vest, a little out from the fur, with the weights of the nearest vertices of the body
    (VV, VN, VT), (SV, SN, ST) = vest(CP, plo, phi, kp, 0.03 * (phi[1] - plo[1]))
    out['materials'] += json.loads(json.dumps(VEST_MATERIALS))

    prims = []
    for V, Nv, T, m in ((VV, VN, VT, 1), (SV, SN, ST, 2)):
        J, Wt = vest_weights(CP, W, col, V)
        prims.append({'attributes': {
            'POSITION': w.accessor((V @ Rs).astype(np.float32), 5126, 'VEC3', 34962, True),
            'NORMAL': w.accessor((Nv @ Rs).astype(np.float32), 5126, 'VEC3', 34962),
            'JOINTS_0': w.accessor(J.astype(np.uint16), 5123, 'VEC4', 34962),
            'WEIGHTS_0': w.accessor(Wt.astype(np.float32), 5126, 'VEC4', 34962)},
            'material': m, 'indices': w.accessor(T.astype(np.uint32).reshape(-1), 5125, 'SCALAR', 34963)})
    out['meshes'].append({'name': 'Vest', 'primitives': prims})
    # the skeleton goes to the pet: each joint moves along the body to the pet's anatomy, keeping its
    # rest orientation, so the rotations of the animations still mean the same; its node gets the
    # new translation, and each bone binds with the inverse of its new rest transform
    Gn = {i: m.copy() for i, m in G.items()}
    for j in joints:
        Gn[j][:3, 3] = Rs.T @ to_pet(Rs @ G[j][:3, 3])
    for j, at in wrists.items():
        Gn[j][:3, 3] = Rs.T @ at
    parent = {c: i for i, n in enumerate(Q['nodes']) for c in n.get('children', [])}
    for j in joints:
        L = np.linalg.inv(Gn[parent[j]]) @ Gn[j] if j in parent else Gn[j]
        out['nodes'][j]['translation'] = L[:3, 3].tolist()
        out['nodes'][j].pop('matrix', None)
    rest_ibm = np.stack([np.linalg.inv(Gn[j]) for j in joints])
    out['skins'] = [{'joints': joints, 'inverseBindMatrices': w.accessor(
        rest_ibm.transpose(0, 2, 1).reshape(-1, 16).astype(np.float32), 5126, 'MAT4')}]
    node = {k: v for k, v in out['nodes'][mesh_node].items() if k not in ('matrix', 'translation', 'rotation', 'scale')}
    # not "Body": that is the name of the root bone, and Godot would rename the bone
    node.update({'name': 'Pet', 'mesh': 0, 'skin': 0})
    out['nodes'][mesh_node] = node
    out['nodes'].append({'name': 'Vest', 'mesh': 1, 'skin': 0})
    holder = next((i for i, n in enumerate(out['nodes']) if mesh_node in n.get('children', [])), None)
    if holder is None:
        out['scenes'][0]['nodes'].append(len(out['nodes']) - 1)
    else:
        out['nodes'][holder]['children'].append(len(out['nodes']) - 1)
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
    # the collar: on the neck, a third of the way from its base to the joint of the head (the
    # joints, after the map, are where the pet's own neck is; its hair hides the throat)
    neck_at = neck_place(Gn, joints, col, Rs) if named else None
    head = part(['Head'] if named else ['Bone_003'])
    neck = part(['Neck1', 'Neck2', 'Neck3'] if named else ['Bone_002'])
    if neck_at is None:
        neck_at = np.median(neck, 0).tolist()
    trunk = part(['Body', 'Back', 'Torso', 'Torso2', 'Torso3'] if named else ['Bone', 'Bone_001'])
    info = {'scale': [round(float(s), 6)] * 3, 'skeleton_front': a.skeleton_front, 'feet_pet': [round(float(x), 4) for x in kp[1:3]],
            'feet_skeleton': [round(float(x), 4) for x in kq[1:3]],
            'head_top': head_top(CP, kp, plo, phi),
            'head_front': float(head[:, 0].max()),
            'neck': neck_at,
            'trunk_mid': [float((trunk[:, 0].min() + trunk[:, 0].max()) / 2), float(np.median(trunk[:, 1])), float(np.median(trunk[:, 2]))],
            'trunk_half': [float((trunk[:, 0].max() - trunk[:, 0].min()) / 2), float((trunk[:, 1].max() - trunk[:, 1].min()) / 2),
                           float((trunk[:, 2].max() - trunk[:, 2].min()) / 2)]}
    with open(a.out[:-4] + '.json', 'w') as f:
        json.dump(info, f, indent=1)
    print(json.dumps({'vertices': len(CP), 'triangles': len(CI), 'scale': info['scale'], 'head_turn': round(float(head_turn), 1),
                      'feet': [info['feet_pet'], info['feet_skeleton']], 'bytes': size}))


if __name__ == '__main__':
    main()
