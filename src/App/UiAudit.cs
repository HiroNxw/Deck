// Deck - self check of the layout. While the snapshot draws every page and dialog, this looks
// for the three ways a layout goes wrong without anyone being told:
//   - two controls side by side that cover part of each other (one then paints over the other),
//   - a control that sticks out of the area it sits in (and is cut off there),
//   - a text drawn into a box too narrow for it (it ends in "…").
// The result goes to ui-check.txt, one line per page or dialog.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace Deck
{
    static class UiAudit
    {
        public static bool On;
        static readonly List<string> cut = new List<string>();
        static readonly StringBuilder report = new StringBuilder();
        static int problems;

        // Called by the drawing helpers: a text of this width was drawn into a box of that width.
        public static void Cut(string text, int has, int needs)
        {
            string line = "cut off: \"" + text + "\" (needs " + needs + " px, has " + has + ")";
            if (!cut.Contains(line)) cut.Add(line);
        }

        // Before a page or dialog is drawn for its picture.
        public static void Begin() { cut.Clear(); }

        // After it was drawn.
        public static void Check(string what, Control root)
        {
            if (!On) return;
            List<string> found = new List<string>();
            Walk(root, found);
            found.AddRange(cut);
            cut.Clear();
            problems += found.Count;
            report.AppendLine(what + ": " + (found.Count == 0 ? "OK" : found.Count + " to look at"));
            foreach (string f in found) report.AppendLine("    " + f);
        }

        public static string Report()
        {
            return "layout: " + (problems == 0 ? "nothing overlaps, sticks out or is cut off" : problems + " thing(s) to look at") + "\r\n" + report;
        }

        static string Name(Control c)
        {
            string text = c.Text ?? "";
            if (text.Length > 40) text = text.Substring(0, 40) + "…";
            return c.GetType().Name + (text.Length > 0 ? " \"" + text + "\"" : "") + " at " + c.Left + "," + c.Top + " " + c.Width + "x" + c.Height;
        }

        static void Walk(Control parent, List<string> found)
        {
            List<Control> shown = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (c.Visible && c.Width > 1 && c.Height > 1) shown.Add(c);
            }
            bool scrolls = parent is ScrollableControl && ((ScrollableControl)parent).AutoScroll;
            Size room = parent.ClientSize;
            for (int i = 0; i < shown.Count; i++)
            {
                Control a = shown[i];
                if (a.Dock == DockStyle.None && !(parent is Form))
                {
                    // Sideways there is never a reason to stick out; downwards only a scrolling page may.
                    if (a.Left < 0 || a.Right > room.Width + 1) found.Add("sticks out sideways: " + Name(a) + " in " + parent.GetType().Name + " " + room.Width + " wide");
                    else if (!scrolls && (a.Top < 0 || a.Bottom > room.Height + 1)) found.Add("sticks out below: " + Name(a) + " in " + parent.GetType().Name + " " + room.Height + " high");
                }
                for (int k = i + 1; k < shown.Count; k++)
                {
                    Control b = shown[k];
                    if (a.Dock != DockStyle.None || b.Dock != DockStyle.None) continue;
                    Rectangle both = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (both.Width > 0 && both.Height > 0) found.Add("overlap of " + both.Width + "x" + both.Height + ": " + Name(a) + " and " + Name(b));
                }
                Walk(a, found);
            }
        }
    }
}
