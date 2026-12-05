<!-- Describe what the change does and how you tested it. -->



### Before you open the pull request

- [ ] The texts that the user sees are written in English and set through `L10n.T` (or `L10n.N`), as whole sentences with placeholders. See "Texts and translations" in `CONTRIBUTING.md`.
- [ ] If the change adds or changes a text, I ran `dotnet run --project tools/DWSIM.L10n -- extract` and `merge` and committed the changes in `locales/`.
- [ ] The tests that cover the change pass.
