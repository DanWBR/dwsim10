# Reading and writing binary glTF (.glb) files with numpy, for the tools that prepare the people.
import json
import struct

import numpy as np

_COMPONENTS = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}
_TYPES = {5126: np.float32, 5125: np.uint32, 5123: np.uint16, 5121: np.uint8}


def read(path):
    """The JSON part and the binary chunk of a .glb file."""
    b = open(path, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    g = json.loads(b[20:20 + n])
    off = 20 + n
    size = struct.unpack('<I', b[off:off + 4])[0]
    return g, b[off + 8:off + 8 + size]


def accessor(g, bin_, i):
    """An accessor as a (count, components) array; normalized integers come back as floats."""
    a = g['accessors'][i]
    bv = g['bufferViews'][a['bufferView']]
    n = _COMPONENTS[a['type']]
    dt = np.dtype(_TYPES[a['componentType']])
    start = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
    stride = bv.get('byteStride', 0)
    cnt = a['count']
    if stride and stride != n * dt.itemsize:
        raw = np.frombuffer(bin_, np.uint8, count=stride * cnt, offset=start).reshape(cnt, stride)
        arr = raw[:, :n * dt.itemsize].copy().view(dt).reshape(cnt, n)
    else:
        arr = np.frombuffer(bin_, dt, count=cnt * n, offset=start).reshape(cnt, n).copy()
    if a.get('normalized') and dt.kind == 'u':
        arr = arr.astype(np.float64) / np.iinfo(dt).max
    return arr


def image_bytes(g, bin_, i, folder=''):
    """The bytes of an image, embedded or in a file (its uri relative to the model's folder)."""
    im = g['images'][i]
    if 'uri' in im:
        import os
        from urllib.parse import unquote
        return open(os.path.join(folder, unquote(im['uri'])), 'rb').read()
    bv = g['bufferViews'][im['bufferView']]
    o = bv.get('byteOffset', 0)
    return bin_[o:o + bv['byteLength']]


def quat_matrix(q):
    x, y, z, w = q
    return np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def local_matrix(n):
    if 'matrix' in n:
        return np.array(n['matrix'], np.float64).reshape(4, 4).T
    m = np.eye(4)
    m[:3, :3] = quat_matrix(n.get('rotation', [0, 0, 0, 1])) * np.array(n.get('scale', [1, 1, 1]), np.float64)
    m[:3, 3] = n.get('translation', [0, 0, 0])
    return m


def global_matrices(g):
    """The world matrix of every node, by index."""
    parent = {}
    for i, n in enumerate(g['nodes']):
        for c in n.get('children', []):
            parent[c] = i
    out = {}

    def world(i):
        if i not in out:
            m = local_matrix(g['nodes'][i])
            out[i] = world(parent[i]) @ m if i in parent else m
        return out[i]
    for i in range(len(g['nodes'])):
        world(i)
    return out


def write_material(w, out, src_g, src_bin, src_folder, mat, out_path, size, embed=False):
    """The material of a source model for a new file, with its textures scaled down to size (the
    metal and roughness map to half of it) and saved as JPEG: next to the new file as
    <name>_color.jpg, <name>_mr.jpg and <name>_normal.jpg, or embedded in it."""
    import io
    import os
    from PIL import Image
    out.setdefault('samplers', [{}])
    out.setdefault('textures', [])
    pbr = mat.get('pbrMetallicRoughness', {})
    stem = os.path.splitext(out_path)[0]

    def texture(info, px, suffix):
        if info is None:
            return None
        src = src_g['textures'][info['index']]['source']
        im = Image.open(io.BytesIO(image_bytes(src_g, src_bin, src, src_folder))).convert('RGB')
        if max(im.size) > px:
            im = im.resize((px, px), Image.LANCZOS)
        if embed:
            bio = io.BytesIO()
            im.save(bio, 'JPEG', quality=90)
            idx = w.image(bio.getvalue(), 'image/jpeg')
        else:
            im.save(stem + suffix, 'JPEG', quality=90)
            idx = w.image_file(os.path.basename(stem + suffix))
        out['textures'].append({'source': idx, 'sampler': 0})
        return {'index': len(out['textures']) - 1}
    m = {'name': mat.get('name', 'Body'), 'pbrMetallicRoughness': {}}
    t = texture(pbr.get('baseColorTexture'), size, '_color.jpg')
    if t:
        m['pbrMetallicRoughness']['baseColorTexture'] = t
    else:
        m['pbrMetallicRoughness']['baseColorFactor'] = pbr.get('baseColorFactor', [1, 1, 1, 1])
    t = texture(pbr.get('metallicRoughnessTexture'), size // 2, '_mr.jpg')
    if t:
        m['pbrMetallicRoughness']['metallicRoughnessTexture'] = t
    m['pbrMetallicRoughness']['metallicFactor'] = pbr.get('metallicFactor', 1.0 if t else 0.0)
    m['pbrMetallicRoughness']['roughnessFactor'] = pbr.get('roughnessFactor', 1.0 if t else 0.8)
    t = texture(mat.get('normalTexture'), size, '_normal.jpg')
    if t:
        m['normalTexture'] = t
    return m


class Writer:
    """Builds the binary chunk of a new file: views, accessors and images go in one buffer."""

    def __init__(self, gltf):
        self.g = gltf
        for k in ('accessors', 'bufferViews', 'images'):
            self.g.setdefault(k, [])
        self.blob = bytearray()

    def view(self, data, target=None):
        while len(self.blob) % 4:
            self.blob.append(0)
        v = {'buffer': 0, 'byteOffset': len(self.blob), 'byteLength': len(data)}
        if target:
            v['target'] = target
        self.blob.extend(data)
        self.g['bufferViews'].append(v)
        return len(self.g['bufferViews']) - 1

    def accessor(self, arr, ctype, typ, target=None, minmax=False):
        arr = np.ascontiguousarray(arr)
        acc = {'bufferView': self.view(arr.tobytes(), target), 'componentType': ctype,
               'count': int(arr.shape[0]), 'type': typ}
        if minmax:
            acc['min'] = np.atleast_1d(arr.min(0)).tolist()
            acc['max'] = np.atleast_1d(arr.max(0)).tolist()
        self.g['accessors'].append(acc)
        return len(self.g['accessors']) - 1

    def image(self, data, mime):
        self.g['images'].append({'bufferView': self.view(data), 'mimeType': mime})
        return len(self.g['images']) - 1

    def image_file(self, uri):
        """An image kept in a file next to the model (Godot imports it once, as a texture of its own)."""
        self.g['images'].append({'uri': uri})
        return len(self.g['images']) - 1

    def save(self, path):
        for k in [k for k, v in self.g.items() if isinstance(v, list) and not v]:
            del self.g[k]
        while len(self.blob) % 4:
            self.blob.append(0)
        self.g['buffers'] = [{'byteLength': len(self.blob)}]
        js = json.dumps(self.g, separators=(',', ':')).encode()
        while len(js) % 4:
            js += b' '
        total = 12 + 8 + len(js) + 8 + len(self.blob)
        with open(path, 'wb') as f:
            f.write(struct.pack('<III', 0x46546C67, 2, total))
            f.write(struct.pack('<II', len(js), 0x4E4F534A))
            f.write(js)
            f.write(struct.pack('<II', len(self.blob), 0x004E4942))
            f.write(self.blob)
        return total
