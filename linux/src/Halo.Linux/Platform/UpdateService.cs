using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using Avalonia.Threading;

namespace Halo.App.Platform;

internal enum UpdateState
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Failed,
}

/// <summary>
/// Looks for a newer release on GitHub shortly after launch and then daily (when
/// <c>checksForUpdates</c> is on, or when asked). Linux packages are installed by the user, so Halo
/// says there is one and opens its page.
/// </summary>
internal sealed class UpdateService : ObservableObject
{
    public const string RepositoryUrl = "https://github.com/srinidhibhat45/Halo";
    private const string LatestRelease = "https://api.github.com/repos/srinidhibhat45/Halo/releases/latest";

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    private UpdateState _state;
    private string? _detail;

    public UpdateService() => _timer.Tick += async (_, _) =>
    {
        _timer.Interval = TimeSpan.FromHours(24);
        if (AutomaticChecks) await CheckAsync();
    };

    /// <summary>Whether to check by itself (the <c>checksForUpdates</c> setting).</summary>
    public bool AutomaticChecks { get; set; } = true;

    public UpdateState State
    {
        get => _state;
        private set
        {
            Set(ref _state, value);
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(IsAvailable));
        }
    }

    public bool IsAvailable => State == UpdateState.Available;

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public string Summary => State switch
    {
        UpdateState.Checking => "Checking for updates…",
        UpdateState.UpToDate => "Halo is up to date.",
        UpdateState.Available => $"Version {_detail} is available. Download it and install it over this one; your rings are kept.",
        UpdateState.Failed => $"Couldn't check for updates: {_detail}",
        _ => "Halo looks for new versions on GitHub.",
    };

    public static string PageUrl => $"{RepositoryUrl}/releases/latest";

    public void Start() => _timer.Start();

    public async Task CheckAsync()
    {
        if (State == UpdateState.Checking) return;
        State = UpdateState.Checking;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Halo", CurrentVersion));
            using var response = await http.GetAsync(LatestRelease);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                State = UpdateState.UpToDate;   // nothing published yet
                return;
            }
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
            var latest = (json.RootElement.GetProperty("tag_name").GetString() ?? "").TrimStart('v');
            _detail = latest;
            State = IsNewer(latest, CurrentVersion) ? UpdateState.Available : UpdateState.UpToDate;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            _detail = e.Message;
            State = UpdateState.Failed;
        }
    }

    internal static bool IsNewer(string candidate, string current) =>
        Version.TryParse(candidate.Split('-')[0], out var a) && Version.TryParse(current.Split('-')[0], out var b) && a > b;
}
