# Build a player zip and a clean source snapshot. Never archive the working tree recursively.
param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$CecilPackage,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts')
)
$ErrorActionPreference='Stop'
$version='1.0.0'
$prefix="DuperyCasebook-v$version"
$build=[IO.Path]::GetFullPath($OutputDirectory)
$release=Join-Path $build 'release'
[IO.Directory]::CreateDirectory($release) | Out-Null
& "$PSScriptRoot\Build.ps1" -GamePath $GamePath -CecilPackage $CecilPackage -OutputDirectory $build
$exe=Join-Path $build 'DuperyCasebook.exe'
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -ne "$version.0") {throw 'Unexpected release version'}
dotnet run --project "$PSScriptRoot\tests\Tests.csproj" --artifacts-path "$build\tests"
if ($LASTEXITCODE -ne 0) { throw 'History tests failed.' }
& "$PSScriptRoot\tests\Installer.Tests.ps1" -GamePath $GamePath -Installer $exe

$files=@(
    '.gitignore','.gitattributes','.github/ISSUE_TEMPLATE/bug_report.md',
    'Build.ps1','Release.ps1','README.md','CHANGELOG.md','LICENSE','THIRD-PARTY-NOTICES.txt',
    'setup/app.manifest','setup/Icon.ps1','setup/SetupWindow.cs','setup/Program.cs',
    'setup/Steam.cs','setup/Package.cs','setup/GamePatch.cs',
    'src/Actions.cs','src/Archive.cs','src/Effects.cs','src/History.cs','src/HoverDriver.cs',
    'src/Journal.cs','src/Pages.cs','src/Paper.cs','src/Signals.cs','src/World.cs',
    'tests/Tests.csproj','tests/Program.cs','tests/Stubs.cs','tests/Installer.Tests.ps1',
    'docs/开发.md','docs/玩家说明.txt','docs/images/setup.png','docs/images/balance-chain.png',
    'docs/images/mine-chain.png','docs/images/pointer-journal-1600.png','docs/images/pointer-replay-1600.png'
)
$source=[ordered]@{}
foreach ($file in $files) {
    $path=Join-Path $PSScriptRoot $file
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $file" }
    $source["$prefix/$file"]=$path
}
foreach ($section in @('src','setup')) {
    foreach ($item in Get-ChildItem -LiteralPath "$PSScriptRoot\$section" -Filter '*.cs' -File) {
        if ("$section/$($item.Name)" -notin $files) { throw "Unlisted source file: $($item.Name)" }
    }
}
$guide=Join-Path $build 'README.txt'
[IO.File]::WriteAllText($guide,[IO.File]::ReadAllText("$PSScriptRoot\docs\玩家说明.txt").Replace("`r`n","`n").Replace("`n","`r`n"),[Text.UTF8Encoding]::new($true))
$player=[ordered]@{
    'DuperyCasebook.exe'=$exe
    'README.txt'=$guide
    'LICENSE'="$PSScriptRoot\LICENSE"
    'THIRD-PARTY-NOTICES.txt'="$PSScriptRoot\THIRD-PARTY-NOTICES.txt"
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Write-CasebookZip([string]$Name,[Collections.IDictionary]$Items) {
    $dest=Join-Path $release $Name
    $stage="$dest.$([guid]::NewGuid().ToString('N')).stage"
    try {
        $archive=[IO.Compression.ZipFile]::Open($stage,[IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($item in $Items.GetEnumerator()) {
                $entry=$archive.CreateEntry($item.Key,[IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime=[DateTimeOffset]::new(2026,12,13,0,0,0,[TimeSpan]::Zero)
                $inputFile=[IO.File]::OpenRead($item.Value)
                try {
                    $outputFile=$entry.Open()
                    try { $inputFile.CopyTo($outputFile) } finally { $outputFile.Dispose() }
                } finally { $inputFile.Dispose() }
            }
        } finally { $archive.Dispose() }
        $archive=[IO.Compression.ZipFile]::OpenRead($stage)
        try {
            if ($archive.Entries.Count -ne $Items.Count) { throw 'Archive count mismatch.' }
            foreach ($item in $Items.GetEnumerator()) {
                $stream=$archive.GetEntry($item.Key).Open()
                try {
                    if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $item.Value).Hash) {
                        throw "Archive mismatch $($item.Key)"
                    }
                } finally { $stream.Dispose() }
            }
        } finally { $archive.Dispose() }
        if ([IO.File]::Exists($dest)) { [IO.File]::Move($stage,$dest,$true) }
        else { [IO.File]::Move($stage,$dest) }
    } finally { if ([IO.File]::Exists($stage)) { [IO.File]::Delete($stage) } }
    return (Get-FileHash -LiteralPath $dest).Hash.ToLowerInvariant()+'  '+$Name
}
$checks=@(
    Write-CasebookZip "$prefix-windows.zip" $player
    Write-CasebookZip "$prefix-source.zip" $source
)
[IO.File]::WriteAllLines("$release\SHA256SUMS.txt",[string[]]$checks,[Text.Encoding]::ASCII)
$checks
