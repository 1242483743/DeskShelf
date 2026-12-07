param([switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = $PSScriptRoot
$taskFramework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$taskOutput = Join-Path $taskRoot 'release'
New-Item -ItemType Directory -Path $taskOutput -Force | Out-Null
$taskRefs = @('System.dll','System.Core.dll','System.Runtime.Serialization.dll','System.Xaml.dll','System.Drawing.dll','System.Windows.Forms.dll','Microsoft.VisualBasic.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
$taskArgs = @('/nologo','/target:winexe','/main:DeskShelf.Program','/platform:x64','/optimize+','/utf8output','/warn:4','/codepage:65001',('/out:' + (Join-Path $taskOutput 'DeskShelf.exe')),('/win32manifest:' + (Join-Path $taskRoot 'src\app.manifest')))
$taskArgs += '/win32icon:' + (Join-Path $taskRoot 'src\DeskShelf.ico')
$taskArgs += '/resource:' + (Join-Path $taskRoot 'src\DeskShelf.png') + ',DeskShelf.Icon.png'
$taskArgs += '/resource:' + (Join-Path $taskRoot 'src\DeskShelf.ico') + ',DeskShelf.Icon.ico'
foreach ($taskRef in $taskRefs) { $taskArgs += '/reference:' + (Join-Path $taskFramework $taskRef) }
foreach ($taskXaml in Get-ChildItem (Join-Path $taskRoot 'src') -Filter '*.xaml') { $taskArgs += '/resource:' + $taskXaml.FullName + ',DeskShelf.' + $taskXaml.Name }
$taskArgs += @(Get-ChildItem (Join-Path $taskRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
& (Join-Path $taskFramework 'csc.exe') @taskArgs
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
Copy-Item (Join-Path $taskRoot 'src\DeskShelf.exe.config') (Join-Path $taskOutput 'DeskShelf.exe.config')
Copy-Item (Join-Path $taskRoot '使用说明.md') $taskOutput
if ($Test) {
    $taskProcess = Start-Process (Join-Path $taskOutput 'DeskShelf.exe') -ArgumentList @('--self-test', ('"' + (Join-Path $taskRoot 'qa') + '"')) -WindowStyle Hidden -Wait -PassThru
    Get-Content (Join-Path $taskRoot 'qa\test-report.txt')
    if ($taskProcess.ExitCode -ne 0) { throw 'Tests failed' }
}
Write-Output ('Built: ' + (Join-Path $taskOutput 'DeskShelf.exe'))
