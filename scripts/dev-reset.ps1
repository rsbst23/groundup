# Resets the local development environment (GU-105): deletes the Postgres and Keycloak data, starts
# fresh containers and applies the migrations. Afterwards, start the app (its seeders create the scope
# levels, permissions and built-in roles) and run scripts/dev-setup.ps1 (the setup wizard).
#
# Keycloak is reset too, and imports everything it needs from apps/ProjectTracker/keycloak/realm.json: the clients
# and their redirect URIs, sessions and email (Mailpit, or what
# apps/ProjectTracker/.env says). See apps/ProjectTracker/keycloak/keycloak.md.
#
# Usage, from anywhere (stop the app first):
#   .\scripts\dev-reset.ps1          # asks before deleting
#   .\scripts\dev-reset.ps1 -Force   # no question

param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'apps/ProjectTracker'
$compose = @('-f', (Join-Path $app 'docker-compose.yml'), '-f', (Join-Path $app 'docker-compose.keycloak.yml'))

if (-not $Force) {
    $answer = Read-Host 'This deletes ALL local dev data (Postgres and Keycloak volumes). Continue? (y/N)'
    if ($answer -notin @('y', 'Y', 'yes')) {
        Write-Host 'Nothing changed.'
        exit 0
    }
}

Push-Location $root
try {
    Write-Host '=== Removing the containers and their volumes ===' -ForegroundColor Cyan
    docker compose @compose down -v
    if ($LASTEXITCODE -ne 0) { throw 'docker compose down failed.' }

    Write-Host '=== Starting fresh containers ===' -ForegroundColor Cyan
    docker compose @compose up -d
    if ($LASTEXITCODE -ne 0) { throw 'docker compose up failed.' }

    Write-Host '=== Waiting for Postgres ===' -ForegroundColor Cyan
    $deadline = (Get-Date).AddSeconds(90)
    do {
        Start-Sleep -Seconds 2
        docker compose @compose exec -T postgres pg_isready -U project_tracker -d project_tracker *> $null
        $ready = $LASTEXITCODE -eq 0
    } until ($ready -or (Get-Date) -gt $deadline)
    if (-not $ready) { throw 'Postgres did not become ready within 90 seconds.' }

    Write-Host '=== Applying migrations ===' -ForegroundColor Cyan
    dotnet ef database update --project apps/ProjectTracker/ProjectTracker.Api --startup-project apps/ProjectTracker/ProjectTracker.Api --context ProjectTrackerDbContext
    if ($LASTEXITCODE -ne 0) { throw 'The ProjectTrackerDbContext migrations failed.' }
    # Until GU-104 migrates the auth context at startup. Its design-time factory reads this variable.
    $env:GROUNDUP_DESIGN_CONNECTION = 'Host=localhost;Port=5432;Database=project_tracker;Username=project_tracker;Password=project_tracker_dev'
    dotnet ef database update --project src/GroundUp.Auth.Data.Postgres --startup-project apps/ProjectTracker/ProjectTracker.Api --context AuthDbContext
    if ($LASTEXITCODE -ne 0) { throw 'The AuthDbContext migrations failed.' }

    Write-Host ''
    Write-Host 'Done. Next:' -ForegroundColor Green
    Write-Host '  1. Start the app (F5). The seeders run on startup.'
    Write-Host '  2. Run .\scripts\dev-setup.ps1 (the setup wizard), then restart the app.'
    Write-Host 'Keycloak (http://localhost:8080, admin / admin) imports the realm, clients and email settings'
    Write-Host 'from apps/ProjectTracker/keycloak/realm.json; Mailpit shows its emails at http://localhost:8025.'
    Write-Host 'The Aspire Dashboard (http://localhost:18888) shows the API''s logs, traces and metrics; its JSON log files'
    Write-Host 'are in apps/ProjectTracker/logs/.'
}
finally {
    Pop-Location
}
