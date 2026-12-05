# Instructions for coding assistants

Follow `CONTRIBUTING.md`. In particular, every text that the user sees is written in English and set through
`L10n.T` (or `L10n.N` for a count), as one whole sentence with `{0}` placeholders, never built by
concatenation or with `$"..."`. After adding or changing such a text, run
`dotnet run --project tools/DWSIM.L10n -- extract` and `merge` and commit the changes in `locales/`. The
section "Texts and translations" of `CONTRIBUTING.md` has the details.
