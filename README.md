<p align="center">
  <img src="docs/images/icon.png" width="128" alt="Halo app icon">
</p>

<h1 align="center">Halo</h1>

<p align="center">
  Your favourite actions in a ring around the pointer, one shortcut away.<br>
  Free and open source, for macOS, Windows and Linux.
</p>

<p align="center">
  <img src="docs/images/classic.png" width="360" alt="The Classic ring with Play/Pause highlighted">
  <img src="docs/images/glass.png" width="360" alt="The Glass ring with its title in the centre">
</p>

Press a shortcut (or a mouse button you map to it) and Halo opens a ring of actions around your
pointer: open an app, take a screenshot, play or pause music, mute a call, move a window, paste
a snippet, ask an AI about the text you selected. Point and click, or hold, flick toward an
action and let go. Each app can have its own ring, and rings can hold folders of more actions.

Halo is inspired by Logitech's Actions Ring, but it works with any mouse or keyboard, needs no
account and sends nothing anywhere. It is not affiliated with Logitech.

## Contents

- [Install](#install)
- [First steps](#first-steps)
- [Using the ring](#using-the-ring)
- [Customising](#customising)
- [What a slot can do](#what-a-slot-can-do)
- [Updates](#updates)
- [Privacy and permissions](#privacy-and-permissions)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Publishing a release](#publishing-a-release)
- [License](#license)

## Install

| | Download | Needs |
|---|---|---|
| **Mac** | **[Halo-mac.dmg](https://github.com/srinidhibhat45/Halo/releases/latest/download/Halo-mac.dmg)** | macOS 26 Tahoe or later, Apple silicon or Intel |
| **Windows** | **[HaloSetup.exe](https://github.com/srinidhibhat45/Halo/releases/latest/download/HaloSetup.exe)** | Windows 10 or 11, 64-bit |
| **Ubuntu, Debian, Mint** | **[Halo-linux-amd64.deb](https://github.com/srinidhibhat45/Halo/releases/latest/download/Halo-linux-amd64.deb)** | Ubuntu 22.04 or later, 64-bit Intel or AMD |
| **Other Linux** | **[Halo-linux-x64.tar.gz](https://github.com/srinidhibhat45/Halo/releases/latest/download/Halo-linux-x64.tar.gz)** | See [linux/README.md](linux/README.md) |

These links always give you the latest version. Release notes and older versions are on the
**[Releases](https://github.com/srinidhibhat45/Halo/releases)** page.

### macOS

1. Open `Halo-mac.dmg` and drag **Halo** onto **Applications**.
2. Open Halo from your Applications folder.
3. Halo isn't notarised by Apple (that needs a paid developer account), so the first time macOS
   says **"Halo" Not Opened** because it couldn't verify it. Click **Done**, then open
   **System Settings › Privacy & Security**, scroll down to **Security** and click **Open Anyway**
   next to Halo. Enter your password and click **Open Anyway** once more. You only do this once;
   updates install from inside Halo without it.

If you open Halo straight from the disk image, it offers to move itself to Applications.

### Windows

1. Run `HaloSetup.exe`. Halo isn't code-signed yet, so SmartScreen may say "Windows protected
   your PC": click **More info › Run anyway**.
2. Halo installs for your user account (no admin rights needed), starts, and its icon appears in
   the notification area next to the clock. It's in the Start menu too.

To remove Halo, use **Settings › Apps › Installed apps › Halo › Uninstall**.

### Linux

1. Open `Halo-linux-amd64.deb` with your software installer, or run
   `sudo apt install ./Halo-linux-amd64.deb`.
2. Open **Halo** from your apps. Its icon appears in the top bar or tray.

Halo works on Wayland (Ubuntu's default) and X11. [linux/README.md](linux/README.md) has the portable
version for other distributions, how to map a mouse button, and what works on which desktop.

<p align="center"><img src="docs/images/linux.png" width="640" alt="Halo on Ubuntu: the ring open over its settings window, with the dock and top bar"></p>

## First steps

A short welcome guide opens the first time. It walks you through:

1. **Your shortcut.** The default is **⌃⇧⌘H** on Mac (Control-Shift-Command-H) and
   **Ctrl+Shift+Alt+H** on Windows and Linux. Record any other combination you like.
2. **A mouse button (optional).** In your mouse's software, assign a button to send that
   shortcut:
   - *Logi Options+*: select the button › **Keyboard shortcut** › press the shortcut.
   - *BetterTouchTool, SteerMouse, Razer Synapse, G HUB…*: assign a keyboard shortcut action.
   - *Input Remapper, Piper* (Linux): map the button to the shortcut.
   The guide's **Test Your Trigger** tells you whether your software holds the key while the button
   is down (then hold-and-release works) or sends a quick tap (then tap-then-click works).
3. **Permissions (macOS).** Halo asks for **Accessibility**, which it needs to press keys, control
   media and windows, and read selected text. Opening apps and links works without it.
4. **Try it.** Press the shortcut anywhere.

## Using the ring

| To | Do this |
|---|---|
| Open the ring | Press your shortcut (or mouse button) |
| Choose an action | **Tap**, then click a slot, or **hold**, flick toward a slot and let go |
| Choose by keyboard | Press **1–9** or **0**, or use the arrow keys / Tab and **Return** |
| Open a folder | Rest the pointer on it for a moment (or click it); its actions fan out |
| Go back / close | Click the centre, press **Esc**, or click anywhere outside |
| Adjust volume or brightness | Point at a volume or brightness slot and scroll |
| Edit a slot | **⌘-click** it (Mac) or **Ctrl-click** it (Windows, Linux) |

Pressing the shortcut again while the ring is open runs the highlighted action, or closes the ring.

<p align="center"><img src="docs/images/folders.png" width="420" alt="A folder fanned out on an outer arc around the dimmed ring"></p>

## Customising

Open **Halo Settings** from the menu bar icon (Mac) or the tray icon (Windows, Linux).

<p align="center"><img src="docs/images/editor.png" width="720" alt="The ring editor with a slot selected and its inspector"></p>

- **Add an app or action:** click an empty slot. Pick an app from the grid or anything from the
  labelled list; one click fills the slot. Click a filled slot to change or clear it.
- **Rearrange:** drag a slot onto another to swap them.
- **App rings:** **Add App Ring…** gives an app its own ring, used while that app is in front.
  Empty slots can borrow actions from your main (Everywhere) ring.
- **Folders:** add a **Nested Ring** to put more actions behind one slot.
- **Looks:** in **Appearance**, choose **Classic** (light bubbles) or **Glass** (Liquid Glass), the
  size, labels, slot numbers, accent colour and animation speed. **Close up empty slots** (on by
  default) shows only your actions, evenly spaced.
- **Undo:** every change can be undone with ⌘Z / Ctrl+Z.
- **Back up or move your setup:** **General › Export…** saves your rings to a file; **Import…**
  loads them on another computer.

## What a slot can do

| Kind | Examples |
|---|---|
| Apps | Open, switch to, show/hide or quit an app |
| In-app actions | An app's own shortcuts, such as **Teams: Mute** or **Zoom: Raise Hand**, sent to that app even from another one; any command from an app's menu bar (Mac); buttons clicked in order for things without a shortcut, such as **Teams: Start Recording** (Mac) |
| Websites, files and folders | Open a page, a deep link, a document or a folder |
| Media | Play/pause, next, previous, volume, mute, brightness |
| Screenshots | Area, window or screen, to a file or the clipboard; the screenshot toolbar |
| System | Mission Control / Task View, Show Desktop, Lock, Sleep, Emoji, Spotlight / Search, Dark Mode… |
| Edit and windows | Copy, paste, undo; snap a window left or right, fill, centre, next display |
| Keyboard shortcuts | Any key combination, sent to the app in front |
| Automation | Apple Shortcuts and AppleScript (Mac), shell or PowerShell commands |
| Text | Snippets with {date}, {time}, {clipboard} and {selection} placeholders |
| AI prompts | Send the selected text with your prompt to Claude, ChatGPT, Perplexity or Gemini |
| Smart Actions | Several actions in a row, with pauses between them |

**In-app actions.** Halo knows the documented shortcuts of popular apps: Microsoft Teams, Zoom, Google
Meet, Slack, Webex, Discord, Outlook, Word, Excel, PowerPoint, Keynote, Notion, Figma, Photoshop,
Lightroom, Premiere Pro, Final Cut Pro, DaVinci Resolve, VS Code, Xcode, Chrome, Safari, Arc, Edge,
Spotify, Music, Finder, Mail and Notes. Give an app its own ring and its actions are listed first;
meeting controls such as **Mute**, **Camera** and **Raise Hand** can bring the app forward, act, and
return you to what you were doing. Where an app has no shortcut for something (Teams' **Start
Recording** and **Start Transcription**), Halo clicks the app's own buttons for you; add your own
with **Click Buttons…** and **Add by Pointing**. Some apps need a setting first (Zoom's shortcuts work from other
apps only when marked "global" in Zoom); the full list, with sources and Windows keys, is in
[docs/app-actions.json](docs/app-actions.json).

<p align="center"><img src="docs/images/teams.png" width="400" alt="The Add to Ring picker for a Microsoft Teams ring, listing Mute, Camera, Raise Hand and more"></p>

## Updates

Halo updates itself from this repository's
[Releases](https://github.com/srinidhibhat45/Halo/releases). It checks shortly after it starts and
then once a day, and asks before installing. On a Mac you can also choose **Check for Updates…**
from the menu bar icon; on Windows, from the tray icon. Turn automatic checks off in **About**.
On Linux, Halo tells you when there is a new version and opens its download page.

The macOS updater only installs a download whose checksum matches the one published with the
release and whose app identity matches Halo.

## Privacy and permissions

- Halo has no account, no analytics and no telemetry ([privacy policy](PRIVACY.md)). Your rings are stored in a readable JSON
  file: `~/Library/Application Support/Halo/config.json` on Mac, `%APPDATA%\Halo\config.json`
  on Windows, `~/.config/halo/config.json` on Linux.
- The only network request Halo makes on its own is the update check to GitHub. Actions you set up
  yourself (opening a website, an AI prompt) of course open what you asked for.
- macOS permissions:
  - **Accessibility** (needed): pressing keys, media keys, window layouts, reading selected text.
  - **Automation** (asked only if you use AppleScript or the Dark Mode switch).
  - Halo never needs Screen Recording: screenshots use your Mac's own screenshot shortcuts.
- Linux permissions: on Wayland, actions that press keys (paste, snippets, window layouts) need your OK.
  Your desktop asks once: turn on **Allow Remote Interaction** and choose **Share**. X11 needs nothing.

## Troubleshooting

**macOS won't open Halo and there's no "Open Anyway" button.** The button appears in
**Privacy & Security** only for about an hour after macOS blocked Halo, so open Halo once more and
go straight there. As an alternative, in Terminal:

```bash
xattr -dr com.apple.quarantine /Applications/Halo.app
```

That clears the "downloaded from the internet" mark from Halo only; then open Halo normally.

**The ring doesn't appear.** Another app may already use the shortcut: open **Settings › General**,
which shows whether the shortcut is active, and record a different one. Also check that Halo isn't
paused (menu bar or tray icon).

**macOS says Halo doesn't have Accessibility, but it's switched on.** macOS sometimes keeps an
entry for an older copy of Halo. Open **Halo Settings › Permissions** and click **Fix Access…**,
then switch Halo on once more when macOS asks. From the source folder, `make reset-permissions`
does the same.

**My mouse button opens the ring but releasing doesn't choose.** Your mouse software sends a quick
tap rather than holding the key. Use tap-then-click, or set **General › Selection** to
**Tap, Then Click**.

**Windows: an action doesn't work in an app running as administrator.** Windows doesn't let
normal apps send keys to administrator apps. Run Halo as administrator too, or avoid that app.

**Linux: the shortcut or an action doesn't work.** What works depends on your desktop, mostly on
whether it uses Wayland or X11; the [Linux guide](linux/README.md#what-works-where) lists it, with fixes.

## Building from source

### macOS

Needs macOS 26+ and Apple's Command Line Tools (`xcode-select --install`); Xcode isn't required.

```bash
cd macos
make install     # build Halo.app and install it in ~/Applications
make test        # run the unit tests
make run         # build and launch without installing
```

`Halo --render-snapshots <folder>` and `Halo --render-ui <folder>` render the ring and the
settings screens to PNG files, which helps when changing the design.

### Windows

Needs the .NET 10 SDK. The core library and its tests build anywhere; the app builds on Windows (or
anywhere with `-p:EnableWindowsTargeting=true`, though it only runs on Windows).

```bash
cd windows
dotnet test tests/Halo.Core.Tests
dotnet build Halo.Windows.sln -c Release
```

`windows/build/pack.ps1` produces `HaloSetup.exe` with [Velopack](https://velopack.io). See
[windows/README.md](windows/README.md) and [windows/ARCHITECTURE.md](windows/ARCHITECTURE.md).

### Linux

Needs the .NET 10 SDK.

```bash
dotnet test linux/tests/Halo.Linux.Tests
linux/build/package.sh     # Halo-linux-amd64.deb and Halo-linux-x64.tar.gz in linux/dist
```

See [linux/README.md](linux/README.md).

### Layout

```
macos/     The Mac app: Swift package (HaloCore library + Halo app), build and release scripts
windows/   The Windows app: .NET solution (Halo.Core library + WPF app), tests, packaging
linux/     The Linux app: Avalonia app on the same Halo.Core library, tests, packaging
docs/      Product spec, release notes, images
VERSION    The version of all three apps
```

## Publishing a release

1. Set the new version in `VERSION` and write `docs/release-notes/<version>.md`.
2. Commit and push, and check that CI is green: it also installs and runs the Windows installer and the
   Linux package on clean machines.
3. Create the release. This works from any computer with the [GitHub CLI](https://cli.github.com):

   ```bash
   gh release create v1.2.0 --target main --title "Halo 1.2.0" --notes-file docs/release-notes/1.2.0.md
   ```
4. GitHub Actions then builds the Mac disk image and update files, the Windows installer and update files
   and the Linux packages, and adds them to the release (about 10 minutes, longer when GitHub's Macs are
   busy). Installed copies offer the update within a day.

To sign the Mac app with your own certificate, or to try the exact files first, build them on your Mac:
`make release`, then `make publish` creates the release with them. It refuses if they weren't built from
the pushed commit or the version already exists.

## License

Halo is free software under the [GNU General Public License v3.0](LICENSE). You may use, study,
share and change it; if you share a changed version, it must stay under the GPL too.

"Logitech" and "Actions Ring" are trademarks of Logitech; Halo is an independent project.
