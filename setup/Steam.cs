using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Microsoft.Win32;

namespace DuperyCasebook
{
    internal static class Steam
    {
        private const string App = "3845070";
        private static readonly Regex Pairs = new Regex(
            @"(?m)^[ \t]*""([^""]+)""[ \t]+""((?:\\.|[^""\\\r\n])*)""",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

        private static void AddPath(List<string> paths, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            try
            {
                value = value.Trim().Trim('"').Replace('/', '\\');
                if (!Regex.IsMatch(value, @"^[a-zA-Z]:\\")) return;
                var path = Path.GetFullPath(value);
                if (path.Length > 3) path = path.TrimEnd('\\');
                if (Directory.Exists(path) && !paths.Exists(x => string.Equals(x,path,StringComparison.OrdinalIgnoreCase)))
                    paths.Add(path);
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is NotSupportedException) { }
        }

        private static string RegistryText(RegistryHive hive, RegistryView view, string key, string name)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive,view);
                using var location = root.OpenSubKey(key);
                return location?.GetValue(name) as string;
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException || e is IOException)
            { return null; }
        }

        private static Dictionary<string,string> ReadPairs(string path)
        {
            var values = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 4*1024*1024) return values;
                foreach (Match m in Pairs.Matches(File.ReadAllText(path)))
                    values[m.Groups[1].Value] = m.Groups[2].Value.Replace(@"\\", @"\");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is RegexMatchTimeoutException) { }
            return values;
        }

        private static void AddGame(List<string> games,string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (File.Exists(Path.Combine(path,"Dupery.exe")) &&
                    File.Exists(Path.Combine(path,"Dupery_Data","Managed","Assembly-CSharp.dll")))
                    AddPath(games,path);
            }
            catch (ArgumentException) { }
        }

        // Restrict discovery to Steam metadata and well-known directories.
        // An explicit Steam directory also makes isolated tests independent of the registry.
        internal static List<string> Find(string steamRoot = null)
        {
            var games = new List<string>();
            var roots = new List<string>();
            if (steamRoot != null) AddPath(roots,Path.GetFullPath(steamRoot));
            else
            {
                foreach (var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
                {
                    AddGame(games,RegistryText(RegistryHive.LocalMachine,view,
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App "+App,"InstallLocation"));
                    AddPath(roots,RegistryText(RegistryHive.CurrentUser,view,@"Software\Valve\Steam","SteamPath"));
                    AddPath(roots,RegistryText(RegistryHive.LocalMachine,view,@"SOFTWARE\Valve\Steam","InstallPath"));
                }
                AddGame(games,AppDomain.CurrentDomain.BaseDirectory);
                foreach (var key in new[]{"ProgramFiles(x86)","ProgramFiles","ProgramW6432"})
                {
                    string dir = Environment.GetEnvironmentVariable(key);
                    if (!string.IsNullOrEmpty(dir)) AddPath(roots,Path.Combine(dir,"Steam"));
                }
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Fixed) continue;
                    foreach (var dir in new[]{"Steam","SteamLibrary","Games\\Steam","Program\\Steam"})
                        AddPath(roots,Path.Combine(drive.Name,dir));
                }
            }
            var libraries = new List<string>(roots);
            foreach (var root in roots)
            foreach (var dir in new[]{"steamapps","config"})
            {
                // Multiple "path" entries have the same key. Read each here instead of using a dictionary.
                string file = Path.Combine(root,dir,"libraryfolders.vdf");
                try
                {
                    if (!File.Exists(file) || new FileInfo(file).Length > 4*1024*1024) continue;
                    foreach (Match m in Pairs.Matches(File.ReadAllText(file)))
                    {
                        string key = m.Groups[1].Value;
                        if (key.Equals("path",StringComparison.OrdinalIgnoreCase) || int.TryParse(key,out _))
                            AddPath(libraries,m.Groups[2].Value.Replace(@"\\",@"\"));
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is RegexMatchTimeoutException) { }
            }
            foreach (string library in libraries)
            {
                string apps = Path.Combine(library,"steamapps");
                var info = ReadPairs(Path.Combine(apps,"appmanifest_"+App+".acf"));
                if (info.TryGetValue("appid",out var id) && id==App && info.TryGetValue("installdir",out var folder) &&
                    folder.Length>0 && folder!="." && folder!=".." && folder.IndexOfAny(Path.GetInvalidFileNameChars())<0)
                    AddGame(games,Path.Combine(apps,"common",folder));
                AddGame(games,Path.Combine(apps,"common","Dupery"));
            }
            return games;
        }
    }
}
