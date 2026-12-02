# Alocações da primeira consulta estrita no SQL Server

Na primeira consulta estrita de 1.000 linhas, o ConnectionFactory passou de **124.232 B para 100.232 B** por operação. O Dapper 2.1.79 alocou **122.680 B**. A economia de 24.000 B eliminou o excedente de 1.552 B e deixou o modo estrito **22.448 B (18,3%) abaixo do Dapper**. A consulta materializou a mesma lista de pedidos nas três implementações. [Plano e critérios de aceite](plano-alocacoes-primeira-consulta-estrita.md)

## SQL Server com 1.000 linhas e cache frio

| Série | Implementação | Mediana da primeira consulta | Bytes por operação (MemoryDiagnoser) |
| --- | --- | ---: | ---: |
| Antes | Dapper | 37,61 ms | 122.680 B |
| Antes | ConnectionFactory estrito | 35,24 ms | 124.232 B |
| Depois | Dapper | 31,93 ms | 122.680 B |
| Depois | ConnectionFactory estrito | 31,22 ms | 100.232 B |

Cada entrada representa 15 processos novos, com uma consulta cronometrada por processo e sem aquecimento do materializador. A abertura da conexão e o preparo da tabela temporária antecedem a medição. Os caches do banco e do sistema operacional podem estar aquecidos. A referência anterior é a DLL da entrega que reduziu a latência. [Relatório da entrega anterior](sqlserver-primeira-consulta-estrita.md)

