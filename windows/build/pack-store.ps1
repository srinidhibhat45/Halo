<#
.SYNOPSIS
    Builds the Microsoft Store edition of Halo: an .msix package to upload in Partner Center.

.DESCRIPTION
    1. dotnet publish with -p:HaloStore=true: self-contained, without the self-updater.
    2. Renders the logos and fills in store/AppxManifest.xml from store/store.json.
    3. makepri and makeappx (from the Microsoft.Windows.SDK.BuildTools package; no Windows SDK
       needed) create windows/artifacts/store/Halo-store-<version>.msix.
    The package is not signed: the Store signs it. See store/README.md.

.EXAMPLE
    ./build/pack-store.ps1 -Version 1.2.0
.EXAMPLE
    ./build/pack-store.ps1 -Version 1.2.0 -Test
    Uses a made-up identity (with the name from store.json, if any), for trying the package before a name is reserved.
#>
[CmdletBinding()]
param(
    # The Store has no pre-release versions and needs the fourth number to be 0, so it is added here.
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string] $Version,

    [switch] $Test,

    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$buildToolsVersion = '10.0.28000.3231'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$artifacts = Join-Path $root 'artifacts'
$layout = Join-Path $artifacts 'store-layout'
$output = Join-Path $artifacts 'store'

function Invoke-Checked([string] $what, [scriptblock] $command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# The first number can't be 0 in the Store.
if ($Version.StartsWith('0.')) { throw 'The Microsoft Store needs version 1.0.0 or later.' }

$store = Get-Content (Join-Path $root 'store/store.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($Test) {
    $identity = [pscustomobject]@{
        identityName = 'HaloStoreTest'; publisher = 'CN=Halo Store Test'; publisherDisplayName = 'Halo'; displayName = $(if ($store.displayName) { $store.displayName } else { 'Halo' })
    }
} else {
    $identity = $store
    $missing = @('identityName', 'publisher', 'publisherDisplayName', 'displayName' | Where-Object { -not $identity.$_ })
    if ($missing) { throw "store/store.json is missing: $($missing -join ', '). Copy them from Partner Center (see store/README.md), or use -Test." }
}

Remove-Item $layout, $output -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $output | Out-Null

Write-Host "Publishing the Store edition of Halo $Version..."
Invoke-Checked 'dotnet publish' {
    dotnet publish (Join-Path $root 'src/Halo.App/Halo.App.csproj') -c $Configuration -r win-x64 --self-contained true `
        -p:HaloStore=true "-p:Product=$($identity.displayName)" -p:Version=$Version -p:DebugType=none -o $layout
}

Write-Host 'Drawing the logos...'
$logos = Join-Path $artifacts 'store-logos'
Remove-Item $logos -Recurse -Force -ErrorAction SilentlyContinue
Invoke-Checked 'make-icon' { dotnet run (Join-Path $root 'build/make-icon.cs') -- --store $logos }
New-Item -ItemType Directory -Force (Join-Path $layout 'Assets') | Out-Null
Copy-Item (Join-Path $logos '*.png') (Join-Path $layout 'Assets')
Move-Item (Join-Path $logos 'listing/*.png') $output

Write-Host 'Writing the manifest...'
$manifest = Get-Content (Join-Path $root 'store/AppxManifest.xml') -Raw -Encoding UTF8
$values = @{
    IdentityName = $identity.identityName; Publisher = $identity.publisher; Version = "$Version.0"
    PublisherDisplayName = $identity.publisherDisplayName; DisplayName = $identity.displayName
}
foreach ($name in $values.Keys) {
    $manifest = $manifest.Replace("{$name}", [Security.SecurityElement]::Escape($values[$name]))
}
$manifestPath = Join-Path $layout 'AppxManifest.xml'
[IO.File]::WriteAllText($manifestPath, $manifest, (New-Object Text.UTF8Encoding $false))

# makeappx and makepri come from NuGet, one folder per version like pack.ps1's vpk.
$tools = Join-Path $artifacts "tools/sdk-buildtools-$buildToolsVersion"
if (-not (Test-Path (Join-Path $tools 'bin'))) {
    Write-Host "Downloading Microsoft.Windows.SDK.BuildTools $buildToolsVersion..."
    New-Item -ItemType Directory -Force $tools | Out-Null
    $package = Join-Path $tools 'package.zip'
    $id = 'microsoft.windows.sdk.buildtools'
    $progress = $ProgressPreference; $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/$id/$buildToolsVersion/$id.$buildToolsVersion.nupkg" -OutFile $package
    Expand-Archive $package $tools -Force
    $ProgressPreference = $progress
    Remove-Item $package
}
$bin = Get-ChildItem (Join-Path $tools 'bin') -Directory | Select-Object -First 1 | ForEach-Object { Join-Path $_.FullName 'x64' }

Write-Host 'Packing...'
$priConfig = Join-Path $artifacts 'store-priconfig.xml'
Invoke-Checked 'makepri createconfig' { & (Join-Path $bin 'makepri.exe') createconfig /cf $priConfig /dq en-US /o | Out-Null }
# The default config splits languages and scales into files that only a multi-package bundle loads.
$pri = [xml](Get-Content $priConfig -Raw)
$packaging = $pri.SelectSingleNode('/resources/packaging')
if ($packaging) { [void]$packaging.ParentNode.RemoveChild($packaging) }
$pri.Save($priConfig)
Invoke-Checked 'makepri new' { & (Join-Path $bin 'makepri.exe') new /pr $layout /cf $priConfig /mn $manifestPath /of (Join-Path $layout 'resources.pri') /o | Out-Null }
$msix = Join-Path $output "Halo-store-$Version$(if ($Test) { '-test' }).msix"
Invoke-Checked 'makeappx' { & (Join-Path $bin 'makeappx.exe') pack /d $layout /p $msix /o | Select-Object -Last 3 }

Write-Host "Done: $msix ($([Math]::Round((Get-Item $msix).Length / 1MB)) MB)"
