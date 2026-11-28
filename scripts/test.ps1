[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$exe = & (Join-Path $PSScriptRoot 'build.ps1')
$test = Start-Process -FilePath $exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "Helper self-test failed: $($test.ExitCode)" }
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('codex-recovery-install-test-' + [guid]::NewGuid().ToString('N'))
$install = Join-Path $fixture 'install'
$codex = Join-Path $fixture 'codex'
$startup = Join-Path $fixture 'startup'
New-Item -ItemType Directory -Path $codex -Force | Out-Null
$bindings = Join-Path $codex 'keybindings.json'
$original = '[{"command":"example","key":"Ctrl+K"}]'
[IO.File]::WriteAllText($bindings, $original)
try {
    & (Join-Path $PSScriptRoot 'install.ps1') -InstallDirectory $install -CodexHome $codex -StartupDirectory $startup -ConfigureCodexShortcut -NoStart
    $configured = @(Get-Content -LiteralPath $bindings -Raw | ConvertFrom-Json)
    if ($configured.Count -ne 2 -or $configured[0].command -ne 'example' -or $configured[1].key -ne 'RightControl') { throw 'Binding preservation failed.' }
    & (Join-Path $PSScriptRoot 'install.ps1') -InstallDirectory $install -CodexHome $codex -StartupDirectory $startup -ConfigureCodexShortcut -NoStart
    if (@(Get-Content -LiteralPath $bindings -Raw | ConvertFrom-Json).Count -ne 2) { throw 'Reinstall duplicated bindings.' }
    & (Join-Path $PSScriptRoot 'uninstall.ps1') -InstallDirectory $install
    if ([IO.File]::ReadAllText($bindings) -ne $original) { throw 'Original binding was not restored.' }
    if (Test-Path -LiteralPath (Join-Path $startup 'Codex Dictation Recovery.lnk')) { throw 'Startup shortcut was not removed.' }
    if (Test-Path -LiteralPath (Join-Path $install 'DictationRecovery.exe')) { throw 'Executable was not removed.' }
    & (Join-Path $PSScriptRoot 'install.ps1') -InstallDirectory $install -CodexHome $codex -NoStartup -NoStart -ConfigureCodexShortcut
    [IO.File]::WriteAllText($bindings, '[{"command":"user-change","key":"Ctrl+L"}]')
    & (Join-Path $PSScriptRoot 'uninstall.ps1') -InstallDirectory $install
    if ([IO.File]::ReadAllText($bindings) -notmatch 'user-change') { throw 'Uninstall overwrote newer user changes.' }
    Write-Output 'PASS: helper gesture/history/focus tests; install, reinstall, startup, uninstall, and binding preservation.'
} finally {
    $resolvedFixture = [IO.Path]::GetFullPath($fixture)
    $expectedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedFixture.StartsWith($expectedParent, [StringComparison]::OrdinalIgnoreCase) -and (Split-Path $resolvedFixture -Leaf).StartsWith('codex-recovery-install-test-')) {
        Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
    }
}
