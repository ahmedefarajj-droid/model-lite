// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace ModelLite
{
    // Keeps the values already set in the project when a family is reloaded.
    class KeepValuesLoadOptions : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = false;
            return true;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = false;
            return true;
        }
    }

    public static class FamilyCadFixer
    {
        public static string BackupRoot
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ModelLite Family Backups");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        // 1) save each family WITH its CAD as .rfa  2) delete the CAD inside  3) load the light family back.
        public static void Run(Document doc, List<FamCadRow> rows)
        {
            string model = Path.GetFileNameWithoutExtension(doc.PathName);
            if (string.IsNullOrEmpty(model)) model = "Model";
            string folder = Path.Combine(BackupRoot, Safe(model) + "_" + Common.Stamp());

            int empty = rows.Count(r => !r.HasOther);
            HashSet<long> famIds = new HashSet<long>(rows.Select(r => LinkScanner.IdValue(r.FamilyId)));
            List<Dimension> dims = new List<Dimension>();
            try { dims = DimSnapshot.FindAffected(doc, famIds); } catch { }
            TaskDialog td = new TaskDialog(Common.Title);
            td.MainInstruction = "Remove the CAD from " + rows.Count + " famil" + (rows.Count == 1 ? "y" : "ies") + "?";
            td.MainContent = "This CHANGES the model: the CAD inside these families is deleted and the light families are loaded back.\n\n" +
                             "First, a backup of every family WITH its CAD is saved to:\n" + folder + "\n" +
                             "'Restore Family CAD' loads them back exactly as they were.\n\n" +
                             (empty > 0 ? "Warning: " + empty + " of them have nothing but CAD and will look empty.\n\n" : "") +
                             (dims.Count > 0 ? dims.Count + " dimension(s) in the project hang on this CAD - Revit will delete them. " +
                                               "They are saved with the backup, and 'Restore Family CAD' draws them again.\n\n" : "") +
                             "Nothing is synced. Sync only after your BIM manager agrees.";
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Back up and remove CAD");
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Cancel");
            td.FooterText = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";
            if (td.Show() != TaskDialogResult.CommandLink1) return;

            Directory.CreateDirectory(folder);
            int savedDims = 0;
            if (dims.Count > 0) { try { savedDims = DimSnapshot.Save(doc, dims, folder); } catch { } }
            List<string> report = new List<string>();
            List<string> manifest = new List<string>();
            manifest.Add("Model: " + doc.PathName);
            manifest.Add("Date: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));

            ProgressForm p = new ProgressForm("Removing CAD from families");
            p.Show();
            int ok = 0, i = 0;
            try
            {
                foreach (FamCadRow r in rows)
                {
                    i++;
                    if (!p.Step("Family " + i + " of " + rows.Count + ":  " + r.Family)) break;
                    Family f = doc.GetElement(r.FamilyId) as Family;
                    if (f == null) { report.Add("SKIPPED (not found): " + r.Family); continue; }

                    Document fdoc = null;
                    try
                    {
                        fdoc = doc.EditFamily(f);

                        string head = "Family " + i + " of " + rows.Count + ":  " + r.Family;
                        p.Step(head + "\n1/3  saving backup ...");
                        // 1) backup with CAD
                        string backup = Path.Combine(folder, Safe(f.Name) + ".rfa");
                        SaveAsOptions so = new SaveAsOptions();
                        so.OverwriteExistingFile = true;
                        so.MaximumBackups = 1;
                        fdoc.SaveAs(backup, so);
                        if (!File.Exists(backup)) throw new IOException("backup was not written");

                        p.Step(head + "\n2/3  removing CAD ...");
                        // 2) delete CAD inside
                        List<ElementId> imps = new FilteredElementCollector(fdoc).OfClass(typeof(ImportInstance)).ToElementIds().ToList();
                        using (Transaction t = new Transaction(fdoc, "Remove CAD"))
                        {
                            t.Start();
                            fdoc.Delete(imps);
                            t.Commit();
                        }

                        p.Step(head + "\n3/3  loading into the model - this can take a while on big models ...");
                        // 3) load the light family into the project
                        fdoc.LoadFamily(doc, new KeepValuesLoadOptions());
                        manifest.Add(f.Name + "\t" + Path.GetFileName(backup));
                        report.Add("OK  " + r.Family + "  (" + imps.Count + " CAD removed)");
                        ok++;
                    }
                    catch (Exception ex)
                    {
                        report.Add("NOT CHANGED  " + r.Family + ":  " + ex.Message);
                    }
                    finally
                    {
                        if (fdoc != null) { try { fdoc.Close(false); } catch { } }
                    }
                }
            }
            finally
            {
                p.Close(); p.Dispose();
                try { File.WriteAllLines(Path.Combine(folder, "_families.txt"), manifest.ToArray(), Encoding.UTF8); } catch { }
            }

            Common.Info("Families made light: " + ok + " of " + rows.Count,
                string.Join("\n", report.Take(25)) + (report.Count > 25 ? "\n..." : "") +
                (savedDims > 0 ? "\n\nDimensions saved for Restore: " + savedDims : "") +
                "\n\nBackups (with CAD): " + folder +
                "\n\nNot synced. Check the model, then Sync after your BIM manager agrees. To undo: 'Restore Family CAD'.");
        }
    }

    // Loads the backed-up families (with their CAD) back into the model.
    [Transaction(TransactionMode.Manual)]
    public class RestoreFamilyCadCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;

                FolderBrowserDialog fb = new FolderBrowserDialog();
                fb.Description = "Choose the backup folder made by Family CAD Finder";
                fb.SelectedPath = FamilyCadFixer.BackupRoot;
                if (fb.ShowDialog() != DialogResult.OK) return Result.Cancelled;

                string[] files = Directory.GetFiles(fb.SelectedPath, "*.rfa").Where(x => !System.Text.RegularExpressions.Regex.IsMatch(x, @"\.\d{4}\.rfa$")).ToArray();
                if (files.Length == 0)
                {
                    Common.Info("No families here", "This folder has no .rfa backups.");
                    return Result.Cancelled;
                }

                TaskDialog td = new TaskDialog(Common.Title);
                td.MainInstruction = "Load " + files.Length + " famil" + (files.Length == 1 ? "y" : "ies") + " back with their CAD?";
                td.MainContent = "This changes the model: the families are reloaded from\n" + fb.SelectedPath + "\nValues already set in the project are kept, and saved dimensions are drawn again.";
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Restore");
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Cancel");
                if (td.Show() != TaskDialogResult.CommandLink1) return Result.Cancelled;

                List<string> report = new List<string>();
                int ok = 0;
                foreach (string file in files)
                {
                    try
                    {
                        using (Transaction t = new Transaction(doc, "Model Lite - Restore family CAD"))
                        {
                            t.Start();
                            Family fam;
                            bool loaded = doc.LoadFamily(file, new KeepValuesLoadOptions(), out fam);
                            t.Commit();
                            report.Add((loaded ? "OK  " : "NO CHANGE  ") + Path.GetFileNameWithoutExtension(file));
                            if (loaded) ok++;
                        }
                    }
                    catch (Exception ex) { report.Add("FAILED  " + Path.GetFileNameWithoutExtension(file) + ": " + ex.Message); }
                }
                int made = 0, skipped = 0, failedDims = 0;
                if (File.Exists(Path.Combine(fb.SelectedPath, DimSnapshot.FileName)))
                {
                    using (Transaction t = new Transaction(doc, "Model Lite - Restore dimensions"))
                    {
                        t.Start();
                        DimSnapshot.Restore(doc, fb.SelectedPath, out made, out skipped, out failedDims);
                        t.Commit();
                    }
                }
                string dimText = (made + skipped + failedDims) > 0
                    ? "\n\nDimensions: " + made + " drawn again" + (skipped > 0 ? ", " + skipped + " were still there" : "") +
                      (failedDims > 0 ? ", " + failedDims + " could not be placed (the view or the CAD line changed)" : "")
                    : "";
                Common.Info("Restored " + ok + " of " + files.Length, string.Join("\n", report.Take(30)) + dimText);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Restore failed", ex.Message);
                return Result.Failed;
            }
        }
    }
}
