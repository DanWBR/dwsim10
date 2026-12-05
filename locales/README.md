# Translations of the DWSIM interface

DWSIM keeps its translations in gettext catalogs (`.po` files). The code writes its texts in
English, and the English text is the key of each entry, so that a translator sees what to
translate and the code doesn't need a name for every text. The catalogs of the DWSIM 3D window
are here too (the `viewer3d` domain), so that the same merge, check and glossary cover them.

If you write code for DWSIM or for an extension, the short list of rules for the texts is in the
section "Texts and translations" of `CONTRIBUTING.md`, at the root of the repository.

## Layout

```
locales/
  l10n.json                 the domains: which sources feed which catalog
  glossary.<language>.tsv   the agreed translation of the technical terms
  templates/<domain>.pot    the texts of the sources, written by the tool
  <language>/<domain>.po    the translations of one language (pt-BR, es, de...)
```

The domains of the core are `engine` (the strings that the engine reads by key: log messages,
object and property names), `avalonia` (the cross-platform interface), `reports` (the report
generator, whose documents have their own language), `extensions` (the CAD tools and the assistant
in `extensions/`) and `viewer3d` (the 3D window). The classic edition and the Plus extensions have
their own `l10n.json` and their own domains.

The 3D window is a Godot program, so the tool can't read its scripts: `templateTool` in
`l10n.json` names the script that writes its template (`ui/DWSIM.Viewer3D/tools/make_pot.py`), and
extract leaves that template alone, while merge and check work on it as on the others. DWSIM itself
doesn't load `viewer3d.po` (`L10n.OtherPrograms`), because its translations would take the place of
DWSIM's own. DWSIM passes the folder of the catalogs to the window with `--locales=<folder>`.

## How the code uses the catalogs

The library is `engine/DWSIM.Localization`, and its entry point is the `L10n` class:

- `L10n.T("Pressure")` gives the translation of an English text, or the text itself when the
  catalogs don't carry it.
- `L10n.T("Stream {0} at {1:N2} K", name, t)` translates a format text and fills in its
  placeholders. The numbers follow the culture of the thread, which the language doesn't change.
- `L10n.N("One file", "{0} files", n, n)` picks the plural form that the language uses for n.
- `L10n.Key("Strings/CalculatingWith", english)` reads a string that the code reads by key (the
  name of an old `.resx` entry, after the prefix of its file).
- `L10n.For("en")` gives the translator of another language, for a text that doesn't follow the
  interface, such as a report that the user wants in English.

The host sets the language once at start, with `L10n.SetLanguage(Settings.UILanguage)`, so a
change of language takes effect when DWSIM restarts. Until the user chooses a language in the
settings, `Settings.UILanguageFollowsSystem` is true, and the host first sets `Settings.UILanguage`
to `L10n.SystemLanguage()`: the display language of the system when a catalog serves it (pt-PT
reads pt-BR, es-MX reads es), and English otherwise. The settings file keeps the choice in
`[Localization] FollowSystemLanguage`; a file that an older version wrote follows the system when
its language is English. If the language is pt-BR, the translator looks
in the pt-BR catalogs first, then in the pt catalogs, and gives back the English text when neither
has it. Fuzzy and empty entries count as missing.

DWSIM reads the catalogs of the `locales` folder next to the application, then the folders that
extensions add with `L10n.AddFolder`, and then `%APPDATA%/DWSIM/locales`. When two folders carry
the same entry, the later folder wins, so that a translator can try a corrected file in the user
folder without reinstalling DWSIM.

The Avalonia interface translates its windows as they load: when a control is loaded, and
whenever one of its texts changes, a text that has an entry without a key in the catalogs is
replaced by its translation (`UiTranslator` in `DWSIM.UI.Shared.Avalonia`). The windows keep their
English literals. Text boxes, the cells of data grids, the items of lists that hold the user's
data, and every control under one marked with `UiTranslator.NoTranslate` keep their texts. An
AXAML file can also ask for a translation with `{l:T 'Text'}` (`xmlns:l="using:DWSIM.UI.Shared.Avalonia"`).
A text that the code builds, or that doesn't reach a control (a log message, the title of a chart
series), goes through `L10n.T` in the code.

The language `qps` is a pseudo-language. It turns every text of the templates into
`[Ţéɱþéŕàţüŕé ~~~~]`, so that a text that still shows plain English doesn't go through the
catalogs, and a label that cuts the longer text shows where the layout is too tight.

If a text is meant for the translator, put a note on the line of the text or on the line above it:

```csharp
// L10n: the verb (run a flash calculation), not the noun
button.Text = L10n.T("Flash");
```

## The tool

`tools/DWSIM.L10n` reads `l10n.json` and has four commands. Run them from the root of the
repository:

```
dotnet run --project tools/DWSIM.L10n -- extract
dotnet run --project tools/DWSIM.L10n -- merge
dotnet run --project tools/DWSIM.L10n -- check --verbose
dotnet run --project tools/DWSIM.L10n -- extract --check
```

