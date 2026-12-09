using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace SubThreeSimple
{
    [System.Serializable]
    public class TerminalOption
    {
        public string label;
        public UnityEvent onChoose = new UnityEvent();
    }

    public class Terminal : MonoBehaviour
    {
        public string title = "HADAL REST STATION";
        public TMP_Text screen;
        public bool showChecklist;
        public List<TerminalOption> options = new List<TerminalOption>();

        bool open;

        public void Open()
        {
            open = true;
            Diver.Local.frozen = true;
        }

        public void Close()
        {
            open = false;
            Diver.Local.frozen = false;
        }

        void Update()
        {
            if (!open)
            {
                return;
            }

            Keyboard keys = Keyboard.current;
            if (keys.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            for (int i = 0; i < options.Count && i < 9; i++)
            {
                if (keys[Key.Digit1 + i].wasPressedThisFrame)
                {
                    options[i].onChoose.Invoke();
                }
            }

            screen.text = BuildScreen();
        }

        string BuildScreen()
        {
            string text = title + "\n" + GameManager.Instance.Summary() + "\n\n";
            if (showChecklist)
            {
                text += GameManager.Instance.Checklist() + "\n";
            }

            for (int i = 0; i < options.Count && i < 9; i++)
            {
                text += (i + 1) + "  " + options[i].label + "\n";
            }

            if (Shop.Instance != null)
            {
                text += "\n" + Shop.Instance.lastMessage;
            }

            return text + "\n[1-9] SELECT   [ESC] EXIT";
        }
    }
}
