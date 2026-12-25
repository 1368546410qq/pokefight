param(
    [int]$TcpPort = 3000,
    [int]$UdpPort = 3200,
    [int]$PublicTcpPort = 55865,
    [int]$PublicUdpPort = 11193,
    [string]$BindAddress = "0.0.0.0",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ServerProj = Join-Path $RepoRoot "src\PokeFight.Server\PokeFight.Server.csproj"

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "  PokeFight Authoritative Battle Server  " -ForegroundColor Cyan
Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "HTTP/WS : http://${BindAddress}:${TcpPort}  (Local: ws://127.0.0.1:${TcpPort}/ws | Public TCP: ${PublicTcpPort})"
Write-Host "UDP     : ${BindAddress}:${UdpPort}  (Public UDP: ${PublicUdpPort})"
Write-Host ""
Write-Host "[SakuraFrp Tip] Make sure BOTH tunnels are on the SAME node:" -ForegroundColor Yellow
Write-Host "  - TCP tunnel : 127.0.0.1:${TcpPort} -> remote TCP port ${PublicTcpPort}"
Write-Host "  - UDP tunnel : 127.0.0.1:${UdpPort} -> remote UDP port ${PublicUdpPort}"
Write-Host "  - Friend URL : ws://<SakuraFrpNodeDomain>:${PublicTcpPort}/ws"
Write-Host "  - Your   URL : ws://127.0.0.1:${TcpPort}/ws"
Write-Host ""

$argsList = @(
    "run",
    "--project", $ServerProj,
    "--no-launch-profile"
)
if ($NoBuild) { $argsList += "--no-build" }
$argsList += @(
    "--",
    "--urls", "http://${BindAddress}:${TcpPort}",
    "--UdpAddress", $BindAddress,
    "--UdpPort", "$UdpPort",
    "--PublicUdpPort", "$PublicUdpPort"
)

& dotnet @argsList
