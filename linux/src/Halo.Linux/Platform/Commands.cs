using System.ComponentModel;
using System.Diagnostics;

namespace Halo.App.Platform;

/// <summary>What a command printed and how it ended.</summary>
internal readonly record struct CommandResult(int ExitCode, string Output, string Error)
{
    public bool Ok => ExitCode == 0;
}

/// <summary>Runs the desktop's own command-line tools (gsettings, gdbus, pactl…). Arguments are never parsed by a shell.</summary>
internal static class Commands
{
    private static readonly Dictionary<string, string?> Found = [];

    /// <summary>The full path of a program on PATH, or null.</summary>
    public static string? Find(string name)
    {
        lock (Found)
        {
            if (Found.TryGetValue(name, out var cached)) return cached;
            var path = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin").Split(':', StringSplitOptions.RemoveEmptyEntries)
                .Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
            return Found[name] = path;
        }
    }

    public static bool Exists(string name) => Find(name) is not null;

    /// <summary>Runs a tool to the end and returns what it said. A missing tool or a timeout is a failed result.</summary>
    public static async Task<CommandResult> RunAsync(string name, IEnumerable<string> arguments, TimeSpan? timeout = null)
    {
        if (Find(name) is not { } exe) return new CommandResult(127, "", $"{name} isn't installed.");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info);
            if (process is null) return new CommandResult(126, "", $"{name} didn't start.");
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new CommandResult(124, "", $"{name} took too long.");
            }
            return new CommandResult(process.ExitCode, (await output).Trim(), (await error).Trim());
        }
        catch (Win32Exception e)
        {
            return new CommandResult(126, "", e.Message);
        }
    }

    public static Task<CommandResult> RunAsync(string name, params string[] arguments) => RunAsync(name, arguments, null);

    /// <summary>Starts a program that lives on after this call (an app, a screenshot tool). False when it isn't there.</summary>
    public static bool Start(string name, params string[] arguments)
    {
        var exe = name.Contains('/', StringComparison.Ordinal) ? name : Find(name);
        if (exe is null) return false;
        // setsid keeps the app running (and out of Halo's process group) when Halo quits.
        var info = Find("setsid") is { } setsid ? new ProcessStartInfo(setsid) { ArgumentList = { "--fork", exe } } : new ProcessStartInfo(exe);
        info.UseShellExecute = false;
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Calls a D-Bus method through <c>gdbus</c>.</summary>
    public static Task<CommandResult> BusAsync(bool system, string destination, string path, string method, params string[] arguments) =>
        RunAsync("gdbus", ["call", system ? "--system" : "--session", "--timeout", "4", "--dest", destination, "--object-path", path, "--method", method, .. arguments]);

    /// <summary>A GNOME setting's value as gsettings prints it, or null when the schema or key isn't there.</summary>
    public static async Task<string?> GetSettingAsync(string schema, string key) =>
        await RunAsync("gsettings", "get", schema, key) is { Ok: true } result ? result.Output : null;

    public static async Task<bool> SetSettingAsync(string schema, string key, string value) =>
        (await RunAsync("gsettings", "set", schema, key, value)).Ok;
}
