# Codex Dictation Recovery

Recover a completed Codex dictation after another window steals focus. A quiet Windows companion adds an idle single-tap recovery gesture to Codex's native dictation key.

## Why

I made this because losing focus during dictation meant repeating what I'd just said. This adds a single-tap way to recover the last transcript and keep going.

## Install with your agent

Give your agent access to this private repository and ask:

> Install Codex Dictation Recovery from this repository. Read SKILL.md and configure it on my Windows machine.

Cloning this repository and reading `SKILL.md` is sufficient for setup; permanently installing the skill into Codex's skill directory is optional. Nothing needs to be committed to your application project. Each teammate needs GitHub access to this private repository.

## Requirements and behavior

- Windows x64, .NET Framework 4.8, and the Codex desktop app. Build with the Windows-provided .NET Framework C# compiler; no NuGet packages or API keys are needed.
- **Right Control is the default dictation key.** Use a normal Right Control key or map a programmable keyboard key to it. See the customization note below if you prefer another key.
- **Double-tap:** Codex starts dictation. **Single tap during recording:** Codex stops and transcribes. **Single tap while idle:** recover the most recent completed global dictation into the focused text box after roughly 650 ms.
- Recovery uses the clipboard and Ctrl+V. It does not press Enter or submit a message. No notification appears. The transcript remains on the clipboard.
- Start the helper at Windows sign-in; open Codex normally. The helper remains resident until you exit it from its tray menu or sign out. It does not record audio, make network requests, or log typed text/transcripts.
- Focus your desired text box before tapping. If the foreground window changes during the delay, recovery is skipped. A click within the same window is not detected. Elevated applications can block paste from this unelevated helper.
- If a recording is cancelled outside the keyboard gesture, one idle tap may clear stale gesture state; a subsequent separate single tap recovers text. Repeated recovery taps intentionally paste repeated copies.

## Choosing another key

Right Control is a default, not a requirement for a particular keyboard. You can ask your agent to adapt the utility to another key supported by Codex's global dictation shortcuts. This is a source customization rather than a built-in setting: the agent should update the helper's key detection, the installer's shortcut assignment, and Codex's `globalDictationHold` binding together, then rebuild and verify all three gestures. Some keys or key combinations may require additional changes to modifier handling and tests; changing only Codex's shortcut will not move the recovery gesture.

## Manual setup

From PowerShell in this repository:

```powershell
.\scripts\test.ps1
.\scripts\install.ps1 -ConfigureCodexShortcut
```

The installer copies the helper and source to `%LOCALAPPDATA%\CodexDictationRecovery`, adds a current-user Startup shortcut, and starts the helper without administrator rights. `-ConfigureCodexShortcut` preserves unrelated bindings, backs up your existing `%USERPROFILE%\.codex\keybindings.json`, and assigns `globalDictationHold` to `RightControl`. Quit and reopen Codex after changing that binding. Omit that switch if you already configured Codex yourself.

Use `-NoStartup` for the current session only. Installation/build scripts do not change PowerShell execution policy; use an execution mode permitted by your machine's policy.

To remove it:

```powershell
.\scripts\uninstall.ps1
```

Uninstall stops only this installation's helper, removes its Startup shortcut and owned files, and restores the original keybindings only if the managed file has not changed since installation. If you changed it, your changes and the original backup remain. Windows may leave an empty installation directory.

## Compatibility and validation

This is an independent utility, not an official Codex extension. It reads `%USERPROFILE%\.codex\dictation-history\*\metadata.json`, using `surface`, `status`, `createdAtMs`, `text`, and file modification time. That format is internal and may change with Codex updates. Custom `CODEX_HOME` installations are not supported by the runtime yet. Only global dictation records are used; composer-only recordings are excluded.

Verified interactively with Codex Windows version 26.1120.6357.0 using a Right Control dictation shortcut: native start/stop, quiet single-tap insertion, and recovery after focus loss. Tests cover synthetic recording history, incomplete metadata, recording/completed eligibility, double-tap and stop exclusions, modifier chords, holds, focus checks, paste input layout, installation/reinstallation, startup removal, and preserving later keybinding changes. They do not inject keys into Codex; verify physical behavior after setup.

Build outputs, local logs, recordings, transcripts, credentials, and machine-specific configuration do not belong in this repository.

## License

[MIT](LICENSE).
