# Runs the setup wizard against the local dev environment: the five /setup calls of the API guide's
# Part 1, so a fresh environment needs no manual setup. Keycloak needs nothing by hand either: the
# realm comes from keycloak/realm.json, and the wizard's Keycloak step creates the app's admin client
# (groundup-admin-client) with the Keycloak master login. See keycloak/keycloak.md.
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
    [string]$FirstAdminEmail = 'admin@example.com',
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
    @{ Name = 'App identity'; Path = 'app-identity'; Body = @{ applicationName = 'GroundUp Dev'; defaultDomain = 'localhost' } },
    @{ Name = 'Identity provider'; Path = 'identity-provider'; Body = @{ publicBaseUrl = $KeycloakUrl; internalBaseUrl = $KeycloakUrl; sharedRealmName = 'groundup'; appClientId = 'groundup-app' } },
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
