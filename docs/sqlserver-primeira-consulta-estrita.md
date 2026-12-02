# Primeira consulta estrita de 1.000 linhas no SQL Server

No SQL Server LocalDB, a primeira consulta estrita do ConnectionFactory mediu **32,50 ms**, contra **34,86 ms** do Dapper 2.1.79. A razão entre as medianas foi **0,9323×**. Nas 30 rodadas alternadas, a mediana das razões foi **0,8513×**. Ambas ficaram abaixo do limite de 1,00 definido antes da implementação. [Comparação anterior, na prévia 4](paridade-provedores.md#desempenho)

## Caso-alvo

BenchmarkDotNet 0.15.8, .NET 10.0.15, Windows x64, Intel Core i7-12700H e Microsoft.Data.SqlClient 7.1.0. A tabela temporária contém 1.000 pedidos, com `Id BIGINT` e `Nome varchar(64)`. O preparo usa Dapper `Execute` para as duas bibliotecas. Cada processo mede uma consulta tipada, com conexão aberta, ordenação por `Id` e zero aquecimento. A primeira leitura inclui vinculação dos parâmetros, chamada ao banco, construção do materializador, validação e preenchimento da lista. O cache de páginas do banco e o sistema operacional podem permanecer aquecidos.

| Implementação | Processos | Mediana | Quartis (25% a 75%) | Bytes por operação |
| --- | ---: | ---: | ---: | ---: |
| Dapper | 15 | 34,86 ms | 33,81 a 36,95 ms | 123.216 |
| ConnectionFactory estrito | 15 | 32,50 ms | 31,35 a 33,71 ms | 124.768 |

Na confirmação independente, cada rodada executou três processos novos com Dapper, prévia 4 e candidato. As seis ordens possíveis se repetiram cinco vezes. O candidato foi mais rápido que o Dapper em **25 de 30** rodadas e que a prévia 4 em **24 de 30**. A razão pareada candidato/prévia 4 foi **0,8880×**, melhora mediana de **11,2%**. O executor conferiu os campos e a ordem das 1.000 linhas em cada processo.

Na reprodução inicial, a DLL da prévia 4 mediu 45,72 ms e o Dapper 43,18 ms nos mesmos 15 lançamentos por método. A variação do próprio Dapper entre as duas séries mostra por que usamos os ensaios alternados para comparar as versões.

Na matriz exploratória com três processos por caso, a mediana estrita do SQL Server com 1.000 linhas foi **36,64 ms**, ante **35,77 ms** do Dapper (1,0243×). As séries maiores acima eram os dois critérios de aceite. Os resultados descrevem este DTO, este driver e este ambiente.

## O que mudou no leitor

Uma execução instrumentada da prévia 4, separada das medições de aceite, mostrou que a preparação do plano e a primeira linha consumiam mais tempo que a leitura das 999 linhas restantes. O código passou a devolver diretamente os valores que já têm o tipo esperado. A conversão existente continua atendendo os demais tipos.

A preparação do plano continua validando colunas ausentes ou ambíguas e os argumentos do construtor. Para uma propriedade presente, o leitor só precisa da anotação de nulabilidade quando o driver entrega `DBNull`. Nesse momento ele resolve o contrato de escrita dos setters, publica o resultado no plano e o reutiliza nas próximas linhas. `[AllowNull]` e `[DisallowNull]` seguem as regras de `NullabilityInfoContext`. Um valor incompatível continua identificando coluna, posição, membro e tipo esperado. [NullabilityInfo.WriteState no .NET](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.nullabilityinfo.writestate?view=net-10.0)

```csharp
var opcoes = new QueryOptions { StrictMapping = true };
var pedidos = session.Query<PedidoLinha>(Sql.Text(sql, new { Limite = 1000 }), opcoes);
```

## Regressão no SQLite e no SQL Server

A tabela mostra as medianas da matriz curta do candidato. As duas últimas colunas comparam tempos do candidato e da prévia 4 em execuções alternadas na mesma máquina. Cada variação é a mediana das razões individuais. Foram dez rodadas frias por banco e volume e 48 pares aquecidos por banco e volume. O CSV contém os tempos e as alocações das 36 combinações para cada versão.

| Banco | Cache | Linhas | Dapper | Compatível | Estrito | Compatível vs. prévia 4 | Estrito vs. prévia 4 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 25,45 ms | 22,36 ms | 27,56 ms | −9,1% | −10,0% |
| SQLite | Frio | 100 | 23,54 ms | 26,75 ms | 20,56 ms | −1,9% | −15,1% |
| SQLite | Frio | 1.000 | 22,29 ms | 22,15 ms | 27,36 ms | −0,1% | −19,6% |
| SQLite | Aquecido | 1 | 13,24 µs | 13,11 µs | 12,35 µs | +6,3% | +2,6% |
| SQLite | Aquecido | 100 | 84,24 µs | 91,53 µs | 82,06 µs | +2,4% | +2,3% |
| SQLite | Aquecido | 1.000 | 709,01 µs | 727,38 µs | 698,22 µs | +0,7% | −0,8% |
| SQL Server | Frio | 1 | 34,10 ms | 31,50 ms | 30,05 ms | −6,7% | −15,2% |
| SQL Server | Frio | 100 | 29,81 ms | 29,97 ms | 30,56 ms | −0,3% | −4,5% |
| SQL Server | Frio | 1.000 | 35,77 ms | 36,01 ms | 36,64 ms | −8,7% | −6,8% |
| SQL Server | Aquecido | 1 | 73,48 µs | 71,22 µs | 72,96 µs | +0,6% | +2,0% |
| SQL Server | Aquecido | 100 | 100,29 µs | 100,99 µs | 131,32 µs | +3,3% | +0,4% |
| SQL Server | Aquecido | 1.000 | 430,60 µs | 337,90 µs | 360,95 µs | +2,1% | −0,1% |

Todos os cenários frios tiveram mediana pareada menor que na prévia 4. Com 1.000 linhas aquecidas, o modo estrito variou **−0,8% no SQLite** e **−0,1% no SQL Server**. O MemoryDiagnoser registrou os mesmos bytes por operação antes e depois em todas as 36 combinações. Para 1.000 linhas, o estrito aquecido alocou 121.168 B no SQLite e 122.536 B no SQL Server. No SQL Server frio, o estrito alocou 1.552 B a mais que o Dapper.

Na confirmação prolongada do **SQLite aquecido com 1.000 linhas**, o Dapper mediu **714,23 µs**, o compatível **756,52 µs** e o estrito **725,85 µs**. A razão do compatível foi **1,0592×**, abaixo do teto de 1,25×. Foram três lançamentos, cinco iterações de aquecimento e nove medidas por lançamento. O BenchmarkDotNet reteve 23, 26 e 26 observações, respectivamente.

O maior aumento pareado foi **+6,3%** para uma linha compatível aquecida no SQLite. Repetimos esse cenário em quatro processos e 96 pares. A diferença caiu para **+1,5%**, com intervalo não paramétrico para a mediana de **−2,8% a +7,1%**. Os dados não confirmaram uma regressão nesse caso e ainda comportam uma pequena perda. Nos mesmos 96 pares do SQL Server aquecido com 100 linhas, o estrito ficou **2,2% mais rápido** que na prévia 4 (intervalo de −4,8% a −0,7%). Os intervalos usam estatísticas de ordem dentro de cada ensaio.

## Validação e reprodução

O build Release passou com avisos tratados como erros. Os **83 testes** passaram com SQL Server, SQLite, PostgreSQL, Oracle Free 23, Oracle XE 21, Firebird, DuckDB e SQL Server Compact disponíveis, sem testes ignorados. Os casos adicionados cobrem `DBNull` com destino `object`, anotações opostas no mesmo DTO e uma coluna obrigatória ausente em um resultado vazio no SQL Server.

O arquivo local contém os 12 relatórios JSON do BenchmarkDotNet, o CSV das 72 combinações de versão e cenário, as amostras alternadas, o TRX, os executores, as DLLs comparadas e seus hashes. O `LEIA-ME.md` do ZIP traz os comandos para repetir o caso-alvo e reconstruir as tabelas. [Dados e executores](../artifacts/benchmarks/sqlserver-primeira-consulta-estrita.zip)
