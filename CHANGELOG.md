# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

## [Unreleased]

### Added
- Optional `.zed/debug.json` generation with an **Attach to Unity Editor** configuration for the `unity-debug` Zed extension.
- Optional injection of Unity analyzers and source generators into generated `.csproj` files (marked and removable).
- Broader file-open support for Unity text assets such as shaders, HLSL, UXML/USS, asmdef, JSON, YAML, and Markdown.
- Preferences diagnostics showing detected editor, Zed C# extension, and .NET 10+ runtime status.
- Preferences warning when the debugger config is enabled but the `unity-debug` extension is not detected.
- Runtime **Verbose logging** toggle in External Tools preferences.
- Discovery of additional Zed installations (macOS user/Homebrew paths, Windows WinGet/Scoop shims).
- All detected Zed installations are now listed instead of only the first match.
- Support for `.slnx` solutions and deterministic solution selection.

### Fixed
- **Regenerate project files** now also syncs `.zed/settings.json`.
- Disabling **Inject solution path** removes the stale `solutionPath` entry.
- Existing `context_servers.unity-mcp` entries are only removed when owned by this package.
- Settings edits preserve JSONC comments and formatting and tolerate comments/trailing commas.
- Hardcoded NixOS username in HomeManager discovery paths.
- Safer process launching and Windows argument escaping with logged failure details.
- Guarded project generator creation against reflection/type changes.

### Changed
- **Inject Unity MCP server** now configures the Unity CLI's MCP server (`unity mcp --tool-groups`) instead of the deprecated `com.unity.ai.assistant` relay, migrating existing `unity-mcp` relay entries.
- Preferences warns when the Unity CLI or Unity Pipeline package (`com.unity.pipeline`) is missing.
- Toggling Roslyn, MCP, or debugger settings now syncs `.zed` configuration immediately.
- Improved default `.zed/settings.json` exclusions (deduplicated metadata entries, added nested `bin/`/`obj/`/IDE folders and `.slnx`/`.slnf`).
- New default `.zed/settings.json` files are written in readable format.
- Assembly definition name now matches the package id.

## [1.1.0] - 2026-08-06

### Added
- Windows Zed discovery now checks global installs under `%ProgramFiles%\Zed`.
- Support for a custom Zed executable path on Windows.
- Contributing guide and contributor acknowledgements in the README.

### Changed
- README version badge updated to `1.1.0`.

## [1.0.0] - 2026-05-06

### Added
- Windows support: auto-discovery of Zed via `%LOCALAPPDATA%/Programs/Zed`
- Suppress terminal popup on Windows using `ProcessStartInfo` with `CreateNoWindow = true`
- Author, license, changelog, and documentation URLs in `package.json`
- Screenshots for Package Manager and Preferences setup in README
- C# extension and .NET 10 runtime setup instructions in README

### Fixed
- `NullReferenceException` in `ZedPreferences.OnGUI` when running from `Assets/` (null guard on `PackageInfo.FindForAssembly`)
- Invalid `/a` flag being passed to Zed CLI, which created a spurious empty file named `a`
- Forward-slash paths on Windows (`SlashMode.Native` applied to all paths)

### Changed
- Package renamed from `com.maligan.unity-zed` to `com.doneref.unity-zed-ide`
- README rewritten with GUI-based install instructions
- Roadmap section removed

---

## Upstream history (Maligan/unity-zed)

### [0.2.3-preview]
- Bump version

### [0.2.2-preview]
- Add Homebrew installs of Zed in discovery

### [0.2.1-preview]
- Add Zed location for NixOS
- Additional Linux path fixes

### [0.2.0-preview]
- Add `.zed/settings.json` generator

### [0.1.1-preview]
- Fix empty `filePath` opening

### [0.1.0-alpha]
- Add `.sln`/`.csproj` generator support

### [0.0.4-alpha]
- Fix Open C# Project with empty `filePath`

### [0.0.3-alpha]
- Initial Linux Flatpak global path support
- Fix spaces in project/file path

### [0.0.2-alpha] / [0.0.1-alpha]
- Initial release
