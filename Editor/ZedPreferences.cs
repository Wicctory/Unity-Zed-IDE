using UnityEngine;
using UnityEditor;
using Microsoft.Unity.VisualStudio.Editor;

namespace UnityZed
{
    public class ZedPreferences
    {
        private readonly IGenerator m_Generator;
        private readonly ZedSettings m_Settings;

        public ZedPreferences(IGenerator generator, ZedSettings settings = null)
        {
            m_Generator = generator;
            m_Settings = settings;
        }

        public void OnGUI()
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(GetType().Assembly);
            var displayName = package != null ? $"{package.displayName} v{package.version}" : "Zed Editor";

            var style = new GUIStyle
            {
                richText = true,
                margin = new RectOffset(0, 4, 0, 0)
            };

            GUILayout.Label($"<size=10><color=grey>{displayName} enabled</color></size>", style);
            GUILayout.EndHorizontal();

            if (m_Generator == null)
            {
                EditorGUILayout.HelpBox(
                    "Project generation is unavailable because the Visual Studio Editor project generator could not be created. Check that the Visual Studio Editor package is installed.",
                    MessageType.Warning);
            }
            else
            {
                EditorGUILayout.LabelField("Generate .csproj files for:");
                EditorGUI.indentLevel++;
                SettingsButton(ProjectGenerationFlag.Embedded, "Embedded packages", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.Local, "Local packages", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.Registry, "Registry packages", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.Git, "Git packages", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.BuiltIn, "Built-in packages", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.LocalTarBall, "Local tarball", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.Unknown, "Packages from unknown sources", "", m_Generator);
                SettingsButton(ProjectGenerationFlag.PlayerAssemblies, "Player projects", "For each player project generate an additional csproj with the name 'project-player.csproj'", m_Generator);
                RegenerateProjectFiles(m_Generator, m_Settings);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Roslyn Language Server", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            var injectSolutionPath = EditorGUILayout.Toggle(
                new GUIContent(
                    "Inject solution path (recommended)",
                    "Automatically writes the .sln file path into .zed/settings.json, which tells the Roslyn language server to load only your Unity project solution instead of scanning all packages."),
                ZedSettings.InjectSolutionPath);
            if (injectSolutionPath != ZedSettings.InjectSolutionPath)
            {
                ZedSettings.InjectSolutionPath = injectSolutionPath;
                m_Settings?.Sync();
            }
            var injectAnalyzers = EditorGUILayout.Toggle(
                new GUIContent(
                    "Inject Unity analyzers into .csproj",
                    "Discovers Unity analyzer and source-generator assemblies and adds marked <Analyzer> entries to generated .csproj files so Roslyn reports Unity-specific diagnostics. Regenerate project files if none exist yet."),
                ZedProjectAnalyzers.InjectUnityAnalyzers);
            if (injectAnalyzers != ZedProjectAnalyzers.InjectUnityAnalyzers)
            {
                ZedProjectAnalyzers.InjectUnityAnalyzers = injectAnalyzers;
                ZedProjectAnalyzers.Sync();
            }
            EditorGUI.indentLevel--;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Unity MCP", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            var injectUnityMcp = EditorGUILayout.Toggle(
                new GUIContent(
                    "Inject Unity MCP server",
                    "Automatically adds the Unity CLI's MCP server ('unity mcp --tool-groups') as the unity-mcp context server in Zed's global settings.json. Requires the Unity CLI, Unity 6.0 LTS or later, and the Unity Pipeline package (run 'unity pipeline install' in this project)."),
                ZedSettings.InjectUnityMcp);
            if (injectUnityMcp != ZedSettings.InjectUnityMcp)
            {
                ZedSettings.InjectUnityMcp = injectUnityMcp;
                m_Settings?.Sync();
            }
            if (ZedSettings.InjectUnityMcp && !ZedSettings.IsUnityCliAvailable)
            {
                EditorGUILayout.HelpBox(
                    "Unity CLI ('unity') was not found. Install the Unity CLI, then run 'unity pipeline install' in your Unity 6+ project. Zed's unity-mcp entry will be written to use 'unity mcp --tool-groups' once the CLI is available.",
                    MessageType.Warning);
            }
            else if (ZedSettings.InjectUnityMcp && !ZedSettings.IsUnityPipelinePackageInstalled())
            {
                EditorGUILayout.HelpBox(
                    "The Unity Pipeline package (com.unity.pipeline) was not found in this project. Run 'unity pipeline install' in the project folder so 'unity mcp' can connect to the Unity Editor.",
                    MessageType.Warning);
            }
            EditorGUI.indentLevel--;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Debugging", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            var injectUnityDebugger = EditorGUILayout.Toggle(
                new GUIContent(
                    "Inject Unity debugger config",
                    "Writes an 'Attach to Unity Editor' configuration into .zed/debug.json. Requires the Unity Debugger (unity-debug) extension for Zed, which connects to Unity's Mono debugger via Visual Studio Tools for Unity."),
                ZedSettings.InjectUnityDebugger);
            if (injectUnityDebugger != ZedSettings.InjectUnityDebugger)
            {
                ZedSettings.InjectUnityDebugger = injectUnityDebugger;
                m_Settings?.Sync();
            }
            if (ZedSettings.InjectUnityDebugger && !ZedSettings.IsUnityDebugExtensionInstalled())
            {
                EditorGUILayout.HelpBox(
                    "The Unity Debugger (unity-debug) extension is not installed in Zed. Install it from Zed's Extensions panel to use the generated debug configuration.",
                    MessageType.Warning);
            }
            EditorGUI.indentLevel--;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Diagnostics", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            ZedLogger.VerboseLogging = EditorGUILayout.Toggle(
                new GUIContent(
                    "Verbose logging",
                    "Log Zed integration diagnostics to the Unity Console. Logging is enabled at runtime and also when the UNITY_ZED_DEBUG scripting define is set."),
                ZedLogger.VerboseLogging);

            EditorGUILayout.HelpBox(
                ZedDiagnostics.ZedInstallationStatus,
                ZedDiagnostics.HasZedInstallation ? MessageType.Info : MessageType.Warning);

            var hasCSharpExtension = ZedSettings.IsZedExtensionInstalled("csharp") ||
                                     ZedSettings.IsZedExtensionInstalled("csharp_roslyn");
            EditorGUILayout.HelpBox(
                hasCSharpExtension
                    ? "Zed C# extension detected."
                    : "Zed C# extension not detected. Install the C# extension from Zed's Extensions panel.",
                hasCSharpExtension ? MessageType.Info : MessageType.Warning);

            EditorGUILayout.HelpBox(
                ZedDiagnostics.DotnetRuntimeStatus,
                ZedDiagnostics.IsDotnet10RuntimeAvailable ? MessageType.Info : MessageType.Warning);

            if (GUILayout.Button("Refresh diagnostics", GUILayout.Width(160)))
                ZedDiagnostics.Refresh();

            EditorGUI.indentLevel--;
        }

        private static void RegenerateProjectFiles(IGenerator generator, ZedSettings settings)
        {
            var rect = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect());
            rect.width = 252;
            if (GUI.Button(rect, "Regenerate project files"))
            {
                generator.Sync();
                ZedProjectAnalyzers.Sync();
                settings?.Sync();
            }
        }

        private static void SettingsButton(ProjectGenerationFlag preference, string guiMessage, string toolTip, IGenerator generator)
        {
            var prevValue = generator.AssemblyNameProvider.ProjectGenerationFlag.HasFlag(preference);

            var newValue = EditorGUILayout.Toggle(new GUIContent(guiMessage, toolTip), prevValue);
            if (newValue != prevValue)
                generator.AssemblyNameProvider.ToggleProjectGeneration(preference);
        }
    }
}
