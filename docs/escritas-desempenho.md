# Medições de INSERT e UPSERT

Este ensaio precede a otimização do UPSERT individual. Veja [as medições atualizadas e a verificação de regressão nos lotes](upsert-sqlserver.md).

## Como ler os números

Ensaio exploratório local em .NET 10 Release, SQL Server LocalDB 17, PostgreSQL 18 via loopback e SQLite em memória. Dapper 2.1.79, Dapper.AOT 1.1.0, SqlClient 7.1.0, Npgsql 10.0.4 e Microsoft.Data.Sqlite 10.0.14. Sem latência de rede artificial. O tempo inclui a escrita e o commit da mesma transação explícita. Exclui abertura, criação de tabela e dos DTOs, dados iniciais, início da transação e verificação. A conferência consulta os valores de todas as colunas e a quantidade de chaves esperadas. A tabela fica em memória ou é temporária. A durabilidade, os índices e a rede em produção podem mudar os resultados.

Os testes de UPSERT usam chaves distintas e alteram os valores anteriores. Em “Mistas”, metade das chaves já existe, com arredondamento para baixo. Duas colunas inteiras ou sete inteiros e texto de 100 caracteres. A rodada aquecida alterna os métodos, descarta a primeira de sete rodadas e reporta a mediana das seis restantes. Na primeira execução há um processo novo por método, sem esvaziar o cache do servidor. **Cada primeira execução é uma amostra única.** O negrito indica o menor tempo observado na linha. Diferenças pequenas pedem confirmação. Não há teste de significância e este ensaio não é BenchmarkDotNet.

| Coluna | Execução |
|---|---|
| Dapper | SQL parametrizado por item com `Execute`. |
| AOT¹ | Interceptores de Dapper.AOT para os dois DTOs. Lote de 250, exceto no SQL Server. |
| Driver | DbBatch direto em grupos de 250 ou comando reutilizado no SQLite. |
| Batch | TramaSql `ExecuteBatch` com o mesmo SQL e limite de 250. |
| Mapa | TramaSql `BulkInsert` em blocos de 512 ou `BulkUpsert` ordenado em grupos de 250. |
| Temporária | TramaSql `BulkUpsert` com índice único temporário e blocos de 4.096. |
| Carga direta | Um SqlBulkCopy com leitor gerado pelo Dapper.AOT ou um COPY binário com campos tipados manualmente. |

¹ No SQL Server, Dapper.AOT 1.0.48 e 1.1.0 geraram `InvalidOperationException` em `ExecuteMultiBatch`. O SqlClient exigiu associar a transação ativa ao comando. Os interceptores recebiam a transação. Para preservar a comparação com commit, usamos `BatchSize(0)`, identificado como `AOTSingle`. A coluna não representa desempenho de batch do Dapper.AOT nesse banco.

O driver e o SQL manual não conferem metadados de unicidade no SQL Server. A carga direta evita o buffer reutilizável de projeção e envia todos os dados de uma vez. A estratégia temporária exige chaves distintas. O custo e as garantias variam entre as estratégias.

## Operação aquecida com 1.000 linhas

Tempo total em milissegundos.

| Banco | Colunas | Operação | Dapper | AOT¹ | Driver | Batch | Mapa | Temporária | Carga direta |
|---|---:|---|---:|---:|---:|---:|---:|---:|---:|
| SQLite | 2 | INSERT | 6,909 | 7,516 | **4,096** | 6,687 | 6,006 | — | — |
| SQLite | 2 | Novas | 2,490 | 3,534 | **1,779** | 3,311 | 2,930 | — | — |
| SQLite | 2 | Existentes | 2,918 | 2,657 | **2,169** | 2,621 | 2,411 | — | — |
| SQLite | 2 | Mistas | 2,639 | 2,397 | **1,895** | 2,469 | 2,104 | — | — |
| SQLite | 8 | INSERT | 14,490 | 16,270 | **5,797** | 9,213 | 8,568 | — | — |
| SQLite | 8 | Novas | 7,139 | 6,399 | **3,360** | 3,897 | 4,523 | — | — |
| SQLite | 8 | Existentes | 6,729 | 6,837 | **4,214** | 5,188 | 5,026 | — | — |
| SQLite | 8 | Mistas | 5,852 | 5,809 | **3,474** | 4,137 | 3,922 | — | — |
| SQL Server | 2 | INSERT | 71,152 | 68,299 | 8,691 | 14,637 | 6,873 | — | **4,038** |
| SQL Server | 2 | Novas | 57,012 | 55,623 | **8,212** | 8,690 | 8,833 | 22,807 | — |
| SQL Server | 2 | Existentes | 54,129 | 53,593 | 8,095 | **8,088** | 8,724 | 23,054 | — |
| SQL Server | 2 | Mistas | 56,440 | 52,603 | **8,072** | 8,216 | 8,774 | 21,386 | — |
| SQL Server | 8 | INSERT | 85,296 | 78,925 | 18,499 | 23,201 | 9,144 | — | **7,501** |
| SQL Server | 8 | Novas | 65,960 | 61,124 | **12,446** | 12,825 | 17,349 | 25,659 | — |
| SQL Server | 8 | Existentes | 73,604 | 77,739 | **14,479** | 15,707 | 16,060 | 30,014 | — |
| SQL Server | 8 | Mistas | 62,199 | 59,328 | 13,282 | **13,036** | 14,405 | 25,762 | — |
| PostgreSQL | 2 | INSERT | 162,920 | 27,093 | 28,082 | 34,048 | 5,532 | — | **3,431** |
| PostgreSQL | 2 | Novas | 145,861 | 38,660 | 39,372 | 39,004 | 39,156 | **12,737** | — |
| PostgreSQL | 2 | Existentes | 142,012 | 42,359 | 40,513 | 41,367 | 41,871 | **13,706** | — |
| PostgreSQL | 2 | Mistas | 137,537 | 39,760 | 40,917 | 39,761 | 39,409 | **13,719** | — |
| PostgreSQL | 8 | INSERT | 165,657 | 41,979 | 44,239 | 48,736 | 6,136 | — | **5,381** |
| PostgreSQL | 8 | Novas | 168,979 | 64,285 | 64,695 | 66,399 | 67,594 | **14,608** | — |
| PostgreSQL | 8 | Existentes | 174,879 | 69,989 | 67,283 | 71,640 | 71,657 | **15,707** | — |
| PostgreSQL | 8 | Mistas | 181,369 | 64,746 | 66,359 | 66,058 | 67,440 | **14,787** | — |

