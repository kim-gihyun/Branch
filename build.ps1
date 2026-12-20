param([switch]$SignRelease)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet run --project tests/Checks.csproj -c Release
    if ($LASTEXITCODE) { throw 'Checks failed.' }
    $out = Join-Path $PSScriptRoot 'dist'
    $target = Join-Path $out 'win-x64'
    dotnet publish src/Branch.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $target
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $files = @('LICENSE','src/Inter-OFL.txt','docs/Quickstart.txt')
    foreach ($file in $files) { Copy-Item -LiteralPath $file -Destination $target -Force }

    $assets = Get-Content src/obj/project.assets.json -Raw | ConvertFrom-Json
    foreach ($type in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
        $key = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies | Where-Object Name -eq "$type.Runtime.win-x64" | Select-Object -First 1
        if (!$key) { throw "Missing runtime pack for $type" }
        $version = $key.version.Trim('[',']').Split(',')[0].Trim()
        $relative = Join-Path $key.Name.ToLowerInvariant() $version
        $pack = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object { Join-Path $_ $relative } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (!$pack) { throw 'Runtime license folder unavailable.' }
        $license = Get-ChildItem -LiteralPath $pack -File | Where-Object Name -like 'LICENSE*' | Select-Object -First 1
        Copy-Item -LiteralPath $license.FullName -Destination (Join-Path $target "$type-LICENSE.txt") -Force
        $notices = Join-Path $pack 'THIRD-PARTY-NOTICES.TXT'
        if (Test-Path -LiteralPath $notices) {
            Copy-Item -LiteralPath $notices -Destination (Join-Path $target "$type-NOTICES.txt") -Force
        }
    }
    $include = @('Branch.exe','LICENSE','Quickstart.txt','Inter-OFL.txt','Microsoft.NETCore.App-LICENSE.txt','Microsoft.NETCore.App-NOTICES.txt','Microsoft.WindowsDesktop.App-LICENSE.txt')
    if (Test-Path (Join-Path $target 'Microsoft.WindowsDesktop.App-NOTICES.txt')) { $include += 'Microsoft.WindowsDesktop.App-NOTICES.txt' }
    $bundle = Join-Path $out 'Branch-win-x64.zip'
    Compress-Archive -LiteralPath ($include | ForEach-Object { Join-Path $target $_ }) -DestinationPath $bundle -Force
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $bundle).Hash.ToLowerInvariant()
    "$hash  Branch-win-x64.zip" | Set-Content -Encoding Ascii (Join-Path $out 'SHA256SUMS.txt')
    if ($SignRelease) {
        $keyName = 'Branch.GitHub.Release.1'
        if (![System.Security.Cryptography.CngKey]::Exists($keyName)) { throw 'Release signing key not available on this account.' }
        $key = [System.Security.Cryptography.CngKey]::Open($keyName)
        $signer = [System.Security.Cryptography.ECDsaCng]::new($key)
        try {
            $exe = Join-Path $target 'Branch.exe'
            $version = ([version](Get-Item $exe).VersionInfo.FileVersion).ToString(3)
            $digest = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
            $payload = [Text.Encoding]::ASCII.GetBytes("Branch-win-x64" + [char]10 + $version + [char]10 + $digest + [char]10)
            $signature = $signer.SignData($payload, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
            $sig = Join-Path $out 'Branch-win-x64.sig'
            [Convert]::ToBase64String($signature) | Set-Content -Encoding Ascii $sig
            dotnet run --project tests/Checks.csproj -c Release --no-build -- $exe $sig $version
            if ($LASTEXITCODE) { throw 'Update signature check failed.' }
        } finally { $signer.Dispose(); $key.Dispose() }
    }
    Write-Output $bundle
} finally {
    Pop-Location
}
