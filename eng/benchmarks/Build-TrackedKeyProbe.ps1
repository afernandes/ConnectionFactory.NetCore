# Build a disposable prototype. Never patch or replace the product or pack this DLL.
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/../.."
try {
    $root = "artifacts/tracked-" + [Guid]::NewGuid().ToString('N')
    $proj = "$root/experimental"
    $bench = 'tests/TramaSql.WriteBenchmarks'
    $null = New-Item -ItemType Directory -Path $proj
    Copy-Item src/TramaSql/Writes/BulkSql.cs "$proj/BulkSql.cs"
    git apply "--directory=$proj" eng/benchmarks/TrackedKeyProbe.patch
    if ($LASTEXITCODE) { throw 'Experimental patch no longer matches the current source.' }
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <IsPackable>false</IsPackable>
    <TargetFramework>net10.0</TargetFramework>
    <Version>2.0.0-preview.8</Version>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../../../src/TramaSql/**/*.cs" Exclude="../../../src/TramaSql/obj/**;../../../src/TramaSql/bin/**;../../../src/TramaSql/Writes/BulkSql.cs" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" Version="8.0.3" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath "$proj/TramaSql.csproj" -Encoding UTF8
    foreach ($project in $proj, $bench) {
        dotnet build $project -c Release | Out-Host
        if ($LASTEXITCODE) { throw "Cannot build $project." }
    }
    Copy-Item -Recurse "$bench/bin/Release/net10.0" "$root/run"
    Copy-Item -Force "$proj/bin/Release/net10.0/TramaSql.dll" "$root/run/"
    (Resolve-Path "$root/run/TramaSql.WriteBenchmarks.dll").Path
}
finally {
    Pop-Location
}
