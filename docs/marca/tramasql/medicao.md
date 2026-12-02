# Consulta aquecida de 1.000 linhas com Dapper 2.1.100

Em 2 de dezembro de 2026, o modo estrito da prévia 7 apresentou tempo médio **27,0% menor no SQLite** e **44,6% maior no SQL Server LocalDB** do que o Dapper 2.1.100. A alocação gerenciada foi cerca de 20% menor nos dois bancos. A dispersão entre as medições recomenda publicar o cenário junto com os números.

| Banco e método | Média (µs) | Mediana (µs) | Desvio-padrão (µs) | Tempo relativo¹ | Bytes alocados por consulta |
| --- | ---: | ---: | ---: | ---: | ---: |
| SQLite · Dapper | 748,0 | 715,8 | 71,0 | 1,000 | 121.472 |
| SQLite · Compatível | 631,8 | 628,2 | 10,2 | 0,845 | 97.048 |
| SQLite · Estrito | 545,9 | 455,1 | 152,6 | 0,730 | 97.048 |
| SQL Server · Dapper | 336,4 | 336,4 | 21,1 | 1,000 | 122.624 |
| SQL Server · Compatível | 451,6 | 416,6 | 133,8 | 1,342 | 98.456 |
| SQL Server · Estrito | 486,5 | 484,3 | 99,1 | 1,446 | 98.457 |

¹ Média do método dividida pela média do Dapper no mesmo banco. O BenchmarkDotNet também calcula uma distribuição de razões, cuja média pode diferir deste quociente. Os JSONs trazem todas as observações. [SQLite](evidencias/sqlite.json) · [SQL Server](evidencias/sqlserver.json)

## O que foi comparado

- Windows 11, Intel Core i7-12700H, SDK .NET 11.0.100, runtime .NET 10.0.15 x64, Release, BenchmarkDotNet 0.15.8. SQLite em memória com Microsoft.Data.Sqlite.Core 10.0.14. SQL Server LocalDB com Microsoft.Data.SqlClient 7.1.0.
- `ConnectionFactory.NetCore 2.0.0-preview.7` foi carregado do pacote local. SHA-256 da DLL .NET 10: `7e2024c71fa4e1fda2aed5eaa97d44dacff3c15838206701a472fe43caac34a1`. O executor usou `Dapper 2.1.100`. [Dependências exatas](evidencias/BrandQueryBenchmarks.csproj.txt)
- Os três métodos executaram uma consulta síncrona parametrizada com a conexão aberta. O SQL devolve `Id` e `Nome` em ordem. Cada método devolve uma lista completa de 1.000 DTOs. O texto, o objeto de parâmetros do Dapper e o descritor `Sql` da biblioteca foram criados no preparo. A medição exclui o custo de preparar esses objetos por chamada, de abrir a conexão e de inserir os dados. [Código dos métodos](../../../tests/ConnectionFactory.PerformanceTests/QueryBenchmarks.cs)
- Para cada método, três processos, cinco iterações de aquecimento e sete de medição por processo, com tratamento padrão de outliers do BenchmarkDotNet. SQLite e SQL Server rodaram em sequência. Um verificador separado comparou valores, ordem e quantidade para 1, 100 e 1.000 linhas nos dois bancos. [Verificação SQLite](evidencias/sqlite-verificacao.txt) · [Verificação SQL Server](evidencias/sqlserver-verificacao.txt)

A matriz anterior, com Dapper 2.1.79, favoreceu a prévia 7 nas medianas pareadas de 1.000 linhas aquecidas em ambos os bancos. O resultado atual em LocalDB justifica repetir a comparação das versões em blocos pareados. A diferença entre as duas rodadas, por si só, não identifica a causa. Primeira consulta, API assíncrona, projeções mais largas e outros bancos ficaram fora desta rodada. [Matriz histórica com cenários frios e aquecidos](../../desempenho-preview-7.md)

## Como reproduzir

Na raiz do checkout da prévia 7, use PowerShell, .NET 10 e um SDK compatível. Para o segundo banco, é preciso ter a instância `MSSQLLocalDB` disponível. Os relatórios exportados e o projeto de medição ficarão em uma pasta temporária. O executor e as consultas vêm do mesmo diretório de testes usado na medição.

```powershell
$run = New-Item -Type Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))
$runner = New-Item -Type Directory -Path (Join-Path $run.FullName 'runner')
$packages = Join-Path $run.FullName 'packages'
dotnet pack ./src/ConnectionFactory -c Release -o $packages
if ($LASTEXITCODE) { throw 'Falha ao empacotar a prévia 7.' }
Copy-Item ./tests/ConnectionFactory.PerformanceTests/*.cs $runner.FullName
Copy-Item ./docs/marca/tramasql/evidencias/BrandQueryBenchmarks.csproj.txt (Join-Path $runner.FullName 'BrandQueryBenchmarks.csproj')

Push-Location $runner.FullName
$bancoAnterior = $env:CF_BENCH_SQLSERVER
try {
    dotnet restore --source $packages --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE) { throw 'Falha no restore.' }
    dotnet build -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Falha no build.' }
    $filtros = '*DapperQuery(Rows: 1000)', '*ConnectionFactoryQuery(Rows: 1000)', '*ConnectionFactoryStrict(Rows: 1000)'
    foreach ($banco in 'sqlite', 'sqlserver') {
        $env:CF_BENCH_SQLSERVER = if ($banco -eq 'sqlserver') {
            'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=tempdb;Encrypt=false'
        } else { $null }
        dotnet run -c Release --no-build -- --verify
        if ($LASTEXITCODE) { throw "Falha na equivalência em $banco." }
        dotnet run -c Release --no-build -- --filter @filtros --launchCount 3 --warmupCount 5 --iterationCount 7 --exporters json --artifacts (Join-Path $run.FullName $banco)
        if ($LASTEXITCODE) { throw "Falha no benchmark em $banco." }
    }
} finally {
    $env:CF_BENCH_SQLSERVER = $bancoAnterior
    Pop-Location
}
$run.FullName
```
