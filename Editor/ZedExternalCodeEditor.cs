using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.CodeEditor;
using UnityEngine;
using UnityEditor;
using Microsoft.Unity.VisualStudio.Editor;

namespace UnityZed
{
    public partial class ZedExternalCodeEditor : IExternalCodeEditor
    {
        [InitializeOnLoadMethod]
        private static void Initialize()
            => CodeEditor.Register(new ZedExternalCodeEditor());

        private static IGenerator CreateSdkStyleGeneration()
        {
            var assembly = typeof(IGenerator).Assembly;
            var type = assembly.GetType("Microsoft.Unity.VisualStudio.Editor.SdkStyleProjectGeneration");
            var generator = TryCreateGenerator(type);
            if (generator != null)
                return generator;

            sLogger.Log("SdkStyleProjectGeneration is unavailable; trying fallback ProjectGeneration.");
            var fallbackType = assembly.GetType("Microsoft.Unity.VisualStudio.Editor.ProjectGeneration");
            if (fallbackType != null && fallbackType.IsPublic)
            {
                generator = TryCreateGenerator(fallbackType);
                if (generator != null)
                {
                    sLogger.Log("Using fallback ProjectGeneration for project generation.");
                    return generator;
                }
            }

            sLogger.Log("Unable to create a project generator from Microsoft.Unity.VisualStudio.Editor; project generation is disabled.");
            return null;
        }

        private static IGenerator TryCreateGenerator(Type type)
        {
            if (type == null || type.IsAbstract || !typeof(IGenerator).IsAssignableFrom(type))
                return null;

            try
            {
                return Activator.CreateInstance(type) as IGenerator;
            }
            catch (Exception e)
            {
                sLogger.Log($"Failed to create project generator '{type.FullName}': {e.Message}");
                return null;
            }
        }

        private static readonly ILogger sLogger = ZedLogger.Create();
        private static readonly ZedDiscovery sDiscovery = new();

        private ZedProcess m_Process;
        private ZedPreferences m_Preferences;
        private ZedSettings m_Settings;
        private IGenerator m_Generator;

        public void Initialize(string editorInstallationPath)
        {
            m_Process = new(editorInstallationPath);
            m_Settings = new();
            m_Generator = CreateSdkStyleGeneration();
            m_Preferences = new(m_Generator, m_Settings);
        }

        //
        // Discovery
        //

        public CodeEditor.Installation[] Installations
            => sDiscovery.GetInstallations();

        public bool TryGetInstallationForPath(string editorPath, out CodeEditor.Installation installation)
            => sDiscovery.TryGetInstallationForPath(editorPath, out installation);

        //
        // Interopt
        //

        public bool OpenProject(string filePath = "", int line = -1, int column = -1)
        {
            if (m_Process == null)
            {
                sLogger.Log("Zed process is not initialized.");
                return false;
            }

            if (m_Generator == null)
            {
                sLogger.Log("Project generator is unavailable; cannot open project in Zed.");
                return false;
            }

            if (!string.IsNullOrEmpty(filePath) && !IsSupportedForOpen(filePath))
            {
                sLogger.Log($"File '{filePath}' is not supported by the Zed integration.");
                return false;
            }

            m_Generator.Sync();
            ZedProjectAnalyzers.Sync();
            m_Settings?.Sync();

            return m_Process.OpenProject(filePath, line, column);
        }

        public void SyncAll()
        {
            if (m_Generator == null)
            {
                sLogger.Log("Project generator is unavailable; skipping project sync.");
                return;
            }

            m_Generator.Sync();
            ZedProjectAnalyzers.Sync();
            m_Settings?.Sync();
        }

        public void SyncIfNeeded(string[] addedFiles, string[] deletedFiles, string[] movedFiles, string[] movedFromFiles, string[] importedFiles)
        {
            if (m_Generator == null)
            {
                sLogger.Log("Project generator is unavailable; skipping project sync.");
                return;
            }

            if (m_Generator.SyncIfNeeded(addedFiles.Union(deletedFiles).Union(movedFiles).Union(movedFromFiles), importedFiles))
                ZedProjectAnalyzers.Sync();
        }

        private static readonly HashSet<string> sAdditionalSupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".shader",
            ".hlsl",
            ".hlsli",
            ".cginc",
            ".compute",
            ".glsl",
            ".uss",
            ".uxml",
            ".asmdef",
            ".asmref",
            ".json",
            ".md",
            ".txt",
            ".xml",
            ".yaml",
            ".yml",
            ".shadergraph",
            ".shadersubgraph",
            ".inputactions",
        };

        private bool IsSupportedForOpen(string filePath)
        {
            if (m_Generator.IsSupportedFile(filePath))
                return true;

            var extension = Path.GetExtension(filePath);
            if (!string.IsNullOrEmpty(extension) && sAdditionalSupportedExtensions.Contains(extension))
                return true;

            return string.Equals(Path.GetFileName(filePath), ".editorconfig", StringComparison.OrdinalIgnoreCase);
        }

        //
        // Preference GUI
        //

        public void OnGUI()
            => m_Preferences?.OnGUI();
    }
}
