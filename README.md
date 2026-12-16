# Unity Zed IDE

![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux-blue)
![Unity](https://img.shields.io/badge/Unity-2022.3%2B-orange)
![Version](https://img.shields.io/badge/version-1.1.0-green)

A Unity package by **[Doneref Studios](https://github.com/Doneref-Studios)** that integrates the [Zed](https://zed.dev) code editor as Unity's external script editor, with full support for C# project generation and file-open workflows across **Windows**, **macOS**, and **Linux**.

## Features

- **Auto-discovery** - Automatically detects Zed installations on all supported platforms
- **C# project generation** - Generates `.sln` and `.csproj` files via the Visual Studio package backend
- **Unity analyzer injection** - Optionally adds Unity-specific Roslyn analyzers and source generators to generated `.csproj` files
- **File navigation** - Opens files at the correct line and column directly from Unity's console or by double-clicking assets, including shaders, HLSL, UXML/USS, asmdef, JSON, and other text assets
- **Preferences UI** - Configure project generation, Roslyn, MCP, debugging, logging, and environment diagnostics from Unity's Preferences window
- **Unity debugger config** - Optionally generates `.zed/debug.json` with an **Attach to Unity Editor** configuration

## Platform Support

| Platform | Status |
|----------|--------|
| Windows  | ✅ Supported |
| macOS    | ✅ Supported |
| Linux    | ✅ Supported (Official, Flatpak, NixOS, distro packages) |

On Fedora, Zed installed from the [Terra](https://repos.fyralabs.com/terra$releasever) repository is detected automatically (`/usr/bin/zed` or `/usr/bin/zeditor`, depending on the package variant).

## Requirements

- Unity **2022.3** or later
- [Zed](https://zed.dev) installed on your system
- `com.unity.ide.visualstudio` package (resolved automatically as a dependency)

## Installation

### 1. Install the package

Open **Window > Package Management > Package Manager**, click the **+** button in the top-left corner, and select **Install package from git URL...**

![Package Manager install from git URL](https://raw.githubusercontent.com/Doneref-Studios/Unity-Zed-IDE/main/.github/images/install.png)

Paste the following URL and click **Install**:

```
https://github.com/Doneref-Studios/Unity-Zed-IDE.git
```

Wait for Unity to download and compile the package.

### 2. Install the Zed C# extension

Open Zed, press `Ctrl+Shift+X` to open the extension panel, search for **C#**, and install it.
Alternatively, visit the extension page: [zed-extensions/csharp](https://github.com/zed-extensions/csharp)

The C# extension uses the **Roslyn** language server, which requires the **.NET 10 runtime**.
Download and install it from:

```
https://dotnet.microsoft.com/download/dotnet/10.0
```

Without .NET 10, features like go-to-definition (F12), auto-complete, and inline diagnostics will not work.

### 3. Set Zed as your script editor

Open **Edit > Preferences > External Tools** and set **External Script Editor** to **Zed**.

![External Tools preferences showing Zed selected](https://raw.githubusercontent.com/Doneref-Studios/Unity-Zed-IDE/main/.github/images/preferences.png)

Configure which project types should have `.csproj` files generated, then click **Regenerate project files**.

The **Inject solution path (recommended)** toggle controls whether the package automatically writes the solution file path into `.zed/settings.json`. This tells the Roslyn language server to load only your project's solution instead of scanning all packages, which prevents go-to-definition (F12) timeouts. Leave it enabled unless you manage `.zed/settings.json` manually.

The **Inject Unity MCP** toggle (disabled by default) writes the **Unity CLI's MCP server** (`unity mcp --tool-groups`) as the `unity-mcp` context server into Zed's **global** settings file. Unity has deprecated the in-editor MCP relay bundled with `com.unity.ai.assistant`; the Unity CLI is the supported replacement. This requires:

- The [Unity CLI](https://docs.unity.com/en-us/unity-cli) installed (`unity --version`)
- Unity **6.0 LTS** or later
- The Unity Pipeline package in your project: run `unity pipeline install` in the project folder (and `unity auth login` if needed)

The toggle also migrates an existing `unity-mcp` entry from the old relay to the CLI. This is an alternative to installing the [Zed-Unity-MCP](https://github.com/Doneref-Studios/Zed-Unity-MCP) extension.

The **Verbose logging** toggle under **Diagnostics** writes integration diagnostics to the Unity Console, which is useful when troubleshooting discovery, project generation, or settings sync issues.

> ⚠️ **Do not enable both.** If you have the **Zed-Unity-MCP** extension installed, leave **Inject Unity MCP** disabled. Enabling both causes `unity-mcp` to be registered twice, which crashes Zed on Windows.

### 4. Configure Unity debugging (optional)

Enable **Inject Unity debugger config** under **Debugging** in **Edit > Preferences > External Tools** (toggling it syncs `.zed/debug.json` immediately; `Regenerate project files` also syncs it). This adds an **Attach to Unity Editor** configuration:

```json
[
  {
    "label": "Attach to Unity Editor",
    "adapter": "unity",
    "request": "attach",
    "projectPath": "${ZED_WORKTREE_ROOT}"
  }
]
```

This configuration requires the [Unity Debugger (`unity-debug`) extension](https://github.com/821869798/zed-unity) for Zed, which connects to Unity's Mono debugger through Visual Studio Tools for Unity. Install the extension in Zed, keep the Unity Editor open with your project, then select **Attach to Unity Editor** from Zed's debug panel and set breakpoints. The package warns in Preferences if the extension is not detected, and removes only its own generated entry when you disable the toggle.

### 5. Optional: Unity analyzers and diagnostics

Enable **Inject Unity analyzers into .csproj** under **Roslyn Language Server** to add marked `<Analyzer>` entries to generated `.csproj` files. The package discovers analyzers from Unity's compilation pipeline (including project-configured analyzers), Unity's bundled `Unity.SourceGenerators.dll`, and VSTU analyzers found in VS Code, Cursor, or Windsurf extension folders. Click **Regenerate project files** after enabling if your `.csproj` files do not exist yet. The injected block is marked with `<!-- UnityZed analyzers -->` and is removed when you disable the toggle.

The **Diagnostics** section shows the detected external editor, whether the Zed C# extension is installed, and whether a .NET 10+ runtime is available. Use **Refresh diagnostics** to re-run the checks.

## Troubleshooting

### Unity MCP server isn't configured / "Unity CLI ('unity') was not found"

Unity has deprecated the in-editor MCP relay from `com.unity.ai.assistant`. This package now configures the **Unity CLI's MCP server** (`unity mcp --tool-groups`). If the Unity Console reports that `unity` was not found, or Preferences warns that the CLI or Pipeline package is missing:

1. Install the Unity CLI using the [official instructions](https://docs.unity.com/en-us/unity-cli) (or `curl -fsSL https://unity.com/install.sh | bash` on macOS/Linux, `brew install --cask unity-cli`, `winget install Unity.CLI` on Windows).
2. Open the project in Unity 6.0 LTS or later and sign in from a terminal with `unity auth login`.
3. Run `unity pipeline install` in the project folder. This adds the Unity Pipeline package (`com.unity.pipeline`) required by `unity mcp`.
4. Keep the Unity Editor open, then re-toggle **Inject Unity MCP server** or click **Regenerate project files**. The package writes:

```json
"context_servers": {
  "unity-mcp": {
    "command": "/path/to/unity",
    "args": ["--no-banner", "mcp", "--tool-groups"]
  }
}
```

5. Restart Zed if needed. You can also run `unity mcp configure zed` directly.

If an older version of this package configured `unity-mcp` to point at `~/.unity/relay/relay_*`, it is migrated automatically once the Unity CLI is found. If you use the Zed-Unity-MCP extension, leave **Inject Unity MCP server** disabled to avoid duplicate registration. If you still have `com.unity.ai.assistant` installed, use version 2.13 or later to avoid conflicts with the Unity CLI.

### Zed crashes shortly after opening the project (Windows)

This is caused by `unity-mcp` being registered twice — once by the **Zed-Unity-MCP** extension and once by either a manual `context_servers` entry in `.zed/settings.json` or **Inject Unity MCP** being enabled. Zed crashes with a flood of `window not found` errors in its log.

**Fix:**
- If you use the **Zed-Unity-MCP** extension, disable **Inject Unity MCP** in **Edit > Preferences > External Tools**.
- Remove any manually added `context_servers` block from your project's `.zed/settings.json`.

### Go-to-definition (F12) stops working or Zed becomes unresponsive

This happens when Roslyn has no `.sln` file to anchor to and scans hundreds of package `.csproj` files instead, causing 120s request timeouts.

**Fix:**
1. In Unity, open **Edit > Preferences > External Tools**
2. Make sure **Inject solution path (recommended)** is enabled
3. Click **Regenerate project files**

This creates the `.sln` and updates `.zed/settings.json` with:

```json
{
  "lsp": {
    "roslyn": {
      "initialization_options": {
        "solutionPath": "YourProject.sln"
      }
    }
  }
}
```

Restart Zed after regenerating. The first load takes ~30s while Roslyn indexes the solution.

If the issue persists, enable **Verbose logging** in **Edit > Preferences > External Tools > Diagnostics** and check the Unity Console for errors.

## Contributing

We welcome contributions that help keep the project in good shape.

### Ground rules

- No malicious code, harmful behavior, or harassment of any kind.
- Be respectful and constructive in reviews and discussions.

### Workflow

1. Fork the repository and create a feature branch from `dev`.
2. Make your changes in the feature branch.
3. Open a pull request that targets the `dev` branch.
4. Community reviews are welcome and encouraged, but a Doneref team member must manually merge the pull request into `dev` after a final review.
5. The Doneref team releases `dev` to `main` when the changes are ready for a new release.

## Acknowledgements

Forked from [Maligan/unity-zed](https://github.com/Maligan/unity-zed).

Windows process and path fixes contributed by the upstream community (see [PR #16](https://github.com/Maligan/unity-zed/pull/16)).

- [ByteSz](https://github.com/ByteSz) — added support for global and custom Windows Zed installation paths.
- [somedeveloper00](https://github.com/somedeveloper00) — contributed the custom Zed path support used in the Windows discovery improvements.

## License

[MIT](LICENSE.txt)

