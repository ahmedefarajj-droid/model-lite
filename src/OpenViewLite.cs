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
using RView = Autodesk.Revit.DB.View;
using Form = System.Windows.Forms.Form;
using Panel = System.Windows.Forms.Panel;
using TextBox = System.Windows.Forms.TextBox;
using Color = System.Drawing.Color;
using Point = System.Drawing.Point;

using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace ModelLite
{
    // Which links to hide (by kind + name). Remembered on this PC: %APPDATA%\ModelLite\hide_links.txt
    public static class LinkChoice
    {
        static HashSet<string> _hide;

        static string FilePath
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModelLite");
                Directory.CreateDirectory(d);
                return Path.Combine(d, "hide_links.txt");
            }
        }

        static void EnsureLoaded()
        {
            if (_hide != null) return;
            try
            {
                if (File.Exists(FilePath))
                    _hide = new HashSet<string>(File.ReadAllLines(FilePath, Encoding.UTF8).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            }
            catch { _hide = null; }
        }

        // Never chosen before: hide Revit links and point clouds, keep CAD.
        public static bool IsHidden(string key)
        {
            EnsureLoaded();
            if (_hide == null) return !key.StartsWith("CAD|");
            return _hide.Contains(key);
        }

        public static void Save(IEnumerable<string> hiddenKeys, IEnumerable<string> shownKeys)
        {
            EnsureLoaded();
            if (_hide == null) _hide = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in shownKeys) _hide.Remove(k);
            foreach (string k in hiddenKeys) _hide.Add(k);
            try { File.WriteAllLines(FilePath, _hide.ToArray(), Encoding.UTF8); } catch { }
        }

        // key ("Revit|name", "CAD|name", "Point Cloud|name") -> instances
        public static SortedDictionary<string, List<ElementId>> Collect(Document doc)
        {
            SortedDictionary<string, List<ElementId>> d = new SortedDictionary<string, List<ElementId>>(StringComparer.OrdinalIgnoreCase);
            Add(doc, d, typeof(RevitLinkInstance), "Revit", false);
            Add(doc, d, typeof(ImportInstance), "CAD", true);
            Add(doc, d, typeof(PointCloudInstance), "Point Cloud", false);
            return d;
        }

        static void Add(Document doc, SortedDictionary<string, List<ElementId>> d, Type cls, string kind, bool cadOnly)
        {
            foreach (Element e in new FilteredElementCollector(doc).OfClass(cls))
            {
                if (cadOnly)
                {
                    ImportInstance ii = e as ImportInstance;
                    if (ii == null || !ii.IsLinked) continue;
                }
                string name = e.Name;
                try
                {
                    Element t = doc.GetElement(e.GetTypeId());
                    if (t != null && !string.IsNullOrEmpty(t.Name)) name = t.Name;
                }
                catch { }
                string key = kind + "|" + name;
                if (!d.ContainsKey(key)) d[key] = new List<ElementId>();
                d[key].Add(e.Id);
            }
        }

        public static string Display(string key)
        {
            int i = key.IndexOf('|');
            return i < 0 ? key : "[" + key.Substring(0, i) + "]   " + key.Substring(i + 1);
        }

        // Instances of the chosen links that can be hidden in this view.
        public static List<ElementId> IdsToHide(Document doc, RView view)
        {
            List<ElementId> ids = new List<ElementId>();
            foreach (KeyValuePair<string, List<ElementId>> kv in Collect(doc))
            {
                if (!IsHidden(kv.Key)) continue;
                foreach (ElementId id in kv.Value)
                {
                    bool can = false;
                    try { can = doc.GetElement(id).CanBeHidden(view); } catch { can = false; }
                    if (can) ids.Add(id);
                }
            }
            return ids;
        }
    }

    // Open View Lite: applies a TEMPORARY hide of the chosen links to a view BEFORE opening it,
    // so Revit doesn't generate graphics for them. Nothing is saved or synced.
    [Transaction(TransactionMode.Manual)]
    public class OpenViewLiteCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;

                ViewType[] okTypes = { ViewType.FloorPlan, ViewType.CeilingPlan, ViewType.EngineeringPlan, ViewType.AreaPlan,
                                       ViewType.ThreeD, ViewType.Section, ViewType.Elevation, ViewType.Detail };
                List<RView> views = new FilteredElementCollector(doc).OfClass(typeof(RView)).Cast<RView>()
                    .Where(v => !v.IsTemplate && okTypes.Contains(v.ViewType))
                    .OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name).ToList();
                if (views.Count == 0)
                {
                    Common.Info("No views", "No plan, 3D, section or elevation views found.");
                    return Result.Cancelled;
                }

                List<string> linkKeys = LinkChoice.Collect(doc).Keys.ToList();
                RView target;
                using (OpenViewForm f = new OpenViewForm(views, linkKeys))
                {
                    if (f.ShowDialog() != DialogResult.OK || f.Selected == null) return Result.Cancelled;
                    target = f.Selected;
                    LinkChoice.Save(f.HiddenKeys(), f.ShownKeys());
                }

                string note = null;
                if (!target.CanUseTemporaryVisibilityModes())
                {
                    note = "Temporary hide isn't available in this view type, so it opened normally.";
                }
                else
                {
                    List<ElementId> ids = LinkChoice.IdsToHide(doc, target);
                    if (ids.Count > 0)
                    {
                        try
                        {
                            using (Transaction t = new Transaction(doc, "Model Lite - Open View Lite"))
                            {
                                t.Start();
                                target.HideElementsTemporary(ids);
                                t.Commit();
                            }
                            LiteViewCommand.Active.Add(LiteViewCommand.Key(doc, target));
                        }
                        catch (Exception ex)
                        {
                            note = "Revit did not allow hiding links before opening this view (" + ex.Message +
                                   "). It opened normally. You can still use 'Lite View' after it opens.";
                        }
                    }
                }

                uidoc.ActiveView = target;
                if (note != null) Common.Info("Opened normally", note);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Open View Lite failed", ex.Message);
                return Result.Failed;
            }
        }
    }

    public class OpenViewForm : Form
    {
        List<RView> _all;
        List<RView> _shown = new List<RView>();
        List<string> _keys;
        ListBox _list;
        TextBox _search;
        CheckedListBox _links;
        public RView Selected;

        public OpenViewForm(List<RView> views, List<string> linkKeys)
        {
            _all = views;
            _keys = linkKeys;
            Text = "Open View Lite";
            Width = 1100; Height = 660;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ShowIcon = false;
            Load += delegate { Theme.Apply(this); };

            Label top = new Label();
            top.Dock = DockStyle.Top;
            top.Height = 40;
            top.Padding = new Padding(8, 6, 8, 0);
            top.Text = "Left: pick a view.   Right: tick the links to HIDE. They are hidden TEMPORARILY before the view opens (not saved, not synced).\r\nYour choice is remembered. Press 'Lite View' in that view to show them again.";

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Size = new Size(1080, 520);
            split.SplitterDistance = 480;

            // Left: views
            _search = new TextBox();
            _search.Dock = DockStyle.Top;
            _search.TextChanged += delegate { Filter(); };
            Label sLbl = new Label();
            sLbl.Dock = DockStyle.Top;
            sLbl.Height = 20;
            sLbl.Padding = new Padding(4, 2, 0, 0);
            sLbl.Text = "Views - search:";
            _list = new ListBox();
            _list.Dock = DockStyle.Fill;
            _list.IntegralHeight = false;
            _list.DoubleClick += delegate { Pick(); };
            split.Panel1.Controls.Add(_list);
            split.Panel1.Controls.Add(_search);
            split.Panel1.Controls.Add(sLbl);

            // Right: links to hide
            Label lLbl = new Label();
            lLbl.Dock = DockStyle.Top;
            lLbl.Height = 20;
            lLbl.Padding = new Padding(4, 2, 0, 0);
            lLbl.Text = "Links to hide (" + linkKeys.Count + "):";
            _links = new CheckedListBox();
            _links.Dock = DockStyle.Fill;
            _links.CheckOnClick = true;
            _links.IntegralHeight = false;
            foreach (string k in linkKeys) _links.Items.Add(LinkChoice.Display(k), LinkChoice.IsHidden(k));

            FlowLayoutPanel quick = new FlowLayoutPanel();
            quick.Dock = DockStyle.Bottom;
            quick.Height = 34;
            quick.Controls.Add(QuickBtn("All", delegate { SetAll(null, true); }));
            quick.Controls.Add(QuickBtn("Invert", delegate { UiHelp.Invert(_links); }));
            quick.Controls.Add(QuickBtn("None", delegate { SetAll(null, false); }));
            quick.Controls.Add(QuickBtn("All Revit", delegate { SetAll("Revit|", true); }));
            quick.Controls.Add(QuickBtn("All CAD", delegate { SetAll("CAD|", true); }));
            quick.Controls.Add(QuickBtn("No CAD", delegate { SetAll("CAD|", false); }));
            split.Panel2.Controls.Add(_links);
            split.Panel2.Controls.Add(quick);
            split.Panel2.Controls.Add(lLbl);
            _links.BringToFront();

            Panel bar = UiHelp.BottomBar(this, null);
            Controls.Add(split);
            Controls.Add(top);
            split.BringToFront();
            bar.Width = ClientSize.Width;
            UiHelp.AddButton(bar, "Cancel", 130, DialogResult.Cancel);
            Button open = UiHelp.AddButton(bar, "Open", 260, DialogResult.None);
            open.Click += delegate { Pick(); };
            AcceptButton = open;

            Filter();
            _list.BringToFront();
            ActiveControl = _search;
        }

        static Button QuickBtn(string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text; b.Width = 72; b.Height = 26;
            b.Click += click;
            return b;
        }

        void SetAll(string prefix, bool on)
        {
            for (int i = 0; i < _keys.Count; i++)
                if (prefix == null || _keys[i].StartsWith(prefix)) _links.SetItemChecked(i, on);
        }

        public List<string> HiddenKeys()
        {
            List<string> r = new List<string>();
            for (int i = 0; i < _keys.Count; i++) if (_links.GetItemChecked(i)) r.Add(_keys[i]);
            return r;
        }

        public List<string> ShownKeys()
        {
            List<string> r = new List<string>();
            for (int i = 0; i < _keys.Count; i++) if (!_links.GetItemChecked(i)) r.Add(_keys[i]);
            return r;
        }

        void Filter()
        {
            string q = (_search.Text ?? "").Trim();
            _shown = _all.Where(v => q.Length == 0 || ViewLabel(v).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (RView v in _shown) _list.Items.Add(ViewLabel(v));
            _list.EndUpdate();
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        }

        static string ViewLabel(RView v) { return v.ViewType + ":  " + v.Name; }

        void Pick()
        {
            if (_list.SelectedIndex < 0) return;
            Selected = _shown[_list.SelectedIndex];
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
