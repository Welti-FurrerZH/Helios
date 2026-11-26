<#
.SYNOPSIS
    Lokale PostgreSQL-Entwicklungsdatenbank ohne Docker (portable Binaries).

.DESCRIPTION
    Alternative zu `docker compose up -d postgres` für Rechner ohne Docker.
    Die Datenbank hört nur auf localhost. Benutzer, Datenbankname und Passwort
    entsprechen der Docker-Variante (siehe .env.example und docs/development-setup.md),
    damit appsettings.Development.json unverändert passt.

.PARAMETER Action
    init    Datenverzeichnis anlegen, Datenbank helios_erp erzeugen, Init-Scripts ausführen
    start   Server starten
    stop    Server stoppen
    status  Zustand anzeigen
    psql    Interaktive psql-Sitzung (oder -Command "...")

.EXAMPLE
    ./scripts/dev-db.ps1 init
    ./scripts/dev-db.ps1 start
#>
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('init', 'start', 'stop', 'status', 'psql')]
    [string]$Action,

    [string]$Command,

    [int]$Port = 5432
)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$workspace = Split-Path -Parent $repo

# PostgreSQL-Binaries: HELIOS_PG_HOME oder <Arbeitsordner>\.tools\pg17\pgsql
$pgHome = if ($env:HELIOS_PG_HOME) { $env:HELIOS_PG_HOME } else { Join-Path $workspace '.tools\pg17\pgsql' }
$bin = Join-Path $pgHome 'bin'
if (-not (Test-Path (Join-Path $bin 'postgres.exe'))) {
    throw "PostgreSQL nicht gefunden unter '$pgHome'. HELIOS_PG_HOME setzen oder die Binaries dort entpacken."
}

# Datenverzeichnis: HELIOS_PG_DATA oder <Arbeitsordner>\.tools\pgdata17 (nicht versioniert)
$data = if ($env:HELIOS_PG_DATA) { $env:HELIOS_PG_DATA } else { Join-Path $workspace '.tools\pgdata17' }
$log = Join-Path $data 'server.log'

$user = 'helios'
$database = 'helios_erp'

function Get-DevPassword {
    foreach ($file in @((Join-Path $repo '.env'), (Join-Path $repo '.env.example'))) {
        if (Test-Path $file) {
            $line = Get-Content $file | Where-Object { $_ -match '^\s*POSTGRES_PASSWORD\s*=' } | Select-Object -First 1
            if ($line) { return ($line -split '=', 2)[1].Trim() }
        }
    }
    throw 'POSTGRES_PASSWORD weder in .env noch in .env.example gefunden.'
}

function Test-Running {
    $process = Start-Process -FilePath (Join-Path $bin 'pg_ctl.exe') -ArgumentList @('-D', "`"$data`"", 'status') `
        -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    return $process.ExitCode -eq 0
}

# pg_ctl darf nicht in eine PowerShell-Pipeline schreiben: der gestartete Serverprozess
# erbt sonst die Ausgabe-Verbindung, und der Aufruf kehrt nie zurück.
function Start-Server {
    $arguments = @('-D', "`"$data`"", '-l', "`"$log`"", '-o', "`"-p $Port -c listen_addresses=localhost`"", '-w', 'start')
    $process = Start-Process -FilePath (Join-Path $bin 'pg_ctl.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru
    # Nur auf pg_ctl selbst warten: -Wait würde auch auf den gestarteten Server warten.
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "pg_ctl start ist mit Code $($process.ExitCode) beendet. Siehe $log" }
    Write-Host "Server gestartet (Port $Port)."
}

function Stop-Server {
    $process = Start-Process -FilePath (Join-Path $bin 'pg_ctl.exe') -ArgumentList @('-D', "`"$data`"", '-m', 'fast', '-w', 'stop') `
        -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "pg_ctl stop ist mit Code $($process.ExitCode) beendet." }
    Write-Host 'Server gestoppt.'
}

function Invoke-Psql([string[]]$Arguments) {
    $env:PGPASSWORD = Get-DevPassword
    $env:PGCLIENTENCODING = 'UTF8'
    # Hinweise (NOTICE) unterdrücken: sie laufen über stderr und würden bei umgeleiteter Ausgabe als Fehler gelten.
    $env:PGOPTIONS = '-c client_min_messages=warning'
    try {
        & (Join-Path $bin 'psql.exe') -h localhost -p $Port -U $user @Arguments
        if ($LASTEXITCODE -ne 0) { throw "psql ist mit Code $LASTEXITCODE beendet." }
    }
    finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
}

switch ($Action) {
    'init' {
        if (Test-Path (Join-Path $data 'PG_VERSION')) {
            Write-Host "Datenverzeichnis existiert bereits: $data"
        }
        else {
            New-Item -ItemType Directory -Force $data | Out-Null
            $pwFile = Join-Path ([IO.Path]::GetTempPath()) ("helios-pg-" + [Guid]::NewGuid().ToString('N') + '.txt')
            try {
                [IO.File]::WriteAllText($pwFile, (Get-DevPassword))
                & (Join-Path $bin 'initdb.exe') -D $data -U $user --pwfile=$pwFile --auth=scram-sha-256 `
                    -E UTF8 --locale-provider=icu --icu-locale=de-CH --locale=C | Out-Host
                if ($LASTEXITCODE -ne 0) { throw "initdb ist mit Code $LASTEXITCODE beendet." }
            }
            finally {
                Remove-Item $pwFile -Force -ErrorAction SilentlyContinue
            }
        }

        if (-not (Test-Running)) { Start-Server }

        $env:PGPASSWORD = Get-DevPassword
        try {
            $exists = & (Join-Path $bin 'psql.exe') -h localhost -p $Port -U $user -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$database'"
        }
        finally {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        if ("$exists".Trim() -ne '1') {
            Invoke-Psql @('-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-c', "CREATE DATABASE $database")
            # Parallele Abfragen aus: Unter Windows kostet das Starten der Hilfsprozesse rund 100 ms je
            # Abfrage; die kurzen Abfragen der Anwendung (Listen, Tafel) werden damit um ein Vielfaches
            # schneller. Auf dem Produktivserver wird stattdessen parallel_setup_cost eingestellt.
            Invoke-Psql @('-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-c', "ALTER DATABASE $database SET max_parallel_workers_per_gather = 0")
        }

        foreach ($script in Get-ChildItem (Join-Path $repo 'docker\postgres\init') -Filter '*.sql' | Sort-Object Name) {
            Write-Host "Init-Script: $($script.Name)"
            Invoke-Psql @('-d', $database, '-v', 'ON_ERROR_STOP=1', '-q', '-f', $script.FullName)
        }
        Write-Host "Bereit: postgresql://$user@localhost:$Port/$database"
    }
    'start' {
        if (Test-Running) { Write-Host 'Server läuft bereits.' }
        else { Start-Server }
    }
    'stop' {
        if (Test-Running) { Stop-Server }
        else { Write-Host 'Server läuft nicht.' }
    }
    'status' {
        if (Test-Running) { Write-Host "Server läuft (Port $Port, Daten: $data)." }
        else { Write-Host 'Server läuft nicht.' }
    }
    'psql' {
        if ($Command) { Invoke-Psql @('-d', $database, '-c', $Command) }
        else { Invoke-Psql @('-d', $database) }
    }
}
