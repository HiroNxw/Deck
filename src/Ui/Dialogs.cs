// Deck - small themed dialogs.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    // Base for dialogs: theme colours, fixed size, Escape closes.
    class DialogForm : Form
    {
        public DialogForm(string title)
        {
            Text = title;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleTitleBar(Handle, Theme.Dark, Theme.Bg, Theme.Text);
        }

        // In the self check a dialog is only there to be pictured: it stays in the background.
        protected override bool ShowWithoutActivation { get { return Snapshot.Quiet; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Snapshot.Quiet) p.ExStyle |= 0x08000000 | 0x80;   // never activated, and not in Alt+Tab
                return p;
            }
        }

        Size wanted;

        protected override void SetClientSizeCore(int x, int y)
        {
            wanted = new Size(x, y);
            base.SetClientSizeCore(x, y);
        }

        // On a screen whose scaling differs from the main screen's, Windows gives the title bar
        // and borders another thickness than was assumed when the size was set, which would eat
        // into the content. Once the window exists the content area is put right.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (wanted.IsEmpty || ClientSize == wanted) return;
            Size = new Size(Width + wanted.Width - ClientSize.Width, Height + wanted.Height - ClientSize.Height);
        }

        // Centred on the owner when it is visible, else on the screen.
        public DialogResult ShowOver(Form owner)
        {
            if (owner != null && owner.Visible) return ShowDialog(owner);
            // On the main screen, whose scaling a dialog without the window is drawn at.
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            TopMost = true;
            return ShowDialog();
        }

        protected Para Paragraph(string text, int x, int y, int width, Tone tone)
        {
            Para p = new Para(text, width, tone);
            p.Location = new Point(x, y);
            Controls.Add(p);
            return p;
        }
    }

    static class Dialogs
    {
        // A question with a confirm and a cancel button. True when confirmed.
        public static bool Confirm(Form owner, string title, string message, string confirmText, bool destructive)
        {
            using (DialogForm f = Build(title, message, confirmText, destructive ? BtnKind.Destructive : BtnKind.Primary, true))
            {
                return f.ShowOver(owner) == DialogResult.OK;
            }
        }

        public static void Info(Form owner, string title, string message)
        {
            using (DialogForm f = Build(title, message, L.T("Fermer"), BtnKind.Outline, false)) f.ShowOver(owner);
        }

        static DialogForm Build(string title, string message, string confirmText, BtnKind confirmKind, bool withCancel)
        {
            MessageDialog f = new MessageDialog(title, message, confirmText, confirmKind, withCancel);
            return f;
        }

        class MessageDialog : DialogForm
        {
            public MessageDialog(string title, string message, string confirmText, BtnKind confirmKind, bool withCancel) : base(title)
            {
                int m = Theme.Px(22), width = Theme.Px(440);
                Para body = Paragraph(message, m, m, width - 2 * m, Tone.Normal);
                int y = body.Bottom + Theme.Px(22);

                Btn ok = new Btn(confirmText, confirmKind);
                ok.DialogResult = DialogResult.OK;
                ok.Width = Math.Max(ok.PreferredWidth(), Theme.Px(90));
                ok.Location = new Point(width - m - ok.Width, y);
                Controls.Add(ok);
                AcceptButton = ok;
                CancelButton = ok;
                if (withCancel)
                {
                    Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
                    cancel.DialogResult = DialogResult.Cancel;
                    cancel.Width = Theme.Px(90);
                    cancel.Location = new Point(ok.Left - Theme.Px(8) - cancel.Width, y);
                    Controls.Add(cancel);
                    CancelButton = cancel;
                }
                ClientSize = new Size(width, y + ok.Height + m);
            }
        }
    }
}
