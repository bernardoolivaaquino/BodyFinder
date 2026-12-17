<#
  Builds Body Finder and packages a release zip for GitHub / CKAN.

    .\build.ps1                       # build + zip into dist\
    .\build.ps1 -Install              # also copy into your KSP GameData
    .\build.ps1 -KspPath "D:\KSP"     # use another KSP install for references

  Needs only Windows' built-in .NET Framework C# compiler (no SDK).
#>
param(
    [string]$KspPath = "B:\SteamLibrary\steamapps\common\Kerbal Space Program",
    [switch]$Install
)
$ErrorActionPreference = "Stop"
$root    = $PSScriptRoot
$managed = Join-Path $KspPath "KSP_x64_Data\Managed"
$modDir  = Join-Path $root "GameData\BodyFinder"
$src     = Join-Path $root "src\BodyFinder.cs"
$csc     = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path "$managed\Assembly-CSharp.dll")) { throw "KSP not found at $KspPath" }

# --- version: the .version file and the assembly version must agree
$v = (Get-Content "$modDir\BodyFinder.version" -Raw | ConvertFrom-Json).VERSION
$version = "$($v.MAJOR).$($v.MINOR).$($v.PATCH)"
$code = Get-Content $src -Raw
if ($code -notmatch [regex]::Escape("AssemblyVersion(""$version.0"")")) {
    throw "Version mismatch: BodyFinder.version says $version but AssemblyVersion in src\BodyFinder.cs differs."
}
if ($code -notmatch [regex]::Escape("KSPAssembly(""BodyFinder"", $($v.MAJOR), $($v.MINOR), $($v.PATCH))")) {
    throw "Version mismatch: KSPAssembly attribute in src\BodyFinder.cs is not $version."
}

# --- compile
New-Item -ItemType Directory -Force "$modDir\Plugins" | Out-Null
$refs = @("mscorlib.dll","System.dll","System.Core.dll","Assembly-CSharp.dll","Assembly-CSharp-firstpass.dll") +
        (Get-ChildItem $managed -Filter "UnityEngine*.dll" | Select-Object -ExpandProperty Name)
if (Test-Path "$managed\netstandard.dll") { $refs += "netstandard.dll" }
$refArgs = $refs | ForEach-Object { "/r:$managed\$_" }
& $csc /nologo /nostdlib+ /noconfig /target:library /optimize+ "/out:$modDir\Plugins\BodyFinder.dll" @refArgs $src
if ($LASTEXITCODE -ne 0) { throw "Compile failed" }

# --- package: zip root holds GameData\BodyFinder\..., which is what CKAN expects
Copy-Item (Join-Path $root "LICENSE") "$modDir\LICENSE.txt" -Force
Get-ChildItem $modDir -Recurse -Directory -Filter PluginData | Remove-Item -Recurse -Force
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null
$zip = Join-Path $dist "BodyFinder-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }
# Not Compress-Archive: on Windows PowerShell 5.1 it writes "\" into entry names,
# which breaks extraction on Linux/macOS and in CKAN's indexer.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in Get-ChildItem (Join-Path $root "GameData") -Recurse -File) {
        $entry = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $archive.Dispose() }
Write-Host "Built $zip"

if ($Install) {
    $target = Join-Path $KspPath "GameData\BodyFinder"
    New-Item -ItemType Directory -Force "$target\Plugins" | Out-Null
    Copy-Item "$modDir\Plugins\BodyFinder.dll" "$target\Plugins\" -Force
    Copy-Item "$modDir\BodyFinder.version", "$modDir\README.txt", "$modDir\LICENSE.txt" $target -Force
    Write-Host "Installed to $target (your saved window settings were kept)"
}
