param(
    [string]$Dotnet = "dotnet",
    [string]$Compiler = "$env:LOCALAPPDATA\InnoSetup7\ISCC.exe"
)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    $project = 'src\CovertiArch.App\CovertiArch.App.csproj'
    $version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version
    $publish = 'artifacts\publish\win-x64'
    $release = 'artifacts\release'
    $name = "CovertiArch-$version-win-x64"
    & $Dotnet build CovertiArch.slnx -c Release
    if ($LASTEXITCODE) { throw 'Build failed' }
    & $Dotnet test CovertiArch.slnx -c Release --no-build
    if ($LASTEXITCODE) { throw 'Tests failed' }
    & $Dotnet publish $project -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $publish
    if ($LASTEXITCODE) { throw 'Publish failed' }

    New-Item -ItemType Directory -Force -Path $release, "$publish\notices" | Out-Null
    $assets = Get-Content 'src\CovertiArch.App\obj\project.assets.json' -Raw | ConvertFrom-Json
    $cache = $assets.project.restore.packagesPath
    $packs = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    Copy-Item "$PSScriptRoot\PDFsharp-LICENSE.txt" "$publish\notices"
    foreach ($id in 'magick.net-q8-anycpu','communitytoolkit.mvvm','microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64',
        'microsoft.extensions.logging.abstractions','microsoft.extensions.dependencyinjection.abstractions') {
        $folder = ($assets.libraries.PSObject.Properties | Where-Object Name -Like "$id/*").Value.path
        if (!$folder) {
            $range = ($packs | Where-Object name -EQ $id).version
            if (!$range) { throw "Missing package version for $id" }
            $folder = "$id\$($range.TrimStart('[').Split(',')[0])"
        }
        $files = Get-ChildItem "$cache\$folder" -File | Where-Object Name -Match 'license|notice'
        if (!$files) { throw "Missing notices for $id" }
        foreach ($file in $files) {
            Copy-Item $file.FullName "$publish\notices\$id-$($file.Name)"
        }
    }
    & $Compiler /Qp "/DAppVersion=$version" "$PSScriptRoot\CovertiArch.iss"
    if ($LASTEXITCODE) { throw 'Installer compilation failed' }
    Compress-Archive -Path "$publish\CovertiArch.App.exe","$publish\notices" `
        -DestinationPath "$release\$name-Portable.zip" -Force
    Get-FileHash "$release\$name-Setup.exe","$release\$name-Portable.zip" |
        ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } |
        Set-Content "$release\$name-SHA256.txt" -Encoding ascii
} finally {
    Pop-Location
}
