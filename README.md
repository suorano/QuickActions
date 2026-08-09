<div align="center">

<img src="docs/icon.png" width="96" alt="QuickActions logo"/>

# QuickActions · 快捷操作

**Configurable cascading right‑click menus that run your commands in the right terminal — inside the folder you clicked.**

可视化配置的右键级联菜单：在你右击的文件夹里，用指定终端一键执行命令。

`C# · WPF · .NET 7` · per‑user · portable · Windows 11 native menu

</div>

---

## Why / 解决什么问题

Building or configuring a project usually means the same chore every time: open a *specific* terminal → `cd` into the folder → type the *same* commands. QuickActions collapses that into one right‑click:

> **Windows 11:** right-click a folder → Quick Actions → grouped action list
>
> **Classic menu:** right-click a folder → Quick Actions → group → action

The folder‑in‑a‑terminal case is just one scenario — any "open program X here with arguments Y" flow can become a menu item.

## Features

- **Windows 11 native first-level menu** — no *Show more options*. Its flyout shows disabled group headings, separators, and the actions in each group; Windows 10 keeps the classic nested cascade.
- **Action types**: run a command in a terminal · run any executable · open the folder in Explorer · **create a new file** from an in‑app editor (filename + content + LF/CRLF — great for scripts, skips the new→rename→change‑extension dance).
- **Terminals**: `Cmd`, `PowerShell`, `pwsh`, `Windows Terminal`, `Git Bash`, and **first‑class MSYS2 / MinGW** (e.g. `mingw64.exe`).
- **Per‑action options**: enable/disable · note · confirm‑before‑run · window state (incl. *hidden/silent*) · environment variables · run‑as‑admin · custom icon · working directory.
- **Placeholders**: `{folder}`, `{folderName}`, `{parent}`, `{date}`, `{time}`.
- **Editor niceties**: one‑click per‑field **help text**, path **browse** buttons, **test‑run**, **duplicate**, **import/export**, icons in the menu, disable‑without‑delete.
- **Portable configuration**: `config.json` stays next to the exe and package registration is per-user. A locally self-signed build needs one administrator-approved certificate trust step; ordinary configuration changes do not need administrator rights.

## Screenshots

**Config GUI** — groups/actions tree on the left, a per‑field editor with one‑click help on the right:

![Config GUI](docs/screenshot-config.png)

**Legacy cascade / compatibility fallback** — grouped actions with custom icons:

![Right-click menu](docs/screenshot-menu.png)


## The MSYS2 / MinGW differentiator

Generic context‑menu tools struggle to "open `mingw64.exe` in this folder and run `make clean; make`", because:

- `mingw64.exe` **ignores an inline `-c` command** (it forwards args to a *login* shell) — it only accepts a **script path**.
- `msys2_shell.cmd`'s batch arg‑parser **mangles** quotes/semicolons in commands.

QuickActions handles both: when you point it at your `mingw64.exe`, it writes the command to a temporary `.sh` and launches the launcher with the working directory set, so the shell **lands in the clicked folder** (`CHERE_INVOKING`) with the correct `MSYSTEM` — no `cd`, no quoting pain. (Without a launcher it can also drive `mintty + bash` directly.)

## Install / Build

Requires the **.NET 7 Desktop Runtime** (end users) or the **.NET 7 SDK** (to build). Building the Windows 11 identity package also requires the Windows 10/11 SDK (`MakeAppx` and `SignTool`).

```powershell
# build both the WPF app and COM shell component
dotnet build .\QuickActions.sln -c Release

# protected framework-dependent single-file publish
powershell -ExecutionPolicy Bypass -File .\Packaging\Publish-Local.ps1 `
  -OutputDirectory .\publish
```

`Publish-Local.ps1` publishes through a staging directory, copies the executable and native menu component into the existing `publish` directory, and verifies that an existing `publish\config.json` is unchanged. Without signing arguments it intentionally leaves an unsigned MSIX that cannot be installed yet.

For the first local installation, open PowerShell **as administrator** and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Packaging\Install-LocalContextMenu.ps1 `
  -PublishDirectory .\publish
