# Keeps the animations the window uses from the Quaternius Universal Animation Library (CC0), in a
# small file the people of the window share.
#
#   python -I ual_animations.py <UAL1_Standard.glb> <out.glb>
#
# The file keeps the mannequin's node tree and skin, so Godot imports the same Skeleton3D and the
# tracks keep their paths, but the mesh is a single triangle. Each animation keeps the rotations of
# every bone and the translations of the root and the pelvis; the other translations and the scales
# stay at the rest pose, so they are left out.
import argparse
import os
import sys
import json

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import glb  # noqa: E402

KEEP = ['Idle_Loop', 'Walk_Loop', 'Jog_Fwd_Loop', 'Fixing_Kneeling', 'Interact', 'Sword_Attack',
        'Idle_Torch_Loop', 'Idle_Talking_Loop', 'Sitting_Idle_Loop', 'Crouch_Idle_Loop', 'PickUp_Table',
        'Push_Loop']
MOVES = ('root', 'pelvis')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('ual')
    ap.add_argument('out')
    a = ap.parse_args()
    U, ub = glb.read(a.ual)
    names = [n.get('name') for n in U['nodes']]
    mesh_node = next(i for i, n in enumerate(U['nodes']) if 'mesh' in n and 'skin' in n)
    out = {'asset': {'version': '2.0', 'generator': 'DWSIM 3D tools/ual_animations.py'}, 'scene': 0,
           'scenes': [{'name': 'Scene', 'nodes': U['scenes'][0]['nodes']}],
           'nodes': json.loads(json.dumps(U['nodes'])), 'animations': []}
    w = glb.Writer(out)
    skin = U['skins'][0]
    joints = skin['joints']
    out['skins'] = [{'joints': joints, 'inverseBindMatrices': w.accessor(
        glb.accessor(U, ub, skin['inverseBindMatrices']).astype(np.float32), 5126, 'MAT4')}]
    tri = np.array([[0, 0, 0], [0.01, 0, 0], [0, 0.01, 0]], np.float32)
    out['meshes'] = [{'name': 'Stub', 'primitives': [{'attributes': {
        'POSITION': w.accessor(tri, 5126, 'VEC3', 34962, True),
        'JOINTS_0': w.accessor(np.zeros((3, 4), np.uint16), 5123, 'VEC4', 34962),
        'WEIGHTS_0': w.accessor(np.tile(np.array([1, 0, 0, 0], np.float32), (3, 1)), 5126, 'VEC4', 34962)}}]}]
    out['nodes'][mesh_node] = {'name': 'Stub', 'mesh': 0, 'skin': 0}
    times = {}
    for an in U['animations']:
        if an['name'] not in KEEP:
            continue
        new = {'name': an['name'], 'channels': [], 'samplers': []}
        for ch in an['channels']:
            path = ch['target']['path']
            if path == 'scale' or (path == 'translation' and names[ch['target']['node']] not in MOVES):
                continue
            s = an['samplers'][ch['sampler']]
            key = (an['name'], s['input'])
            if key not in times:
                times[key] = w.accessor(glb.accessor(U, ub, s['input']).astype(np.float32), 5126, 'SCALAR', None, True)
            v = glb.accessor(U, ub, s['output']).astype(np.float32)
            new['samplers'].append({'input': times[key], 'interpolation': s.get('interpolation', 'LINEAR'),
                                    'output': w.accessor(v, 5126, 'VEC4' if path == 'rotation' else 'VEC3')})
            new['channels'].append({'sampler': len(new['samplers']) - 1, 'target': dict(ch['target'])})
        out['animations'].append(new)
    missing = [k for k in KEEP if k not in [x['name'] for x in out['animations']]]
    print(json.dumps({'animations': len(out['animations']), 'missing': missing, 'bytes': w.save(a.out)}))


if __name__ == '__main__':
    main()
