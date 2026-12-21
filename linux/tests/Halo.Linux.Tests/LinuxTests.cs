using System.Runtime.CompilerServices;
using Halo.App.Actions;
using Halo.App.Apps;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.App.Rendering;
using Halo.App.Trigger;
using Halo.Core.Catalog;
using Halo.Core.Serialization;

namespace Halo.Linux.Tests;

internal static class Setup
{
    /// <summary>As <c>Main</c> does: before anything reads the catalog.</summary>
    [ModuleInitializer]
    internal static void UseLinux() => Host.Platform = HostPlatform.Linux;
}

public class SharedLibraryOnLinuxTests
{
    [Fact(DisplayName = "The default ring works on Linux and names nothing from Windows")]
    public void DefaultRing()
    {
        var slots = DefaultRings.Global().Slots;
        Assert.Equal(8, slots.Count(s => s.Action is not null));
        Assert.All(slots, s => Assert.True(s.Action!.Availability().IsAvailable, s.DisplayTitle()));
        Assert.DoesNotContain(slots, s => s.Action is AppAction { Target.BundleId: var id } && id.EndsWith(".exe", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "The library offers shell scripts instead of PowerShell and the Command Prompt")]
    public void Catalog()
    {
        var words = ActionCatalog.All.SelectMany(t => new[] { t.Title, t.Subtitle }).ToArray();
        Assert.DoesNotContain(words, w => w.Contains("PowerShell", StringComparison.Ordinal) || w.Contains("Command Prompt", StringComparison.Ordinal)
            || w.Contains("Snipping", StringComparison.Ordinal) || w.Contains("Copilot", StringComparison.Ordinal) || w.Contains("Task View", StringComparison.Ordinal));
        Assert.Contains(ActionCatalog.All, t => t.Id == "script.shell" && t.Availability.IsAvailable);
        Assert.True(new SystemAction(SystemCommand.DoNotDisturb).Availability().IsAvailable);
        Assert.False(new ShellAction(new ScriptSource("dir", "cmd")).Availability().IsAvailable);
    }

    [Fact(DisplayName = "Every icon the library and the default ring use has an outline")]
    public void Symbols()
    {
        var used = ActionCatalog.All.Select(t => t.Symbol)
            .Concat(ActionCatalog.All.Select(t => t.Action.DefaultSymbol()))
            .Concat(Enum.GetValues<ActionCategory>().Select(c => c.Symbol()))
            .Concat(SymbolGlyphs.Names);
        Assert.All(used.Distinct(), name => Assert.True(SymbolPaths.All.ContainsKey(name), name));
    }

    [Fact(DisplayName = "The Windows key is called Super")]
    public void KeyNames() => Assert.Equal("Super+Ctrl+H", new KeyCombo(VirtualKeys.H, Modifiers.Command | Modifiers.Control, "H").DisplayString);

    [Fact(DisplayName = "A ring made here survives saving and loading")]
    public void RoundTrip()
    {
        var config = HaloConfig.Default;
        Assert.Equal(config, HaloJson.Decode(HaloJson.Encode(config)));
    }
}

public class KeyTests
{
    [Fact(DisplayName = "Keys map to X11 and back")]
    public void RoundTrip()
    {
        ushort[] keys = [VirtualKeys.A, VirtualKeys.Z, VirtualKeys.D0, VirtualKeys.F1, VirtualKeys.F24, VirtualKeys.Escape, VirtualKeys.Left, VirtualKeys.NumPad9, VirtualKeys.LWin, VirtualKeys.OemPeriod];
        Assert.All(keys, vk => Assert.Equal(vk, KeyMap.VirtualKey(KeyMap.Keysym(vk))));
        Assert.Equal(0u, KeyMap.Keysym(0xFF));
    }

    [Fact(DisplayName = "The keypad works with Num Lock on and off")]
    public void Keypad()
    {
        Assert.Equal((ushort)(VirtualKeys.NumPad0 + 7), KeyMap.VirtualKey(0xffb7));   // KP_7
        Assert.Equal((ushort)(VirtualKeys.NumPad0 + 7), KeyMap.VirtualKey(0xff95));   // KP_Home
        Assert.Equal((ushort)(VirtualKeys.NumPad0 + 5), KeyMap.VirtualKey(0xff9d));   // KP_Begin
    }

    [Theory(DisplayName = "Characters map to the keysym that types them")]
    [InlineData('a', 0x61u)]
    [InlineData('é', 0xe9u)]
    [InlineData('\n', 0xff0du)]
    [InlineData('✓', 0x1002713u)]
    public void Characters(int character, uint keysym) => Assert.Equal(keysym, KeyMap.KeysymOf(character));

    [Fact(DisplayName = "Shortcuts are written the way GNOME and the portal expect")]
    public void Accelerators()
    {
        Assert.Equal("<Control><Shift><Alt>h", KeyMap.GnomeAccelerator(KeyCombo.DefaultTrigger));
        Assert.Equal("CTRL+SHIFT+ALT+h", KeyMap.PortalTrigger(KeyCombo.DefaultTrigger));
        Assert.Equal("<Super>Page_Up", KeyMap.GnomeAccelerator(new KeyCombo(VirtualKeys.PageUp, Modifiers.Command, "Page Up")));
        Assert.Null(KeyMap.GnomeAccelerator(new KeyCombo(0xFF, Modifiers.Control, "?")));
    }

    [Fact(DisplayName = "Modifiers convert to X11's bits and back")]
    public void ModifierBits()
    {
        const Modifiers all = Modifiers.Control | Modifiers.Shift | Modifiers.Option | Modifiers.Command;
        Assert.Equal(all, TriggerHook.FromMask(TriggerHook.Mask(all)));
        Assert.Equal(Modifiers.Control, TriggerHook.FromMask(Xlib.ControlMask | Xlib.LockMask | Xlib.Mod2Mask));   // Caps and Num Lock don't count
    }

