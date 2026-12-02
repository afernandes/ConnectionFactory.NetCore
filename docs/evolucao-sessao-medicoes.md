# Medições da evolução da sessão e escrita em lote

## Consultas contra Dapper

Windows x64, .NET 10, Dapper 2.1.79, BenchmarkDotNet 0.15.8, SQLite em memória e SQL Server LocalDB. Mesma consulta ordenada de duas colunas e mesmos volumes do relatório anterior, com conexão já aberta. Cada coluna de tempo é a mediana do método. A matriz curta usa três lançamentos de uma iteração a frio e o ShortRun aquecido. A confirmação prolongada usa três lançamentos, cinco aquecimentos e nove iterações medidas por lançamento. Frio se refere ao processo cliente. Os caches do servidor podem permanecer aquecidos.

| Banco | Perfil | Linhas | Unidade | Dapper | Compatível | Estrito | Estrito/Dapper | Comp./Dapper | B/op Dapper / comp. / estrito |
|---|---|---|---|---|---|---|---|---|---|
| SQL Server | Frio | 1 | ms | 25,34 | 25,84 | 24,88 | 0,982× | 1,020× | 3.552 / 5.024 / 5.000 |
| SQL Server | Frio | 100 | ms | 22,53 | 26,41 | 24,91 | 1,105× | 1,172× | 15.168 / 16.640 / 14.240 |
| SQL Server | Frio | 1000 | ms | 35,30 | 41,35 | 31,64 | 0,897× | 1,171× | 123.240 / 124.712 / 100.688 |
| SQL Server | Aquecido | 1 | µs | 129,65 | 125,83 | 110,20 | 0,850× | 0,971× | 2.960 / 2.792 / 2.768 |
| SQL Server | Aquecido | 100 | µs | 163,56 | 145,70 | 159,54 | 0,975× | 0,891× | 14.576 / 14.408 / 12.008 |
| SQL Server | Aquecido | 1000 | µs | 440,82 | 405,46 | 393,13 | 0,892× | 0,920× | 122.624 / 122.456 / 98.456 |
| SQL Server | Aquecido prolongado | 1000 | µs | 366,12 | 407,53 | 382,74 | 1,045× | 1,113× | 122.624 / 122.456 / 98.456 |
| SQLite | Frio | 1 | ms | 18,03 | 15,48 | 16,61 | 0,921× | 0,858× | 1.896 / 3.152 / 3.152 |
| SQLite | Frio | 100 | ms | 15,98 | 18,96 | 14,42 | 0,902× | 1,187× | 13.512 / 14.768 / 14.768 |
| SQLite | Frio | 1000 | ms | 16,18 | 16,70 | 14,48 | 0,895× | 1,033× | 121.520 / 122.776 / 122.776 |
| SQLite | Aquecido | 1 | µs | 5,04 | 12,22 | 13,99 | 2,774× | 2,423× | 1.848 / 1.464 / 1.464 |
| SQLite | Aquecido | 100 | µs | 93,93 | 84,88 | 106,01 | 1,129× | 0,904× | 13.464 / 13.080 / 13.080 |
| SQLite | Aquecido | 1000 | µs | 1.004,21 | 843,13 | 863,74 | 0,860× | 0,840× | 121.472 / 121.088 / 121.088 |
| SQLite | Aquecido prolongado | 1000 | µs | 787,24 | 778,69 | 587,72 | 0,747× | 0,989× | 121.472 / 121.088 / 121.088 |

## Confirmação aquecida de 1.000 linhas no SQL Server

A série curta favoreceu o estrito e a prolongada favoreceu o Dapper. Para verificar a sensibilidade à ordem, cada bloco abaixo executou os dois métodos em processos separados do BenchmarkDotNet, com um lançamento, cinco aquecimentos e nove iterações medidas por método. A ordem foi definida antes dos resultados. A mediana das quatro razões de medianas foi **0,988×**. A mediana das quatro razões de médias foi **0,971×**. No controle em que os métodos se alternam dentro de um processo, a mediana de 48 razões estrito/Dapper foi 0,955×. São protocolos distintos.

