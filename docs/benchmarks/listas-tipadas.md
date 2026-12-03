# Desempenho das listas tipadas no SQL Server e no SQLite

Em 2 de dezembro de 2026, medimos o tempo para retornar a lista completa com as APIs públicas síncronas `TramaSqlConnection.Query<T>` do TramaSql e `Query<T>(...).AsList()` do Dapper. Nos 16 cenários do BenchmarkDotNet, os dois modos do TramaSql tiveram média inferior à do Dapper. A margem mais estreita foi de 2,1% no SQL Server aquecido, com 1.000 pedidos no modo estrito. [Médias, desvio-padrão e bytes por operação](listas-tipadas.csv) · [Medições individuais, código e reprodução](listas-tipadas-evidencias.zip)

## O que foi medido

| Banco | Projeção | Linhas | Cache do ORM e unidade | Dapper | TramaSql compatível | TramaSql estrito |
|---|---|---:|---|---:|---:|---:|
| SQL Server | Pedido | 1 | Frio (ms) | 43,13 | 18,39 | 23,73 |
| SQL Server | Pedido | 100 | Frio (ms) | 41,65 | 18,63 | 21,05 |
| SQL Server | Pedido | 1000 | Frio (ms) | 72,06 | 28,72 | 28,50 |
| SQL Server | Pedido | 1 | Aquecido (µs) | 51,26 | 46,59 | 45,98 |
| SQL Server | Pedido | 100 | Aquecido (µs) | 76,57 | 73,47 | 74,00 |
| SQL Server | Pedido | 1000 | Aquecido (µs) | 232,26 | 221,88 | 227,37 |
| SQLite | Pedido | 1 | Frio (ms) | 48,03 | 15,11 | 14,84 |
| SQLite | Pedido | 100 | Frio (ms) | 43,52 | 16,79 | 16,22 |
| SQLite | Pedido | 1000 | Frio (ms) | 39,55 | 16,05 | 16,70 |
| SQLite | Pedido | 1 | Aquecido (µs) | 5,02 | 4,17 | 4,34 |
| SQLite | Pedido | 100 | Aquecido (µs) | 48,63 | 44,04 | 42,60 |
| SQLite | Pedido | 1000 | Aquecido (µs) | 455,46 | 411,17 | 399,38 |
| SQL Server | Post | 1 | Frio (ms) | 71,47 | 45,07 | 47,34 |
| SQL Server | Post | 1 | Aquecido (µs) | 57,00 | 55,60 | 54,27 |
| SQLite | Post | 1 | Frio (ms) | 59,18 | 31,17 | 31,69 |
| SQLite | Post | 1 | Aquecido (µs) | 10,62 | 8,27 | 8,29 |

