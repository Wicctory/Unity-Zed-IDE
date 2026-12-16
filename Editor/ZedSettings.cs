using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using NiceIO;
using SimpleJSON;

namespace UnityZed
{
    public partial class ZedSettings
    {
        private static readonly ILogger sLogger = ZedLogger.Create();

        private const string kInjectSolutionPathKey = "UnityZed.InjectSolutionPath";
        private const string kInjectUnityMcpKey = "UnityZed.InjectUnityMcp";

        private static readonly string[] kSolutionPathKeys = { "lsp", "roslyn", "initialization_options", "solutionPath" };
        private static readonly string[] kUnityMcpEntryKeys = { "context_servers", "unity-mcp" };
        private static readonly string[] kUnityMcpCommandKeys = { "context_servers", "unity-mcp", "command" };
        private static readonly string[] kUnityMcpArgsKeys = { "context_servers", "unity-mcp", "args" };

        public static bool InjectSolutionPath
        {
            get => UnityEditor.EditorPrefs.GetBool(kInjectSolutionPathKey, true);
            set => UnityEditor.EditorPrefs.SetBool(kInjectSolutionPathKey, value);
        }

        public static bool InjectUnityMcp
        {
            get => UnityEditor.EditorPrefs.GetBool(kInjectUnityMcpKey, false);
            set => UnityEditor.EditorPrefs.SetBool(kInjectUnityMcpKey, value);
        }

        public static string UnityCliPath => FindUnityCliPath();

        public static bool IsUnityCliAvailable => !string.IsNullOrEmpty(FindUnityCliPath());

        public static bool IsUnityPipelinePackageInstalled()
        {
            try
            {
                var projectRoot = new NPath(UnityEngine.Application.dataPath).Parent;
                if (projectRoot.Combine("Packages/com.unity.pipeline").DirectoryExists())
                    return true;

                var manifest = projectRoot.Combine("Packages/manifest.json");
                if (!manifest.FileExists())
                    return false;

                var json = ParseJsonc(manifest.ReadAllText());
                var dependencies = GetChild(json, "dependencies");
                return dependencies != null && dependencies.IsObject && dependencies.HasKey("com.unity.pipeline");
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string FindUnityCliPath()
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (var directory in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(directory))
                        continue;

                    try
                    {
                        var trimmed = directory.Trim().Trim('"');
#if UNITY_EDITOR_WIN
                        var candidate = new NPath(trimmed).Combine("unity.exe");
#else
                        var candidate = new NPath(trimmed).Combine("unity");
#endif
                        if (candidate.FileExists())
                            return candidate.MakeAbsolute().ToString(SlashMode.Native);
                    }
                    catch (ArgumentException)
                    {
                    }
                }
            }

            var home = new NPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            var candidates = new List<NPath>();
#if UNITY_EDITOR_WIN
            var localAppData = new NPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            candidates.Add(localAppData.Combine("Unity/bin/unity.exe"));
            candidates.Add(localAppData.Combine("Programs/Unity/bin/unity.exe"));
            candidates.Add(home.Combine(".local/bin/unity.exe"));
#elif UNITY_EDITOR_OSX
            candidates.Add(home.Combine(".local/bin/unity"));
            candidates.Add("/opt/homebrew/bin/unity");
            candidates.Add("/usr/local/bin/unity");
#else
            candidates.Add(home.Combine(".local/bin/unity"));
            candidates.Add("/usr/local/bin/unity");
            candidates.Add("/usr/bin/unity");
#endif
            foreach (var candidate in candidates)
            {
                try
                {
                    if (candidate.FileExists())
                        return candidate.MakeAbsolute().ToString(SlashMode.Native);
                }
                catch (ArgumentException)
                {
                }
            }

            return null;
        }


        // Global Zed settings file — this is where context_servers must live for the AI agent to pick them up.
        // Project-level .zed/settings.json is only for editor config (LSP, themes, etc.).
        private static NPath GetGlobalZedSettingsPath()
        {
#if UNITY_EDITOR_WIN
            return new NPath(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData))
                .Combine("Zed/settings.json");
#else
            return new NPath(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile))
                .Combine(".config/zed/settings.json");
