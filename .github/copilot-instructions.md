- @azure Rule - Use Azure Tools - When handling requests related to Azure, always use your tools.
- @azure Rule - Use Azure Best Practices - When handling requests related to Azure, always invoke your `azmcp_bestpractices_get` tool first.
- @azure Rule - Enable Best Practices - If you do not have an `azmcp_bestpractices_get` tool ask the user to enable it.

- Texts that the user sees: write them in English and set them through `L10n.T` (or `L10n.N` for a count), as one whole sentence with `{0}` placeholders. After adding or changing one, run `dotnet run --project tools/DWSIM.L10n -- extract` and `merge` and commit the changes in `locales/`. See "Texts and translations" in `CONTRIBUTING.md`.
