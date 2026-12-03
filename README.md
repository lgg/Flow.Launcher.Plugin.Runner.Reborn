<div align="center">

<img src="Flow.Launcher.Plugin.Runner.Reborn/Images/reborn.png" width="88" height="88" alt="Plugin Runner Reborn logo">

<h1>Plugin Runner Reborn</h1>

**Your shortcuts. Your monitors. Your workflow.**

Launch apps, scripts and custom commands from [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher).  
Choose exactly how they start — and which display they should open on.

Maintained by [@lgg](https://github.com/lgg).

[![Try the test build](https://img.shields.io/badge/TRY%20THE%20TEST%20BUILD-6254d9?style=for-the-badge)](#installation)

[![Version v3.0.1](https://img.shields.io/badge/version-v3.0.1-6254d9)](CHANGELOG.md)
[![MIT license](https://img.shields.io/badge/license-MIT-blue)](License.txt)
![Platform Windows](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078d4)
![Flow Launcher 2.1.4+](https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-6254d9)
[![v3.0.0 baseline coverage 100%](https://img.shields.io/badge/v3.0.0%20baseline%20coverage-100%25-brightgreen)](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248)
[![v3.0.0 baseline tests 5243 passed](https://img.shields.io/badge/v3.0.0%20baseline%20tests-5243%20passed-brightgreen)](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248)

[Features](#features) · [Installation](#installation) · [Migration](#migrate-from-plugin-runner) · [Configuration](#configure-commands) · [Window placement](#window-placement) · [Testing](#testing) · [Development](#development-and-release)

</div>

---

> **v3.0.1 — desktop acceptance fixes, pending fresh validation.** Previous v3.0.0 baseline: The [Windows diagnostic run](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248) passed all 5,243 checks, with 100% measured line, branch and reported-method coverage in both assemblies. Only the WPF-generated reflection bridge is explicitly excluded. Physical multi-monitor, UAC, actual Flow Launcher installation and Windows 10/11 acceptance are still pending. No public release or Plugin Store listing yet.

## Features

| Feature | What it does |
| --- | --- |
| **Custom shortcuts** | Launch desktop apps, scripts, PATH executables, URLs and registered protocols. |
| **Multi-monitor placement** | Choose the launcher monitor, mouse monitor, primary display, specific display or system default per command. |
| **Existing windows** | Optionally move an already-running single-instance application, using conservative identity checks. |
| **Administrator mode** | Use standard Windows UAC, including a standalone elevated helper for placement and batch launches. |
| **Flexible arguments** | Case-insensitive aliases, Windows quoting, positional placeholders, wildcard arguments and duplicate alias ranking. |
| **Working directory** | Explicit paths, environment variables, executable directory and the foremost File Explorer folder. |
| **Console visibility** | Hide intermediate .cmd/.bat consoles while retaining the target GUI. |
| **Custom icons** | Automatic, custom or default icons, preview and portable local icon storage. |
| **Safe migration** | Import original Runner settings without modifying the source; edit, filter, reorder and save commands. |

## Compatibility

Target: Flow Launcher **2.1.4 or later**, Windows 10/11 x64. The plugin aligns with Flow's .NET 9 host and SDK 5.3.2; a standalone elevated helper targets .NET 10 LTS and ships its own runtime. The older Flow 1.x host is not targeted by v3.0.0. Windows 10 22H2 compatibility is a validation requirement, not yet a tested claim. .NET 9 reached end of Microsoft support on 2026-11-10; the in-process plugin cannot switch to .NET 10 until the host supports it. The separate helper can be kept on an LTS runtime independently.

## Installation

### Test build (before public release)

1. Open [GitHub Actions](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions) and locate the latest successful **Hosted test package** run for v3.0.1. Sign in to GitHub to download its `runner-reborn-test-package` artifact.
2. Extract the **outer artifact ZIP** to a local folder. Keep the inner `Flow.Launcher.Plugin.Runner.Reborn.zip` intact (do not extract it for installation). The artifact also includes SHA-256 metadata.
3. In Flow Launcher 2.1.4 or later, type `pm install C:\Temp\Flow.Launcher.Plugin.Runner.Reborn.zip` using the actual local path of the inner ZIP. Select the install result. Restart Flow if needed.
4. Open Settings → Plugins → **Plugin Runner Reborn**. Confirm version **3.0.1**, author **lgg (@lgg)** and action keyword `r`.
5. Import existing commands if desired, then disable the original Runner only after checking the new plugin's settings. See [migration](#migrate-from-plugin-runner) and [manual testing](#testing).

The test package is for local acceptance, not a public release. The diagnostic runner does not satisfy the dedicated-runner release gate.

### Public installation (after release)

- After Plugin Store approval: `pm install Plugin Runner Reborn`.
- Before store approval, when a public release exists: `pm install <URL or local path to Flow.Launcher.Plugin.Runner.Reborn.zip>` from [Releases](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases).

## Migrate from Plugin Runner

1. Back up the existing Runner settings before uninstalling anything.
2. Install Reborn alongside the original, then open Reborn's settings and choose **Import**.
3. The file picker attempts to find the original `Wox.Plugin.Runner/Settings.json`. For a standard installation, look under `%APPDATA%\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json`. For portable Flow, look under its `UserData\Settings\Plugins\Wox.Plugin.Runner` directory.
4. Select the JSON file (both the legacy commands array and the Commands object are understood). Review imported entries and Save. Duplicate identical commands are skipped; distinct commands sharing an alias are retained.
5. Configure Reborn's action keyword in Flow (default `r`). If the old plugin used a global/empty action keyword, reproduce that Flow setting manually. Disable the old plugin to avoid duplicate results before enabling the same keyword globally.
6. Keep the backup until real-world verification is complete. Malformed/incomplete entries and identical duplicates skipped by import are counted in its summary. The configuration has an 8 MB size limit; it is checked before saving. Text containing unpaired UTF-16 surrogates is rejected before the host storage is called, rather than silently replacing characters in saved settings. Missing files are preserved and reported, not removed; update paths on the new machine as needed. The old settings file is never overwritten by import.

The independent plugin ID is `B84A2F8D94C7428FADB32642E1805B61`. This is not an in-place update of the upstream plugin.

## Configure commands

Open Flow settings → Plugins → Plugin Runner Reborn. Add or select a command, configure its shortcut and execution settings, and save with the button or Ctrl+S.

| Shortcut | Executable/path | Arguments | Administrator | Placement |
| --- | --- | --- | --- | --- |
| t | wt.exe | -w new | No | Same monitor as Flow Launcher |
| ta | wt.exe | -w new | Yes | Same monitor as Flow Launcher |
| d | taskmgr.exe | | No | Same monitor as Flow Launcher |
| da | taskmgr.exe | | Yes | Same monitor as Flow Launcher |
| g | https://google.com | | No | System default |
| gh | https://github.com | | No | System default |

With keyword `r`, type `r t`. With the global action keyword, type `t`. These are example settings, not commands added automatically. Existing aliases, including user-configured URLs or other apps, are preserved by migration. Structurally invalid entries already present in host settings remain editable there but are excluded from search results. Unresolved or offline executable paths are still searchable, so users can launch them when they become available.

### Window Placement

| Mode | Behavior |
| --- | --- |
| System default | Leave all window positioning to Windows (default for old and new commands). |
| Same monitor as Flow Launcher | Capture the visible launcher monitor when querying and again at selection; retain the result snapshot if the launcher has already hidden. |
| Monitor with mouse cursor | Use the monitor under the cursor when the command is selected. |
| Primary monitor | Use the Windows primary display. |
| Specific monitor | Select a display; refresh the picker when topology changes. |

Display interface identities are preferred over display numbers. Labels include the display name and resolution; disconnected saved targets remain visible in the picker. If the saved specific monitor cannot be found, Reborn falls back to the primary display. For Flow monitor mode, prefer the visible launcher, then the query snapshot, then the window handle/cursor; if none can be resolved, use system placement. Window relocation preserves the window state and size where practical, clamps oversized windows to the destination work area, and checks whether the window reached the selected monitor. It does not intentionally focus other windows.

Enable **Move existing window if already running** for commands that activate an existing single-instance app. Reborn correlates candidates using process identity, creation time, child relationships, window handles, foreground activation and known app-broker identities. In-process launches of the same application supersede older pending relocation requests according to invocation order (including slow path/Explorer preparation); separately elevated helper processes retain best-effort correlation. If monitor capture or snapshot creation fails, launch still proceeds without relocation. Ambiguous matches are skipped rather than guessing. Concurrent activation of another window belonging to the very same application can still be ambiguous; the design is deliberately best effort. Window discovery is bounded to approximately eight seconds. Explorer COM discovery runs on a separate STA thread and falls back after two seconds. On Windows 11 the Shell API may not identify the active tab of a multi-tab Explorer window. For the standard Windows Terminal app execution alias, an explicit `-w new`, `--window=new`, or negative signed 32-bit window ID among recognized leading global options receives the native `--pos` option when the caller has not already specified a position; the generic relocation logic remains available. Such a request does not opt into relocation of old Terminal windows. Version-dependent negative numeric prefixes and out-of-range IDs also disable existing-window relocation without injecting a native hint; the reserved name `new` is case-sensitive. Ambiguous or unrecognized leading global options also disable existing-window relocation; native hints are never injected into ambiguous requests. Global options are inspected across semicolon-separated Terminal commands, including separators attached to an argument; escaped semicolons remain literal. An explicitly supplied position is kept in the startup arguments; the configured monitor remains the best-effort relocation target. Task Manager and other applications use the generic relocation path. See [Terminal command-line options](https://learn.microsoft.com/en-us/windows/terminal/command-line-arguments). No application-specific guarantee is made before manual verification.

### Administrator execution

If **Run as Administrator** is enabled for a command with placement or a .cmd/.bat target, Reborn asks Windows to elevate a narrow standalone helper. It launches only the supplied executable and uses the same bounded window discovery logic. It does not accept arbitrary window handles, run a persistent privileged service, change UAC, store credentials or elevate the whole launcher. The UAC dialog may identify the helper rather than the final application. With System default and a non-batch target, ordinary elevated launch is retained.

If the helper is missing, the plugin warns and falls back to direct elevation with a visible intermediate console when possible. A batch command with dynamic environment values is rejected instead of losing those values. Applications which self-elevate even without the administrator setting, such as some Task Manager configurations, can refuse movement across integrity boundaries. Reborn never silently elevates those commands; use an explicitly configured administrator command if appropriate. Canceling UAC leaves the command unexecuted. A different admin account, protected windows, brokered processes or applications enforcing their own placement can limit behavior.

### Working directories and paths

Full paths can be quoted; environment variables are expanded. Bare executable names are resolved through trusted absolute system/PATH directories and PATHEXT. Registered URL/protocol commands use Windows shell execution. Explicit relative executable paths such as `./tool.exe` or `subdir/tool.exe` can be resolved against the configured absolute working directory. Bare names never implicitly search the working directory (including `{explorer}`), so a similarly named file in an open folder cannot shadow a system/PATH command. Use an explicit relative path or full path for a local script. Registered Windows App Paths are also considered. A blank working directory uses the resolved executable's folder when possible; a relative working directory is resolved against that folder. `{explorer}` selects the foremost filesystem Explorer location, falling back to the executable directory if none is found. An unavailable configured directory produces a warning and a safe fallback. A non-file URI or a relative path that cannot be normalized is reported as unavailable instead of preventing a valid target from launching.

### Arguments

Use double quotes for a single argument containing spaces. Windows-style backslash/quote escaping is supported; apostrophes remain literal.

| Arguments template | Query after shortcut | Effect |
| --- | --- | --- |
| `-h {0} -p {1}` | `"my server" 22` | Two positional values |
| `{*}` | `hello "two words"` | Forward all terms separately |
| `"{*}"` | `hello world` | Join all terms into one quoted argument |
| `/play "{0}"` | `https://example.com/video` | Preserve URL as one value |
| `{0} {1}` | `hello` | Missing second value expands to empty text |

Indexing starts at zero. Missing unquoted placeholders expand to no text; a placeholder inside literal quotes leaves an empty quoted argument. The plugin does not infer which adjacent switches should be omitted. For a switch requiring a value, provide it or use a separate template with the same shortcut; exact argument count is preferred, then a matching finite template, then wildcard. Explicit empty input `""` remains an empty argument. Literal static script braces are allowed; double braces escape placeholder-like literals. Invalid positional expressions produce a clear error. For normal Windows argv, the plugin renders each dynamic argument token once, including adjacent placeholders. Static tokens without substitutions remain unchanged; programs with custom command-line parsers may differ.

Shell-specific programs (cmd, PowerShell, scripts) have their own escaping rules; command templates are user-defined shell commands, not a safe way to interpolate untrusted external input. For direct .cmd/.bat targets, dynamic values are passed through per-launch environment variables with delayed expansion disabled and quoting for shell metacharacters. Dynamic batch values containing comma, semicolon or equals are also quoted, because cmd treats these as positional parameter delimiters. Embedded double quotes, line breaks or malformed UTF-16 in dynamic batch values are rejected rather than guessed or silently replaced. Valid Unicode values use the same validation for ordinary and elevated launches. The `RUNNER_REBORN_ARG_*` and `RUNNER_REBORN_BATCH_FILE` environment names are reserved; inherited values are removed and references to them in static templates are rejected. Static templates and script-internal reparsing remain the author's responsibility; use direct executables for unrestricted Windows argv.

### Hide console and icons

**Hide console window** applies to .cmd/.bat paths. A no-console cmd process is used for standard launches and through the elevated helper for administrator launches; all non-elevated batch commands use the same explicit cmd wrapper even when the console is visible. An elevated batch command with dynamic arguments requires the packaged helper; other GUI applications and terminal executables are not hidden by this setting. Programs that deliberately create their own console are outside this guarantee.

Choose Automatic, Custom or Default icon. Browse accepts PNG, ICO and EXE. Image files are checked before pixel decoding (maximum 16 MB and 4096×4096 pixels); selected icons are normalized to a PNG no larger than 512×512 and copied to portable storage. Browsed icons are copied into the plugin settings directory under Icons with content-based filenames, so they survive plugin updates. Backup the Icons directory together with Settings.json. A missing or unreadable custom icon falls back to the Reborn icon. Absolute or environment-expanded paths may also be entered manually. Direct remote icon paths fall back to the default icon to avoid blocking search; an explicit Browse operation can copy a remote icon into local settings. Automatic icon lookups are cached briefly and skip network paths; execution resolves paths independently.

## Troubleshooting

- Wrong monitor: imported legacy commands retain System default unless you explicitly select **Same monitor as Flow Launcher** and Save. Refresh display selection and enable existing-window relocation if appropriate. Check Flow's logs for placement diagnostics.
- No window moved: verify the command starts a visible desktop app; protected/ambiguous/brokered windows may be skipped.
- Task Manager or elevated Terminal: test both ordinary and explicit administrator commands; do not bypass UAC.
- Missing executable: check the resolved path and PATH; for Windows Terminal ensure the app execution alias is enabled.
- Old and new commands both appear: disable the original Runner or give the plugins different action keywords.
- Command does not launch: check the argument template, working directory and Windows error shown by the launcher.

## Testing

The [automated Windows report](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/46747359248) measured the production plugin and helper separately.

| Metric | Plugin | Placement Helper |
| --- | ---: | ---: |
| Lines | 2,594 / 2,594 (100%) | 1,241 / 1,241 (100%) |
| Branches | 2,726 / 2,726 (100%) | 1,568 / 1,568 (100%) |
| Reported methods | 486 / 486 (100%) | 217 / 217 (100%) |
| Passing xUnit tests | 3,184 | 1,762 |

Additionally, 297 PowerShell contract checks passed. There were no failed or skipped xUnit tests. Coverage is not proof of correct behavior on every desktop configuration.

For local acceptance, first verify installation and migration, then try Terminal (`t`, `ta`), Task Manager (`d`, `da`), Happ and existing-window relocation across your monitors. Test all five placement modes, UAC cancellation, arguments, console hiding, icons and settings persistence. See the [complete manual checklist](docs/manual-testing.md) and [coverage history](docs/coverage-gap-followup.md).

## Development and release

See [boundary and regression audit](docs/pre-ci-boundary-audit.md), [final pre-CI regression audit](docs/final-pre-ci-audit.md), [deep code audit](docs/deep-code-audit.md), [pre-CI implementation audit](docs/pre-ci-audit.md), [development and release gates](docs/development.md), [manual verification](docs/manual-testing.md), [changelog](CHANGELOG.md) and [Plugin Store submission draft](docs/plugin-store-manifest.json). GitHub Actions are manually dispatched and restricted to an explicitly authorized dedicated Windows self-hosted runner. No automatic builds or publications from pushes or pull requests; both workflows require the dedicated runner name and label and explicit authorization. There is no GitHub-hosted fallback in the release-validation workflow. Separately authorized, isolated hosted diagnostics may measure coverage or produce a test package; they never authorize publication.

<details>
<summary>Additional implementation details and edge cases</summary>

Window placement is best-effort for executable and batch targets. For URL/protocol, shortcut and document launches, relocation is limited to a newly activated window owned by the exact newly started process returned by Windows Shell; existing browser windows and unrelated handlers are not moved. Superseded in-process invocations omit the native Terminal positioning hint where cancellation is detected before launch; already issued launch/Win32 requests cannot be recalled.

Latest source review: [pre-CI ordinary/elevated placement parity audit](docs/pre-ci-elevation-regression-audit.md).

When importing a configuration from another Reborn profile, local relative icon assets are resolved beside the imported Settings.json and copied into the current profile. Missing or inaccessible custom icons (including absolute references) are reported for newly imported commands; network-backed assets are not copied automatically. Local relative icons are copied before attempting to serialize a fallback reference. If a relative icon cannot be safely resolved or its source cannot be represented losslessly and copying fails, its reference is cleared (the command and custom icon mode are retained); select the icon again after import. The source settings file is not modified.

Explorer-derived working directories and selected icon files are treated as literal paths, including percent-delimited filename text. Configured working directories also accept local file URIs.

If a requested working directory is unavailable, the launcher and elevated helper prefer the accessible target directory, then Windows' default directory behavior; an unavailable requested directory is reported. cmd.exe does not support UNC current directories: a batch command uses an accessible local target directory if possible and reports the fallback; when no such directory is available, specify an accessible local or mapped drive directory instead. A UNC batch file can still be launched from a valid drive-based directory. Elevated batch launch parameters are checked before UAC.

The executable and directory browse dialogs preserve selected literal filenames containing percent signs using file URIs, and retain significant outer whitespace with quotes. Extended/device namespace paths containing percent signs that cannot be represented losslessly as ordinary file URIs are rejected with an explicit error instead of being silently rewritten. Manually entered path templates retain environment-variable expansion.

Both ordinary and elevated launches add optional native Terminal coordinates only after their own successful window snapshot. If hint preparation or validation fails, original arguments remain intact. A superseded elevated request detected before helper launch uses no requested monitor.

**Runtime lifecycle (2026-12-01):** Flow Launcher 2.1.4 remains the current stable host and uses .NET 9; Microsoft ended .NET 9 servicing on November 10, 2026. Reborn retains host compatibility rather than forcing an incompatible in-process target. The separate helper uses .NET 10 LTS. See [development and release gates](docs/development.md) and [Microsoft support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core).

</details>

## Credits and license

MIT licensed; see [License.txt](License.txt). Independent fork maintained by [@lgg](https://github.com/lgg).

This project is derived from Jesse Barocio's [original Wox Runner](https://github.com/jessebarocio/Wox.Plugin.Runner), Serge Baranov's [fork](https://github.com/CrazyCoder/Wox.Plugin.Runner), and jjw24's [Flow Launcher port](https://github.com/jjw24/Wox.Plugin.Runner). Thanks to @mars888, @slav, @nachmore, @stefnotch, @Nxtmaster10 and other upstream contributors. Upstream PRs [58](https://github.com/jjw24/Wox.Plugin.Runner/pull/58), [60](https://github.com/jjw24/Wox.Plugin.Runner/pull/60), [61](https://github.com/jjw24/Wox.Plugin.Runner/pull/61) and [62](https://github.com/jjw24/Wox.Plugin.Runner/pull/62) were reviewed and their ideas adapted independently in this fork. Original MIT copyright and Git history are retained.

> Development follow-up: compact settings layout, visible Flow monitor capture, and theme-aware dropdowns are being revised after real desktop feedback. The coverage badge and test counts above refer to the previously measured v3.0.0 package; the follow-up requires a fresh Windows run and physical-monitor verification.
