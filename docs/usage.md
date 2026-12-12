# User guide

[← Back to README](../README.md)

## Installation and updates

Reborn targets Windows 10/11 x64 and Flow Launcher 2.1.4+. The in-process plugin uses the host's .NET 9 runtime; the elevated helper includes its own .NET 10 runtime. See [development notes](development.md) for runtime compatibility and validation details.

- Download the [latest release](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest) and keep the plugin ZIP intact.
- In Flow Launcher, enter `pm install` followed by the local ZIP path or the public release asset URL.
- To update an existing Reborn installation, use `pm update` followed by the new ZIP path. Restart Flow if prompted.
- Back up `Settings.json`, `WebSearch.json` (if present), and the `Icons` directory from the Reborn settings folder before updating. Restore them with Flow Launcher closed.

Release checksums and test evidence are recorded in [coverage and release history](coverage-gap-followup.md).

## Command settings

Open Flow Launcher Settings → Plugins → Plugin Runner Reborn. Add or select a command, edit its settings, and save with **Save** or Ctrl+S.

| Field | Purpose |
| --- | --- |
| Description | Optional friendly label. |
| Shortcut | The command name used in Flow Launcher. |
| Path | Executable, script, URL or registered protocol. |
| Arguments | Static arguments and optional query placeholders. |
| Working Dir | Directory in which the command runs. |
| Run as Administrator | Explicitly request Windows elevation. |
| Hide console window (batch files) | Suppress the intermediate CMD/BAT console. |
| Window Placement | Where the application's window should open. |
| Move existing window if already running | Opt in to relocating existing windows. |
| Command Icon | Automatic, custom or default icon. |

The default action keyword is `r`. Use `r <shortcut>`, or configure a different or global action keyword in Flow Launcher. Aliases are case-insensitive; distinct commands may share an alias. Invalid records remain editable but are excluded from search, and unresolved or offline paths remain available for later use.

## Integrated Web Search

The **Web Search** tab is independent of **Commands**. To migrate:

1. Open Web Search, select **Import settings**, and choose the built-in Web Searches Settings.json (the default location is suggested). Or use the bundled defaults.
2. Review sources, keywords, URL templates with `{q}`, private mode and autocomplete options. Enable the module and Save.
3. Disable the built-in Web Searches plugin in Flow Launcher. Keep Reborn's global `*` action keyword alongside its existing explicit keyword. Restart Flow if needed.

A bare web keyword can now show both the matching command and web search entry. **Prefer exact web searches over commands** controls their relative scores. Typing additional search text after a web keyword in global search shows web results and exact matching commands (unrelated fuzzy commands are omitted). The explicit Runner prefix still works for commands. Global sources (`*`) provide ordinary web search. Other plugins owning an explicit keyword can still intercept it; this module does not take over host keyword registration.

Sources can be added, edited, enabled, removed, sorted by column, reordered, and assigned custom icons (PNG, ICO, EXE, JPEG, GIF, BMP). The context menu copies the generated URL. Autocomplete is optional, supports Google, Baidu, Bing and DuckDuckGo, and does not send queries for private sources. The provider receives typed text when enabled. Web settings are stored separately in WebSearch.json; custom icons use the existing Icons directory. Import is a replacement of the web draft only, not the command configuration or original source file. Review and save to apply. Missing or unsupported imported custom icons use the default icon. Unsaved web edits remain in memory when the panel is closed and can be saved or discarded when reopened. Concurrent stale editors cannot overwrite a newer saved configuration. Invalid or oversized WebSearch.json files are preserved as WebSearch.json.recovery-* when you explicitly save replacement settings; files changed since loading are not overwritten. Provider names are normalized on import. The module returns at most 200 web results per query (primary entries before suggestions); command results are not counted against this limit. A copied URL must still belong to an enabled, unchanged source. URL templates cannot change the destination origin; autocomplete requests are bounded and cancelled when settings change.

Based on the MIT-licensed Flow Launcher Web Searches v2.1.4; see License.txt for attribution.

## Shortcut behavior

Open the plugin settings and use the **Shortcut behavior** section. Both options are enabled by default and take effect after Save:

- **Include matching shortcut in keyword list:** when the typed Action Keyword belongs to Runner and is also a saved shortcut, show that command as an exact match while retaining the other commands.
- **Prioritize exact shortcuts:** increase the score of exact matches, including global shortcuts, without changing argument-count ranking for duplicate aliases. Flow's final ranking can also depend on its own settings and history.

Existing aliases, the global `*` keyword and explicit queries such as `r editor` are unchanged. Runner does not register, remove or replace host action keywords automatically.

Flow Launcher 2.1.4 dispatches an assigned Action Keyword to one plugin only. If another plugin owns a keyword, Runner cannot add results to that query even with global search enabled. Use a distinct keyword or configure the relevant actions as Runner commands with the same shortcut if that suits your workflow. Supporting results from independent plugins on the same keyword requires a host change.