| Bloco | Primeiro | Dapper µs | Estrito µs | Razão das medianas | Razão das médias |
|---|---|---|---|---|---|
| 1 | Dapper | 272,65 | 277,23 | 1,017× | 0,997× |
| 2 | Estrito | 261,02 | 250,62 | 0,960× | 1,102× |
| 3 | Estrito | 336,27 | 236,61 | 0,704× | 0,719× |
| 4 | Dapper | 269,56 | 273,63 | 1,015× | 0,946× |

## Primeira consulta estrita no SQL Server

Ensaio adicional com 1.000 linhas, 18 processos novos por método, ordem alternada e conferência dos valores após o cronômetro. As medianas foram 30,01 ms na entrega, 25,56 ms na DLL anterior e 30,02 ms no Dapper. As medianas por thread foram 118.584, 118.608 e 148.416 bytes, respectivamente. A coluna B/op da matriz vem de outro diagnóstico, o MemoryDiagnoser.

A confirmação em 36 rodadas adicionais usou as seis permutações dos três métodos, cada uma repetida seis vezes. As medianas da primeira consulta foram **19,58 ms na entrega**, 19,43 ms na versão anterior e **22,46 ms no Dapper**. A mediana das razões pareadas entrega/Dapper foi 0,893× (limites descritivos nas posições 12 e 25: 0,820 a 0,968×). Contra a DLL anterior, a razão foi 1,048× (0,985 a 1,114×).

## Comparação com a DLL anterior

Os executores usaram conexões independentes e alternaram as duas versões e o Dapper no mesmo processo. A tabela mostra a mediana das razões de latência entrega/anterior, menos um, em 48 pares por cenário. Valores positivos indicam maior tempo na entrega. Os pares são um controle adicional para a variação entre processos.

| Banco | Linhas | Modo | Variação aquecida |
|---|---|---|---|
| SQL Server | 1 | Compatível | -0,8% |
| SQL Server | 1 | Estrito | -0,0% |
| SQL Server | 100 | Compatível | 3,6% |
| SQL Server | 100 | Estrito | 2,1% |
| SQL Server | 1000 | Compatível | -0,4% |
| SQL Server | 1000 | Estrito | -0,5% |
| SQLite | 1 | Compatível | -1,9% |
| SQLite | 1 | Estrito | -0,7% |
| SQLite | 100 | Compatível | -1,4% |
| SQLite | 100 | Estrito | 1,5% |
| SQLite | 1000 | Compatível | 0,1% |
| SQLite | 1000 | Estrito | -0,7% |

## Escrita e leitura assíncrona de oito colunas

Sete rodadas com ordem rotativa, a primeira descartada. Cada escrita usa a mesma tabela e o mesmo tipo de transação, verifica a contagem e termina com rollback. O comando de cada braço insere o mesmo identificador por item. ServerRoundtrips vem das estatísticas do SqlClient, antes da verificação. O braço DbBatch chama o ADO.NET diretamente. O stream estrito e o Dapper leem o mesmo record de oito inteiros. O tempo total inclui o descarte após leitura parcial ou integral. Na escrita, medimos bytes da thread. No stream, medimos bytes do processo, sujeitos a atividade assíncrona do driver. Os tempos são exploratórios e não têm o mesmo controle estatístico que o BenchmarkDotNet.

