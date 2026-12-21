using System.Collections.Concurrent;
using Avalonia.Threading;
using Halo.App.Interop;
using Halo.Core;
using static Halo.App.Interop.Xlib;

namespace Halo.App.Trigger;

/// <summary>Keys the open ring responds to.</summary>
internal enum NavigationKind
{
    Escape, Confirm, Back, Tab, ShiftTab, Up, Down, Left, Right, Digit, Keypad,
}

/// <param name="Digit">For <see cref="NavigationKind.Digit"/> and <see cref="NavigationKind.Keypad"/>: 0–9.</param>
internal readonly record struct NavigationKey(NavigationKind Kind, int Digit = 0);

/// <summary>A key pressed while recording a new shortcut.</summary>
/// <param name="Vk">The key, or 0 when only the held modifiers changed (for live display).</param>
internal readonly record struct RecordedKey(ushort Vk, Modifiers Modifiers);

/// <summary>
/// The keyboard side of the ring: the trigger's presses and releases, the keys that work while the
/// ring is open, and shortcut recording.
/// </summary>
/// <remarks>
/// <para>On X11 a thread with its own connection grabs the trigger from the X server, so it never
/// reaches the app in front, and grabs the keyboard while the ring is open or recording.</para>
/// <para>Wayland doesn't let apps do that. There the desktop runs <c>halo --toggle</c> or tells Halo
/// through a portal, and those arrive through <see cref="Press"/> and <see cref="Release"/>.
/// While the ring is open a <see cref="FocusWindow"/> holds the keyboard for it.</para>
/// </remarks>
internal sealed unsafe class TriggerHook : IDisposable
{
    /// <summary>A key grab matches the lock keys exactly, so grab every combination of Caps Lock and Num Lock.</summary>
    private static readonly uint[] LockVariants = [0, LockMask, Mod2Mask, LockMask | Mod2Mask];
    private const uint ModifierBits = ShiftMask | ControlMask | Mod1Mask | Mod4Mask;

    private readonly ConcurrentQueue<Action<nint>> _requests = new();
    private readonly bool _grabsTrigger;
    private readonly Thread? _thread;
    private readonly int _wakeRead = -1, _wakeWrite = -1;
    private readonly nint _display;
    private readonly nint _root;
    private volatile bool _running = true;

    // Only used on the hook thread.
    private KeyCombo? _grabbed;
    private byte _grabbedKey;
    private bool _latched;
    private bool _navigating, _recordingKeys, _hasKeyboard;
    private FocusWindow? _focus;

    // Only used on the UI thread.
    private KeyCombo? _trigger;
    private Action<RecordedKey>? _recorder;
    private bool _suspended;

    /// <param name="grabsTrigger">Take the trigger from the X server (X11), rather than being told about it (Wayland).</param>
    public TriggerHook(bool grabsTrigger)
    {
        _grabsTrigger = grabsTrigger;
        if (XConnection.Current is null) return;
        _display = XOpenDisplay(null);
        if (_display == 0) return;
        _root = XDefaultRootWindow(_display);
        // Holding a key repeats its press only, so a release is always a real one.
        XkbSetDetectableAutoRepeat(_display, 1, out _);
        var pipe = stackalloc int[2];
        if (Pipe(pipe) != 0) return;
        (_wakeRead, _wakeWrite) = (pipe[0], pipe[1]);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Halo keyboard" };
        _thread.Start();
    }

    /// <summary>Raised on the UI thread with the press time (seconds, <see cref="HaloClock"/>).</summary>
    public event Action<double>? TriggerPressed;

    /// <summary>Raised on the UI thread with the release time.</summary>
    public event Action<double>? TriggerReleased;

    /// <summary>Raised on the UI thread for navigation keys while <see cref="IsNavigating"/>.</summary>
    public event Action<NavigationKey>? Navigation;

    /// <summary>Raised on the UI thread when the shortcut to listen for changed.</summary>
    public event Action<KeyCombo?>? TriggerChanged;

    /// <summary>X11: whether the last shortcut could be taken (false: another app has it).</summary>
    public bool IsInstalled { get; private set; } = true;

    /// <summary>The combo that opens the ring; null disables the trigger.</summary>
    public KeyCombo? Trigger
    {
        get => _trigger;
        set
        {
            if (_trigger == value) return;
            _trigger = value;
            Regrab();
            TriggerChanged?.Invoke(value);
        }
    }

    /// <summary>True while the trigger is down (its key-up not seen yet).</summary>
    public bool IsTriggerHeld { get; private set; }

