# Adds a child organization under an existing one in the local dev database (GU-105, for the testing
# manual's Part 7). The app has no page or endpoint that creates child organizations yet, so this
# inserts the row directly. Nobody becomes a member: the parent's Tenant Admins count in the child
# (Tenant inherits roles), so they can enter it and add people.
#
# Usage, from anywhere, with the containers running:
#   .\scripts\dev-add-child-org.ps1 -Parent 'My Test Org' -Name 'My Test Org West'
# Safe to run again: an organization with the same name under the same parent is left as it is.
param(
    [Parameter(Mandatory)] [string]$Parent,
    [Parameter(Mandatory)] [string]$Name
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'apps/ProjectTracker'
$compose = @('-f', (Join-Path $app 'docker-compose.yml'), '-f', (Join-Path $app 'docker-compose.keycloak.yml'))

# A UUID v7 (time-ordered, as the app creates them): 48 bits of Unix milliseconds, version 7, variant 10.
function New-UuidV7 {
    $bytes = New-Object byte[] 16
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $ms = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    for ($i = 0; $i -lt 6; $i++) { $bytes[$i] = [byte](($ms -shr (8 * (5 - $i))) -band 0xFF) }
    $bytes[6] = [byte](($bytes[6] -band 0x0F) -bor 0x70)
    $bytes[8] = [byte](($bytes[8] -band 0x3F) -bor 0x80)
    $hex = -join ($bytes | ForEach-Object { $_.ToString('x2') })
    return "$($hex.Substring(0,8))-$($hex.Substring(8,4))-$($hex.Substring(12,4))-$($hex.Substring(16,4))-$($hex.Substring(20,12))"
}

# SQL text literal: single quotes doubled
function Sql([string]$value) { return "'" + $value.Replace("'", "''") + "'" }

$slugBase = ($Name.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
$slug = "$slugBase-$((New-UuidV7).Substring(24, 6))"
$id = New-UuidV7

$sql = @"
DO `$`$
DECLARE parent_id uuid;
BEGIN
  SELECT "Id" INTO parent_id FROM "AuthTenants" WHERE "Name" = $(Sql $Parent) AND NOT "IsDeleted" ORDER BY "CreatedAt" LIMIT 1;
  IF parent_id IS NULL THEN
    RAISE EXCEPTION 'No organization named %', $(Sql $Parent);
  END IF;
  IF EXISTS (SELECT 1 FROM "AuthTenants" WHERE "ParentTenantId" = parent_id AND "Name" = $(Sql $Name) AND NOT "IsDeleted") THEN
    RAISE NOTICE 'Already there: %', $(Sql $Name);
    RETURN;
  END IF;
  INSERT INTO "AuthTenants" ("Id", "Name", "Slug", "TenantType", "OnboardingMode", "ParentTenantId", "IsActive", "CreatedAt", "IsDeleted")
  VALUES ('$id', $(Sql $Name), $(Sql $slug), 0, 0, parent_id, TRUE, now(), FALSE);
  RAISE NOTICE 'Added % under % (id $id)', $(Sql $Name), $(Sql $Parent);
END
`$`$;
"@

$sql | docker compose @compose exec -T postgres psql -U project_tracker -d project_tracker -v ON_ERROR_STOP=1
if ($LASTEXITCODE -ne 0) { throw 'The child organization could not be added.' }
Write-Host "Done. Sign in as a Tenant Admin of the parent and open http://localhost:5173/$slug/for-you (GU-117)."
# The slug on its own line, for scripts (the e2e spec opens the child organization by its address)
Write-Output "Slug: $slug"
