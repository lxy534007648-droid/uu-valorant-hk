$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
        throw 'The 64-bit .NET Framework C# compiler was not found.'
    }
    $bin = Join-Path $PSScriptRoot 'bin'
    [IO.Directory]::CreateDirectory($bin) | Out-Null
    $common = @(
        '/nologo', '/codepage:65001', '/platform:x64', '/optimize+', '/unsafe+',
        '/resource:hkread.dat,hkread.dat', '/r:System.Drawing.dll',
        '/r:System.Web.Extensions.dll', '/r:System.Windows.Forms.dll',
        'Calibration.cs', 'Gate.cs', 'Gauge.cs', 'Main.cs', 'Reader.cs',
        'Scanner.cs', 'Startup.cs', 'UUInstall.cs', 'UUStatus.cs', 'Win.cs'
    )
    & $compiler /target:exe /main:VerifyV3 /out:bin\OfflineCheck.exe @common Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & .\bin\OfflineCheck.exe
    if ($LASTEXITCODE -ne 0) { throw 'Offline tests failed.' }
    & $compiler /target:winexe /main:UUControl /win32manifest:app.manifest /win32icon:symbol.ico /out:bin\UUHK320.exe @common
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
    Get-FileHash -LiteralPath .\bin\UUHK320.exe -Algorithm SHA256
}
finally {
    Pop-Location
}
