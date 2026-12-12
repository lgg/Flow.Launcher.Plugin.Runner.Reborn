<div align="center">
  <img src="Flow.Launcher.Plugin.Runner.Reborn/Images/reborn.png" width="88" height="88" alt="Plugin Runner Reborn logo">
  <h1>Plugin Runner Reborn</h1>
  <p><strong>Your shortcuts. Your monitors. Your workflow.</strong></p>
  <p>A customizable command launcher for <a href="https://github.com/Flow-Launcher/Flow.Launcher">Flow Launcher</a>.<br>
  Launch applications, scripts and links — with control over how and where they open.</p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest/download/Flow.Launcher.Plugin.Runner.Reborn.zip"><img src="https://img.shields.io/badge/DOWNLOAD-6254d9?style=for-the-badge&logo=github&logoColor=white" alt="Download latest release"></a>
  </p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest"><img src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.Runner.Reborn?color=6254d9" alt="Latest release"></a>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/lgg/Flow.Launcher.Plugin.Runner.Reborn/build.yml?branch=master&amp;label=CI&amp;logo=github&amp;logoColor=white" alt="CI status"></a>
    <a href="License.txt"><img src="https://img.shields.io/badge/license-MIT-6254d9" alt="MIT license"></a>
    <img src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-6254d9" alt="Flow Launcher 2.1.4 or later">
    <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078d4" alt="Windows 10 and 11">
  </p>
  <p>
    <a href="#features">Features</a> ·
    <a href="#installation">Installation</a> ·
    <a href="#getting-started">Getting started</a> ·
    <a href="#window-placement">Window placement</a> ·
    <a href="#advanced-options">Advanced options</a> ·
    <a href="#migration">Migration</a> ·
    <a href="#documentation">Documentation</a>
  </p>
</div>

---

<div align="center">
  <p><strong>Quick installation</strong></p>
  <p>Open Flow Launcher, paste the command below and select the install result.</p>
</div>

```text
pm install https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest/download/Flow.Launcher.Plugin.Runner.Reborn.zip
```

<p align="center">For easier installation and updates, we recommend <a href="https://github.com/lgg/Flow.Launcher.Plugin.GitHubPluginManager">GitHub Plugin Manager</a>. With the manager installed, run:</p>

```text
ghpm install lgg/Flow.Launcher.Plugin.Runner.Reborn
```

---

<h2 align="center">Features</h2>

<table width="100%">
  <thead>
    <tr>
      <th width="300">Feature</th>
      <th width="740">What you can do</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><strong>Custom shortcuts</strong></td>
      <td>Launch apps, scripts, executables and URLs with your own keywords.</td>
    </tr>
    <tr>
      <td><strong>Multi-monitor support</strong></td>
      <td>Choose the display where each application's window opens.</td>
    </tr>
    <tr>
      <td><strong>Existing windows</strong></td>
      <td>Optionally move an already-running application to the selected display.</td>
    </tr>
    <tr>
      <td><strong>Administrator mode</strong></td>
      <td>Run individual commands with elevated privileges using standard Windows UAC.</td>
    </tr>
    <tr>
      <td><strong>Flexible arguments</strong></td>
      <td>Pass positional parameters or forward the entire query to a command.</td>
    </tr>
    <tr>
      <td><strong>Working directory</strong></td>
      <td>Set a directory, use environment variables or follow File Explorer.</td>
    </tr>
    <tr>
      <td><strong>Custom icons</strong></td>
      <td>Choose automatic, custom or default icons for your shortcuts.</td>
    </tr>
    <tr>
      <td><strong>Batch files</strong></td>
      <td>Optionally hide the intermediate console when running CMD or BAT scripts.</td>
    </tr>
    <tr>
      <td><strong>Integrated web search</strong></td>
      <td>Optional search sources and autocomplete alongside command shortcuts, with separate settings.</td>
    </tr>
    <tr>
      <td><strong>Settings import</strong></td>
      <td>Bring existing commands from Plugin Runner without overwriting its settings.</td>
    </tr>
  </tbody>
</table>

---

<h2 align="center">Installation</h2>

**Requirements:** Flow Launcher 2.1.4 or later, Windows 10/11 x64 (target platforms). Flow 1.x is not supported.

1. Download the [latest plugin ZIP](https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases/latest/download/Flow.Launcher.Plugin.Runner.Reborn.zip).
2. Keep the ZIP intact and open Flow Launcher.
3. Enter `pm install` followed by the ZIP's local path, then select the install result.

For an existing Reborn installation, use `pm update` followed by the new ZIP's path instead. You do not need to uninstall the plugin. Before updating, back up Reborn's Settings.json, WebSearch.json (if present), and Icons directory.

