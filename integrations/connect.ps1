# Generates local fragments only. Existing agent configuration is never opened.
param([ValidateSet("codex","claude","gemini","opencode","all")][string]$Tool="all")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'peek.exe'
if (!(Test-Path -LiteralPath $exe)) { $exe = Join-Path $root 'dist\peek.exe' }
if (!(Test-Path -LiteralPath $exe)) { throw 'Build UasgePeek first.' }
$path = $exe.Replace('\','/')
if ($path -match '[$%&!^'']' -or $path.Contains([char]96)) { throw 'Use a directory without shell variables or special characters.' }
$target = Join-Path $root 'build\connections'
New-Item -ItemType Directory -Force $target | Out-Null
$events = [ordered]@{
    codex = @('SessionStart','UserPromptSubmit','Stop','Interrupt','SessionEnd')
    claude = @('SessionStart','UserPromptSubmit','Stop','StopFailure','SessionEnd')
    gemini = @('SessionStart','BeforeAgent','BeforeModel','AfterAgent','SessionEnd')
}
$utf8 = New-Object System.Text.UTF8Encoding($false)
foreach ($key in $events.Keys) {
    if ($Tool -notin @('all',$key)) { continue }
    $fragment = [ordered]@{ hooks = [ordered]@{} }
    $command = @{ type='command'; command=('"{0}" hook {1}' -f $path,$key) }
    foreach ($event in $events[$key]) {
        $fragment.hooks[$event] = @(@{ hooks = @($command) })
    }
    if ($key -eq 'claude') { $fragment.statusLine = $command }
    $file = Join-Path $target "$key.json"
    [IO.File]::WriteAllText($file,($fragment | ConvertTo-Json -Depth 10),$utf8)
    Write-Output $file
}
if ($Tool -in @('all','opencode')) {
    $out = Join-Path $target 'opencode'
    New-Item -ItemType Directory -Force $out | Out-Null
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'opencode.mjs'))
    [IO.File]::WriteAllText((Join-Path $out 'index.mjs'),$source.Replace('__PEEK_EXE__',$path),$utf8)
    Copy-Item (Join-Path $PSScriptRoot 'package.json') $out -Force
    $file = Join-Path $target 'opencode.json'
    [IO.File]::WriteAllText($file,(@{plugins=@($out.Replace('\','/'))} | ConvertTo-Json),$utf8)
    Write-Output $file
}
