<div align="center">

<img src="docs/icon.png" width="96" alt="QuickActions logo"/>

# QuickActions · 快捷操作

**Configurable cascading right‑click menus that run your commands in the right terminal — inside the folder you clicked.**

可视化配置的右键级联菜单：在你右击的文件夹里，用指定终端一键执行命令。

`C# · WPF · .NET 7` · per‑user · portable · no admin required

</div>

---

## Why / 解决什么问题

Building or configuring a project usually means the same chore every time: open a *specific* terminal → `cd` into the folder → type the *same* commands. QuickActions collapses that into one right‑click:

> **Right‑click a folder → Quick Actions → (group) → (action)**

The folder‑in‑a‑terminal case is just one scenario — any "open program X here with arguments Y" flow can become a menu item.

## Features

- **Nested cascading menu** (root → groups → actions), built entirely from a **GUI** — no manual registry editing.
- **Action types**: run a command in a terminal · run any executable · open the folder in Explorer · **create a new file** from an in‑app editor (filename + content + LF/CRLF — great for scripts, skips the new→rename→change‑extension dance).
- **Terminals**: `Cmd`, `PowerShell`, `pwsh`, `Windows Terminal`, `Git Bash`, and **first‑class MSYS2 / MinGW** (e.g. `mingw64.exe`).
- **Per‑action options**: enable/disable · note · confirm‑before‑run · window state (incl. *hidden/silent*) · environment variables · run‑as‑admin · custom icon · working directory.
- **Placeholders**: `{folder}`, `{folderName}`, `{parent}`, `{date}`, `{time}`.
- **Editor niceties**: one‑click per‑field **help text**, path **browse** buttons, **test‑run**, **duplicate**, **import/export**, icons in the menu, disable‑without‑delete.
- **Portable**: config is stored next to the exe; menu is registered per‑user (`HKCU`) — **no admin, no installer**.

## Screenshots

**Config GUI** — groups/actions tree on the left, a per‑field editor with one‑click help on the right:

![Config GUI](docs/screenshot-config.png)

**Right‑click cascade** (Win11 → *Show more options*) — grouped actions with custom icons:

![Right-click menu](docs/screenshot-menu.png)


## The MSYS2 / MinGW differentiator

Generic context‑menu tools struggle to "open `mingw64.exe` in this folder and run `make clean; make`", because:

- `mingw64.exe` **ignores an inline `-c` command** (it forwards args to a *login* shell) — it only accepts a **script path**.
- `msys2_shell.cmd`'s batch arg‑parser **mangles** quotes/semicolons in commands.

QuickActions handles both: when you point it at your `mingw64.exe`, it writes the command to a temporary `.sh` and launches the launcher with the working directory set, so the shell **lands in the clicked folder** (`CHERE_INVOKING`) with the correct `MSYSTEM` — no `cd`, no quoting pain. (Without a launcher it can also drive `mintty + bash` directly.)

## Install / Build

Requires the **.NET 7 Desktop Runtime** (end users) or the **.NET 7 SDK** (to build).

```powershell
# build
dotnet build -c Release

# single-file publish (framework-dependent)
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

> Not code‑signed — Windows SmartScreen may warn on first run (*More info → Run anyway*).

## Usage

1. Run `QuickActions.exe` → edit groups/actions → **Save**.
2. Click **Apply to context menu**.
3. Right‑click any folder → **Show more options** (Win11 legacy menu / `Shift+F10`) → **Quick Actions**.

To uninstall the menu: **Remove from context menu** (or `QuickActions.exe --remove`).

### CLI

```
QuickActions.exe                 open the config GUI
QuickActions.exe --apply         write the context menu from the current config
QuickActions.exe --remove        remove the context menu
QuickActions.exe --run <id> <dir>  execute an action (used internally by the menu)
```

## How it works

- **Cascading menu without a COM shell extension**: nested `ExtendedSubCommandsKey` keys under `HKCU\Software\Classes\Directory\shell` (+ `Directory\Background`, `Drive`). Regenerated from config on every *Apply*.
- **Single dispatcher exe**: each menu item runs `QuickActions.exe --run <actionId> "%V"`; the app looks the action up by id and executes it against `%V` (the clicked folder).
- **Portable config**: `config.json` lives next to the exe (deterministic, no `%APPDATA%` roaming/caching surprises); falls back to `%APPDATA%` if the exe folder isn't writable.

### Project layout

```
QuickActions/
├─ Models/        config data model (AppConfig / GroupConfig / FunctionConfig)
├─ Services/
│  ├─ ConfigStore.cs       config.json load/save/import/export
│  ├─ RegistryInstaller.cs cascading-menu registry generation / removal
│  ├─ ActionRunner.cs      execution (terminals, MSYS2, env vars, window mode…)
│  └─ Placeholders.cs      {folder} / {folderName} / {parent}
├─ Converters/    enum→visibility (editor swaps fields by type)
├─ App.xaml(.cs)  entry point + CLI routing + single-instance
└─ MainWindow.*   config GUI (tree + per-field editor)
```

## Compared to existing tools

Honest take — this isn't the first context‑menu editor:

| Tool | Niche |
|---|---|
| **FileMenu Tools**, **Open++** | Mature, general custom context‑menu commands (conditions, file‑type filters, many built‑ins). |
| **Windows Terminal / "Git Bash Here"** | Only *open a terminal* — they don't run your command or offer grouped, configurable actions. |
| **QuickActions** | GUI‑configured grouped actions with **first‑class MSYS2/MinGW** support and per‑action terminal/env/confirm/window options. Tailored to dev/build workflows. |

## Roadmap

- Win11 **native top‑level** menu (`IExplorerCommand` + MSIX sparse package) — no "Show more options".
- **File / drive** targets and a `{file}` placeholder.
- Drag‑drop ordering · multi‑step command sequences · run history / output capture.

---

## 中文说明

**一句话**：给文件夹加可配置的右键级联菜单 —— 右击 → 快捷操作 → 分组 → 功能，在该文件夹里用指定终端跑指定命令。全程图形界面配置，免手改注册表、免管理员。

**亮点**
- 任意层级级联菜单（分组 → 功能），界面配置。
- 操作类型：终端执行命令 / 直接运行程序 / 资源管理器打开 / **新建文件**(弹窗编辑文件名+内容,支持 LF 换行,适合脚本,省掉新建→改名→改后缀)。
- 终端：Cmd、PowerShell、pwsh、Windows Terminal、Git Bash，以及**专门支持的 MSYS2 / MinGW**（如 `mingw64.exe`）。
- 每个功能可设：启用/禁用、备注、执行前确认、窗口状态（含隐藏静默）、环境变量、管理员运行、图标、工作目录。
- 占位符：`{folder}`、`{folderName}`、`{parent}`。
- 体验：每个输入框说明一键开关、路径浏览、测试运行、复制一条、导入导出、菜单带图标。
- 便携：配置存在 exe 同目录；菜单写入 `HKCU`（每用户、免管理员）。

**MSYS2/MinGW 专门处理**：`mingw64.exe` 不吃内联 `-c`、`msys2_shell.cmd` 又会解析坏带引号/分号的命令；本工具把命令写进临时 `.sh` 再交给 `mingw64.exe`，并设好工作目录与 `CHERE_INVOKING`/`MSYSTEM`，自动停在右击的文件夹，命令里直接写 `make clean; make` 即可。

**使用**：打开 `QuickActions.exe` 配置 → 保存 → 应用到右键菜单。Win11 在「显示更多选项」(`Shift+F10`) 里。

## License

[MIT](LICENSE) © 2026 jichongqing
