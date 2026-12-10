// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace ModelLite
{
    public class App : IExternalApplication
    {
        const string Tab = "Model Lite";
        const string Credit = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";

        static string _dir, _dll;
        static PushButton _updateBtn;
        static UIControlledApplication _app;
        static bool _tooltipsDone;
        static readonly Dictionary<string, string> Videos = new Dictionary<string, string>();

        public Result OnStartup(UIControlledApplication app)
        {
            _app = app;
            try { app.CreateRibbonTab(Tab); } catch { }
            _dll = Assembly.GetExecutingAssembly().Location;
            _dir = Path.GetDirectoryName(_dll);

            RibbonPanel before = app.CreateRibbonPanel(Tab, "Before Opening");
            Add(before, "LinksReport", "Links\nReport", "LinksReportCommand", "report", true,
                "See every link in a model - without opening it.",
                "Pick a .rvt file. You get a table of every Revit, CAD and point-cloud link: Revit version, size, status, path and how many times it is linked.\n" +
                "Orange = saved in an older Revit version (upgraded in memory on every open).\n" +
                "Red = file missing or server not reachable.\n" +
                "Read only - nothing is changed.");
            Add(before, "UnloadLinks", "Unload\nLinks", "UnloadLinksCommand", "unload", true,
                "Unload the links you don't need - a light copy, or for you only on workshared models.",
                "Non-workshared: creates <name>_Lite.rvt next to the original; the links you untick open as Unloaded. The original is never touched.\n" +
                "Workshared: the links you untick are unloaded FOR YOU ONLY in your local (Unload for me). The central and teammates are not affected.");
            Add(before, "LightOpen", "Light\nOpen", "LightOpenCommand", "open", true,
                "Open a workshared model with only the worksets you need.",
                "Tick the worksets to open. Worksets that hold only links are unticked for you, and if Workset Explorer was run you see what each workset contains.\n" +
                "If you already have a local of this central it opens that instead of copying the central again.\n" +
                "The central model is never modified.");
            Add(before, "ReopenLast", "Reopen\nLast", "ReopenLastCommand", "reopen", true,
                "Reopen your last Light Open in one click.",
                "Same local file, same closed worksets - no questions. New worksets that look like link worksets stay closed.");

            RibbonPanel during = app.CreateRibbonPanel(Tab, "While Working");
            Add(during, "WorksetExplorer", "Workset\nExplorer", "WorksetExplorerCommand", "explorer", false,
                "What is inside each workset?",
                "Counts the elements in every workset by category and lists the links on it.\n" +
                "Saved on this PC, so Light Open shows each workset's contents before you open the model. Read only.");
            Add(during, "WorksetCheck", "Workset\nCheck", "WorksetCheckCommand", "check", false,
                "Is every link on its own workset?",
                "Green = own workset (Light Open can skip it cleanly).\nYellow = shared with other links.\nRed = shared with model elements. Read only.");
            Add(during, "OpenViewLite", "Open View\nLite", "OpenViewLiteCommand", "openview", false,
                "Open a view with the links you choose hidden before it is drawn.",
                "Pick a plan, 3D or section, tick the Revit / CAD / point-cloud links to hide, and it opens without drawing them.\n" +
                "Temporary hide - not saved, not synced. Your choice is remembered.");
            Add(during, "Box3D", "3D\nBox", "Box3DCommand", "box", false,
                "Fast 3D of this plan's area or of the selection.",
                "Sets a section box BEFORE the 3D is drawn: this plan's crop from this level to the next, or around the selected elements.\n" +
                "Uses your own {3D - username} view, like Revit's BX. Optional: hide the links chosen in Open View Lite.");
            Add(during, "LiteView", "Lite\nView", "LiteViewCommand", "view", false,
                "Toggle: hide links in this view for smoother navigation.",
                "Temporarily hides Revit links and point clouds in the active view. Press again to bring them back.\nNot saved, not synced.");
            Add(during, "LinksPanel", "Links\nPanel", "LinksPanelCommand", "links", false,
                "Unload or reload links - for you only.",
                "Workshared models: Unload for me - your teammates are not affected. Unloaded links free memory.");

            RibbonPanel famPanel = app.CreateRibbonPanel(Tab, "Families");
            Add(famPanel, "FamilyCadFinder", "Family CAD\nFinder", "FamilyCadFinderCommand", "famcad", false,
                "Find families with CAD inside them - heaviest first - and make them light.",
                "Reads every family (nothing is changed) and lists the ones with CAD inside, heaviest first.\n" +
                "Tick families and press Remove CAD: each family is backed up WITH its CAD as .rfa, then the CAD is deleted and the light family is loaded back.\n" +
                "This changes the model - sync after your BIM manager agrees. 'Restore Family CAD' undoes it.");
            Add(famPanel, "RestoreFamilyCad", "Restore\nFamily CAD", "RestoreFamilyCadCommand", "restore", false,
                "Put the CAD back into families from a backup.",
                "Pick a backup folder made by Family CAD Finder (Documents\\ModelLite Family Backups). The families are reloaded with their CAD; values set in the project are kept.");

            RibbonPanel about = app.CreateRibbonPanel(Tab, "Model Lite " + Updater.Current);
            _updateBtn = Add(about, "Update", "Update", "UpdateCommand", "update", true,
                "Check GitHub for a newer version of Model Lite.",
                "Shows what's new, downloads it and runs the installer. Installed: " + Updater.Current);
            Add(about, "About", "About", "AboutCommand", "about", true, "Model Lite - " + Credit, "");

            TryAttachVideos();
            Updater.CheckInBackground();
            app.Idling += OnIdling;
            return Result.Succeeded;
        }

        static void OnIdling(object sender, IdlingEventArgs e)
        {
            if (!_tooltipsDone) TryAttachVideos();
            if (Updater.NewerFound && _updateBtn != null)
            {
                try
                {
                    _updateBtn.ItemText = "Update\nAvailable";
                    _updateBtn.ToolTip = "Version " + Updater.NewerTag + " is available. Click to install.";
                    BitmapImage hot = Img(Path.Combine(_dir, "icons", "update_hot32.png"));
                    if (hot != null) _updateBtn.LargeImage = hot;
                }
                catch { }
            }
            if (_tooltipsDone && (Updater.NewerFound || _checks++ > 2000))
            {
                try { _app.Idling -= OnIdling; } catch { }
            }
        }
        static int _checks;

        static PushButton Add(RibbonPanel panel, string name, string text, string cls, string icon, bool noDocOk, string tip, string longTip)
        {
            PushButtonData d = new PushButtonData(name, text, _dll, "ModelLite." + cls);
            d.ToolTip = tip;
            d.LongDescription = (string.IsNullOrEmpty(longTip) ? "" : longTip + "\n\n") + Credit;
            if (noDocOk) d.AvailabilityClassName = "ModelLite.AlwaysAvailable";
            BitmapImage big = Img(Path.Combine(_dir, "icons", icon + "32.png"));
            BitmapImage small = Img(Path.Combine(_dir, "icons", icon + "16.png"));
            if (big != null) d.LargeImage = big;
            if (small != null) d.Image = small;
            string video = Path.Combine(_dir, "videos", name + ".mp4");
            if (File.Exists(video)) Videos[name] = video;
            return panel.AddItem(d) as PushButton;
        }

        // Puts a video inside the hover tooltip (like Revit's own tools). Uses AdWindows by reflection,
        // so if anything differs in a Revit version the buttons still work - just without the video.
        static void TryAttachVideos()
        {
            if (_tooltipsDone) return;
            if (Videos.Count == 0) { _tooltipsDone = true; return; }
            try
            {
                Assembly adw = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AdWindows");
                if (adw == null) return;
                Type cm = adw.GetType("Autodesk.Windows.ComponentManager");
                object ribbon = cm.GetProperty("Ribbon").GetValue(null, null);
                if (ribbon == null) return;
                int found = 0;
                foreach (object tab in (IEnumerable)ribbon.GetType().GetProperty("Tabs").GetValue(ribbon, null))
                {
                    string id = Convert.ToString(tab.GetType().GetProperty("Id").GetValue(tab, null));
                    if (id != Tab) continue;
                    foreach (object panel in (IEnumerable)tab.GetType().GetProperty("Panels").GetValue(tab, null))
                    {
                        object source = panel.GetType().GetProperty("Source").GetValue(panel, null);
                        foreach (object item in (IEnumerable)source.GetType().GetProperty("Items").GetValue(source, null))
                        {
                            string itemId = Convert.ToString(item.GetType().GetProperty("Id").GetValue(item, null));
                            foreach (KeyValuePair<string, string> v in Videos)
                            {
                                if (!itemId.EndsWith("%" + v.Key)) continue;
                                object tt = item.GetType().GetProperty("ToolTip").GetValue(item, null);
                                PropertyInfo vid = tt == null ? null : tt.GetType().GetProperty("ExpandedVideo");
                                if (vid != null) { vid.SetValue(tt, new Uri(v.Value), null); found++; }
                            }
                        }
                    }
                }
                if (found > 0) _tooltipsDone = true;
            }
            catch { _tooltipsDone = true; }
        }

        static BitmapImage Img(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.UriSource = new Uri(path);
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.EndInit();
                return b;
            }
            catch { return null; }
        }

        public Result OnShutdown(UIControlledApplication app) { return Result.Succeeded; }
    }
}
