# Halo for Linux

Press a shortcut and a ring of actions appears around the pointer; point and click, or hold the
shortcut, point and let go. The Linux version of Halo shares its ring, actions and configuration
format with the Windows app.

<p align="center"><img src="../docs/images/linux.png" width="640" alt="Halo on Ubuntu: the ring open over its settings window"></p>

Made for Ubuntu 22.04 or later (64-bit Intel or AMD), with GNOME on Wayland or X11. It also runs on
other distributions and desktops; see [what works where](#what-works-where).

## Install

### Ubuntu, Debian, Linux Mint, Pop!_OS…

1. Download [Halo-linux-amd64.deb](https://github.com/srinidhibhat45/Halo/releases/latest/download/Halo-linux-amd64.deb).
2. Open it with your software installer, or in a terminal:

   ```bash
   sudo apt install ./Halo-linux-amd64.deb
   ```
3. Open **Halo** from your apps.

To update, install a newer `.deb` over it. To remove it: `sudo apt remove halo`.

### Other distributions

Unpack [Halo-linux-x64.tar.gz](https://github.com/srinidhibhat45/Halo/releases/latest/download/Halo-linux-x64.tar.gz)
and run its installer. It installs for your user only, without administrator rights:

```bash
tar -xzf Halo-linux-x64.tar.gz
./halo/install.sh             # ./halo/install.sh --remove takes it away again
```

## Use

- The default shortcut is **Ctrl+Shift+Alt+H**; change it in **Halo Settings › General**. The command
  `halo --toggle` opens the ring too, for any other tool that can run a command.
- **Mouse button:** give the button this shortcut with
  [Input Remapper](https://github.com/sezanzeb/input-remapper), or with
  [Piper](https://github.com/libratbag/piper) for gaming mice. A mouse that stores its buttons in
  its own memory can also be set up once on Windows.
- Rings and settings are saved in `~/.config/halo`. **Export** and **Import** in Settings move them
  between computers, also from and to Windows; pick your apps again after changing systems.

### The permission to press keys (Wayland)

Actions that press keys (paste, text snippets, keyboard shortcuts, window layouts) need your
permission on Wayland. The first time, your desktop shows a **Remote Desktop** dialog: turn on
**Allow Remote Interaction** and choose **Share**. Halo only asks for the keyboard, not the screen,
and nothing leaves your computer. It is asked once.

## What works where

| | X11 | GNOME on Wayland (Ubuntu's default) | Other Wayland desktops (KDE Plasma…) |
|---|---|---|---|
| Opening the ring | ✓ | ✓ Halo adds itself to GNOME's custom shortcuts | ✓ your desktop asks once |
| Tap, then click or press a number | ✓ | ✓ | ✓ |
| Hold, point and let go | ✓ | – GNOME doesn't tell apps when keys are released | ✓ |
| Apps, websites, files, media, volume, scripts, AI prompts | ✓ | ✓ | ✓ |
| Pressing keys, pasting | ✓ | ✓ after you allow it | ✓ after you allow it |
| Rings for one app, switching to an open app, closing it | ✓ | Only for apps that use X11; others are opened from their launcher | Only for apps that use X11 |
| Window layouts | ✓ | Halves, maximize, minimize, next monitor, full screen, close | Same |
| Glass look | Frosted | Solid: apps can't see the screen | Solid |

Tested on Ubuntu 26.04 (GNOME 50 on Wayland, and X11), and by CI on Ubuntu 22.04 and 24.04 (X11).
KDE Plasma, Xfce and others use the same standards but haven't been tested yet; please report what you find.

Mac-only actions (Apple Shortcuts, AppleScript, menu commands) and Windows scripts stay in an imported
ring but can't run here.

## Troubleshooting

- **The shortcut does nothing.** Look under the shortcut in **Settings › General**, which says how it is
  connected. On Wayland desktops without a way for apps to add shortcuts, add one yourself in the
  desktop's keyboard settings that runs `halo --toggle`.
- **No icon in the top bar.** Ubuntu shows it; plain GNOME needs the *AppIndicator* extension. Opening
  Halo again from your apps shows its settings.
- **The ring has a black background** (X11 without a compositor, such as plain i3). Start one, for
  example `picom`.
- **Halo still asks for the permission each time, or you want to withdraw it.** Delete
  `~/.local/state/halo/keyboard-permission`.
- **After removing Halo** its shortcut stays in GNOME's **Settings › Keyboard › Custom Shortcuts**;
  delete it there.

## Build

Needs the .NET 10 SDK; packaging also needs `dpkg-deb`.

```bash
dotnet test linux/tests/Halo.Linux.Tests   # unit tests
dotnet run --project linux/src/Halo.Linux  # run from source
linux/build/package.sh                     # .deb and .tar.gz in linux/dist
linux/build/self-test.sh                   # check the installed copy on a virtual X11 screen
```

`ARCH=arm64 linux/build/package.sh` builds for 64-bit ARM (not tested).

## How it is built

C# / .NET 10 with [Avalonia](https://avaloniaui.net). The model, catalog, geometry, interaction and
motion are the Windows app's [`Halo.Core`](../windows/src/Halo.Core), which picks Linux names and
defaults when `Host.Platform` says so; the ring's painters, view models and overlay controller are
twins of the Windows app's with the same names (see
[windows/ARCHITECTURE.md](../windows/ARCHITECTURE.md)). What is different here:

| Part | How it works on Linux |
|---|---|
| Window (`Overlay/OverlayWindow`) | One transparent X11 window over every monitor that bypasses the window manager. On Wayland it runs in Xwayland; covering the screen is also how Halo learns where the pointer is |
| Shortcut (`Trigger/`, `Platform/DesktopShortcut`) | X11: a key grab on its own thread, with presses and releases. GNOME on Wayland: a custom shortcut that runs `halo --toggle`. Others: the GlobalShortcuts portal |
| Keys while the ring is open | X11: a keyboard grab. Wayland: an invisible window that takes the focus and gives it back (`Trigger/FocusWindow`) |
| Pressing keys (`Interop/KeySender`) | X11: XTest. Wayland: the RemoteDesktop portal |
| Selected text | The PRIMARY selection, so nothing is copied and no key is pressed |
| Apps (`Apps/`) | `.desktop` launchers and icon themes; windows through EWMH (X11 apps only, on Wayland) |
| Key codes in configs | Windows virtual-key codes, mapped to keysyms in `Interop/KeyMap` |
| One copy (`Platform/SingleInstance`) | A lock and a private socket in `$XDG_RUNTIME_DIR` |
| Icons (`Rendering/SymbolPaths`) | Outlines from Fluent UI System Icons, generated by `build/gen-symbols.py` |

Third-party components and their licences are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
