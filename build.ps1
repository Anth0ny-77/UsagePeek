param([switch]$Test, [switch]$Package)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    New-Item -ItemType Directory -Force build,dist | Out-Null
    $common = @('/nologo','/utf8output','/codepage:65001','/optimize+','/warnaserror+',
        '/r:Microsoft.CSharp.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    $resources = Get-ChildItem assets/*.png | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $sources = Get-ChildItem src/*.cs | ForEach-Object { $_.FullName }
    & $compiler @common /target:winexe /main:Peek.App /win32manifest:src/app.manifest /win32icon:assets/peek.ico /out:dist/UasgePeek.exe @resources @sources
    if ($LASTEXITCODE) { throw 'GUI build failed' }
    & $compiler @common /target:exe /main:Peek.Bridge /out:dist/peek.exe src\Data.cs src\Bridge.cs
    if ($LASTEXITCODE) { throw 'Bridge build failed' }
    if ($Test) {
        & $compiler @common /target:exe /define:TEST /main:Peek.Tests /win32manifest:src/app.manifest /out:build/tests.exe @resources @sources tests\Tests.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & .\build\tests.exe
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
    if ($Package) {
        Compress-Archive -Path dist/UasgePeek.exe,dist/peek.exe,integrations,docs,README.md,README.en.md,LICENSE,NOTICE.md,assets/vscode-icons-LICENSE.txt -DestinationPath build/UasgePeek-Windows.zip -Force
    }
} finally { Pop-Location }