    [Fact(DisplayName = "Shift alone can't be the ring's shortcut")]
    public void Problems()
    {
        Assert.NotNull(KeyLabels.Problem(new KeyCombo(VirtualKeys.H, Modifiers.Shift, "H"), out var refused));
        Assert.True(refused);
        Assert.Null(KeyLabels.Problem(KeyCombo.DefaultTrigger, out refused));
        Assert.False(refused);
    }
}

public sealed class DesktopTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("halo-tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string path, string content)
    {
        var file = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return file;
    }

    [Fact(DisplayName = "Launchers are read; actions, links and broken files are not mistaken for apps")]
    public void Launchers()
    {
        Write("user/org.example.Notes.desktop", "[Desktop Entry]\nType=Application\nName=My Notes\nExec=notes %U\nIcon=notes\nStartupWMClass=Notes\n\n[Desktop Action new]\nName=New Note\nExec=notes --new\n");
        Write("system/org.example.Notes.desktop", "[Desktop Entry]\nType=Application\nName=System Notes\nExec=notes\n");
        Write("system/kde/tool.desktop", "[Desktop Entry]\nType=Application\nName=Tool\nNoDisplay=true\n");
        Write("system/site.desktop", "[Desktop Entry]\nType=Link\nName=Site\nURL=https://example.com\n");
        Write("system/broken.desktop", "not a launcher");

        var entries = DesktopEntries.Scan([Path.Combine(_folder, "user"), Path.Combine(_folder, "system"), Path.Combine(_folder, "missing")]);

        Assert.Equal(["kde-tool", "org.example.Notes"], entries.Keys.Order(StringComparer.Ordinal));
        var notes = entries["org.example.Notes"];
        Assert.Equal(("My Notes", "notes %U", "notes", "Notes", false), (notes.Name, notes.Exec, notes.Icon, notes.WindowClass, notes.Hidden));   // the user's own wins
        Assert.True(entries["kde-tool"].Hidden);
    }

    [Theory(DisplayName = "Exec lines are split into words without file placeholders")]
    [InlineData("firefox %u", new[] { "firefox" })]
    [InlineData("env VAR=1 \"/opt/My App/run\" --new-window %F", new[] { "env", "VAR=1", "/opt/My App/run", "--new-window" })]
    [InlineData("sh -c \"echo \\\"hi\\\" 100%%\"", new[] { "sh", "-c", "echo \"hi\" 100%" })]
    public void Exec(string line, string[] words) => Assert.Equal(words, DesktopEntries.SplitExec(line));

    [Fact(DisplayName = "Icons come from the first theme that has them, large before small")]
    public void Icons()
    {
        Write("share/icons/hicolor/48x48/apps/notes.png", "");
        var large = Write("share/icons/hicolor/128x128/apps/notes.png", "");
        var themed = Write("share/icons/Yaru/scalable/apps/files.svg", "");
        Write("share/icons/hicolor/128x128/apps/files.png", "");
        var plain = Write("share/pixmaps/old.png", "");
        string[] data = [Path.Combine(_folder, "share")];

        Assert.Equal(large, AppIconCache.FindFile("notes", ["Yaru", "hicolor"], data));
        Assert.Equal(themed, AppIconCache.FindFile("files", ["Yaru", "hicolor"], data));
        Assert.Equal(plain, AppIconCache.FindFile("old", ["Yaru", "hicolor"], data));
        Assert.Equal(plain, AppIconCache.FindFile(plain, [], []));
        Assert.Null(AppIconCache.FindFile("nothing", ["hicolor"], data));
    }

    [Fact(DisplayName = "GNOME's list of shortcuts is read and written without losing anyone else's")]
    public void GnomeShortcuts()
    {
        Assert.Empty(DesktopShortcut.ParseList("@as []"));
        Assert.Equal(["/a/", "/b/"], DesktopShortcut.ParseList("['/a/', '/b/']"));
        Assert.Equal("['/a/', '/b/']", DesktopShortcut.FormatList(["/a/", "/b/"]));
        Assert.Equal("@as []", DesktopShortcut.FormatList([]));
    }

    [Fact(DisplayName = "Windows snap to exact halves of the work area")]
    public void Halves()
    {
        var work = new PixelBounds(10, 32, 1367, 735);
        var window = new PixelBounds(100, 100, 400, 300);
        var left = WindowActions.Arranged(WindowCommand.LeftHalf, window, work);
        var right = WindowActions.Arranged(WindowCommand.RightHalf, window, work);
        Assert.Equal(work.Left, left.Left);
        Assert.Equal(left.Right, right.Left);
        Assert.Equal(work.Right, right.Right);
        Assert.Equal(new PixelBounds(493, 249, 400, 300), WindowActions.Arranged(WindowCommand.Center, window, work));
    }

    [Theory(DisplayName = "The family is read from GNOME's font setting")]
    [InlineData("'Ubuntu Sans 11'", "Ubuntu Sans")]
    [InlineData("'Cantarell Semi-Bold Italic 10.5'", "Cantarell")]
    [InlineData("'Adwaita Sans, Bold 11'", "Adwaita Sans")]
    [InlineData("'Noto Sans'", "Noto Sans")]
    public void Fonts(string setting, string family) => Assert.Equal(family, DesktopFont.FamilyOf(setting));

    [Theory(DisplayName = "Only a higher version is an update")]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.10.0", "1.9.9", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("0.9.0", "1.0.0", false)]
    [InlineData("nonsense", "1.0.0", false)]
    public void Updates(string candidate, string current, bool newer) => Assert.Equal(newer, UpdateService.IsNewer(candidate, current));
}
