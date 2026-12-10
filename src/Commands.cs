// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace ModelLite
{
    // Lets "before opening" buttons work when no model is open.
    public class AlwaysAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, CategorySet cats) { return true; }
    }

    static class Common
    {
        public const string Title = "Model Lite";

        public static string PickRvt(string title)
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Title = title;
            d.Filter = "Revit project (*.rvt)|*.rvt";
            d.Multiselect = false;
            return d.ShowDialog() == DialogResult.OK ? d.FileName : null;
        }

        public static bool IsOpenInSession(UIApplication uiapp, string path)
        {
            foreach (Document d in uiapp.Application.Documents)
            {
                if (!string.IsNullOrEmpty(d.PathName) &&
                    string.Equals(Path.GetFullPath(d.PathName), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static void Info(string main, string content)
        {
            TaskDialog t = new TaskDialog(Title);
            t.MainInstruction = main;
            t.MainContent = content;
            t.FooterText = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";
            t.Show();
        }

        public static string Stamp() { return DateTime.Now.ToString("yyyyMMdd_HHmm"); }
    }

    // 1) Links Report - read only, works without opening the model.
    [Transaction(TransactionMode.ReadOnly)]
    public class LinksReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                string path = Common.PickRvt("Links Report - choose a model (it will NOT be opened)");
                if (path == null) return Result.Cancelled;

                bool cancelled;
                List<LinkInfo> items = ProgressForm.RunScan(path, false, out cancelled);
                if (items.Count == 0 && cancelled) return Result.Cancelled;
                if (items.Count == 0)
                {
                    Common.Info("No links found", "This file has no external references (or they could not be read).");
                    return Result.Succeeded;
                }
                using (ReportForm f = new ReportForm(path, items, cancelled)) f.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Links Report failed", ex.Message);
                return Result.Failed;
            }
        }
    }

    // 2) Unload Links - writes ONLY to a new copy. Never touches the original. Refuses workshared files.
    [Transaction(TransactionMode.ReadOnly)]
    public class UnloadLinksCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiapp = data.Application;
                string path = Common.PickRvt("Unload Links - choose a model (a Lite COPY will be created)");
                if (path == null) return Result.Cancelled;

                if (Common.IsOpenInSession(uiapp, path))
                {
                    Common.Info("Close the model first", "This model is open in Revit. Close it, then run Unload Links again.");
                    return Result.Cancelled;
                }

                BasicFileInfo bfi = BasicFileInfo.Extract(path);
                if (bfi.IsWorkshared)
                {
                    Common.Info("Workshared model - not supported here",
                        "Copying a workshared (central or local) model is not safe, so Unload Links does not work on it.\n\n" +
                        "Use 'Light Open' instead: it opens the model with the link worksets closed, without changing the central.\n\n" +
                        "Nothing was changed.");
                    return Result.Cancelled;
                }

                bool stopped;
                List<LinkInfo> items = ProgressForm.RunScan(path, false, out stopped);
                if (stopped) return Result.Cancelled;
                if (items.Count == 0)
                {
                    Common.Info("No links found", "This file has no external references. Nothing to unload.");
                    return Result.Cancelled;
                }

                string dir = Path.GetDirectoryName(path);
                string name = Path.GetFileNameWithoutExtension(path);
                string copy = Path.Combine(dir, name + "_Lite.rvt");
                if (File.Exists(copy)) copy = Path.Combine(dir, name + "_Lite_" + Common.Stamp() + ".rvt");

                Dictionary<long, bool> choices;
                using (UnloadForm f = new UnloadForm(path, copy, items))
                {
                    if (f.ShowDialog() != DialogResult.OK) return Result.Cancelled;
                    choices = f.GetChoices();
                }

                File.Copy(path, copy, false);
                List<string> errors;
                try
                {
                    errors = LinkScanner.WriteLoadStates(copy, choices);
                }
                catch (Exception ex)
                {
                    try { File.Delete(copy); } catch { }
                    Common.Info("Could not create the Lite copy",
                        ex.Message + "\n\nThe copy was removed. The original file was not touched.");
                    return Result.Failed;
                }

                int off = choices.Values.Count(v => !v);
                string msg = "Lite copy created:\n" + copy + "\n\nLinks set to unload: " + off +
                             "\nOriginal file: not touched.\n\nOpen the _Lite file. You can reload any link later from Manage Links.";
                if (errors.Count > 0) msg += "\n\nSome references could not be changed:\n" + string.Join("\n", errors.Take(10));
                Common.Info("Done", msg);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Unload Links failed", ex.Message + "\n\nThe original file was not touched.");
                return Result.Failed;
            }
        }
    }

    // 3) Light Open - opens a workshared model with chosen worksets closed. Never modifies the central.
    [Transaction(TransactionMode.ReadOnly)]
    public class LightOpenCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiapp = data.Application;
                string path = Common.PickRvt("Light Open - choose a workshared model (central or your local)");
                if (path == null) return Result.Cancelled;

                if (Common.IsOpenInSession(uiapp, path))
                {
                    Common.Info("Already open", "This model is already open in Revit.");
                    return Result.Cancelled;
                }

                BasicFileInfo bfi = BasicFileInfo.Extract(path);
                if (!bfi.IsWorkshared)
                {
                    Common.Info("Not a workshared model",
                        "Light Open works with worksets. This file has none.\n\nUse 'Unload Links' to make a Lite copy of it instead.");
                    return Result.Cancelled;
                }

                ModelPath mp = LinkScanner.ToModelPath(path);
                IList<WorksetPreview> previews = WorksharingUtils.GetUserWorksetInfo(mp);
                List<KeyValuePair<int, string>> list = new List<KeyValuePair<int, string>>();
                Dictionary<int, WorksetId> idMap = new Dictionary<int, WorksetId>();
                foreach (WorksetPreview wp in previews)
                {
                    list.Add(new KeyValuePair<int, string>(wp.Id.IntegerValue, wp.Name));
                    idMap[wp.Id.IntegerValue] = wp.Id;
                }
                list.Sort(delegate (KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return string.Compare(a.Value, b.Value, StringComparison.OrdinalIgnoreCase); });

                bool isCentral = bfi.IsCentral;
                List<int> openIds; bool detach, audit;
                string savedAt;
                Dictionary<string, KeyValuePair<string, string>> info = WsCache.Load(WsCache.CentralNameOf(path), out savedAt);
                using (WorksetForm f = new WorksetForm(path, list, isCentral, info, savedAt))
                {
                    if (f.ShowDialog() != DialogResult.OK) return Result.Cancelled;
                    openIds = f.CheckedIds();
                    detach = f.Detach.Checked;
                    audit = f.Audit.Checked;
                }

                OpenOptions opts = new OpenOptions();
                opts.Audit = audit;
                WorksetConfiguration wc = new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets);
                List<WorksetId> toOpen = new List<WorksetId>();
                foreach (int i in openIds) toOpen.Add(idMap[i]);
                wc.Open(toOpen);
                opts.SetOpenWorksetsConfiguration(wc);

                ModelPath openPath = mp;
                string existingLocal = null;
                if (detach)
                {
                    opts.DetachFromCentralOption = DetachFromCentralOption.DetachAndPreserveWorksets;
                }
                else if (isCentral && (existingLocal = FindExistingLocal(path, uiapp.Application.Username)) != null
                         && AskUseExisting(existingLocal))
                {
                    // Opening your existing local skips copying the whole central over the network.
                    openPath = LinkScanner.ToModelPath(existingLocal);
                }
                else if (isCentral)
                {
                    // Same as Revit's normal "Create New Local": the central is only read.
                    string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    string localDir = Path.Combine(docs, "ModelLite Locals");
                    Directory.CreateDirectory(localDir);
                    string user = uiapp.Application.Username;
                    string localPath = Path.Combine(localDir,
                        Path.GetFileNameWithoutExtension(path) + "_" + Safe(user) + "_" + Common.Stamp() + ".rvt");
                    ModelPath localMp = LinkScanner.ToModelPath(localPath);
                    WorksharingUtils.CreateNewLocal(mp, localMp);
                    openPath = localMp;
                }

                uiapp.OpenAndActivateDocument(openPath, opts, false);

                List<string> closedNames = new List<string>(), openNames = new List<string>();
                foreach (KeyValuePair<int, string> w in list)
                {
                    if (openIds.Contains(w.Key)) openNames.Add(w.Value); else closedNames.Add(w.Value);
                }
                LastOpen.Save(LinkScanner.ToUserPath(openPath), detach, closedNames, openNames);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Light Open failed", ex.Message + "\n\nThe central model was not modified.");
                return Result.Failed;
            }
        }

        // Looks for your newest local of this central in Documents and Documents\ModelLite Locals.
        static string FindExistingLocal(string centralPath, string user)
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string central = Path.GetFileNameWithoutExtension(centralPath);
            List<FileInfo> found = new List<FileInfo>();
            foreach (string dir in new string[] { docs, Path.Combine(docs, "ModelLite Locals") })
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string f in Directory.GetFiles(dir, central + "_*.rvt"))
                    {
                        if (System.Text.RegularExpressions.Regex.IsMatch(f, @"\.\d{4}\.rvt$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                        found.Add(new FileInfo(f));
                    }
                }
                catch { }
            }
            foreach (FileInfo fi in found.OrderByDescending(x => x.LastWriteTime))
            {
                try
                {
                    BasicFileInfo b = BasicFileInfo.Extract(fi.FullName);
                    if (!b.IsWorkshared || b.IsCentral) continue;
                    string cp = b.CentralPath ?? "";
                    if (string.Equals(Path.GetFileName(cp), Path.GetFileName(centralPath), StringComparison.OrdinalIgnoreCase))
                        return fi.FullName;
                }
                catch { }
            }
            return null;
        }

        static bool AskUseExisting(string localPath)
        {
            TaskDialog t = new TaskDialog(Common.Title);
            t.MainInstruction = "You already have a local of this model";
            t.MainContent = Path.GetFileName(localPath) + "\nLast saved: " + File.GetLastWriteTime(localPath).ToString("yyyy-MM-dd HH:mm") +
                            "\n\nOpening it is faster than creating a new local (no copy of the central over the network). " +
                            "Sync after opening to get the team's latest changes.";
            t.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Open my existing local (faster)");
            t.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Create a new local");
            t.FooterText = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";
            return t.Show() == TaskDialogResult.CommandLink1;
        }

        static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "user";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }

    // 4) Lite View - TEMPORARY hide of links and point clouds in the active view. Not saved, not synced.
    [Transaction(TransactionMode.Manual)]
    public class LiteViewCommand : IExternalCommand
    {
        internal static readonly HashSet<string> Active = new HashSet<string>();
        internal static string Key(Document doc, Autodesk.Revit.DB.View v) { return doc.GetHashCode() + "|" + LinkScanner.IdValue(v.Id); }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;
                Autodesk.Revit.DB.View view = doc.ActiveView;
                string key = Key(doc, view);

                if (!view.CanUseTemporaryVisibilityModes())
                {
                    Common.Info("Not available in this view", "Temporary hide can't be used in this type of view.");
                    return Result.Cancelled;
                }

                if (Active.Contains(key) && view.IsInTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate))
                {
                    using (Transaction t = new Transaction(doc, "Model Lite - Lite View OFF"))
                    {
                        t.Start();
                        view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                        t.Commit();
                    }
                    Active.Remove(key);
                    return Result.Succeeded;
                }

                List<ElementId> ids = new List<ElementId>();
                ids.AddRange(new FilteredElementCollector(doc, view.Id).OfClass(typeof(RevitLinkInstance)).ToElementIds());
                ids.AddRange(new FilteredElementCollector(doc, view.Id).OfClass(typeof(PointCloudInstance)).ToElementIds());
                if (ids.Count == 0)
                {
                    Common.Info("Nothing to hide", "No visible Revit links or point clouds in this view.");
                    return Result.Cancelled;
                }

                using (Transaction t = new Transaction(doc, "Model Lite - Lite View ON"))
                {
                    t.Start();
                    view.HideElementsTemporary(ids);
                    t.Commit();
                }
                Active.Add(key);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Lite View failed", ex.Message);
                return Result.Failed;
            }
        }
    }

    // 5) Links Panel - "Unload for me" in workshared models. Never unloads for the whole team.
    [Transaction(TransactionMode.Manual)]
    public class LinksPanelCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;

                List<RevitLinkType> types = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkType))
                    .Cast<RevitLinkType>().Where(x => !x.IsNestedLink).OrderBy(x => x.Name).ToList();
                if (types.Count == 0)
                {
                    Common.Info("No Revit links", "This model has no Revit links.");
                    return Result.Cancelled;
                }

                List<KeyValuePair<long, string>> list = new List<KeyValuePair<long, string>>();
                List<bool> loaded = new List<bool>();
                Dictionary<long, RevitLinkType> map = new Dictionary<long, RevitLinkType>();
                foreach (RevitLinkType t in types)
                {
                    long id = LinkScanner.IdValue(t.Id);
                    list.Add(new KeyValuePair<long, string>(id, t.Name));
                    loaded.Add(RevitLinkType.IsLoaded(doc, t.Id));
                    map[id] = t;
                }

                Dictionary<long, bool> choices;
                using (LinksPanelForm f = new LinksPanelForm(list, loaded, doc.IsWorkshared))
                {
                    if (f.ShowDialog() != DialogResult.OK) return Result.Cancelled;
                    choices = f.Choices();
                }

                List<string> report = new List<string>();
                foreach (KeyValuePair<long, bool> c in choices)
                {
                    RevitLinkType t = map[c.Key];
                    bool isLoaded = RevitLinkType.IsLoaded(doc, t.Id);
                    try
                    {
                        if (!c.Value && isLoaded)
                        {
                            if (doc.IsWorkshared)
                            {
                                if (LocalLinks.UnloadForMe(doc, t)) report.Add("Unloaded for you: " + t.Name);
                                else report.Add("SKIPPED (Unload for me not available): " + t.Name);
                            }
                            else
                            {
                                t.Unload(null);
                                report.Add("Unloaded: " + t.Name);
                            }
                        }
                        else if (c.Value && !isLoaded)
                        {
                            if (doc.IsWorkshared)
                            {
                                LocalLinks.RevertForMe(doc, t);
                                if (RevitLinkType.IsLoaded(doc, t.Id)) report.Add("Reloaded: " + t.Name);
                                else report.Add("SKIPPED (unloaded for everyone - use Manage Links if you really want it): " + t.Name);
                            }
                            else
                            {
                                t.Load();
                                report.Add("Reloaded: " + t.Name);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        report.Add("ERROR " + t.Name + ": " + ex.Message);
                    }
                }

                if (report.Count > 0) Common.Info("Links Panel", string.Join("\n", report));
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Links Panel failed", ex.Message);
                return Result.Failed;
            }
        }
    }

    // Uses Revit's "Unload for me" API through reflection so the add-in still builds if its exact signature differs.
    static class LocalLinks
    {
        public static bool UnloadForMe(Document doc, RevitLinkType t)
        {
            foreach (MethodInfo m in typeof(RevitLinkType).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != "UnloadLocally") continue;
                object[] args = BuildArgs(m.GetParameters(), doc, t.Id);
                if (args == null) continue;
                m.Invoke(m.IsStatic ? null : t, args);
                return !RevitLinkType.IsLoaded(doc, t.Id);
            }
            return false;
        }

        public static void RevertForMe(Document doc, RevitLinkType t)
        {
            foreach (MethodInfo m in typeof(RevitLinkType).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != "RevertLocalUnloadStatus") continue;
                object[] args = BuildArgs(m.GetParameters(), doc, t.Id);
                if (args == null) continue;
                m.Invoke(m.IsStatic ? null : t, args);
                return;
            }
        }

        static object[] BuildArgs(ParameterInfo[] ps, Document doc, ElementId id)
        {
            object[] args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                Type pt = ps[i].ParameterType;
                if (pt == typeof(Document)) args[i] = doc;
                else if (pt == typeof(ElementId)) args[i] = id;
                else if (pt.IsAssignableFrom(typeof(List<ElementId>))) args[i] = new List<ElementId> { id };
                else if (pt.IsAssignableFrom(typeof(HashSet<ElementId>))) args[i] = new HashSet<ElementId> { id };
                else if (!pt.IsValueType) args[i] = null;
                else return null;
            }
            return args;
        }
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class AboutCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            Common.Info("Model Lite " + Updater.Current + " - Revit 2022 to 2026",
                "Before opening:\n" +
                "  Links Report  - versions/sizes/missing links, read only.\n" +
                "  Unload Links  - makes a _Lite copy with chosen links unloaded (non-workshared files).\n" +
                "  Light Open    - opens a workshared model with link worksets closed.\n" +
                "  Reopen Last   - same model, same worksets, one click.\n\n" +
                "While working:\n" +
                "  Workset Explorer - what each workset holds; saved for Light Open.\n" +
                "  Workset Check - is every link on its own workset? (read only)\n" +
                "  Open View Lite- opens a view with links hidden before it is drawn.\n" +
                "  3D Box        - 3D of this plan's area / selection, section box set before drawing.\n" +
                "  Lite View     - temporary hide of links/point clouds (not saved, not synced).\n" +
                "  Links Panel   - Unload for me / reload.\n\n" +
                "The original file and the central model are never modified.");
            return Result.Succeeded;
        }
    }
}
