# Contributing to RouterCode

Thanks for helping! RouterCode is GPL-3.0: your contributions are published under the same license.

## Building

You need Windows and the .NET 8 SDK.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

`build.ps1` first runs the **safety self-test** (`tests\RouterCode.SelfTest`) — permission checks, saved-permission
rules, blocked network addresses, text cleaning, sign-in and language files. If any check fails, nothing is built.
Please add a check there when you change anything that protects the user.

## Languages

Translations are JSON files in `src\RouterCode.Core\lang\` (English text → translation). To add or improve one:

1. Start RouterCode and type `/lang template` — it writes `lang\template.json` next to the exe with every text.
2. Translate the values; keep `{0}`-style placeholders, line breaks, `/commands`, file names and Markdown.
3. Save it as `xx.json` (your language code), check it with
   `python src\RouterCode.Core\lang\_check.py src\RouterCode.Core\lang\xx.json`, and send a pull request.

New interface texts are written in English in the code (`L.T("…")` / `L.F("…", …)`), with the German translation
added to the table in `src\RouterCode.Core\RouterCode\L.cs`.

## Pull requests

- Keep changes focused, and describe what you tested.
- Never commit keys, `routercode.json` or chat files (`.gitignore` already excludes them).
- Approval prompts and the permission rules are there to protect users — changes that weaken them won't be merged.
