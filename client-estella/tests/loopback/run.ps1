<#
Isolated loopback environment for the R2 integration tests (Issue #32).

R1 `serve` binds UDP on all interfaces (LiteNetLib, no bind option), so the server must not run on
a networked host. This script runs it in a Docker container with `--network none`: the container has
its own network namespace with only `lo`. No firewall rule or security setting is changed.

  1. Clones the pinned R1 commit into a separate directory (the orchestrator reference stays untouched).
  2. Builds R1 (Release) in a container. This phase has network for the NuGet restore only; no server runs.
  3. Runs R1 tests, client unit tests and the client integration test with --network none.

Prerequisites: Docker Desktop (Linux engine), git; `npm ci` and `npm run build` done in client-estella.
#>
param(
    [Parameter(Mandatory)] [string] $R1Repo,       # repository containing the pinned R1 commit
    [Parameter(Mandatory)] [string] $WorkDir,      # empty scratch directory for the R1 copy and NuGet cache
    [string] $R1Sha = "185b106c86906059eec47c1fd03bef26722131aa",
    [string] $Image = "unwritten-realms/r2-loopback:local"
)
$ErrorActionPreference = "Stop"
$client = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
New-Item -ItemType Directory -Force $WorkDir | Out-Null
$WorkDir = (Resolve-Path $WorkDir).Path
$r1 = Join-Path $WorkDir "r1"
$nuget = Join-Path $WorkDir "nuget"
New-Item -ItemType Directory -Force $nuget | Out-Null

function Invoke-Checked([string] $name, [scriptblock] $block) {
    & $block
    Write-Host "EXIT $name=$LASTEXITCODE"
    if ($LASTEXITCODE -ne 0) { throw "$name failed with exit code $LASTEXITCODE" }
}

if (-not (Test-Path (Join-Path $r1 ".git"))) {
    Invoke-Checked "clone-r1" { git clone -q -c core.autocrlf=false --no-hardlinks --no-checkout $R1Repo $r1 }
}
Invoke-Checked "checkout-r1" { git -C $r1 -c core.autocrlf=false checkout -q --detach $R1Sha }
$head = (git -C $r1 rev-parse HEAD).Trim()
if ($head -ne $R1Sha) { throw "R1 copy is at $head, expected $R1Sha" }

Invoke-Checked "image" { docker build -q -t $Image $PSScriptRoot }
Invoke-Checked "r1-build" {
    docker run --rm -v "${r1}:/r1" -v "${nuget}:/root/.nuget/packages" $Image `
        dotnet build /r1/World.sln -c Release --nologo
}

docker run --rm --network none `
    -v "${r1}:/r1:ro" -v "${nuget}:/root/.nuget/packages:ro" -v "${client}:/client" `
    -e R1_SERVER_DIR=/r1 -e R1_SERVER_DLL=/r1/src/World.Server/bin/Release/net8.0/World.Server.dll `
    -e R1_SHA=$R1Sha -e R1_BIND=127.0.0.1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 `
    $Image sh /client/tests/loopback/in-container.sh
$code = $LASTEXITCODE
Write-Host "EXIT loopback-tests=$code"
exit $code
