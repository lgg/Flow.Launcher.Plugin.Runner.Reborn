<div align="center">
  <img src="Flow.Launcher.Plugin.Runner.Reborn/Images/reborn.png" width="88" height="88" alt="Plugin Runner Reborn logo">
  <h1>Plugin Runner Reborn</h1>
  <p><strong>Your shortcuts. Your monitors. Your workflow.</strong></p>
  <p>A customizable command launcher for <a href="https://github.com/Flow-Launcher/Flow.Launcher">Flow Launcher</a>.<br>
  Launch applications, scripts and links — with control over how and where they open.</p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest"><img src="https://img.shields.io/badge/DOWNLOAD-6254d9?style=for-the-badge" alt="Download latest release"></a>
  </p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest"><img src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.Runner.Reborn?color=6254d9" alt="Latest release"></a>
    <a href="License.txt"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT license"></a>
    <img src="https://img.shields.io/badge/platform-Windows%20x64-0078d4" alt="Windows x64">
    <img src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-6254d9" alt="Flow Launcher 2.1.4 or later">
    <a href="docs/coverage-gap-followup.md"><img src="https://img.shields.io/badge/v3.0.2%20coverage-100%25-brightgreen" alt="v3.0.2 measured code coverage"></a>
  </p>
  <p>
    <a href="#features">Features</a> ·
    <a href="#installation">Installation</a> ·
    <a href="#getting-started">Getting started</a> ·
    <a href="#window-placement">Window placement</a> ·
    <a href="#migration">Migration</a> ·
    <a href="#documentation">Documentation</a>
  </p>
</div>

---

## Features

| | |
| --- | --- |
| **Custom shortcuts** | Launch apps, scripts, executables and URLs with your own keywords. |
| **Multi-monitor support** | Choose the display where each application's window opens. |
| **Existing windows** | Optionally move an already-running application to the selected display. |
| **Administrator mode** | Run individual commands with elevated privileges using standard Windows UAC. |
| **Flexible arguments** | Pass positional parameters or forward the entire query to a command. |
| **Working directory** | Set a directory, use environment variables or follow File Explorer. |
| **Custom icons** | Choose automatic, custom or default icons for your shortcuts. |
| **Batch files** | Optionally hide the intermediate console when running CMD or BAT scripts. |
| **Settings import** | Bring existing commands from Plugin Runner without overwriting its settings. |

## Installation

**Requirements:** Flow Launcher 2.1.4 or later, Windows 10/11 x64 (target platforms). Flow 1.x is not supported.

1. Download the [latest plugin ZIP](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest/download/Flow.Launcher.Plugin.Runner.Reborn.zip).
2. Keep the ZIP intact and open Flow Launcher.
3. Enter `pm install` followed by the ZIP's local path, then select the install result.

For an existing Reborn installation, use `pm update` followed by the new ZIP's path instead. You do not need to uninstall the plugin.

You can also install from the public download URL. See [installation and updates](docs/usage.md#installation-and-updates) for details.

## Getting started

1. Open **Flow Launcher Settings → Plugins → Plugin Runner Reborn**.
2. Select **Add**, enter a shortcut and the application path or URL.
3. Optionally configure arguments, window placement, working directory or an icon.
4. Select **Save**, then invoke your shortcut from Flow Launcher.

The default action keyword is `r`. For example, a command with the shortcut `editor` is launched with:

```text
r editor
```

You can change the action keyword in Flow Launcher, including making shortcuts available globally.

### Example commands

These are optional examples, not required settings or commands installed by default. Choose your own shortcuts and applications.

| Shortcut | Path | Arguments |
| --- | --- | --- |
| `editor` | `notepad.exe` | — |
| `terminal` | `wt.exe` | `-w new` |
| `docs` | `https://docs.github.com` | — |

The Terminal example requires Windows Terminal. All placement and elevation options are configured independently for each command.

## Window placement

Choose a **Window Placement** mode when editing a command.

| Mode | Behavior |
| --- | --- |
| System default | Let Windows decide where the window opens. |
| Same monitor as Flow Launcher | Follow the display from which you invoke the launcher. |
| Monitor with mouse cursor | Follow the pointer's display. |
| Primary monitor | Use the primary display. |
| Specific monitor | Choose a particular display. |

Enable **Move existing window if already running** if you also want to relocate an existing application window.

> Window placement is best effort. Some applications reuse windows, enforce their own positioning or restrict access to elevated windows.

For troubleshooting and application-specific tips, see the [window placement guide](docs/usage.md#window-placement).

## Advanced options

- **Arguments:** use `{0}`, `{1}` and so on for individual parameters, or `{*}` to forward the remaining query.
- **Working directory:** use a fixed directory or `{explorer}` to follow the foremost File Explorer window.
- **Run as Administrator:** elevate only the selected command. A bundled helper handles elevated placement and batch launches when needed; it does not run as a background service.
- **Command Icon:** use automatic detection (including registered MSIX application execution aliases such as Windows Terminal), a custom PNG/ICO/EXE icon or the default icon.

See the [full configuration guide](docs/usage.md) for examples and limitations.

## Migration

Already using the original Plugin Runner? Reborn is a separate plugin and can be installed alongside it.

1. Back up your original Runner settings.
2. Open Reborn's settings and select **Import**.
3. Choose the original `Settings.json`, review the commands and save.
4. Disable the old plugin if you want to avoid duplicate results.

Your original settings are not modified. Imported commands retain Windows' default placement unless configured otherwise.

See the [migration guide](docs/usage.md#migration) for settings locations and additional details.

## Documentation

| Resource | Description |
| --- | --- |
| [User guide](docs/usage.md) | Configuration, arguments, window placement and troubleshooting. |
| [Releases](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases) | Download published versions. |
| [Changelog](CHANGELOG.md) | Changes between versions. |
| [Development](docs/development.md) | Architecture, build and contribution information. |
| [Issues](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues) | Report bugs or suggest improvements. |

## Credits & license

Maintained by [@lgg](https://github.com/lgg).

Built on Jesse Barocio's [Wox Runner](https://github.com/jessebarocio/Wox.Plugin.Runner), Serge Baranov's [fork](https://github.com/CrazyCoder/Wox.Plugin.Runner) and [jjw24's Flow Launcher port](https://github.com/jjw24/Wox.Plugin.Runner). Thanks to all upstream contributors.

Licensed under the [MIT License](License.txt). Original copyright and attribution are preserved.
