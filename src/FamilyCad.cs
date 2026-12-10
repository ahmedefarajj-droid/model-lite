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
    public class FamCadRow
    {
        public string Family = "", Category = "", Dwgs = "";
        public int Imports, Objects, Placed;
        public bool HasOther;
        public long Weight;
        public ElementId FamilyId;
    }

    // Family CAD Finder: read only. Opens each family in memory, counts the CAD inside, closes it without saving.
    [Transaction(TransactionMode.Manual)]
    public class FamilyCadFinderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;
                if (doc.IsFamilyDocument)
                {
                    Common.Info("Open a project", "Run this from a project model, not from the family editor.");
                    return Result.Cancelled;
                }

                // How many times each family is placed, and one placed instance per type
                Dictionary<long, int> placed = new Dictionary<long, int>();
                Dictionary<long, FamilyInstance> onePerType = new Dictionary<long, FamilyInstance>();
                foreach (FamilyInstance fi in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
                {
                    try
                    {
                        long fid = LinkScanner.IdValue(fi.Symbol.Family.Id);
                        int n; placed.TryGetValue(fid, out n); placed[fid] = n + 1;
                        long sid = LinkScanner.IdValue(fi.Symbol.Id);
                        if (!onePerType.ContainsKey(sid)) onePerType[sid] = fi;
                    }
                    catch { }
                }

                int failed = 0, checkedCount;
                bool stopped;
                List<FamCadRow> rows = QuickScan(doc, onePerType.Values.ToList(), placed, out stopped, out checkedCount);

                if (rows.Count == 0 && !stopped)
                {
                    TaskDialog ask = new TaskDialog(Common.Title);
                    ask.MainInstruction = "Quick scan found no CAD in placed families";
                    ask.MainContent = "Run a deep scan? It opens every placed family one by one - accurate but slow on big models.";
                    ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Deep scan");
                    ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Close");
                    if (ask.Show() != TaskDialogResult.CommandLink1) return Result.Succeeded;
                    rows = DeepScan(doc, placed, out stopped, out checkedCount, out failed);
                }

                if (rows.Count == 0)
                {
                    Common.Info(stopped ? "Stopped" : "No CAD inside families",
                        stopped ? "Stopped before any family with CAD was found." :
                        "No placed family contains CAD." + (failed > 0 ? "\n(" + failed + " could not be checked.)" : ""));
                    return Result.Succeeded;
                }

                rows = rows.OrderByDescending(r => r.Weight).ToList();
                FamilyCadForm form = new FamilyCadForm(rows, checkedCount, stopped, failed);
                DialogResult res = form.ShowDialog();
                FamCadRow pick = form.Selected;

                if (res == DialogResult.Yes)          // remove CAD from the ticked families, with backup
                {
                    FamilyCadFixer.Run(doc, form.Ticked);
                }
                else if (res == DialogResult.Retry && pick != null)   // select placed instances
                {
                    List<ElementId> ids = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                        .Where(x => { try { return x.Symbol.Family.Id == pick.FamilyId; } catch { return false; } })
                        .Select(x => x.Id).ToList();
                    uidoc.Selection.SetElementIds(ids);
                    Common.Info("Selected", ids.Count + " instance(s) of '" + pick.Family + "' are selected.\nUse Edit Family on the ribbon to open it.");
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Family CAD Finder failed", ex.Message);
                return Result.Failed;
            }
        }

        // Quick: reads the drawing of one placed instance per type. CAD inside a family is drawn
        // under the "Imports in Families" category, so no family has to be opened.
        static List<FamCadRow> QuickScan(Document doc, List<FamilyInstance> samples, Dictionary<long, int> placed,
                                         out bool stopped, out int checkedFamilies)
        {
            stopped = false;
            ElementId imp = null;
            try { Category c = Category.GetCategory(doc, BuiltInCategory.OST_ImportObjectStyles); if (c != null) imp = c.Id; } catch { }
            Dictionary<long, FamCadRow> byFam = new Dictionary<long, FamCadRow>();
            Dictionary<long, HashSet<string>> layers = new Dictionary<long, HashSet<string>>();
            HashSet<long> fams = new HashSet<long>();
            Dictionary<long, bool> styleIsCad = new Dictionary<long, bool>();
            Options o = new Options();

            ProgressForm p = new ProgressForm("Family CAD Finder - quick scan");
            p.Show();
            try
            {
                int i = 0;
                foreach (FamilyInstance fi in samples)
                {
                    i++;
                    if ((i & 15) == 0 && !p.Step("Reading type " + i + " of " + samples.Count)) { stopped = true; break; }
                    Family f;
                    try { f = fi.Symbol.Family; } catch { continue; }
                    long fid = LinkScanner.IdValue(f.Id);
                    fams.Add(fid);
                    int cad = 0, other = 0;
                    HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    try { Walk(doc, fi.get_Geometry(o), imp, styleIsCad, names, ref cad, ref other, 0); } catch { continue; }
                    if (cad == 0) continue;

                    FamCadRow r;
                    if (!byFam.TryGetValue(fid, out r))
                    {
                        r = new FamCadRow();
                        r.Family = f.Name; r.FamilyId = f.Id;
                        try { r.Category = f.FamilyCategory != null ? f.FamilyCategory.Name : ""; } catch { }
                        int n; placed.TryGetValue(fid, out n); r.Placed = n;
                        byFam[fid] = r;
                        layers[fid] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }
                    r.Objects = Math.Max(r.Objects, cad);
                    r.HasOther = r.HasOther || other > 0;
                    layers[fid].UnionWith(names);
                }
            }
            finally { p.Close(); p.Dispose(); }

            foreach (KeyValuePair<long, FamCadRow> kv in byFam)
            {
                FamCadRow r = kv.Value;
                HashSet<string> ln = layers[kv.Key];
                r.Imports = Math.Max(1, ln.Count);
                r.Dwgs = ln.Count == 0 ? "(CAD)" : ln.Count + " layer(s): " + string.Join(", ", ln.Take(3)) + (ln.Count > 3 ? " ..." : "");
                r.Weight = (long)r.Objects * Math.Max(1, r.Placed);
            }
            checkedFamilies = fams.Count;
            return byFam.Values.ToList();
        }

        static void Walk(Document doc, GeometryElement ge, ElementId imp, Dictionary<long, bool> cache, HashSet<string> names,
                         ref int cad, ref int other, int depth)
        {
            if (ge == null || depth > 8) return;
            foreach (GeometryObject g in ge)
            {
                GeometryInstance gi = g as GeometryInstance;
                if (gi != null) { Walk(doc, gi.GetSymbolGeometry(), imp, cache, names, ref cad, ref other, depth + 1); continue; }
                bool isCad = false;
                ElementId sid = g.GraphicsStyleId;
                if (imp != null && sid != null && sid != ElementId.InvalidElementId)
                {
                    long k = LinkScanner.IdValue(sid);
                    if (!cache.TryGetValue(k, out isCad))
                    {
                        GraphicsStyle gs = doc.GetElement(sid) as GraphicsStyle;
                        Category c = gs == null ? null : gs.GraphicsStyleCategory;
                        isCad = c != null && (c.Id == imp || (c.Parent != null && c.Parent.Id == imp) ||
                                              IsCadName(c.Name) || (c.Parent != null && IsCadName(c.Parent.Name)));
                        cache[k] = isCad;
                    }
                    if (isCad)
                    {
                        try { GraphicsStyle gs = doc.GetElement(sid) as GraphicsStyle; if (gs != null && names.Count < 50) names.Add(gs.GraphicsStyleCategory.Name); } catch { }
                    }
                }
                if (isCad) cad++; else other++;
            }
        }

        static bool IsCadName(string n)
        {
            n = (n ?? "").ToLowerInvariant();
            return n.EndsWith(".dwg") || n.EndsWith(".dxf") || n.EndsWith(".dgn") || n.EndsWith(".sat") || n.EndsWith(".skp");
        }

        // Deep: opens each placed family (skips annotation families). Slow, but sees CAD the quick scan can't.
        static List<FamCadRow> DeepScan(Document doc, Dictionary<long, int> placed, out bool stopped, out int checkedCount, out int failed)
        {
            List<Family> fams = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .Where(f => f.IsEditable && !f.IsInPlace && placed.ContainsKey(LinkScanner.IdValue(f.Id)) &&
                            (f.FamilyCategory == null || f.FamilyCategory.CategoryType != CategoryType.Annotation))
                .OrderBy(f => f.Name).ToList();
            checkedCount = fams.Count;
            failed = 0;
            List<FamCadRow> rows = new List<FamCadRow>();
            ProgressForm p = new ProgressForm("Family CAD Finder - deep scan");
            p.Show();
            int i = 0;
            try
            {
                foreach (Family f in fams)
                {
                    i++;
                    if (!p.Step("Opening family " + i + " of " + fams.Count + ":  " + f.Name)) break;
                    Document fdoc = null;
                    try
                    {
                        fdoc = doc.EditFamily(f);
                        List<ImportInstance> imps = new FilteredElementCollector(fdoc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>().ToList();
                        if (imps.Count == 0) continue;
                        FamCadRow r = new FamCadRow();
                        r.Family = f.Name; r.FamilyId = f.Id;
                        try { r.Category = f.FamilyCategory != null ? f.FamilyCategory.Name : ""; } catch { }
                        r.Imports = imps.Count;
                        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (ImportInstance ii in imps)
                        {
                            try { if (ii.Category != null) names.Add(ii.Category.Name); } catch { }
                            r.Objects += CountGeometry(ii);
                        }
                        r.Dwgs = string.Join(", ", names.Take(3)) + (names.Count > 3 ? " ..." : "");
                        int n; placed.TryGetValue(LinkScanner.IdValue(f.Id), out n);
                        r.Placed = n;
                        r.Weight = (long)r.Objects * Math.Max(1, n);
                        r.HasOther = HasOtherGeometry(fdoc);
                        rows.Add(r);
                    }
                    catch { failed++; }
                    finally { if (fdoc != null) { try { fdoc.Close(false); } catch { } } }
                }
            }
            finally
            {
                stopped = p.Cancelled;
                p.Close(); p.Dispose();
            }
            return rows;
        }

        // Is there anything besides the CAD (3D forms, lines, nested families, regions)?
        static bool HasOtherGeometry(Document fdoc)
        {
            foreach (Type t in new[] { typeof(GenericForm), typeof(CurveElement), typeof(FamilyInstance), typeof(FilledRegion), typeof(DirectShape) })
            {
                try { if (new FilteredElementCollector(fdoc).OfClass(t).GetElementCount() > 0) return true; } catch { }
            }
            return false;
        }

        // Rough size of a CAD: number of curves / solids / meshes it holds.
        static int CountGeometry(ImportInstance ii)
        {
            try
            {
                Options o = new Options();
                GeometryElement ge = ii.get_Geometry(o);
                int n = 0;
                Count(ge, ref n, 0);
                return n;
            }
            catch { return 0; }
        }

        static void Count(GeometryElement ge, ref int n, int depth)
        {
            if (ge == null || depth > 6 || n > 2000000) return;
            foreach (GeometryObject g in ge)
            {
                GeometryInstance gi = g as GeometryInstance;
                if (gi != null) { Count(gi.GetSymbolGeometry(), ref n, depth + 1); continue; }
                n++;
            }
        }
    }

    public class FamilyCadForm : Form
    {
        DataGridView _g;
        List<FamCadRow> _rows;
        public FamCadRow Selected;
        public List<FamCadRow> Ticked = new List<FamCadRow>();

        public FamilyCadForm(List<FamCadRow> rows, int checkedCount, bool stopped, int failed)
        {
            _rows = rows;
            Text = "Family CAD Finder - families with CAD inside";
            Width = 1150; Height = 620;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 70;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = (stopped ? "[STOPPED - partial list]   " : "") + "Families with CAD: " + rows.Count + " of " + checkedCount + " placed families" +
                       (failed > 0 ? "   (" + failed + " could not be opened)" : "") + "\r\n" +
                       "Heaviest first (CAD objects x times placed). Nothing changed yet. Tick families and press 'Remove CAD' to make them light -\r\n" +
                       "a backup of each family WITH its CAD is saved first, and 'Restore Family CAD' puts it back. 'Other drawing = NO' means the family would be empty.";

            _g = UiHelp.NewGrid();
            _g.MultiSelect = false;
            DataGridViewCheckBoxColumn chk = new DataGridViewCheckBoxColumn();
            chk.Name = "Remove"; chk.HeaderText = "Remove CAD";
            _g.Columns.Add(chk);
            string[] cols = { "Family", "Category", "CAD files inside", "CAD count", "CAD objects", "Placed", "Weight", "Other drawing" };
            foreach (string c in cols) { int ci = _g.Columns.Add(c.Replace(" ", ""), c); _g.Columns[ci].ReadOnly = true; }
            foreach (string c in new[] { "CADcount", "CADobjects", "Placed", "Weight" })
            {
                _g.Columns[c].ValueType = c == "Weight" ? typeof(long) : typeof(int);
                _g.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                _g.Columns[c].DefaultCellStyle.Format = "N0";
            }
            long max = rows.Count > 0 ? Math.Max(1, rows[0].Weight) : 1;
            foreach (FamCadRow r in rows)
            {
                int i = _g.Rows.Add(false, r.Family, r.Category, r.Dwgs, r.Imports, r.Objects, r.Placed, r.Weight,
                                    r.HasOther ? "Yes" : "NO - only CAD");
                _g.Rows[i].Tag = r;
                if (!r.HasOther) _g.Rows[i].Cells["Otherdrawing"].Style.ForeColor = Color.FromArgb(220, 38, 38);
                if (r.Weight >= max / 4) _g.Rows[i].DefaultCellStyle.BackColor = UiHelp.Older;
            }

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(_g);
            Controls.Add(top);
            _g.BringToFront();
            bar.Width = ClientSize.Width;
            UiHelp.AddButton(bar, "Close", 130, DialogResult.Cancel);
            Button rm = UiHelp.AddButton(bar, "Remove CAD", 260, DialogResult.None);
            rm.Click += delegate
            {
                _g.EndEdit();
                Ticked = new List<FamCadRow>();
                foreach (DataGridViewRow row in _g.Rows)
                {
                    object v = row.Cells[0].Value;
                    if (v is bool && (bool)v) Ticked.Add((FamCadRow)row.Tag);
                }
                if (Ticked.Count == 0) { MessageBox.Show(this, "Tick at least one family in the 'Remove CAD' column.", "Model Lite"); return; }
                DialogResult = DialogResult.Yes;
                Close();
            };
            Button sel = UiHelp.AddButton(bar, "Select instances", 390, DialogResult.None);
            sel.Click += delegate
            {
                if (_g.CurrentRow == null) return;
                Selected = _g.CurrentRow.Tag as FamCadRow;
                DialogResult = DialogResult.Retry;
                Close();
            };
            Button csv = UiHelp.AddButton(bar, "Export CSV", 520, DialogResult.None);
            FlowLayoutPanel quick = UiHelp.QuickBar();
            UiHelp.Quick(quick, "Tick all with other drawing", delegate {
                _g.EndEdit();
                foreach (DataGridViewRow row in _g.Rows) row.Cells[0].Value = ((FamCadRow)row.Tag).HasOther; });
            UiHelp.Quick(quick, "None", delegate { UiHelp.SetAll(_g, 0, false); });
            Controls.Add(quick);
            quick.BringToFront();
            _g.BringToFront();
            csv.Click += delegate { Export(); };
        }

        void Export()
        {
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "CSV (*.csv)|*.csv";
            d.FileName = "FamilyCAD.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Family,Category,CadFiles,CadCount,CadObjects,Placed,Weight,OtherDrawing");
            foreach (FamCadRow r in _rows)
                sb.AppendLine(Q(r.Family) + "," + Q(r.Category) + "," + Q(r.Dwgs) + "," + r.Imports + "," + r.Objects + "," + r.Placed + "," + r.Weight + "," + (r.HasOther ? "Yes" : "No"));
            File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show(this, "Saved:\r\n" + d.FileName, "Model Lite");
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
    }
}