#endif
        }

        private readonly NPath m_SettingsPath;
        private readonly NPath m_ProjectRoot;

        public ZedSettings()
        {
            m_ProjectRoot = new NPath(UnityEngine.Application.dataPath).Parent;
            m_SettingsPath = m_ProjectRoot.Combine(".zed/settings.json");
        }

        public void Sync()
        {
            try
            {
                EnsureSettingsFile();
                SyncSolutionPath();
                SyncUnityMcp();
                SyncUnityDebugger();
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed settings sync failed: {e.Message}");
            }
        }

        private void EnsureSettingsFile()
        {
            if (m_SettingsPath.FileExists())
                return;

            sLogger.Log("Zed settings file not found, creating default settings file.");
            var directory = m_SettingsPath.Parent;
            if (!directory.DirectoryExists())
                directory.CreateDirectory();

            m_SettingsPath.WriteAllText(kDefaultSettings);
        }

        private void SyncUnityMcp()
        {
            try
            {
                var globalSettingsPath = GetGlobalZedSettingsPath();
                if (!globalSettingsPath.FileExists())
                {
                    sLogger.Log($"Global Zed settings not found at '{globalSettingsPath}'. Is Zed installed?");
                    return;
                }

                var text = globalSettingsPath.ReadAllText();
                var json = ParseJsonc(text);
                var entry = GetChild(GetChild(json, "context_servers"), "unity-mcp");

                if (InjectUnityMcp)
                {
                    var unityCliPath = FindUnityCliPath();
                    if (string.IsNullOrEmpty(unityCliPath))
                    {
                        sLogger.Log("Unity CLI ('unity') was not found on PATH or in standard install locations. Install the Unity CLI, then run 'unity pipeline install' in your Unity 6+ project. The deprecated MCP relay from com.unity.ai.assistant is no longer used.");
                        return;
                    }

                    var currentCommand = GetChild(entry, "command")?.Value;
                    if (IsUnityCliCommand(currentCommand) && HasArg(entry, "mcp"))
                        return;

                    var updated = text;
                    if (!TrySetJsonPath(updated, kUnityMcpCommandKeys, QuoteJsonString(unityCliPath), out var next))
                    {
                        sLogger.Log("Zed settings: failed to update Unity MCP server command in global settings.");
                        return;
                    }
                    updated = next;

                    if (!TrySetJsonPath(updated, kUnityMcpArgsKeys, "[\"--no-banner\", \"mcp\", \"--tool-groups\"]", out next))
                    {
                        sLogger.Log("Zed settings: failed to update Unity MCP server args in global settings.");
                        return;
                    }
                    updated = next;

                    if (updated == text)
                        return;

                    globalSettingsPath.WriteAllText(updated);
                    sLogger.Log($"Zed settings: Unity MCP server configured in global settings (Unity CLI: '{unityCliPath}').");
                }
                else
                {
                    if (entry == null)
                        return;

                    if (!IsUnityMcpEntryOwnedByUs(entry))
                    {
                        sLogger.Log("Zed settings: existing 'context_servers.unity-mcp' entry appears user-managed; leaving it untouched.");
                        return;
                    }

                    if (!TryRemoveJsonPath(text, kUnityMcpEntryKeys, out var updated) || updated == text)
                        return;

                    globalSettingsPath.WriteAllText(updated);
                    sLogger.Log("Zed settings: Unity MCP server entry removed from global settings.");
                }
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed settings: failed to sync Unity MCP global settings: {e.Message}");
            }
        }

        private static bool HasArg(JSONNode entry, string value)
        {
            var args = GetChild(entry, "args");
            if (args == null || !args.IsArray)
                return false;

            for (int i = 0; i < args.Count; i++)
            {
                if (args[i]?.Value == value)
                    return true;
            }
            return false;
        }

        private static bool IsUnityMcpEntryOwnedByUs(JSONNode entry)
        {
            if (entry == null || !entry.IsObject)
                return false;

            var command = GetChild(entry, "command")?.Value;
            if (IsUnityRelayCommand(command) && HasArg(entry, "--mcp"))
                return true;

            return IsUnityCliCommand(command) && HasArg(entry, "mcp") && HasArg(entry, "--no-banner");
        }

        private static bool IsUnityCliCommand(string command)
        {
            if (string.IsNullOrEmpty(command))
                return false;

            var normalized = command.Replace('\\', '/');
            var slash = normalized.LastIndexOf('/');
            var fileName = slash >= 0 ? normalized.Substring(slash + 1) : normalized;
            return string.Equals(fileName, "unity", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "unity.exe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsUnityRelayCommand(string command)
        {
            if (string.IsNullOrEmpty(command))
                return false;

            var normalized = command.Replace('\\', '/');
            if (normalized.IndexOf(".unity/relay", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            var slash = normalized.LastIndexOf('/');
            var fileName = slash >= 0 ? normalized.Substring(slash + 1) : normalized;
            return string.Equals(fileName, "relay_win.exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "relay_linux", StringComparison.OrdinalIgnoreCase)
                || fileName.StartsWith("relay_mac_", StringComparison.OrdinalIgnoreCase);
        }

        private void SyncSolutionPath()
        {
            try
            {
                if (!m_SettingsPath.FileExists())
                    return;

                var text = m_SettingsPath.ReadAllText();
                var json = ParseJsonc(text);
                var initializationOptions = GetChild(GetChild(GetChild(json, "lsp"), "roslyn"), "initialization_options");
                var solutionPathNode = GetChild(initializationOptions, "solutionPath");

                if (InjectSolutionPath)
                {
                    var solution = SelectSolutionFile();
                    if (solution == null)
                        return;

                    var slnName = solution.FileName;
                    if (solutionPathNode?.Value == slnName)
                        return;

                    if (!TrySetJsonPath(text, kSolutionPathKeys, QuoteJsonString(slnName), out var updated))
                    {
                        sLogger.Log("Zed settings: failed to update solutionPath in .zed/settings.json.");
                        return;
                    }

                    if (updated == text)
                        return;

                    m_SettingsPath.WriteAllText(updated);
                    sLogger.Log($"Zed settings: solutionPath set to '{slnName}'.");
                }
                else
                {
                    if (solutionPathNode == null)
                        return;

                    if (!TryRemoveJsonPath(text, kSolutionPathKeys, out var updated) || updated == text)
                        return;

                    m_SettingsPath.WriteAllText(updated);
                    sLogger.Log("Zed settings: solutionPath removed from .zed/settings.json.");
                }
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed settings: failed to sync solutionPath: {e.Message}");
            }
        }

        private NPath SelectSolutionFile()
        {
            var candidates = new List<NPath>(m_ProjectRoot.Files("*.sln"));
            candidates.AddRange(m_ProjectRoot.Files("*.slnx"));
            if (candidates.Count == 0)
                return null;

            var projectName = m_ProjectRoot.FileName;
            NPath best = null;
            var bestIsExact = false;
            var bestWriteTime = DateTime.MinValue;
            foreach (var candidate in candidates)
            {
                var isExact = string.Equals(
                    Path.GetFileNameWithoutExtension(candidate.FileName),
                    projectName,
                    StringComparison.OrdinalIgnoreCase);

                DateTime writeTime;
                try
                {
                    writeTime = candidate.GetLastWriteTimeUtc();
                }
                catch
                {
                    writeTime = DateTime.MinValue;
                }

                var better = best == null
                    || (isExact && !bestIsExact)
                    || (isExact == bestIsExact && (writeTime > bestWriteTime
                        || (writeTime == bestWriteTime && string.CompareOrdinal(candidate.FileName, best.FileName) < 0)));
                if (!better)
                    continue;

                best = candidate;
                bestIsExact = isExact;
                bestWriteTime = writeTime;
            }
            return best;
        }

        private static JSONNode GetChild(JSONNode node, string key)
        {
            if (node == null || !node.IsObject || !node.HasKey(key))
                return null;
            return node[key];
        }

        private static JSONNode ParseJsonc(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new JSONObject();
            return JSON.Parse(StripTrailingCommas(StripComments(text))) ?? new JSONObject();
        }

        private static string StripComments(string text)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    int end = SkipString(text, i);
                    sb.Append(text, i, end - i);
                    i = end;
                    continue;
                }

                if (c == '/' && i + 1 < text.Length && (text[i + 1] == '/' || text[i + 1] == '*'))
                {
                    TrySkipComment(text, ref i);
                    sb.Append(' ');
                    continue;
                }

                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static string StripTrailingCommas(string text)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    int end = SkipString(text, i);
                    sb.Append(text, i, end - i);
                    i = end;
                    continue;
                }

                if (c == ',')
                {
                    int next = i + 1;
                    SkipWhitespaceAndComments(text, ref next);
                    if (next < text.Length && (text[next] == '}' || text[next] == ']'))
                    {
                        i++;
                        continue;
                    }
                }

                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static void SkipWhitespaceAndComments(string text, ref int i)
        {
            while (i < text.Length)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    i++;
                    continue;
                }

                if (!TrySkipComment(text, ref i))
                    break;
            }
        }

        private static bool TrySkipComment(string text, ref int i)
        {
            if (i + 1 >= text.Length || text[i] != '/')
                return false;

            if (text[i + 1] == '/')
            {
                i += 2;
                while (i < text.Length && text[i] != '\n' && text[i] != '\r')
                    i++;
                return true;
            }

            if (text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                    i++;
                i = Math.Min(text.Length, i + 2);
                return true;
            }

            return false;
        }

        private static int SkipString(string text, int i)
        {
            i++;
            while (i < text.Length)
            {
                if (text[i] == '\\')
                {
                    i += 2;
                    continue;
                }

                if (text[i] == '"')
                    return i + 1;
                i++;
            }
            return text.Length;
        }

        private static int SkipValue(string text, int i)
        {
            SkipWhitespaceAndComments(text, ref i);
            if (i >= text.Length)
                return i;

            if (text[i] == '"')
                return SkipString(text, i);

            if (text[i] == '{' || text[i] == '[')
            {
                int depth = 0;
                while (i < text.Length)
                {
                    char c = text[i];
                    if (c == '"')
                    {
                        i = SkipString(text, i);
                        continue;
                    }

                    if (TrySkipComment(text, ref i))
                        continue;

                    if (c == '{' || c == '[')
                        depth++;
                    else if (c == '}' || c == ']')
                    {
                        depth--;
                        i++;
                        if (depth == 0)
                            return i;
                        continue;
                    }
                    i++;
                }
                return i;
            }

            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == ',' || c == '}' || c == ']')
                    break;
                if (c == '/' && i + 1 < text.Length && (text[i + 1] == '/' || text[i + 1] == '*'))
                    break;
                i++;
            }
            return i;
        }

        private static bool FindRootObject(string text, out int start, out int end)
        {
            start = end = -1;
            int i = 0;
            SkipWhitespaceAndComments(text, ref i);
            if (i >= text.Length || text[i] != '{')
                return false;
            start = i;
            end = SkipValue(text, i);
            return end > start;
        }

        private static bool FindMember(string text, int objStart, string key, out int keyStart, out int valueStart, out int valueEnd)
        {
            keyStart = valueStart = valueEnd = -1;
            int i = objStart + 1;
            while (i < text.Length)
            {
                SkipWhitespaceAndComments(text, ref i);
                if (i >= text.Length || text[i] == '}')
                    return false;
                if (text[i] != '"')
                    return false;

                int currentKeyStart = i;
                int keyEnd = SkipString(text, i);
                string memberName = DecodeJsonString(text.Substring(currentKeyStart, keyEnd - currentKeyStart));
                i = keyEnd;
                SkipWhitespaceAndComments(text, ref i);
                if (i >= text.Length || text[i] != ':')
                    return false;
                i++;
                SkipWhitespaceAndComments(text, ref i);

                int currentValueStart = i;
                int currentValueEnd = SkipValue(text, i);
                if (memberName == key)
                {
                    keyStart = currentKeyStart;
                    valueStart = currentValueStart;
                    valueEnd = currentValueEnd;
                    return true;
                }

                i = currentValueEnd;
                SkipWhitespaceAndComments(text, ref i);
                if (i < text.Length && text[i] == ',')
                {
                    i++;
                    continue;
                }
                return false;
            }
            return false;
        }

        private static string DecodeJsonString(string raw)
        {
            if (raw.IndexOf('\\') < 0 || raw.Length < 2)
                return raw.Length >= 2 ? raw.Substring(1, raw.Length - 2) : raw;

            var sb = new StringBuilder(raw.Length - 2);
            for (int i = 1; i < raw.Length - 1; i++)
            {
                char c = raw[i];
                if (c != '\\' || i + 1 >= raw.Length - 1)
                {
                    sb.Append(c);
                    continue;
                }

                c = raw[++i];
                switch (c)
                {
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 < raw.Length - 1 && int.TryParse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string QuoteJsonString(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static int FindLastTopLevelComma(string text, int objStart, int limit)
        {
            int depth = 0;
            int last = -1;
            int i = objStart + 1;
            while (i < limit)
            {
                char c = text[i];
                if (c == '"')
                {
                    i = SkipString(text, i);
                    continue;
                }

                if (TrySkipComment(text, ref i))
                    continue;

                if (c == '{' || c == '[')
                    depth++;
                else if (c == '}' || c == ']')
                    depth--;
                else if (c == ',' && depth == 0)
                    last = i;
                i++;
            }
            return last;
        }

        private static bool TrySetJsonPath(string text, string[] path, string valueJson, out string result)
        {
            result = text;
            for (int depth = 0; depth < path.Length; depth++)
            {
                if (!FindRootObject(result, out var rootStart, out _))
                    return false;

                int objStart = rootStart;
                for (int i = 0; i < depth; i++)
                {
                    if (!FindMember(result, objStart, path[i], out _, out var parentValueStart, out _))
                        return false;
                    if (result[parentValueStart] != '{')
                        return false;
                    objStart = parentValueStart;
                }

                bool isLeaf = depth == path.Length - 1;
                if (FindMember(result, objStart, path[depth], out _, out var valueStart, out var valueEnd))
                {
                    if (isLeaf)
                    {
                        if (valueEnd - valueStart == valueJson.Length
                            && string.CompareOrdinal(result, valueStart, valueJson, 0, valueJson.Length) == 0)
                            return true;

                        result = result.Remove(valueStart, valueEnd - valueStart).Insert(valueStart, valueJson);
                        return true;
                    }

                    if (result[valueStart] == '{')
                        continue;

                    result = result.Remove(valueStart, valueEnd - valueStart).Insert(valueStart, "{}");
                }
                else
                {
                    if (isLeaf)
                    {
                        result = InsertMember(result, objStart, path[depth], valueJson);
                        return true;
                    }

                    result = InsertMember(result, objStart, path[depth], "{}");
                }
            }
            return false;
        }

        private static bool TryRemoveJsonPath(string text, string[] path, out string result)
        {
            result = text;
            if (!FindRootObject(text, out var rootStart, out _))
                return false;

            int objStart = rootStart;
            for (int i = 0; i < path.Length - 1; i++)
            {
                if (!FindMember(text, objStart, path[i], out _, out var parentStart, out _))
                    return true;
                if (text[parentStart] != '{')
                    return true;
                objStart = parentStart;
            }

            if (!FindMember(text, objStart, path[path.Length - 1], out var keyStart, out _, out var valueEnd))
                return true;

            int removeStart = keyStart;
            int removeEnd = valueEnd;
            int removeCommaIndex = -1;
            int after = valueEnd;
            SkipWhitespaceAndComments(text, ref after);
            if (after < text.Length && text[after] == ',')
            {
                if (IsWhitespaceOnly(text, valueEnd, after))
                {
                    removeEnd = after + 1;
                    while (removeEnd < text.Length && char.IsWhiteSpace(text[removeEnd]))
                        removeEnd++;
                }
                else
                {
                    removeCommaIndex = after;
                }
            }
            else
            {
                int comma = FindLastTopLevelComma(text, objStart, keyStart);
                if (comma >= 0)
                {
                    if (IsWhitespaceOnly(text, comma + 1, keyStart))
                        removeStart = comma;
                    else
                        removeCommaIndex = comma;
                }
            }

            result = text.Remove(removeStart, removeEnd - removeStart);
            if (removeCommaIndex >= 0)
            {
                if (removeCommaIndex >= removeEnd)
                    removeCommaIndex -= removeEnd - removeStart;
                result = result.Remove(removeCommaIndex, 1);
            }
            return true;
        }

        private static string InsertMember(string text, int objStart, string key, string valueJson)
        {
            int objEnd = SkipValue(text, objStart) - 1;
            ScanObjectLastMember(text, objStart, out var hasMembers, out var lastValueEnd, out var hasTrailingComma);

            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            int lineStart = text.LastIndexOf('\n', Math.Max(0, objEnd - 1)) + 1;
            bool braceOnOwnLine = IsWhitespaceOnly(text, lineStart, objEnd);
            string closingIndent = braceOnOwnLine
                ? text.Substring(lineStart, objEnd - lineStart)
                : GetLineIndent(text, objStart);
            int closeInsertPos = braceOnOwnLine ? lineStart : objEnd;

            string memberIndent = hasMembers
                ? GetFirstMemberIndent(text, objStart, closingIndent)
                : closingIndent + "    ";
            string member = memberIndent + QuoteJsonString(key) + ": " + valueJson;

            if (!hasMembers)
            {
                if (IsWhitespaceOnly(text, objStart + 1, objEnd))
                    return text.Substring(0, objStart + 1) + newline + member + newline + closingIndent + text.Substring(objEnd);
                return text.Substring(0, closeInsertPos) + newline + member + newline + closingIndent + text.Substring(closeInsertPos);
            }

            if (hasTrailingComma)
            {
                if (braceOnOwnLine)
                    return text.Substring(0, closeInsertPos) + member + newline + text.Substring(closeInsertPos);
                return text.Substring(0, objEnd) + newline + member + newline + closingIndent + text.Substring(objEnd);
            }

            if (braceOnOwnLine)
            {
                var withMember = text.Insert(closeInsertPos, member + newline);
                return withMember.Insert(lastValueEnd, ",");
            }

            var inlineWithMember = text.Insert(objEnd, newline + member + newline + closingIndent);
            return inlineWithMember.Insert(lastValueEnd, ",");
        }

        private static void ScanObjectLastMember(string text, int objStart, out bool hasMembers, out int lastValueEnd, out bool hasTrailingComma)
        {
            hasMembers = false;
            lastValueEnd = -1;
            hasTrailingComma = false;
            int i = objStart + 1;
            while (i < text.Length)
            {
                SkipWhitespaceAndComments(text, ref i);
                if (i >= text.Length || text[i] == '}')
                    break;
                if (text[i] != '"')
                    break;

                hasMembers = true;
                i = SkipString(text, i);
                SkipWhitespaceAndComments(text, ref i);
                if (i >= text.Length || text[i] != ':')
                    break;
                i++;
                SkipWhitespaceAndComments(text, ref i);
                lastValueEnd = SkipValue(text, i);
                i = lastValueEnd;
                SkipWhitespaceAndComments(text, ref i);
                if (i < text.Length && text[i] == ',')
                {
                    hasTrailingComma = true;
                    i++;
                    continue;
                }
                hasTrailingComma = false;
                break;
            }
        }

        private static bool IsWhitespaceOnly(string text, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                    return false;
            }
            return true;
        }

        private static string GetLineIndent(string text, int index)
        {
            int lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
            int p = lineStart;
            while (p < index && (text[p] == ' ' || text[p] == '\t'))
                p++;
            return text.Substring(lineStart, p - lineStart);
        }

        private static string GetFirstMemberIndent(string text, int objStart, string fallback)
        {
            int i = objStart + 1;
            SkipWhitespaceAndComments(text, ref i);
            if (i >= text.Length || text[i] == '}')
                return fallback + "    ";

            int lineStart = text.LastIndexOf('\n', Math.Max(0, i - 1)) + 1;
            int p = lineStart;
            while (p < i && (text[p] == ' ' || text[p] == '\t'))
                p++;
            return p > lineStart ? text.Substring(lineStart, p - lineStart) : fallback + "    ";
        }

        private const string kDefaultSettings = @"{
            ""file_scan_exclusions"": [
                ""**/.*"",
                ""**/*~"",

                ""*.csproj"",
                ""*.sln"",
                ""*.slnx"",
                ""*.slnf"",

                ""**/*.meta"",
                ""**/*.booproj"",
                ""**/*.pibd"",
                ""**/*.suo"",
                ""**/*.user"",
                ""**/*.userprefs"",
                ""**/*.unityproj"",
                ""**/*.dll"",
                ""**/*.exe"",
                ""**/*.pdf"",
                ""**/*.mid"",
                ""**/*.midi"",
                ""**/*.wav"",
                ""**/*.gif"",
                ""**/*.ico"",
                ""**/*.jpg"",
                ""**/*.jpeg"",
                ""**/*.png"",
                ""**/*.psd"",
                ""**/*.tga"",
                ""**/*.tif"",
                ""**/*.tiff"",
                ""**/*.3ds"",
                ""**/*.3DS"",
                ""**/*.fbx"",
                ""**/*.FBX"",
                ""**/*.lxo"",
                ""**/*.LXO"",
                ""**/*.ma"",
                ""**/*.MA"",
                ""**/*.obj"",
                ""**/*.OBJ"",
                ""**/*.asset"",
                ""**/*.cubemap"",
                ""**/*.flare"",
                ""**/*.mat"",
                ""**/*.prefab"",
                ""**/*.unity"",

                ""**/.idea/"",
                ""**/.vs/"",
                ""**/bin/"",
                ""**/obj/"",
                ""build/"",
                ""Build/"",
                ""library/"",
                ""Library/"",
                ""Packages/"",
                ""ProjectSettings/"",
                ""UserSettings/"",
                ""temp/"",
                ""Temp/"",
                ""logs/"",
                ""Logs/"",
            ]
        }";
    }
}
