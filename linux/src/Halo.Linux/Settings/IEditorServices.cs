using Halo.App.Apps;
using Halo.App.Rendering;
using Halo.Core;
using Halo.Core.Editing;

namespace Halo.App.Settings;

/// <summary>Questions and files the settings pages need a dialog for.</summary>
internal interface IDialogs
{
    /// <summary>Asks a yes/no question; true for yes.</summary>
    Task<bool> ConfirmAsync(string title, string message);

    Task TellAsync(string title, string message);

    /// <summary>Lets the user pick an exported configuration; its content, or null when cancelled.</summary>
    Task<byte[]?> OpenConfigAsync();

    Task SaveConfigAsync(byte[] data);
}

/// <summary>What the ring editor needs from the app: dialogs, icons and the live overlay.</summary>
internal interface IEditorServices : IDialogs
{
    /// <summary>Draws slot icons (shared with the overlay so icons load once).</summary>
    SlotArtwork Artwork { get; }

    AppIconCache Icons { get; }

    /// <summary>
    /// Lets the user choose an action (searchable library plus installed apps), completing any
    /// details it needs (an app, a URL, a key combination…). Null when cancelled.
    /// </summary>
    Task<(HaloAction Action, string? Title)?> ChooseActionAsync();

    /// <summary>Lets the user choose an app (running apps first, then every launcher). Null when cancelled.</summary>
    Task<InstalledApp?> ChooseAppAsync(string title);

    /// <summary>Opens the real overlay at the screen centre in tap mode with this ring.</summary>
    void TryRing(RingTarget target);
}
