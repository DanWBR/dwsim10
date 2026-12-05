# Contributing to DWSIM

Pull requests are welcome. This file lists what a change has to do so that it fits the rest of DWSIM. The
same rules hold for an extension, a plugin or a custom unit operation that you write outside this repository.

## Texts and translations

DWSIM runs in several languages, and its texts come from gettext catalogs in `locales/`. If your change adds
or changes a text that the user sees (a label, a button, a menu, a tooltip, a column header, a message in the
log, an error), follow these rules. `locales/README.md` explains the catalogs and the tool in full.

1. **English in the code:** Write the text in English. The English text is the key of the catalogs, so the
   text doesn't need a name of its own.
2. **Texts set in the code go through `L10n.T`:** `label.Text = L10n.T("Anderson Depth")`. The extractor
   also reads the AXAML files, the WinForms designer files and a literal assigned to a text property in a
   statement of its own (`label.Text = "Depth"`), but it doesn't read the literals of an object initializer
   (`New Label With {.Text = "Depth"}`). If you use `L10n.T` for every text that the code sets, you don't
   have to remember which forms the extractor reads.
3. **Whole sentences with placeholders:** Pass the values as placeholders of one text, as in
   `L10n.T("{0}: the column did not converge ({1}).", tag, ex.Message)`. If you build the sentence by
   concatenation or with `$"..."`, the extractor leaves it out, and a translator can't put the words in the
   order of their language. For a count, use `L10n.N("One file", "{0} files", n, n)`.
4. **The user's data stays as it is:** Don't pass tags, compound names, file names or numbers through
   `L10n.T`. If a control shows the user's data with a text that the catalogs may also carry, mark it with
   `UiTranslator.NoTranslate` (Avalonia) or `WinFormsTranslator.NoTranslate` (classic).
5. **A note for the translator:** If a text can be read in more than one way, put a comment that starts with
   `L10n:` on its line or on the line above it, for example `// L10n: the verb, not the noun`.
6. **Update the templates:** Run the tool from the root of the repository and commit what it changes in
   `locales/`:

   ```
   dotnet run --project tools/DWSIM.L10n -- extract
   dotnet run --project tools/DWSIM.L10n -- merge
   ```

   The `translations` workflow runs `extract --check` on every pull request that touches the sources, and it
   fails when a template lacks a text of the sources. You don't have to translate the new texts. The
   translators fill in the catalogs, and until then DWSIM shows the English text.

### Extensions

An extension that lives outside this repository keeps its own catalogs:

- Reference `DWSIM.Localization` and write the texts as above.
- Keep an `l10n.json` of your own (start from `locales/l10n.json`) with one domain named after the extension,
  and run the tool with `--config <your l10n.json>` to write `locales/templates/<domain>.pot` and
  `locales/<language>/<domain>.po`.
- Ship the `locales` folder next to the extension's assembly, and call
  `L10n.AddFolder(Path.Combine(<folder of the assembly>, "locales"))` when the extension loads, before it
  shows its first text. DWSIM then reads its catalogs together with its own.
