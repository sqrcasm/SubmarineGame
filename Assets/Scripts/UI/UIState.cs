using System;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Global "a menu has the mouse" state. Screens push a block while open; gameplay input and cursor lock follow it.
    /// </summary>
    public static class UIState
    {
        private static int blockers;

        public static bool InputBlocked => blockers > 0;

        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            blockers = 0;
            Changed = null;
        }

        public static void PushBlock()
        {
            blockers++;
            DiverInput.SetCursorLocked(false);
            Changed?.Invoke();
        }

        public static void PopBlock()
        {
            blockers = Mathf.Max(0, blockers - 1);
            if (blockers == 0) DiverInput.SetCursorLocked(true);
            Changed?.Invoke();
        }
    }
}
