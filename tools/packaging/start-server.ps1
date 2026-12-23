param(
    [int]$TcpPort = 3000,
    [int]$UdpPort = 3200,
    [string]$BindAddress = "127.0.0.1",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ServerProj = Join-Path $RepoRoot "src\PokeFight.Server\PokeFight.Server.csproj"

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "  PokeFight Authoritative Battle Server  " -ForegroundColor Cyan
Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "HTTP/WS : http://${BindAddress}:${TcpPort}  (ws://${BindAddress}:${TcpPort}/ws)"
Write-Host "UDP     : ${BindAddress}:${UdpPort}"
Write-Host ""
if ($BindAddress -eq "127.0.0.1") {
    Write-Host "[SakuraFrp Tip] Make sure BOTH tunnels are on the SAME node:" -ForegroundColor Yellow
    Write-Host "  - TCP tunnel : 127.0.0.1:${TcpPort} -> remote TCP port T"
    Write-Host "  - UDP tunnel : 127.0.0.1:${UdpPort} -> remote UDP port ${UdpPort} (MUST match -UdpPort!)"
    Write-Host "  - Friend URL : ws://<SakuraFrpNodeDomain>:<T>/ws"
    Write-Host "  - Your   URL : ws://127.0.0.1:${TcpPort}/ws"
} else {
    Write-Host "[LAN Tip] Allow TCP ${TcpPort} and UDP ${UdpPort} in Windows Firewall." -ForegroundColor Yellow
    Write-Host "  - Players URL: ws://${BindAddress}:${TcpPort}/ws"
}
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
    "--UdpPort", "$UdpPort"
)

& dotnet @argsList