You can also install from the public download URL. See [installation and updates](docs/usage.md#installation-and-updates) for details.

---

<h2 align="center">Getting started</h2>

1. Open **Flow Launcher Settings → Plugins → Plugin Runner Reborn**.
2. Select **Add**, enter a shortcut and the application path or URL.
3. Optionally configure arguments, window placement, working directory or an icon.
4. Select **Save**, then invoke your shortcut from Flow Launcher.

The default action keyword is `r`. For example, a command with the shortcut `editor` is launched with:

```text
r editor
```

You can change the action keyword in Flow Launcher, including making shortcuts available globally. The Shortcut behavior settings can prioritize exact shortcuts and matching commands in Runner's own keyword list. Flow Launcher routes keywords assigned to other plugins exclusively; Runner cannot add results to those queries. See [shortcut behavior](docs/usage.md#shortcut-behavior). The optional **Web Search** settings tab combines web searches and command shortcuts in the same plugin. Import existing Web Searches settings, enable the module and disable the built-in plugin; see [migration and configuration](docs/usage.md#integrated-web-search).

### Example commands

These are optional examples, not required settings or commands installed by default. Choose your own shortcuts and applications.

<table width="100%">
  <thead>
    <tr>
      <th width="280">Shortcut</th>
      <th width="500">Path</th>
      <th width="260">Arguments</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><code>editor</code></td>
      <td><code>notepad.exe</code></td>
      <td>—</td>
    </tr>
    <tr>
      <td><code>terminal</code></td>
      <td><code>wt.exe</code></td>
      <td><code>-w new</code></td>
    </tr>
    <tr>
      <td><code>docs</code></td>
      <td><code>https://docs.github.com</code></td>
      <td>—</td>
    </tr>
  </tbody>
</table>

The Terminal example requires Windows Terminal. All placement and elevation options are configured independently for each command.

---

<h2 align="center">Window placement</h2>

Choose a **Window Placement** mode when editing a command.

<table width="100%">
  <thead>
    <tr>
      <th width="400">Mode</th>
      <th width="640">Behavior</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td>System default</td>
      <td>Let Windows decide where the window opens.</td>
    </tr>
    <tr>
      <td>Same monitor as Flow Launcher</td>
      <td>Follow the display from which you invoke the launcher.</td>
    </tr>
    <tr>
      <td>Monitor with mouse cursor</td>
      <td>Follow the pointer's display.</td>
    </tr>
    <tr>
      <td>Primary monitor</td>
      <td>Use the primary display.</td>
    </tr>
    <tr>
      <td>Specific monitor</td>
      <td>Choose a particular display.</td>
    </tr>
  </tbody>
</table>

Enable **Move existing window if already running** if you also want to relocate an existing application window.

> Window placement is best effort. Some applications reuse windows, enforce their own positioning or restrict access to elevated windows.

For troubleshooting and application-specific tips, see the [window placement guide](docs/usage.md#window-placement).

---

<h2 align="center">Advanced options</h2>

- **Arguments:** use `{0}`, `{1}` and so on for individual parameters, or `{*}` to forward the remaining query.
- **Working directory:** use a fixed directory or `{explorer}` to follow the foremost File Explorer window.
- **Run as Administrator:** elevate only the selected command. A bundled helper handles elevated placement and batch launches when needed; it does not run as a background service.
- **Command Icon:** use automatic detection (including registered MSIX application execution aliases such as Windows Terminal), a custom PNG/ICO/EXE icon or the default icon.

See the [full configuration guide](docs/usage.md) for examples and limitations.

---

<h2 align="center">Migration</h2>

Already using the original Plugin Runner? Reborn is a separate plugin and can be installed alongside it.

1. Back up your original Runner settings.
2. Open Reborn's settings and select **Import**.
3. Choose the original `Settings.json`, review the commands and save.
4. Disable the old plugin if you want to avoid duplicate results.

Your original settings are not modified. Imported commands retain Windows' default placement unless configured otherwise.

See the [migration guide](docs/usage.md#migration) for settings locations and additional details.

---

<h2 align="center">Documentation</h2>

<table width="100%">
  <thead>
    <tr>
      <th width="300">Resource</th>
      <th width="740">Description</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><a href="docs/usage.md">User guide</a></td>
      <td>Configuration, arguments, window placement and troubleshooting.</td>
    </tr>
    <tr>
      <td><a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/releases">Releases</a></td>
      <td>Download published versions.</td>
    </tr>
    <tr>
      <td><a href="CHANGELOG.md">Changelog</a></td>
      <td>Changes between versions.</td>
    </tr>
    <tr>
      <td><a href="docs/development.md">Development</a></td>
      <td>Architecture, build and contribution information.</td>
    </tr>
    <tr>
      <td><a href="https://github.com/lgg/Flow.Launcher.Plugin.Runner.Reborn/issues">Issues</a></td>
      <td>Report bugs or suggest improvements.</td>
    </tr>
  </tbody>
</table>

---

<h2 align="center">Credits &amp; license</h2>

Maintained by [@lgg](https://github.com/lgg).

Built on Jesse Barocio's [Wox Runner](https://github.com/jessebarocio/Wox.Plugin.Runner), Serge Baranov's [fork](https://github.com/CrazyCoder/Wox.Plugin.Runner) and [jjw24's Flow Launcher port](https://github.com/jjw24/Wox.Plugin.Runner). Thanks to all upstream contributors.

Licensed under the [MIT License](License.txt). Original copyright and attribution are preserved.
