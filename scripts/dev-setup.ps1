# Runs the setup wizard against the local dev environment: the five /setup calls of the API guide's
# Part 1, so a fresh environment needs no manual setup. Keycloak needs nothing by hand either: the
# realm comes from apps/ProjectTracker/keycloak/realm.json, and the wizard's Keycloak step creates the app's admin client
# (project-tracker-admin) with the Keycloak master login. It also gives the Keycloak console admin an
# email address (KC_ADMIN_EMAIL or KC_SMTP_FROM from apps/ProjectTracker/.env), for Test connection. See apps/ProjectTracker/keycloak/keycloak.md.
#
# Usage, from anywhere, with the app running (F5):
#   .\scripts\dev-setup.ps1
#   .\scripts\dev-setup.ps1 -ApiBaseUrl http://localhost:5117
# Safe to run again: it stops when setup is already complete.

param(
    [string]$ApiBaseUrl = 'http://localhost:5000',
    [string]$KeycloakUrl = 'http://localhost:8080',
    [string]$BootstrapToken = 'my-dev-bootstrap-token-at-least-32-chars-long!!',
    [string]$KeycloakAdminUsername = 'admin',
    [string]$KeycloakAdminPassword = 'admin',
    [string]$FirstAdminEmail = 'robertsbeck1979+admin@gmail.com',
    [string]$FirstAdminDisplayName = 'Sam Admin',
    [string]$FirstAdminPassword = 'Admin123!Admin',
    [int]$WaitSeconds = 120
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Get-StatusCode($exception) {
    if ($exception.Response) { return [int]$exception.Response.StatusCode }
    return 0
}

# Reads KEY=VALUE lines from apps/ProjectTracker/.env (the file docker compose uses). Comments and blanks are skipped.
function Read-DotEnv {
    $values = @{}
    $path = Join-Path (Split-Path -Parent $PSScriptRoot) 'apps/ProjectTracker/.env'
    if (-not (Test-Path $path)) { return $values }
    foreach ($line in Get-Content $path) {
        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$') { $values[$Matches[1]] = $Matches[2].Trim('"', "'") }
    }
    return $values
}

# Gives the Keycloak console admin (master realm) an email address, so Realm settings > Email >
# Test connection works. Keycloak's startup admin can't get one from environment variables.
# The address: KC_ADMIN_EMAIL in .env, else KC_SMTP_FROM, else admin@projecttracker.local (Mailpit catches it).
function Set-KeycloakAdminEmail {
    $envValues = Read-DotEnv
    $email = if ($envValues['KC_ADMIN_EMAIL']) { $envValues['KC_ADMIN_EMAIL'] }
             elseif ($envValues['KC_SMTP_FROM']) { $envValues['KC_SMTP_FROM'] }
             else { 'admin@projecttracker.local' }

    Write-Host "=== Keycloak console admin email ($email) ===" -ForegroundColor Cyan

    # Keycloak takes a while to start after dev-reset.ps1; wait for it.
    $kcDeadline = (Get-Date).AddSeconds($WaitSeconds)
    $kcReady = $false
    do {
        try { Invoke-RestMethod -Uri "$KeycloakUrl/realms/master" -TimeoutSec 5 | Out-Null; $kcReady = $true }
        catch { Start-Sleep -Seconds 3 }
    } until ($kcReady -or (Get-Date) -gt $kcDeadline)
    if (-not $kcReady) {
        Write-Warning "Keycloak did not answer at $KeycloakUrl within $WaitSeconds seconds; the console admin's email was not set. Run this script again once Keycloak is up."
        return
    }

    try {
        $token = (Invoke-RestMethod -Method Post -Uri "$KeycloakUrl/realms/master/protocol/openid-connect/token" -Body @{
            grant_type = 'password'; client_id = 'admin-cli'; username = $KeycloakAdminUsername; password = $KeycloakAdminPassword
        }).access_token
        $kcHeaders = @{ Authorization = "Bearer $token" }
        $user = Invoke-RestMethod -Uri "$KeycloakUrl/admin/realms/master/users?username=$([uri]::EscapeDataString($KeycloakAdminUsername))&exact=true" -Headers $kcHeaders | Select-Object -First 1
        if (-not $user) { throw "user '$KeycloakAdminUsername' not found in the master realm" }
        if ($user.email -eq $email) { Write-Host 'Already set.'; return }
        $body = @{ email = $email; emailVerified = $true; firstName = 'Keycloak'; lastName = 'Admin' } | ConvertTo-Json -Compress
        Invoke-RestMethod -Method Put -Uri "$KeycloakUrl/admin/realms/master/users/$($user.id)" -Headers $kcHeaders -ContentType 'application/json' -Body $body | Out-Null
    }
    catch {
        # Not needed by the app, so a failure here only warns.
        Write-Warning "Could not set the Keycloak admin's email: $($_.Exception.Message). Set it by hand in the console (master realm > Users > admin) if you need Test connection."
    }
}

Set-KeycloakAdminEmail

Write-Host "=== Waiting for the app at $ApiBaseUrl ===" -ForegroundColor Cyan
$deadline = (Get-Date).AddSeconds($WaitSeconds)
$state = $null
do {
    try {
        Invoke-RestMethod -Uri "$ApiBaseUrl/setup" -Method Get -TimeoutSec 5 | Out-Null
        $state = 'active'
    }
    catch {
        if ((Get-StatusCode $_.Exception) -eq 404) { $state = 'complete' } else { Start-Sleep -Seconds 3 }
    }
} until ($state -or (Get-Date) -gt $deadline)

if (-not $state) { throw "The app did not answer at $ApiBaseUrl/setup within $WaitSeconds seconds. Start it (F5) and run this again." }
if ($state -eq 'complete') {
    Write-Host 'Setup is already complete. Nothing to do.' -ForegroundColor Green
    exit 0
}

$headers = @{ Authorization = "Bearer $BootstrapToken" }
$steps = @(
    @{ Name = 'App identity'; Path = 'app-identity'; Body = @{ applicationName = 'Project Tracker (dev)'; defaultDomain = 'localhost' } },
    @{ Name = 'Identity provider'; Path = 'identity-provider'; Body = @{ publicBaseUrl = $KeycloakUrl; internalBaseUrl = $KeycloakUrl; sharedRealmName = 'project-tracker'; appClientId = 'project-tracker-app' } },
    @{ Name = 'Keycloak admin client'; Path = 'keycloak-bootstrap'; Body = @{ masterAdminUsername = $KeycloakAdminUsername; masterAdminPassword = $KeycloakAdminPassword } },
    @{ Name = "First admin ($FirstAdminEmail)"; Path = 'first-admin'; Body = @{ email = $FirstAdminEmail; displayName = $FirstAdminDisplayName; password = $FirstAdminPassword } },
    @{ Name = 'Complete'; Path = 'complete'; Body = $null }
)

foreach ($step in $steps) {
    Write-Host "=== $($step.Name) ===" -ForegroundColor Cyan
    $json = if ($null -ne $step.Body) { $step.Body | ConvertTo-Json -Compress } else { '{}' }
    try {
        Invoke-RestMethod -Uri "$ApiBaseUrl/setup/$($step.Path)" -Method Post -Headers $headers -ContentType 'application/json' -Body $json | Out-Null
    }
    catch {
        $detail = $_.ErrorDetails.Message
        if (-not $detail -and $_.Exception.Response) {
            # Windows PowerShell leaves ErrorDetails empty; read the body from the response.
            try {
                $reader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
                $detail = $reader.ReadToEnd()
            }
            catch { }
        }
        throw "Setup step '$($step.Name)' failed ($(Get-StatusCode $_.Exception)): $detail"
    }
}

Write-Host ''
Write-Host 'Setup complete. Restart the app (Shift+F5, then F5); it should start with no Keycloak validation errors.' -ForegroundColor Green
Write-Host "First admin: $FirstAdminEmail / $FirstAdminPassword"
