using System.Net.Sockets;
using System.Text;

namespace Halo.App.Platform;

/// <summary>
/// One Halo per session. The running copy holds a lock and listens on a private socket; starting
/// Halo again (or <c>halo --toggle</c>, which desktop shortcuts run) sends it a command and exits.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    public const string Toggle = "toggle", Settings = "settings", Quit = "quit";

    private readonly FileStream _lock;
    private readonly Socket _listener;

    private SingleInstance(FileStream fileLock, Socket listener)
    {
        _lock = fileLock;
        _listener = listener;
    }

    private static string SocketPath => Path.Combine(Session.RuntimeDirectory, "halo.sock");

    /// <summary>Becomes the running copy, or returns null when another one already is.</summary>
    public static SingleInstance? TryAcquire()
    {
        FileStream fileLock;
        try
        {
            // An advisory lock: released by the system even if Halo is killed.
            fileLock = new FileStream(Path.Combine(Session.RuntimeDirectory, "halo.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
        File.Delete(SocketPath);   // left over from a copy that was killed
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
        File.SetUnixFileMode(SocketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        listener.Listen(8);
        return new SingleInstance(fileLock, listener);
    }

    /// <summary>Sends a command to the running copy; false when there is none.</summary>
    public static bool Send(string command)
    {
        // A copy that is just starting may hold the lock but not listen yet.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(SocketPath));
                socket.Send(Encoding.UTF8.GetBytes(command + "\n"));
                return true;
            }
            catch (SocketException)
            {
                Thread.Sleep(50);
            }
        }
        return false;
    }

    /// <summary>Calls <paramref name="onCommand"/> (on a background thread) for every command received.</summary>
    public void Listen(Action<string> onCommand) => _ = Task.Run(async () =>
    {
        var buffer = new byte[64];
        while (true)
        {
            try
            {
                using var client = await _listener.AcceptAsync();
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                var count = await client.ReceiveAsync(buffer, limit.Token);
                if (count > 0) onCommand(Encoding.UTF8.GetString(buffer, 0, count).Trim());
            }
            catch (OperationCanceledException)
            {
                // Connected but sent nothing.
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                return;   // shutting down
            }
        }
    });

    public void Dispose()
    {
        _listener.Dispose();
        try { File.Delete(SocketPath); } catch (IOException) { }
        _lock.Dispose();
    }
}
