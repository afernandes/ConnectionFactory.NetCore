# UPSERT padrão sem Change Tracking

A [rodada seguinte](upsert-merge.md) mede a chamada escalar sem array intermediário e avalia a validação dentro do MERGE.

```mermaid
flowchart LR
    A[UPSERT de uma linha] --> B[Reassociar parâmetros e transação]
    B --> C[SQL Server]
    B --> D[SQLite]
    C --> E[Verificar índice atual e usar MERGE com HOLDLOCK]
    D --> F[Executar ON CONFLICT e revalidar após mudança de esquema]
    E --> G[Confirmar ou devolver controle ao chamador]
    F --> G
```

## Resultado individual

**O SQLite superou o Dapper nas quatro comparações contínuas. O SQL Server ficou acima do Dapper sem checagem nas quatro.** A API pública e o SQL do Dapper permanecem iguais. O ensaio não habilita nem usa Change Tracking.

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| SQL Server | Nova | Externa | 174,95 | **160,00** | 1,097 [1,088–1,108] |
| SQL Server | Nova | Autônoma | 132,70 | **110,30** | 1,189 [1,177–1,206] |
| SQLite | Nova | Externa | **22,70** | 39,40 | 0,584 [0,575–0,589] |
| SQLite | Nova | Autônoma | **19,00** | 30,10 | 0,636 [0,633–0,639] |
| SQL Server | Existente | Externa | 170,55 | **153,85** | 1,117 [1,108–1,130] |
| SQL Server | Existente | Autônoma | 129,70 | **106,95** | 1,233 [1,210–1,252] |
| SQLite | Existente | Externa | **21,80** | 37,80 | 0,592 [0,589–0,598] |
| SQLite | Existente | Autônoma | **18,30** | 29,00 | 0,636 [0,635–0,639] |

Medianas de 2.400 escritas por método e cenário, com o mesmo DTO individual. A transação externa começa antes da medição e termina com o commit cronometrado. Na escrita autônoma, todo o custo de confirmação entra no tempo. O Dapper executa diretamente o SQL. O TramaSql abre uma transação no SQLite para assegurar rollback mesmo se uma trigger fizer mudanças parciais antes de falhar. No SQL Server, ambos usam `MERGE WITH (HOLDLOCK)` e confirmação implícita na escrita autônoma.

A razão é a mediana das razões TramaSql/Dapper entre blocos pareados de oito rodadas. O intervalo de confiança de 95% usa estatísticas de ordem e a distribuição binomial, pressupondo blocos independentes. A correlação temporal pode afetar a precisão. [Médias, medianas, p95, alocação na thread e viagens](benchmarks/escritas-padrao-escalar.csv).

## O que mudou

