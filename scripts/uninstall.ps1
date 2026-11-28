[CmdletBinding()]
param([string]$InstallDirectory = (Join-Path $env:LOCALAPPDATA 'CodexDictationRecovery'))
$ErrorActionPreference = 'Stop'
$InstallDirectory = [IO.Path]::GetFullPath($InstallDirectory)
$statePath = Join-Path $InstallDirectory 'install-state.json'
if (-not (Test-Path -LiteralPath $statePath)) { throw 'No installation marker found; no files removed.' }
$state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
if ($state.application -ne 'codex-dictation-recovery') { throw 'Unexpected install marker; no files removed.' }
$exe = Join-Path $InstallDirectory 'DictationRecovery.exe'
foreach ($process in @(Get-Process -Name DictationRecovery -ErrorAction SilentlyContinue)) {
    if ($process.Path -eq $exe) { Stop-Process -Id $process.Id; $process.WaitForExit() }
}
if ($state.startupPath -and (Test-Path -LiteralPath $state.startupPath)) {
    $shell = New-Object -ComObject WScript.Shell
    if ($shell.CreateShortcut($state.startupPath).TargetPath -eq $exe) { Remove-Item -LiteralPath $state.startupPath }
}
$preserveBackup = $false
if ($state.bindingPath -and (Test-Path -LiteralPath $state.bindingPath)) {
    if ((Get-FileHash -LiteralPath $state.bindingPath).Hash -eq $state.bindingHash) {
        if ($state.bindingExisted) { Copy-Item -LiteralPath (Join-Path $InstallDirectory 'keybindings.before.json') -Destination $state.bindingPath -Force }
        else { Remove-Item -LiteralPath $state.bindingPath }
    } else {
        $preserveBackup = $true
        Write-Warning "Codex keybindings changed since installation; left them and the backup untouched in $InstallDirectory."
    }
}
foreach ($name in @('DictationRecovery.exe','DictationRecovery.cs','recovery.log','install-state.json')) {
    $file = Join-Path $InstallDirectory $name
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
}
if (-not $preserveBackup) {
    $backup = Join-Path $InstallDirectory 'keybindings.before.json'
    if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup }
}
Write-Output 'Dictation recovery uninstalled. Restart Codex if its binding was restored.'
