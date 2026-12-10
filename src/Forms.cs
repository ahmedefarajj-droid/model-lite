// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModelLite
{
    public static class UiHelp
    {
        public static readonly Color Older = Color.FromArgb(255, 224, 178);
        public static readonly Color Missing = Color.FromArgb(255, 205, 210);
        public const string Credit = "Model Lite  |  Created by Ahmed Abdelmoniem and Ahmed Elsayed";

        public static Form NewForm(string title, int w, int h)
        {
            Form f = new Form();
            f.Text = title;
            f.Width = w;
            f.Height = h;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Font = new Font("Segoe UI", 9f);
            f.MinimizeBox = false;
            f.ShowIcon = false;
            f.Load += delegate { Theme.Apply(f); };
            return f;
        }

        public static Panel BottomBar(Form f, string note)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Bottom;
            p.Height = 44;
            Label l = new Label();
            l.Text = string.IsNullOrEmpty(note) ? Credit : note;
            l.ForeColor = Color.DimGray;
            l.AutoSize = false;
            l.Left = 10; l.Top = 12; l.Width = Math.Max(240, f.ClientSize.Width - 410); l.Height = 22;
            l.AutoEllipsis = true;
            l.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            p.Controls.Add(l);
            f.Controls.Add(p);
            return p;
        }

        public static Button AddButton(Panel p, string text, int rightOffset, DialogResult dr)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = 120; b.Height = 28;
            b.Top = 8;
            b.Left = p.Width - rightOffset;
            b.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            b.DialogResult = dr;
            p.Controls.Add(b);
            return b;
        }

        public static DataGridView NewGrid()
        {
            DataGridView g = new DataGridView();
            g.Dock = DockStyle.Fill;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
            g.BackgroundColor = Color.White;
            return g;
        }

        public static string Mb(double v) { return v <= 0 ? "" : v.ToString("0.0"); }

        // A row of small buttons (All / None / Invert ...) docked under the top text.
        public static FlowLayoutPanel QuickBar()
        {
            FlowLayoutPanel q = new FlowLayoutPanel();
            q.Dock = DockStyle.Top;
            q.Height = 34;
            q.Padding = new Padding(4, 2, 0, 0);
            return q;
        }

        public static void Quick(FlowLayoutPanel q, string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.MinimumSize = new Size(70, 26);
            b.Height = 26;
            b.Click += click;
            q.Controls.Add(b);
        }

        public static void SetAll(CheckedListBox l, bool on)
        {
            for (int i = 0; i < l.Items.Count; i++) l.SetItemChecked(i, on);
        }

        public static void Invert(CheckedListBox l)
        {
            for (int i = 0; i < l.Items.Count; i++) l.SetItemChecked(i, !l.GetItemChecked(i));
        }

        public static void SetAll(DataGridView g, int col, bool? on)
        {
            g.EndEdit();
            foreach (DataGridViewRow row in g.Rows)
            {
                if (row.Cells[col].ReadOnly) continue;
                object v = row.Cells[col].Value;
                bool cur = v is bool && (bool)v;
                row.Cells[col].Value = on.HasValue ? on.Value : !cur;
            }
        }
    }

    // ---------- Progress window with Cancel ----------
    public class ProgressForm : Form
    {
        Label _l;
        public bool Cancelled;

        public ProgressForm(string title)
        {
            Text = title;
            Width = 420; Height = 140;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowIcon = false;
            Load += delegate { Theme.Apply(this, false); };
            Font = new Font("Segoe UI", 9f);
            _l = new Label();
            _l.Left = 14; _l.Top = 12; _l.Width = 380; _l.Height = 36;
            _l.Text = "Starting ...";
            Button c = new Button();
            c.Text = "Cancel"; c.Width = 100; c.Height = 28; c.Left = 296; c.Top = 52;
            c.Click += delegate { Cancelled = true; _l.Text = "Stopping ..."; };
            ProgressBar bar = Theme.Marquee();
            bar.Left = 14; bar.Top = 52; bar.Width = 380;
            c.Top = 68;
            Height = 160;
            Controls.Add(_l);
            Controls.Add(bar);
            Controls.Add(c);
        }

        // Returns false when the user pressed Cancel.
        public bool Step(string text)
        {
            if (!Cancelled) _l.Text = text;
            Application.DoEvents();
            return !Cancelled;
        }

        public static List<LinkInfo> RunScan(string path, bool nested, out bool cancelled)
        {
            ProgressForm p = new ProgressForm(nested ? "Links Report - reading nested links" : "Links Report");
            p.Show();
            p.Step("Reading link list ...");
            List<LinkInfo> items;
            try { items = LinkScanner.Scan(path, nested, p.Step); }
            finally { cancelled = p.Cancelled; p.Close(); p.Dispose(); }
            return items;
        }
    }

    // ---------- Links Report (read-only) ----------
    public class ReportForm : Form
    {
        List<LinkInfo> _items;
        string _host;
        DataGridView _g;
        Label _summary;
        Button _nestedBtn;

        public ReportForm(string hostPath, List<LinkInfo> items, bool partial)
        {
            _host = hostPath;
            Text = "Links Report - " + Path.GetFileName(hostPath);
            Width = 1100; Height = 600;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            _summary = new Label();
            _summary.Dock = DockStyle.Top;
            _summary.Height = 48;
            _summary.Padding = new Padding(8, 6, 8, 0);

            _g = UiHelp.NewGrid();
            _g.ReadOnly = true;
            string[] cols = { "Level", "Name", "Times Linked", "Type", "Revit Version", "Workshared", "Size MB", "Status (last saved)", "Linked In", "Path" };
            foreach (string c in cols) _g.Columns.Add(c.Replace(" ", ""), c);
            _g.Columns["TimesLinked"].ValueType = typeof(int);
            _g.Columns["SizeMB"].ValueType = typeof(double);
            _g.Columns["SizeMB"].DefaultCellStyle.Format = "0.0";
            _g.Columns["SizeMB"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _g.Columns["TimesLinked"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(_g);
            Controls.Add(_summary);
            _g.BringToFront();
            bar.Width = ClientSize.Width;
            Button close = UiHelp.AddButton(bar, "Close", 130, DialogResult.OK);
            Button csv = UiHelp.AddButton(bar, "Export CSV", 260, DialogResult.None);
            csv.Click += delegate { ExportCsv(); };
            _nestedBtn = UiHelp.AddButton(bar, "Show Nested", 390, DialogResult.None);
            _nestedBtn.Click += delegate { ScanNested(); };
            AcceptButton = close;

            Fill(items, partial);
        }

        void Fill(List<LinkInfo> items, bool partial)
        {
            _items = items;
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (LinkInfo i in items)
            {
                string k = i.Parent + "|" + i.FullPath;
                int n; counts.TryGetValue(k, out n); counts[k] = n + 1;
            }
            int older = 0, missing = 0, dupRefs = 0, revitN = 0, cadN = 0;
            double revitMb = 0;
            HashSet<string> missingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LinkInfo i in items)
            {
                string k = i.Parent + "|" + i.FullPath;
                i.Copies = counts[k];
                if (i.IsOlder) older++;
                if (!i.Exists) { missing++; missingFiles.Add(i.FullPath); }
                if (!seen.Add(k)) dupRefs++;
                if (i.IsRevitLink) { revitN++; revitMb += i.SizeMB; }
                else if (i.Type.IndexOf("CAD", StringComparison.OrdinalIgnoreCase) >= 0) cadN++;
            }
            _summary.Text = (partial ? "[STOPPED - partial list]   " : "") +
                "References: " + items.Count + "  (Revit: " + revitN + " = " + revitMb.ToString("0") + " MB,  CAD: " + cadN + ")" +
                "     Older than " + LinkScanner.CurrentVersion + ": " + older +
                "     Missing: " + missing + " refs / " + missingFiles.Count + " files" +
                "     Duplicate refs: " + dupRefs + "\r\n" +
                "Orange = older Revit version (upgraded on EVERY open).  Red = not found / server not reachable.  Times Linked > 1 = same file linked again.  Click a column header to sort.";
            _g.Rows.Clear();
            foreach (LinkInfo i in items)
            {
                string lvl = i.Level == 0 ? "Direct" : "Nested " + i.Level;
                object size = i.SizeMB > 0 ? (object)i.SizeMB : null;
                int r = _g.Rows.Add(lvl, i.Name, i.Copies, i.Type, i.Version, i.Workshared, size, i.Status, i.Parent, i.FullPath);
                if (!i.Exists) _g.Rows[r].DefaultCellStyle.BackColor = UiHelp.Missing;
                else if (i.IsOlder) _g.Rows[r].DefaultCellStyle.BackColor = UiHelp.Older;
                if (i.Copies > 1) _g.Rows[r].Cells["TimesLinked"].Style.Font = new Font(_g.Font, FontStyle.Bold);
            }
            _g.Sort(_g.Columns["SizeMB"], System.ComponentModel.ListSortDirection.Descending);
        }

        void ScanNested()
        {
            bool cancelled;
            List<LinkInfo> items = ProgressForm.RunScan(_host, true, out cancelled);
            Fill(items, cancelled);
            _nestedBtn.Enabled = false;
        }

        void ExportCsv()
        {
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "CSV (*.csv)|*.csv";
            d.FileName = Path.GetFileNameWithoutExtension(_host) + "_LinksReport.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Level,Name,TimesLinked,Type,RevitVersion,OlderThan" + LinkScanner.CurrentVersion + ",Exists,Workshared,SizeMB,Status,LinkedIn,Path");
            foreach (LinkInfo i in _items)
            {
                sb.AppendLine(string.Join(",", new string[] {
                    i.Level.ToString(), Q(i.Name), i.Copies.ToString(), Q(i.Type), Q(i.Version), i.IsOlder ? "Yes" : "No",
                    i.Exists ? "Yes" : "No", Q(i.Workshared), i.SizeMB.ToString("0.0"), Q(i.Status), Q(i.Parent), Q(i.FullPath) }));
            }
            File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show(this, "Saved:\r\n" + d.FileName, "Model Lite");
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
    }

    // ---------- Unload Links (works on a copy) ----------
    public class UnloadForm : Form
    {
        DataGridView _g;
        List<LinkInfo> _items;

        public UnloadForm(string hostPath, string copyPath, List<LinkInfo> items) : this(hostPath, copyPath, items, false) { }

        public UnloadForm(string hostPath, string copyPath, List<LinkInfo> items, bool forMe)
        {
            _items = items;
            Text = forMe ? "Unload Links - for you only (workshared)" : "Unload Links - works on a COPY";
            Width = 1000; Height = 560;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 52;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = forMe
                ? "Uncheck the links you DON'T want loaded. They are unloaded FOR YOU ONLY (Unload for me) in your local.\r\n" +
                  "The central model and your teammates are not affected."
                : "Uncheck the links you DON'T want loaded. The original file will NOT be touched.\r\n" +
                  "A new copy will be created:  " + copyPath;

            _g = UiHelp.NewGrid();
            DataGridViewCheckBoxColumn chk = new DataGridViewCheckBoxColumn();
            chk.Name = "Load"; chk.HeaderText = "Load";
            _g.Columns.Add(chk);
            string[] cols = { "Name", "Type", "Revit Version", "Size MB", "Status (last saved)", "Path" };
            foreach (string c in cols)
            {
                int ci = _g.Columns.Add(c.Replace(" ", ""), c);
                _g.Columns[ci].ReadOnly = true;
            }
            foreach (LinkInfo i in items)
            {
                bool load = i.Status.IndexOf("Unloaded", StringComparison.OrdinalIgnoreCase) < 0;
                int r = _g.Rows.Add(load, i.Name, i.Type, i.Version, UiHelp.Mb(i.SizeMB), i.Status, i.FullPath);
                if (!i.Exists) _g.Rows[r].DefaultCellStyle.BackColor = UiHelp.Missing;
                else if (i.IsOlder) _g.Rows[r].DefaultCellStyle.BackColor = UiHelp.Older;
            }

            FlowLayoutPanel quick = UiHelp.QuickBar();
            UiHelp.Quick(quick, "Load All", delegate { UiHelp.SetAll(_g, 0, true); });
            UiHelp.Quick(quick, "Unload All", delegate { UiHelp.SetAll(_g, 0, false); });
            UiHelp.Quick(quick, "Invert", delegate { UiHelp.SetAll(_g, 0, null); });
            UiHelp.Quick(quick, "Unload Missing (red)", delegate {
                _g.EndEdit();
                for (int i = 0; i < _items.Count; i++) if (!_items[i].Exists) _g.Rows[i].Cells[0].Value = false; });

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(_g);
            Controls.Add(quick);
            Controls.Add(top);
            _g.BringToFront();
            bar.Width = ClientSize.Width;
            UiHelp.AddButton(bar, "Cancel", 130, DialogResult.Cancel);
            UiHelp.AddButton(bar, forMe ? "Unload for me and open" : "Create Lite Copy", 260, DialogResult.OK);
        }

        public Dictionary<long, bool> GetChoices()
        {
            _g.EndEdit();
            Dictionary<long, bool> d = new Dictionary<long, bool>();
            for (int i = 0; i < _items.Count; i++)
            {
                object v = _g.Rows[i].Cells[0].Value;
                d[LinkScanner.IdValue(_items[i].RefId)] = v is bool && (bool)v;
            }
            return d;
        }
    }

    // ---------- Light Open: choose worksets ----------
    public class WorksetForm : Form
    {
        CheckedListBox _list;
        public CheckBox Detach;
        public CheckBox Audit;
        List<int> _ids = new List<int>();
        List<bool> _linkOnly = new List<bool>();

        public WorksetForm(string modelPath, List<KeyValuePair<int, string>> worksets, bool isCentral,
                           Dictionary<string, KeyValuePair<string, string>> info, string savedAt)
        {
            Text = "Light Open - " + Path.GetFileName(modelPath);
            Width = 900; Height = 640;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 72;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = "Checked worksets will open. Worksets holding only links are unchecked by default.\r\n" +
                       (info.Count > 0 ? "Contents from Workset Explorer (scanned " + savedAt + ")."
                                       : "No contents saved yet: open the model once and press 'Workset Explorer' to see what each workset holds.") + "\r\n" +
                       (isCentral ? "Central model: the central is not modified."
                                  : "This file is opened as-is (nothing is changed in it).");

            _list = new CheckedListBox();
            _list.Dock = DockStyle.Fill;
            _list.CheckOnClick = true;
            foreach (KeyValuePair<int, string> w in worksets)
            {
                _ids.Add(w.Key);
                KeyValuePair<string, string> s;
                bool linkOnly;
                if (info.TryGetValue(w.Value, out s))
                {
                    linkOnly = s.Key == "L";
                    _list.Items.Add(w.Value + "      -  " + s.Value, !linkOnly);
                }
                else
                {
                    linkOnly = LooksLikeLink(w.Value);
                    _list.Items.Add(w.Value + (info.Count > 0 ? "      -  (new since last scan)" : ""), !linkOnly);
                }
                _linkOnly.Add(linkOnly);
            }

            FlowLayoutPanel quick = UiHelp.QuickBar();
            UiHelp.Quick(quick, "All", delegate { UiHelp.SetAll(_list, true); });
            UiHelp.Quick(quick, "None", delegate { UiHelp.SetAll(_list, false); });
            UiHelp.Quick(quick, "Invert", delegate { UiHelp.Invert(_list); });
            UiHelp.Quick(quick, "All except links", delegate {
                for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, !_linkOnly[i]); });

            Panel opts = new Panel();
            opts.Dock = DockStyle.Bottom;
            opts.Height = 56;
            Detach = new CheckBox();
            Detach.Text = "Detach from central (read-only look; can't sync)";
            Detach.Left = 10; Detach.Top = 4; Detach.Width = 500;
            Audit = new CheckBox();
            Audit.Text = "Audit (slower, use only if the model has errors)";
            Audit.Left = 10; Audit.Top = 28; Audit.Width = 500;
            opts.Controls.Add(Detach);
            opts.Controls.Add(Audit);

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(opts);
            Controls.Add(_list);
            Controls.Add(quick);
            Controls.Add(top);
            _list.BringToFront();
            bar.Width = ClientSize.Width;
            UiHelp.AddButton(bar, "Cancel", 130, DialogResult.Cancel);
            UiHelp.AddButton(bar, "Open", 260, DialogResult.OK);
        }

        public static bool LooksLikeLink(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("link") || n.StartsWith("lnk") || n.Contains("lnk_") || n.Contains("lnk-") ||
                   n.Contains("point cloud") || n.Contains("pointcloud") || n.Contains("dwg");
        }

        public List<int> CheckedIds()
        {
            List<int> r = new List<int>();
            for (int i = 0; i < _list.Items.Count; i++)
                if (_list.GetItemChecked(i)) r.Add(_ids[i]);
            return r;
        }
    }

    // ---------- Links Panel (in session) ----------
    public class LinksPanelForm : Form
    {
        CheckedListBox _list;
        List<long> _ids = new List<long>();

        public LinksPanelForm(List<KeyValuePair<long, string>> links, List<bool> loaded, bool workshared)
        {
            Text = "Links Panel";
            Width = 640; Height = 560;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 52;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = workshared
                ? "Checked = loaded. Unchecking unloads the link FOR YOU ONLY (Unload for me).\r\nOther team members are not affected."
                : "Checked = loaded. This is not a workshared file: unload works like Manage Links > Unload\r\n(reload any time from here or Manage Links).";

            _list = new CheckedListBox();
            _list.Dock = DockStyle.Fill;
            _list.CheckOnClick = true;
            for (int i = 0; i < links.Count; i++)
            {
                _ids.Add(links[i].Key);
                _list.Items.Add(links[i].Value, loaded[i]);
            }

            FlowLayoutPanel quick = UiHelp.QuickBar();
            UiHelp.Quick(quick, "Load All", delegate { UiHelp.SetAll(_list, true); });
            UiHelp.Quick(quick, "Unload All", delegate { UiHelp.SetAll(_list, false); });
            UiHelp.Quick(quick, "Invert", delegate { UiHelp.Invert(_list); });

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(_list);
            Controls.Add(quick);
            Controls.Add(top);
            _list.BringToFront();
            bar.Width = ClientSize.Width;
            UiHelp.AddButton(bar, "Cancel", 130, DialogResult.Cancel);
            UiHelp.AddButton(bar, "Apply", 260, DialogResult.OK);
        }

        public Dictionary<long, bool> Choices()
        {
            Dictionary<long, bool> d = new Dictionary<long, bool>();
            for (int i = 0; i < _list.Items.Count; i++) d[_ids[i]] = _list.GetItemChecked(i);
            return d;
        }
    }
}