- **extract:** Reads the sources of each domain and writes `templates/<domain>.pot`. It takes the
  literal arguments of the calls that `l10n.json` lists (`L10n.T`, `L10n.N`, `L10n.Key` and the
  helpers that build rows of the editors), the literals assigned to the text properties
  (`label.Text = "..."`), the literals followed by `.Localize()`, the text attributes of the AXAML
  files and the entries of the English `.resx` files. A call may also name `listArgs`, the
  arguments that hold lists of options (`new List<string> { "Molar", "Mass" }`), and a domain may
  name `literalFiles`, the files whose every literal is a text (the options of the drop-downs, and
  the names that the windows show but the engine keeps). The configuration may also list
  `textMembers`, the names of properties whose getter returns a text (`DisplayText => "..."` in C#,
  or `Return "..."` in a VB `Property Description As String`), and the extractor then takes the
  literal that the getter returns. It leaves out the texts that the code
  builds at run time (`$"..."` and concatenations), and it reports how many it left out. With
  `--verbose`, it lists each of them with its file and line, so that the code can pass the text
  to `L10n.T("... {0}", value)` instead. With `--check`, it writes nothing: it compares the texts
  of the sources with each template, lists the texts that a template lacks or still keeps after
  the sources dropped them, and exits with 1 when it finds one. The order of the entries and their
  references don't count, so the answer is the same on every system. The `translations` workflow
  of the repository runs it, with `check`, on every push and pull request that touches the sources
  or the catalogs.

  The extractor joins the literals that `&` or `+` chain across lines, which is how the WinForms
  designer writes a long text. If a literal is the argument of a call that `lookups` lists
  (`GetString("key")`), it is a key and not a text built at run time, so the report doesn't count
  it. A domain may name `formResx`, the globs of the `.resx` files of WinForms forms. For each
  localizable form, the extractor takes the English texts of `Form.en.resx` over those of the
  neutral `Form.resx`. It keeps only the entries of the controls that the form's designer file
  still has, and it leaves out the values that are only a control's name (`Label1`). If a source
  file isn't valid UTF-8, the extractor reads it as Latin-1, as old VB files are.
- **merge:** Brings each `<language>/<domain>.po` up to date with the templates. The translations
  stay, and a new text comes in empty. When the English text of a keyed entry changes, the old
  translation stays for review and the entry becomes fuzzy. If a translated text left the
  sources, its translation moves to the end of the file as an obsolete entry. Run
  `merge --language es` to start the catalogs of a new language.
- **check:** Counts the translated, fuzzy and missing texts of each catalog. It reports the files
  that don't parse and the translations whose placeholders differ from the English text, and it
  exits with 2 when it finds one. With `--require-complete`, it also exits with 1 when a text is
  missing or fuzzy. With `--verbose`, it lists the translations that don't use the words of the
  glossary.
- **seed:** Fills the empty entries from the translations of old `.resx` files. The file that
  `--legacy <file.json>` names lists, for each language, the `.resx` files with the prefix of
  their keys and the whole-word replacements that undo a bad global replace of the old texts. A
  keyed entry takes the old translation of its key, and an entry without a key takes the
  translation of a keyed entry with the same English text. Every seeded entry is fuzzy, so it
  reaches the interface only after a translator reviews it. An old translation is left out when
  it is the English text itself or when its placeholders differ.

Another repository can keep its own `l10n.json` and run the tool with `--config`. A domain there
may list templates of other catalogs under `skipTemplates`, so that it leaves out the texts that
those catalogs already carry: the classic interface of DWSIM_Private reads most of its keys from
the engine catalog and keeps only the rest in its `classic` domain.

The apps copy `<language>/*.po` to `locales/<language>/` next to the executable when they build,
and `templates/*.pot` to `locales/templates/`, where the pseudo-language reads them.

## Translating

1. Run `extract` and `merge` so that the catalogs have every text of the sources.
2. Open `<language>/<domain>.po` in a gettext editor (Poedit, or the editor of Weblate or Crowdin).
   Fill in the empty entries, review the fuzzy ones and clear their fuzzy mark.
3. Keep the placeholders (`{0}`, `{1:N2}`), the access keys (`&File`, `_File`) and the line
   breaks of the English text. If a plural form doesn't need the count ("um arquivo"), it may
   leave out `{0}`.
4. Use the words of `glossary.<language>.tsv`. If a term is missing there, add it.
5. Run `check --verbose`, then copy the `.po` files to `%APPDATA%/DWSIM/locales/<language>` and
   start DWSIM in that language to see them in place.

### Machine translations

The first catalogs of Spanish (`es`), German (`de`), Simplified Chinese (`zh-CN`), Russian (`ru`),
French (`fr`) and Indonesian (`id`) were written by a language model with the glossary of each
language, and they carry the header
`X-Translation-Review: machine`. While a catalog of a language has that header, the language lists
of DWSIM show the language with the notice "machine translation" (`L10n.IsMachineTranslation`).
Their entries aren't fuzzy, so DWSIM uses them. The Traditional Chinese (Taiwan) catalogs
(`zh-TW`) and their glossary were converted from the `zh-CN` ones with OpenCC (`s2twp`, which also
uses the terms of Taiwan, such as 軟體 and 檔案), and the quotes became 「」; they carry the same
header. A Chinese catalog serves only the systems of its own script, so a system in zh-HK starts in
`zh-TW`, and a system in zh-SG starts in `zh-CN`. When a reviewer has gone through the catalogs of a
language, the header changes to `X-Translation-Review: reviewed` in all of them, and the notice
goes away.

### Contributing a translation

Corrections and new languages are welcome as pull requests on GitHub:

1. Fork the repository and run `extract` and `merge` (`merge --language <code>` for a new
   language, with the code of .NET: `it`, `ja`, `ko`, `tr`).
2. Translate or correct `locales/<language>/*.po` as above. For a new language, start
   `glossary.<language>.tsv` from another glossary. When you have reviewed every entry of a machine
   translation, change its header to `X-Translation-Review: reviewed`.
3. Run `check --verbose` and fix what it reports, then open the pull request. Keep a pull request
   to one language, so that a reviewer of that language can read it.

The catalogs of the classic interface and of the Plus extensions (`classic.po`, `plus.po`) live in
a private repository. If you find a wrong text there, open an issue with the English text, the
current translation and the correction.
