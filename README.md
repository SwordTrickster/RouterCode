<p align="center"><img src="assets/routercode-logo.png" width="128" alt="RouterCode logo"></p>

# RouterCode 1.21.1

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)

RouterCode is a portable, OpenRouter-native coding agent for Windows with a Claude Code-style interface.
It reads, edits and runs commands in a project folder, with approval prompts for changes, and works with every
model on OpenRouter.

Created by **SwordTrickster** ([github.com/SwordTrickster](https://github.com/SwordTrickster)).

## Download and run

Download `RouterCode-<version>-portable.zip` from the [Releases](https://github.com/SwordTrickster/RouterCode/releases)
page, unpack it anywhere and start `routercode-gui.exe` — nothing to install. You need an
[OpenRouter](https://openrouter.ai) account and API key (or use *Sign in with OpenRouter*).

The exe isn't code-signed, so on first start Windows SmartScreen may say *"Windows protected your PC"* — click
*More info* → *Run anyway*. You can compare the file with the SHA-256 checksum on the release page, or build it
yourself from this source (see *Build*).

The app stores settings in `routercode.json` next to the executable. The API key is encrypted
for the current Windows account. `OPENROUTER_API_KEY` overrides the saved key.

## Connecting to OpenRouter

RouterCode runs on an OpenRouter API key. There are two ways to get one into the app (`/key`, `/login` or the
⋯ menu):

- **Paste a key** you created at [openrouter.ai/keys](https://openrouter.ai/keys) — the usual way.
- **Sign in with OpenRouter** (optional): RouterCode opens openrouter.ai in your browser; you sign in there and
  confirm, and OpenRouter creates a key named "RouterCode (date)" for this app — optionally with a spending limit
  (default $20) and an expiry. It's the standard OAuth PKCE sign-in: RouterCode never sees your password, the
  one-time code is only accepted together with a secret that never leaves the app, and it comes back to a listener
  on this PC only. You can delete the key on openrouter.ai at any time. If no browser opens, the dialog shows the
  address to open yourself.

Either way the key is saved encrypted for your Windows account. The **status bar** then shows what the key has
spent — *"$16.80 of $20.00 key limit left"* for a key with a limit, otherwise *"$3.20 this month"* — refreshed after each
reply; hover over it for today / this month / in total and the expiry date. The key limit is the key's own spending cap, not your balance: if your account has less credit, the key
stops earlier. Your whole account balance is on
[openrouter.ai/settings/credits](https://openrouter.ai/settings/credits) (OpenRouter only shows it to management
keys, which RouterCode deliberately doesn't use).

## Interface

- **Languages:** English, Deutsch, Français, Español, Italiano, Português, Nederlands, Polski, Türkçe, Русский,
  Українська, Srpskohrvatski (Latin script), 日本語, 한국어 and 简体中文. By default RouterCode follows the Windows display language; change it in Settings or
  with `/lang fr`, `/lang auto` or `/lang list` (RouterCode restarts, open chats are saved first). The model is
  asked to reply in your language unless you write in another one. The languages other than English and German
  are machine-translated — corrections are welcome (see *Adding a language*).

- `Enter` sends, `Shift+Enter` inserts a newline.
- `Esc` interrupts the current turn.
- **Modes** (button at the bottom right of the message box, per tab, never saved — new tabs start in Manual):
  *Manual* asks before edits and commands · *Accept edits* (`/edits`) applies file changes in the project
  without asking, commands still ask · *Auto* (`/auto`) runs edits and commands in the project without asking ·
  *Plan* (`/plan`) is read-only: the agent investigates and writes a plan, edits and commands are blocked.
  `Shift+Tab` only moves towards safety: Auto/Accept edits → Manual, Manual ↔ Plan. Anything outside the
  project, `.git`, network paths and RouterCode's settings always asks, in every mode.
- **Reasoning effort** (next to the mode button, or `/effort low|medium|high|default`) for models that support it.
- **Tabs and chat list:** open chats are tabs at the top (handy for comparing two chats); the list on the left
  holds every chat of the project, newest first, with search. Several chats can work at the same time and show
  *working…* or *new reply* in the list. The active chat has a ⑂ button there to branch it; right-click any chat
  for *Branch*, *Close (stays saved)* and *Delete*. Toggle the list with the ◧ button or `Ctrl+B`.
- While the agent works you can still use commands (`/settings`, `/model`, `/limit` …) and Settings; a new
  message stays in the box until the reply is done. `Stop` or `Esc` interrupts.
- Returning to RouterCode from another app scrolls to the newest message if anything arrived meanwhile.
- `Ctrl+L` starts a new conversation in the current chat.
- `Ctrl+T` starts a new chat, `Ctrl+W` closes the current one (it stays saved), `Ctrl+Tab` switches between open chats.
- `Ctrl+Shift+B` branches the current chat into a new one.
- `Ctrl+K` opens the model picker, `Ctrl+,` opens settings.
- `/accent lime` (default) uses *Lime / Purple*: lime in dark mode, purple in light mode.
  `/accent orange` switches to the orange style. Also in Settings.
- `Ctrl+Shift+L` toggles light/dark mode; the header sun/moon button and `/theme` do the same.
- The header uses OpenRouter's glyph (purple in light mode, lime in dark mode), and the theme is saved in `routercode.json`.
- `Up` / `Down` recalls previous prompts when the input is empty.
- `!command` runs a shell command yourself; the output is not sent to the model.
- Drop files or folders into the window to insert an `@path` mention.
- `/` opens the command palette: `/help`, `/model`, `/key`, `/status`, `/cost`,
  `/compact`, `/new`, `/resume`, `/branch`, `/branches`, `/tab`, `/folder`,
  `/auto`, `/manual`, `/web`, `/check`, `/settings`, `/logout`, `/exit`.
- Conversations are saved per project in `sessions\`, encrypted for your Windows account like the
  API key, and restored with `/resume`. Plain-text chats from 1.3 are encrypted on first start.
  A resumed chat asks again about `AGENTS.md` and keeps your current model.
- Use the `⑂` button in the chat list or `/branch` to create a branch; branches show ↳ in the list, and
  `/branches` lists all chats and branches with their branch point.

## Models and spending

- **Model picker** (`Ctrl+K`, the model button, or `/model`), laid out like OpenRouter's: one list with all
  chat models *and* image models (🖼), grouped by month. Filters: *Input* and *Output* (text, image, file, audio,
  video — Output: Image shows the image models), *Provider*, *Free*, *Reasoning*, and *Hide unavailable* (on by
  default: hides chat models without tool calling, which can't act as the agent). Sort by Newest, Price (low/high)
  or Context. Tabs: *All*, *★ Favourites* (star models with ☆) and *Recent* (your last chat and image models).
  Picking a chat model sets the agent's model; picking an image model sets the image model. The list is saved in
  `models-cache.json` next to the app, so the picker opens instantly and still works offline; it refreshes in the
  background once a day.
- **Image generation** (OpenRouter Images API — GPT Image, FLUX, Seedream, Gemini image …). They can't act as the
  coding agent; choose one in the model picker, or with `/image-model` (opens it on Output: Image). The chosen model becomes the main one.
  `/image a red fox in the snow` (optionally `/image 16:9 …`) shows the image in the chat with *Save as…*.
  The agent also has a `generate_image` tool that saves an image into the project (e.g. `assets/logo.png`):
  it asks first with the prompt, model and price (only *Auto* mode skips that, since each image costs money),
  follows the same folder rules as file writes, is blocked in *Plan* mode, and counts towards the spending limits.
  Returned data is only shown or saved if it really is a PNG, JPEG, WebP or GIF image.
- **Image mode** — choose an image model in the model picker and it becomes the main model (header and the
  welcome card show it):
  your messages go straight to the image model, with no coding agent in between. Follow-up messages edit the
  last image (it is sent along as a reference) if the model supports that; the strip above the input shows
  which image will be edited, and ✕ starts a new one. *Edit this image* on any image picks it as the one to edit.
  Stop / Esc cancels a generation. Image prompts and pictures (also from `/image` and the agent's tool) are saved with the chat, each picture
  as its own encrypted file in `sessions\`; a reopened chat shows them in order. Choosing a chat model again switches back to the agent.
- **Attachments in image mode:** *📎 Attach* (or drop image files into the window) adds your own pictures as
  references, e.g. a character sheet to extend in the same style. They show as thumbnails above the input (✕ removes
  one) and go along with your next message, together with the picture being edited, up to what the model accepts.
  Only real PNG/JPEG/WebP/GIF files up to 20 MB are attached. They're saved encrypted with the chat, shown in your
  message, and reused by Retry; Edit puts them back above the input. Other dropped files still become @mentions.
- **Transparent background** (image mode, for models that support it, e.g. GPT Image): asks for a PNG with an
  alpha-transparent background instead of hoping the prompt gets it.
- **Full-size preview:** click any picture (generated images, thumbnails in your messages, attachments) to open
  it in its own window at full resolution: *Fit* or *100 %* (one image pixel per screen pixel), zoom with + / −
  or Ctrl+mouse wheel, drag to move, a checkerboard behind transparent areas, and *Save as…*. Esc closes it.
- **Message actions** under each of your messages: ↻ *Retry* and ✎ *Edit* (your latest message: sends it again,
  or puts it back in the box — sending replaces it and its reply, ✕ cancels), ⧉ *Copy*, 🗑 *Delete* (removes the
  message and its reply from the chat and the saved history, after a confirmation). In image mode Retry/Edit use
  the same starting pictures again. In agent mode Retry and Edit first restore the files the agent changed.
- **Undo file changes (↶)** under any of your messages: puts every file the agent wrote or edited since that
  message back as it was (files it created are deleted), after a confirmation. The conversation stays as it is.
  Changes made by shell commands can't be tracked. The undo data is saved encrypted with the chat (up to 100 MB
  per chat), so ↶ still works after a restart; a new conversation or compacting clears it.
- **Changes card** after every reply that changed files: each file with *+added −removed*, expandable to a
  coloured diff (created, deleted and binary files are marked).
- **Pictures for chat models:** for models that can see images (Input: Image), paste a screenshot with `Ctrl+V`,
  use *📎 Attach* or drop picture files into the window. They go along with your message; Retry keeps them.
- **Task list:** for bigger jobs the agent keeps a checklist (*Tasks · 2/5 done*) above the message box and ticks
  items off as it works. ✕ hides it.
- **Context meter and compaction:** the status bar shows how much of the model's context the chat uses
  (e.g. *42k / 200k ctx · 21%*). From 80 % on, RouterCode summarises the chat before your next message, and
  between the agent's steps from 85 % on; `/compact auto off` turns that off. If a provider still answers
  "the prompt exceeds the context window" (some accept less than the model list says), RouterCode compacts and
  retries by itself. Long chats are summarised **in parts** that fit the model, each part with the summary so far
  (long tool outputs shortened, pictures named) — so even a chat that is already too long can be compacted with
  `/compact`. The **full chat is kept**: before compacting, RouterCode saves it as its own entry
  *"↳ title · before compaction"* in the chat list.
- **`/init`** lets the agent write `AGENTS.md`, a guide to the project for coding agents (build/test commands,
  structure, conventions). **`# note`** (a message starting with `# `) adds a line to `AGENTS.md` straight away.
- **Your own commands:** every Markdown file in `.routercode\commands\` of the project (or in `commands\` next to
  the app) becomes a slash command: `review.md` → `/review`. The file's text is sent as your message;
  `$ARGUMENTS` is replaced by what you type after the command.
- **Saved permissions:** approval cards offer *… in this project (saved)*, e.g. always allow `dotnet build` or
  edits in this project. `/permissions` lists them, `/permissions remove 2` and `/permissions clear` remove them.
- **Web pages:** the agent can read public web pages with `fetch_url` (you approve each site; sites can be allowed
  for the session or the project).
- **`/export`** saves the chat as a Markdown file.
- **Prompt caching:** for Claude and Gemini models RouterCode marks the system prompt and the latest messages
  as cacheable, so long chats get much cheaper; OpenAI, DeepSeek, Grok and others cache by themselves. The line
  under each reply shows how many tokens came from the cache.
- **Background commands:** the agent can start long-running commands (dev servers, watchers) with
  `run_command background=true`, read their output later and stop them. The approval card says so; `/jobs` lists
  them (`/jobs stop 2`), the status bar shows how many run, and they stop when RouterCode closes.
- **Pictures in the project:** `read_file` also opens PNG/JPEG/WebP/GIF files for models that can see images,
  e.g. to check `assets/logo.png`.
- **Several sub-agents at once** run side by side.
- **`/usage`:** spending today, the last 7 and 30 days, per day and per model (recorded on this PC from 1.18 on).
- **Zoom:** `Ctrl +` / `Ctrl −` / `Ctrl+0` or `/zoom 125`; remembered.
- **MCP servers** (Model Context Protocol, like in Claude Code): put them in `mcp.json` next to RouterCode (yours,
  always used) or in the project's `.mcp.json` / `.routercode\mcp.json` (RouterCode asks before starting a project's
  servers, like with `AGENTS.md`). Same format as Claude Code:
  `{"mcpServers": {"files": {"command": "npx", "args": ["-y", "@modelcontextprotocol/server-filesystem", "."]}}}`.
  Their tools appear to the agent as `mcp__server__tool`; every call asks first (with *always* for the session or
  the project). `/mcp` shows the servers and tools, `/mcp reload` restarts them. Servers on the internet work too
  (Streamable HTTP): `{"mcpServers": {"web": {"url": "https://example.com/mcp", "headers": {"Authorization":
  "Bearer ${MY_TOKEN}"}}}}` — `${VAR}` and `%VAR%` are taken from the environment, so tokens stay out of the file.
  Sign-in flows (OAuth in the browser) aren't supported; use a token.
- **Sub-agents:** the agent can hand a self-contained task (a wide search, research) to a sub-agent with
  `run_subagent`. It works with a fresh context and reports back in one message, which keeps the main chat small.
  *explore* sub-agents are read-only; *general* ones may edit and run commands with the usual approvals. Their tool
  calls show in the chat marked ⑂, their cost counts towards the chat, and ↶ undoes their file changes too.
- **Hooks** (like Claude Code's): commands in `hooks.json` next to RouterCode or `.routercode\hooks.json` in the
  project (asks first) that run on `PreToolUse`, `PostToolUse`, `UserPromptSubmit` and `Stop`, through `cmd.exe`.
  They get the event as JSON on stdin (`tool_name`, `tool_input`, `prompt` …). Exit code 2 blocks the tool call or
  the message, with stderr as the reason; what a `PostToolUse` hook prints goes to the model with the result, and
  what a `UserPromptSubmit` hook prints is added to your message. Example:
  `{"hooks": {"PostToolUse": [{"matcher": "write_file|edit_file", "command": "dotnet format --verify-no-changes"}]}}`.
  `/hooks` shows them, `/hooks reload` reads the files again.
- **Taskbar flash** when a reply or picture finishes while RouterCode is in the background.
- **Status bar** shows the current model's price per million tokens (input/output).
- **Spending limits:** Settings or `/limit session 2`, `/limit day 5`, `/limit off`. The session limit
  covers all tabs until RouterCode closes; the daily limit resets at midnight. You are warned at 80 %, and no
  new request is sent once a limit is reached (one reply can go slightly over, since its cost is only known
  when it finishes).
- **Fallback models:** Settings or `/fallback add vendor/model` (up to 3, tried in order). If your model is
  down, rate-limited or refuses, OpenRouter answers with the next one, billed at that model's price;
  RouterCode tells you when that happens.

## OpenRouter features

- Model picker with all models, context size and per-million-token pricing; price sorting uses input + output
  price, and models with unknown or variable pricing go last. The sort is remembered.
- `:online` web-search variant via `/web` or the model id.
- Provider routing in Settings: default, price, throughput or latency.
- Key/credit check, token counts and session cost in the status bar.
- `AGENTS.md`, `CLAUDE.md` and `ROUTERCODE.md` support with explicit trust prompts.

## Adding a language

1. `/lang template` writes `lang\template.json` next to `routercode-gui.exe`: every interface text in English
   with an empty translation.
2. Fill in `code` (e.g. `sv`), `language` (e.g. `Svenska`), `englishName`, `translators` (your name — shown under
   *About*) and the translations. Keep placeholders such as `{0}` and `{1:N0}`, line breaks, `/commands`,
   file names and `**Markdown**` as they are. Empty entries stay English.
3. Save it as `lang\sv.json` (the language code as the file name) and choose the language in Settings.

A file for a language RouterCode already ships (e.g. `lang\fr.json`) corrects or completes it; entries you
leave out keep the shipped translation. To ship a language with RouterCode, put the file into
`src\RouterCode.Core\lang\` and check it with `python src\RouterCode.Core\lang\_check.py xx.json`.

## License

RouterCode is free software: you can redistribute it and/or modify it under the terms of the
**GNU General Public License, version 3** ([`LICENSE`](LICENSE)). In short: use it, share it and change it as you
like — but if you pass it on, changed or not, pass on the source code under the same license and keep the credits.
It comes with **no warranty**.

Copyright © 2026 SwordTrickster. Third-party components and their licenses are listed in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## About and credits

*About RouterCode* (⋯ menu or `/about`) shows the version, the credits and the languages.

- **Created by SwordTrickster** — [github.com/SwordTrickster](https://github.com/SwordTrickster). Developed with the help
  of Claude (Anthropic) and Ergo (Amazon).
- **Built with** Avalonia UI, .NET 8, SkiaSharp/HarfBuzzSharp (all MIT) and the Model Context Protocol (MIT).
- AI models are reached through [OpenRouter](https://openrouter.ai) with your own API key. RouterCode is an
  independent project and not affiliated with OpenRouter, Anthropic or any model provider.

## Build

Requires the .NET 8 SDK.

```powershell
.\build.ps1
```

The solution is `RouterCode.sln`; the UI is in `src\routercode-gui`, and the agent/API/tools
code is in `src\RouterCode.Core`. `build.ps1` runs the safety self-test (`tests\RouterCode.SelfTest`) first and
stops if a check fails; the result is `publish\routercode-gui.exe`. See [`CONTRIBUTING.md`](CONTRIBUTING.md) for
contributing, including translations.

## Safety

Reads inside the project are automatic. Writes, edits and commands ask first unless
auto-accept is enabled. Access outside the project, `.git`, network/device paths and
RouterCode's own settings always asks. Approvals are deliberately delayed and non-focusable
so a stray click or keypress cannot approve an action. Auto-accept is per tab and never saved.
Saved permissions only cover the project folder: a saved command permission covers commands starting with
the same words and is never used for commands that chain, redirect or substitute (`&`, `|`, `;`, `>`, `$`, …).
`fetch_url` only reaches public addresses: this PC, the local network and other private addresses are blocked
(checked on every connection, also after redirects), and page text is passed to the model as untrusted data.
MCP servers and hooks run programs on your PC: a project's `mcp.json` / `hooks.json` is only used after you allow
it (again whenever it changes), and every MCP tool call asks first unless you allowed it.
If `ROUTERCODE_BASE_URL` points anywhere but OpenRouter, every tab and the status bar say so.
