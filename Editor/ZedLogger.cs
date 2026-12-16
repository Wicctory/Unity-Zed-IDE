using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using NiceIO;

namespace UnityZed
{
    public class ZedLogger
    {
        private const string kVerboseLoggingKey = "UnityZed.VerboseLogging";

        public static bool VerboseLogging
        {
            get => UnityEditor.EditorPrefs.GetBool(kVerboseLoggingKey, false);
            set => UnityEditor.EditorPrefs.SetBool(kVerboseLoggingKey, value);
        }

        public static ILogger Create([CallerFilePath] string filePath = null)
        {
            var path = new NPath(filePath);
            var tag = path.FileNameWithoutExtension;
            return new Logger(new LogHandler(tag));
        }

        private static bool IsEnabled
        {
            get
            {
#if UNITY_ZED_DEBUG
                return true;
#else
                return VerboseLogging;
#endif
            }
        }

        private class LogHandler : ILogHandler
        {
            private readonly string m_Tag;

            public LogHandler(string tag)
            {
                m_Tag = tag;
            }

            public void LogException(Exception exception, UnityEngine.Object context)
            {
                if (IsEnabled)
                    Debug.unityLogger.logHandler?.LogException(exception, context);
            }

            public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
            {
                if (IsEnabled)
                    Debug.unityLogger.logHandler?.LogFormat(logType, context, $"[{m_Tag}] {format}", args);
            }
        }
    }
}
