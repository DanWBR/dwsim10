# Makes the glb of a realistic object from the arrays of tools/simplify.gd and the material of the
# original model: the object turned so that its front faces +z (the way the Kenney vehicles face),
# standing on y = 0, centred, scaled to its real length in metres, with its textures scaled down
# and saved as JPEG files next to it (<name>_color.jpg, _mr.jpg, _normal.jpg), or inside it.
#
#   python -I pack_model.py <original.glb> <simplified.bin> <out.glb> --front -x --length 6.5
#          [--width 2.5] [--height 3.2] [--tex 1024] [--embed]
#
# --front is the axis of the original model the front of the object points along (+x, -x, +z, -z);
# --length is the length of the object along its front, in metres. A generated model often comes
# with the wrong proportions, so --width and --height, when given, scale those directions apart.
# A tree is scaled evenly by its height alone: give --height and leave out --length.
import argparse
import json
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402

# the rotation about y that takes each axis to +z
TURN = {'+z': 0.0, '-z': np.pi, '+x': -np.pi / 2, '-x': np.pi / 2}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('original')
    ap.add_argument('arrays')
    ap.add_argument('out')
    ap.add_argument('--front', choices=sorted(TURN), required=True)
    ap.add_argument('--length', type=float)
    ap.add_argument('--width', type=float)
    ap.add_argument('--height', type=float)
    ap.add_argument('--tex', type=int, default=1024)
    ap.add_argument('--embed', action='store_true', help='keep the textures inside the glb')
    a = ap.parse_args()

    b = open(a.arrays, 'rb').read()
    nv, ni = struct.unpack('<II', b[:8])
    o = 8
    P = np.frombuffer(b, np.float32, nv * 3, o).reshape(-1, 3).astype(np.float64)
    o += nv * 12
    N = np.frombuffer(b, np.float32, nv * 3, o).reshape(-1, 3).astype(np.float64)
    o += nv * 12
    UV = np.frombuffer(b, np.float32, nv * 2, o).reshape(-1, 2)
    o += nv * 8
    I = np.frombuffer(b, np.int32, ni, o).astype(np.uint32)

    t = TURN[a.front]
    R = np.array([[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]])
    P = P @ R.T
    N = N @ R.T
    ext = P.max(0) - P.min(0)
    if a.length is None and a.height is None:
        ap.error('give --length, or --height alone to scale the object evenly by its height')
    s = a.length / ext[2] if a.length is not None else a.height / ext[1]
    k = np.array([a.width / ext[0] if a.width else s, a.height / ext[1] if a.height else s, s])
    P = (P - [(P[:, 0].min() + P[:, 0].max()) / 2, P[:, 1].min(), (P[:, 2].min() + P[:, 2].max()) / 2]) * k
    # the normals of a mesh scaled unevenly take the inverse scale
    N = N / k
    N /= np.linalg.norm(N, axis=1, keepdims=True)
    # The arrays of simplify.gd come from the mesh as Godot imported it, and Godot winds its front
    # faces the other way from glTF. If the triangles went out as they come, they would face inward,
    # and Godot, which culls the back faces, would draw the object inside out. So the winding is
    # turned to agree with the normals.
    T = I.reshape(-1, 3).astype(np.int64)
    g = np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]])
    if (np.einsum('ij,ij->i', g, N[T].sum(1)) < 0).mean() > 0.5:
        I = T[:, [0, 2, 1]].astype(np.uint32).reshape(-1)

    g, gb = glb.read(a.original)
    prim = g['meshes'][0]['primitives'][0]
    mat = g['materials'][prim['material']] if 'material' in prim else {}
    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/pack_model.py'}, 'scene': 0,
           'scenes': [{'nodes': [0]}], 'nodes': [{'name': 'Body', 'mesh': 0}], 'samplers': [{}],
           'textures': [], 'materials': []}
    w = glb.Writer(out)
    out['materials'].append(glb.write_material(w, out, g, gb, os.path.dirname(a.original), mat, a.out, a.tex, a.embed))
    attrs = {'POSITION': w.accessor(P.astype(np.float32), 5126, 'VEC3', 34962, True),
             'NORMAL': w.accessor(N.astype(np.float32), 5126, 'VEC3', 34962),
             'TEXCOORD_0': w.accessor(UV, 5126, 'VEC2', 34962)}
    out['meshes'] = [{'name': 'Body', 'primitives': [{'attributes': attrs, 'material': 0,
                      'indices': w.accessor(I, 5125, 'SCALAR', 34963)}]}]
    size = P.max(0) - P.min(0)
    print(json.dumps({'vertices': nv, 'triangles': ni // 3, 'size_m': [round(float(x), 2) for x in size],
                      'bytes': w.save(a.out)}))


if __name__ == '__main__':
    main()
