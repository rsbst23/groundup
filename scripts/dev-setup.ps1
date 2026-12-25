# Runs the setup wizard against the local dev environment: the five /setup calls of the API guide's
# Part 1, so a fresh environment needs no manual setup. Keycloak needs nothing by hand either: the
# realm comes from apps/ProjectTracker/keycloak/realm.json, and the wizard's Keycloak step creates the app's admin client
# (project-tracker-admin) with the Keycloak master login. It also gives the Keycloak console admin an
# email address (KC_ADMIN_EMAIL or KC_SMTP_FROM from apps/ProjectTracker/.env), for Test connection. See apps/ProjectTracker/keycloak/keycloak.md.
# It also creates the walkthrough's creator, Olive Owner (robertsbeck1979+owner@gmail.com / Owner123!Owner), verified,
# on every run (TESTING.md Part 16).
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
    [string]$SharedRealm = 'project-tracker',
    [string]$CreatorEmail = 'robertsbeck1979+owner@gmail.com',
    [string]$CreatorFirstName = 'Olive',
    [string]$CreatorLastName = 'Owner',
    [string]$CreatorPassword = 'Owner123!Owner',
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

# The walkthrough's creator (TESTING.md Part 16, GU-69 part 3): an ordinary account of the shared realm whose email
# Keycloak reports as verified, so it may create an enterprise organization from the Session page (self-service).
# Dev Keycloak asks nobody to verify their email, so a person who signs up is unverified; this account is made
# verified instead. Created or updated on every run (also after setup is complete), so its password and state are
# always the documented ones. It gets a GroundUp user on its first sign-in, like anyone else.
function Set-WalkthroughCreator {
    Write-Host "=== Walkthrough creator ($CreatorEmail) ===" -ForegroundColor Cyan
    try {
        $token = (Invoke-RestMethod -Method Post -Uri "$KeycloakUrl/realms/master/protocol/openid-connect/token" -Body @{
            grant_type = 'password'; client_id = 'admin-cli'; username = $KeycloakAdminUsername; password = $KeycloakAdminPassword
        }).access_token
        $kcHeaders = @{ Authorization = "Bearer $token" }
        $realmUsers = "$KeycloakUrl/admin/realms/$SharedRealm/users"
        $account = @{
            username = $CreatorEmail; email = $CreatorEmail; firstName = $CreatorFirstName; lastName = $CreatorLastName
            enabled = $true; emailVerified = $true; requiredActions = @()
        }
        $user = Invoke-RestMethod -Uri "$($realmUsers)?email=$([uri]::EscapeDataString($CreatorEmail))&exact=true" -Headers $kcHeaders | Select-Object -First 1
        if ($user) {
            $account.Remove('username')
            Invoke-RestMethod -Method Put -Uri "$realmUsers/$($user.id)" -Headers $kcHeaders -ContentType 'application/json' -Body ($account | ConvertTo-Json -Compress) | Out-Null
            $userId = $user.id
        }
        else {
            Invoke-RestMethod -Method Post -Uri $realmUsers -Headers $kcHeaders -ContentType 'application/json' -Body ($account | ConvertTo-Json -Compress) | Out-Null
            $userId = (Invoke-RestMethod -Uri "$($realmUsers)?email=$([uri]::EscapeDataString($CreatorEmail))&exact=true" -Headers $kcHeaders | Select-Object -First 1).id
        }
        $password = @{ type = 'password'; value = $CreatorPassword; temporary = $false } | ConvertTo-Json -Compress
        Invoke-RestMethod -Method Put -Uri "$realmUsers/$userId/reset-password" -Headers $kcHeaders -ContentType 'application/json' -Body $password | Out-Null
        Write-Host "$CreatorEmail / $CreatorPassword (email verified)"
    }
    catch {
        Write-Warning "Could not create the walkthrough creator: $($_.Exception.Message). TESTING.md Part 16 needs it; run this script again once Keycloak is up."
    }
}

# Project Tracker's login theme (GU-167) on every realm Keycloak already has: realm.json selects it only when a new
# volume imports the realm, and enterprise realms made before GU-167 have none. A partial update: only loginTheme (and
# the shared realm's displayName when it has none, the name its pages show) is sent; nothing else changes.
function Set-KeycloakLoginTheme {
    Write-Host '=== Keycloak login theme (project-tracker) ===' -ForegroundColor Cyan
    try {
        $token = (Invoke-RestMethod -Method Post -Uri "$KeycloakUrl/realms/master/protocol/openid-connect/token" -Body @{
            grant_type = 'password'; client_id = 'admin-cli'; username = $KeycloakAdminUsername; password = $KeycloakAdminPassword
        }).access_token
        $kcHeaders = @{ Authorization = "Bearer $token" }
        $realms = Invoke-RestMethod -Uri "$KeycloakUrl/admin/realms?briefRepresentation=true" -Headers $kcHeaders
        # Not master, and not corp-idp: it plays a company's own sign-in system, so it keeps a look of its own
        foreach ($realm in $realms | Where-Object { $_.realm -notin @('master', 'corp-idp') }) {
            $full = Invoke-RestMethod -Uri "$KeycloakUrl/admin/realms/$($realm.realm)" -Headers $kcHeaders
            $update = @{}
            if ($full.loginTheme -ne 'project-tracker') { $update.loginTheme = 'project-tracker' }
            if ($realm.realm -eq $SharedRealm -and -not $full.displayName) { $update.displayName = 'Project Tracker' }
            if ($update.Count -eq 0) { Write-Host "$($realm.realm): already set."; continue }
            Invoke-RestMethod -Method Put -Uri "$KeycloakUrl/admin/realms/$($realm.realm)" -Headers $kcHeaders -ContentType 'application/json' -Body ($update | ConvertTo-Json -Compress) | Out-Null
            Write-Host "$($realm.realm): set."
        }
    }
    catch {
        # The app works with Keycloak's own look too, so a failure here only warns.
        Write-Warning "Could not set the Keycloak login theme: $($_.Exception.Message). Run this script again once Keycloak is up (and recreated with the theme's volume, see apps/ProjectTracker/keycloak/keycloak.md)."
    }
}

Set-KeycloakAdminEmail
Set-KeycloakLoginTheme
Set-WalkthroughCreator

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
