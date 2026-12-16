using System;
using System.Text;
using NiceIO;
using SimpleJSON;

namespace UnityZed
{
    public partial class ZedSettings
    {
        private const string kInjectUnityDebuggerKey = "UnityZed.InjectUnityDebugger";
        private const string kUnityDebuggerAdapter = "unity";
        private const string kUnityDebuggerLabel = "Attach to Unity Editor";
        private const string kUnityDebuggerRequest = "attach";
        private const string kUnityDebuggerProjectPath = "${ZED_WORKTREE_ROOT}";

        private const string kDefaultDebugSettings = @"[
    {
        ""label"": ""Attach to Unity Editor"",
        ""adapter"": ""unity"",
        ""request"": ""attach"",
        ""projectPath"": ""${ZED_WORKTREE_ROOT}""
    }
]";

        private const string kUnityDebuggerEntryJson = @"{
    ""label"": ""Attach to Unity Editor"",
    ""adapter"": ""unity"",
    ""request"": ""attach"",
    ""projectPath"": ""${ZED_WORKTREE_ROOT}""
}";

        public static bool InjectUnityDebugger
        {
            get => UnityEditor.EditorPrefs.GetBool(kInjectUnityDebuggerKey, false);
            set => UnityEditor.EditorPrefs.SetBool(kInjectUnityDebuggerKey, value);
        }

        public static bool IsUnityDebugExtensionInstalled()
            => IsZedExtensionInstalled("unity-debug") || IsZedExtensionInstalled("unity-debugger");

        public static bool IsZedExtensionInstalled(string extensionId)
        {
            if (string.IsNullOrEmpty(extensionId))
                return false;

            foreach (var path in GetZedExtensionDirectories())
            {
                if (path.Combine(extensionId).DirectoryExists())
                    return true;
            }
            return false;
        }

        private static NPath[] GetZedExtensionDirectories()
        {
            var home = new NPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
#if UNITY_EDITOR_WIN
            var localAppData = new NPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            return new[]
            {
                localAppData.Combine("Zed/extensions/installed"),
                localAppData.Combine("Zed Preview/extensions/installed"),
            };
#elif UNITY_EDITOR_OSX
            return new[]
            {
                home.Combine("Library/Application Support/Zed/extensions/installed"),
                home.Combine("Library/Application Support/Zed Preview/extensions/installed"),
            };
#else
            var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var dataHome = string.IsNullOrWhiteSpace(xdgDataHome)
                ? home.Combine(".local/share")
                : new NPath(xdgDataHome);
            return new[]
            {
                dataHome.Combine("zed/extensions/installed"),
            };
#endif
        }

        private void SyncUnityDebugger()
        {
            try
            {
                var debugPath = m_ProjectRoot.Combine(".zed/debug.json");

                if (InjectUnityDebugger)
                {
                    if (!IsUnityDebugExtensionInstalled())
                        sLogger.Log("Zed debugger: 'unity-debug' extension not found in Zed's extensions folder; creating .zed/debug.json anyway.");

                    if (!debugPath.FileExists())
                    {
                        var directory = debugPath.Parent;
                        if (!directory.DirectoryExists())
                            directory.CreateDirectory();

                        debugPath.WriteAllText(kDefaultDebugSettings);
                        sLogger.Log("Zed settings: created .zed/debug.json with Unity Editor attach configuration.");
                        return;
                    }

                    var text = debugPath.ReadAllText();
                    var json = ParseJsonc(text) as JSONArray;
                    if (json == null)
                    {
                        sLogger.Log("Zed settings: .zed/debug.json is not a JSON array; leaving it unchanged.");
                        return;
                    }

                    if (HasUnityDebuggerEntry(json))
                        return;

                    if (!TryAppendJsonArrayElement(text, kUnityDebuggerEntryJson, out var updated))
                    {
                        sLogger.Log("Zed settings: failed to add Unity Editor attach configuration to .zed/debug.json.");
                        return;
                    }

                    if (updated == text)
                        return;

                    debugPath.WriteAllText(updated);
                    sLogger.Log("Zed settings: added Unity Editor attach configuration to .zed/debug.json.");
                }
                else
                {
                    if (!debugPath.FileExists())
                        return;

                    var text = debugPath.ReadAllText();
                    if (!TryRemoveUnityDebuggerEntries(text, out var updated) || updated == text)
                        return;

                    debugPath.WriteAllText(updated);
                    sLogger.Log("Zed settings: removed generated Unity Editor attach configuration from .zed/debug.json.");
                }
            }
            catch (Exception e)
            {
                sLogger.Log($"Zed settings: failed to sync Unity debugger configuration: {e.Message}");
            }
        }

        private static bool HasUnityDebuggerEntry(JSONArray array)
        {
            for (int i = 0; i < array.Count; i++)
            {
                var entry = array[i];
                if (GetChild(entry, "adapter")?.Value == kUnityDebuggerAdapter)
                    return true;
            }
            return false;
        }

        private static bool IsOwnedUnityDebuggerEntry(JSONNode entry)
        {
            if (entry == null || !entry.IsObject)
                return false;

            return GetChild(entry, "label")?.Value == kUnityDebuggerLabel
                && GetChild(entry, "adapter")?.Value == kUnityDebuggerAdapter
                && GetChild(entry, "request")?.Value == kUnityDebuggerRequest
                && GetChild(entry, "projectPath")?.Value == kUnityDebuggerProjectPath;
        }

        private static bool TryGetRootArrayBounds(string text, out int openBracket, out int closeBracket)
        {
            openBracket = closeBracket = -1;
            int i = 0;
            SkipWhitespaceAndComments(text, ref i);
            if (i >= text.Length || text[i] != '[')
                return false;

            openBracket = i;
            int end = SkipValue(text, i);
            if (end <= i + 1)
                return false;

            closeBracket = end - 1;
            return text[closeBracket] == ']';
        }

        private static bool TryAppendJsonArrayElement(string text, string elementJson, out string result)
        {
            result = text;
            if (!TryGetRootArrayBounds(text, out var openBracket, out var closeBracket))
                return false;

            bool hasElements = false;
            bool hasTrailingComma = false;
            int lastValueEnd = -1;
            int i = openBracket + 1;
            while (i < closeBracket)
            {
                SkipWhitespaceAndComments(text, ref i);
                if (i >= closeBracket)
                    break;

                hasElements = true;
                lastValueEnd = SkipValue(text, i);
                if (lastValueEnd <= i)
                    return false;

                i = lastValueEnd;
                SkipWhitespaceAndComments(text, ref i);
                if (i < closeBracket && text[i] == ',')
                {
                    hasTrailingComma = true;
                    i++;
                    continue;
                }

                hasTrailingComma = false;
                break;
            }

            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            int lineStart = text.LastIndexOf('\n', Math.Max(0, closeBracket - 1)) + 1;
            bool bracketOnOwnLine = IsWhitespaceOnly(text, lineStart, closeBracket);
            string closingIndent = bracketOnOwnLine
                ? text.Substring(lineStart, closeBracket - lineStart)
                : GetLineIndent(text, openBracket);
            int closeInsertPos = bracketOnOwnLine ? lineStart : closeBracket;
            string elementIndent = hasElements
                ? GetFirstArrayElementIndent(text, openBracket, closingIndent)
                : closingIndent + "    ";
            string element = IndentMultiline(elementJson, elementIndent, newline);

            if (!hasElements)
            {
                if (IsWhitespaceOnly(text, openBracket + 1, closeBracket))
                    result = text.Substring(0, openBracket + 1) + newline + element + newline + closingIndent + text.Substring(closeBracket);
                else
                    result = text.Substring(0, closeInsertPos) + newline + element + newline + closingIndent + text.Substring(closeInsertPos);
                return true;
            }

            if (hasTrailingComma)
            {
                if (bracketOnOwnLine)
                    result = text.Substring(0, closeInsertPos) + element + newline + text.Substring(closeInsertPos);
                else
                    result = text.Substring(0, closeBracket) + newline + element + newline + closingIndent + text.Substring(closeBracket);
                return true;
            }

            if (bracketOnOwnLine)
            {
                var withElement = text.Insert(closeInsertPos, element + newline);
                result = withElement.Insert(lastValueEnd, ",");
            }
            else
            {
                var withElement = text.Insert(closeBracket, newline + element + newline + closingIndent);
                result = withElement.Insert(lastValueEnd, ",");
            }
            return true;
        }

        private static bool TryRemoveUnityDebuggerEntries(string text, out string result)
        {
            result = text;
            bool removed = false;
            while (true)
            {
                if (!TryGetRootArrayBounds(result, out var openBracket, out var closeBracket))
                    return removed;

                if (!TryFindUnityDebuggerEntryRange(result, openBracket, closeBracket, out var valueStart, out var valueEnd))
                    return removed;

                result = RemoveArrayElement(result, openBracket, valueStart, valueEnd);
                removed = true;
            }
        }

        private static bool TryFindUnityDebuggerEntryRange(string text, int openBracket, int closeBracket, out int valueStart, out int valueEnd)
        {
            valueStart = valueEnd = -1;
            int i = openBracket + 1;
            while (i < closeBracket)
            {
                SkipWhitespaceAndComments(text, ref i);
                if (i >= closeBracket)
                    return false;
                if (text[i] == ',')
                {
                    i++;
                    continue;
                }

                int currentStart = i;
                int currentEnd = SkipValue(text, i);
                if (currentEnd <= currentStart)
                    return false;

                JSONNode entry = null;
                try
                {
                    entry = ParseJsonc(text.Substring(currentStart, currentEnd - currentStart));
                }
                catch (Exception)
                {
                    // Ignore malformed entries; they are left untouched.
                }

                if (IsOwnedUnityDebuggerEntry(entry))
                {
                    valueStart = currentStart;
                    valueEnd = currentEnd;
                    return true;
                }

                i = currentEnd;
                SkipWhitespaceAndComments(text, ref i);
                if (i < closeBracket && text[i] == ',')
                    i++;
            }
            return false;
        }

        private static string RemoveArrayElement(string text, int openBracket, int valueStart, int valueEnd)
        {
            int removeStart = valueStart;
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
                int comma = FindLastTopLevelComma(text, openBracket, valueStart);
                if (comma >= 0)
                {
                    if (IsWhitespaceOnly(text, comma + 1, valueStart))
                        removeStart = comma;
                    else
                        removeCommaIndex = comma;
                }
            }

            var result = text.Remove(removeStart, removeEnd - removeStart);
            if (removeCommaIndex >= 0)
            {
                if (removeCommaIndex >= removeEnd)
                    removeCommaIndex -= removeEnd - removeStart;
                result = result.Remove(removeCommaIndex, 1);
            }
            return result;
        }

        private static string GetFirstArrayElementIndent(string text, int arrayStart, string fallback)
        {
            int i = arrayStart + 1;
            SkipWhitespaceAndComments(text, ref i);
            if (i >= text.Length || text[i] == ']')
                return fallback + "    ";

            int lineStart = text.LastIndexOf('\n', Math.Max(0, i - 1)) + 1;
            int p = lineStart;
            while (p < i && (text[p] == ' ' || text[p] == '\t'))
                p++;
            return p > lineStart ? text.Substring(lineStart, p - lineStart) : fallback + "    ";
        }

        private static string IndentMultiline(string value, string indent, string newline)
        {
            var lines = value.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder(value.Length + lines.Length * indent.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                    sb.Append(newline);
                sb.Append(indent);
                sb.Append(lines[i]);
            }
            return sb.ToString();
        }
    }
}
