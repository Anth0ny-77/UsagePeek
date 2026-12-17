# UasgePeek

[Polski](README.md) · [Connect tools](#connect-tools) · [Build a portable package](#build-a-portable-package)

UasgePeek is a small **Windows 11** overlay for AI subscription limits and running tasks. Hover over the graphite handle at the screen edge to check your next reset or see which model an agent is using. The panel runs in the system tray and requires no administrator privileges.

<p>
  <img src="docs/usage-en.png" width="320" align="top" alt="Usage with separate used and remaining percentages for Claude and Codex">
  <img src="docs/settings-en.png" width="320" align="top" alt="Settings with language, time windows and task visibility">
</p>

*Screenshots use synthetic test data. The live panel starts with no providers selected.*

## Run from source

Use PowerShell 7 on Windows 11 with the 64-bit .NET Framework 4.8 or 4.8.1. The build uses the built-in C# compiler and requires no package downloads. Clone with Git or extract **Code → Download ZIP** and open the extracted folder in PowerShell.

```powershell
git clone https://github.com/Anth0ny-77/UsagePeek.git
Set-Location UsagePeek
```

From the project directory, build and launch the panel.

```powershell
.\build.ps1
.\dist\UasgePeek.exe
```

Keep `UasgePeek.exe` and `peek.exe` together. If you already have the compiled `UasgePeek-Windows.zip`, extract it to a permanent folder and open `UasgePeek.exe` directly.

## First use

1. Hover over the white dot on the right edge of your primary display. Open the gear and select **EN**. Choose the tools you want in **Usage**. For Claude and Codex you can show **5 hour**, **Weekly** or **Both**.
2. In **Limit display**, choose **Used** or **Remaining** for each tool and for Claude Fable. The percentage and bar always use the same direction. If you have used 32%, the other view shows 68% left.
3. Use **Connections and models** to set up event sources. Use the check mark to return. You can hide **Tasks** without removing hooks. Drag a row in **Usage** above or below another to reorder it.
4. Drag the handle to either edge or to another monitor. Release it and move the pointer away before hovering again. The position and preferences are saved automatically.
5. **Start with Windows** manages a shortcut for the current user. After moving the app, enable it again from the new location and reconnect any hooks. Right-click the tray icon to exit.

## Connect tools

In **Settings → Connections and models**, choose **Connect** for each installed client. This enables its row and the Tasks tab, backs up the user configuration alongside the original, then adds hooks. **Disconnect** removes UasgePeek's entries. Start the panel before opening a new agent session.

| Tool | Setup and available data |
| --- | --- |
| [Codex](https://learn.chatgpt.com/docs/app-server) | Sign in with ChatGPT in Codex. The local App Server supplies Codex quota windows. Approve [hooks](https://learn.chatgpt.com/docs/hooks) with `/hooks` in the CLI or **Settings → Hooks** in the desktop app. Send a new message to check task events. An existing session may be detected by the local server while Tasks is open. |
| [Claude Code](https://code.claude.com/docs/en/hooks) | Hooks report session state. The CLI [status line](https://code.claude.com/docs/en/statusline) supplies model, effort and five-hour or weekly limits when available. An existing custom status line is preserved. To combine them, pass a copy of its JSON input to `peek.exe hook claude` and discard the helper's output. Local Code sessions in Claude Desktop may share hook settings. |
| Claude Fable | Enable Claude, then **Fable in Claude** if needed. The row can appear automatically when the app detects Max or Ultra, a Fable session or a valid manual reading. Enter the separate Fable percentage manually. A plan name or general weekly limit cannot supply it. |
| [Gemini CLI](https://geminicli.com/docs/hooks/reference/) | Start a new session. Hooks provide turn events, the reported model and thinking level when available. They do not provide subscription percentages. |
| [OpenCode 2](https://opencode.ai/docs/build/plugins/server/) | Run `.\integrations\connect.ps1 -Tool opencode`. Merge the generated `plugins` entry in `build\connections\opencode.json` into your configuration. Keep the adjacent `opencode` directory. The plugin uses the host SDK. Providers are listed separately. Session fields depend on the experimental event stream. |

For a custom Codex installation, set `$env:UASGEPEEK_CODEX` to the full path of a trusted native `codex.exe` before launching UasgePeek. With no standalone CLI, start Codex Desktop first. Detection depends on the Windows package, its permissions and your sign-in.

To configure hooks by hand, run `.\integrations\connect.ps1`. Merge the relevant files from `build\connections` into your existing configuration. The generator does not edit your settings. Codex uses `~\.codex\hooks.json` or the directory in `CODEX_HOME`. Claude and Gemini use `~\.claude\settings.json` and `~\.gemini\settings.json`. Keep generated paths and backups private.

### Desktop apps and manual limits

For ChatGPT, Claude or Fable, open the provider's usage page and choose **Connections and models → App limits → Add** in UasgePeek. Select the window, enter the used or remaining percentage and the local reset time. An asterisk marks a manual value. It expires on reset and yields to a live reading for the same window. API spending and token counts are never converted into subscription percentages.

**Disconnected** means the app has no source. Missing metrics stay unavailable. Model and effort come from session events. The app cannot infer a running task from an open terminal or recover every earlier session.

### CMD and Windows PowerShell

Run commands through the helper to track start and exit status. From a compiled package, replace `.\dist\peek.exe` with `.\peek.exe`.

```powershell
.\dist\peek.exe cmd "CMD test" "ping -n 5 127.0.0.1"
.\dist\peek.exe powershell "PowerShell test" 'Start-Sleep -Seconds 5'
```

Use trusted commands and keep secrets out of arguments and task names. Exit code zero confirms success. Nonzero codes and launch failures indicate errors. A stale task disappears without being marked successful.

## Privacy

Position, preferences and manual limits are stored in `%LOCALAPPDATA%\UasgePeek`. The helper handles hook input in memory and sends selected metadata over a Windows named pipe restricted to the current user. The panel does not save conversations or raw hook payloads. Official clients handle authentication.

## Build a portable package

Exit the tray app before rebuilding. Window tests require an interactive Windows desktop.

```powershell
.\build.ps1 -Test -Package
```

This runs the integration and overlay tests, writes test screenshots to `build` and creates the unsigned `build\UasgePeek-Windows.zip`. Optional diagnostics are `.\build\tests.exe --codex` and `.\build\tests.exe --desktop`.

## License

The code is available under the [MIT License](LICENSE). Provider names and marks belong to their owners. See [NOTICE.md](NOTICE.md) for asset credits.
