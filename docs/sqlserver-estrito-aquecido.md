# SQL Server aquecido com 1.000 linhas e mapeamento estrito

No SQL Server LocalDB, o modo estrito com 1.000 linhas aquecidas passou pelos dois critérios do BenchmarkDotNet. No perfil curto, a mediana ficou **10,1% abaixo do Dapper**. Na série prolongada, ficou **9,2% abaixo na mediana e 8,1% na média**. A primeira consulta preservou a economia de **22.448 B** e a vantagem de latência contra o Dapper. Nas comparações alternadas com a DLL anterior, a diferença de latência aquecida no SQL Server permaneceu dentro da variação entre rodadas.

## Consulta e ambiente

A mesma consulta parametrizada seleciona `Id BIGINT` e `Nome varchar(64)`, em ordem de ID. O preparo da tabela e a abertura da conexão ocorrem fora do tempo medido. O Dapper e os modos compatível e estrito devolvem a lista completa. A verificação funcional confere os IDs, os nomes e a ordem para 1, 100 e 1.000 linhas nos dois bancos. A referência é a DLL que eliminou o excedente de 1.552 B no SQL Server. [Plano e critérios de aceite](plano-sqlserver-estrito-aquecido.md) · [Entrega anterior](alocacoes-primeira-consulta-estrita.md)

## Investigação do materializador