**SQLite.** O caminho individual reutiliza a instrução parametrizada `INSERT ... ON CONFLICT ... DO UPDATE`. O mecanismo do SQLite [recompila a instrução após alterações de esquema](https://sqlite.org/c3ref/prepare.html). No modo autônomo, a biblioteca também reutiliza `BEGIN IMMEDIATE` e `COMMIT`. Se o início da transação falha, a biblioteca não executa rollback. Se a escrita ou o commit falha depois de iniciada a transação, tenta executar `ROLLBACK`. Com uma transação externa, o chamador decide como encerrá-la. Os comandos de controle são síncronos, como a [implementação de E/S do provedor](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async).

**SQL Server.** Para chave simples, a consulta verifica primeiro o índice clusterizado em [sys.indexes](https://learn.microsoft.com/en-us/sql/relational-databases/system-catalog-views/sys-indexes-transact-sql). Exige índice único, ativo, real, sem filtro, com a coluna esperada como única coluna-chave. Se não houver correspondência, verifica os demais índices. A checagem de chaves compostas continua independente da ordem. A validação e a escrita usam uma viagem. A validade do índice nunca fica em cache. Migrações simultâneas à escrita ainda exigem coordenação, pois a checagem e o `MERGE` são instruções separadas.

A seleção automática vale para `Upsert`, `UpsertAsync` e arrays de um elemento. No SQLite, opções de retorno, cardinalidade, validação de esquema, timeout explícito, dialeto, conversão, vinculação e inspeção personalizados preservam o fluxo geral. O cache retém até um comando de escrita ocioso por conexão aberta e dois comandos de transação no SQLite. Após a escrita, limpa os parâmetros e a transação. Fechar a conexão descarta os comandos.

## Por que a meta do SQL Server ficou pendente

No teste contínuo para uma chave nova, a diferença para Dapper escalar foi de 14,95 µs com transação externa e 22,40 µs na escrita autônoma. A alocação foi de 416 e 272 B, respectivamente, contra 2.048 e 1.904 B do Dapper. Ambos fizeram as mesmas viagens.

Em um piloto isolado, usando comandos SqlClient preparados, o mesmo `MERGE`, a mesma transação e ordem aleatória, medimos 100,50 µs sem consulta, 133,70 µs com a consulta ao índice clusterizado, 138,10 µs com as propriedades da PK e 140,85 µs com a consulta geral. Dapper sem checagem levou 122,15 µs. A economia do comando preparado ficou aquém do custo adicional de validação. São 1.540 amostras por variante, com descarte de 60. Os resultados explicam parte da diferença e não estabelecem um limite teórico.

Na série principal com pausas para consultar a memória do processo, a mediana do TramaSql foi 307,55 µs com transação externa, a do Dapper sem checagem foi 256,85 µs e a do controle Dapper que consulta o catálogo foi 343,80 µs. O controle validado não substitui o Dapper original na avaliação da meta. [Comparações principal e contínua com o protocolo anterior](benchmarks/escritas-padrao-individual.csv).

## Controle de regressão

Razões de latência atual/anterior para uma linha aquecida. Dois processos invertem os papéis das DLLs e alternam a ordem dos braços na mesma conexão. O cronômetro inclui criação da sessão, chamada de `BulkUpsert` com array de um elemento e commit. A estimativa é a mediana das médias geométricas de razões de duas rodadas de ordem inversa.

| Caso | Pares de escritas | Atual/anterior [IC 95%] |
|---|---:|---:|
| SQLite | 3.000 | 0,602 [0,600–0,606] |
| SQL Server, PK clusterizada | 3.000 | 0,987 [0,984–0,990] |
| SQL Server, PK clusterizada mais índice em valor | 1.600 | 0,876 [0,872–0,878] |
| SQL Server, PK não clusterizada | 1.600 | 0,961 [0,957–0,966] |

Em dez combinações de banco, tamanho e estratégia de lote aquecido, todos os intervalos incluem 1. Não detectamos regressão. Com 64 pares por combinação, o maior limite superior foi 1,083. Os dados não excluem diferenças menores. [Comparação direta](benchmarks/escritas-padrao-ab.csv) · [Índices adicionais](benchmarks/escritas-padrao-indices.csv).

## Três bancos

Medianas em ms para duas colunas inteiras com transação externa. Uma chave nova ou lote misto com metade das chaves existentes. O Dapper recebe um array. A estratégia temporária do TramaSql é opcional. O menor valor por linha está em negrito. [Dados dos 50 casos](benchmarks/escritas-padrao.csv).

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **46,920** | — | 63,867 |
| SQL Server | Aquecido | 1 | 0,308 | — | **0,257** |
| SQL Server | Frio | 100 | **69,973** | 114,591 | 75,487 |
| SQL Server | Aquecido | 100 | **1,780** | 20,807 | 7,986 |
| SQL Server | Frio | 1.000 | **88,298** | 114,247 | 147,917 |
| SQL Server | Aquecido | 1.000 | **10,146** | 22,538 | 60,864 |
| PostgreSQL | Frio | 1 | **63,820** | — | 88,644 |
| PostgreSQL | Aquecido | 1 | **0,558** | — | 0,564 |
| PostgreSQL | Frio | 100 | **80,548** | 106,007 | 107,323 |
| PostgreSQL | Aquecido | 100 | **5,256** | 7,660 | 20,702 |
| PostgreSQL | Frio | 1.000 | 124,996 | **118,505** | 300,701 |
| PostgreSQL | Aquecido | 1.000 | 43,122 | **14,320** | 167,326 |
| SQLite | Frio | 1 | **24,169** | — | 49,894 |
| SQLite | Aquecido | 1 | **0,056** | — | 0,100 |
| SQLite | Frio | 100 | **34,265** | — | 50,884 |
| SQLite | Aquecido | 100 | **0,663** | — | 0,773 |
| SQLite | Frio | 1.000 | **41,479** | — | 62,848 |
| SQLite | Aquecido | 1.000 | **6,555** | — | 7,579 |

## Reprodução

.NET 10 Release, SQL Server LocalDB 17 em tempdb, PostgreSQL 18 local e SQLite em memória. Dapper 2.1.79. Os [ensaios anteriores](validacao-upsert.md#reprodução) detalham as variáveis de ambiente e a matriz de três bancos. Frio significa processo novo com conexão aberta, preservando os caches do banco e do sistema operacional. São sete processos frios por método. A série principal aquecida usa três processos e descarta 40 das 120 rodadas individuais do SQL Server e quatro das 16 dos demais cenários.

Para a série escalar, rode três processos por caso. Descarte as primeiras 40 de 840 rodadas. Invertimos a ordem dos métodos a cada rodada e conferimos os dados após o commit. Para comparar versões, repita invertendo as DLLs e descarte as 40 primeiras rodadas para um item ou duas para lotes. A execução usa cronômetro próprio. Os testes com SQLite em memória não representam o custo de sincronização em disco.

```powershell
dotnet build tests/TramaSql.WriteBenchmarks -c Release
$exe = "tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.WriteBenchmarks.dll"
dotnet $exe SqlServer 1 840 small Scalar new
dotnet $exe SQLite 1 840 small Scalar existing
dotnet $exe PostgreSql 1000 16 small Pair mixed
dotnet $exe SqlServer 1 1540 small Compare new ./anterior/TramaSql.dll
dotnet $exe SqlServer 1 840 small Compare new ./anterior/TramaSql.dll secondary
dotnet $exe SqlServer 1 840 small Compare new ./anterior/TramaSql.dll nonclustered
```

| DLL .NET 10 | SHA-256 |
|---|---|
| Anterior | `E0F7EFDE1DBA74B1EEC0501BA6DD24C79EC60FA5DEC190A005107CB4B496F827` |
| Atual | `07DC79CD26DCF03198670CD140EBFCF71C54FA6F0012E36E7D1C93A11B5F5EE2` |
