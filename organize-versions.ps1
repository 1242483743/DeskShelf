param([string]$Version, [switch]$Preview)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path -LiteralPath $PSScriptRoot).Path.TrimEnd('\')
$taskRootPrefix = $taskRoot + '\'
$taskArchive = Join-Path $taskRoot '旧版本'
$taskRelease = Join-Path $taskRoot 'release'

function Get-VersionNumber([string]$taskValue) {
    if ($taskValue -notmatch '^\d+\.\d+(?:\.\d+){0,2}$') { throw ('Invalid release version: ' + $taskValue) }
    $taskParsed = [version]$taskValue
    return [version]::new($taskParsed.Major, $taskParsed.Minor, [Math]::Max(0, $taskParsed.Build), [Math]::Max(0, $taskParsed.Revision))
}
function Get-VersionLabel([version]$taskValue) {
    if ($taskValue.Revision -gt 0) { return $taskValue.ToString(4) }
    if ($taskValue.Build -gt 0) { return $taskValue.ToString(3) }
    return $taskValue.ToString(2)
}
if ([string]::IsNullOrWhiteSpace($Version)) {
    $taskSource = [IO.File]::ReadAllText((Join-Path $taskRoot 'src\Program.cs'))
    $taskMatch = [regex]::Match($taskSource, 'AssemblyVersion\s*\(\s*"(\d+(?:\.\d+){1,3})"\s*\)')
    if (-not $taskMatch.Success) { throw 'Cannot determine the current DeskShelf version.' }
    $Version = $taskMatch.Groups[1].Value
}
$taskCurrentVersion = Get-VersionNumber $Version
$taskCurrentLabel = Get-VersionLabel $taskCurrentVersion

function Assert-ProjectPath([string]$taskPath) {
    $taskFull = [IO.Path]::GetFullPath($taskPath)
    if (-not $taskFull.StartsWith($taskRootPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw ('Path is outside the project: ' + $taskFull) }
    $taskParent = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($taskFull))
    while ($null -ne $taskParent -and ($taskParent.FullName -eq $taskRoot -or $taskParent.FullName.StartsWith($taskRootPrefix, [StringComparison]::OrdinalIgnoreCase))) {
        if ($taskParent.Exists -and ($taskParent.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw ('Refusing an archive path through a directory link: ' + $taskParent.FullName) }
        $taskParent = $taskParent.Parent
    }
    return $taskFull
}
function Get-ArtifactVersion([string]$taskName) {
    if ($taskName -match '^DeskShelf-Setup-v(\d+\.\d+(?:\.\d+){0,2})\.exe$') { return Get-VersionNumber $Matches[1] }
    if ($taskName -match '^DeskShelf-v(\d+\.\d+(?:\.\d+){0,2})(?:-[^\\/:*?"<>|]+)?\.zip$') { return Get-VersionNumber $Matches[1] }
    return $null
}
$taskMoves = [Collections.Generic.List[object]]::new()
function Add-ArtifactMove([string]$taskSource, [string]$taskDestination, [string]$taskAction) {
    $taskSource = Assert-ProjectPath ((Resolve-Path -LiteralPath $taskSource).Path)
    $taskDestination = Assert-ProjectPath $taskDestination
    $taskFile = Get-Item -LiteralPath $taskSource
    if ($taskFile.PSIsContainer -or ($taskFile.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw ('Expected an ordinary release file: ' + $taskSource) }
    $taskMoves.Add([pscustomobject]@{ Source=$taskSource; Destination=$taskDestination; Action=$taskAction })
}

# Preflight the entire plan before moving anything. Existing archives are never replaced.
foreach ($taskFile in @(Get-ChildItem -LiteralPath $taskRoot -File)) {
    $taskArtifactVersion = Get-ArtifactVersion $taskFile.Name
    if ($null -ne $taskArtifactVersion -and $taskArtifactVersion -lt $taskCurrentVersion) {
        $taskKind = if ($taskFile.Extension -eq '.exe') { 'installers' } else { 'portable' }
        Add-ArtifactMove $taskFile.FullName (Join-Path (Join-Path $taskArchive $taskKind) $taskFile.Name) 'Archived'
    }
}
if (Test-Path -LiteralPath $taskRelease) {
    foreach ($taskFile in @(Get-ChildItem -LiteralPath $taskRelease -File)) {
        $taskArtifactVersion = Get-ArtifactVersion $taskFile.Name
        if ($null -eq $taskArtifactVersion) { continue }
        if ($taskArtifactVersion -lt $taskCurrentVersion) { Add-ArtifactMove $taskFile.FullName (Join-Path (Join-Path $taskArchive 'release-copies') $taskFile.Name) 'Archived' }
        elseif ($taskArtifactVersion -eq $taskCurrentVersion) { Add-ArtifactMove $taskFile.FullName (Join-Path $taskRoot $taskFile.Name) 'Current' }
    }
}
foreach ($taskMove in $taskMoves) {
    if (Test-Path -LiteralPath $taskMove.Destination) { throw ('Target already exists; nothing has been moved: ' + $taskMove.Destination) }
}
foreach ($taskName in @(('DeskShelf-Setup-v' + $taskCurrentLabel + '.exe'), ('DeskShelf-v' + $taskCurrentLabel + '-便携版.zip'))) {
    $taskExpected = Join-Path $taskRoot $taskName
    if (-not (Test-Path -LiteralPath $taskExpected) -and -not @($taskMoves | Where-Object { $_.Destination -eq $taskExpected }).Count) { throw ('Build both current packages before archiving older releases: ' + $taskExpected) }
}
foreach ($taskMove in $taskMoves) {
    if ($Preview) { Write-Output ('Would move: ' + $taskMove.Source + ' -> ' + $taskMove.Destination); continue }
    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($taskMove.Destination)) -Force | Out-Null
    Move-Item -LiteralPath $taskMove.Source -Destination $taskMove.Destination
    Write-Output ($taskMove.Action + ': ' + $taskMove.Destination)
}
Write-Output ('Current version at project root: ' + $taskCurrentLabel)
