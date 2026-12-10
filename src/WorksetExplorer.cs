// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Form = System.Windows.Forms.Form;
using Panel = System.Windows.Forms.Panel;
using TextBox = System.Windows.Forms.TextBox;
using Color = System.Drawing.Color;

using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace ModelLite
{
    public class WsSummary
    {
        public string Name = "", Contents = "", Links = "", Owner = "", Verdict = "";
        public int Elements;
        public bool LinksOnly, Empty, NotCounted;
    }

    // Saves what each workset contains, per central model, so Light Open can show it BEFORE opening.
    // File: %APPDATA%\ModelLite\worksets_<central name>.txt   (tab separated)
    public static class WsCache
    {
        static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModelLite");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static string FileFor(string centralFileName)
        {
            string n = Path.GetFileNameWithoutExtension(centralFileName ?? "model");
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return Path.Combine(Dir, "worksets_" + n + ".txt");
        }

        public static void Save(string centralFileName, List<WsSummary> list)
        {
            try
            {
                List<string> lines = new List<string>();
                lines.Add("#saved\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                foreach (WsSummary s in list)
                    lines.Add(Clean(s.Name) + "\t" + (s.LinksOnly ? "L" : s.Empty ? "E" : s.NotCounted ? "?" : "M") + "\t" + Clean(ShortText(s)));
                File.WriteAllLines(FileFor(centralFileName), lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        // name -> (flag, text). flag: L = links only, E = empty, M = model elements, ? = unknown
        public static Dictionary<string, KeyValuePair<string, string>> Load(string centralFileName, out string savedAt)
        {
            savedAt = null;
            Dictionary<string, KeyValuePair<string, string>> d = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string f = FileFor(centralFileName);
                if (!File.Exists(f)) return d;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length >= 2 && p[0] == "#saved") { savedAt = p[1]; continue; }
                    if (p.Length >= 3) d[p[0]] = new KeyValuePair<string, string>(p[1], p[2]);
                }
            }
            catch { }
            return d;
        }

        public static string ShortText(WsSummary s)
        {
            if (s.NotCounted) return "closed when scanned - unknown";
            if (s.Empty) return "empty";
            if (s.LinksOnly) return "LINKS ONLY: " + s.Links;
            string t = s.Contents;
            if (s.Links.Length > 0) t += "  + links: " + s.Links;
            return t;
        }

        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        // Central file name for a path (central or local) without opening it.
        public static string CentralNameOf(string path)
        {
            try
            {
                BasicFileInfo b = BasicFileInfo.Extract(path);
                if (b.IsWorkshared && !b.IsCentral && !string.IsNullOrEmpty(b.CentralPath)) return Path.GetFileName(b.CentralPath);
            }
            catch { }
            return Path.GetFileName(path);
        }

        public static string CentralNameOf(Document doc)
        {
            try
            {
                ModelPath mp = doc.GetWorksharingCentralModelPath();
                string p = LinkScanner.ToUserPath(mp);
                if (!string.IsNullOrEmpty(p)) return Path.GetFileName(p);
            }
            catch { }
            return Path.GetFileName(doc.PathName);
        }
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class WorksetExplorerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            ProgressForm p = null;
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;
                if (!doc.IsWorkshared)
                {
                    Common.Info("Not a workshared model", "This model has no worksets.");
                    return Result.Cancelled;
                }

                // Links by workset
                Dictionary<int, List<string>> linksByWs = new Dictionary<int, List<string>>();
                Dictionary<int, int> linkCountByWs = new Dictionary<int, int>();
                AddLinks(doc, typeof(RevitLinkInstance), false, linksByWs, linkCountByWs);
                AddLinks(doc, typeof(ImportInstance), true, linksByWs, linkCountByWs);
                AddLinks(doc, typeof(PointCloudInstance), false, linksByWs, linkCountByWs);

                List<Workset> worksets = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).ToWorksets()
                    .OrderBy(w => w.Name).ToList();

                p = new ProgressForm("Workset Explorer");
                p.Show();
                List<WsSummary> list = new List<WsSummary>();
                int n = 0;
                foreach (Workset w in worksets)
                {
                    n++;
                    if (!p.Step("Reading workset " + n + " of " + worksets.Count + ":  " + w.Name)) break;

                    WsSummary s = new WsSummary();
                    s.Name = w.Name;
                    try { s.Owner = w.Owner ?? ""; } catch { }
                    int wsId = w.Id.IntegerValue;
                    List<string> lk;
                    s.Links = linksByWs.TryGetValue(wsId, out lk) ? string.Join(", ", lk.Distinct().Take(4)) + (lk.Distinct().Count() > 4 ? " ..." : "") : "";
                    int linkCount; linkCountByWs.TryGetValue(wsId, out linkCount);

                    if (!w.IsOpen)
                    {
                        s.NotCounted = true;
                        s.Verdict = "Closed in this session - not counted";
                        list.Add(s);
                        continue;
                    }

                    Dictionary<string, int> cats = new Dictionary<string, int>();
                    int total = 0;
                    foreach (Element e in new FilteredElementCollector(doc).WherePasses(new ElementWorksetFilter(w.Id, false))
                                 .WhereElementIsNotElementType())
                    {
                        Category c = e.Category;
                        if (c == null) continue;               // internal/system objects
                        if (e is RevitLinkInstance || e is PointCloudInstance) continue;
                        ImportInstance ii = e as ImportInstance;
                        if (ii != null && ii.IsLinked) continue;
                        int k; cats.TryGetValue(c.Name, out k); cats[c.Name] = k + 1;
                        total++;
                        if ((total & 2047) == 0) System.Windows.Forms.Application.DoEvents();
                    }
                    s.Elements = total;
                    s.Contents = string.Join(", ", cats.OrderByDescending(x => x.Value).Take(4).Select(x => x.Key + " " + x.Value)) +
                                 (cats.Count > 4 ? ", +" + (cats.Count - 4) + " more" : "");
                    s.LinksOnly = total == 0 && linkCount > 0;
                    s.Empty = total == 0 && linkCount == 0;
                    s.Verdict = s.LinksOnly ? "Links only - safe to close for speed"
                              : s.Empty ? "Empty"
                              : linkCount > 0 ? "Links + model elements - closing hides both"
                              : "Model elements - close only if you don't need them";
                    list.Add(s);
                }
                bool stopped = p.Cancelled;
                p.Close(); p.Dispose(); p = null;
                if (stopped) return Result.Cancelled;

                string central = WsCache.CentralNameOf(doc);
                WsCache.Save(central, list);
                using (WorksetExplorerForm f = new WorksetExplorerForm(central, list)) f.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                if (p != null) { try { p.Close(); } catch { } }
                Common.Info("Workset Explorer failed", ex.Message);
                return Result.Failed;
            }
        }

        static void AddLinks(Document doc, Type cls, bool cadOnly, Dictionary<int, List<string>> names, Dictionary<int, int> counts)
        {
            foreach (Element e in new FilteredElementCollector(doc).OfClass(cls))
            {
                if (cadOnly)
                {
                    ImportInstance ii = e as ImportInstance;
                    if (ii == null || !ii.IsLinked) continue;
                }
                int ws = e.WorksetId.IntegerValue;
                string nm = e.Name;
                try
                {
                    Element t = doc.GetElement(e.GetTypeId());
                    if (t != null && !string.IsNullOrEmpty(t.Name)) nm = t.Name;
                }
                catch { }
                if (!names.ContainsKey(ws)) names[ws] = new List<string>();
                names[ws].Add(nm);
                int c; counts.TryGetValue(ws, out c); counts[ws] = c + 1;
            }
        }
    }

    public class WorksetExplorerForm : Form
    {
        List<WsSummary> _list;
        string _central;

        public WorksetExplorerForm(string central, List<WsSummary> list)
        {
            _list = list; _central = central;
            Text = "Workset Explorer - " + central;
            Width = 1200; Height = 640;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 52;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = "Worksets: " + list.Count + "     Links only (safe to close): " + list.Count(x => x.LinksOnly) +
                       "     Empty: " + list.Count(x => x.Empty) + "\r\n" +
                       "Saved on this PC. 'Light Open' will now show these contents next to each workset - before opening the model.";

            DataGridView g = UiHelp.NewGrid();
            g.ReadOnly = true;
            string[] cols = { "Workset", "Elements", "Main contents", "Links on it", "Owner now", "What closing it means" };
            foreach (string c in cols) g.Columns.Add(c.Replace(" ", ""), c);
            g.Columns["Elements"].ValueType = typeof(int);
            foreach (WsSummary s in list)
            {
                int i = g.Rows.Add(s.Name, s.Elements, s.Contents, s.Links, s.Owner, s.Verdict);
                if (s.LinksOnly) g.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(200, 230, 201);
                else if (s.Links.Length > 0) g.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(255, 245, 157);
                else if (s.Empty) g.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
            }

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(g);
            Controls.Add(top);
            g.BringToFront();
            bar.Width = ClientSize.Width;
            Button close = UiHelp.AddButton(bar, "Close", 130, DialogResult.OK);
            Button csv = UiHelp.AddButton(bar, "Export CSV", 260, DialogResult.None);
            csv.Click += delegate { Export(); };
            AcceptButton = close;
        }

        void Export()
        {
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "CSV (*.csv)|*.csv";
            d.FileName = Path.GetFileNameWithoutExtension(_central) + "_Worksets.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Workset,Elements,MainContents,Links,Owner,Meaning");
            foreach (WsSummary s in _list)
                sb.AppendLine(Q(s.Name) + "," + s.Elements + "," + Q(s.Contents) + "," + Q(s.Links) + "," + Q(s.Owner) + "," + Q(s.Verdict));
            File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show(this, "Saved:\r\n" + d.FileName, "Model Lite");
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
    }
}
