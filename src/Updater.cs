// Finds a newer release on GitHub, downloads its installer and starts it. The installer
// closes this copy, replaces it and opens the new one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace SoldDeviceMarker
{
    public class Updater
    {
        private const string Repository = "windowsxpchan/rowlight";
        private readonly string _folder;
        private readonly Settings _settings;

        // Changed only by the tests.
        public string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
        public string DownloadPrefix = "https://github.com/" + Repository + "/releases/download/";
        public string FileName = "RowlightSetup.exe";
        public Version Current = Assembly.GetExecutingAssembly().GetName().Version;

        public Updater(string dataDir, Settings settings)
        {
            _folder = Path.Combine(dataDir, "Update");
            _settings = settings;
        }

        /// <summary>Only an installed copy updates itself, unless AutoUpdate=no is in the settings file.</summary>
        public bool Enabled
        {
            get
            {
                return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Uninstall.exe"))
                    && !string.Equals(_settings.Get("AutoUpdate"), "no", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>Downloads the installer of a newer release and returns its path, or null if there is none.</summary>
        /// <param name="retry">Also try a version that was already tried today.</param>
        public string Download(bool retry)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient())
            {
                web.Headers[HttpRequestHeader.UserAgent] = "Rowlight"; // GitHub requires one
                var release = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(web.DownloadString(LatestUrl));
                Version version;
                if (!Version.TryParse(((string)release["tag_name"]).TrimStart('v'), out version) || !IsNewer(version)) return null;
                // An update that fails to install must not restart the app over and over.
                if (!retry && _settings.Get("UpdateTried") == Attempt(version)) return null;

                var asset = ((IEnumerable)release["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (string)a["name"] == FileName);
                if (asset == null) return null;
                string url = (string)asset["browser_download_url"], digest = asset.ContainsKey("digest") ? asset["digest"] as string : null;
                if (!url.StartsWith(DownloadPrefix, StringComparison.Ordinal)) throw new InvalidDataException("the download is not from this app's releases.");
                if (digest == null || !digest.StartsWith("sha256:")) throw new InvalidDataException("the release has no checksum.");

                Directory.CreateDirectory(_folder);
                string file = Path.Combine(_folder, FileName);
                web.Headers[HttpRequestHeader.UserAgent] = "Rowlight"; // cleared by the first request
                web.DownloadFile(url, file);
                string problem = !string.Equals(Sha256(file), digest.Substring(7), StringComparison.OrdinalIgnoreCase) ? "the download doesn't match its checksum."
                    : !IsNewer(AssemblyName.GetAssemblyName(file).Version) ? "the release contains an older version." : null;
                if (problem != null)
                {
                    File.Delete(file);
                    throw new InvalidDataException(problem);
                }
                _settings.Set("UpdateTried", Attempt(version));
                return file;
            }
        }

        public static void Install(string file)
        {
            Process.Start(new ProcessStartInfo(file, "--update") { UseShellExecute = false });
        }

        /// <summary>True once, when the app first starts after updating itself.</summary>
        public bool JustUpdated()
        {
            string tried = _settings.Get("UpdateTried");
            if (tried == null || tried.Split(' ')[0] != Current.ToString(3)) return false;
            _settings.Set("UpdateTried", "");
            try { Directory.Delete(_folder, true); }
            catch (IOException) { } // the installer may still be closing; the next update replaces it
            catch (UnauthorizedAccessException) { }
            return true;
        }

        private bool IsNewer(Version v) { return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) > new Version(Current.Major, Current.Minor, Current.Build); }

        private static string Attempt(Version v) { return v.ToString(3) + " " + DateTime.Now.ToString("yyyy-MM-dd"); }

        private static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
            using (Stream s = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "");
        }
    }
}
