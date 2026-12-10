# Prints the path of a GameWatch.exe built from this exact source: the one a release ships in bin\, one built
# into $OutDir earlier, or a new build there.
param([Parameter(Mandatory)][string]$OutDir)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'GameWatch.cs'
$hash = (Get-FileHash $source -Algorithm SHA256).Hash.Substring(0, 12)
$shipped = Join-Path $PSScriptRoot "bin\GameWatch-$hash.exe"
if (Test-Path $shipped) { return $shipped }
$exe = Join-Path $OutDir "GameWatch-$hash.exe"
if (-not (Test-Path $exe)) {
    New-Item -ItemType Directory -Force $OutDir | Out-Null
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    # Several sessions can start at once: each builds its own file, the first to finish wins.
    $temp = Join-Path $OutDir "build-$PID.exe"
    $log = & $csc /nologo /optimize /target:exe "/out:$temp" $source
    if ($LASTEXITCODE -ne 0) { throw "GameWatch.cs did not compile: $log" }
    try { [IO.File]::Move($temp, $exe) } catch { Remove-Item $temp -Force; if (-not (Test-Path $exe)) { throw } }
}
$exe
