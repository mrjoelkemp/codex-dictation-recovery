---
name: codex-dictation-recovery
description: Install, verify, update, troubleshoot, or remove the Windows companion that recovers the last Codex dictation with an idle single tap of its dictation key.
---

Use this repository as an installer package. No changes to the developer's working project or keyboard firmware are needed.

Read [README.md](README.md) for prerequisites, gestures, compatibility, and limitations. Resolve all scripts relative to this skill directory; do not assume the current working directory is this repository.

For setup:

1. Confirm 64-bit Windows, desktop Codex, and the intended physical key. Right Control is the default; a standard Right Control key or a programmable key emitting Right Control works. If the developer requests a different key, follow the [customization note](README.md#choosing-another-key): adapt the helper, installer assignment, native Codex binding, and relevant tests together rather than changing only Codex's shortcut. Do not change keyboard firmware automatically.
2. Inspect only the relevant Codex keybindings. Preserve unrelated shortcuts. The installer with `-ConfigureCodexShortcut` backs up and replaces the `globalDictationHold` binding; explain any existing conflicting assignment before changing it. Installation authorization includes the helper and current-user startup setup.
3. Run `scripts/test.ps1`. Then run `scripts/install.ps1 -ConfigureCodexShortcut` (omit the switch if the existing Codex binding already matches and should be left unmanaged).
4. If keybindings changed, have the developer quit/reopen Codex. Do not kill Codex or interrupt their active work. Verify the helper process and its Startup shortcut.
5. Ask for a short dictation test: double-tap, speak, single-tap to stop, then focus an empty text box and single-tap to recover. Confirm automatic insertion without a notification or message submission. Do not treat self-tests as physical-key proof.

For updates, pull the requested revision, rerun tests, and run the installer. It preserves the first binding backup across reinstalls. For removal, run `scripts/uninstall.ps1`; it restores managed keybindings only if they have not subsequently changed.

For troubleshooting, inspect the helper's content-free `recovery.log`, the relevant native shortcut, and only the necessary recording metadata. Transcripts and audio are private local data: never commit or upload them. Codex's recording schema is internal; if it changed, diagnose a sample locally and update parsing/tests rather than modifying Codex binaries.
