using System;
using UnityEngine;

namespace SubGame
{
    /// <summary>Short on-screen messages ("Tank is already full."). The HUD listens; anything can post.</summary>
    public static class Toast
    {
        public static event Action<string, float> Shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Shown = null;

        public static void Show(string message, float seconds = 3f)
        {
            if (string.IsNullOrEmpty(message)) return;
            Shown?.Invoke(message, seconds);
        }
    }
}
