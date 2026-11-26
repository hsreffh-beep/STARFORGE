using System.Threading;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// A watchdog for self-tests (-sfnet, -sfstation): the main thread marks where it is in the frame (Stage) and ticks
    /// Beat every frame; a background thread logs the last stage once the frames stop for 5 s, so a hang names its spot.
    /// </summary>
    public static class HangWatch
    {
        public static volatile string Stage = "";
        static int beat, lastSeen = -1, still;
        static Thread thread;

        public static void Beat() { Interlocked.Increment(ref beat); }

        public static void Start()
        {
            if (thread != null) return;
            thread = new Thread(() =>
            {
                int logged = 0;
                while (true)
                {
                    Thread.Sleep(250);
                    int b = beat;
                    if (b == lastSeen) { still++; if (still == 6 && logged++ < 60) Debug.LogWarning("STARFORGE SLOW: frame over 1.5 s at stage: " + Stage); }
                    else { still = 0; lastSeen = b; }
                }
            }) { IsBackground = true, Name = "hang-watch" };
            thread.Start();
        }
    }
}
