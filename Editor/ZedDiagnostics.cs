using System;
using System.Diagnostics;
using Unity.CodeEditor;

namespace UnityZed
{
    public static class ZedDiagnostics
    {
        private static bool sDotnetChecked;
        private static bool sDotnetAvailable;
        private static string sDotnetStatus = "Checking .NET runtime...";

        private static bool sEditorChecked;
        private static bool sEditorFound;
        private static string sEditorStatus = "Checking Zed installation...";

        public static bool IsDotnet10RuntimeAvailable
        {
            get
            {
                EnsureDotnetChecked();
                return sDotnetAvailable;
            }
        }

        public static string DotnetRuntimeStatus
        {
            get
            {
                EnsureDotnetChecked();
                return sDotnetStatus;
            }
        }

        public static bool HasZedInstallation
        {
            get
            {
                EnsureEditorChecked();
                return sEditorFound;
            }
        }

        public static string ZedInstallationStatus
        {
            get
            {
                EnsureEditorChecked();
                return sEditorStatus;
            }
        }

        public static void Refresh()
        {
            sDotnetChecked = false;
            sEditorChecked = false;
        }

        private static void EnsureDotnetChecked()
        {
            if (sDotnetChecked)
                return;

            sDotnetChecked = true;
            sDotnetAvailable = false;
            sDotnetStatus = "No .NET 10+ runtime detected. Install .NET 10 from https://dotnet.microsoft.com/download/dotnet/10.0";

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = "--list-runtimes",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                using (var process = Process.Start(startInfo))
                {
                    if (process == null)
                        return;

                    var stdoutTask = process.StandardOutput.ReadToEndAsync();
                    var stderrTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(3000))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (Exception)
                        {
                        }

                        sDotnetStatus = "Timed out while running 'dotnet --list-runtimes'.";
                        return;
                    }

                    var output = stdoutTask.Result ?? string.Empty;
                    Version bestVersion = null;
                    string bestName = null;
                    foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var line = rawLine.Trim();
                        if (!line.StartsWith("Microsoft.NETCore.App ", StringComparison.Ordinal))
                            continue;

                        var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 2)
                            continue;

                        var versionText = parts[1];
                        var dash = versionText.IndexOf('-');
                        if (dash >= 0)
                            versionText = versionText.Substring(0, dash);

                        if (!Version.TryParse(versionText, out var version) || version.Major < 10)
                            continue;

                        if (bestVersion == null || version > bestVersion)
                        {
                            bestVersion = version;
                            bestName = parts[1];
                        }
                    }

                    if (bestVersion != null)
                    {
                        sDotnetAvailable = true;
                        sDotnetStatus = $"Microsoft.NETCore.App {bestName} detected.";
                    }
                }
            }
            catch (Exception e)
            {
                sDotnetStatus = $"Unable to run 'dotnet --list-runtimes': {e.Message}";
            }
        }

        private static void EnsureEditorChecked()
        {
            if (sEditorChecked)
                return;

            sEditorChecked = true;
            sEditorFound = false;

            try
            {
                var current = CodeEditor.CurrentEditorInstallation;
                if (!string.IsNullOrWhiteSpace(current))
                {
                    sEditorFound = current.IndexOf("zed", StringComparison.OrdinalIgnoreCase) >= 0;
                    sEditorStatus = $"External editor: {current}";
                    return;
                }
            }
            catch (Exception)
            {
            }

            try
            {
                var installations = new ZedDiscovery().GetInstallations();
                if (installations.Length > 0)
                {
                    sEditorFound = true;
                    sEditorStatus = $"Detected {installations[0].Name} at {installations[0].Path}";
                    return;
                }
            }
            catch (Exception e)
            {
                sEditorStatus = $"Unable to detect Zed installations: {e.Message}";
                return;
            }

            sEditorStatus = "No Zed installation detected. Set External Script Editor to Zed.";
        }
    }
}