    /// <summary>While true the trigger is ignored (Halo paused).</summary>
    public bool IsSuspended
    {
        get => _suspended;
        set
        {
            _suspended = value;
            Regrab();
        }
    }

    public bool IsNavigating { get; private set; }

    /// <summary>The trigger went down (from the desktop).</summary>
    public void Press(double time)
    {
        if (_suspended) return;
        IsTriggerHeld = true;
        TriggerPressed?.Invoke(time);
    }

    /// <summary>The trigger came up (from the desktop).</summary>
    public void Release(double time)
    {
        if (!IsTriggerHeld) return;
        IsTriggerHeld = false;
        TriggerReleased?.Invoke(time);
    }

    /// <summary>Starts grabbing navigation keys (the ring opened).</summary>
    public void BeginNavigation()
    {
        IsNavigating = true;
        Request(d =>
        {
            _navigating = true;
            if (!_grabsTrigger) (_focus ??= new FocusWindow(d)).Show();
            UpdateKeyboardGrab(d);
        });
    }

    /// <summary>Releases navigation keys (the ring closed).</summary>
    public void EndNavigation()
    {
        IsNavigating = false;
        Request(d =>
        {
            _navigating = false;
            UpdateKeyboardGrab(d);
            _focus?.Hide();
        });
    }

    /// <summary>Reports every key press (and modifier change) to <paramref name="onKey"/> on the UI thread until <see cref="EndRecording"/>.</summary>
    public void BeginRecording(Action<RecordedKey> onKey)
    {
        _recorder = onKey;
        Request(d => { _recordingKeys = true; UpdateKeyboardGrab(d); });
    }

    public void EndRecording()
    {
        if (_recorder is null) return;
        _recorder = null;
        Request(d => { _recordingKeys = false; UpdateKeyboardGrab(d); });
    }

    /// <summary>Acts as if a navigation key had been pressed (for the self-test).</summary>
    public void Simulate(ushort vk)
    {
        if (IsNavigating && Map(vk, shift: false) is { } key) Navigation?.Invoke(key);
    }

    public void Dispose()
    {
        _running = false;
        Request(_ => { });
        if (_thread?.Join(500) != true) return;
        XCloseDisplay(_display);   // also releases every grab
        _ = Close(_wakeRead);
        _ = Close(_wakeWrite);
    }

    private void Regrab()
    {
        if (!_grabsTrigger) return;
        var wanted = _suspended ? null : _trigger;
        Request(d => Grab(d, wanted));
    }

    private void Request(Action<nint> request)
    {
        if (_wakeWrite < 0) return;
        _requests.Enqueue(request);
        byte wake = 1;
        _ = Write(_wakeWrite, &wake, 1);
    }

    private static void Post(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Send);

    // Hook thread

    private void Loop()
    {
        var fds = stackalloc PollFd[2];
        fds[0] = new PollFd { fd = XConnectionNumber(_display), events = PollIn };
        fds[1] = new PollFd { fd = _wakeRead, events = PollIn };
        var drain = stackalloc byte[64];
        while (_running)
        {
            while (XPending(_display) > 0)
            {
                XNextEvent(_display, out var e);
                if (e.type is KeyPress or KeyRelease) Handle(e.key, e.type == KeyPress);
            }
            while (_requests.TryDequeue(out var request)) request(_display);
            XFlush(_display);
            if (XPending(_display) > 0) continue;
            _ = Poll(fds, 2, -1);
            if ((fds[1].revents & PollIn) != 0) _ = Read(_wakeRead, drain, 64);
        }
    }

    private void Grab(nint d, KeyCombo? combo)
    {
        if (_grabbed is { } old)
        {
            foreach (var locks in LockVariants) XUngrabKey(d, _grabbedKey, Mask(old.Modifiers) | locks, _root);
        }
        _grabbed = null;
        _latched = false;
        var taken = true;
        if (combo is not null && KeyMap.Keysym(combo.KeyCode) is > 0 and var keysym && XKeysymToKeycode(d, keysym) is > 0 and var keycode)
        {
            s_grabRefused = false;
            var previous = XSetErrorHandler(&NoteError);
            foreach (var locks in LockVariants) XGrabKey(d, keycode, Mask(combo.Modifiers) | locks, _root, 0, GrabModeAsync, GrabModeAsync);
            XSync(d, 0);
            XRestoreErrorHandler(previous);
            taken = !s_grabRefused;
            _grabbed = combo;
            _grabbedKey = keycode;
        }
        Post(() => IsInstalled = taken);
    }

