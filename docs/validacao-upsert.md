# Validação do UPSERT individual

Esta rodada é anterior à [otimização do modo padrão no SQLite e no SQL Server](upsert-padrao.md).

Veja também o [experimento de validação com Change Tracking e a repetição dos benchmarks](upsert-chave-rastreada.md). O experimento usa uma DLL de teste separada.

## Desenho do ensaio

```mermaid
flowchart LR
    A[Uma linha no SQL Server] --> B[Associar valores e transação]
    B --> C{Prova de unicidade atual}
    C --> D[Metadados da chave primária simples]
    C --> E[Consulta geral aos índices]
    D --> F[MERGE com HOLDLOCK]
    E --> F
    E --> G[Rejeitar chave inválida]
```

## Resultado para uma chave nova

**A meta de paridade com Dapper sem checagem ficou pendente.** No ensaio principal, com transação externa, o custo adicional mediano foi de 63,1 µs. Na sequência contínua, foi de 18,7 µs. O Dapper que também consulta o catálogo é um controle separado. O TramaSql ganhou desse controle em latência e alocação.

| Ensaio aquecido | Transação | TramaSql (µs) | Dapper sem checagem (µs) | Dapper com checagem (µs) | Razão pareada com o Dapper sem checagem [IC 95%] |
|---|---|---:|---:|---:|---:|
| Principal | Externa | 284,50 | **221,40** | 303,05 | 1,233 [1,152–1,327] |
| Principal | Autocommit | 218,20 | **170,50** | 251,65 | 1,285 [1,241–1,319] |
| Contínuo | Externa | 178,65 | **159,95** | — | 1,113 [1,104–1,141] |
| Contínuo | Autocommit | 133,60 | **110,40** | — | 1,229 [1,210–1,238] |

As colunas de tempo mostram medianas individuais. A razão é a mediana das razões de blocos pareados de oito rodadas. O intervalo por estatísticas de ordem usa a distribuição binomial e pressupõe blocos independentes. São estimativas locais, sujeitas a correlação temporal. [Média, mediana, p95, bytes e viagens](benchmarks/escritas-validacao-individual.csv).

A alocação mediana na thread caiu para **416 B** com transação externa e **272 B** com autocommit. O Dapper sem checagem alocou 2.080 B e 1.904 B, respectivamente. Ambos fizeram uma viagem para a escrita. O commit externo adicionou outra viagem.

## O que custa tempo

Um experimento isolado com SqlClient manteve os mesmos dois parâmetros inteiros, comando preparado, transação, commit e `MERGE`. Em ordem aleatória, após 60 rodadas de aquecimento, a mediana de 390 repetições subiu de 141,05 µs com condição constante verdadeira para 170,90 µs com verificação da PK. Testar a inserção antes da atualização levou 169,30 µs com a verificação e exigiria cuidados adicionais de atomicidade e triggers. Mantivemos o `MERGE WITH (HOLDLOCK)`. O experimento identifica um custo dos metadados, sem estabelecer que a paridade seja impossível.

## Garantias e limites

