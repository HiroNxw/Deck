// Deck / Launcher - the page: the shortcuts (click one to start it, drag to reorder, the pencil
// edits it), Add shortcut, and why the last launch failed if it did. Files dropped on the page
// from Explorer are added.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class LauncherPage : Panel
    {
        readonly LauncherModule module;
        readonly DeckApp app;
        readonly Txt title, subtitle, listLabel, actionsLabel, status;
        readonly Btn add;
        readonly ShortcutList list = new ShortcutList();
        readonly Control spacer = new Control();

        public LauncherPage(LauncherModule module, DeckApp app)
        {
            this.module = module;
            this.app = app;
            BackColor = Theme.Bg;
            AutoScroll = true;   // a long list scrolls instead of running off the window

            title = new Txt(L.T("Jeux"), Theme.Title, Tone.Normal);
            subtitle = new Txt(L.T("Clique sur un raccourci pour le lancer. Glisse une ligne pour la déplacer, ou dépose un fichier ici pour l'ajouter."), Theme.Soft, Tone.Dim);
            listLabel = new Txt(L.T("Raccourcis"), Theme.Label, Tone.Dim);
            list.Picked += delegate(Shortcut s) { module.Launch(s); };
            list.EditRequested += Edit;
            list.Moved += delegate(int from, int to) { module.Move(from, to); };
            actionsLabel = new Txt(L.T("Actions"), Theme.Label, Tone.Dim);
            add = new Btn(L.T("Ajouter un raccourci"), BtnKind.Ghost);
            add.Glyph = "\uE710";
            add.AlignLeft = true;
            add.Height = Theme.Px(38);
            add.Click += delegate { Edit(null); };
            status = new Txt("", Theme.Body, Tone.Dim);
            spacer.BackColor = Theme.Bg;

            Controls.Add(title); Controls.Add(subtitle); Controls.Add(listLabel); Controls.Add(list);
            Controls.Add(actionsLabel); Controls.Add(add); Controls.Add(status); Controls.Add(spacer);

            // A drop lands on whichever control is under the mouse, so each one accepts files.
            AcceptFiles(this);
            foreach (Control c in Controls) AcceptFiles(c);

            ShowState();
            module.Changed += ShowState;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) module.Changed -= ShowState;
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleScrollBars(Handle, Theme.Dark);
        }

        void AcceptFiles(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            c.DragDrop += delegate(object sender, DragEventArgs e)
            {
                try
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) module.AddFiles(files);
                }
                catch (Exception ex) { Log.Error("launcher drop", ex); }
            };
        }

        // The list or the status line changed.
        void ShowState()
        {
            if (IsDisposed) return;
            list.SetItems(module.Items);
            add.Enabled = module.Items.Count < LauncherModule.MaxShortcuts;
            status.Set(module.Status, module.StatusIsError ? Tone.Error : Tone.Dim);
            DoLayout();
        }

        // shortcut: the one to change, or null to add one.
        void Edit(Shortcut shortcut)
        {
            using (ShortcutDialog dialog = new ShortcutDialog(shortcut))
            {
                if (dialog.ShowOver(app.Window) != DialogResult.OK) return;
                if (dialog.Removed) module.Remove(shortcut);
                else if (shortcut == null) module.Add(dialog.ShortcutName, dialog.Target, dialog.Arguments);
                else module.Update(shortcut, dialog.ShortcutName, dialog.Target, dialog.Arguments);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || status == null || Width < 50) return;
            int m = Theme.Px(28), w = Math.Min(ClientSize.Width - 2 * m, Theme.Px(560));
            int inset = Theme.Px(10);   // rows reach this far left of the labels, so their text lines up with them
            int top = AutoScrollPosition.Y;   // 0, or negative once the page is scrolled down
            title.Location = new Point(m, top + Theme.Px(22));
            subtitle.Bounds = new Rectangle(m, title.Bottom + Theme.Px(4), Math.Max(50, ClientSize.Width - 2 * m), subtitle.Height);
            int y = subtitle.Bottom + Theme.Px(26);
            listLabel.Location = new Point(m, y);
            y = listLabel.Bottom + Theme.Px(8);
            list.Bounds = new Rectangle(m - inset, y, w + 2 * inset, list.PreferredHeight());
            y = list.Bottom + Theme.Px(16);
            actionsLabel.Location = new Point(m, y);
            y = actionsLabel.Bottom + Theme.Px(8);
            add.Bounds = new Rectangle(m - inset, y, w + 2 * inset, add.Height);
            y = add.Bottom + Theme.Px(20);
            status.Bounds = new Rectangle(m, y, Math.Max(50, ClientSize.Width - 2 * m), status.Height);
            // Room under the last line, so the page never ends flush against the window's edge.
            spacer.Bounds = new Rectangle(0, status.Bottom, 1, Theme.Px(24));
        }
    }

    // The shortcuts, one row each: the target's icon, the name, the target, and a pencil.
    // Clicking a row starts it; the pencil edits it; dragging a row moves it.
    class ShortcutList : Canvas
    {
        List<Shortcut> items = new List<Shortcut>();
        bool[] missing = new bool[0];   // per row: its target is a file that isn't there

        // Icons by target. null = looked up and none found, so it isn't tried at every repaint.
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public event Action<Shortcut> Picked, EditRequested;
        public event Action<int, int> Moved;   // the row at the first index should end up at the second

        int hoverRow = -1;
        bool hoverEdit;

        // A drag: the row pressed, where, whether the mouse moved far enough to count as one, and
        // the gap between rows (0 = above the first, Count = below the last) it would land in.
        int pressRow = -1, pressY, dropGap;
        bool dragging;

        static int RowH { get { return Theme.Px(40); } }

        public int PreferredHeight() { return Math.Max(1, items.Count) * RowH; }

        public void SetItems(List<Shortcut> list)
        {
            items = list;
            missing = new bool[list.Count];
            for (int i = 0; i < list.Count; i++) missing[i] = !LaunchRules.CanStart(list[i].Target);
            CancelDrag();
            hoverRow = -1;
            hoverEdit = false;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Bitmap b in icons.Values) if (b != null) b.Dispose();
                icons.Clear();
            }
            base.Dispose(disposing);
        }

        // The icon Windows shows for a file, at the size of a row's icon box. null for an
        // address, a missing file or a file without one.
        Bitmap IconOf(string target)
        {
            Bitmap icon;
            if (icons.TryGetValue(target, out icon)) return icon;
            icon = null;
            if (!LaunchRules.IsAddress(target))
            {
                try
                {
                    if (System.IO.File.Exists(target))
                    {
                        int size = Theme.Px(20);
                        using (Icon found = Icon.ExtractAssociatedIcon(target))
                        using (Bitmap full = found.ToBitmap())
                        {
                            icon = new Bitmap(size, size);
                            using (Graphics g = Graphics.FromImage(icon))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.DrawImage(full, new Rectangle(0, 0, size, size));
                            }
                        }
                    }
                }
                catch
                {
                    if (icon != null) icon.Dispose();
                    icon = null;
                }
            }
            icons[target] = icon;
            return icon;
        }

        Rectangle EditRect(int row)
        {
            int s = Theme.Px(30);
            return new Rectangle(Width - Theme.Px(6) - s, row * RowH + (RowH - s) / 2, s, s);
        }

        int RowAt(Point p)
        {
            int row = items.Count > 0 && p.Y >= 0 && p.X >= 0 && p.X < Width ? p.Y / RowH : -1;
            return row >= items.Count ? -1 : row;
        }

        void Track(Point p)
        {
            int row = RowAt(p);
            bool edit = row >= 0 && EditRect(row).Contains(p);
            if (row == hoverRow && edit == hoverEdit) return;
            hoverRow = row;
            hoverEdit = edit;
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            Hint.Set(this, edit ? L.T("Modifier ou supprimer") : null);
            Invalidate();
        }

        void CancelDrag()
        {
            pressRow = -1;
            dragging = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            CancelDrag();
            int row = RowAt(e.Location);
            if (e.Button != MouseButtons.Left || row < 0 || EditRect(row).Contains(e.Location)) return;
            pressRow = row;
            pressY = e.Y;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressRow >= 0 && (e.Button & MouseButtons.Left) != 0 && items.Count > 1)
            {
                if (!dragging && Math.Abs(e.Y - pressY) > Theme.Px(6))
                {
                    dragging = true;
                    Cursor = Cursors.SizeNS;
                }
                if (dragging)
                {
                    int gap = Math.Max(0, Math.Min(items.Count, (e.Y + RowH / 2) / RowH));
                    if (gap != dropGap) { dropGap = gap; Invalidate(); }
                    return;
                }
            }
            Track(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!dragging) Track(new Point(-1, -1));
            base.OnMouseLeave(e);
        }

        // The mouse was taken away mid-drag (another window came to the front): nothing moves.
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!dragging) return;
            CancelDrag();
            Cursor = Cursors.Default;
            Invalidate();
        }

        // Windows reports the click before the button's release (OnMouseUp), so a drag is still
        // marked as one here and never starts the shortcut.
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (dragging || e.Button != MouseButtons.Left) return;
            Track(e.Location);
            if (hoverRow < 0) return;
            Shortcut shortcut = items[hoverRow];
            if (hoverEdit) { if (EditRequested != null) EditRequested(shortcut); }
            else if (hoverRow == pressRow && Picked != null) Picked(shortcut);   // pressed and released on the same row
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDrag = dragging;
            int from = pressRow, gap = dropGap;
            CancelDrag();
            if (!wasDrag) return;
            Cursor = Cursors.Default;
            hoverRow = -1;
            Invalidate();
            // Dropping in the gap just above or just below the row itself leaves it where it is.
            if (from < 0 || from >= items.Count || gap == from || gap == from + 1) return;
            if (Moved != null) Moved(from, gap > from ? gap - 1 : gap);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int pad = Theme.Px(10);
            if (items.Count == 0)
            {
                string none = L.T("Aucun raccourci pour l'instant. Ajoutes-en un ci-dessous, ou dépose un fichier ici.");
                Size s = Measure(g, none, Theme.Body);
                DrawStr(g, none, Theme.Body, Theme.TextDim, new Rectangle(pad, (RowH - s.Height) / 2, Width - 2 * pad, s.Height));
                return;
            }
            for (int i = 0; i < items.Count; i++)
            {
                Shortcut shortcut = items[i];
                bool gone = i < missing.Length && missing[i];
                int top = i * RowH;
                bool lifted = dragging && i == pressRow;
                if (lifted) Theme.FillRound(g, Theme.Muted, new Rectangle(0, top + 1, Width - 1, RowH - 3), Theme.Px(6));
                else if (i == hoverRow && !dragging) Theme.FillRound(g, Theme.Mix(Theme.Bg, Theme.Muted, 0.6f), new Rectangle(0, top + 1, Width - 1, RowH - 3), Theme.Px(6));

                int box = Theme.Px(20);
                Bitmap icon = IconOf(shortcut.Target);
                if (icon != null)
                {
                    // Copied pixel for pixel: it was already made at this size.
                    InterpolationMode smooth = g.InterpolationMode;
                    PixelOffsetMode offset = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(icon, new Rectangle(pad, top + (RowH - box) / 2, box, box));
                    g.InterpolationMode = smooth;
                    g.PixelOffsetMode = offset;
                }
                else
                {
                    Size ig = Measure(g, "\uE7FC", Theme.Icons);
                    DrawStr(g, "\uE7FC", Theme.Icons, Theme.TextDim, pad + (box - ig.Width) / 2, top + (RowH - ig.Height) / 2);
                }

                int x = pad + Theme.Px(30), right = Width - Theme.Px(44);
                Size ns = Measure(g, shortcut.Name, Theme.BodyBold);
                int nameW = Math.Max(0, Math.Min(ns.Width, right - x));
                DrawStr(g, shortcut.Name, Theme.BodyBold, gone ? Theme.TextDim : Theme.Text, new Rectangle(x, top + (RowH - ns.Height) / 2 - 1, nameW, ns.Height));
                x += nameW + Theme.Px(10);
                if (right - x > Theme.Px(30))
                {
                    string detail = gone ? L.T("Introuvable : ") + shortcut.Target : shortcut.Target;
                    Size ds = Measure(g, detail, Theme.Soft);
                    DrawStr(g, detail, Theme.Soft, gone ? Theme.Red : Theme.TextDim, new Rectangle(x, top + (RowH - ds.Height) / 2 - 1, right - x, ds.Height));
                }

                Rectangle er = EditRect(i);
                bool lit = i == hoverRow && hoverEdit && !dragging;
                if (lit) Theme.FillRound(g, Theme.Muted, er, Theme.Px(6));
                Size gs = Measure(g, "\uE70F", Theme.Icons);
                DrawStr(g, "\uE70F", Theme.Icons, lit ? Theme.Text : Theme.TextDim, er.X + (er.Width - gs.Width) / 2, er.Y + (er.Height - gs.Height) / 2);
            }
            if (dragging)
            {
                // Where the row would land: a line in the accent colour between two rows.
                int line = Math.Max(1, Theme.Px(2));
                int y = Math.Max(0, Math.Min(Height - line, dropGap * RowH - line / 2));
                using (SolidBrush b = new SolidBrush(Theme.Primary)) g.FillRectangle(b, Theme.Px(4), y, Width - Theme.Px(8), line);
            }
        }
    }
}
