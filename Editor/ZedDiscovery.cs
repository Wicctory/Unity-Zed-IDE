using Unity.CodeEditor;
using System.Collections.Generic;
using System.Xml.XPath;
using System.Text;
using NiceIO;
using System;
using System.IO;

namespace UnityZed
{
    public class ZedDiscovery
    {
        public CodeEditor.Installation[] GetInstallations()
        {
            var results = new List<CodeEditor.Installation>();
            var seen = new HashSet<string>(
#if UNITY_EDITOR_WIN
                StringComparer.OrdinalIgnoreCase
#else
                StringComparer.Ordinal
#endif
            );

            var currentUser = Environment.UserName;
            if (string.IsNullOrWhiteSpace(currentUser))
                currentUser = NPath.HomeDirectory.FileName;
            var homeManagerProfile = new NPath("/etc/profiles/per-user").Combine(currentUser);

            var candidates = new (NPath path, TryGetVersion tryGetVersion)[] {

                // [MacOS]
                ("/Applications/Zed.app/Contents/MacOS/cli", TryGetVersionFromPlist),
                (NPath.HomeDirectory.Combine("Applications/Zed.app/Contents/MacOS/cli"), TryGetVersionFromPlist),
                ("/opt/homebrew/bin/zed", null),
                ("/usr/local/bin/zed", null),
                ("/usr/local/bin/zeditor", null),
                ("/usr/local/bin/zed-editor", null),

                // [Linux] (Flatpak)
                ("/var/lib/flatpak/app/dev.zed.Zed/current/active/files/bin/zed", null),
                ("/var/lib/flatpak/exports/bin/dev.zed.Zed", null),
                (NPath.HomeDirectory.Combine(".local/share/flatpak/exports/bin/dev.zed.Zed"), null),

                // [Linux] (Repo / package managers)
                ("/usr/bin/zeditor", null),
                ("/usr/bin/zed", null),
                ("/usr/bin/zed-editor", null),
                ("/usr/libexec/zed-editor", null),

                // [Linux] (NixOS)
                ("/run/current-system/sw/bin/zeditor", null),
                ("/run/current-system/sw/bin/zed", null),
                // [Linux] (NixOS HomeManager from Zed Flake)
                (homeManagerProfile.Combine("bin/zed"), null),
                // [Linux] (NixOS HomeManager from NixPkgs)
                (homeManagerProfile.Combine("bin/zeditor"), null),

                // [Linux] (Official Website / user install)
                (NPath.HomeDirectory.Combine(".local/bin/zed"), null),
                (NPath.HomeDirectory.Combine(".local/bin/zeditor"), null),
                (NPath.HomeDirectory.Combine(".local/bin/zed-editor"), null),

                // [Windows] (Official Website - CLI Local Install)
                (NPath.HomeDirectory.Combine("AppData/Local/Programs/Zed/bin/zed.exe"), null),
                // [Windows] (Official Website - CLI Global Install)
                (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zed/bin/zed.exe"), null),
                // [Windows] (Official Website - GUI Local Install)
                (NPath.HomeDirectory.Combine("AppData/Local/Programs/Zed/Zed.exe"), null),
                // [Windows] (Official Website - GUI Global Install)
                (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zed/Zed.exe"), null),
                // [Windows] (WinGet shim)
                (NPath.HomeDirectory.Combine("AppData/Local/Microsoft/WinGet/Links/zed.exe"), null),
                // [Windows] (Scoop shim)
                (NPath.HomeDirectory.Combine("scoop/shims/zed.exe"), null)
            };

            foreach (var candidate in candidates)
            {
                var candidatePath = candidate.path;
                var candidateTryGetVersion = candidate.tryGetVersion ?? TryGetVersionFallback;

                if (candidatePath.FileExists())
                {
                    var resolvedPath = candidatePath.MakeAbsolute().ToString(SlashMode.Native);
                    if (!seen.Add(resolvedPath))
                        continue;

                    var name = new StringBuilder("Zed");

                    if (candidateTryGetVersion(candidatePath, out var version))
                        name.Append($" [{version}]");

                    results.Add(new()
                    {
                        Name = name.ToString(),
                        Path = resolvedPath,
                    });
                }
            }

            return results.ToArray();
        }

        public bool TryGetInstallationForPath(string editorPath, out CodeEditor.Installation installation)
        {
            foreach (var installed in GetInstallations())
            {
                if (installed.Path == editorPath)
                {
                    installation = installed;
                    return true;
                }
            }

            // Unity allows selecting an executable manually. Do not reject a valid custom,
            // preview, portable, or future Zed install merely because it is not in our list.
            if (string.IsNullOrWhiteSpace(editorPath))
            {
                installation = default;
                return false;
            }

            try
            {
                var customPath = new NPath(editorPath);

                if (customPath.FileExists() && LooksLikeZedExecutable(customPath))
                {
                    installation = new()
                    {
                        Name = "Zed [Custom]",
                        Path = customPath.MakeAbsolute().ToString(SlashMode.Native),
                    };
                    return true;
                }
            }
            catch (ArgumentException)
            {
                // Invalid paths can be stored by older Unity preferences. Treat them as
                // unsupported rather than breaking the External Tools preferences UI.
            }

            installation = default;
            return false;
        }

        private static bool LooksLikeZedExecutable(NPath path)
        {
            var fileName = path.FileName;
            if (string.IsNullOrEmpty(fileName))
                return false;

            if (string.Equals(fileName, "zed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "zed.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "zeditor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "zeditor.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "zed-editor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "zed-editor.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "dev.zed.Zed", StringComparison.OrdinalIgnoreCase))
                return true;

            // macOS app bundle inner executables (e.g. Zed.app/Contents/MacOS/cli).
            if (string.Equals(fileName, "cli", StringComparison.OrdinalIgnoreCase))
            {
                var fullPath = path.MakeAbsolute().ToString(SlashMode.Native);
                return fullPath.IndexOf("Zed.app/Contents/MacOS/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       fullPath.IndexOf("Zed.app\\Contents\\MacOS\\", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            return false;
        }

        //
        // TryGetVersion implementations
        //
        private delegate bool TryGetVersion(NPath path, out string vertion);

        private static bool TryGetVersionFallback(NPath path, out string version)
        {
            version = null;
            return false;
        }

        private static bool TryGetVersionFromPlist(NPath path, out string version)
        {
            version = null;

            var plistPath = path.Combine("../../").Combine("Info.plist");
            if (plistPath.FileExists() == false)
                return false;

            var xPath = new XPathDocument(plistPath.ToString());
            var xNavigator = xPath.CreateNavigator().SelectSingleNode("/plist/dict/key[text()='CFBundleShortVersionString']/following-sibling::string[1]/text()");
            if (xNavigator == null)
                return false;

            version = xNavigator.Value;
            return true;
        }
    }
}
