using Halo.App.Interop;
using Halo.Core;

namespace Halo.App.Actions;

/// <summary>What an action runs against, captured when the ring opened.</summary>
/// <param name="Window">The window that was in front (0 when the desktop doesn't say, as on Wayland).</param>
/// <param name="FrontApp">Its app, if known.</param>
/// <param name="Anchor">The ring's centre in physical screen pixels (toasts appear near it).</param>
/// <param name="Trigger">The trigger, so synthesised keys wait until its modifiers are released.</param>
internal sealed record ActionContext(nint Window, AppIdentity? FrontApp, string SlotTitle, (int X, int Y) Anchor, KeyCombo? Trigger)
{
    /// <summary>Waits (briefly) for the trigger's modifiers to be released, then releases any still held.</summary>
    public Task ReleaseTriggerModifiersAsync() =>
        KeySender.WaitForModifiersReleasedAsync(Trigger?.Modifiers ?? Modifiers.None, TimeSpan.FromMilliseconds(300));
}

/// <summary>How an action went.</summary>
internal abstract record ActionOutcome
{
    private ActionOutcome() { }

    /// <param name="Confirm">The action has no visible effect (copy, media keys…): show a brief confirmation.</param>
    public sealed record Success(bool Confirm = false) : ActionOutcome;

    /// <summary>Done, with something worth telling the user ("Saved to Screenshots").</summary>
    public sealed record SuccessWithMessage(string Message) : ActionOutcome;

    public sealed record Failed(string Message) : ActionOutcome;

    public static ActionOutcome Done { get; } = new Success();
    public static ActionOutcome Confirmed { get; } = new Success(Confirm: true);
}
