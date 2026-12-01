# Finishes the cat that tools/cat_export.py exported from Blender: its images become JPEGs of at
# most 1024 pixels next to the model (<name>_coat.jpg and <name>_eye.jpg, so that Godot imports
# each once), and <name>.json gets the scale to metres (0.30 m to the tips of the ears), the height
# of the feet in the cat's units ("ground"), and where the hard hat and the collar go, in the cat's
# units with it facing +x, as tools/rig_animal.py gives them for a dog.
#
#   python -I cat_gear.py <exported.glb> <out.glb>
import io
import json
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402
from rig_animal import TURN, feet, head_top  # noqa: E402


def main():
    src, out_path = sys.argv[1], sys.argv[2]
    g, b = glb.read(src)
    out = json.loads(json.dumps(g))
    out['bufferViews'] = []
    w = glb.Writer(out)
    stem = os.path.splitext(out_path)[0]
    images = {im['bufferView']: k for k, im in enumerate(g.get('images', [])) if 'bufferView' in im}
    moved = {}
    for i, bv in enumerate(g['bufferViews']):
        data = bytes(b[bv.get('byteOffset', 0):bv.get('byteOffset', 0) + bv['byteLength']])
        if i in images:
            k = images[i]
            im = Image.open(io.BytesIO(data)).convert('RGB')
            if max(im.size) > 1024:
                f = 1024.0 / max(im.size)
                im = im.resize((int(im.size[0] * f), int(im.size[1] * f)), Image.LANCZOS)
            src_name = g['images'][k].get('name', 'image%d' % k)
            name = '%s_%s.jpg' % (stem, {'cat_texture_new': 'coat', '11967-diffuse': 'eye'}.get(src_name, src_name.replace(' ', '_')))
            im.save(name, 'JPEG', quality=88)
            out['images'][k] = {'uri': os.path.basename(name)}
            continue
        moved[i] = w.view(data, bv.get('target'))
    for acc in out['accessors']:
        if 'bufferView' in acc:
            acc['bufferView'] = moved[acc['bufferView']]
    size = w.save(out_path)

    # the body at rest, turned to face +x (it faces +z)
    body = next(m for m in g['meshes'] if any(g['materials'][p['material']].get('name') == 'skin' for p in m['primitives']))
    P = np.vstack([glb.accessor(g, b, p['attributes']['POSITION']) for p in body['primitives']]).astype(np.float64)
    t = TURN['+z']
    Rs = np.array([[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]])
    C = P @ Rs.T
    lo, hi = C.min(0), C.max(0)
    kp = [lo[0], *feet(C, lo, hi), hi[0]]
    front = C[C[:, 0] > (kp[1] + kp[2]) / 2]
    ears = float(front[:, 1].max())
    s = 0.30 / (ears - lo[1])
    G = glb.global_matrices(g)
    nodes = {n.get('name'): i for i, n in enumerate(g['nodes'])}
    n0 = Rs @ G[nodes['Neck.001']][:3, 3]
    n1 = Rs @ G[nodes['Head']][:3, 3]
    info = {'scale': [round(float(s), 6)] * 3, 'skeleton_front': '+z', 'ground': float(lo[1]),
            'head_top': head_top(C, kp, lo, [hi[0], ears, hi[2]]), 'neck': (n0 + (n1 - n0) / 3).tolist()}
    with open(out_path[:-4] + '.json', 'w') as f:
        json.dump(info, f, indent=1)
    print(json.dumps({'scale': info['scale'], 'ground': round(info['ground'], 3), 'bytes': size}))


if __name__ == '__main__':
    main()