```

This one-time helper creates an end-entity code-signing certificate, adds only its public certificate to **Local Machine → Trusted People**, signs the package, registers the Windows 11 menu for the current user, removes obsolete compatibility entries, and verifies that `publish\config.json` was not changed. Lower-level certificate and package scripts remain available under `Packaging/` for CI or custom release workflows.

If `config.json` does not exist on a fresh build, registration still succeeds and the menu remains hidden until `QuickActions.exe` saves the first configuration.

### Portable use on another PC

After a signed publish, the complete `publish` directory also contains `首次使用-安装一级菜单.cmd`, its PowerShell helper, and the matching **public-only** `QuickActions.Local.cer`. Copy the whole directory to another Windows 11 x64 PC and double-click:

```text
首次使用-安装一级菜单.cmd
```

Accept the one UAC prompt. The helper checks or installs the required .NET Desktop Runtime through WinGet, imports the public certificate into **Local Machine → Trusted People**, registers the already-signed sparse package against the current portable directory, removes obsolete compatibility entries, refreshes Explorer, and verifies that an existing `config.json` was not changed. The target PC does not need Visual Studio, a .NET SDK, or a Windows SDK.

Keep all published files together. Because the sparse package points to the current folder, rerun `首次使用-安装一级菜单.cmd` after moving the portable directory. Never distribute a `.pfx` file or any private key; only the exported `.cer` belongs in the portable package.

For redistribution, sign with a production certificate and keep the PFX private. Its subject must match the manifest publisher (`CN=QuickActions`), or update both `Packaging/AppxManifest.xml` and `app.manifest` to the real publisher.

Local-machine trust requires administrator approval. Do not place the development certificate in **Trusted Root Certification Authorities**. A production CA-issued certificate does not need this development trust step.

## Usage

1. Run `QuickActions.exe` → edit groups/actions → **Save**.
2. Click **Apply to context menu**.
3. On Windows 11, right-click a folder or folder background → **Quick Actions** directly in the first menu. On Windows 10, use the classic cascade.

If the signed package or native component is missing, Apply reports the reason and installs the classic compatibility menu instead, so the commands remain usable under *Show more options*.

[Windows Explorer supports only one subcommand level for `IExplorerCommand`](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iexplorercommand-enumsubcommands); subcommands cannot own another submenu. Therefore the Windows 11 native flyout represents groups as non-clickable headings with separators instead of a third menu level. The classic compatibility menu can still use the original three-level cascade.

To uninstall the menu: **Remove from context menu** (or `QuickActions.exe --remove`).

### CLI

```
QuickActions.exe                 open the config GUI
QuickActions.exe --apply         write the context menu from the current config
QuickActions.exe --remove        remove the context menu
QuickActions.exe --run <id> <dir>  execute an action (used internally by the menu)
```

## How it works

- **Windows 11 native menu**: a .NET COM host implements `IExplorerCommand`; a signed sparse MSIX registers it for `Directory` and `Directory\Background`. The shell component reads the same `config.json` and exposes one submenu containing disabled group headings, separators, and enabled actions.
- **Compatibility menu**: Windows 10, drive roots, and failed native-package registration use the original `ExtendedSubCommandsKey` entries under `HKCU\Software\Classes`.
- **Single dispatcher exe**: each menu item runs `QuickActions.exe --run <actionId> "%V"`; the app looks the action up by id and executes it against `%V` (the clicked folder).
- **Portable config**: `config.json` lives next to the exe (deterministic, no `%APPDATA%` roaming/caching surprises); falls back to `%APPDATA%` if the exe folder isn't writable.

### Project layout

```
QuickActions/
├─ Models/        config data model (AppConfig / GroupConfig / FunctionConfig)
├─ Services/
│  ├─ ConfigStore.cs       config.json load/save/import/export
│  ├─ RegistryInstaller.cs native/legacy menu selection and removal
│  ├─ ModernContextMenuInstaller.cs sparse-package registration
│  ├─ ActionRunner.cs      execution (terminals, MSYS2, env vars, window mode…)
│  └─ Placeholders.cs      {folder} / {folderName} / {parent}
├─ ShellExtension/ Windows 11 IExplorerCommand COM component
├─ Packaging/      sparse MSIX manifest and signing scripts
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

- **File / drive** targets and a `{file}` placeholder.
- Drag‑drop ordering · multi‑step command sequences · run history / output capture.

---

## 中文说明

**一句话**：给文件夹加可配置的右键快捷操作，在该文件夹里用指定终端运行指定命令。Windows 11 直接显示在一级右键菜单，经典菜单保留“快捷操作 → 分组 → 功能”的级联结构。

**亮点**
- Windows 11 原生一级菜单：下一级使用不可点击的分组标题、分隔线和组内功能；Windows 10/兼容模式使用“分组 → 功能”级联菜单。
- 操作类型：终端执行命令 / 直接运行程序 / 资源管理器打开 / **新建文件**(弹窗编辑文件名+内容,支持 LF 换行,适合脚本,省掉新建→改名→改后缀)。
- 终端：Cmd、PowerShell、pwsh、Windows Terminal、Git Bash，以及**专门支持的 MSYS2 / MinGW**（如 `mingw64.exe`）。
- 每个功能可设：启用/禁用、备注、执行前确认、窗口状态（含隐藏静默）、环境变量、管理员运行、图标、工作目录。
- 占位符：`{folder}`、`{folderName}`、`{parent}`。
- 体验：每个输入框说明一键开关、路径浏览、测试运行、复制一条、导入导出、菜单带图标。
- 便携：配置保存在 exe 同目录，菜单包按用户注册。本地自签名版本首次安装需要管理员确认一次“本地计算机 → 受信任的人”证书信任，之后修改和应用配置无需管理员权限。

**MSYS2/MinGW 专门处理**：`mingw64.exe` 不吃内联 `-c`、`msys2_shell.cmd` 又会解析坏带引号/分号的命令；本工具把命令写进临时 `.sh` 再交给 `mingw64.exe`，并设好工作目录与 `CHERE_INVOKING`/`MSYSTEM`，自动停在右击的文件夹，命令里直接写 `make clean; make` 即可。

**使用**：使用带签名 `QuickActions.ContextMenu.msix` 的完整发布目录，打开 `QuickActions.exe` 配置 → 保存 → 应用到右键菜单。Windows 11 会直接显示在一级右键菜单；由于系统的 `IExplorerCommand` 不允许子命令再次拥有子菜单，分组在原生菜单中显示为灰色标题和分隔线，而不是第三级箭头菜单。Windows 10 使用经典级联菜单。原生包缺失或注册失败时，程序会说明原因并回退到「显示更多选项」里的兼容菜单。

**其他电脑绿色使用**：复制完整的 `publish` 文件夹，双击 `首次使用-安装一级菜单.cmd` 并确认一次管理员授权。脚本会检查或自动安装桌面运行库、信任随包附带的公开证书、注册当前目录的一级菜单并保护已有 `config.json`。目标电脑不需要 Visual Studio 或 Windows SDK；移动绿色目录后重新运行一次脚本即可。分发目录只能包含公开 `.cer`，不能包含 `.pfx` 或私钥。

## License

[MIT](LICENSE) © 2026 jichongqing
