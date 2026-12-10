# Builds dist\game-pause-<version>.zip: the plugin with its watcher already compiled, and a checksum beside it.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = (Get-Content "$root\.claude-plugin\plugin.json" -Raw | ConvertFrom-Json).version
$dist = "$root\dist"
$plugin = "$dist\game-pause"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory $plugin | Out-Null

foreach ($item in '.claude-plugin', 'hooks', 'types', 'watcher', 'README.md', 'LICENSE') {
    Copy-Item "$root\$item" $plugin -Recurse
}
foreach ($generated in '.claude-plugin\types', 'watcher\bin') {
    if (Test-Path "$plugin\$generated") { Remove-Item "$plugin\$generated" -Recurse -Force }
}
$exe = & "$plugin\watcher\build.ps1" -OutDir "$plugin\watcher\bin"

$zip = "$dist\game-pause-$version.zip"
# Not Compress-Archive: in Windows PowerShell it stores paths with backslashes.
& "$env:WINDIR\System32\tar.exe" -a -c -f $zip -C $dist game-pause
if ($LASTEXITCODE -ne 0) { throw 'the zip could not be written' }
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText("$zip.sha256", "$hash  $(Split-Path $zip -Leaf)`n")
"Built $zip with $(Split-Path $exe -Leaf)"