No leitor nativo do Microsoft.Data.SqlClient, o plano estrito já escolhia getters tipados para propriedades inteiras. Para `string`, a leitura ainda passava por `GetValue`. O plano agora escolhe `IsDBNull` e `GetString` quando o tipo declarado da coluna e o destino são ambos `string`. A verificação de nulo chama a regra de nulabilidade existente e evita exceções para campos opcionais. A decisão se aplica aos setters tanto do materializador emitido em IL quanto do compilado por expressões. O cache de projeções já distingue o tipo do leitor, e os campos que exigem conversão continuam no caminho geral. O driver possui getters distintos para receber o objeto e para ler o texto nativo. [Implementação do SqlClient 7.1.0](https://github.com/dotnet/SqlClient/blob/v7.1.0/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/SqlDataReader.cs#L2426-L2457)

O diagnóstico repetiu a leitura do par `Id` e `Nome` sobre um registro já posicionado. Em 32 rodadas, as medianas por operação foram 68,54 ns com `GetValue`, 53,26 ns com `IsDBNull` e `GetString`, e 41,21 ns com `GetString` sobre texto garantidamente presente. Em outro ensaio, incluindo a execução SQL e o percurso das 1.000 linhas, as medianas foram 405,73 µs com `GetValue` e 419,87 µs com a verificação de nulo e o getter tipado. Ambas alocaram 48.352 B nessa consulta com soma de verificação. Os ensaios isolados ajudam a localizar o custo da leitura. Os critérios de aceite usam a consulta pública que constrói os objetos e a lista.

## BenchmarkDotNet no SQL Server com 1.000 linhas

| Série | Mediana Dapper | Mediana estrito | Razão das medianas | Média Dapper | Média estrito | Razão das médias |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Anterior · curta | 302,22 µs | 346,72 µs | 1,1473× | 328,38 µs | 341,53 µs | 1,0400× |
| Anterior · prolongada | 278,86 µs | 237,36 µs | 0,8512× | 277,11 µs | 239,82 µs | 0,8654× |
| Atual · curta | 330,76 µs | 297,43 µs | 0,8992× | 331,25 µs | 297,10 µs | 0,8969× |
| Atual · prolongada | 361,70 µs | 328,24 µs | 0,9075× | 359,92 µs | 330,71 µs | 0,9188× |
| Atual · matriz curta de três volumes | 477,07 µs | 311,08 µs | 0,6521× | 480,23 µs | 314,87 µs | 0,6557× |

Na série prolongada da versão atual, as medianas das nove iterações reais em cada processo foram **339,78 / 377,02 / 364,06 µs** para o Dapper e **310,62 / 328,24 / 332,49 µs** para o estrito. As estatísticas agregadas do BenchmarkDotNet retiveram 25 e 25 observações, respectivamente. As tabelas usam razões entre os valores absolutos publicados.

Na referência, o perfil curto agrupava todas as iterações de um método em um único processo. O ensaio alternado rotacionava os métodos a cada 24 consultas. Na reprodução com a mesma DLL, aumentar o número de lançamentos e aquecimentos do BenchmarkDotNet já inverteu a ordem. Além disso, nos blocos fixos de 2.048 invocações a mediana da referência favoreceu o estrito e a média favoreceu o Dapper. As amostras mostram sensibilidade ao aquecimento, à duração dos blocos e à agregação. Os ensaios não isolam uma causa física específica, como frequência da CPU ou compilação em camadas. A verificação da mudança de código usa as duas DLLs alternadas na mesma máquina.

## Primeira consulta no SQL Server

| Implementação | Mediana, 15 processos | Bytes/op no MemoryDiagnoser | Mediana dos bytes na thread, 30 primeiras chamadas |
| --- | ---: | ---: | ---: |
| Dapper | 32,86 ms | 123.216 B | 154.596 B |
| ConnectionFactory estrito | 32,39 ms | 100.768 B | 118.608 B |

O estrito alocou **22.448 B a menos** por operação no diagnóstico de memória. A medição direta envolve a primeira chamada síncrona em cada processo e exclui a conferência posterior dos 1.000 pares de valores. Em 30 rodadas frias, a mediana das razões de latência foi **0,9043× contra o Dapper** e **0,9759× contra a DLL anterior**. Os intervalos pelas estatísticas de ordem 10 e 21 foram 0,8353× a 0,9579× e 0,9355× a 1,0770×, respectivamente. Os caches de páginas do banco e do sistema operacional podem permanecer aquecidos.

## SQLite e SQL Server com 1, 100 e 1.000 linhas

Cada célula mostra **mediana de latência / bytes alocados por operação**. O perfil frio usa três processos novos por caso e o aquecido usa o `ShortRun`. Os CSVs também registram médias e quartis.

| Banco | Cache | Linhas | Dapper | Compatível | Estrito |
| --- | --- | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 29,33 ms / 1.896 B | 24,31 ms / 3.232 B | 21,59 ms / 3.232 B |
| SQLite | Frio | 100 | 22,81 ms / 13.512 B | 21,65 ms / 14.848 B | 22,71 ms / 14.848 B |
| SQLite | Frio | 1.000 | 24,08 ms / 121.520 B | 21,73 ms / 122.856 B | 22,45 ms / 122.856 B |
| SQLite | Aquecido | 1 | 11,92 µs / 1.848 B | 11,44 µs / 1.544 B | 12,74 µs / 1.544 B |
| SQLite | Aquecido | 100 | 80,71 µs / 13.464 B | 78,94 µs / 13.160 B | 81,15 µs / 13.160 B |
| SQLite | Aquecido | 1.000 | 902,87 µs / 121.472 B | 807,79 µs / 121.168 B | 690,96 µs / 121.168 B |
| SQL Server | Frio | 1 | 39,29 ms / 3.552 B | 38,01 ms / 5.104 B | 46,58 ms / 5.080 B |
| SQL Server | Frio | 100 | 41,79 ms / 15.168 B | 38,73 ms / 16.720 B | 39,70 ms / 14.320 B |
| SQL Server | Frio | 1.000 | 37,88 ms / 123.216 B | 34,93 ms / 124.768 B | 31,73 ms / 100.768 B |
| SQL Server | Aquecido | 1 | 85,33 µs / 2.960 B | 65,91 µs / 2.872 B | 64,77 µs / 2.848 B |
| SQL Server | Aquecido | 100 | 100,41 µs / 14.576 B | 107,29 µs / 14.488 B | 106,10 µs / 12.088 B |
| SQL Server | Aquecido | 1.000 | 477,07 µs / 122.624 B | 359,82 µs / 122.536 B | 311,08 µs / 98.536 B |

Na confirmação prolongada do SQLite aquecido com 1.000 linhas, o Dapper mediu **776,18 µs**, o compatível **857,51 µs** e o estrito **815,78 µs**. A razão compatível/Dapper foi **1,1048×**, frente ao teto de 1,25×.

## Versões alternadas, 1.000 linhas aquecidas

Em quatro processos, cada bloco mede 24 consultas. A ordem dos métodos alterna, assim como a ordem de carga das duas versões. A tabela resume 96 razões por comparação. Os limites descritivos usam as observações ordenadas nas posições 38 e 59, dentro de cada ensaio.

| Banco | Modo | Referência | Variação mediana | Intervalo |
| --- | --- | --- | ---: | ---: |
| SQLite | Estrito | DLL anterior | +1,2% | −1,9% a +5,7% |
| SQLite | Estrito | Dapper | +0,4% | −1,4% a +2,1% |
| SQLite | Compatível | DLL anterior | +2,6% | +0,8% a +5,3% |
| SQLite | Compatível | Dapper | +4,2% | +1,5% a +5,7% |
| SQL Server | Estrito | DLL anterior | +1,7% | −0,8% a +5,7% |
| SQL Server | Estrito | Dapper | −5,4% | −8,0% a −2,1% |
| SQL Server | Compatível | DLL anterior | −3,9% | −5,7% a +3,8% |
| SQL Server | Compatível | Dapper | −1,5% | −3,8% a +1,1% |


A confirmação trocou as DLLs entre as duas posições do executor e acrescentou 96 pares por comparação. No SQLite compatível, a variação de +2,6% em relação à DLL anterior passou a 0,02% (intervalo de −2,5% a +4,4%). No SQL Server estrito, a variação em relação à DLL anterior foi +1,7% no ensaio inicial e +1,2% no invertido, com ambos os intervalos contendo a paridade. Frente ao Dapper, o ensaio invertido deu 0,9827× (intervalo de 0,9344× a 1,0115×). A mudança atingiu a meta no BenchmarkDotNet. Os pares não demonstraram um ganho de latência sobre a DLL anterior nesse volume.

Na matriz alternada fria, a DLL atual apresentou medianas maiores no SQL Server compatível com 100 linhas e nos modos compatível e estrito do SQLite com 100 linhas. Cada cenário foi repetido em 24 pares de processos novos, invertendo a ordem de execução a cada rodada.

| Caso frio, 100 linhas | Variação atual/anterior | Intervalo |
| --- | ---: | ---: |
| SQLite compatível | −3,0% | −9,2% a +12,1% |
| SQLite estrito | −0,7% | −14,9% a +4,1% |
| SQL Server compatível | −4,3% | −12,3% a +2,6% |

## Efeito do aquecimento com a DLL de referência

Um controle adicional manteve a mesma biblioteca, o mesmo SQL, blocos de 24 consultas, três processos por método e nove iterações medidas. O projeto do controle usa os mesmos fontes do benchmark e carrega a DLL anterior por referência direta, verificada por SHA-256. Apenas a quantidade de iterações de aquecimento varia entre as duas linhas.

| Aquecimentos | Consultas de aquecimento por processo | Mediana Dapper | Mediana estrito | Estrito/Dapper |
| ---: | ---: | ---: | ---: | ---: |
| 8 | 192 | 517,48 µs | 414,05 µs | 0,8001× |
| 683 | 16.392 | 402,11 µs | 357,37 µs | 0,8887× |

O aquecimento adicional reduziu a mediana de ambos os métodos nesse controle. Mesmo com oito aquecimentos, o primeiro ensaio de blocos de 24 havia registrado 1,2024× da latência do Dapper e a nova execução registrou 0,8001×. O BenchmarkDotNet sinalizou iterações curtas nesses blocos. A configuração e a variação entre execuções influenciam a comparação histórica. A série prolongada final usa o piloto normal do BenchmarkDotNet e as duas bibliotecas recebem a mesma configuração.

## Validação e reprodução

Windows 11 x64, Intel Core i7-12700H, .NET 10.0.15, BenchmarkDotNet 0.15.8, Dapper 2.1.79, Microsoft.Data.SqlClient 7.1.0 e Microsoft.Data.Sqlite.Core 10.0.14. A compilação Release passou nos três frameworks de destino, com avisos tratados como erros. Os **86 testes passaram sem falhas nem testes ignorados**, com as integrações de banco disponíveis. O novo caso cobre Unicode, string vazia, espaços finais de `nchar`, XML, conversão de `sql_variant` e `NULL`. A suíte também cobre anotações de nulabilidade, campos obrigatórios ausentes, construtores e a reutilização do DTO entre leitores.

O ZIP contém os relatórios JSON, as amostras alternadas originais e invertidas, o TRX, os executores, as DLLs medidas, os hashes e os comandos de reprodução. [Evidências e executores](../artifacts/benchmarks/sqlserver-estrito-aquecido.zip)
