# UPSERT e chave primária rastreada no SQL Server

## Desenho

```mermaid
flowchart LR
    A[UPSERT individual] --> B{Modo selecionado}
    B -->|Padrão| C[Validar os índices em cada chamada]
    B -->|Tabela permanente rastreada| D[Vincular a coluna da PK via CHANGETABLE VERSION]
    D -->|Chave incompatível| E[Erro antes da escrita]
    D -->|PK válida| F[MERGE WITH HOLDLOCK]
    C -->|Índice válido| F
    C -->|Sem índice válido| E
```

## Escopo do experimento

O modo padrão e a API pública continuam iguais. O protótipo existe em uma DLL isolada de benchmark. **Não distribua essa DLL.** Ela seleciona a nova estratégia para todas as tabelas permanentes do SQL Server. O recurso exige uma tabela com [Change Tracking](https://learn.microsoft.com/en-us/sql/relational-databases/track-changes/manage-change-tracking-sql-server) já ativo, permissões de leitura da PK e de `VIEW CHANGE TRACKING`, além das permissões de escrita. O mecanismo de rastreamento tem custo próprio de armazenamento e manutenção. Não habilite esse recurso apenas para reduzir a latência de um UPSERT.

### Como funciona

[CHANGETABLE(VERSION)](https://learn.microsoft.com/en-us/sql/relational-databases/system-functions/changetable-transact-sql) exige as colunas da chave primária. A origem do `MERGE` inclui essa referência com `WHERE 1=0`. No SQL Server testado, o compilador verificou a assinatura da chave mesmo sem precisar retornar o histórico. Após alterações incompatíveis, o comando preparado falhou antes de gravar. Esse comportamento específico do otimizador exige testes em outras versões e níveis de compatibilidade.

- O [teste SQL](../eng/benchmarks/Verify-TrackedKey.sql) reutilizou o mesmo identificador preparado. A desativação do índice foi bloqueada (10608). Desabilitar o rastreamento (22105), trocar a coluna (22111) e tornar composta a chave (22110) fizeram o UPSERT falhar. Restaurar a PK permitiu gravar novamente.
- O teste `VerifyTracked` chamou o TramaSql antes e depois de recriar a tabela com outra PK. A gravação falhou com 22111 e a tabela permaneceu vazia.
- Um teste separado com `INDEX(ix)` aceitou um índice recriado com o mesmo nome e sem unicidade. Essa alternativa foi descartada.
- Tabelas temporárias, tabelas sem rastreamento, índices únicos alternativos e permissões diferentes ficam fora do escopo. A garantia testada cobre mudanças entre chamadas. O ensaio não cobre DDL concorrente.

## Mesma tabela rastreada, cache aquecido

A comparação principal abaixo usa Dapper sem checagem com **um objeto**. Ambos escrevem na mesma tabela permanente com o rastreamento ativo. O TramaSql reutiliza o comando preparado. Incluímos o commit. Os tempos são medianas. A razão é a mediana das razões entre blocos de oito rodadas, com intervalo binomial de 95% por estatísticas de ordem, pressupondo blocos independentes. A ordenação das medianas isoladas não estabelece superioridade.

| Chave | Série | Confirmação | TramaSql (µs) | Dapper escalar (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| Nova | Principal | Externa | **494,90** | 504,60 | 0,950 [0,870–1,038] |
| Nova | Principal | Autocommit | **513,75** | 521,25 | 0,976 [0,940–1,029] |
| Nova | Contínua | Externa | **222,10** | 230,10 | 0,969 [0,963–0,976] |
| Nova | Contínua | Autocommit | **177,50** | 183,10 | 0,974 [0,966–0,981] |
| Existente | Principal | Externa | **331,05** | 351,80 | 0,949 [0,927–0,978] |
| Existente | Principal | Autocommit | 276,25 | **265,20** | 1,001 [0,961–1,064] |
| Existente | Contínua | Externa | **218,55** | 226,20 | 0,969 [0,958–0,975] |
| Existente | Contínua | Autocommit | **177,50** | 179,00 | 0,982 [0,970–0,991] |

A série contínua teve vantagem nas quatro combinações. Na série principal, apenas a chave existente com transação externa teve intervalo inteiramente abaixo de 1. A ordem mudou em autocommit para chave existente. [Médias, medianas, p95, bytes e viagens](benchmarks/escritas-rastreada.csv) · [Razões e intervalos, inclusive contra Dapper com array](benchmarks/escritas-rastreada-ic.csv).

No ensaio contínuo com chave nova, o TramaSql alocou 416 B por chamada com transação externa e 272 B em autocommit. O Dapper escalar alocou 2.048 B e 1.904 B. Ambos fizeram uma viagem para gravar e mais uma quando houve commit externo. A primeira chamada, em sete processos novos por método, levou 49,249 ms no protótipo e 58,592 ms no Dapper com array.

### Confirmação com pausas

Uma segunda série principal para chave nova usou 440 rodadas em três processos. Após o descarte, foram 1.200 amostras por método. Com transação externa, as medianas foram 501,30 µs no protótipo e 507,30 µs no Dapper escalar. Em autocommit, 500,15 e 507,10 µs. A razão pareada foi 0,990 [0,955–1,037] e 0,992 [0,945–1,017], respectivamente. Ambos os intervalos ainda admitem resultados piores que o Dapper. [Medições](benchmarks/escritas-rastreada-confirmacao.csv) · [Intervalos](benchmarks/escritas-rastreada-confirmacao-ic.csv).

### Comparação com a validação padrão

Sobre a mesma tabela rastreada e a mesma conexão, dois processos inverteram os papéis das DLLs. Em cada processo, 840 rodadas alternaram a ordem e descartamos 40. O ensaio inclui a criação da sessão e `BulkUpsert` com um item. A mediana caiu de 316,50 para 261,45 µs. A razão protótipo/padrão foi 0,837 [0,832–0,842] sobre pares de rodadas de ordem inversa. A alocação mediana permaneceu em 472 B. As duas DLLs têm projetos de build diferentes, o que limita a atribuição causal do ganho.

## Cenários originais nos três bancos

Esta série usa a biblioteca padrão. Medianas em ms, duas colunas, transação externa, uma chave nova ou lotes mistos com metade das chaves existentes. Menor mediana de cada linha em negrito. As tabelas temporárias da coluna de estratégia servem para reunir o lote antes da escrita. A tabela alvo do SQL Server também é temporária em todos esses cenários. [Matriz completa](benchmarks/escritas-plano.csv) · [SQL Server individual](benchmarks/escritas-plano-individual.csv).

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **48,491** | — | 62,812 |
| SQL Server | Aquecido | 1 | 0,329 | — | **0,303** |
| SQL Server | Frio | 100 | **73,648** | 112,751 | 74,944 |
| SQL Server | Aquecido | 100 | **1,880** | 19,675 | 7,351 |
| SQL Server | Frio | 1.000 | **85,677** | 115,604 | 147,747 |
| SQL Server | Aquecido | 1.000 | **10,190** | 25,147 | 64,515 |
| PostgreSQL | Frio | 1 | **68,150** | — | 98,588 |
| PostgreSQL | Aquecido | 1 | **0,519** | — | 0,556 |
| PostgreSQL | Frio | 100 | **84,803** | 109,678 | 107,948 |
| PostgreSQL | Aquecido | 100 | **5,471** | 7,666 | 20,502 |
| PostgreSQL | Frio | 1.000 | 121,929 | **112,863** | 276,336 |
| PostgreSQL | Aquecido | 1.000 | 43,165 | **14,146** | 148,631 |
| SQLite | Frio | 1 | **31,631** | — | 52,191 |
| SQLite | Aquecido | 1 | 0,096 | — | **0,092** |
| SQLite | Frio | 100 | **32,657** | — | 50,568 |
| SQLite | Aquecido | 100 | **0,720** | — | 0,822 |
| SQLite | Frio | 1.000 | **39,276** | — | 59,689 |
| SQLite | Aquecido | 1.000 | **6,279** | — | 8,193 |

O Dapper teve menor mediana para uma linha aquecida no SQL Server e no SQLite. No SQL Server contínuo com transação externa, o TramaSql levou 154,20 µs e o Dapper 140,00 µs. O protótipo não atende esse cenário. Nos 12 cenários de lote, o TramaSql ordenado teve menor mediana que o Dapper. A estratégia com tabela temporária foi a mais rápida nos dois cenários de PostgreSQL com 1.000 linhas. A DLL padrão permaneceu idêntica à da [rodada anterior](validacao-upsert.md). Diferenças entre rodadas não medem regressão causada pelo protótipo.

## Reprodução

.NET 10 Release, SQL Server LocalDB 17.0.4025.3, PostgreSQL 18 local e SQLite em memória. Dapper 2.1.79 e Microsoft.Data.SqlClient 7.1.0. A [rodada anterior](validacao-upsert.md#reprodução) descreve o cronômetro, caches, transações e descartes. O ensaio de tabelas rastreadas usa três processos por série, 120 rodadas na principal e 840 na contínua, com descarte inicial de 40. A principal consulta memória do processo entre amostras e gira a ordem. A contínua omite essa consulta e inverte a ordem alternadamente. O Dapper escalar substitui o método Mapped na principal e se soma aos quatro métodos da contínua.

Em um banco **descartável** com Change Tracking ativo, configure `TRAMASQL_TEST_SQLSERVER_TRACKED`. O benchmark cria e remove sua própria tabela. O script compila o protótipo em uma pasta nova em `artifacts`, sem alterar a biblioteca. Repita também com `existing`.

```powershell
$exe = & ./eng/benchmarks/Build-TrackedKeyProbe.ps1
dotnet $exe SqlServer 1 1 small VerifyTracked new tracked
dotnet $exe SqlServer 1 120 small Single new tracked
dotnet $exe SqlServer 1 840 small Hot new tracked
dotnet $exe SqlServer 1 840 small Compare new ./tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.dll tracked
```

| DLL .NET 10 medida | SHA-256 |
|---|---|
| Padrão | `E0F7EFDE1DBA74B1EEC0501BA6DD24C79EC60FA5DEC190A005107CB4B496F827` |
| Protótipo | `7BA651C9E4707DC5BD270A0F0178192BBFEE5E2293DB6DBE1385D3F652BA1E7D` |
