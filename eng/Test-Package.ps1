[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PackageDirectory,
    [ValidateSet('net8.0', 'net9.0', 'net10.0', 'net11.0')][string] $Framework = 'net10.0',
    [string] $PackageVersion,
    [ValidateSet('SQLite', 'PostgreSQL', 'DependencyInjection')][string] $Provider = 'SQLite'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$feed = (Resolve-Path -LiteralPath $PackageDirectory).Path
$package = @(Get-ChildItem -LiteralPath $feed -Filter 'ConnectionFactory.NetCore.*.nupkg')
if ($package.Count -gt 1 -and !$PackageVersion) {
    $projectPath = Join-Path $repository 'src/ConnectionFactory/ConnectionFactory.csproj'
    $PackageVersion = (dotnet msbuild $projectPath -nologo -getProperty:PackageVersion | Select-Object -Last 1).Trim()
    if ($LASTEXITCODE) { throw 'Falha ao obter a versão do projeto.' }
}
if ($PackageVersion) {
    $package = @($package | Where-Object Name -eq "ConnectionFactory.NetCore.$PackageVersion.nupkg")
}
if ($package.Count -ne 1) { throw 'Pacote não encontrado. Confira o diretório e a versão em -PackageVersion.' }
$version = $package[0].Name.Substring('ConnectionFactory.NetCore.'.Length) -replace '\.nupkg$', ''
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('cf-package-' + [guid]::NewGuid().ToString('N'))
$consumer = Join-Path $scratch 'consumer'
$packages = Join-Path $scratch 'packages'
$null = New-Item -ItemType Directory -Path $consumer -Force
$sampleName = switch ($Provider) {
    PostgreSQL { 'PostgreSql' }
    DependencyInjection { 'PackageConsumer' }
    default { 'Playground' }
}
$sample = if ($Provider -eq 'DependencyInjection') { Join-Path $repository 'tests/PackageConsumer' }
    else { Join-Path $repository "samples/$sampleName" }
Get-ChildItem -LiteralPath $sample -File -Filter '*.cs' | Copy-Item -Destination $consumer
[xml]$project = Get-Content -LiteralPath (Join-Path $sample "$sampleName.csproj") -Raw
function Use-PackageReference([xml]$projectXml, [string]$projectFile, [string]$packageId, [string]$packageVersion) {
    $reference = $projectXml.SelectNodes('//ProjectReference') | Where-Object { (Split-Path $_.Include -Leaf) -eq $projectFile }
    $dependency = $projectXml.CreateElement('PackageReference')
    $dependency.SetAttribute('Include', $packageId)
    $dependency.SetAttribute('Version', "[$packageVersion]")
    $null = $reference.ParentNode.ReplaceChild($dependency, $reference)
}

if ($Provider -eq 'DependencyInjection') {
    Use-PackageReference $project 'ConnectionFactory.DependencyInjection.csproj' 'ConnectionFactory.NetCore.DependencyInjection' $version
} else {
    Use-PackageReference $project 'ConnectionFactory.csproj' 'ConnectionFactory.NetCore' $version
}
if ($Provider -eq 'PostgreSQL') {
    $adapter = Join-Path $sample 'Adapter'
    $adapterOutput = New-Item -ItemType Directory -Path (Join-Path $consumer 'Adapter')
    Get-ChildItem -LiteralPath $adapter -Filter '*.cs' -File | Copy-Item -Destination $adapterOutput.FullName
    Copy-Item -LiteralPath (Join-Path $adapter 'README.md') -Destination $adapterOutput.FullName
    [xml]$adapterProject = Get-Content -LiteralPath (Join-Path $adapter 'PostgreSqlAdapter.csproj') -Raw
    $adapterPackageId = $adapterProject.Project.PropertyGroup.PackageId
    Use-PackageReference $adapterProject 'ConnectionFactory.csproj' 'ConnectionFactory.NetCore' $version
    $adapterPath = Join-Path $adapterOutput.FullName 'PostgreSqlAdapter.csproj'
    $adapterProject.Save($adapterPath)
    Use-PackageReference $project 'PostgreSqlAdapter.csproj' $adapterPackageId $version
}
$project.Project.PropertyGroup.TargetFramework = $Framework
$path = Join-Path $consumer 'Consumer.csproj'
$project.Save($path)

# Source mapping restricts the package under test to the local feed.
[xml]$config = '<configuration><packageSources><clear/><add key="local" value=""/><add key="nuget" value="https://api.nuget.org/v3/index.json"/></packageSources><packageSourceMapping><packageSource key="local"><package pattern="ConnectionFactory.NetCore"/><package pattern="ConnectionFactory.NetCore.DependencyInjection"/></packageSource><packageSource key="nuget"><package pattern="*"/></packageSource></packageSourceMapping></configuration>'
$config.SelectSingleNode('//add[@key="local"]').SetAttribute('value', $feed)
if ($Provider -eq 'PostgreSQL') {
    $localFeed = New-Item -ItemType Directory -Path (Join-Path $scratch 'feed')
    Copy-Item -LiteralPath $package[0].FullName -Destination $localFeed.FullName
    $config.SelectSingleNode('//add[@key="local"]').SetAttribute('value', $localFeed.FullName)
    $adapterMapping = $config.CreateElement('package')
    $adapterMapping.SetAttribute('pattern', $adapterPackageId)
    $null = $config.SelectSingleNode('//packageSource[@key="local"]').AppendChild($adapterMapping)
}
$configPath = Join-Path $consumer 'NuGet.Config'
$config.Save($configPath)
if ($Provider -eq 'PostgreSQL') {
    dotnet restore $adapterPath --configfile $configPath --packages $packages
    if ($LASTEXITCODE) { throw 'Falha ao restaurar o adaptador externo.' }
    dotnet pack $adapterPath -c Release --no-restore "-p:PackageVersion=$version" -o $localFeed.FullName
    if ($LASTEXITCODE) { throw 'Falha ao empacotar o adaptador externo.' }
}
dotnet restore $path --configfile $configPath --packages $packages
if ($LASTEXITCODE) { throw 'Falha ao instalar o pacote no consumidor isolado.' }
dotnet run --project $path -c Release --no-restore
if ($LASTEXITCODE) { throw 'O consumidor falhou ao executar as consultas.' }
if ($Provider -eq 'DependencyInjection') { return }

# Verify diagnostics produced by the analyzer actually installed from the package.
$probe = Join-Path $consumer 'AnalyzerProbe.cs'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AnalyzerProbe.cs') -Destination $probe
$log = & dotnet build $path -c Release --no-restore --nologo -v:q 2>&1
if ($LASTEXITCODE) { throw ($log -join [Environment]::NewLine) }
foreach ($rule in 'CF0001','CF0002') {
    $expected = @(Select-String -LiteralPath $probe -Pattern "// $rule$" | ForEach-Object LineNumber)
    $actual = @($log | ForEach-Object {
        if ($_ -match "AnalyzerProbe\.cs\((\d+),\d+\).*?\b$rule\b") { [int]$Matches[1] }
    } | Sort-Object -Unique)
    if (Compare-Object -ReferenceObject $expected -DifferenceObject $actual) {
        throw "$rule inesperado. Linhas esperadas: $expected. Obtidas: $actual."
    }
    Write-Output "$rule validado no pacote para $Framework."
}