## Window placement

The five modes are described in the [README](../README.md#window-placement).

### Choosing a display

- **Same monitor as Flow Launcher** uses the visible launcher's display, retaining the query's display if the launcher hides before launch. If unavailable, it tries the window handle or cursor; otherwise Windows decides placement.
- **Specific monitor** saves a display identity when available. Use **Refresh** when the monitor configuration changes. If the saved display is disconnected, placement falls back to the primary display.
- Existing windows are moved only when the relevant matching criteria are met and **Move existing window if already running** is enabled. Reborn avoids guessing when multiple candidates are ambiguous.

Placement preserves window state and size where practical and fits oversized windows into the destination work area. Discovery is bounded to approximately eight seconds. Protected windows, application-controlled placement and shell/brokered launches may limit relocation.

### Application-specific tips

#### Windows Terminal

Automatic icons use the registered application identity of a Windows app execution alias, rather than treating its zero-byte file as an executable. The visible logo is normalized to the standard Flow icon size without distorting its aspect ratio; transparent outer padding and source DPI do not shrink it. Switching the active alias is reflected after the short automatic icon cache expires. If the registration or logo is unavailable, the default icon is used; launch behavior is unchanged.

If you want a new Terminal window rather than reusing an existing one, use `wt.exe` with `-w new`. This is optional; use the arguments appropriate to your own workflow.

For recognized explicit new-window requests, Reborn can add native startup positioning when no explicit position was supplied. It does not deliberately move an old Terminal window in that case. Ambiguous Terminal options are handled conservatively.

See [Windows Terminal command-line options](https://learn.microsoft.com/en-us/windows/terminal/command-line-arguments).

#### Task Manager

If ordinary Task Manager (`taskmgr.exe`) opens on the wrong screen, try enabling **Move existing window if already running** together with your preferred **Window Placement** mode, then save.

Windows may reuse an existing Task Manager window rather than create a new one. Some configurations can also self-elevate or restrict access. If the setting does not help, close Task Manager completely and retry. Use an explicit administrator command only if needed.

### Administrator execution

Reborn uses standard Windows UAC. For an explicitly elevated command with monitor placement or a batch target, it starts the bundled `RunnerReborn.PlacementHelper.exe`, which launches the configured program and handles placement at the appropriate privilege level.

- Ordinary commands do not use the helper.
- A non-batch elevated executable with **System default** placement uses normal direct elevation.
- The UAC prompt may identify the helper rather than the target. Canceling it leaves the command unexecuted.
- The helper is not a service, does not persist in the background, store credentials, accept arbitrary window handles or change UAC settings. Flow itself does not need elevation.

If the helper is missing, Reborn warns and falls back to direct elevation when possible. Elevated batch commands with dynamic arguments require the helper. Different administrator accounts, protected windows and applications that elevate themselves may limit placement.

## Paths and working directories

| Input | Meaning |
| --- | --- |
| `notepad.exe` | Resolve through trusted system/PATH directories and registered App Paths. |
| `C:\Tools\app.exe` | Explicit executable path. |
| `./tool.exe` | Explicit relative path resolved against the configured absolute working directory. |
| `%USERPROFILE%\Tools` | Expand an environment variable. |
| `{explorer}` | Use the foremost filesystem Explorer location as the working directory. |

Quote paths containing spaces where needed. A blank working directory uses the executable's directory where possible. Relative working directories resolve against that directory; inaccessible directories produce a warning and fallback.

Bare executable names do not implicitly search the working directory. Use an explicit relative or full path for a local script. Explorer discovery falls back after two seconds; on Windows 11, the active tab of a multi-tab Explorer window may not be identifiable. Local file URIs are supported for working directories.

CMD does not support UNC current directories. For batch files on a network share, use a local or mapped drive working directory if needed. Selected paths containing literal percent signs are preserved where representable.

## Arguments

Use double quotes to group a value containing spaces. Positional placeholders are zero-indexed; the wildcard forwards the rest of the query.

| Arguments template | Query after shortcut | Result |
| --- | --- | --- |
| `-h {0} -p {1}` | `"my server" 22` | `-h "my server" -p 22` |
| `{*}` | `hello "two words"` | Two separate arguments |
| `"{*}"` | `hello world` | One argument containing both words |
| `/play "{0}"` | `https://example.com/video` | URL as a single value |

Missing unquoted values expand to no text; a missing quoted value leaves an empty argument. Adjacent switches are not automatically removed. An explicit `""` remains an empty argument. Double braces escape placeholder-like literals.

When aliases are shared, an exact argument count is preferred, followed by a matching finite template and then a wildcard. Windows argument quoting is supported; applications with custom parsers may behave differently.

### Scripts and batch files

Shell commands have their own parsing rules. Do not treat arbitrary user-controlled input as trusted shell code.

For direct CMD/BAT files, dynamic arguments are passed through per-launch environment variables with delayed expansion disabled. Unsupported values (embedded double quotes, line breaks or malformed UTF-16) are rejected. The `RUNNER_REBORN_ARG_*` and `RUNNER_REBORN_BATCH_FILE` environment names are reserved. Use direct executable targets for unrestricted Windows argv.

**Hide console window (batch files)** suppresses the intermediate CMD process, not the target GUI. It does not hide Windows Terminal or applications that deliberately create a separate console.

## Icons

Choose **Automatic**, **Custom** or **Default**. Browse accepts PNG, ICO and EXE files.

Custom images are checked before decoding (up to 16 MB and 4096 × 4096 pixels), normalized to PNG at up to 512 × 512 pixels, and copied into the plugin's `Icons` settings directory. Back up this directory alongside `Settings.json`.

A missing or unreadable icon falls back to the default icon. Automatic icon lookups skip network paths; use Browse to copy a remote icon into local settings. Imported relative icons are copied from the source profile when available.

## Migration

Reborn has a different plugin ID and does not overwrite the original Plugin Runner.

1. Back up your existing settings and install Reborn alongside the original.
2. Choose **Import** in Reborn's settings.
3. Select the original `Settings.json`. The file picker attempts to find it automatically.

| Installation | Original settings location |
| --- | --- |
| Standard | `%APPDATA%\FlowLauncher\Settings\Plugins\Wox.Plugin.Runner\Settings.json` |
| Portable | `UserData\Settings\Plugins\Wox.Plugin.Runner\Settings.json` within the portable installation |

4. Review the imported commands and save.
5. Set the desired action keyword in Flow Launcher, then disable the original plugin if necessary to avoid duplicate results.

Both the legacy commands array and the Commands object are supported. Exact duplicates are skipped; distinct commands sharing an alias are retained. The import summary reports skipped records and missing assets. Missing executable paths are preserved for later correction. The configuration has an 8 MB size limit and rejects malformed Unicode rather than silently changing saved text.

For imports from another Reborn profile, keep the original `Icons` directory beside its settings file so relative icons can be copied.

## Troubleshooting

| Problem | What to try |
| --- | --- |
| Window opens on the wrong screen | Check Window Placement, refresh display selection and enable existing-window relocation if appropriate. |
| Task Manager stays on another monitor | See the [Task Manager tip](#task-manager). |
| App cannot be found | Check its path, PATH variables or Windows app execution alias. |
| Duplicate results | Disable the old Runner or use different action keywords. |
| Command fails to launch | Check arguments, working directory and the Windows error in Flow Launcher. |
| Elevated placement fails | Check the UAC prompt and helper availability; do not bypass UAC. |

For a reproducible problem, include the Flow Launcher version, Reborn version, Windows version, relevant command settings and logs when [opening an issue](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues/new). Do not include passwords or private paths.

Web Search limits expanded URLs to 32,767 characters before allocating repeated substitutions. If any matching source is private, all network autocomplete for that query is suppressed. Image imports run on a bounded worker; Cancel import discards an unfinished result (a currently blocked native file read may finish later).

The Commands and Web Search navigation uses an independent header template so host themes cannot replace it. A failed Commands save preserves a `Settings.json.reborn-recovery-*` copy if a prior file existed; restore that copy only with Flow Launcher closed, after reviewing the current file. Elevated placement uses a session-local cancellation guard; if a superseded or inaccessible guard prevents safe placement, the configured application still launches without relocation. Explorer discovery permits one replacement for a stuck COM worker after ten seconds (maximum two workers); if both are blocked, restart Flow Launcher to recover. WinRT icon requests share identical work and have at most four pending operations.

Web Search Save and Discard changes are enabled only when the draft differs from the last confirmed settings. A successful save returns both buttons to their disabled state; invalid input or a failed write retains the draft and keeps Save available for retry. Recovery of an unreadable settings file is the intentional exception.

### Web Search editor conflicts and keyboard saving

Use Ctrl+S in Web Search just as in Commands. Save is available for a changed, current draft; if another editor saves, the stale editor shows a reload warning and cannot overwrite the newer revision. Discard changes reloads the confirmed configuration after confirmation where needed. Recovered drafts receive a new editor identity. On an external file conflict before replacement, no write takes place. If a non-cooperating writer changes the file in the narrow replacement window, atomic replacement preserves the exact displaced bytes in `WebSearch.json.transaction-*` (or `.recovery-*` during recovery); the attempted save is not confirmed, and both files must be reviewed with Flow Launcher closed. No automatic rollback can safely overwrite a third writer. The active configuration stays unchanged until a confirmed save or restart.

Async launcher searches use a shared 200 ms icon wait budget and at most four outstanding icon resolutions; slow icons temporarily use the default icon, and already-running native operations retain their capacity until completion. A superseded elevated helper cancels window confirmation and suppresses stale placement warnings; a native call already in progress cannot be forcibly interrupted.
