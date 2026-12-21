using System.Globalization;

namespace Halo.App.Apps;

/// <summary>An app's launcher (a <c>.desktop</c> file).</summary>
/// <param name="Id">The file's name without <c>.desktop</c>: what app slots and app rings store.</param>
internal sealed record DesktopEntry(string Id, string Name, string Path, string Exec, string? Icon, string? WindowClass, bool Hidden);

/// <summary>The installed apps' launchers: system, user, Flatpak and Snap.</summary>
internal static class DesktopEntries
{
    private static readonly Lock Gate = new();
    private static Dictionary<string, DesktopEntry>? s_entries;

    /// <summary>Data folders in order of precedence (the user's own first).</summary>
    public static IReadOnlyList<string> DataDirectories { get; } = Directories();

    /// <summary>Every launcher by id, read once.</summary>
    public static IReadOnlyDictionary<string, DesktopEntry> All
    {
        get
        {
            lock (Gate) return s_entries ??= Scan(DataDirectories.Select(d => System.IO.Path.Combine(d, "applications")));
        }
    }

    public static DesktopEntry? Find(string id) =>
        All.GetValueOrDefault(id) ?? All.Values.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The launcher behind a window, from its class, instance and program names.</summary>
    public static DesktopEntry? Match(string windowClass, string instance, string? executable)
    {
        bool Same(string? a, string? b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var shown = All.Values.OrderBy(e => e.Hidden).ToArray();
        return shown.FirstOrDefault(e => Same(e.WindowClass, windowClass) || Same(e.WindowClass, instance))
            ?? shown.FirstOrDefault(e => Same(e.Id, windowClass) || Same(e.Id, instance))
            ?? shown.FirstOrDefault(e => Same(e.Id.Split('.')[^1], windowClass) || Same(e.Name, windowClass))
            ?? shown.FirstOrDefault(e => Same(Program(e.Exec), executable) || Same(Program(e.Exec), instance));
    }

    public static Dictionary<string, DesktopEntry> Scan(IEnumerable<string> folders)
    {
        var entries = new Dictionary<string, DesktopEntry>(StringComparer.Ordinal);
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.desktop", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                var id = System.IO.Path.ChangeExtension(System.IO.Path.GetRelativePath(folder, file), null).Replace('/', '-');
                if (entries.ContainsKey(id)) continue;   // an earlier folder overrides it
                if (Parse(file, id) is { } entry) entries[id] = entry;
            }
        }
        return entries;
    }

    /// <summary>Reads a launcher; null when it isn't an app or can't be read.</summary>
    public static DesktopEntry? Parse(string file, string id)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var inEntry = false;
        foreach (var line in lines)
        {
            if (line.StartsWith('[')) inEntry = line.Trim() == "[Desktop Entry]";
            else if (inEntry && line.IndexOf('=', StringComparison.Ordinal) is > 0 and var i && !line.StartsWith('#')) values.TryAdd(line[..i].Trim(), line[(i + 1)..].Trim());
        }
        if (values.GetValueOrDefault("Type") != "Application" || !values.TryGetValue("Name", out var name)) return null;
        var culture = CultureInfo.CurrentUICulture;
        name = values.GetValueOrDefault($"Name[{culture.Name.Replace('-', '_')}]") ?? values.GetValueOrDefault($"Name[{culture.TwoLetterISOLanguageName}]") ?? name;
        var hidden = values.GetValueOrDefault("NoDisplay") == "true" || values.GetValueOrDefault("Hidden") == "true";
        return new DesktopEntry(id, name, file, values.GetValueOrDefault("Exec") ?? "", values.GetValueOrDefault("Icon"), values.GetValueOrDefault("StartupWMClass"), hidden);
    }

    /// <summary>
    /// The words of an <c>Exec=</c> line, without the <c>%f</c>-style placeholders for files Halo doesn't pass.
    /// </summary>
    public static IReadOnlyList<string> SplitExec(string exec)
    {
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        for (var i = 0; i < exec.Length; i++)
        {
            var c = exec[i];
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (quoted && c == '\\' && i + 1 < exec.Length) word.Append(exec[++i]);
            else if (c == '%' && i + 1 < exec.Length)
            {
                if (exec[++i] == '%') word.Append('%');
            }
            else if (!quoted && c == ' ') Flush();
            else word.Append(c);
        }
        Flush();
        return words;

        void Flush()
        {
            if (word.Length > 0 || any) words.Add(word.ToString());
            word.Clear();
            any = false;
        }
    }

    /// <summary>The program an <c>Exec=</c> line starts, looking through <c>env VAR=…</c>, <c>flatpak run</c> and Snap wrappers.</summary>
    private static string? Program(string exec) =>
        SplitExec(exec).Where(w => w != "env" && !w.Contains('=', StringComparison.Ordinal)).Select(System.IO.Path.GetFileName).FirstOrDefault();

    private static string[] Directories()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var user = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } own ? own : System.IO.Path.Combine(home, ".local", "share");
        var system = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } dirs ? dirs : "/usr/local/share:/usr/share";
        return new[] { user }.Concat(system.Split(':', StringSplitOptions.RemoveEmptyEntries))
            .Concat([System.IO.Path.Combine(user, "flatpak/exports/share"), "/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop", "/usr/local/share", "/usr/share"])
            .Select(d => d.TrimEnd('/')).Distinct().ToArray();
    }
}
