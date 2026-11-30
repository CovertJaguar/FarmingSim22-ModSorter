param(
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw "build failed" }

    if ($Run) {
        Start-Process (Join-Path $PSScriptRoot 'bin\Release\net10.0\FS22ModSorter.exe')
    }
}
finally {
    Pop-Location
}
