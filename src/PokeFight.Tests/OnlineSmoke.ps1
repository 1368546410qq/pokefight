param(
    [Parameter(Mandatory)][string]$Godot,
    [switch]$Graphics,
    [switch]$Quick
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$folder = Join-Path ([IO.Path]::GetTempPath()) ("pokefight-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Write-Host "Online smoke logs $folder"
$jobs = @()
function Start-MatchProcess([string]$name, [string]$exe, [string[]]$options) {
    Start-Process -FilePath $exe -ArgumentList $options -WorkingDirectory $root -PassThru -WindowStyle Hidden -RedirectStandardOutput "$folder/$name.log" -RedirectStandardError "$folder/$name.err"
}
try {
    $server = Start-MatchProcess 'server' 'dotnet' @('src/PokeFight.Server/bin/Debug/net10.0/PokeFight.Server.dll','--urls','http://127.0.0.1:0')
    $jobs += $server
    $limit = (Get-Date).AddSeconds(15)
    do {
        Start-Sleep -Milliseconds 150
        if ($server.HasExited -or (Get-Date) -gt $limit) { throw 'Server did not start' }
    } until ((Get-Content -Raw "$folder/server.log") -match 'http://127\.0\.0\.1:(\d+)')
    $portNumber = $Matches[1]
    $health = Invoke-RestMethod "http://127.0.0.1:$portNumber/health"
    if ($health.tickRate -ne 60) { throw 'Unexpected server' }
    foreach ($role in @('host','guest')) {
        $options = @('--path','src/PokeFight.Client','--max-fps','60','--log-file',('"' + $folder + '/' + $role + '.godot.log"'))
        if (!$Graphics) { $options += '--headless' }
        $options += @('--','--online-test',$role,('"' + $folder + '"'),"ws://127.0.0.1:$portNumber/ws")
        if ($Graphics) { $options += '--capture' }
        if ($Quick) { $options += '--quick' }
        $jobs += Start-MatchProcess $role $Godot $options
    }
    $limit = (Get-Date).AddSeconds(55)
    while (!$jobs[1].HasExited -or !$jobs[2].HasExited) {
        Start-Sleep -Milliseconds 250
        if ((Get-Date) -gt $limit -or $server.HasExited) { throw 'Online test timed out or server stopped' }
        if (($jobs[1].HasExited -and $jobs[1].ExitCode) -or ($jobs[2].HasExited -and $jobs[2].ExitCode)) { throw 'Godot client failed' }
    }
    foreach ($role in @('host','guest')) {
        $log = Get-Content -Path "$folder/$role.log","$folder/$role.err","$folder/$role.godot.log"
        $log | Select-String 'ONLINE PASS|Online ·|Lobby ·' | Sort-Object -Unique
        if (!($log -match "ONLINE PASS role=$role") -or $log -match 'ERROR:|ONLINE FAIL') { throw "$role did not pass" }
    }
} finally {
    foreach ($job in $jobs) { if (!$job.HasExited) { $job.Kill($true) } }
    Get-Content "$folder/*.err" -ErrorAction SilentlyContinue | Select-Object -Last 20
}
