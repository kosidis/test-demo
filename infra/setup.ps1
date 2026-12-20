# PowerShell port of setup.sh: kind cluster, Traefik, Postgres, LiteLLM, then a team and a team key.
# Works in Windows PowerShell 5.1 and PowerShell 7.
#
# Required environment variables (set them before running):
#   $env:ANTHROPIC_API_KEY, $env:TEAM_NAME, $env:TEAM_KEY (must start with sk-)
# Optional: $env:LITELLM_MASTER_KEY, $env:TEAM_ID

$ErrorActionPreference = 'Stop'

function Require-Env([string]$Name, [string]$Hint) {
    if (-not [Environment]::GetEnvironmentVariable($Name)) {
        throw "Set `$env:$Name first. $Hint"
    }
}

# Native commands do not stop the script on failure, so check the exit code after each one.
function Invoke-Native([scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Command failed with exit code ${LASTEXITCODE}: $Command" }
}

function Invoke-LiteLLM([string]$Path, [hashtable]$Body) {
    $headers = @{ Authorization = "Bearer $script:MasterKey" }
    Invoke-RestMethod -Method Post -Uri "$script:Url$Path" -Headers $headers `
        -ContentType 'application/json' -Body ($Body | ConvertTo-Json -Depth 5 -Compress)
}

Require-Env 'ANTHROPIC_API_KEY' ''
Require-Env 'TEAM_NAME' 'For example platform-team.'
Require-Env 'TEAM_KEY' 'It must start with sk-.'

foreach ($tool in 'kind', 'kubectl', 'helm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not on PATH." }
}

$TeamName = $env:TEAM_NAME
$TeamKey = $env:TEAM_KEY
$TeamId = if ($env:TEAM_ID) { $env:TEAM_ID } else { $TeamName }
$TeamModels = @('opus', 'sonnet', 'haiku')
$script:Url = 'http://localhost:4000'

if (-not $TeamKey.StartsWith('sk-')) { throw "TEAM_KEY must start with 'sk-'" }

if ($env:LITELLM_MASTER_KEY) {
    $script:MasterKey = $env:LITELLM_MASTER_KEY
} else {
    $bytes = New-Object byte[] 16
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $script:MasterKey = 'sk-master-' + (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
}

Push-Location $PSScriptRoot
try {
    Write-Host '==> Creating kind cluster'
    $clusters = & kind get clusters 2>$null
    if ($clusters -notcontains 'litellm') {
        Invoke-Native { kind create cluster --config kind-config.yaml }
    }

    Write-Host '==> Installing Traefik'
    try { & helm repo add traefik https://traefik.github.io/charts 2>&1 | Out-Null } catch { }
    Invoke-Native { helm repo update traefik | Out-Null }
    Invoke-Native {
        helm upgrade --install traefik traefik/traefik `
            --namespace traefik --create-namespace `
            -f traefik-values.yaml --wait --timeout 5m
    }

    Write-Host '==> Creating namespace and secret'
    kubectl create namespace litellm --dry-run=client -o yaml | kubectl apply -f -
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the litellm namespace.' }
    kubectl -n litellm create secret generic litellm-secrets `
        "--from-literal=ANTHROPIC_API_KEY=$($env:ANTHROPIC_API_KEY)" `
        "--from-literal=LITELLM_MASTER_KEY=$script:MasterKey" `
        '--from-literal=DATABASE_URL=postgresql://litellm:litellm@postgres:5432/litellm' `
        --dry-run=client -o yaml | kubectl apply -f -
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the litellm-secrets secret.' }

    Write-Host '==> Deploying Postgres + LiteLLM'
    Invoke-Native { kubectl apply -f litellm.yaml }
    Invoke-Native { kubectl -n litellm rollout status deploy/postgres --timeout=180s }
    Invoke-Native { kubectl -n litellm rollout status deploy/litellm --timeout=300s }

    Write-Host '==> Applying ingress (litellm.localhost)'
    Invoke-Native { kubectl apply -f ingress.yaml }

    Write-Host '==> Waiting for LiteLLM API'
    while ($true) {
        try {
            Invoke-RestMethod -Uri "$script:Url/health/readiness" -TimeoutSec 5 | Out-Null
            break
        } catch {
            Start-Sleep -Seconds 3
        }
    }

    Write-Host "==> Creating team '$TeamName'"
    Invoke-LiteLLM '/team/new' @{ team_id = $TeamId; team_alias = $TeamName; models = $TeamModels } |
        ConvertTo-Json -Depth 5

    Write-Host '==> Creating key for team'
    Invoke-LiteLLM '/key/generate' @{
        key = $TeamKey; team_id = $TeamId; key_alias = "$TeamName-key"; models = $TeamModels
    } | ConvertTo-Json -Depth 5
} finally {
    Pop-Location
}

@"

Done.
  LiteLLM (ingress): http://litellm.localhost   (UI: http://litellm.localhost/ui)
  LiteLLM (direct):  $script:Url
  Master key:  $script:MasterKey
  Team:        $TeamName (id: $TeamId)
  Team key:    $TeamKey

Test (PowerShell):
  Invoke-RestMethod -Method Post -Uri $script:Url/v1/chat/completions ``
    -Headers @{ Authorization = 'Bearer $TeamKey' } -ContentType 'application/json' ``
    -Body '{"model":"sonnet","messages":[{"role":"user","content":"Hello"}]}'
"@ | Write-Host
