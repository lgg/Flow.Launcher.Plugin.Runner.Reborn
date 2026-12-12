# Manual verification and compatibility checklist

**Historical desktop acceptance (2026-12-03):** The owner accepted v3.0.2 on the tested desktop and reported that it works and looks correct. The ordinary/elevated same-monitor behavior and the Task Manager existing-window option were also explicitly confirmed during v3.0.1 testing. The desktop feedback issue is complete for the owner's scope. The remaining exhaustive compatibility combinations are not individually claimed as tested; retain this checklist for release validation in [#5](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues/5).

Use the owner-authorized, successfully built test package for local acceptance. The owner-authorized v3.0.2 hosted artifact is eligible for the first public release; future releases use the hosted validation workflow. See [installation](../README.md#installation). Test on Windows 10 22H2 x64 and Windows 11 x64 with Flow Launcher 2.1.4 or later. Record OS/Flow/plugin versions, monitor topology and actual results.

## Integrated Web Search (3.1.x)

- [ ] Back up both settings JSON files and Icons. Import the original Web Searches Settings.json, including custom icons, and verify that the original file remains unchanged.
- [ ] Enable the module, retain Reborn's global keyword and disable the original plugin. Verify mixed bare shortcuts, arguments, global searches and explicit Runner prefixes.
- [ ] Test all four autocomplete providers with live network access, verify private sources do not request suggestions, and check copy URL before/after disabling a source.
- [ ] Verify save, discard, reordering, invalid input and draft recovery after reopening the panel; check concurrent editors and oversized-file backup recovery in a disposable profile.
- [ ] Check Windows 10 and 11, light/dark theme, scaling and keyboard navigation. Automated tests do not constitute owner desktop acceptance of 3.1.x.

## Migration and settings

- [ ] Back up original Runner settings; install Reborn with a unique ID and check visible name, author, version and links.
- [ ] Import the old JSON, verify all aliases (t, ta, d, da, h, c, g, gh) and argument/admin/workdir values. Verify duplicate aliases with different arguments are retained.
- [ ] Disable original Runner; set global keyword if desired; verify no duplicate results.
- [ ] Save multiple edits, reopen settings, restart Flow, change a saved field back, test Ctrl+S, search, add/delete, drag reorder and unsaved-change handling.
- [ ] Check automatic/PNG/ICO/EXE/default icons, preview, portable Icons directory, missing custom icon fallback and path expansion.

## Launching and arguments

- [ ] Launch bare wt.exe/taskmgr.exe, quoted full paths, %ENV% paths, URLs and registered app protocols.
- [ ] Verify explicit directory with spaces, quoted C:\, blank fallback, nonexistent folder warning and {explorer}.
- [ ] Verify uppercase aliases, quoted paths/empty arguments, embedded quotes, trailing backslashes, positional/wildcard/missing arguments and duplicate shortcut ranking.
- [ ] Verify normal and elevated .cmd/.bat launching a GUI app; enabling Hide console window should not hide the GUI, disabling preserves normal console behavior.
- [ ] Verify cancellation of UAC (including non-English Windows); no target launch and no false success.

- [ ] Verify explicit empty batch arguments, paths with percent signs and shell metacharacters, and rejection of embedded quotes/line breaks in dynamic batch values.
- [ ] Verify network icon lookup does not block search and browse/import stores a bounded local PNG.

## Window placement

- [ ] For t and ta with -w new, start Flow on each available monitor; Terminal appears on that monitor.
- [ ] For d and da, repeat with Task Manager initially closed and initially running; verify normal vs explicitly elevated behavior. For d, enable Move existing window if already running and Save if the window stays on the wrong monitor. The owner confirmed this combination on v3.0.1; repeat on the new build.
- [ ] Rapidly launch the same executable from two displays and verify older in-process relocation does not move the later window; test stable and preview Terminal aliases.
- [ ] Test Happ (h), Notepad, another ordinary GUI app, delayed startup and a batch launcher that starts a child GUI.
- [ ] Exercise System default, Same monitor as Flow Launcher, mouse, primary and specific display; test cursor on a different display from Flow.
- [ ] Test existing-window option on/off, multiple existing windows, minimized/maximized windows, mixed DPI, negative coordinates, smaller work areas and disconnected/reconnected display.
- [ ] Check no unrelated windows moved, no launcher UI hangs, and bounded timeout for programs without visible windows.
- [ ] Verify helper UAC, cancellation, behavior if missing, different account limitations and diagnostics. Verify Flow itself remains unelevated.
- [ ] Verify c/g/gh and URL launches retain original behavior.

## Release/install

- [ ] Validate ZIP root manifest and DLL, icon, helper files and MIT license; install directly through Flow and verify independent settings.
- [ ] Verify update/reinstall retains commands and icons; uninstalling Reborn does not delete the original plugin's data.
- [ ] After release and store approval, verify listing, icon, maintainer, installation, repository link and automatic update path.

## Follow-up regression checks

- [ ] Import a legacy array with valid and malformed entries; verify valid commands are retained, skip counts are accurate and duplicate aliases with different options survive.
- [ ] Attempt an invalid/failed settings save; verify search still uses the last confirmed settings and the draft remains editable.
- [ ] Launch the same app rapidly from different monitors while an older invocation is resolving an Explorer path; verify no stale in-process placement takes precedence.
- [ ] Verify adjacent quoted positional values, visible/static batch commands and elevated batch commands on the dedicated Windows setup.

## Boundary audit follow-up

- [ ] Use a controlled test directory containing a same-named fixture and verify a bare system command still resolves to System32; explicit relative paths remain supported.
- [ ] Change/delete a command while a prior query result is retained; verify stale results request a new search instead of launching the old target.
- [ ] Verify a hidden/cloaked or closed candidate is skipped if its state changes before relocation, and test the behavior of windows that move themselves after startup.

## Contract audit follow-up

- [ ] Verify save/restart with the host's Settings.json object; import legacy arrays separately and report duplicate fields.
- [ ] Rapidly invoke Terminal from two monitors while the first invocation is still preparing its launch; verify stale native hints are not retained where cancellation is detected before launch.
- [ ] Open a URL in an existing browser and in a new browser instance; verify no existing unrelated browser window is moved.

## Portability audit follow-up

- [ ] Import a copied Reborn Settings.json with its Icons directory, then remove the source directory; verify imported custom icons still resolve. Repeat with missing assets and review the reported count.
- [ ] Check the empty search watermark, keyboard focus, disabled controls and smooth pixel scrolling/reordering in a large command list.
- [ ] Open a local Explorer folder while another network folder is offline; verify unrelated network paths are not probed during ranking. Verify cloaked windows are skipped when the Shell exposes them.
- [ ] Launch a document or shortcut through Shell; verify existing unrelated handler windows are not moved.
- [ ] Verify the self-contained helper runtime inventory and archive-entry SHA-256 checks on the authorized runner.

## Launch boundary audit follow-up

- [ ] Use an Explorer directory containing a literal percent-delimited environment-variable name and launch an explicit relative fixture. Confirm the original directory is used.
- [ ] Select an icon with a percent-delimited filename and verify it is copied correctly; check a file-URI working directory.
- [ ] Change/delete a command during slow launch preparation and verify the old command is not started when the final freshness check detects the change.

## Execution audit follow-up

- [ ] Verify an oversized elevated batch request is rejected before UAC and a valid request still launches.
- [ ] Open several Explorer windows; minimize them and verify `{explorer}` prefers the foremost non-minimized eligible window, then the foremost minimized eligible window.
- [ ] Use a working directory unavailable to the elevated account; verify the warning and target-directory fallback. Check native cmd UNC limitations separately.
- [ ] Load a controlled invalid configuration and verify invalid commands are rejected before launch preparation.

- [ ] Browse to an executable and working directory with a literal percent-delimited name; change the corresponding environment variable and verify the chosen paths remain unchanged. Verify ordinary browse paths and manual environment-variable templates still work.

- [ ] Verify missing quoted path segments, adjacent quoted spans with missing arguments and explicitly empty values against a controlled argv fixture. Confirm a failed window snapshot does not retain an injected Terminal position hint.

- [ ] Verify ordinary and elevated Terminal new-window launches, explicit caller positions, failed snapshot fallback and optional hint length limits. Verify rapid overlapping invocations before UAC; distinguish already-issued UAC requests from requests still being prepared in the plugin.

## Desktop acceptance regressions

- [ ] With no selected command and with an editor open, verify the list starts directly below search and the buttons immediately follow the list; repeat with a long list and a filtered list.
- [ ] Select Same monitor as Flow Launcher and Save for each test command. Query on a secondary display, select a result as Flow hides, and verify both ordinary and elevated launches retain the intended display. Repeat after changing monitors with a retained result, and with the cursor on another display.

- [ ] Switch Flow between dark and light themes while Reborn settings are open. Open all three selectors (placement, target display, icon mode); verify readable labels, closed control, popup, hover, selection, keyboard navigation, disabled target-display state and persistence.

Latest verified test package: [v3.0.2](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197/artifacts/15710953699), [CI run 47091388197](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/runs/47091388197). Automated selector geometry and all other 5,270 checks passed. The owner subsequently accepted the final desktop build. Individual checklist combinations not explicitly reported remain available for release validation; do not infer them from coverage.

Public release now available: [v3.0.2](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/tag/v3.0.2). It contains exactly the previously accepted ZIP; no new application code or binary was introduced. Store installation remains pending external approval.

### 3.1.2 focused desktop regression checks

- [ ] Expand/collapse Reborn settings repeatedly in Flow Launcher, switch Commands/Web Search, resize the settings window, scroll and edit sources in light and dark themes. Both tab headers must remain visible within the panel.
- [ ] Cancel icon import with a slow or unavailable source; the editor remains usable and a cancelled import cannot replace the draft.
- [ ] Test overlapping elevated launches of the same target, including cancellation or delayed UAC approval; the superseded helper must not relocate an existing window. Alternate-user UAC may prevent placement coordination; launch should still work.
- [ ] Test Explorer recovery after a temporarily unresponsive Shell and mixed private/global web searches without external suggestion traffic.

### 3.1.4 focused checks

- [ ] Change Web Search settings, use Ctrl+S with focus in an edited field, confirm Save disables after success, and check that later changes do not leave a contradictory success message.
- [ ] Open two settings panels, save in one, confirm the other reports a conflict and reloads without overwriting the first; detach/recreate panels with unsaved edits.
- [ ] In a disposable profile, edit WebSearch.json externally during a save and verify that the competing content is preserved and the attempted draft is not confirmed.
- [ ] Type rapidly through many uncached app aliases; slow native icon resolution must not hold subsequent queries. Exercise delayed UAC approval and superseded placement confirmation on Windows.