O comando consulta os metadados em cada execução. Quando há PK e nenhum índice não clusterizado, verifica se o índice clusterizado tem exclusivamente a coluna esperada. As propriedades vêm de [OBJECTPROPERTY](https://learn.microsoft.com/en-us/sql/t-sql/functions/objectproperty-transact-sql). As posições vêm de [INDEX_COL](https://learn.microsoft.com/en-us/sql/t-sql/functions/index-col-transact-sql). Para tabela temporária fora do contexto de `tempdb`, índices adicionais ou outra configuração, usa o catálogo. Chaves compostas continuam com a verificação completa e independente da ordem das colunas.

O cache mantém no máximo um comando ocioso por conexão Microsoft.Data.SqlClient aberta. Reutiliza parâmetros de tipos inteiros de 16, 32 e 64 bits com sinal, booleanos e GUIDs, inclusive valores anuláveis. Limpa valores e transação após a escrita. Outros tipos, conversores, timeout explícito e inspetor de transação customizado usam comandos novos. Fechar a conexão descarta o comando ocioso. Nenhuma conclusão sobre a validade da chave é guardada.

A detecção cobre alterações concluídas **entre chamadas**, inclusive remoção, desativação, filtro, troca de colunas e recriação com o mesmo nome. A checagem e o `MERGE` são instruções distintas. Para alterações de esquema concorrentes com a própria escrita, coordene as migrações com os escritores.

## Reprodução

.NET 10 Release, SDK 11.0.100, Dapper 2.1.79, Microsoft.Data.SqlClient 7.1.0, SQL Server LocalDB 17.0.4025.3 em `tempdb`, PostgreSQL 18 local e SQLite em memória. O programa [TramaSql.WriteBenchmarks](../tests/TramaSql.WriteBenchmarks/Program.cs) usa cronômetro, confere os valores gravados após o commit e registra alocação na thread. O intervalo inclui escrita e commit. Exclui abertura, DTOs, início de transação, limpeza e conferência. Frio significa processo novo com conexão aberta. Os caches do SO e do banco continuam ativos.

Configure `TRAMASQL_TEST_SQLSERVER` e `TRAMASQL_TEST_POSTGRESQL` para instâncias de teste. Exemplos em PowerShell a partir da raiz.

```powershell
dotnet build tests/TramaSql.WriteBenchmarks -c Release
$exe = "tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.WriteBenchmarks.dll"
dotnet $exe SqlServer 1 120 small Single new
dotnet $exe SqlServer 1 840 small Hot new
dotnet $exe SqlServer 1 1 small TramaSingle new
dotnet $exe SqlServer 1 1 small Dapper new
dotnet $exe PostgreSql 1000 16 small Pair mixed
dotnet $exe SQLite 1000 16 small Pair mixed
```

O ensaio principal gira a ordem de sete métodos e consulta a memória do processo fora da medição. O contínuo inverte a ordem dos quatro métodos a cada rodada e omite essa consulta. Cada série aquecida usa três processos e descarta as primeiras 40 rodadas por método no SQL Server individual. Os demais casos usam 16 rodadas e descartam quatro. Cada caso frio usa sete processos. O Dapper recebe array com a transação externa e DTO individual no autocommit, como no [ensaio anterior](upsert-sqlserver.md). O controle com checagem usa um DTO e o catálogo completo para a chave simples.

## Comparação com a versão anterior

No SQL Server, com um item em array, a razão de latência atual/anterior foi **0,894 [0,877–0,906]**. A mediana caiu de 197,15 para 174,55 µs e de 1.984 para 448 B. Os dois braços usam o mesmo código de comparação e incluem a criação da sessão. Por isso os tempos e as alocações diferem do ensaio com o Dapper.

Em dez combinações aquecidas de lotes mistos de 100 e 1.000 itens, todos os intervalos incluem 1. As razões centrais vão de 0,971 a 1,031. Nenhuma regressão de latência foi detectada, mas os dados admitem diferenças pequenas. [Resultados completos por estratégia](benchmarks/escritas-validacao-ab.csv).

Na primeira chamada do SQL Server, a diferença entre medianas de alocação foi de **+3.464 B**. A versão anterior alocou 19.832 B nas 16 execuções. A atual alocou 17.128 B em oito e 29.464 B nas outras oito. A mediana de 23.296 B resume essa distribuição bimodal. A latência mediana subiu de 43,017 para 46,061 ms. A razão pareada foi 1,071 [0,982–1,137], inconclusiva para regressão. [16 pares de processos novos com ordem alternada](benchmarks/escritas-validacao-frio.csv).

O modo `Compare` carrega as duas versões sobre a mesma conexão. São dois processos com papéis invertidos. Para uma linha, cada processo usa 440 rodadas e descarta 40. Para lotes, são 34 rodadas e descarte de duas. Para cada par de rodadas de ordem inversa, calculamos a média geométrica das razões atual/anterior. Reportamos a mediana e o intervalo binomial de 95% dessas observações. O diretório de comparação precisa conter também as DLLs dos adaptadores. Para reproduzir a inversão, rode o mesmo programa com a DLL anterior na pasta do executável e passe a atual como referência.

```powershell
dotnet $exe SqlServer 1 440 small Compare new ./anterior/TramaSql.dll
dotnet $exe SQLite 1000 34 small Compare mixed ./anterior/TramaSql.dll
```

| DLL TramaSql para .NET 10 | SHA-256 |
|---|---|
| Anterior | `28F25608473471F402A9275725358386398206386CFDB121E6A4708122A59A99` |
| Atual | `E0F7EFDE1DBA74B1EEC0501BA6DD24C79EC60FA5DEC190A005107CB4B496F827` |

## Três bancos

Medianas em milissegundos com transação externa. Menor tempo de cada linha em negrito, sem inferir superioridade estatística pela ordenação. Uma chave nova ou lote misto com metade das chaves já existentes. Duas colunas inteiras. A tabela temporária é uma estratégia opcional para lotes com chaves distintas. [Dados de 50 combinações de método e cenário](benchmarks/escritas-validacao.csv).

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **46,330** | — | 61,622 |
| SQL Server | Aquecido | 1 | 0,2845 | — | **0,2214** |
| SQL Server | Frio | 100 | **69,596** | 105,494 | 76,369 |
| SQL Server | Aquecido | 100 | **1,561** | 21,681 | 7,237 |
| SQL Server | Frio | 1.000 | **94,531** | 120,256 | 165,000 |
| SQL Server | Aquecido | 1.000 | **9,380** | 25,027 | 61,675 |
| PostgreSQL | Frio | 1 | **89,217** | — | 105,177 |
| PostgreSQL | Aquecido | 1 | **0,591** | — | 0,605 |
| PostgreSQL | Frio | 100 | **86,477** | 102,070 | 117,138 |
| PostgreSQL | Aquecido | 100 | **5,804** | 8,018 | 22,975 |
| PostgreSQL | Frio | 1.000 | 120,618 | **109,886** | 285,843 |
| PostgreSQL | Aquecido | 1.000 | 42,882 | **13,998** | 160,251 |
| SQLite | Frio | 1 | **31,507** | — | 49,789 |
| SQLite | Aquecido | 1 | **0,091** | — | 0,094 |
| SQLite | Frio | 100 | **30,661** | — | 50,435 |
| SQLite | Aquecido | 100 | **0,619** | — | 0,725 |
| SQLite | Frio | 1.000 | **39,632** | — | 54,299 |
| SQLite | Aquecido | 1.000 | **6,071** | — | 7,046 |
