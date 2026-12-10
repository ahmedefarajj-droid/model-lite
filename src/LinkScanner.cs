// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Autodesk.Revit.DB;

namespace ModelLite
{
    public class LinkInfo
    {
        public ElementId RefId;
        public int Level;
        public string Parent = "";
        public string Name = "";
        public string Type = "";
        public string Status = "";
        public string Version = "";
        public string Workshared = "";
        public double SizeMB;
        public string FullPath = "";
        public bool Exists;
        public bool IsOlder;
        public bool IsRevitLink;
        public int Copies = 1;
    }

    public static class LinkScanner
    {
        public const int CurrentVersion = 2024;

        public static string ToUserPath(ModelPath mp)
        {
            if (mp == null) return "";
            try { return ModelPathUtils.ConvertModelPathToUserVisiblePath(mp); }
            catch { return ""; }
        }

        public static ModelPath ToModelPath(string path)
        {
            return ModelPathUtils.ConvertUserVisiblePathToModelPath(path);
        }

        // Read-only: reads link data stored in the file without opening it.
        public static List<LinkInfo> Scan(string hostPath, bool includeNested)
        {
            return Scan(hostPath, includeNested, null);
        }

        // progress: called before each link; returns false to stop (cancel).
        public static List<LinkInfo> Scan(string hostPath, bool includeNested, Func<string, bool> progress)
        {
            List<LinkInfo> result = new List<LinkInfo>();
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            visited.Add(SafeFull(hostPath));
            DeadRoots.Clear();
            ScanFile(hostPath, 0, includeNested, result, visited, progress);
            return result;
        }

        // Network/mapped paths to a server that is off can freeze File.Exists for ~30s. Give up after 3s.
        // A server/drive that timed out once is skipped for the rest of the scan.
        static readonly HashSet<string> DeadRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool QuickExists(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string root = "";
            try { root = Path.GetPathRoot(path) ?? ""; } catch { root = ""; }
            if (root.Length > 0 && DeadRoots.Contains(root)) return false;
            try
            {
                Task<bool> t = Task.Factory.StartNew(delegate { return File.Exists(path); });
                if (t.Wait(3000)) return t.Result;
                if (root.Length > 0) DeadRoots.Add(root);
                return false;
            }
            catch { return false; }
        }

        static string SafeFull(string p)
        {
            try { return Path.GetFullPath(p); } catch { return p; }
        }

        static bool ScanFile(string path, int level, bool nested, List<LinkInfo> result, HashSet<string> visited, Func<string, bool> progress)
        {
            TransmissionData td = null;
            try { td = TransmissionData.ReadTransmissionData(ToModelPath(path)); }
            catch { td = null; }
            if (td == null) return true;

            foreach (ElementId id in td.GetAllExternalFileReferenceIds())
            {
                ExternalFileReference r = null;
                try { r = td.GetLastSavedReferenceData(id); } catch { r = null; }
                if (r == null) continue;
                if (progress != null && !progress("Reading link " + (result.Count + 1) + " ...")) return false;

                LinkInfo info = new LinkInfo();
                info.RefId = id;
                info.Level = level;
                info.Parent = Path.GetFileName(path);
                info.Type = r.ExternalFileReferenceType.ToString();
                info.IsRevitLink = r.ExternalFileReferenceType == ExternalFileReferenceType.RevitLink;
                try { info.Status = r.GetLinkedFileStatus().ToString(); } catch { info.Status = "?"; }

                string full = "";
                try { full = ToUserPath(r.GetAbsolutePath()); } catch { full = ""; }
                if (string.IsNullOrEmpty(full)) full = ToUserPath(r.GetPath());
                info.FullPath = full;
                try { info.Name = Path.GetFileName(full); } catch { info.Name = full; }
                if (string.IsNullOrEmpty(info.Name)) info.Name = "(unknown)";

                info.Exists = QuickExists(full);
                if (info.Exists)
                {
                    try { info.SizeMB = new FileInfo(full).Length / 1048576.0; } catch { }
                }

                if (info.Exists && info.IsRevitLink)
                {
                    try
                    {
                        BasicFileInfo bfi = BasicFileInfo.Extract(full);
                        info.Version = bfi.Format;
                        info.Workshared = bfi.IsWorkshared ? "Yes" : "No";
                        int v;
                        if (int.TryParse(bfi.Format, out v) && v < CurrentVersion) info.IsOlder = true;
                    }
                    catch { info.Version = "?"; }
                }
                else if (!info.Exists)
                {
                    info.Version = "-";
                }

                result.Add(info);

                if (nested && info.Exists && info.IsRevitLink && level < 3)
                {
                    string key = SafeFull(full);
                    if (!visited.Contains(key))
                    {
                        visited.Add(key);
                        if (!ScanFile(full, level + 1, nested, result, visited, progress)) return false;
                    }
                }
            }
            return true;
        }

        // Writes the desired load state into a file that is NOT open.
        // Callers must only pass a COPY, never the original or a central model.
        public static List<string> WriteLoadStates(string copyPath, Dictionary<long, bool> loadByRefId)
        {
            List<string> errors = new List<string>();
            ModelPath mp = ToModelPath(copyPath);
            TransmissionData td = TransmissionData.ReadTransmissionData(mp);
            if (td == null) throw new InvalidOperationException("No link data found in this file.");

            foreach (ElementId id in td.GetAllExternalFileReferenceIds())
            {
                bool shouldLoad;
                if (!loadByRefId.TryGetValue(IdValue(id), out shouldLoad)) continue;
                try
                {
                    ExternalFileReference r = td.GetLastSavedReferenceData(id);
                    td.SetDesiredReferenceData(id, r.GetPath(), r.PathType, shouldLoad);
                }
                catch (Exception ex)
                {
                    errors.Add("Ref " + IdValue(id) + ": " + ex.Message);
                }
            }
            td.IsTransmitted = true;
            TransmissionData.WriteTransmissionData(mp, td);
            return errors;
        }

        // ElementId.Value (long) exists from Revit 2024; IntegerValue was removed in Revit 2026.
        public static long IdValue(ElementId id)
        {
#if R2024_OR_GREATER
            return id.Value;
#else
            return id.IntegerValue;
#endif
        }
    }
}
