<#
Isolated R1 server for the Estella editor (Issue #32, R2 acceptance). The editor's play realm runs on the
host, R1 must not: R1 `serve` binds UDP on all interfaces (LiteNetLib). So:

  * R1 runs in container r2-r1, attached ONLY to the Docker network r2-estella-internal, created with
    --internal (no gateway, no route to the host LAN or the internet). Its UDP port is reachable from no host.
  * Container r2-forward (tests/loopback/ws-forward.mjs) is on that network and on the default bridge and
    publishes exactly one TCP port, on the host's 127.0.0.1 only. It forwards bytes unchanged.

The host therefore sees R1 only as ws://127.0.0.1:<HostPort>/. No firewall rule or security setting is changed.

Prerequisite: tests/loopback/run.ps1 has built R1 in -WorkDir (it reuses <WorkDir>/r1 and the test image).
  start  - fresh world database in <WorkDir>/estella-data, starts both containers, checks the isolation
  logs   - prints both containers' logs
  stop   - removes both containers and the network
#>
param(
    [Parameter(Mandatory)] [ValidateSet("start", "logs", "stop")] [string] $Action,
    [Parameter(Mandatory)] [string] $WorkDir,
    # The editor's play realm is served from estella://project/.esengine/play/play.html, so its WebSocket
    # sends "Origin: estella://project". R1 allows only localhost http(s) origins unless told otherwise.
    [string[]] $Origin = @("estella://project"),
    [int] $HostPort = 17778,
    [string] $R1Sha = "185b106c86906059eec47c1fd03bef26722131aa",
    [string] $Image = "unwritten-realms/r2-loopback:local"
)
$ErrorActionPreference = "Stop"
$net = "r2-estella-internal"
$server = "r2-r1"
$forward = "r2-forward"

function Invoke-Docker {
    & docker @args
    if ($LASTEXITCODE -ne 0) { throw "docker $($args -join ' ') failed with exit code $LASTEXITCODE" }
}

function Remove-Bridge {
    # Missing containers/network are fine here; Windows PowerShell would turn docker's stderr into an error.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    foreach ($name in $forward, $server) { cmd /c "docker rm -f $name >nul 2>&1" }
    cmd /c "docker network rm $net >nul 2>&1"
    $ErrorActionPreference = $previous
}

if ($Action -eq "logs") {
    foreach ($name in $server, $forward) { Write-Host "=== $name"; docker logs $name 2>&1 }
    exit 0
}
if ($Action -eq "stop") { Remove-Bridge; Write-Host "bridge removed"; exit 0 }

$WorkDir = (Resolve-Path $WorkDir).Path
$r1 = Join-Path $WorkDir "r1"
$dll = Join-Path $r1 "src/World.Server/bin/Release/net8.0/World.Server.dll"
if (-not (Test-Path $dll)) { throw "R1 is not built in $r1; run tests/loopback/run.ps1 first" }
$head = (git -C $r1 rev-parse HEAD).Trim()
if ($head -ne $R1Sha) { throw "R1 copy is at $head, expected $R1Sha" }
$data = Join-Path $WorkDir "estella-data"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force $data | Out-Null

Remove-Bridge
Invoke-Docker network create --internal $net | Out-Null
$serverArgs = @("dotnet", "/r1/src/World.Server/bin/Release/net8.0/World.Server.dll", "serve", "/data/world.db", "7777",
    "--ws=7778", "--ws-bind=0.0.0.0") + ($Origin | ForEach-Object { "--ws-origin=$_" })
Invoke-Docker run -d --name $server --network $net -w /r1 `
    -v "${r1}:/r1:ro" -v "${data}:/data" -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 `
    $Image @serverArgs | Out-Null
Invoke-Docker run -d --name $forward --network bridge -p "127.0.0.1:${HostPort}:7778" `
    -v "${PSScriptRoot}:/fwd:ro" $Image node /fwd/ws-forward.mjs 7778 $server 7778 | Out-Null
Invoke-Docker network connect $net $forward

# Isolation checks: the network is internal, R1 has exactly lo + one interface on it, and cannot reach out.
$internal = (docker network inspect $net --format "{{.Internal}}").Trim()
if ($internal -ne "true") { Remove-Bridge; throw "network $net is not internal" }
$ifaces = (docker exec $server sh -c "ls /sys/class/net | tr '\n' ' '").Trim()
Write-Host "r2-r1 interfaces: $ifaces"
$route = docker exec $server cat /proc/net/route | Select-Object -Skip 1 |
    Where-Object { ($_ -split "\s+")[1] -eq "00000000" } | ForEach-Object { ($_ -split "\s+")[0] }
if ($route) { Remove-Bridge; throw "r2-r1 has a default route via $route" }
Write-Host "r2-r1 default route: none"
$published = (docker port $forward 7778).Trim()
Write-Host "published: $published"
if ($published -notmatch "^127\.0\.0\.1:$HostPort$") { Remove-Bridge; throw "unexpected port publish: $published" }
Start-Sleep -Seconds 3
docker logs $server 2>&1 | Select-Object -First 20
Write-Host "R1 for Estella: ws://127.0.0.1:${HostPort}/"
