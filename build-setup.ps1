param([switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = $PSScriptRoot
$taskFramework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$taskApp = Join-Path $taskRoot 'release\DeskShelf.exe'
if (-not (Test-Path -LiteralPath $taskApp)) { throw 'Run build.ps1 first.' }
$taskVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($taskApp)
$taskVersionLabel = $taskVersion.FileMajorPart.ToString() + '.' + $taskVersion.FileMinorPart + $(if($taskVersion.FileBuildPart -gt 0){'.'+$taskVersion.FileBuildPart}else{''})
$taskInstaller = Join-Path $taskRoot ('DeskShelf-Setup-v' + $taskVersionLabel + '.exe')
$taskAssembly = Join-Path $taskRoot 'installer\GeneratedVersion.cs'
[System.IO.File]::WriteAllText($taskAssembly, ('[assembly: System.Reflection.AssemblyTitle("DeskShelf 安装")][assembly: System.Reflection.AssemblyVersion("' + $taskVersion.FileVersion + '")]'), [System.Text.UTF8Encoding]::new($false))
$taskArgs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output','/codepage:65001',('/out:' + $taskInstaller),('/win32icon:' + (Join-Path $taskRoot 'src\DeskShelf.ico')),('/win32manifest:' + (Join-Path $taskRoot 'src\app.manifest')))
foreach ($item in @(@('release\DeskShelf.exe','App'),@('release\DeskShelf.exe.config','Config'),@('release\使用说明.md','Readme'),@('src\DeskShelf.ico','Icon'),@('installer\SetupWindow.xaml','Window'))) { $taskArgs += '/resource:' + (Join-Path $taskRoot $item[0]) + ',DeskShelf.Setup.' + $item[1] }
foreach ($taskRef in @('System.dll','System.Core.dll','System.Xaml.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')) { $taskArgs += '/reference:' + (Join-Path $taskFramework $taskRef) }
$taskArgs += (Join-Path $taskRoot 'installer\Setup.cs'),(Join-Path $taskRoot 'src\FocusVisuals.cs'),$taskAssembly
& (Join-Path $taskFramework 'csc.exe') @taskArgs
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
if ($Test) {
    $taskQa = Join-Path $taskRoot ('qa\installer-v' + $taskVersionLabel)
    $taskProcess = Start-Process -FilePath $taskInstaller -ArgumentList @('--self-test',('"' + $taskQa + '"')) -WindowStyle Hidden -PassThru -Wait
    Get-Content -LiteralPath (Join-Path $taskQa 'setup-test-report.txt')
    if ($taskProcess.ExitCode -ne 0) { throw 'Installer tests failed.' }
}
Write-Output ('Installer: ' + $taskInstaller)
$taskPortable = Join-Path $taskRoot ('DeskShelf-v' + $taskVersionLabel + '-便携版.zip')
Compress-Archive -LiteralPath $taskApp,(Join-Path $taskRoot 'release\DeskShelf.exe.config'),(Join-Path $taskRoot 'release\使用说明.md') -DestinationPath $taskPortable -Force
Write-Output ('Portable: ' + $taskPortable)
& (Join-Path $taskRoot 'organize-versions.ps1') -Version $taskVersionLabel -Preview
& (Join-Path $taskRoot 'organize-versions.ps1') -Version $taskVersionLabel
