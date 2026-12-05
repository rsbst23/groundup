# Resets the local development environment (GU-105): deletes the Postgres and Keycloak data, starts
# fresh containers and applies the migrations. Afterwards, start the app: its seeders create the scope
# levels, permissions and built-in roles, and the setup wizard starts from the beginning.
#
# Keycloak is reset too: the wizard's Keycloak step writes the admin client secret into settings,
# which this script deletes, and the realm is imported again from keycloak/realm.json.
#
# Usage, from anywhere (stop the app first):
#   .\scripts\dev-reset.ps1          # asks before deleting
#   .\scripts\dev-reset.ps1 -Force   # no question

param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compose = @('-f', (Join-Path $root 'docker-compose.yml'), '-f', (Join-Path $root 'docker-compose.keycloak.yml'))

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
        docker compose @compose exec -T postgres pg_isready -U groundup *> $null
        $ready = $LASTEXITCODE -eq 0
    } until ($ready -or (Get-Date) -gt $deadline)
    if (-not $ready) { throw 'Postgres did not become ready within 90 seconds.' }

    Write-Host '=== Applying migrations ===' -ForegroundColor Cyan
    dotnet ef database update --project samples/GroundUp.Sample --startup-project samples/GroundUp.Sample --context SampleDbContext
    if ($LASTEXITCODE -ne 0) { throw 'The SampleDbContext migrations failed.' }
    # Until GU-104 migrates the auth context at startup
    dotnet ef database update --project src/GroundUp.Auth.Data.Postgres --startup-project samples/GroundUp.Sample --context AuthDbContext
    if ($LASTEXITCODE -ne 0) { throw 'The AuthDbContext migrations failed.' }

    Write-Host ''
    Write-Host 'Done. Start the app (the seeders run on startup), then run the setup wizard again.' -ForegroundColor Green
    Write-Host 'Keycloak (http://localhost:8080, admin / admin) needs a minute to import the realm.'
}
finally {
    Pop-Location
}
