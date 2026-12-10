using System.Collections.Concurrent;
using MelonLoader;

namespace Astro.FishTTS;

/// <summary>
/// Lets the background threads (the TTS jobs, our voice refreshes) hand work over to the Unity main thread.
/// </summary>
internal static class MainThread {

    private static readonly ConcurrentQueue<Action> Queue = new();

    public static void Enqueue(Action action) => Queue.Enqueue(action);

    /// <summary>Runs everything that has been queued so far, call this from the main thread.</summary>
    public static void Drain() {
        while (Queue.TryDequeue(out Action action)) {
            try {
                action();
            }
            catch (Exception e) {
                MelonLogger.Error(e);
            }
        }
    }
}
