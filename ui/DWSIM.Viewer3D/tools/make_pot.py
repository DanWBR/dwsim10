"""Writes locales/templates/viewer3d.pot of DWSIMCore: every text of the DWSIM 3D window that a language file translates.

Run it from anywhere (python tools/make_pot.py); it reads the scripts of the window and the C# files
of DWSIM that name the texts the window gets from DWSIM (the palette groups and the categories of the
site), and writes the template of the viewer3d domain. The catalogs live with the other ones of DWSIM
(locales/<language>/viewer3d.po), so that the same merge, check and glossary cover them:

    dotnet run --project tools/DWSIM.L10n -- merge --config locales/l10n.json --domain viewer3d

The builds of DWSIM copy them next to the program, and DWSIM tells the window where they are
(--locales=<folder>); see scripts/locales.gd.

The English text is the key (msgid). The window finds a text when:
- the code passes it to tr("...") or TranslationServer.translate("...");
- a literal is assigned to text, tooltip_text, placeholder_text, title, dialog_text, ok_button_text or
  cancel_button_text (also both sides of `"a" if c else "b"`);
- a dictionary entry "text", "title", "tip", "hint_text" or "label" holds a literal;
- a literal is an argument of a helper that builds the UI (_button, _label, _show_toast, add_item...);
- it is in one of the constant lists that the UI shows (CONSTS below), or in a literal list that a
  loop puts on the screen;
- DWSIM sends it (DWSIM_TEXTS below).
selftest.gd is left out: its texts are not shown to the user.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
SCRIPTS = os.path.join(PROJECT, 'scripts')
OUT = os.path.normpath(os.path.join(PROJECT, '..', '..', 'locales', 'templates', 'viewer3d.pot'))
SOLIDCRAFT = os.path.normpath(os.path.join(PROJECT, '..', '..', 'extensions', 'DWSIM.Extensions.SolidCraft', 'Viewer3D'))

SKIP_FILES = {'selftest.gd'}

STR = r'"(?:[^"\\\n]|\\.)*"'
LIT = re.compile(r'(?<![&^\w])' + STR)

# the properties of a Control (or a dialog) whose literal is shown
PROPS = r'(?:text|tooltip_text|placeholder_text|title|dialog_text|ok_button_text|cancel_button_text)'
ASSIGN = re.compile(r'(?<![\w])(?:[\w\]\[\"]+\.)*' + PROPS + r'\s*\+?=(?!=)\s*(.*)$')
DICT = re.compile(r'"(?:text|title|tip|hint_text|label)"\s*:\s*(' + STR + r')\s*(?=[,}\n])')
TR = re.compile(r'(?<![\w.])(?:tr|TranslationServer\.translate)\(\s*(' + STR + r')\s*(?:\)|,\s*(' + STR + r')\s*\))')

# the helpers that build the UI, and which of their arguments are shown (None: every literal one)
HELPERS = {
    '_show_toast': [0], '_add_note': [0], '_status_text': [0], 'warn': [0], 'fail': [0],
    '_button': None, '_label': None, '_title': None, '_note': None, '_option': None, '_spin': None,
    '_slider': None, '_check': None, '_cell': None, '_field': None, '_value_label': None,
    'add_item': None, 'add_check_item': None, '_bar_button': [1], 'call_attention': [1],
    # the labels of the dialog of a prop of the user (site_builder.gd: var lab := func(t))
    'lab.call': [0],
    # the title of a panel that folds (main.gd)
    '_foldable': [1],
}

# the constant lists the UI shows: file -> {name: how to read it}
#   "all": every string; "values": the values of a dictionary; (i, ...): the i-th string of each row
#   "shortcuts": the titles of the groups, the descriptions of the keys and the keys that are words
#   (Drag, Double click); the keys themselves (F2, Shift+F) stay as they are
CONSTS = {
    'cloud_bridge.gd': {'NAMES': 'values'},
    'cloud_tools.gd': {'TOOLS': (0, 2), 'TYPES': (0,)},
    'environment.gd': {'WEATHER_NAMES': 'all', 'QUALITY_NAMES': 'all', 'STYLE_NAMES': 'all'},
    'field_ppe.gd': {'ITEMS': (1,)},
    'field_radio.gd': {'PHRASES': 'all'},
    'main.gd': {'SHORTCUTS': 'shortcuts'},
    'maintenance.gd': {'TASKS': 'all', 'WHAT': 'values'},
    'model_review.gd': {'ROLES': 'all'},
    'point_cloud.gd': {'COLOR_NAMES': 'all'},
    'site_builder.gd': {'CATEGORIES': 'all', 'SHORT': 'values', 'BRUSHES': (1, 2), 'SIZES': (0,)},
    'site_objects.gd': {'SIGNS': 'values'},
    'view_cube.gd': {'FACES': (1,)},
}
# the lists whose words mean something else elsewhere, translated with a context (tr(text, context)):
# "Clear" weather and the "Clear" button, the "Medium" brush and the "Medium" quality
CONTEXTS = {('environment.gd', 'WEATHER_NAMES'): 'weather', ('site_builder.gd', 'SIZES'): 'brush'}

# texts the window shows that the code above does not hold as literals
EXTRA = [
    ('None', 'scripts/environment.gd'),
    # the state of the connection to DWSIM, on the status line (main.gd, tr(state))
    ('offline', 'scripts/main.gd'), ('connecting', 'scripts/main.gd'), ('failed', 'scripts/main.gd'),
    ('closed', 'scripts/main.gd'),
    # the size rows of the Place panel take their names from a list chosen by the shape (layout_editor.gd)
    ('Width', 'scripts/layout_editor.gd'),
]

KEYS = re.compile(r'^(?:Esc|Enter|Tab|Space|Del|Delete|Backspace|PgUp|PgDn|Home|End|F\d{1,2}|'
                  r'(?:Ctrl|Shift|Alt)\+\S+|[A-Z])$')
UNITS = re.compile(r'^\s*(?:mm|m|m2|m3|px|s|h|min|kW|bar|C|t|°)\s*$')
PATH = re.compile(r'^(?:res|user)://|^[\w./-]+\.(?:svg|png|jpg|ogg|glb|gltf|gd|tscn|cfg|json|txt)$')


def unescape(lit):
    body = lit[1:-1]
    out = []
    i = 0
    while i < len(body):
        c = body[i]
        if c == '\\' and i + 1 < len(body):
            n = body[i + 1]
            out.append({'n': '\n', 't': '\t', '"': '"', '\\': '\\', "'": "'"}.get(n, '\\' + n))
            i += 2
        else:
            out.append(c)
            i += 1
    return ''.join(out)


def wanted(text):
    if not re.search(r'[A-Za-zÀ-ÿ]{2}', text):
        return False
    s = text.strip()
    return not (KEYS.match(s) or UNITS.match(s) or PATH.search(s))


def strip_comment(line):
    """The line without its comment (a # outside a string)."""
    in_str = False
    i = 0
    while i < len(line):
        c = line[i]
        if in_str:
            if c == '\\':
                i += 1
            elif c == '"':
                in_str = False
        elif c == '"':
            in_str = True
        elif c == '#':
            return line[:i]
        i += 1
    return line


def logical_lines(src):
    """The lines of a script without comments, a line ending in a backslash joined to the next."""
    out = []
    buf = ''
    for line in src.split('\n'):
        code = strip_comment(line).rstrip()
        if code.endswith('\\'):
            buf += code[:-1] + ' '
            continue
        out.append(buf + code)
        buf = ''
    if buf:
        out.append(buf)
    return out


def call_args(text, start):
    """The arguments (as source text) of a call whose '(' is at start."""
    args = []
    depth = 0
    cur = ''
    i = start + 1
    while i < len(text):
        c = text[i]
        if c == '"':
            m = re.compile(STR).match(text, i)
            if m:
                cur += m.group(0)
                i = m.end()
                continue
        if c in '([{':
            depth += 1
        elif c in ')]}':
            if depth == 0:
                args.append(cur.strip())
                return args
            depth -= 1
        elif c == ',' and depth == 0:
            args.append(cur.strip())
            cur = ''
            i += 1
            continue
        cur += c
        i += 1
    return args


TERNARY = re.compile(r'^(' + STR + r')\s+if\s+.+\s+else\s+(' + STR + r')$', re.S)


def literals_of_arg(arg):
    if re.fullmatch(STR, arg):
        return [arg]
    m = TERNARY.match(arg)
    if m:
        return [m.group(1), m.group(2)]
    return []


# --- a tiny reader of the literal lists and dictionaries of GDScript --------------------------------

def parse_value(text, i):
    """Reads a value at i: a list, a dictionary, a string or anything else (as None); returns (value, end)."""
    n = len(text)
    while i < n and text[i] in ' \t\r\n':
        i += 1
    if text[i] == '"':
        m = re.compile(STR).match(text, i)
        return unescape(m.group(0)), m.end()
    if text[i] in '[{':
        close = ']' if text[i] == '[' else '}'
        is_dict = text[i] == '{'
        items = {} if is_dict else []
        i += 1
        while True:
            while i < n and text[i] in ' \t\r\n,':
                i += 1
            if text[i] == close:
                return items, i + 1
            v, i = parse_value(text, i)
            while i < n and text[i] in ' \t\r\n':
                i += 1
            if is_dict and text[i] == ':':
                val, i = parse_value(text, i + 1)
                items[v if isinstance(v, str) else repr(v)] = val
            elif not is_dict:
                items.append(v)
    # anything else: up to the next , ] } : at this level
    depth = 0
    while i < n:
        c = text[i]
        if c == '"':
            i = re.compile(STR).match(text, i).end()
            continue
        if c in '([{':
            depth += 1
        elif c in ')]}':
            if depth == 0:
                break
            depth -= 1
        elif c in ',:' and depth == 0:
            break
        i += 1
    return None, i


def const_value(src, name):
    m = re.search(r'^const ' + name + r'\s*:?=\s*', src, re.M)
    if not m:
        sys.exit('make_pot: const %s not found' % name)
    return parse_value(src, m.end())[0]


def strings_in(v):
    if isinstance(v, str):
        return [v]
    if isinstance(v, list):
        return [s for x in v for s in strings_in(x)]
    if isinstance(v, dict):
        return [s for x in v.values() for s in strings_in(x)]
    return []


# the names of keys, which stay as they are in the help of the keys
KEY_NAMES = r'Shift|Ctrl|Alt|Enter|Esc|Del|PgUp|PgDn|Space|Tab|Home|End'


def read_const(src, name, how):
    v = const_value(src, name)
    if how == 'all':
        return strings_in(v)
    if how == 'values':
        return [x for x in v.values() if isinstance(x, str)]
    if how == 'shortcuts':
        out = []
        for group in v:
            out.append(group[0])
            out.extend(pair[1] for pair in group[1])
            out.extend(pair[0] for pair in group[1] if re.search(r'[a-z]{3,}', re.sub(KEY_NAMES, '', pair[0])))
        return out
    out = []
    for row in v:
        texts = [x for x in row if isinstance(x, str)]
        out.extend(texts[k] for k in how if k < len(texts))
    return out


# --- the scripts -----------------------------------------------------------------------------------

def scan_script(name, src, add):
    ref = 'scripts/' + name
    code = '\n'.join(logical_lines(src))
    for m in TR.finditer(code):
        add(unescape(m.group(1)), ref, unescape(m.group(2)) if m.group(2) else '')
    for m in DICT.finditer(code):
        add(unescape(m.group(1)), ref)
    for fn, which in HELPERS.items():
        for m in re.finditer(r'(?<![\w])' + re.escape(fn) + r'\(', code):
            args = call_args(code, m.end() - 1)
            for k, a in enumerate(args):
                if which is None or k in which:
                    for lit in literals_of_arg(a):
                        add(unescape(lit), ref)
    lines = code.split('\n')
    for k, line in enumerate(lines):
        m = ASSIGN.search(line)
        if m:
            rhs = m.group(1)
            first = re.match(STR, rhs)
            if first:
                rest = rhs[first.end():].strip()
                if rest == '' or rest.startswith('if ') or rest.startswith('else'):
                    add(unescape(first.group(0)), ref)
            for e in re.finditer(r'\belse\s+(' + STR + r')', rhs):
                rest = rhs[e.end():].strip()
                if rest == '' or rest[0] in '),':
                    add(unescape(e.group(1)), ref)
        # a literal list that a loop puts on the screen
        lm = re.match(r'\s*for (\w+) in (\[.*\]):\s*$', line)
        if lm:
            var = lm.group(1)
            body = '\n'.join(lines[k + 1:k + 4])
            if re.search(r'(?:add_item|_cell)\(' + var + r'\b|\.text = ' + var + r'\s*$', body, re.M):
                for lit in LIT.findall(lm.group(2)):
                    add(unescape(lit), ref)
    for cname, how in CONSTS.get(name, {}).items():
        for s in read_const(code, cname, how):
            add(s, ref, CONTEXTS.get((name, cname), ''))


# --- the texts DWSIM sends -------------------------------------------------------------------------

def dwsim_texts(add):
    palette = os.path.join(SOLIDCRAFT, 'Palette.cs')
    with open(palette, encoding='utf-8-sig') as f:
        src = f.read()
    ref = 'extensions/DWSIM.Extensions.SolidCraft/Viewer3D/Palette.cs'
    # the groups of the palette: Palette.GroupOf, the rows of the catalog, the group of the control room
    body = src[src.index('public static string GroupOf('):]
    body = body[:body.index('\n        }\n')]
    for lit in re.findall(r'return (' + STR + r');', body):
        add(unescape(lit), ref)
    start = src.index('Entries =')
    for lit in re.findall(r'\(\s*(' + STR + r')\s*,', src[start:src.index('};', start)]):
        add(unescape(lit), ref)
    for lit in re.findall(r'\["group"\]\s*=\s*(' + STR + r')', src):
        add(unescape(lit), ref)
    catalog = os.path.join(SOLIDCRAFT, 'SiteCatalog.cs')
    with open(catalog, encoding='utf-8-sig') as f:
        src = f.read()
    ref = 'extensions/DWSIM.Extensions.SolidCraft/Viewer3D/SiteCatalog.cs'
    # the categories of the site (and the earthworks line of the budget)
    m = re.search(r'public const string Buildings = [^;]*;', src)
    for lit in re.findall(r'=\s*(' + STR + r')', m.group(0)):
        add(unescape(lit), ref)
    m = re.search(r'public const string Earthworks = (' + STR + r');', src)
    add(unescape(m.group(1)), ref)


# --- the template ----------------------------------------------------------------------------------

def po_quote(s):
    s = s.replace('\\', '\\\\').replace('"', '\\"').replace('\t', '\\t')
    if '\n' not in s:
        return '"%s"' % s
    parts = s.split('\n')
    lines = ['""'] + ['"%s\\n"' % p for p in parts[:-1]]
    if parts[-1] != '':
        lines.append('"%s"' % parts[-1])
    return '\n'.join(lines)


def main():
    order = []
    refs = {}

    def add(text, ref, context=''):
        if not wanted(text):
            return
        key = (context, text)
        if key not in refs:
            refs[key] = []
            order.append(key)
        if ref not in refs[key]:
            refs[key].append(ref)

    for name in sorted(os.listdir(SCRIPTS)):
        if not name.endswith('.gd') or name in SKIP_FILES:
            continue
        with open(os.path.join(SCRIPTS, name), encoding='utf-8') as f:
            scan_script(name, f.read(), add)
    dwsim_texts(add)
    for text, ref in EXTRA:
        add(text, ref)

    out = ['# The texts of the DWSIM 3D window (ui/DWSIM.Viewer3D), written by tools/make_pot.py.',
           '# The merge of tools/DWSIM.L10n brings locales/<language>/viewer3d.po up to date with it.',
           'msgid ""', 'msgstr ""',
           '"Project-Id-Version: DWSIM 3D\\n"',
           '"MIME-Version: 1.0\\n"',
           '"Content-Type: text/plain; charset=UTF-8\\n"',
           '"Content-Transfer-Encoding: 8bit\\n"', '']
    for key in order:
        context, text = key
        out.append('#: ' + ' '.join(refs[key]))
        if context:
            out.append('msgctxt ' + po_quote(context))
        out.append('msgid ' + po_quote(text))
        out.append('msgstr ""')
        out.append('')
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out))
    print('%d texts in %s' % (len(order), os.path.relpath(OUT, PROJECT)))


if __name__ == '__main__':
    main()