    private void UpdateKeyboardGrab(nint d)
    {
        var wanted = _navigating || _recordingKeys;
        if (wanted == _hasKeyboard) return;
        if (wanted) _hasKeyboard = XGrabKeyboard(d, _root, 0, GrabModeAsync, GrabModeAsync, 0) == 0;
        else
        {
            XUngrabKeyboard(d, 0);
            _hasKeyboard = false;
        }
    }

    private void Handle(in XKeyEvent e, bool down)
    {
        var modifiers = FromMask(e.state);
        if (_recordingKeys)
        {
            Record(e, down, modifiers);
            return;
        }

        if (_grabbed is { } trigger && e.keycode == _grabbedKey)
        {
            if (_latched)
            {
                if (down) return;   // auto-repeat
                _latched = false;
                var released = HaloClock.Now;
                Post(() => Release(released));
                return;
            }
            if (down && (e.state & ModifierBits) == Mask(trigger.Modifiers))
            {
                _latched = true;
                var pressed = HaloClock.Now;
                Post(() => Press(pressed));
                return;
            }
        }

        if (!down || !_navigating || (modifiers & (Modifiers.Control | Modifiers.Option | Modifiers.Command)) != 0) return;
        if (VirtualKeyOf(e.keycode) is { } vk && Map(vk, modifiers.HasFlag(Modifiers.Shift)) is { } key) Post(() => Navigation?.Invoke(key));
    }

    private void Record(in XKeyEvent e, bool down, Modifiers modifiers)
    {
        if (VirtualKeyOf(e.keycode) is not { } vk) return;
        var flag = VirtualKeys.ModifierFlag(vk);
        if (flag != Modifiers.None)
        {
            // The event says what was held before it.
            var held = down ? modifiers | flag : modifiers & ~flag;
            Post(() => _recorder?.Invoke(new RecordedKey(0, held)));
        }
        else if (down)
        {
            Post(() => _recorder?.Invoke(new RecordedKey(vk, modifiers)));
        }
    }

    /// <summary>What a key means: its own symbol, else its shifted one (digits on a French keyboard, the keypad).</summary>
    private ushort? VirtualKeyOf(uint keycode)
    {
        for (var level = 0; level < 2; level++)
        {
            if (KeyMap.VirtualKey((uint)XkbKeycodeToKeysym(_display, (byte)keycode, 0, level)) is { } vk) return vk;
        }
        // A layout without Latin letters (Russian, Greek): the second group usually has them.
        return KeyMap.VirtualKey((uint)XkbKeycodeToKeysym(_display, (byte)keycode, 1, 0));
    }

    private static NavigationKey? Map(ushort vk, bool shift)
    {
        if (VirtualKeys.TopRowDigit(vk) is { } digit && !shift) return new NavigationKey(NavigationKind.Digit, digit);
        if (VirtualKeys.KeypadDigit(vk) is { } pad) return new NavigationKey(NavigationKind.Keypad, pad);
        return vk switch
        {
            VirtualKeys.Escape => new NavigationKey(NavigationKind.Escape),
            VirtualKeys.Return or VirtualKeys.Space => new NavigationKey(NavigationKind.Confirm),
            VirtualKeys.Back or VirtualKeys.Delete => new NavigationKey(NavigationKind.Back),
            VirtualKeys.Tab => new NavigationKey(shift ? NavigationKind.ShiftTab : NavigationKind.Tab),
            VirtualKeys.Up => new NavigationKey(NavigationKind.Up),
            VirtualKeys.Down => new NavigationKey(NavigationKind.Down),
            VirtualKeys.Left => new NavigationKey(NavigationKind.Left),
            VirtualKeys.Right => new NavigationKey(NavigationKind.Right),
            _ => null,
        };
    }

    internal static uint Mask(Modifiers modifiers) =>
        (modifiers.HasFlag(Modifiers.Shift) ? ShiftMask : 0) | (modifiers.HasFlag(Modifiers.Control) ? ControlMask : 0)
        | (modifiers.HasFlag(Modifiers.Option) ? Mod1Mask : 0) | (modifiers.HasFlag(Modifiers.Command) ? Mod4Mask : 0);

    internal static Modifiers FromMask(uint mask) =>
        ((mask & ShiftMask) != 0 ? Modifiers.Shift : 0) | ((mask & ControlMask) != 0 ? Modifiers.Control : 0)
        | ((mask & Mod1Mask) != 0 ? Modifiers.Option : 0) | ((mask & Mod4Mask) != 0 ? Modifiers.Command : 0);

    private static volatile bool s_grabRefused;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int NoteError(nint display, XErrorEvent* error)
    {
        s_grabRefused = true;
        return 0;
    }
}
