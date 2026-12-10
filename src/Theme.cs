// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ModelLite
{
    // One look for every window: dark header, light info band, flat buttons, clean grids.
    public static class Theme
    {
        public static readonly Color Header = Color.FromArgb(17, 24, 39);
        public static readonly Color HeaderSub = Color.FromArgb(156, 163, 175);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color Info = Color.FromArgb(239, 246, 255);
        public static readonly Color InfoText = Color.FromArgb(30, 58, 138);
        public static readonly Color Footer = Color.FromArgb(249, 250, 251);
        public static readonly Color Border = Color.FromArgb(229, 231, 235);
        public static readonly Color Text = Color.FromArgb(17, 24, 39);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color HeaderCell = Color.FromArgb(243, 244, 246);
        public static readonly Color Selection = Color.FromArgb(219, 234, 254);

        static readonly string[] PrimaryTexts = { "Open", "Apply", "Create Lite Copy", "Move", "Update" };

        public static void Apply(Form f, bool header = true)
        {
            if (f.Tag as string == "themed") return;
            f.Tag = "themed";
            f.BackColor = Color.White;
            f.ForeColor = Text;
            f.Font = new Font("Segoe UI", 9.5f);

            foreach (Control c in f.Controls) Style(c, f);
            if (!header) return;

            // Header band (added last so it docks on top of everything)
            string title = f.Text, sub = "";
            int dash = title.IndexOf(" - ");
            if (dash > 0) { sub = title.Substring(dash + 3); title = title.Substring(0, dash); }

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = sub.Length > 0 ? 62 : 50;
            head.BackColor = Header;

            Label badge = new Label();
            badge.Text = "MODEL LITE";
            badge.ForeColor = Color.FromArgb(96, 165, 250);
            badge.Font = new Font("Segoe UI Semibold", 8f);
            badge.AutoSize = true;
            badge.Top = 10;
            badge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            head.Controls.Add(badge);

            Label t = new Label();
            t.Text = title;
            t.ForeColor = Color.White;
            t.Font = new Font("Segoe UI Semibold", 13f);
            t.AutoSize = true;
            t.Left = 14; t.Top = 8;
            head.Controls.Add(t);

            if (sub.Length > 0)
            {
                Label s = new Label();
                s.Text = sub;
                s.ForeColor = HeaderSub;
                s.Font = new Font("Segoe UI", 9f);
                s.AutoSize = true;
                s.Left = 16; s.Top = 37;
                head.Controls.Add(s);
            }
            f.Controls.Add(head);
            head.SendToBack();
            f.Height += head.Height;
            badge.Left = head.Width - badge.PreferredWidth - 14;
            head.Resize += delegate { badge.Left = head.Width - badge.PreferredWidth - 14; };
        }

        static void Style(Control c, Form f)
        {
            Button b = c as Button;
            if (b != null) { StyleButton(b, f); return; }

            DataGridView g = c as DataGridView;
            if (g != null) { StyleGrid(g); return; }

            ListBox lb = c as ListBox;   // includes CheckedListBox
            if (lb != null)
            {
                lb.BorderStyle = BorderStyle.None;
                lb.Font = new Font("Segoe UI", 10f);
                lb.BackColor = Color.White;
                return;
            }

            TextBox tb = c as TextBox;
            if (tb != null)
            {
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.Font = new Font("Segoe UI", 10.5f);
                return;
            }

            Label l = c as Label;
            if (l != null && l.Dock == DockStyle.Top && l.Height >= 36)
            {
                l.BackColor = Info;
                l.ForeColor = InfoText;
                l.Padding = new Padding(14, 8, 14, 6);
                l.Height += 8;
                return;
            }
            if (l != null && l.Dock == DockStyle.Top)
            {
                l.ForeColor = Muted;
                l.Font = new Font("Segoe UI Semibold", 9f);
                return;
            }

            Panel p = c as Panel;
            if (p != null && p.Dock == DockStyle.Bottom && p.Height >= 40)
            {
                p.BackColor = Footer;
                p.Height = 52;
                foreach (Control k in p.Controls)
                {
                    Label fl = k as Label;
                    if (fl != null) { fl.ForeColor = Muted; fl.Font = new Font("Segoe UI", 8.5f); fl.Top = 18; }
                    else if (k is Button) k.Top = 11;
                }
            }

            FlowLayoutPanel fp = c as FlowLayoutPanel;
            if (fp != null) { fp.BackColor = Color.White; fp.Height = Math.Max(fp.Height, 38); }

            CheckBox cb = c as CheckBox;
            if (cb != null) cb.ForeColor = Text;

            SplitContainer sc = c as SplitContainer;
            if (sc != null) { sc.BackColor = Border; sc.Panel1.BackColor = Color.White; sc.Panel2.BackColor = Color.White; sc.SplitterWidth = 1; }

            foreach (Control k in c.Controls) Style(k, f);
        }

        static void StyleButton(Button b, Form f)
        {
            bool primary = b.DialogResult == DialogResult.OK || Array.IndexOf(PrimaryTexts, b.Text) >= 0;
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Height = Math.Max(b.Height, 30);
            b.Font = new Font("Segoe UI Semibold", 9f);
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = AccentHover;
                b.FlatAppearance.MouseDownBackColor = AccentHover;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Text;
                b.FlatAppearance.BorderColor = Color.FromArgb(209, 213, 219);
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = HeaderCell;
            }
        }

        static void StyleGrid(DataGridView g)
        {
            g.BorderStyle = BorderStyle.None;
            g.BackgroundColor = Color.White;
            g.GridColor = Border;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersDefaultCellStyle.BackColor = HeaderCell;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9f);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeaderCell;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = 36;
            g.RowTemplate.Height = 30;
            foreach (DataGridViewRow r in g.Rows) r.Height = 30;
            g.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);
            g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            g.DefaultCellStyle.SelectionBackColor = Selection;
            g.DefaultCellStyle.SelectionForeColor = Text;
        }

        // Thin progress bar style for the progress window.
        public static ProgressBar Marquee()
        {
            ProgressBar p = new ProgressBar();
            p.Style = ProgressBarStyle.Marquee;
            p.MarqueeAnimationSpeed = 25;
            p.Height = 6;
            return p;
        }
    }
}
