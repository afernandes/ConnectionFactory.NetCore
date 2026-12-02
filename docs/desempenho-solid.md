# Desempenho da segunda prévia

A comparação cobre a primeira consulta e a projeção aquecida de 1.000 linhas com o DTO `PedidoLinha`. O critério de aceite é até 1,25× o tempo mediano do Dapper no SQLite compatível aquecido. A referência funcional é a implementação imediatamente anterior à extração do resolvedor de projeções. [Medição anterior](sqlite-modo-compativel.md)

## Resultado

**A meta de 1,25× foi atingida.** Na confirmação prolongada com SQLite e 1.000 linhas aquecidas, a mediana do modo compatível foi **718,12 µs**, frente a **738,31 µs do Dapper** (0,97×). O estrito mediu **723,39 µs**. Foram três lançamentos por método, cinco iterações de aquecimento e nove medidas por lançamento. Após o tratamento de valores atípicos do BenchmarkDotNet, restaram 26 medidas no compatível, 25 no Dapper e 24 no estrito. As médias foram, respectivamente, 746,92 µs, 744,43 µs e 750,53 µs. O MemoryDiagnoser registrou 121.312 B por consulta nos dois modos e 121.472 B no Dapper.

A primeira série exploratória curta registrou 954,33 µs no compatível e 606,67 µs no Dapper (1,57×). A série curta final registrou 1,14×. Frente a essa variação, repetimos a medição com mais lançamentos e com blocos alternados das duas versões no mesmo processo. Nos 48 pares aquecidos de 1.000 linhas, o tempo do compatível variou −1,0% contra o assembly anterior no SQLite e −0,1% no SQL Server. O estrito variou −1,4% e −1,1%, respectivamente. Essas diferenças são pequenas frente à dispersão entre séries. A razão pareada do novo compatível em relação ao Dapper foi 1,00× no SQLite e 0,98× no SQL Server.

## Medianas da matriz final

| Banco | Cache | Linhas | Dapper | Compatível | Estrito | Compatível / Dapper |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 27,84 ms | 33,49 ms | 36,04 ms | 1,20× |
| SQLite | Frio | 100 | 28,44 ms | 32,69 ms | 34,78 ms | 1,15× |
| SQLite | Frio | 1.000 | 23,88 ms | 26,24 ms | 27,91 ms | 1,10× |
| SQLite | Aquecido | 1 | 13,75 µs | 11,90 µs | 12,71 µs | 0,87× |
| SQLite | Aquecido | 100 | 89,00 µs | 89,84 µs | 87,43 µs | 1,01× |
| SQLite | Aquecido | 1.000 | 751,67 µs | 855,88 µs | 796,01 µs | 1,14× |
| SQL Server | Frio | 1 | 34,25 ms | 36,52 ms | 23,62 ms | 1,07× |
| SQL Server | Frio | 100 | 20,11 ms | 20,48 ms | 35,65 ms | 1,02× |
| SQL Server | Frio | 1.000 | 33,60 ms | 37,11 ms | 42,78 ms | 1,10× |
| SQL Server | Aquecido | 1 | 57,24 µs | 57,31 µs | 69,82 µs | 1,00× |
| SQL Server | Aquecido | 100 | 125,48 µs | 91,21 µs | 112,19 µs | 0,73× |
| SQL Server | Aquecido | 1.000 | 381,94 µs | 335,64 µs | 322,78 µs | 0,88× |

## Primeira consulta antes e depois

Cada par compara a versão anterior à refatoração e a segunda prévia em processos novos. Os tempos são as medianas de cada versão. A variação é calculada dentro de cada par, antes de tirar a mediana, por isso pode diferir da razão entre as duas colunas de tempo.

| Banco | Linhas | Modo | Anterior | Segunda prévia | Variação pareada | Pares com aumento |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| SQLite | 1 | Compatível | 25,85 ms | 27,75 ms | +4,57% | 7/10 |
| SQLite | 1 | Estrito | 30,03 ms | 30,91 ms | +2,98% | 7/10 |
| SQLite | 1.000 | Compatível | 28,63 ms | 29,36 ms | +0,32% | 5/10 |
| SQLite | 1.000 | Estrito | 30,41 ms | 31,05 ms | +2,62% | 6/10 |
| SQL Server | 1 | Compatível | 34,80 ms | 34,70 ms | +0,47% | 5/10 |
| SQL Server | 1 | Estrito | 39,41 ms | 38,70 ms | −1,29% | 3/10 |
| SQL Server | 1.000 | Compatível | 37,57 ms | 38,15 ms | +2,41% | 7/10 |
| SQL Server | 1.000 | Estrito | 40,59 ms | 43,68 ms | +10,00% | 9/10 |

