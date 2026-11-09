using System;
using System.Collections.Generic;

namespace SubGame
{
    public enum CrtStyle
    {
        Normal,
        Inverse,
        Dim,
        Ok,
        Warn,
    }

    /// <summary>One screen of a text-mode Company terminal: up to 16 rows of 40 columns, plus the selectable options
    /// (each owns one row). Built by the terminal pages, drawn by <see cref="CrtDisplay"/>.</summary>
    public sealed class CrtPage
    {
        public const int Columns = 40;
        public const int Rows = 16;

        public readonly List<(string text, CrtStyle style)> Lines = new List<(string, CrtStyle)>();
        public readonly List<Option> Options = new List<Option>();
        private readonly bool[] large = new bool[Rows];

        /// <summary>True for a row drawn at double size (it also covers the row below it).</summary>
        public bool IsLarge(int row) => row >= 0 && row < Rows && large[row];

        public sealed class Option
        {
            public int Line;
            public bool Enabled = true;
            public Action Run;
            /// <summary>Shown above the status line while this option is selected (a description, a next tier...).</summary>
            public string Detail;
        }

        public void Clear()
        {
            Lines.Clear();
            Options.Clear();
            Array.Clear(large, 0, large.Length);
        }

        /// <summary>A line in double-size type, to be read across a room (milestone 1, pass 2: the expedition board's idle
        /// screen). Half the columns, and it takes two rows: the second is left empty for it to cover.</summary>
        public int AddLarge(string text, CrtStyle style = CrtStyle.Normal)
        {
            if (Lines.Count >= Rows - 1) return Lines.Count - 1;
            string fitted = text == null ? string.Empty : text.Length > Columns / 2 ? text.Substring(0, Columns / 2) : text;
            int row = Add(fitted, style);
            large[row] = true;
            Blank();
            return row;
        }

        public int Add(string text, CrtStyle style = CrtStyle.Normal)
        {
            if (Lines.Count >= Rows) return Lines.Count - 1;
            Lines.Add((Fit(text), style));
            return Lines.Count - 1;
        }

        public void Blank() => Add(string.Empty);

        /// <summary>An option row: "  1  ADD 025 L ........ 031.20", with its key in column 3. Without an amount there
        /// are no dot leaders to leave room for, so the label may run to the last column (milestone 1: the expedition
        /// board's plotted-course marker was being cut three columns early).</summary>
        public Option AddOption(int key, string label, string amount, Action run, bool enabled = true, string detail = null)
        {
            string head = "  " + key + "  " + label + " ";
            string tail = amount == null ? string.Empty : " " + amount;
            int room = Columns - tail.Length - 1;
            if (amount != null && head.Length > room - 2) head = head.Substring(0, Math.Max(0, room - 2)) + " ";
            else if (amount == null && head.Length > Columns) head = head.Substring(0, Columns - 1) + " ";
            int dots = Columns - head.Length - tail.Length - 1;
            string row = amount == null ? head : head + new string('.', Math.Max(1, dots)) + tail;
            int line = Add(row, enabled ? CrtStyle.Normal : CrtStyle.Dim);
            var option = new Option { Line = line, Enabled = enabled, Run = run, Detail = detail };
            Options.Add(option);
            return option;
        }

        /// <summary>Pads the page to the full height and puts the footer on the last row.</summary>
        public void Footer(string text)
        {
            while (Lines.Count < Rows - 1) Blank();
            Add(text, CrtStyle.Dim);
        }

        /// <summary>Word-wraps text (upper-cased, Company style) into at most maxLines lines of width columns.</summary>
        public static List<string> Wrap(string text, int width, int maxLines)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;
            string line = string.Empty;
            foreach (string word in text.ToUpperInvariant().Split(' '))
            {
                if (word.Length == 0) continue;
                if (line.Length + word.Length + (line.Length > 0 ? 1 : 0) > width)
                {
                    lines.Add(line);
                    if (lines.Count == maxLines) return lines;
                    line = word.Length > width ? word.Substring(0, width) : word;
                }
                else
                {
                    line = line.Length > 0 ? line + " " + word : word;
                }
            }

            if (line.Length > 0 && lines.Count < maxLines) lines.Add(line);
            return lines;
        }

        public static string Fit(string s)
        {
            if (s == null) return string.Empty;
            return s.Length > Columns ? s.Substring(0, Columns) : s;
        }

        /// <summary>"HADAL REST STATION   FUEL PUMP No.2" as an inverse header bar, padded to the full width.</summary>
        public void Header(string left, string right)
        {
            string text = " " + left;
            int gap = Columns - text.Length - right.Length - 1;
            text = text + new string(' ', Math.Max(1, gap)) + right + " ";
            Add(text.PadRight(Columns), CrtStyle.Inverse);
        }

        public static string Bar(float fraction, int width)
        {
            int n = (int)Math.Round(Math.Clamp(fraction, 0f, 1f) * width);
            return "[" + new string('#', n) + new string('-', width - n) + "]";
        }

        /// <summary>Whole-dollar amounts the way Company machines print them: fixed width, "0600.00".</summary>
        public static string Money(int dollars) => (dollars < 0 ? "-" : string.Empty) + Math.Abs(dollars).ToString("0000") + ".00";
    }
}