## Primeira operação com 100 mil linhas

Uma execução por processo. Tempo em milissegundos.

| Banco | Colunas | Operação | Dapper | AOT¹ | Driver | Batch | Mapa | Temporária | Carga direta |
|---|---:|---|---:|---:|---:|---:|---:|---:|---:|
| SQLite | 2 | INSERT | 273,133 | 286,155 | **162,533** | 246,517 | 222,810 | — | — |
| SQLite | 2 | Mistas | 288,307 | 379,073 | **171,484** | 312,005 | 254,510 | — | — |
| SQLite | 8 | INSERT | 1.631,639 | 1.725,083 | **1.065,438** | 1.237,371 | 1.147,388 | — | — |
| SQLite | 8 | Mistas | 1.757,957 | 1.244,816 | **1.037,124** | 1.610,806 | 1.259,978 | — | — |
| SQL Server | 2 | INSERT | 10.386,216 | 7.680,093 | 1.510,197 | 1.075,823 | 1.316,929 | — | **116,710** |
| SQL Server | 2 | Mistas | 8.377,656 | 4.896,731 | 1.220,446 | 1.196,066 | 1.211,613 | **529,012** | — |
| SQL Server | 8 | INSERT | 8.212,068 | 9.180,548 | 2.547,556 | 2.558,001 | 1.819,451 | — | **726,365** |
| SQL Server | 8 | Mistas | 8.735,375 | 7.861,411 | 2.226,364 | 3.088,410 | 2.395,429 | **864,966** | — |
| PostgreSQL | 2 | INSERT | 13.191,051 | 3.284,782 | 2.715,833 | 3.516,117 | 500,023 | — | **250,835** |
| PostgreSQL | 2 | Mistas | 17.354,761 | 10.131,235 | 16.405,574 | 11.131,024 | 15.739,210 | **2.104,004** | — |
| PostgreSQL | 8 | INSERT | 18.586,104 | 4.775,039 | 8.094,739 | 8.311,184 | 1.488,151 | — | **497,926** |
| PostgreSQL | 8 | Mistas | 14.164,703 | 24.353,868 | 9.261,327 | 7.744,586 | 7.614,151 | **3.915,139** | — |


## Tamanho de bloco para 100 mil inserções

O primeiro ensaio acima usou 512 linhas na coluna Mapa. Em seguida, comparamos três tamanhos com o protocolo nativo e uma chamada direta do driver. Mediana em milissegundos de quatro rodadas após descartar a primeira. O menor valor da linha está em negrito.

| Banco | Colunas | 512 | 4.096 | 16.384 | Driver direto |
|---|---:|---:|---:|---:|---:|
| SQL Server | 2 | 565,79 | 130,51 | 87,56 | **70,73** |
| SQL Server | 8 | 757,33 | 243,82 | 207,11 | **202,40** |
| PostgreSQL | 2 | 272,52 | 174,26 | 153,14 | **126,79** |
| PostgreSQL | 8 | 485,38 | 362,43 | 354,03 | **300,82** |

Por esse resultado, o padrão para INSERT nativo nesses dois bancos passou a 16.384 itens, sujeito ao limite estimado de bytes. No SQL Server com duas colunas, as viagens incluindo o commit caíram de 589 para 22. A carga direta fez quatro. No PostgreSQL de duas colunas, a carga direta tipada alocou 744 bytes na thread, enquanto a projeção com blocos de 16.384 alocou 5.728.452 bytes. O caminho genérico materializa os campos em objetos e faz boxing dos inteiros. [Rodadas de ajuste](benchmarks/escritas-blocos.csv)

## Reprodução

[Medianas, amplitude e alocações aquecidas](benchmarks/escritas-aquecido.csv) · [Primeira operação](benchmarks/escritas-primeira.csv)

O CSV registra bytes alocados na thread síncrona, tempo de commit, idas ao servidor incluindo o commit no SqlClient e pico acumulado de memória do processo. Esse pico inclui a criação dos dados e, nas execuções aquecidas, os métodos anteriores. Não é um pico isolado de cada operação. O valor −1 indica ausência da métrica de idas ao servidor.

Configure `TRAMASQL_TEST_SQLSERVER` e `TRAMASQL_TEST_POSTGRESQL` com conexões de teste. O projeto de medição é independente da solução principal para isolar os interceptores do Dapper.AOT.

```sh
dotnet run -c Release --project tests/TramaSql.WriteBenchmarks -- SQLite 1000 7 wide
dotnet run -c Release --project tests/TramaSql.WriteBenchmarks -- PostgreSql 100000 1 small Staged mixed
dotnet run -c Release --project tests/TramaSql.WriteBenchmarks -- SqlServer 100000 5 wide Sizes insert
```

Para reproduzir a falha específica do Dapper.AOT, use `SqlServer 100 1 wide DapperAOT mixed`. Os arquivos originais desta execução estão em `artifacts/writes-7e93` no ambiente de medição. Os resumos acompanham o projeto.