| Banco | Operação | Método | Itens | Total µs | Bytes | Idas ao servidor | 1ª linha µs |
|---|---|---|---|---|---|---|---|
| SQL Server | Stream | CF | 1 | 1.914,65 | 4.832 | — | 457,25 |
| SQL Server | Stream | CF | 1000 | 4.433,10 | 155.216 | — | 483,30 |
| SQL Server | Stream | Dapper | 1 | 950,30 | 5.104 | — | 430,40 |
| SQL Server | Stream | Dapper | 1000 | 4.517,20 | 276.832 | — | 455,30 |
| SQL Server | Escrita | CF | 1 | 231,45 | 1.776 | 1 | — |
| SQL Server | Escrita | CF | 100 | 14.168,35 | 49.296 | 100 | — |
| SQL Server | Escrita | CF | 1000 | 102.688,25 | 481.564 | 1.000 | — |
| SQL Server | Escrita | Dapper | 1 | 223,95 | 1.616 | 1 | — |
| SQL Server | Escrita | Dapper | 100 | 14.714,05 | 45.968 | 100 | — |
| SQL Server | Escrita | Dapper | 1000 | 97.715,90 | 449.168 | 1.000 | — |
| SQL Server | Escrita | DbBatch | 1 | 228,00 | 1.792 | 1 | — |
| SQL Server | Escrita | DbBatch | 100 | 1.465,95 | 108.440 | 1 | — |
| SQL Server | Escrita | DbBatch | 1000 | 10.038,55 | 1.073.248 | 1 | — |
| SQLite | Stream | CF | 1 | 60,00 | 2.056 | — | 51,30 |
| SQLite | Stream | CF | 1000 | 4.400,45 | 273.784 | — | 108,35 |
| SQLite | Stream | Dapper | 1 | 61,75 | 2.040 | — | 53,65 |
| SQLite | Stream | Dapper | 1000 | 4.523,60 | 273.768 | — | 120,65 |
| SQLite | Escrita | CF | 1 | 44,30 | 1.096 | — | — |
| SQLite | Escrita | CF | 100 | 615,85 | 42.280 | — | — |
| SQLite | Escrita | CF | 1000 | 6.616,00 | 416.680 | — | — |
| SQLite | Escrita | Dapper | 1 | 48,95 | 1.128 | — | — |
| SQLite | Escrita | Dapper | 100 | 656,85 | 58.152 | — | — |
| SQLite | Escrita | Dapper | 1000 | 6.862,75 | 576.552 | — | — |

## Associação de parâmetros

Cinco lançamentos por versão, banco e quantidade de parâmetros. Os DTOs fornecem todos os valores usados na soma em SQL. Cada processo mede a primeira chamada e depois 2.048 consultas após 256 aquecimentos. Os tempos incluem o banco e o driver. As colunas mostram medianas.

| Banco | Parâmetros | Uso | Anterior µs | Entrega µs | Anterior B/op | Entrega B/op |
|---|---|---|---|---|---|---|
| SQL Server | 0 | Primeiro uso | 30.547,90 | 32.726,50 | 6.096 | 18.392 |
| SQL Server | 0 | Aquecido | 153,24 | 150,79 | 1.280 | 1.257 |
| SQL Server | 1 | Primeiro uso | 39.923,90 | 45.337,10 | 9.280 | 9.256 |
| SQL Server | 1 | Aquecido | 116,12 | 110,34 | 2.392 | 2.314 |
| SQL Server | 8 | Primeiro uso | 45.137,40 | 41.650,50 | 17.840 | 29.760 |
| SQL Server | 8 | Aquecido | 148,34 | 131,25 | 4.792 | 4.330 |
| SQL Server | 32 | Primeiro uso | 41.162,90 | 41.595,10 | 61.264 | 59.504 |
| SQL Server | 32 | Aquecido | 203,08 | 171,33 | 13.488 | 11.676 |
| SQLite | 0 | Primeiro uso | 16.915,10 | 16.897,80 | 4.664 | 10.816 |
| SQLite | 0 | Aquecido | 3,11 | 3,31 | 960 | 936 |
| SQLite | 1 | Primeiro uso | 24.922,90 | 21.952,50 | 7.152 | 7.128 |
| SQLite | 1 | Aquecido | 4,23 | 3,96 | 1.352 | 1.272 |
| SQLite | 8 | Primeiro uso | 20.486,10 | 21.585,90 | 15.424 | 15.008 |
| SQLite | 8 | Aquecido | 10,06 | 8,70 | 3.464 | 2.992 |
| SQLite | 32 | Primeiro uso | 22.360,30 | 22.917,30 | 57.616 | 55.856 |
| SQLite | 32 | Aquecido | 33,70 | 27,50 | 10.928 | 9.112 |

## Limite de projeções por tipo

Uma conexão SQLite em memória por trabalhador, uma consulta de uma linha e 256 leituras por trabalhador após aquecimento das formas. A coluna adicional muda de nome para exercitar esquemas diferentes do mesmo DTO. A comparação usa a implementação intermediária com descarte FIFO e a entrega com substituição aleatória, ambas limitadas a 32 planos. Uma execução por combinação. Vazão inclui SQLite, validação estrita e materialização.

