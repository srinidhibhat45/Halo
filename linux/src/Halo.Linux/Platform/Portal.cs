using System.Collections.Concurrent;
using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace Halo.App.Platform;

/// <summary>Writes a D-Bus method's arguments.</summary>
internal delegate void WriteArguments(ref MessageWriter writer);

/// <summary>
/// The desktop portal (<c>org.freedesktop.portal.Desktop</c>): how apps ask a Wayland desktop for
/// things it guards, such as screenshots, global shortcuts and pressing keys.
/// </summary>
internal static class Portal
{
    public const string Service = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop";
    /// <summary>Halo's name to the desktop; also the name of its launcher file.</summary>
    public const string AppId = "io.github.srinidhibhat45.Halo";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly ConcurrentDictionary<string, uint> Versions = [];
    private static DBusConnection? s_connection;
    private static int s_token;

    /// <summary>What the user (or the desktop) answered.</summary>
    public readonly record struct Answer(bool Accepted, IReadOnlyDictionary<string, VariantValue> Results)
    {
        public static Answer Refused { get; } = new(false, new Dictionary<string, VariantValue>());
        public string? Text(string key) => Results.TryGetValue(key, out var value) && value.Type == VariantValueType.String ? value.GetString() : null;
    }

    /// <summary>The session bus, connected on first use; null when there is none.</summary>
    public static async Task<DBusConnection?> ConnectAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (s_connection is not null) return s_connection;
            if (DBusAddress.Session is not { } address) return null;
            var connection = new DBusConnection(address);
            await connection.ConnectAsync();
            // Tells newer portals which app this is, so permissions are remembered for Halo. Older ones work it out.
            await TryCallAsync(connection, "org.freedesktop.host.portal.Registry", "Register", "sa{sv}", (ref MessageWriter w) =>
            {
                w.WriteString(AppId);
                w.WriteDictionary(new Dictionary<string, VariantValue>());
            });
            return s_connection = connection;
        }
        catch (Exception e) when (e is DBusExceptionBase or IOException or System.Net.Sockets.SocketException)
        {
            Trace.TraceWarning($"No session bus: {e.Message}");
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The version of a portal interface, or 0 when this desktop doesn't offer it.</summary>
    public static async Task<uint> VersionAsync(string portal)
    {
        if (Versions.TryGetValue(portal, out var known)) return known;
        if (await ConnectAsync() is not { } connection) return 0;
        uint version = 0;
        try
        {
            var message = Message(connection, "org.freedesktop.DBus.Properties", "Get", "ss", (ref MessageWriter w) =>
            {
                w.WriteString($"org.freedesktop.portal.{portal}");
                w.WriteString("version");
            });
            version = await connection.CallMethodAsync(message, static (Message m, object? _) =>
            {
                var reader = m.GetBodyReader();
                return reader.ReadVariantValue().GetUInt32();
            }, null).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is DBusExceptionBase or TimeoutException)
        {
            // Not offered here.
        }
        return Versions[portal] = version;
    }

    /// <summary>Calls a portal method without waiting for more than its acknowledgement; false when it was refused.</summary>
    public static async Task<bool> CallAsync(string portal, string method, string signature, WriteArguments arguments) =>
        await ConnectAsync() is { } connection && await TryCallAsync(connection, $"org.freedesktop.portal.{portal}", method, signature, arguments);

    /// <summary>
    /// Calls a portal method that answers later with a <c>Response</c> signal, and waits for it
    /// (the user may be looking at a permission dialog).
    /// </summary>
    /// <param name="signature">The method's arguments, ending in its options (<c>a{sv}</c>).</param>
    /// <param name="arguments">Writes the arguments before the options, if any.</param>
    public static async Task<Answer> AskAsync(string portal, string method, string signature, WriteArguments? arguments, Dictionary<string, VariantValue> options, TimeSpan timeout)
    {
        if (await ConnectAsync() is not { UniqueName: { } name } connection) return Answer.Refused;
        var token = NewToken();
        var path = $"{Root}/request/{name.TrimStart(':').Replace('.', '_')}/{token}";
        options["handle_token"] = token;
        var answer = new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Listen before asking: the answer can come before the call returns.
            using var watch = await connection.WatchSignalAsync(Service, path, "org.freedesktop.portal.Request", "Response", static (Message m, object? _) =>
            {
                var reader = m.GetBodyReader();
                var code = reader.ReadUInt32();
                return new Answer(code == 0, reader.ReadDictionaryOfStringToVariantValue());
            }, (Notification<Answer> n) => answer.TrySetResult(n.HasValue ? n.Value : Answer.Refused), ObserverFlags.None, false, null);

            var message = Message(connection, $"org.freedesktop.portal.{portal}", method, signature, (ref MessageWriter w) =>
            {
                arguments?.Invoke(ref w);
                w.WriteDictionary(options);
            });
            await connection.CallMethodAsync(message).WaitAsync(TimeSpan.FromSeconds(10));
            return await answer.Task.WaitAsync(timeout);
        }
        catch (Exception e) when (e is DBusExceptionBase or TimeoutException)
        {
            Trace.TraceWarning($"Portal {portal}.{method}: {e.Message}");
            return Answer.Refused;
        }
    }

    /// <summary>Opens a portal session (for shortcuts or remote control); its path, or null when refused.</summary>
    public static async Task<string?> OpenSessionAsync(string portal)
    {
        var answer = await AskAsync(portal, "CreateSession", "a{sv}", null, new() { ["session_handle_token"] = NewToken() }, TimeSpan.FromSeconds(10));
        if (!answer.Accepted || !answer.Results.TryGetValue("session_handle", out var handle)) return null;
        return handle.Type == VariantValueType.ObjectPath ? handle.GetObjectPathAsString() : handle.GetString();
    }

    private static string NewToken() => $"halo{Environment.ProcessId}_{Interlocked.Increment(ref s_token)}";

    private static async Task<bool> TryCallAsync(DBusConnection connection, string iface, string method, string signature, WriteArguments arguments)
    {
        try
        {
            await connection.CallMethodAsync(Message(connection, iface, method, signature, arguments)).WaitAsync(TimeSpan.FromSeconds(5));
            return true;
        }
        catch (Exception e) when (e is DBusExceptionBase or TimeoutException)
        {
            Trace.TraceInformation($"{iface}.{method}: {e.Message}");
            return false;
        }
    }

    private static MessageBuffer Message(DBusConnection connection, string iface, string method, string signature, WriteArguments arguments)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, Root, iface, method, signature);
            arguments(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }
}