Uma confirmação com **24 novos pares por cenário**, alternando a versão que executa primeiro, mediu **+2,55%** no SQL Server estrito com 1.000 linhas (38,32 e 40,88 ms, aumento em 16 de 24 pares). No SQLite compatível com uma linha, mediu **+3,01%** (27,13 e 27,62 ms, aumento em 15 de 24 pares). As duas séries apontaram aumento nesses casos frios, com magnitude variável. A meta de 1,25× aplica-se ao SQLite aquecido com 1.000 linhas.

## Condições

As séries rodaram no Windows 11 x64, Intel Core i7-12700H, SDK 11.0.100 e runtime .NET 10.0.15 em Release, com BenchmarkDotNet 0.15.8, Dapper 2.1.79, Microsoft.Data.Sqlite.Core 10.0.14 e Microsoft.Data.SqlClient 7.1.0. O SQL Server LocalDB foi a instância 17.0.4025.3 local. O projeto de benchmarks usa uma tabela de 1.000 pedidos, um filtro parametrizado, ordenação por chave e duas colunas, `Id` e `Nome`. Todas as implementações retornam uma lista materializada. A conexão já está aberta. O preparo usa Dapper `Execute`. O comando `--verify` confere quantidade, ordem e valores nos dois provedores.

- **Cache frio.** Três processos por caso, com uma primeira consulta medida por processo. A medição inclui a preparação e o primeiro uso do leitor tipado. O banco e o sistema operacional podem reutilizar seus caches.
- **Cache aquecido.** O ShortRun usa três iterações de aquecimento e três medidas. A série prolongada concentra-se no SQLite com 1.000 linhas. Para as tabelas, a razão é a mediana do ConnectionFactory dividida pela mediana do Dapper no mesmo perfil.
- **Antes e depois.** O ensaio aquecido carrega as duas versões em contextos distintos do mesmo processo. Alterna blocos de consultas por 24 rodadas e repete em outro processo com a ordem inicial invertida. O ensaio frio usa processos novos e alterna a DLL anterior, a nova e o Dapper por dez rodadas de cada banco e volume. Nas comparações pareadas, a variação é a mediana das razões de cada par menos um.

## Reprodução

Na raiz do repositório, execute em PowerShell com LocalDB disponível:

```powershell
$project = 'tests/ConnectionFactory.PerformanceTests'
dotnet build $project -c Release
foreach ($provider in 'sqlite','sqlserver') {
    if ($provider -eq 'sqlite') {
        Remove-Item Env:CF_BENCH_SQLSERVER -ErrorAction SilentlyContinue
    } else {
        $env:CF_BENCH_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=tempdb;Encrypt=false'
    }
    dotnet run --no-build -c Release --project $project -- --verify
    $filter = @('--filter', '*DapperQuery*', '*ConnectionFactoryQuery*', '*ConnectionFactoryStrict*', '--exporters', 'json')
    dotnet run --no-build -c Release --project $project -- @filter --artifacts "artifacts/benchmarks/$provider-aquecido"
    dotnet run --no-build -c Release --project $project -- @filter --cold --artifacts "artifacts/benchmarks/$provider-frio"
}
Remove-Item Env:CF_BENCH_SQLSERVER -ErrorAction SilentlyContinue
$alvo = @('--filter', '*DapperQuery*1000*', '*ConnectionFactoryQuery*1000*', '*ConnectionFactoryStrict*1000*')
dotnet run --no-build -c Release --project $project -- @alvo --launchCount 3 --iterationCount 9 --warmupCount 5 --exporters json --artifacts 'artifacts/benchmarks/sqlite-confirmacao'
```

O arquivo local `artifacts/benchmarks/refatoracao-solid.zip` reúne os JSON, os CSV, o resultado exploratório do SQLite, os executores pareados e os dois assemblies usados com seus hashes SHA-256.