A consulta de pedidos lê um `bigint` e um nome, ordenados por ID. O SQL, o objeto de parâmetros e a descrição `Sql.Text` são reutilizados. O caso `Post` busca uma chave diferente a cada execução e cria os parâmetros e a descrição dentro da medição. Ele usa o tipo de 13 propriedades do Dapper, com texto de 2.000 caracteres, duas datas e nove inteiros anuláveis. A lista retornada tem uma linha. A preparação conferiu o conteúdo de todas as listas de pedidos e os 13 campos dos posts de chaves 1 e 5.000. [Tipo e carga originais do Dapper](https://github.com/DapperLib/Dapper/tree/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance)

**Frio** é a primeira consulta tipada em um processo novo. A conexão já está aberta e a carga dos dados é feita por ADO.NET. São sete processos por método, uma operação por processo. O tempo inclui JIT e inicialização do código da consulta. Os caches do servidor e do sistema operacional podem estar aquecidos. As séries anteriores que inseriam os registros com Dapper tinham um preparo diferente e permitem apenas comparação qualitativa da primeira consulta.

**Aquecido** usa três processos por método, quatro iterações de aquecimento e seis de medição por processo. Cada operação cria um comando e executa o SQL. O BenchmarkDotNet calibra o número de chamadas por iteração. As alocações vêm do diagnóstico de memória no cliente. A projeção de pedidos usa Dapper 2.1.79 e Microsoft.Data.SqlClient 7.1.0. A de posts usa a revisão oficial `b5e17f9` e SqlClient 7.0.1. Cada comparação dentro de uma linha usa o mesmo driver. Ambas usam Microsoft.Data.Sqlite.Core 10.0.14. Ambiente com .NET 10.0.15 x64, BenchmarkDotNet 0.15.8, Windows 11, i7-12700H, SQL Server LocalDB e SQLite em memória.

## Custo de materializar a lista

No SQL Server, o plano emitido para setters inteiros com tipo SQL correspondente usa `GetSqlByte`, `GetSqlInt16`, `GetSqlInt32` ou `GetSqlInt64`. O retorno contém o valor e a indicação de nulo. Com isso, um `NULL` pode seguir diretamente para o tratamento do contrato. No modo compatível o inicializador do DTO é preservado. No estrito, um membro que aceita nulo recebe `null`, e um membro obrigatório produz o erro com coluna, ordinal e membro. O cache continua confrontando o esquema de cada leitor. Os comandos do SqlClient também evitam reatribuir os padrões de tipo e transação durante a configuração. [Materializador](../../src/TramaSql/Mapping/RowMaterializer.cs) · [Leitura de inteiros](../../src/TramaSql/Mapping/SqlServerIntegerReader.cs) · [Configuração do comando](../../src/TramaSql/Execution/CommandLease.cs)

No SQLite, o plano emitido chama o getter da classe concreta do leitor quando a classe de armazenamento da célula corresponde ao destino. Células com outro tipo de armazenamento, nulos e conversões continuam seguindo as regras do mapeador. Com 1.000 pedidos aquecidos, cada modo alocou 94,77 KiB no SQLite e 96,15 KiB no SQL Server. O Dapper alocou 118,63 e 119,75 KiB, respectivamente. Na primeira chamada de um pedido, o TramaSql alocou 1.616 bytes adicionais no SQL Server. O CSV inclui esses custos de inicialização. [Leitor do SQLite](../../src/TramaSql/Mapping/SqliteStorageClass.cs) · [Teste de valores e nulabilidade](../../tests/TramaSql.Tests/SqlServerTests.cs)


## Estabilidade das médias aquecidas

Alternamos Dapper, TramaSql atual e TramaSql `6fa4547` na mesma conexão, com os dois modos de mapeamento. Cinco processos por combinação de banco e projeção executaram 20 blocos medidos por método e cardinalidade. O intervalo de 95% abaixo usa a média dos logaritmos das razões emparelhadas por processo e a distribuição t com quatro graus de liberdade. É um intervalo individual por comparação. Os CSVs do arquivo de evidências contêm os 4.000 blocos e as razões de cada processo.

| Caso aquecido | Compatível / Dapper (IC 95%) | Estrito / Dapper (IC 95%) |
|---|---:|---:|
| SQL Server, 1.000 pedidos | 0,965 (0,947–0,984) | 0,967 (0,941–0,994) |
| SQLite, 1.000 pedidos | 0,875 (0,842–0,909) | 0,876 (0,850–0,904) |
| SQL Server, um Post | 0,935 (0,898–0,974) | 0,947 (0,928–0,968) |

Nos dois modos, os cinco processos favoreceram o TramaSql nos três casos da tabela. Entre as 16 comparações aquecidas, duas tiveram intervalo que incluiu 1, ambas no modo compatível. Foram um pedido no SQLite (0,615–1,053) e 100 pedidos no SQL Server (0,935–1,028). Nesses cenários a média observada favoreceu o TramaSql, mas uma vantagem repetível de latência continua inconclusiva.

Frente à versão anterior do próprio TramaSql, o Post compatível no SQL Server ficou em 0,968× (0,945–0,991), e o estrito em 0,964× (0,921–1,009). Em 1.000 pedidos estritos no SQL Server a estimativa foi de 1,019× (0,977–1,063). A amostra admite tanto melhora quanto regressão pequena frente à revisão anterior, embora tenha favorecido o TramaSql atual diante do Dapper em cada processo. Nenhuma das 16 comparações contra a revisão anterior mostrou um intervalo inteiramente acima de 1.

O diagnóstico instrumentado repetiu a leitura com 0, 1 e 1.000 pedidos e um Post, cronometrando também vínculo, abertura do leitor, esquema, avanço final e descarte. No Post do SQL Server, a construção e o vínculo do comando caíram de 9,09 para 6,83 µs no compatível e de 8,95 para 7,20 µs no estrito. A abertura do leitor ficou entre 76 e 79 µs nos quatro braços. Com 1.000 pedidos, mapear e avançar entre linhas passou de 347,87 para 312,06 µs no compatível e de 360,88 para 298,40 µs no estrito. Estes tempos incluem instrumentação própria. A referência de ponta a ponta é o BenchmarkDotNet.

## Conferência na suíte original do Dapper

Repetimos os três métodos do comparativo original no SQL Server. Cada método materializa a lista e devolve o primeiro `Post` com `.First()`. Foram três processos, quatro iterações de aquecimento e oito de medição por processo, com o fator de desenrolamento de 500 da suíte oficial.

| Método | Média | Desvio-padrão | Alocação |
|---|---:|---:|---:|
| Dapper | 56,46 µs | 3,51 µs | 15,73 KiB |
| TramaSql compatível | 56,37 µs | 2,70 µs | 15,01 KiB |
| TramaSql estrito | 56,09 µs | 1,35 µs | 15,01 KiB |

Nessa reprodução, a distância entre as médias foi de 0,09 µs no compatível e 0,37 µs no estrito. Os intervalos individuais do BenchmarkDotNet se sobrepõem. O recorte original indica paridade prática nesta máquina. A evidência de vantagem no `Post` vem principalmente dos blocos alternados e da alocação inferior. [Método original](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/Benchmarks.Dapper.cs) · [Métodos correspondentes do TramaSql](../../eng/benchmarks/DapperComparison/TramaSqlBenchmarks.cs)

## Verificação dos contratos

O build Release da solução terminou com zero avisos e zero erros. A suíte executada com SQL Server LocalDB e SQLite passou em 203 testes. Os 14 testes condicionais de PostgreSQL ficaram desligados nesta execução. Os testes exercitam projeções ausentes, mudança de esquema e ordem, conversões, inteiros nos limites e contratos de nulabilidade. O novo teste de lista distingue um inteiro nulo de zero, verifica o inicializador do DTO nos dois modos e confirma a rejeição de nulo em um setter anotado com `[DisallowNull]`. [Testes de projeção](../../tests/TramaSql.Tests/MappingTests.cs) · [Testes no SQL Server](../../tests/TramaSql.Tests/SqlServerTests.cs)

A investigação posterior dos dois casos compatíveis com intervalo inconclusivo está no [relatório da rodada de confirmação](modo-compativel-aquecido.md).
