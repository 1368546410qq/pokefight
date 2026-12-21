param(
    [Parameter(Mandatory)][string]$Godot,
    [switch]$Graphics,
    [switch]$Quick,
    [switch]$Doubles,
    [switch]$Four,
    [ValidateSet("League","Creek","Caldera","Glacier","Ruins","Harbor")] [string]$Map,
    [switch]$Impaired
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) ("pokefight-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Write-Host "Online smoke logs $folder"
$jobs = @()
$roles = @('host','guest')
if ($Four) { $roles = @('host','ally','guest','rival') }
if (($Four -or $Doubles) -and ($Quick -or $Impaired)) {throw 'Doubles smoke uses private rooms with fixed team order'}
$relay = $null
if ($Quick -and $Impaired) {throw 'The impaired scenario requires private room rules'}
function Start-MatchProcess([string]$name, [string]$exe, [string[]]$options) {
    Start-Process -FilePath $exe -ArgumentList $options -WorkingDirectory $root -PassThru -WindowStyle Hidden -RedirectStandardOutput "$folder/$name.log" -RedirectStandardError "$folder/$name.err"
}
try {
    $server = Start-MatchProcess 'server' 'dotnet' @('src/PokeFight.Server/bin/Debug/net10.0/PokeFight.Server.dll','--urls','http://127.0.0.1:0','--UdpPort','0')
    $jobs += $server
    $limit = (Get-Date).AddSeconds(15)
    do {
        Start-Sleep -Milliseconds 150
        if ($server.HasExited -or (Get-Date) -gt $limit) { throw 'Server did not start' }
    } until ((Get-Content -Raw "$folder/server.log") -match 'http://127\.0\.0\.1:(\d+)')
    $portNumber = $Matches[1]
    $health = Invoke-RestMethod "http://127.0.0.1:$portNumber/health"
    if ($health.tickRate -ne 60) { throw 'Unexpected server' }
    if ($Impaired) {
        $relay = Start-MatchProcess 'relay' 'python' @('src/PokeFight.Tests/udp_relay.py', $health.udpPort, ('"' + $folder + '"'))
        $deadline = (Get-Date).AddSeconds(5)
        do {
            Start-Sleep -Milliseconds 100
            if ($relay.HasExited -or (Get-Date) -gt $deadline) {throw 'UDP relay failed'}
        } until (Test-Path "$folder/ports")
        $ports = (Get-Content -Raw "$folder/ports").Split(' ')
    }
    foreach ($role in $roles) {
        $options = @('--path','src/PokeFight.Client','--max-fps','60','--log-file',('"' + $folder + '/' + $role + '.godot.log"'))
        if (!$Graphics) { $options += '--headless' }
        $options += @('--','--online-test',$role,('"' + $folder + '"'),"ws://127.0.0.1:$portNumber/ws")
        if ($Graphics) { $options += '--capture' }
        if ($Impaired) { $options += @('--relay', $ports[$jobs.Count-1]) }
        if ($Map -and !$Quick) { $options += @('--map', $Map) }
        if ($Quick) { $options += '--quick' }
        if ($Four) { $options += '--four' } elseif ($Doubles) { $options += '--doubles' }
        $jobs += Start-MatchProcess $role $Godot $options
    }
    $limit = (Get-Date).AddSeconds(55)
    while (@($jobs | Select-Object -Skip 1 | Where-Object { !$_.HasExited }).Count -gt 0) {
        Start-Sleep -Milliseconds 250
        if ((Get-Date) -gt $limit -or $server.HasExited) { throw 'Online test timed out or server stopped' }
        if ($jobs | Where-Object { $_.HasExited -and $_.ExitCode }) { throw 'Godot client failed' }
    }
    foreach ($role in $roles) {
        $log = Get-Content -Path "$folder/$role.log","$folder/$role.err","$folder/$role.godot.log"
        $log | Select-String 'ONLINE PASS|Online ·|Lobby ·|UDP RTT|Replay saved' | Sort-Object -Unique
        if (!($log -match "ONLINE PASS role=$role") -or $log -match 'ERROR:|ONLINE FAIL') { throw "$role did not pass" }
    }
    if (($Four -or $Doubles) -and @(Get-ChildItem "$folder/*.pfr").Count -ne $roles.Count) {throw 'Missing doubles replays'}
    if ($Impaired) {
        $stats=Get-Content "$folder/relay.log" -Tail 1
        $stats
        if (!$stats -or $stats -match 'dropped .*\b0\b' -or @(Get-ChildItem "$folder/*.pfr").Count -ne 2) {throw 'Missing packet loss or replays'}
    }
} finally {
    if ($relay -and !$relay.HasExited) { $relay.Kill($true) }
    foreach ($job in $jobs) { if (!$job.HasExited) { $job.Kill($true) } }
    Get-Content "$folder/*.err" -ErrorAction SilentlyContinue | Select-Object -Last 20
}
