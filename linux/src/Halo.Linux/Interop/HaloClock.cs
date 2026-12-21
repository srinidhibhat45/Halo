using System.Diagnostics;

namespace Halo.App.Interop;

/// <summary>Monotonic seconds shared by the trigger, the overlay and the interaction state machine.</summary>
internal static class HaloClock
{
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}
