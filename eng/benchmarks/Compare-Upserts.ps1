param(
    [Parameter(Mandatory)][string]$Before,
    [Parameter(Mandatory)][string]$After,
    [Parameter(Mandatory)][string]$Output,
    [ValidateSet("Focus", "Cold", "Warm")][string]$Phase = "Warm",
    [switch]$RepeatColdBatches
)

$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Force $Output
if (!(Test-Path $Before) -or !(Test-Path $After)) { throw 'Two builds of the same harness are required.' }
if ((Get-FileHash $Before).Hash -ne (Get-FileHash $After).Hash) { throw 'Different benchmark executables.' }

function Measure-Write($Version, $Engine, $Size, $Width, $Method, $Scenario, $Rounds, $Run) {
    $app = if ($Version -eq 'before') { $Before } else { $After }
    $file = Join-Path $Output "$Phase-$Version-$Engine-$Size-$Width-$Method-$Scenario-$Run.csv"
    $arguments = @($Engine, $Size, $Rounds, $Width, $Method)
    if ($Scenario -ne 'all') { $arguments += $Scenario }
    dotnet $app @arguments > $file
    if ($LASTEXITCODE -or !(Import-Csv $file | Select-Object -First 1)) { throw "Failed measurement: $file" }
}

if ($RepeatColdBatches -and $Phase -ne 'Cold') { throw 'RepeatColdBatches requires -Phase Cold.' }
$runs = if ($RepeatColdBatches) { 4..12 } else { 1..7 }
foreach ($run in $runs) {
    $versions = if ($run % 2) { 'before','after' } else { 'after','before' }
    if ($Phase -eq 'Focus') {
        if ($run -gt 3) { break }
        foreach ($v in $versions) { Measure-Write $v SqlServer 1 small Single new 200 $run }
        continue
    }
    foreach ($engine in 'SqlServer','SQLite','PostgreSql') {
        if ($Phase -eq 'Cold') {
            foreach ($n in 1,100,1000) {
                if ($RepeatColdBatches -and $n -eq 1) { continue }
                if (!$RepeatColdBatches -and $run -gt 3 -and $n -gt 1) { continue }
                $test = if ($n -eq 1) { 'new' } else { 'mixed' }
                $mapped = if ($n -eq 1 -and $engine -eq 'SqlServer') { 'TramaSingle' } else { 'Mapped' }
                $methods = @($mapped)
                if ($n -gt 1 -and $engine -ne 'SQLite') { $methods += 'Staged' }
                foreach ($v in $versions) {
                    foreach ($m in $methods) { Measure-Write $v $engine $n small $m $test 1 $run }
                }
                Measure-Write after $engine $n small Dapper $test 1 $run
                if ($mapped -eq 'TramaSingle') { Measure-Write after $engine $n small DapperChecked new 1 $run }
            }
        }
        elseif ($run -le 3) {
            foreach ($n in 1,100,1000) {
                foreach ($width in 'small','wide') {
                    foreach ($v in $versions) { Measure-Write $v $engine $n $width Pair all 9 $run }
                }
            }
        }
    }
}
