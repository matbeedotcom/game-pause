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
Compress-Archive $plugin $zip
"$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii
"Built $zip with $(Split-Path $exe -Leaf)"
