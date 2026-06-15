# Builds FocusLock into self-contained, single-file Windows executables.
# Output: .\dist\FocusLock.exe plus service, watchdog, and setup helper.
# No .NET install is required on the machine that runs them.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out  = Join-Path $root 'dist'

$resolvedRoot = [System.IO.Path]::GetFullPath($root).TrimEnd('\')
$resolvedOut = [System.IO.Path]::GetFullPath($out).TrimEnd('\')
if (-not $resolvedOut.StartsWith($resolvedRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to clean output outside repo: $resolvedOut"
}

if (Test-Path $out) {
    try {
        Remove-Item -LiteralPath $out -Recurse -Force
    }
    catch {
        throw "Could not clean $out. Stop any running FocusLock executables from that folder, especially FocusLock.Service.exe, then rerun publish.ps1. Original error: $($_.Exception.Message)"
    }
}

$common = @(
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-o', $out
)

Write-Host 'Publishing enforcement service...' -ForegroundColor Cyan
dotnet publish (Join-Path $root 'src\FocusLock.Service\FocusLock.Service.csproj') @common
if ($LASTEXITCODE -ne 0) { throw 'Service publish failed.' }

Write-Host 'Publishing watchdog service...' -ForegroundColor Cyan
dotnet publish (Join-Path $root 'src\FocusLock.Watchdog\FocusLock.Watchdog.csproj') @common
if ($LASTEXITCODE -ne 0) { throw 'Watchdog publish failed.' }

Write-Host 'Publishing setup helper...' -ForegroundColor Cyan
dotnet publish (Join-Path $root 'src\FocusLock.Setup\FocusLock.Setup.csproj') @common
if ($LASTEXITCODE -ne 0) { throw 'Setup publish failed.' }

Write-Host 'Publishing app (FocusLock.exe)...' -ForegroundColor Cyan
dotnet publish (Join-Path $root 'src\FocusLock.App\FocusLock.App.csproj') @common
if ($LASTEXITCODE -ne 0) { throw 'App publish failed.' }

Write-Host ''
Write-Host "Done. Run: $out\FocusLock.exe" -ForegroundColor Green
