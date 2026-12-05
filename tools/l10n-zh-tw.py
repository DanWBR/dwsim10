"""Writes the Traditional Chinese (Taiwan) catalogs from the Simplified Chinese ones with OpenCC
(s2twp: the characters and the terms of Taiwan, such as 軟體 and 檔案), and turns the quotes “” ‘’
into 「」 『』. Only the translations change; the English texts and the comments stay as they are.

By default the script fills only the entries of locales/zh-TW/*.po that are empty, so that the
corrections a reviewer made by hand stay; a catalog that zh-TW doesn't have yet is converted whole.
With --all it converts every catalog whole, and also the glossary (glossary.zh-TW.tsv).

    pip install opencc
    python tools/l10n-zh-tw.py [--all] <locales folder> [<locales folder> ...]

Run it after "merge", once the zh-CN catalogs have the new texts. The DWSIM private repository
keeps the catalogs of the classic interface and of the Plus extensions in its own locales folder:
pass both folders.
"""
import os
import re
import sys

import opencc

sys.stdout.reconfigure(encoding='utf-8')
CC = opencc.OpenCC('s2twp')
QUOTES = str.maketrans({'“': '「', '”': '」', '‘': '『', '’': '』'})


def conv(text):
    return CC.convert(text).translate(QUOTES)


def read(path):
    raw = open(path, 'rb').read()
    text = raw.decode('utf-8-sig')
    return text, raw.startswith(b'\xef\xbb\xbf'), ('\r\n' if '\r\n' in text else '\n')


def write(path, text, bom, nl):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + text.replace('\n', nl).encode('utf-8'))


def convert_msgstr(lines):
    """The msgstr lines of an entry, with the text inside the quotes converted."""
    out, inside = [], False
    for line in lines:
        if line.startswith('msgstr'):
            inside = True
        elif not line.startswith('"'):
            inside = False
        if inside and '"' in line:
            head, rest = line.split('"', 1)
            line = head + '"' + conv(rest)
        out.append(line)
    return out


def split(text):
    """The entries of a catalog: blocks separated by blank lines."""
    return text.replace('\r\n', '\n').split('\n\n')


def key(block):
    """msgctxt, msgid and msgid_plural of an entry, as they are written."""
    lines = block.split('\n')
    parts, current = [], None
    for line in lines:
        m = re.match(r'^(msgctxt|msgid_plural|msgid|msgstr(?:\[\d+\])?) ', line)
        if m:
            current = m.group(1)
        elif not line.startswith('"'):
            current = None
        if current in ('msgctxt', 'msgid', 'msgid_plural'):
            parts.append(line)
    return '\n'.join(parts)


def msgstr_part(block):
    """The lines of an entry before its translation, and the lines of the translation."""
    lines = block.split('\n')
    for i, line in enumerate(lines):
        if line.startswith('msgstr'):
            return lines[:i], lines[i:]
    return lines, []


def is_empty(msgstr_lines):
    texts = re.findall(r'"((?:[^"\\]|\\.)*)"', '\n'.join(msgstr_lines))
    return not any(texts)


def whole(src, dst):
    text, bom, nl = read(src)
    blocks = []
    for block in split(text):
        head, tail = msgstr_part(block)
        blocks.append('\n'.join(head + convert_msgstr(tail)))
    result = '\n\n'.join(blocks).replace('Language: zh-CN\\n', 'Language: zh-TW\\n')
    write(dst, result, bom, nl)
    return len(blocks)


def fill(src, dst):
    source = {}
    text, _, _ = read(src)
    for block in split(text):
        if block.lstrip().startswith('#~'):
            continue
        head, tail = msgstr_part(block)
        if tail and not is_empty(tail) and key(block):
            source[key(block)] = tail
    text, bom, nl = read(dst)
    blocks, filled = split(text), 0
    for n, block in enumerate(blocks):
        if block.lstrip().startswith('#~'):
            continue
        head, tail = msgstr_part(block)
        k = key(block)
        if not tail or not is_empty(tail) or k not in source or k == 'msgid ""':
            continue
        if re.search(r'^#,.*\bfuzzy\b', block, re.M):
            continue
        blocks[n] = '\n'.join(head + convert_msgstr(source[k]))
        filled += 1
    write(dst, '\n\n'.join(blocks), bom, nl)
    return filled


def glossary(src, dst):
    text, bom, nl = read(src)
    out = []
    for line in text.replace('\r\n', '\n').split('\n'):
        if line.startswith('#'):
            line = line.replace('Simplified Chinese', 'Traditional Chinese (Taiwan)')
            line = line.replace('The first translation was made with a language model',
                                'It was converted from the Simplified Chinese glossary with OpenCC')
        elif line == 'en\tzh-CN\tnote':
            line = 'en\tzh-TW\tnote'
        else:
            parts = line.split('\t')
            if len(parts) >= 2:
                parts[1] = conv(parts[1])
            line = '\t'.join(parts)
        out.append(line)
    write(dst, '\n'.join(out), bom, nl)


def main(args):
    everything = '--all' in args
    folders = [a for a in args if a != '--all']
    if not folders:
        print(__doc__)
        return 1
    for root in folders:
        src_dir, dst_dir = os.path.join(root, 'zh-CN'), os.path.join(root, 'zh-TW')
        for name in sorted(os.listdir(src_dir)):
            if not name.endswith('.po'):
                continue
            src, dst = os.path.join(src_dir, name), os.path.join(dst_dir, name)
            if everything or not os.path.exists(dst):
                print('%s: converted whole (%d entries)' % (dst, whole(src, dst)))
            else:
                print('%s: %d empty entries filled' % (dst, fill(src, dst)))
        g = os.path.join(root, 'glossary.zh-CN.tsv')
        if everything and os.path.exists(g):
            glossary(g, os.path.join(root, 'glossary.zh-TW.tsv'))
            print(os.path.join(root, 'glossary.zh-TW.tsv') + ': converted')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
