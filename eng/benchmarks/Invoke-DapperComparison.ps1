[CmdletBinding()]
param(
    [string] $WorkDirectory,
    [string] $LocalDbInstance = 'TramaSqlBenchmark',
    [string[]] $Filter = @('*'),
    [switch] $UpstreamDrivers,
    [switch] $List
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$revision = 'b5e17f95e19ab8c10d0287bda1c3f16951c20a5f'
if (!$WorkDirectory) {
    $WorkDirectory = Join-Path $repo 'artifacts' "dapper-comparison-$([guid]::NewGuid().ToString('N'))"
}
$work = (New-Item -ItemType Directory -Path $WorkDirectory -Force).FullName
$checkout = Join-Path $work 'Dapper'
if (Test-Path -LiteralPath $checkout) { throw "Use uma pasta de execução nova: $work" }
if ($LocalDbInstance -notmatch '^[A-Za-z][A-Za-z0-9_-]*$' -or $LocalDbInstance -eq 'MSSQLLocalDB') {
    throw 'Informe uma instância LocalDB dedicada ao benchmark.'
}

git -c core.autocrlf=false clone --quiet https://github.com/DapperLib/Dapper.git $checkout
if ($LASTEXITCODE) { throw 'Falha ao clonar o Dapper.' }
git -C $checkout checkout --quiet --detach $revision
if ($LASTEXITCODE) { throw 'Falha ao selecionar a revisão do Dapper.' }
if (!$UpstreamDrivers) {
    $driverPatch = Join-Path $PSScriptRoot 'DapperComparison' 'legacy-sqlclient.patch'
    git -C $checkout apply --ignore-space-change $driverPatch
    if ($LASTEXITCODE) { throw 'Falha ao configurar o driver de EF 6 e Mighty.' }
}

$bench = Join-Path $checkout 'benchmarks' 'Dapper.Tests.Performance'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DapperComparison' 'TramaSqlBenchmarks.cs') -Destination $bench
$project = Join-Path $bench 'Dapper.Tests.Performance.csproj'
[xml] $csproj = Get-Content -Raw -LiteralPath $project
$group = $csproj.CreateElement('ItemGroup')
$group.SetAttribute('Condition', '''$(TargetFramework)'' == ''net10.0''')
$reference = $csproj.CreateElement('ProjectReference')
$reference.SetAttribute('Include', (Join-Path $repo 'src' 'TramaSql' 'TramaSql.csproj'))
[void] $group.AppendChild($reference)
[void] $csproj.Project.AppendChild($group)
$csproj.Save($project)

if (!(sqllocaldb info | Where-Object { $_ -eq $LocalDbInstance })) {
    sqllocaldb create $LocalDbInstance
    if ($LASTEXITCODE) { throw 'Falha ao criar a instância LocalDB dedicada.' }
}
sqllocaldb start $LocalDbInstance
if ($LASTEXITCODE) { throw 'Falha ao iniciar a instância LocalDB dedicada.' }

$appConfig = Join-Path $bench 'app.config'
[xml] $config = Get-Content -Raw -LiteralPath $appConfig
($config.configuration.connectionStrings.add | Where-Object name -EQ Main).connectionString =
    "Data Source=(localdb)\$LocalDbInstance;Initial Catalog=tempdb;Integrated Security=True;TrustServerCertificate=True"
$config.Save($appConfig)

$reportDirectory = Join-Path $work 'report'
Push-Location $checkout
try {
    if ($List) {
        dotnet run --project $project -c Release -f net10.0 -- --list flat
    } else {
        dotnet run --project $project -c Release -f net10.0 -- --filter @Filter --join --artifacts $reportDirectory
    }
    if ($LASTEXITCODE) { throw "Falha na execução da suíte do Dapper: $LASTEXITCODE" }
    if (!$List) {
        $report = @(Get-ChildItem -LiteralPath (Join-Path $reportDirectory 'results') -Filter '*-report-github.md')
        if ($report.Count -ne 1) { throw 'O BenchmarkDotNet não gerou o relatório consolidado.' }
        Write-Output "Relatório: $($report[0].FullName)"
    }
} finally {
    Pop-Location
}
