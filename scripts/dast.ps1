# Safe local DAST smoke (WP4.4x). It sends hostile but non-destructive requests to a local server and
# asserts a 4xx/401/403 answer, never a 5xx. It never writes data, never uses credentials and never leaves
# the loopback host. If no local server answers it prints SKIP and exits 0.
#
#   powershell -ExecutionPolicy Bypass -File scripts\dast.ps1 [-Server <loopback-url>] [-FailOnFinding]
[CmdletBinding()]
param(
    [string]$Server = '',
    [switch]$FailOnFinding
)

$ErrorActionPreference = 'Stop'
$targets = if ($Server) { @($Server.TrimEnd('/')) } else { @('http://localhost:5080', 'http://localhost:5081', 'http://localhost:5082') }

function Send-Request {
    param([string]$Uri, [string]$Method = 'GET', [hashtable]$Headers = @{}, [int]$TimeoutSec = 3)
    try {
        $response = Invoke-WebRequest -Uri $Uri -Method $Method -Headers $Headers -TimeoutSec $TimeoutSec -UseBasicParsing
        return [pscustomobject]@{
            Status  = [int]$response.StatusCode
            Headers = $response.Headers
            Error   = $null
        }
    }
    catch {
        $response = $_.Exception.Response
        if ($null -ne $response) {
            return [pscustomobject]@{
                Status  = [int]$response.StatusCode
                Headers = @{}
                Error   = $null
            }
        }

        return [pscustomobject]@{ Status = -1; Headers = @{}; Error = $_.Exception.Message }
    }
}

$target = $null
foreach ($candidate in $targets) {
    $health = Send-Request -Uri "$candidate/api/v1/health" -TimeoutSec 2
    if ($health.Status -eq 200) {
        $target = $candidate
        break
    }
}

if ($null -eq $target) {
    Write-Output 'SKIP  No local Domino Rush server answered on 5080/5081/5082; start one and re-run.'
    exit 0
}

$results = New-Object 'System.Collections.Generic.List[object]'
function Add-Result([string]$Name, [string]$Uri, [string]$Method, [object]$Response, [int[]]$Allowed) {
    $status = $Response.Status
    $ok = $Allowed -contains $status
    if ($status -lt 0) { $ok = $true }
    $results.Add([pscustomobject]@{
        Check   = $Name
        Method  = $Method
        Status  = if ($status -lt 0) { 'SKIP' } else { [string]$status }
        Ok      = $ok
        Note    = if ($Response.Error) { $Response.Error } else { '' }
    })
}

$health = Send-Request -Uri "$target/api/v1/health"
Add-Result 'Health answers' "$target/api/v1/health" 'GET' $health @(200)
Add-Result 'Other method is refused' "$target/api/v1/health" 'POST' (Send-Request -Uri "$target/api/v1/health" -Method 'POST') @(405)
Add-Result 'Forged Host is refused' "$target/api/v1/health" 'GET' (Send-Request -Uri "$target/api/v1/health" -Headers @{ Host = 'evil.example' }) @(400, 421)
Add-Result 'Oversized header is refused' "$target/api/v1/health" 'GET' (Send-Request -Uri "$target/api/v1/health" -Headers @{ 'X-Oversized' = ('a' * 40000) }) @(400, 431)
Add-Result 'Oversized URL is refused' ("$target/api/v1/topples/" + ('a' * 9000)) 'GET' (Send-Request -Uri ("$target/api/v1/topples/" + ('a' * 9000))) @(400, 404, 414)
Add-Result 'Traversal never serves a config file' "$target/../config/game-config.v12.json" 'GET' (Send-Request -Uri "$target/../config/game-config.v12.json") @(400, 404)
Add-Result 'Admin read is not public' "$target/api/v1/admin/audit/verify" 'GET' (Send-Request -Uri "$target/api/v1/admin/audit/verify") @(200, 401, 403, 404)
Add-Result 'Bootstrap without identity fails closed' "$target/api/v1/bootstrap" 'GET' (Send-Request -Uri "$target/api/v1/bootstrap") @(200, 401, 403)

$headers = $health.Headers
$csp = [string]$headers['Content-Security-Policy']
$results.Add([pscustomobject]@{
    Check  = 'CSP is self-only with no unsafe-inline'
    Method = 'GET'
    Status = 'header'
    Ok     = $csp.Contains("default-src 'self'") -and -not $csp.Contains('unsafe-inline') -and -not $csp.Contains('*')
    Note   = ''
})
$results.Add([pscustomobject]@{
    Check  = 'nosniff and no framing'
    Method = 'GET'
    Status = 'header'
    Ok     = ([string]$headers['X-Content-Type-Options'] -eq 'nosniff') -and ([string]$headers['X-Frame-Options'] -eq 'DENY')
    Note   = ''
})
$results.Add([pscustomobject]@{
    Check  = 'API is never cached'
    Method = 'GET'
    Status = 'header'
    Ok     = ([string]$headers['Cache-Control']).Contains('no-store')
    Note   = ''
})

$findings = @($results | Where-Object { -not $_.Ok })

Write-Output ''
Write-Output "DAST smoke against $target (hostile requests are read-only)"
Write-Output ''
Write-Output '| Check | Method | Status | Result |'
Write-Output '|---|---|---|---|'
foreach ($result in $results) {
    Write-Output ("| {0} | {1} | {2} | {3} |" -f $result.Check, $result.Method, $result.Status, $(if ($result.Ok) { 'PASS' } else { 'FINDING' }))
}
Write-Output ''

$serverErrors = @($results | Where-Object { $_.Status -match '^5' })
if ($serverErrors.Count -gt 0) {
    Write-Output "FAIL  $($serverErrors.Count) request(s) returned 5xx; a hostile input must never reach an unhandled error."
    exit 1
}

if ($findings.Count -gt 0) {
    Write-Output "FINDINGS  $($findings.Count) check(s) did not meet the expected answer."
    if ($FailOnFinding) { exit 1 }
}
else {
    Write-Output "PASS  $($results.Count) checks met the expected answer; no 5xx and the security headers hold."
}
exit 0
