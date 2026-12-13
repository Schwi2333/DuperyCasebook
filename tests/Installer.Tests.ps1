# The game path is read-only. Every mutating command targets a fresh sandbox.
param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$Installer = (Join-Path $PSScriptRoot '..\artifacts\DuperyCasebook.exe')
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Installer).Path
$managed=(Resolve-Path -LiteralPath (Join-Path $GamePath 'Dupery_Data\Managed')).Path
$original='0F69CB365C8501CE719C31F00F572F834435816394F7B316F7831B7C1A58CE92'
$patched='44EBD5CDEE51A70B1B8DD61D8FA0C7559CEE0CF875BE891F62F74CF13B47CF2E'
$master=Join-Path $managed 'Assembly-CSharp.dll'
function Get-CasebookHash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
if ((Get-CasebookHash $master) -ne $original) { $master+='.dupery-history-27293185.original' }
if ((Get-CasebookHash $master) -ne $original) { throw 'Missing verified stock assembly.' }
$root=[IO.Path]::GetDirectoryName($exe)
$id='DuperyCasebook-'+[guid]::NewGuid().ToString('N')
$lab=Join-Path $root $id
$steam=Join-Path $lab 'Steam'
$library=Join-Path $lab ('Library '+[char]0x6e38+[char]0x620f+' [2]')
$steamApps=Join-Path $library 'steamapps'
$game=Join-Path $steamApps 'common\Dupery Test'
$copy=Join-Path $game 'Dupery_Data\Managed'
$target=Join-Path $copy 'Assembly-CSharp.dll'
$backup=$target+'.dupery-history-27293185.original'
$helper=Join-Path $copy 'DuperyHistoryMod.dll'
$stamp=Join-Path $copy 'DuperyHistoryMod.install.json'
$utf=[Text.UTF8Encoding]::new($false)
function Assert-Casebook([bool]$Condition,[string]$Label) {
    if (!$Condition) { throw "FAIL $Label" }
    Write-Output "PASS $Label"
}
function Invoke-Casebook([string]$Action,[bool]$Failure=$false,[bool]$Direct=$false) {
    $scope=if ($Direct) { '--game "'+$game+'"' } else { '--steam "'+$steam+'"' }
    $info=[Diagnostics.ProcessStartInfo]::new($exe,'--'+$Action+' '+$scope)
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    $info.StandardOutputEncoding=[Text.Encoding]::UTF8
    $p=[Diagnostics.Process]::Start($info)
    try {
        if (!$p.WaitForExit(20000)) { throw "Installer timeout $Action" }
        $msg=$p.StandardOutput.ReadToEnd()+$p.StandardError.ReadToEnd()
        if (($p.ExitCode -ne 0) -ne $Failure) { throw "Unexpected result $Action ($($p.ExitCode)) $msg" }
        if (!$Failure -and !$msg.Contains($game)) { throw "Wrong path $msg" }
    } finally { $p.Dispose() }
}
if (Test-Path -LiteralPath $lab) { throw 'Refusing existing sandbox.' }
[IO.Directory]::CreateDirectory($lab) | Out-Null
try {
    [IO.Directory]::CreateDirectory("$steam\steamapps") | Out-Null
    [IO.Directory]::CreateDirectory($copy) | Out-Null
    [IO.File]::WriteAllText("$game\Dupery.exe",'test sentinel')
    [IO.File]::Copy($master,$target)
    [IO.File]::WriteAllText("$steamApps\appmanifest_3845070.acf",('"AppState"'+"`n{`n"+'"appid" "3845070"'+"`n"+'"installdir" "Dupery Test"'+"`n}"),$utf)
    $escaped=$library.Replace('\','\\')
    [IO.File]::WriteAllText("$steam\steamapps\libraryfolders.vdf",('"libraryfolders"'+"`n{`n"+'"1"'+"`n{`n"+'"path" "'+$escaped+'"'+"`n}`n}"),$utf)
    Invoke-Casebook status
    Invoke-Casebook install $true
    Assert-Casebook (!(Test-Path -LiteralPath $backup)) 'Unicode Steam library, custom ACF directory, incomplete install refused'
    Get-ChildItem -LiteralPath $managed -Filter '*.dll' -File | Where-Object {
        $_.Name -notin @('Assembly-CSharp.dll','DuperyHistoryMod.dll')
    } | Copy-Item -Destination $copy
    $lock=[IO.File]::Open($target,'Open','Read','Read')
    try { Invoke-Casebook install $true } finally { $lock.Dispose() }
    Assert-Casebook (((Get-CasebookHash $target) -eq $original) -and !(Test-Path -LiteralPath $helper) -and
        !(Test-Path -LiteralPath $backup) -and !(Test-Path -LiteralPath $stamp)) 'rollback on locked last file'
    Invoke-Casebook install
    $expectedHelper=Get-CasebookHash $helper
    $manifest=Get-Content -LiteralPath $stamp -Raw | ConvertFrom-Json
    Assert-Casebook (((Get-CasebookHash $backup) -eq $original) -and ((Get-CasebookHash $target) -eq $patched) -and
        ($manifest.helper -eq $expectedHelper)) 'local installation and exact patch'
    $time=[IO.File]::GetLastWriteTimeUtc($target)
    Invoke-Casebook install $false $true
    Assert-Casebook ([IO.File]::GetLastWriteTimeUtc($target) -eq $time) 'repeat install does not rewrite game'
    $cleanHelper=[IO.File]::ReadAllBytes($helper)
    [IO.File]::WriteAllText($helper,'unrelated change')
    Invoke-Casebook install $true
    Invoke-Casebook uninstall $true
    Assert-Casebook ([IO.File]::ReadAllText($helper) -eq 'unrelated change') 'foreign mod protected'
    [IO.File]::WriteAllBytes($helper,$cleanHelper)
    [IO.File]::WriteAllText($backup,'bad copy')
    Invoke-Casebook uninstall $true
    Assert-Casebook ((Get-CasebookHash $target) -eq $patched) 'damaged backup refused'
    [IO.File]::Copy($master,$backup,$true)
    [IO.File]::WriteAllText($target,'new Steam build')
    Invoke-Casebook install $true
    Invoke-Casebook uninstall $true
    Assert-Casebook ([IO.File]::ReadAllText($target) -eq 'new Steam build') 'future build left intact'
    [IO.File]::Copy($master,$target,$true)
    Invoke-Casebook install
    Assert-Casebook ((Get-CasebookHash $target) -eq $patched) 'repair after Steam file verification'
    $lock=[IO.File]::Open($stamp,'Open','Read','Read')
    try { Invoke-Casebook uninstall $true } finally { $lock.Dispose() }
    Assert-Casebook (((Get-CasebookHash $target) -eq $patched) -and ((Get-CasebookHash $helper) -eq $expectedHelper)) 'uninstall rollback'
    Invoke-Casebook uninstall
    Invoke-Casebook uninstall
    Assert-Casebook (((Get-CasebookHash $target) -eq $original) -and ((Get-CasebookHash $backup) -eq $original) -and
        !(Test-Path -LiteralPath $helper) -and !(Test-Path -LiteralPath $stamp)) 'uninstall, repeat, retain stock backup'
    [IO.File]::WriteAllText("$steam\steamapps\libraryfolders.vdf",('"1" "'+$escaped+'"'),$utf)
    Invoke-Casebook status
    $second=Join-Path $steam 'steamapps\common\Dupery'
    [IO.Directory]::CreateDirectory("$second\Dupery_Data\Managed") | Out-Null
    [IO.File]::Copy($master,"$second\Dupery_Data\Managed\Assembly-CSharp.dll")
    [IO.File]::WriteAllText("$second\Dupery.exe",'test sentinel')
    Invoke-Casebook install $true
    Assert-Casebook (((Get-CasebookHash $target) -eq $original) -and !(Test-Path -LiteralPath "$second\Dupery_Data\Managed\DuperyHistoryMod.dll")) 'legacy library layout and ambiguous copies'
    $stages=@(Get-ChildItem -LiteralPath $copy -Filter '*.stage' -Force)
    Assert-Casebook ($stages.Count -eq 0) 'no leftover stages'
} finally {
    $actual=(Resolve-Path -LiteralPath $lab).Path
    if ($actual -ne [IO.Path]::Combine($root,$id) -or $id -notmatch '^DuperyCasebook-[0-9a-f]{32}$' -or
        ((Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        @(Get-ChildItem -LiteralPath $lab -Force -Recurse -Attributes ReparsePoint).Count) { throw 'Unexpected test path. Cleanup skipped.' }
    Remove-Item -LiteralPath $actual -Force -Recurse
}
