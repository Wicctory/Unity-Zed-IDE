using System;
using System.Collections.Generic;
using System.Text;
using NiceIO;
using Unity.CodeEditor;
using UnityEngine;

namespace UnityZed
{
    public class ZedProcess
    {
        private static readonly ILogger sLogger = ZedLogger.Create();

        private readonly NPath m_ExecPath;
        private readonly NPath m_ProjectPath;

        public ZedProcess(string execPath)
        {
            m_ExecPath = execPath;
            m_ProjectPath = new NPath(Application.dataPath).Parent;
        }

        public bool OpenProject(string filePath = "", int line = -1, int column = -1)
        {
            sLogger.Log("OpenProject");

            // Always pass the project folder first so Zed uses it as the workspace root.
            // Normalize both paths to native slashes — mixing styles (e.g. C:\project vs
            // C:/Assets/Script.cs) causes Zed on Windows to treat them as unrelated paths
            // and open two separate workspace roots instead of one.
            var args = new List<string>(2);
            args.Add(m_ProjectPath.ToString(SlashMode.Native));

            if (!string.IsNullOrEmpty(filePath))
            {
                var target = new StringBuilder(new NPath(filePath).ToString(SlashMode.Native));

                if (line >= 0)
                {
                    target.Append(':');
                    target.Append(line);

                    if (column >= 0)
                    {
                        target.Append(':');
                        target.Append(column);
                    }
                }

                args.Add(target.ToString());
            }

            var execPath = m_ExecPath.ToString(SlashMode.Native);

#if UNITY_EDITOR_WIN
            // On Windows, CodeEditor.OSOpenFile shows a console window for CLI executables.
            // Use Process.Start directly with CreateNoWindow to suppress it.
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = execPath,
                Arguments = JoinArguments(args, windowsQuoting: true),
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            try
            {
                System.Diagnostics.Process.Start(startInfo);
                return true;
            }
            catch (Exception ex)
            {
                sLogger.Log($"Failed to start Zed process at '{execPath}': {ex}");
                return false;
            }
#else
            var arguments = JoinArguments(args, windowsQuoting: false);

            try
            {
                var opened = CodeEditor.OSOpenFile(execPath, arguments);
                if (!opened)
                {
                    sLogger.Log($"Failed to open Zed at '{execPath}' with arguments: {arguments}");
                }
                return opened;
            }
            catch (Exception ex)
            {
                sLogger.Log($"Failed to open Zed at '{execPath}': {ex}");
                return false;
            }
#endif
        }

        private static string JoinArguments(List<string> arguments, bool windowsQuoting)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < arguments.Count; i++)
            {
                if (i > 0)
                    sb.Append(' ');

                var arg = arguments[i];
                if (windowsQuoting)
                    sb.Append(EscapeWindowsArgument(arg));
                else
                    sb.Append('"').Append(arg).Append('"');
            }
            return sb.ToString();
        }

        // Implements the quoting rules understood by the Windows C runtime
        // (CommandLineToArgvW) so paths containing spaces, quotes, or trailing
        // backslashes are passed through as a single argument.
        private static string EscapeWindowsArgument(string arg)
        {
            if (string.IsNullOrEmpty(arg))
                return "\"\"";

            var needsQuotes = false;
            foreach (var c in arg)
            {
                if (char.IsWhiteSpace(c) || c == '"')
                {
                    needsQuotes = true;
                    break;
                }
            }

            if (!needsQuotes)
                return arg;

            var sb = new StringBuilder(arg.Length + 2);
            sb.Append('"');

            var backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }

                sb.Append(c);
            }

            if (backslashes > 0)
                sb.Append('\\', backslashes * 2);

            sb.Append('"');
            return sb.ToString();
        }
    }
}
