<#
.SYNOPSIS
    Installs the test package from pack-store.ps1 -Test, runs Halo's self-test inside it and uninstalls it.

.DESCRIPTION
    Meant for a throwaway machine (CI): it needs administrator rights, because it signs the package
    with a temporary certificate and trusts that certificate while the test runs.

    Three runs: a first start, a second start (settings survive), and a start on a PC that already
    has settings from the normal edition of Halo.

.EXAMPLE
    ./build/test-store.ps1 -Results C:\temp\halo-store-test
#>
[CmdletBinding()]
param([Parameter(Mandatory)] [string] $Results)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$artifacts = (Resolve-Path (Join-Path $PSScriptRoot '../artifacts')).Path
$signtool = (Get-ChildItem (Join-Path $artifacts 'tools') -Recurse -Filter signtool.exe | Where-Object FullName -Match '\\x64\\' | Select-Object -First 1).FullName
New-Item -ItemType Directory -Force $Results | Out-Null
$msix = Join-Path $Results 'signed.msix'
Copy-Item (Get-ChildItem (Join-Path $artifacts 'store') -Filter '*-test.msix' | Select-Object -First 1).FullName $msix

$settings = Join-Path $env:APPDATA 'Halo'
if (Test-Path $settings) { throw "$settings exists. This test is for a machine without Halo's settings." }

# Starts an installed app with arguments, as Start does (a packaged exe can't simply be run).
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
[ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IApplicationActivationManager {
    [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out uint processId);
}
[ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class ApplicationActivationManager { }
public static class PackagedApp {
    public static uint Start(string id, string arguments) {
        uint pid;
        Marshal.ThrowExceptionForHR(((IApplicationActivationManager)new ApplicationActivationManager()).ActivateApplication(id, arguments, 0, out pid));
        return pid;
    }
}
'@

function Install-Test {
    Add-AppxPackage $msix
    $script:package = Get-AppxPackage HaloStoreTest
    if (-not $script:package) { throw 'The package did not install.' }
}

function Invoke-SelfTest([string] $name, [string] $expectedOutcome) {
    $folder = Join-Path $Results $name
    New-Item -ItemType Directory -Force $folder | Out-Null
    $id = [PackagedApp]::Start("$($package.PackageFamilyName)!Halo", "--self-test `"$folder`"")
    $process = Get-Process -Id $id
    if (-not $process.WaitForExit(120000)) { $process | Stop-Process -Force; throw "$name`: Halo didn't finish its self-test." }
    $report = Join-Path $folder 'report.txt'
    if (-not (Test-Path $report)) { throw "$name`: no self-test report." }
    Write-Host "--- $name"
    Get-Content $report | Out-Host
    $text = Get-Content $report -Raw
    if (-not $text.Contains('All checks passed.')) { throw "$name`: the self-test failed." }
    if (-not $text.Contains("($expectedOutcome)")) { throw "$name`: expected settings to be $expectedOutcome." }
}

$certificate = New-SelfSignedCertificate -Type Custom -Subject 'CN=Halo Store Test' -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My `
    -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
$trusted = $null
$package = $null
try {
    $file = Join-Path $Results 'test.cer'
    Export-Certificate -Cert $certificate -FilePath $file | Out-Null
    $trusted = Import-Certificate $file -CertStoreLocation Cert:\LocalMachine\TrustedPeople
    & $signtool sign /fd SHA256 /sha1 $certificate.Thumbprint $msix
    if ($LASTEXITCODE -ne 0) { throw 'Signing failed.' }

    (New-Object -ComObject Shell.Application).MinimizeAll()
    Install-Test
    Invoke-SelfTest '1-first-start' 'CreatedDefault'
    Invoke-SelfTest '2-second-start' 'Loaded'

    $private = Join-Path $env:LOCALAPPDATA "Packages/$($package.PackageFamilyName)/LocalCache/Roaming/Halo/config.json"
    $config = Get-Content $private -Raw
    Remove-AppxPackage $package.PackageFullName
    if (Test-Path $private) { throw 'Uninstalling left the settings behind.' }

    # The normal edition's settings: Halo carries them over, "start with Windows" included.
    New-Item -ItemType Directory $settings | Out-Null
    $existing = Join-Path $settings 'config.json'
    $config = $config -replace '"launchAtLogin"\s*:\s*false', '"launchAtLogin": true'
    [IO.File]::WriteAllText($existing, $config)
    Install-Test
    Invoke-SelfTest '3-existing-settings' 'Loaded'
    if (-not (Select-String -Path (Join-Path $Results '3-existing-settings/report.txt') -Pattern 'setting True, Windows True' -SimpleMatch -Quiet)) {
        throw 'Halo did not carry over "start with Windows".'
    }
    Remove-AppxPackage $package.PackageFullName
    if (-not (Test-Path $existing)) { throw "Uninstalling removed the normal edition's settings." }

    # Screenshots for the Store page: the settings window, without the test machine's desktop around it.
    Add-Type -AssemblyName System.Drawing
    $listing = Join-Path $Results 'listing'
    New-Item -ItemType Directory -Force $listing | Out-Null
    foreach ($shot in Get-ChildItem (Join-Path $Results '1-first-start') -Filter *.png) {
        $image = [Drawing.Bitmap]::FromFile($shot.FullName)
        try {
            if ($image.Width -lt 1366 -or $image.Height -lt 768) { continue }
            $area = New-Object Drawing.Rectangle ([int](($image.Width - 1366) / 2)), ([int](($image.Height - 56 - 768) / 2)), 1366, 768
            $crop = $image.Clone($area, $image.PixelFormat)
            $crop.Save((Join-Path $listing $shot.Name), [Drawing.Imaging.ImageFormat]::Png)
            $crop.Dispose()
        } finally { $image.Dispose() }
    }
    Write-Host 'The Store package installed, ran and uninstalled cleanly.'
} finally {
    Get-AppxPackage HaloStoreTest | Remove-AppxPackage -ErrorAction SilentlyContinue
    Remove-Item $settings -Recurse -Force -ErrorAction SilentlyContinue
    if ($trusted) { Remove-Item "Cert:\LocalMachine\TrustedPeople\$($trusted.Thumbprint)" }
    Remove-Item "Cert:\CurrentUser\My\$($certificate.Thumbprint)"
    Remove-Item $msix, (Join-Path $Results 'test.cer') -ErrorAction SilentlyContinue
}
