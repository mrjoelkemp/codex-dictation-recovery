[CmdletBinding()]
param(
    [string]$InstallDirectory = (Join-Path $env:LOCALAPPDATA 'CodexDictationRecovery'),
    [string]$CodexHome = $(if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $env:USERPROFILE '.codex' }),
    [string]$StartupDirectory = [Environment]::GetFolderPath('Startup'),
    [switch]$ConfigureCodexShortcut,
    [switch]$NoStartup,
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'
$InstallDirectory = [IO.Path]::GetFullPath($InstallDirectory)
# The helper currently reads the default desktop history location.
if ([IO.Path]::GetFullPath($CodexHome).TrimEnd('\') -ne (Join-Path $env:USERPROFILE '.codex')) {
    if (-not $NoStart) { throw 'Custom Codex homes are only supported for installer tests with -NoStart.' }
}
$built = & (Join-Path $PSScriptRoot 'build.ps1')
New-Item -ItemType Directory -Path $InstallDirectory -Force | Out-Null
$statePath = Join-Path $InstallDirectory 'install-state.json'
if (Test-Path -LiteralPath $statePath) {
    $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
    if ($state.application -ne 'codex-dictation-recovery') { throw 'Unexpected install marker.' }
} else {
    $state = [pscustomobject]@{ application='codex-dictation-recovery'; bindingPath=$null; bindingExisted=$false; bindingHash=$null; startupPath=$null }
}
$exe = Join-Path $InstallDirectory 'DictationRecovery.exe'
foreach ($process in @(Get-Process -Name DictationRecovery -ErrorAction SilentlyContinue)) {
    if ($process.Path -eq $exe) { Stop-Process -Id $process.Id; $process.WaitForExit() }
}
Copy-Item -LiteralPath $built -Destination $exe -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\src\DictationRecovery.cs') -Destination (Join-Path $InstallDirectory 'DictationRecovery.cs') -Force
if ($ConfigureCodexShortcut) {
    New-Item -ItemType Directory -Path $CodexHome -Force | Out-Null
    $bindingPath = Join-Path $CodexHome 'keybindings.json'
    $bindings = @()
    if (Test-Path -LiteralPath $bindingPath) { $bindings = @(Get-Content -LiteralPath $bindingPath -Raw | ConvertFrom-Json) }
    if (-not $state.bindingPath) {
        $state.bindingPath = $bindingPath
        $state.bindingExisted = Test-Path -LiteralPath $bindingPath
        if ($state.bindingExisted) { Copy-Item -LiteralPath $bindingPath -Destination (Join-Path $InstallDirectory 'keybindings.before.json') }
    } elseif ($state.bindingPath -ne $bindingPath) { throw 'Existing installation uses another Codex home.' }
    $bindings = @($bindings | Where-Object { $_.command -ne 'globalDictationHold' })
    $bindings += [pscustomobject]@{ command='globalDictationHold'; key='RightControl' }
    $json = ConvertTo-Json -InputObject @($bindings) -Depth 30
    [IO.File]::WriteAllText($bindingPath, $json, [Text.UTF8Encoding]::new($false))
    $state.bindingHash = (Get-FileHash -LiteralPath $bindingPath).Hash
}
if (-not $NoStartup) {
    New-Item -ItemType Directory -Path $StartupDirectory -Force | Out-Null
    $startupPath = Join-Path $StartupDirectory 'Codex Dictation Recovery.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($startupPath)
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $InstallDirectory
    $shortcut.Description = 'Recover the last Codex dictation with an idle single tap'
    $shortcut.Save()
    $state.startupPath = $startupPath
}
[IO.File]::WriteAllText($statePath, ($state | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
if (-not $NoStart) { Start-Process -FilePath $exe -WorkingDirectory $InstallDirectory -WindowStyle Hidden }
Write-Output "Installed: $exe"
if ($ConfigureCodexShortcut) { Write-Output 'Quit and reopen Codex to load its Right Control dictation binding.' }
