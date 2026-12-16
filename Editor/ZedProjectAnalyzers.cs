using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NiceIO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace UnityZed
{
    public static class ZedProjectAnalyzers
    {
        private static readonly ILogger sLogger = ZedLogger.Create();

        private const string kInjectAnalyzersKey = "UnityZed.InjectUnityAnalyzers";
        private const string kBlockStart = "  <!-- UnityZed analyzers -->";
        private const string kBlockEnd = "  <!-- /UnityZed analyzers -->";

        public static bool InjectUnityAnalyzers
        {
            get => EditorPrefs.GetBool(kInjectAnalyzersKey, false);
            set => EditorPrefs.SetBool(kInjectAnalyzersKey, value);
        }

        public static void Sync()
        {
            try
            {
                var projectRoot = new NPath(Application.dataPath).Parent;
                var csprojFiles = projectRoot.Files("*.csproj");
                if (csprojFiles.Length == 0)
                    return;

                var inject = InjectUnityAnalyzers;
                var analyzers = inject ? GetAnalyzers(projectRoot) : Array.Empty<string>();
                if (inject && analyzers.Length == 0)
                    sLogger.Log("Zed analyzers: no Unity analyzer assemblies were discovered; removing any previously injected entries.");

                foreach (var csproj in csprojFiles)
                {
                    var original = csproj.ReadAllText();
                    var withoutBlock = RemoveBlock(original);
                    var updated = inject && analyzers.Length > 0
                        ? InsertBlock(withoutBlock, analyzers)
                        : withoutBlock;

                    if (updated == original)
                        continue;

                    csproj.WriteAllText(updated);
                    if (inject && analyzers.Length > 0)
                        sLogger.Log($"Zed analyzers: injected {analyzers.Length} analyzer(s) into '{csproj.FileName}'.");
                    else
                        sLogger.Log($"Zed analyzers: removed injected analyzer entries from '{csproj.FileName}'.");
                }
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed analyzers: failed to update generated projects: {e.Message}");
            }
        }

        public static string[] GetAnalyzers()
        {
            return GetAnalyzers(new NPath(Application.dataPath).Parent);
        }

        private static string[] GetAnalyzers(NPath projectRoot)
        {
            var results = new List<string>();
            var seen = new HashSet<string>(
#if UNITY_EDITOR_WIN
                StringComparer.OrdinalIgnoreCase
#else
                StringComparer.Ordinal
#endif
            );

            void Add(string path)
            {
                if (string.IsNullOrWhiteSpace(path))
                    return;

                try
                {
                    var candidate = new NPath(path);
                    if (candidate.IsRelative)
                        candidate = projectRoot.Combine(candidate);

                    candidate = candidate.MakeAbsolute();
                    if (!candidate.FileExists() || !candidate.FileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        return;

                    var normalized = candidate.ToString(SlashMode.Native);
                    if (seen.Add(normalized))
                        results.Add(normalized);
                }
                catch (ArgumentException)
                {
                }
            }

            try
            {
                foreach (var assembly in CompilationPipeline.GetAssemblies())
                {
                    var analyzerPaths = assembly.compilerOptions.RoslynAnalyzerDllPaths;
                    if (analyzerPaths == null)
                        continue;

                    foreach (var path in analyzerPaths)
                        Add(path);
                }
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed analyzers: failed to read Unity compilation analyzer paths: {e.Message}");
            }

            var contentsPath = EditorApplication.applicationContentsPath;
            if (!string.IsNullOrEmpty(contentsPath))
            {
                var contents = new NPath(contentsPath);
                Add(contents.Combine("Tools/BuildPipeline/Compilation/Unity.SourceGenerators/Unity.SourceGenerators.dll").ToString());
                Add(contents.Combine("Resources/Tools/BuildPipeline/Compilation/Unity.SourceGenerators/Unity.SourceGenerators.dll").ToString());
                Add(contents.Combine("Data/Tools/BuildPipeline/Compilation/Unity.SourceGenerators/Unity.SourceGenerators.dll").ToString());
            }

            foreach (var vstuDirectory in GetVstuExtensionDirectories())
            {
                try
                {
                    var path = vstuDirectory.ToString(SlashMode.Native);
                    foreach (var dll in Directory.GetFiles(path, "*Analyzers.dll", SearchOption.AllDirectories))
                        Add(dll);
                    foreach (var dll in Directory.GetFiles(path, "*SourceGenerators*.dll", SearchOption.AllDirectories))
                        Add(dll);
                }
                catch (Exception)
                {
                    // Extension directories can disappear or be unreadable while scanning.
                }
            }

            return results.ToArray();
        }

        private static IEnumerable<NPath> GetVstuExtensionDirectories()
        {
            var home = new NPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            var roots = new[]
            {
                home.Combine(".vscode/extensions"),
                home.Combine(".vscode-insiders/extensions"),
                home.Combine(".cursor/extensions"),
                home.Combine(".windsurf/extensions"),
            };

            foreach (var root in roots)
            {
                if (!root.DirectoryExists())
                    continue;

                string[] directories;
                try
                {
                    directories = Directory.GetDirectories(root.ToString(SlashMode.Native), "visualstudiotoolsforunity*", SearchOption.TopDirectoryOnly);
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (var directory in directories)
                    yield return new NPath(directory);
            }
        }

        private static string InsertBlock(string text, string[] analyzers)
        {
            var closeIndex = text.LastIndexOf("</Project>", StringComparison.OrdinalIgnoreCase);
            if (closeIndex < 0)
                return text;

            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var builder = new StringBuilder();
            builder.Append(kBlockStart).Append(newline);
            builder.Append("  <ItemGroup>").Append(newline);
            foreach (var analyzer in analyzers)
            {
                builder.Append("    <Analyzer Include=\"")
                    .Append(EscapeXml(analyzer))
                    .Append("\" />")
                    .Append(newline);
            }
            builder.Append("  </ItemGroup>").Append(newline);
            builder.Append(kBlockEnd).Append(newline);

            return text.Insert(closeIndex, builder.ToString());
        }

        private static string RemoveBlock(string text)
        {
            while (true)
            {
                var start = text.IndexOf(kBlockStart, StringComparison.Ordinal);
                if (start < 0)
                    return text;

                var endMarker = text.IndexOf(kBlockEnd, start, StringComparison.Ordinal);
                if (endMarker < 0)
                    return text;

                var removeEnd = endMarker + kBlockEnd.Length;
                if (removeEnd < text.Length && text[removeEnd] == '\r')
                    removeEnd++;
                if (removeEnd < text.Length && text[removeEnd] == '\n')
                    removeEnd++;

                text = text.Remove(start, removeEnd - start);
            }
        }

        private static string EscapeXml(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("\"", "&quot;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }
    }
}