Uma verificação independente alternou Dapper, DLL anterior e DLL nova em **30 rodadas**, repetindo as seis ordens possíveis. Em cada processo, o executor contou os bytes da thread durante a primeira chamada síncrona e conferiu depois os 1.000 pares de `Id` e `Nome` na ordem esperada. As medianas dessa contagem foram **154.584 B** para o Dapper, **148.496 B** para a DLL anterior e **118.800 B** para a nova. A nova DLL alocou menos em 30 de 30 rodadas contra o Dapper e em 30 de 30 contra a anterior. Dentro de cada rodada, a diferença mediana foi **-29.616 B** contra o Dapper e **-23.528 B** contra a anterior. O MemoryDiagnoser coleta as estatísticas de memória em uma invocação adicional após a cronometragem. Isso explica por que a tabela e a medição direta observam momentos diferentes da execução. [Implementação do BenchmarkDotNet 0.15.8](https://github.com/dotnet/BenchmarkDotNet/blob/v0.15.8/src/BenchmarkDotNet/Engines/Engine.cs#L126-L128)

A mediana da razão de latência dentro de cada rodada foi **0,9054×** contra o Dapper e **1,0102×** contra a DLL anterior. A nova implementação foi mais rápida em 24 de 30 rodadas contra o Dapper e em 14 de 30 contra a anterior. Os intervalos não paramétricos para a mediana foram, respectivamente, **0,8556× a 0,9471×** e **0,9480× a 1,0437×**, pelos valores de ordem 10 e 21. A dispersão entre processos deve ser considerada junto das diferenças de mediana.

## Origem dos 24.000 bytes

O `Id` é um `bigint` recebido por uma propriedade `long`. A leitura anterior usava `GetValue`, que devolve um `object` e aloca uma caixa para cada inteiro. Em quatro repetições sobre 1.000 inteiros do mesmo tipo de leitor, `GetValue` alocou **24.000 B** por passagem. Tanto `GetFieldValue<long>` quanto `GetInt64` alocaram **0 B** no trecho de leitura. O teste conferiu a soma dos IDs ao final de cada passagem.

O materializador estrito escolhe o getter específico ao construir o plano de propriedades quando o `SqlDataReader` do Microsoft.Data.SqlClient declara um inteiro compatível exatamente com `byte`, `short`, `int` ou `long` do destino. Uma única chamada ao driver lê o valor e detecta o nulo. Se o driver sinalizar `SqlNullValueException`, a regra usual de nulabilidade do membro decide o resultado e conserva o diagnóstico. A projeção continua validando as colunas. Para conversões, argumentos de construtor e outros tipos ou leitores, o código mantém a leitura geral. O cache estrito considera o tipo concreto do leitor para preservar o comportamento quando um mesmo DTO passa de SQL Server para SQLite. [GetInt64 do SqlDataReader](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqldatareader.getint64)

Na versão intermediária, `IsDBNull` e `GetFieldValue<T>` eliminaram o boxing, mas aumentaram a latência aquecida com 1.000 linhas no SQL Server em **4,3%** contra a DLL anterior, em 96 pares. Essa observação motivou a substituição pelas leituras `GetByte`, `GetInt16`, `GetInt32` e `GetInt64` com uma chamada por inteiro.

## SQLite e SQL Server, cache frio e aquecido

Cada célula mostra **mediana de latência / bytes por operação**. A matriz de 36 combinações usa três processos por caso frio e o perfil `ShortRun` aquecido. O caso-alvo e o SQLite aquecido com 1.000 linhas contam também com séries maiores.

| Banco | Cache | Linhas | Dapper | Compatível | Estrito |
| --- | --- | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 20,83 ms / 1.896 B | 24,35 ms / 3.232 B | 24,59 ms / 3.232 B |
| SQLite | Frio | 100 | 23,42 ms / 13.512 B | 19,44 ms / 14.848 B | 22,88 ms / 14.848 B |
| SQLite | Frio | 1.000 | 22,29 ms / 121.520 B | 20,44 ms / 122.856 B | 20,63 ms / 122.856 B |
| SQLite | Aquecido | 1 | 11,58 µs / 1.848 B | 10,69 µs / 1.544 B | 10,90 µs / 1.544 B |
| SQLite | Aquecido | 100 | 80,78 µs / 13.464 B | 80,55 µs / 13.160 B | 79,71 µs / 13.160 B |
| SQLite | Aquecido | 1.000 | 693,98 µs / 121.472 B | 696,76 µs / 121.168 B | 677,31 µs / 121.168 B |
| SQL Server | Frio | 1 | 29,51 ms / 3.016 B | 28,27 ms / 4.568 B | 28,85 ms / 4.544 B |
| SQL Server | Frio | 100 | 34,03 ms / 14.632 B | 28,30 ms / 16.184 B | 28,85 ms / 13.784 B |
| SQL Server | Frio | 1.000 | 35,94 ms / 122.680 B | 31,07 ms / 124.232 B | 34,49 ms / 100.232 B |
| SQL Server | Aquecido | 1 | 58,39 µs / 2.960 B | 57,44 µs / 2.872 B | 55,10 µs / 2.848 B |
| SQL Server | Aquecido | 100 | 88,44 µs / 14.576 B | 86,30 µs / 14.488 B | 84,40 µs / 12.088 B |
| SQL Server | Aquecido | 1.000 | 315,19 µs / 122.624 B | 301,00 µs / 122.536 B | 345,54 µs / 98.536 B |

Na matriz curta, o SQL Server estrito com 1.000 linhas frias mediu 34,49 ms, ante 35,94 ms do Dapper. As séries de 15 processos por método e 30 rodadas alternadas são os dois critérios de latência definidos antes da otimização. Com uma linha fria, o custo fixo ainda aparece e o estrito alocou 1.528 B a mais que o Dapper.

No SQLite aquecido com 1.000 linhas, a série prolongada mediu **706,85 µs** para o Dapper, **706,23 µs** para o compatível e **680,30 µs** para o estrito. A razão compatível/Dapper foi **0,9991×** e o teto aprovado é 1,25×. Foram três lançamentos, cinco iterações de aquecimento e nove de medição por lançamento. O BenchmarkDotNet reteve 23, 26 e 26 observações, respectivamente.

No SQL Server aquecido, o estrito economizou **24 B, 2.400 B e 24.000 B** frente à DLL anterior para 1, 100 e 1.000 linhas, respectivamente. No SQLite, os bytes por operação se mantiveram nas 18 combinações. Na matriz fria arquivada da entrega anterior, Dapper e ConnectionFactory alocavam 536 B a mais no SQL Server que na reprodução atual, além da economia por inteiro do estrito. Por isso a tabela do caso-alvo usa a reprodução que mediu o Dapper nos mesmos 122.680 B antes e depois da alteração.

## Regressão em relação à DLL anterior

O ensaio alternado comparou as DLLs congeladas na mesma máquina. Foram 10 rodadas em processos novos e 48 pares aquecidos por banco e volume. As séries suplementares compararam consultas aquecidas com 1 e 1.000 linhas em 96 pares por banco e cinco casos frios em 24 pares cada. A tabela usa a mediana das razões dentro dos pares. Valores positivos correspondem a mais tempo na versão nova.

| Banco | Cache | Linhas | Modo | Pares | Variação da latência | Intervalo para a mediana |
| --- | --- | ---: | --- | ---: | ---: | ---: |
| SQLite | Aquecido | 1.000 | Compatível | 96 | −0,1% | −1,5% a +1,2% |
| SQLite | Aquecido | 1.000 | Estrito | 96 | −0,1% | −1,6% a +1,5% |
| SQL Server | Aquecido | 1.000 | Compatível | 96 | −1,4% | −5,0% a +2,2% |
| SQL Server | Aquecido | 1.000 | Estrito | 96 | −8,3% | −11,5% a −6,3% |
| SQLite | Aquecido | 1 | Compatível | 96 | −0,2% | −1,3% a +0,6% |
| SQLite | Aquecido | 1 | Estrito | 96 | −1,4% | −2,7% a −0,8% |
| SQL Server | Aquecido | 1 | Compatível | 96 | +1,2% | −1,4% a +2,9% |
| SQL Server | Aquecido | 1 | Estrito | 96 | +0,4% | −3,0% a +1,7% |
| SQLite | Frio | 100 | Estrito | 24 | +1,3% | −5,6% a +7,4% |
| SQL Server | Frio | 1 | Compatível | 24 | +0,9% | −4,9% a +8,5% |
| SQL Server | Frio | 1 | Estrito | 24 | −1,9% | −6,7% a +7,1% |
| SQL Server | Frio | 100 | Estrito | 24 | +1,2% | −3,6% a +8,0% |
| SQL Server | Frio | 1.000 | Compatível | 24 | +3,8% | −3,8% a +9,0% |

Os intervalos descritivos usam estatísticas de ordem em cada ensaio. Os CSVs mostram as 24 comparações por banco, volume, modo e estado do cache, incluindo as que ficaram mais lentas, além dos controles Dapper.

Com 1.000 linhas aquecidas no SQL Server, a série curta do BenchmarkDotNet mediu **345,54 µs** no estrito e **315,19 µs** no Dapper. Na comparação dentro dos mesmos 96 pares, a mediana estrito/Dapper foi **0,9019×** (intervalo de **0,8758× a 0,9170×**) e a razão estrito/DLL anterior foi **0,9167×**. As duas metodologias deram ordens diferentes frente ao Dapper. Em relação à DLL anterior, os ensaios alternados de 48 e 96 pares mostraram menor latência mediana no modo estrito com 1.000 linhas aquecidas.

No SQLite compatível aquecido com uma linha, a série inicial de 48 pares apontou +1,9% de latência. Na repetição em 96 pares, a diferença foi −0,2%, com intervalo de −1,3% a +0,6%. Todos os intervalos das cinco confirmações frias incluem a paridade com a versão anterior.

## Ambiente e validação

O ensaio usou Windows 11 x64, Intel Core i7-12700H, .NET 10.0.15, BenchmarkDotNet 0.15.8, Dapper 2.1.79, Microsoft.Data.SqlClient 7.1.0 e Microsoft.Data.Sqlite.Core 10.0.14. Nos dois bancos, a verificação prévia comparou contagem, campos e ordem das linhas. A compilação Release dos três frameworks de destino passou com avisos tratados como erros. Os **85 testes passaram, sem falhas nem testes ignorados**, com os provedores de integração disponíveis.

Os casos de regressão cobrem os limites de `tinyint`, `smallint`, `int` e `bigint`, a atribuição em uma struct, a rejeição de `DBNull` em membro obrigatório, conversões de texto e `sql_variant`, e a reutilização do mesmo DTO entre SQL Server e SQLite com tipos diferentes em linhas sucessivas. O erro conserva coluna, ordinal, membro, tipo esperado e contexto da operação.

O arquivo de evidências reúne as séries do BenchmarkDotNet, amostras individuais, tabelas comparativas, TRX, hashes das DLLs e executores. O `LEIA-ME.md` traz os comandos para repetir as medições. [Dados brutos e reprodução](../artifacts/benchmarks/alocacoes-primeira-consulta-estrita.zip)
