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
using Point = System.Drawing.Point;

using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace ModelLite
{
    // ---------- Remembers the last Light Open (stored in %APPDATA%\ModelLite\last_open.txt) ----------
    public static class LastOpen
    {
        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModelLite");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "last_open.txt");
            }
        }

        public static void Save(string openedPath, bool detach, List<string> closedWorksets, List<string> openWorksets)
        {
            try
            {
                List<string> lines = new List<string>();
                lines.Add(openedPath);
                lines.Add(detach ? "detach" : "normal");
                foreach (string c in closedWorksets) lines.Add("C:" + c);
                foreach (string o in openWorksets) lines.Add("O:" + o);
                File.WriteAllLines(FilePath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static bool Load(out string openedPath, out bool detach, out HashSet<string> closed, out HashSet<string> known)
        {
            openedPath = null; detach = false;
            closed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(FilePath)) return false;
                string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                if (lines.Length < 2) return false;
                openedPath = lines[0];
                detach = lines[1] == "detach";
                for (int i = 2; i < lines.Length; i++)
                {
                    if (lines[i].Length < 3) continue;
                    string name = lines[i].Substring(2);
                    known.Add(name);
                    if (lines[i].StartsWith("C:")) closed.Add(name);
                }
                return true;
            }
            catch { return false; }
        }
    }

    // ---------- Reopen Last: one click, same file, same closed worksets ----------
    [Transaction(TransactionMode.ReadOnly)]
    public class ReopenLastCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiapp = data.Application;
                string path; bool detach; HashSet<string> closed, known;
                if (!LastOpen.Load(out path, out detach, out closed, out known))
                {
                    Common.Info("Nothing to reopen yet", "Use 'Light Open' once. After that, 'Reopen Last' opens the same model with the same worksets in one click.");
                    return Result.Cancelled;
                }
                if (!File.Exists(path))
                {
                    Common.Info("File not found", "The last opened file is no longer there:\n" + path + "\n\nUse 'Light Open' again.");
                    return Result.Cancelled;
                }
                if (Common.IsOpenInSession(uiapp, path))
                {
                    Common.Info("Already open", "This model is already open in Revit.");
                    return Result.Cancelled;
                }

                ModelPath mp = LinkScanner.ToModelPath(path);
                IList<WorksetPreview> previews = WorksharingUtils.GetUserWorksetInfo(mp);
                List<WorksetId> toOpen = new List<WorksetId>();
                List<string> closedNow = new List<string>();
                List<string> openNow = new List<string>();
                foreach (WorksetPreview wp in previews)
                {
                    // Worksets created since last time: open them unless they look like link worksets.
                    bool close = known.Contains(wp.Name) ? closed.Contains(wp.Name) : WorksetForm.LooksLikeLink(wp.Name);
                    if (close) closedNow.Add(wp.Name);
                    else { toOpen.Add(wp.Id); openNow.Add(wp.Name); }
                }

                OpenOptions opts = new OpenOptions();
                WorksetConfiguration wc = new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets);
                wc.Open(toOpen);
                opts.SetOpenWorksetsConfiguration(wc);
                if (detach) opts.DetachFromCentralOption = DetachFromCentralOption.DetachAndPreserveWorksets;

                uiapp.OpenAndActivateDocument(mp, opts, false);
                LastOpen.Save(path, detach, closedNow, openNow);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Reopen Last failed", ex.Message + "\n\nNothing was changed. Use 'Light Open' instead.");
                return Result.Failed;
            }
        }
    }

    // ---------- Workset Check: read-only. Is every link on its own workset? ----------
    public class LinkWsRow
    {
        public string Name, Kind, Workset, Verdict;
        public int OtherLinks, OtherElements, Level;
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class WorksetCheckCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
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

                WorksetTable table = doc.GetWorksetTable();
                List<KeyValuePair<Element, string>> links = new List<KeyValuePair<Element, string>>();
                foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)))
                    links.Add(new KeyValuePair<Element, string>(e, "Revit"));
                foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)))
                {
                    ImportInstance ii = e as ImportInstance;
                    if (ii != null && ii.IsLinked) links.Add(new KeyValuePair<Element, string>(e, "CAD"));
                }
                foreach (Element e in new FilteredElementCollector(doc).OfClass(typeof(PointCloudInstance)))
                    links.Add(new KeyValuePair<Element, string>(e, "Point Cloud"));

                if (links.Count == 0)
                {
                    Common.Info("No links", "No Revit, CAD or point cloud links in this model.");
                    return Result.Cancelled;
                }

                // How many link instances sit on each workset
                Dictionary<int, int> linksPerWs = new Dictionary<int, int>();
                Dictionary<int, HashSet<string>> namesPerWs = new Dictionary<int, HashSet<string>>();
                foreach (KeyValuePair<Element, string> l in links)
                {
                    int ws = l.Key.WorksetId.IntegerValue;
                    int n; linksPerWs.TryGetValue(ws, out n); linksPerWs[ws] = n + 1;
                    if (!namesPerWs.ContainsKey(ws)) namesPerWs[ws] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    namesPerWs[ws].Add(LinkName(doc, l.Key));
                }

                // Count everything else on those worksets (fast quick-filter count)
                Dictionary<int, int> totalPerWs = new Dictionary<int, int>();
                foreach (int ws in linksPerWs.Keys)
                {
                    WorksetId wid = new WorksetId(ws);
                    int total = new FilteredElementCollector(doc).WherePasses(new ElementWorksetFilter(wid, false))
                        .WhereElementIsNotElementType().GetElementCount();
                    totalPerWs[ws] = total;
                }

                List<LinkWsRow> rows = new List<LinkWsRow>();
                foreach (KeyValuePair<Element, string> l in links)
                {
                    int ws = l.Key.WorksetId.IntegerValue;
                    LinkWsRow r = new LinkWsRow();
                    r.Name = LinkName(doc, l.Key);
                    r.Kind = l.Value;
                    Workset w = null;
                    try { w = table.GetWorkset(l.Key.WorksetId); } catch { }
                    r.Workset = w != null ? w.Name : "?";
                    r.OtherLinks = namesPerWs[ws].Count - 1;
                    r.OtherElements = Math.Max(0, totalPerWs[ws] - linksPerWs[ws]);
                    if (r.OtherElements > 0) { r.Verdict = "SHARED with model elements - closing it hides other things"; r.Level = 2; }
                    else if (r.OtherLinks > 0) { r.Verdict = "Shared with other links - they open/close together"; r.Level = 1; }
                    else { r.Verdict = "OK - own workset"; r.Level = 0; }
                    rows.Add(r);
                }
                rows = rows.OrderByDescending(x => x.Level).ThenBy(x => x.Workset).ThenBy(x => x.Name).ToList();

                using (WorksetCheckForm f = new WorksetCheckForm(Path.GetFileName(doc.PathName), rows)) f.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Workset Check failed", ex.Message);
                return Result.Failed;
            }
        }

        static string LinkName(Document doc, Element e)
        {
            try
            {
                Element t = doc.GetElement(e.GetTypeId());
                if (t != null && !string.IsNullOrEmpty(t.Name)) return t.Name;
            }
            catch { }
            return e.Name;
        }
    }

    public class WorksetCheckForm : Form
    {
        List<LinkWsRow> _rows;
        string _model;

        public WorksetCheckForm(string model, List<LinkWsRow> rows)
        {
            _rows = rows; _model = model;
            Text = "Workset Check - " + model;
            Width = 1050; Height = 560;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            int ok = rows.Count(x => x.Level == 0), mid = rows.Count(x => x.Level == 1), bad = rows.Count(x => x.Level == 2);
            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 52;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = "Links: " + rows.Count + "     OK (own workset): " + ok + "     Shared with other links: " + mid +
                       "     Shared with model elements: " + bad + "\r\n" +
                       (bad == 0 && mid == 0
                           ? "All links are on their own worksets - Light Open can skip any of them."
                           : "Red rows: Light Open can't skip these links without also hiding model elements. Moving them to their own worksets is a central change (ask your BIM manager).");

            DataGridView g = UiHelp.NewGrid();
            g.ReadOnly = true;
            string[] cols = { "Link", "Kind", "Workset", "Other links on workset", "Other elements on workset", "Verdict" };
            foreach (string c in cols) g.Columns.Add(c.Replace(" ", ""), c);
            foreach (LinkWsRow r in rows)
            {
                int i = g.Rows.Add(r.Name, r.Kind, r.Workset, r.OtherLinks, r.OtherElements, r.Verdict);
                if (r.Level == 2) g.Rows[i].DefaultCellStyle.BackColor = UiHelp.Missing;
                else if (r.Level == 1) g.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(255, 245, 157);
                else g.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(200, 230, 201);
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
            d.FileName = Path.GetFileNameWithoutExtension(_model) + "_WorksetCheck.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Link,Kind,Workset,OtherLinksOnWorkset,OtherElementsOnWorkset,Verdict");
            foreach (LinkWsRow r in _rows)
                sb.AppendLine(Q(r.Name) + "," + Q(r.Kind) + "," + Q(r.Workset) + "," + r.OtherLinks + "," + r.OtherElements + "," + Q(r.Verdict));
            File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show(this, "Saved:\r\n" + d.FileName, "Model Lite");
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
    }
}
