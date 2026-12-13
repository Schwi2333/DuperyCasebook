# Developer build only. The released installer is standalone and works offline.
param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$CecilPackage,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts')
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path (Resolve-Path -LiteralPath $GamePath).Path 'Dupery_Data\Managed'
$original = '0F69CB365C8501CE719C31F00F572F834435816394F7B316F7831B7C1A58CE92'
$main = Join-Path $managed 'Assembly-CSharp.dll'
if ((Get-FileHash -LiteralPath $main).Hash -ne $original) {
    $main += '.dupery-history-27293185.original'
    if (!(Test-Path -LiteralPath $main) -or (Get-FileHash -LiteralPath $main).Hash -ne $original) {
        throw 'Expected a clean local Steam installation of Dupery 1.0.17 (27293185).'
    }
}
$version = (dotnet --version).Trim()
$sdk = dotnet --list-sdks | Where-Object { $_.StartsWith("$version [") } | Select-Object -First 1
if (!$sdk -or ([int]$version.Split('.')[0] -lt 10)) { throw 'Requires .NET SDK 10 or later.' }
$compiler = Join-Path ($sdk.Split('[')[-1].TrimEnd(']')) "$version\Roslyn\bincore\csc.dll"
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$work = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) 'obj'
[IO.Directory]::CreateDirectory($work) | Out-Null
if (!$CecilPackage) {
    $CecilPackage = Join-Path $work 'mono.cecil.0.10.4.nupkg'
    if (!(Test-Path -LiteralPath $CecilPackage)) {
        Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/mono.cecil/0.10.4/mono.cecil.0.10.4.nupkg' -OutFile $CecilPackage
    }
}
if ((Get-FileHash -LiteralPath $CecilPackage).Hash -ne '3451A4A112A81BE0BF76B8DC2BCA396ACDF0455D80C8961E7903CE1FB35C2A9A') {
    throw 'Mono.Cecil package checksum mismatch.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$cecil = Join-Path $work 'Mono.Cecil.dll'
$package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $CecilPackage).Path)
try {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($package.GetEntry('lib/net35/Mono.Cecil.dll'),$cecil,$true)
} finally { $package.Dispose() }
if ((Get-FileHash -LiteralPath $cecil).Hash -ne '7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6') {
    throw 'Unexpected Cecil payload.'
}
. (Join-Path $PSScriptRoot 'setup\Icon.ps1')
$icon = Join-Path $work 'Casebook.ico'
New-CasebookIcon $icon
$flags = @('/nologo','/nostdlib+','/deterministic+','/optimize+','/utf8output','/codepage:65001')
$mod = Join-Path $work 'DuperyHistoryMod.dll'
$gameLibs = @('mscorlib','netstandard','System','System.Core','System.Runtime.Serialization','System.Xml',
    'UnityEngine.CoreModule','UnityEngine.UIModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule',
    'UnityEngine.JSONSerializeModule','UnityEngine.UI','Unity.TextMeshPro','Unity.InputSystem')
$refs = $gameLibs | ForEach-Object { '/reference:' + (Join-Path $managed ($_ + '.dll')) }
$sources = (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File | Sort-Object Name).FullName
dotnet $compiler @flags /target:library "/out:$mod" @refs @sources
if ($LASTEXITCODE -ne 0) { throw 'Mod compilation failed.' }
$exe = Join-Path $work 'DuperyCasebook.exe'
$systemLibs = @('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Runtime.Serialization','System.Xml')
$framework = $systemLibs | ForEach-Object { '/reference:' + (Join-Path $fx ($_ + '.dll')) }
$setup = (Get-ChildItem -LiteralPath "$PSScriptRoot\setup" -Filter '*.cs' -File | Sort-Object Name).FullName
dotnet $compiler @flags /target:winexe /platform:anycpu "/out:$exe" "/win32manifest:$PSScriptRoot\setup\app.manifest" "/win32icon:$icon" @framework "/reference:$cecil" "/resource:$cecil,Casebook.Cecil" "/resource:$mod,Casebook.Mod" "/resource:$PSScriptRoot\THIRD-PARTY-NOTICES.txt,Casebook.Notices" "/resource:$PSScriptRoot\LICENSE,Casebook.License" @setup
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$dest = Join-Path $OutputDirectory 'DuperyCasebook.exe'
Copy-Item -LiteralPath $exe -Destination $dest -Force
Write-Output "Built $dest"
Write-Output "SHA256 $((Get-FileHash -LiteralPath $dest).Hash)"
