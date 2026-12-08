# Lässt die Tests laufen, die eine echte lokale PostgreSQL brauchen ([PostgresFact], z. B. die Abfragen der Sperre
# gegen Doppelfaktura). Die Verbindungszeichenfolge kommt aus src\Helios.Api\appsettings.Development.json
# (ConnectionStrings:Postgres) und wird nur als Umgebungsvariable an den Testlauf gegeben, nie ausgegeben.
# Die Tests schreiben in einer Transaktion und rollen sie zurück; die Datenbank bleibt unverändert.
# Voraussetzung: Die Migrationen sind eingespielt (scripts\dev-db.ps1) und die Lösung ist gebaut.
param(
    [string]$Project = "tests\Helios.Modules.Invoice.Tests\Helios.Modules.Invoice.Tests.csproj",
    [string]$Filter = "FullyQualifiedName~DatabaseTests",
    [switch]$Build
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$settings = Join-Path $root "src\Helios.Api\appsettings.Development.json"
if (-not (Test-Path $settings)) {
    Write-Error "Die Einstellungen der Entwicklung fehlen: src\Helios.Api\appsettings.Development.json"
}

$connection = (Get-Content $settings -Raw -Encoding UTF8 | ConvertFrom-Json).ConnectionStrings.Postgres
if ([string]::IsNullOrWhiteSpace($connection)) {
    Write-Error "ConnectionStrings:Postgres fehlt in den Einstellungen der Entwicklung."
}

$env:HELIOS_TEST_POSTGRES = $connection
try {
    Push-Location $root
    $arguments = @("test", $Project, "--nologo", "--filter", $Filter)
    if (-not $Build) { $arguments += "--no-build" }
    & dotnet @arguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
    Remove-Item Env:\HELIOS_TEST_POSTGRES -ErrorAction SilentlyContinue
}
