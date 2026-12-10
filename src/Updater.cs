// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ModelLite
{
    // Updates come from GitHub Releases of the public repo below.
    public static class Updater
    {
        public const string Repo = "ahmedefarajj-droid/model-lite";
        public static string ReleasesPage { get { return "https://github.com/" + Repo + "/releases"; } }

        public class Release
        {
            public Version Ver;
            public string Tag = "", ZipUrl = "", Notes = "";
        }

        public static Version Current
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static Release GetLatest(int timeoutMs)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/latest");
            req.UserAgent = "ModelLite-Updater";
            req.Accept = "application/vnd.github+json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            string json;
            using (WebResponse resp = req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                json = sr.ReadToEnd();

            Release r = new Release();
            Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            if (!tag.Success) return null;
            r.Tag = tag.Groups[1].Value;
            Version v;
            if (!Version.TryParse(r.Tag.TrimStart('v', 'V'), out v)) return null;
            r.Ver = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            Match zip = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.zip)\"");
            r.ZipUrl = zip.Success ? zip.Groups[1].Value : "";
            Match body = Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (body.Success)
                r.Notes = body.Groups[1].Value.Replace("\\r", "").Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
            return r;
        }

        public static bool IsNewer(Release r) { return r != null && r.Ver > Current; }

        // Downloads the release zip, extracts it and starts its Setup.bat (which waits for Revit to close).
        public static bool DownloadAndInstall(Release r)
        {
            string dir = Path.Combine(Path.GetTempPath(), "ModelLite_update", r.Tag);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            string zipPath = Path.Combine(dir, "ModelLite.zip");

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (WebClient wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "ModelLite-Updater");
                wc.DownloadFile(r.ZipUrl, zipPath);
            }
            string outDir = Path.Combine(dir, "files");
            ZipFile.ExtractToDirectory(zipPath, outDir);

            string[] setups = Directory.GetFiles(outDir, "Setup.bat", SearchOption.AllDirectories);
            if (setups.Length == 0) throw new FileNotFoundException("Setup.bat was not found in the downloaded release.");
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + setups[0] + "\" /auto\"");
            psi.WorkingDirectory = Path.GetDirectoryName(setups[0]);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(180000)) return false;
                return p.ExitCode == 0;
            }
        }

        // ---- background check at Revit start ----
        static volatile bool _newer;
        static volatile string _newTag = "";

        public static void CheckInBackground()
        {
            System.Threading.Thread t = new System.Threading.Thread(delegate ()
            {
                try
                {
                    Release r = GetLatest(6000);
                    if (IsNewer(r)) { _newTag = r.Tag; _newer = true; }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static bool NewerFound { get { return _newer; } }
        public static string NewerTag { get { return _newTag; } }
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class UpdateCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            Updater.Release r;
            try { r = Updater.GetLatest(15000); }
            catch (Exception ex)
            {
                Common.Info("Couldn't reach GitHub",
                    "Check your internet connection and try again.\n\n" + ex.Message + "\n\nReleases page:\n" + Updater.ReleasesPage);
                return Result.Failed;
            }

            if (r == null)
            {
                Common.Info("No release found", "No published version was found yet.\n\n" + Updater.ReleasesPage);
                return Result.Cancelled;
            }
            if (!Updater.IsNewer(r))
            {
                Common.Info("You're up to date", "Installed version: " + Updater.Current + "\nLatest version: " + r.Ver);
                return Result.Succeeded;
            }
            if (string.IsNullOrEmpty(r.ZipUrl))
            {
                Common.Info("Update has no installer", "Version " + r.Ver + " has no .zip attached. Download it from:\n" + Updater.ReleasesPage);
                return Result.Cancelled;
            }

            TaskDialog td = new TaskDialog(Common.Title);
            td.MainInstruction = "Version " + r.Ver + " is available";
            td.MainContent = "You have " + Updater.Current + ".\n\n" +
                             (string.IsNullOrEmpty(r.Notes) ? "" : "What's new:\n" + Trim(r.Notes, 900) + "\n\n") +
                             "Install now? You can keep working - the new version loads the next time you open Revit.";
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Download and install");
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Not now");
            td.FooterText = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";
            if (td.Show() != TaskDialogResult.CommandLink1) return Result.Cancelled;

            try
            {
                if (!Updater.DownloadAndInstall(r))
                {
                    Common.Info("Update did not finish",
                        "The installer did not report success. Download ModelLite.zip and run Setup.bat from:\n" + Updater.ReleasesPage);
                    return Result.Failed;
                }
                Common.Info("Update installed",
                    "Version " + r.Ver + " is installed. Keep working - it loads the next time you open Revit.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("Update failed", ex.Message + "\n\nYou can download it manually from:\n" + Updater.ReleasesPage);
                return Result.Failed;
            }
        }

        static string Trim(string s, int n) { return s.Length <= n ? s : s.Substring(0, n) + " ..."; }
    }
}