| Trabalhadores | Formas | FIFO consultas/s | Entrega consultas/s |
|---|---|---|---|
| 1 | 1 | 41.321 | 51.851 |
| 1 | 8 | 62.578 | 51.048 |
| 1 | 32 | 40.727 | 47.440 |
| 1 | 33 | 712 | 7.421 |
| 8 | 1 | 239.641 | 523.973 |
| 8 | 8 | 188.202 | 106.228 |
| 8 | 32 | 130.499 | 68.321 |
| 8 | 33 | 4.549 | 48.742 |

Confirmação em seis processos por versão, com ordem de início alternada e as mesmas 256 leituras por trabalhador. A tabela usa as medianas de vazão por processo.

| Trabalhadores | Formas | FIFO consultas/s | Entrega consultas/s | Entrega/FIFO |
|---|---|---|---|---|
| 1 | 1 | 106.666 | 80.014 | 0,75× |
| 1 | 8 | 159.113 | 182.660 | 1,15× |
| 1 | 32 | 104.047 | 81.810 | 0,79× |
| 1 | 33 | 1.188 | 17.566 | 14,79× |
| 8 | 1 | 555.600 | 658.360 | 1,18× |
| 8 | 8 | 214.968 | 204.014 | 0,95× |
| 8 | 32 | 146.158 | 96.088 | 0,66× |
| 8 | 33 | 9.713 | 68.986 | 7,10× |

## Streaming por conjunto

Cada chamada lê o cabeçalho com a contagem de 1.000 itens, seguido das linhas do segundo conjunto. Os dois consumidores encerram a leitura após 1 ou 1.000 linhas. Medianas de oito rodadas após uma rodada de aquecimento. O tempo até a primeira linha inclui a leitura do cabeçalho e os bytes abrangem o processo.

| Banco | Linhas lidas | Método | Total µs | 1ª linha µs | Bytes |
|---|---|---|---|---|---|
| SQL Server | 1 | CF | 851,40 | 486,25 | 4.032 |
| SQL Server | 1 | Dapper | 999,60 | 436,35 | 4.264 |
| SQL Server | 1000 | CF | 1.651,10 | 384,70 | 69.016 |
| SQL Server | 1000 | Dapper | 1.333,30 | 425,55 | 84.184 |
| SQLite | 1 | CF | 36,35 | 31,55 | 2.200 |
| SQLite | 1 | Dapper | 44,90 | 36,90 | 2.304 |
| SQLite | 1000 | CF | 1.287,55 | 106,55 | 82.120 |
| SQLite | 1000 | Dapper | 1.301,10 | 113,85 | 82.224 |

## Validação funcional

A suíte passou em 91 de 91 casos com PostgreSQL, SQL Server e SQLite habilitados. A execução adicional da suíte de paridade passou em 11 de 11 casos incluindo Firebird, DuckDB e SQL Server Compact, com sobreposição de casos entre as suítes. O teste Oracle usa o OracleCommand do driver e verifica BindByName, o parâmetro vinculado e a personalização de FetchSize. A validação Oracle deste trabalho termina antes do envio ao servidor. O consumidor NuGet executou em .NET 8, 9 e 10 e confirmou CF0001 e CF0002. Um consumidor compilado previamente executou com a DLL atual. O teste isolado do último plano aquecido mediu zero bytes nas 100.000 buscas, frente a 32 bytes por busca antes da mudança.

## Reprodução

No projeto ConnectionFactory.PerformanceTests, use os argumentos --verify, --features e --binding 32 (também 0, 1 e 8) em Release. Sem CF_BENCH_SQLSERVER o banco é SQLite. Para SQL Server, defina essa variável com a conexão de teste. A matriz usa os filtros de DapperQuery, ConnectionFactoryQuery e ConnectionFactoryStrict, acrescentando --cold ao perfil frio. Os arquivos JSON, as amostras por rodada, os hashes das DLLs, os executores complementares e o resultado dos testes estão no pacote de evidências. [Evidências](../artifacts/benchmarks/evolucao-entrega.zip) · [Comandos e parâmetros do BenchmarkDotNet](sqlserver-estrito-aquecido.md)
