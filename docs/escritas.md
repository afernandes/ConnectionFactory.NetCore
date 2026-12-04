# Batch, bulk e UPSERT

## Contrato e plano

```mermaid
flowchart TD
    A[Comandos SQL ou sequência de DTOs] --> B[Validar opções, mapa e capacidades]
    B --> C[Participar da transação ou iniciar uma]
    C --> D{Estratégia}
    D --> E[Protocolo de carga para INSERT]
    D --> F[DbBatch em blocos ordenados]
    D --> G[Comando sequencial reutilizável]
    E --> H[Conferir resultado]
    F --> H
    G --> H
    H --> I[Concluir somente a transação própria]
```

1. No núcleo, preservar a execução individual com saídas, acrescentar batch de SQL e separar seleção de estratégia, geração de SQL e execução transacional.
2. Nos adaptadores, isolar dependências dos drivers. Validar identificadores, projetar apenas colunas declaradas e limitar o volume em memória. Nunca repetir uma carga após falha.
3. Para UPSERT, exigir chave única no banco, inclusive composta. Enviar comandos em ordem. Repetir uma chave atualiza as colunas mutáveis com o último valor. Colunas exclusivas de inserção permanecem com o primeiro valor. UPDATE e DELETE exigem chave. Retornar chaves somente com correlação inequívoca.
4. Validar operações vazias, limites de lote, rollback, transações externas, mapeamento, concorrência e comparação com drivers e Dapper. Separar cargas novas, existentes e mistas.

## Escolha da API

| Operação | Entrada | Garantia principal |
|---|---|---|
| `ExecuteMany` | SQL + objetos | Comando individual e saídas por item. A aplicação controla a transação. |
| `ExecuteBatch` | SQL + objetos, ou sequência de `Sql` | Comandos de texto independentes, parâmetros por comando e ordem preservada. |
| `BulkInsert` | Mapa + sequência | Escreve somente os campos declarados. |
| `Upsert`, `BulkUpsert` | Mapa + item ou sequência | Insere pela chave ou atualiza as colunas mutáveis. |
| `BulkUpdate`, `BulkDelete` | Mapa + sequência | Exige chave única e aceita predicados adicionais. |

Todas têm versão assíncrona com cancelamento. As operações bulk e o batch de comandos também recebem `IAsyncEnumerable`. As extensões de `ITramaSqlConnection` usam a capacidade opcional `IWriteSession`. Uma sessão é sequencial. Para concorrência, abra sessões independentes.

## Uso com SQL explícito

```csharp
var escrita = await db.ExecuteBatchAsync(
    [
        Sql.Interpolated($"UPDATE pedidos SET status = {status} WHERE id = {pedidoId}"),
        Sql.Interpolated($"INSERT INTO historico (pedido_id, evento) VALUES ({pedidoId}, {evento})")
    ],
    new WriteOptions { RequireOneRow = true },
    cancellationToken: ct);
```

Use SQL transacional. Comandos de controle de transação, DDL com commit implícito e tabelas sem suporte a transações podem invalidar a atomicidade. Batch aceita comandos de texto e parâmetros de entrada. Use `ExecuteMany` para parâmetros de saída.

## Mapas e retorno

```csharp
var mapa = BulkMap.For<Produto>().Table("produtos", schema: "vendas")
    .Key(p => p.Loja, "loja")
    .Key(p => p.Codigo, "codigo")
    .InsertOnly(p => p.Origem, "origem")
    .Column(p => p.Preco, "preco");

var resultado = await db.BulkUpsertAsync(mapa, produtos, cancellationToken: ct);
```

- O mapa é imutável. Reutilize-o e guarde o retorno de cada alteração. Os identificadores aceitam letras ASCII, dígitos e sublinhado, até 63 caracteres. A tabela pode começar com `#`. Indique o esquema separadamente. Respeite a capitalização do catálogo.
- `Key` e `Match` exigem valores não nulos. O banco precisa ter a chave primária ou uma chave única correspondente. O núcleo verifica a chave no catálogo ou usa a verificação nativa de `ON CONFLICT`. Evite mudanças simultâneas no esquema e use os tipos reais da chave.
- `Column` participa de INSERT e UPDATE. `InsertOnly` não é atualizada. `Match` acrescenta uma condição de igualdade em UPDATE e DELETE, útil para uma versão gerada pelo banco. DELETE ignora as demais colunas. Omita campos calculados, valores padrão e identidades que o banco deve gerar. Um campo mapeado com valor nulo é enviado como NULL.
- `ValidateSchema` consulta os nomes projetados antes da escrita. Não verifica todos os tipos, tamanhos e regras de negócio. O modo estrito de leitura continua independente.
- `mapa.Returning("id")` em INSERT ou UPSERT usa uma execução por item em SQL Server, SQLite com RETURNING e PostgreSQL. `ReturnedKeys` guarda um valor não nulo por item, na ordem da entrada, sem modificar DTOs. Essa opção usa memória proporcional à saída. No SQL Server aplicam-se as restrições de OUTPUT, inclusive para tabelas com gatilhos habilitados.
- `Submitted` conta itens, `Affected` soma as contagens do driver ou fica nulo quando desconhecido. Gatilhos, atualizações sem mudança e regras do banco podem alterar essa contagem. Não se infere quantas linhas foram inseridas ou atualizadas. `Batches` conta blocos de dados, excluindo verificações, aplicação da tabela temporária e transações.

## Estratégias

| `WriteStrategy` | Comportamento |
|---|---|
| `Auto` | Prefere carga nativa configurada para INSERT. O UPSERT individual padrão no SQL Server usa um comando com validação. Nas demais escritas, tenta DbBatch e depois execução sequencial. Nunca escolhe Staged automaticamente. |
| `Sequential` | Um comando por item. Permite configuração individual, chaves retornadas e verificação de cardinalidade. |
| `DbBatch` | Agrupa comandos de texto quando o driver oferece suporte. A quantidade real de idas ao servidor depende do driver. |
| `BulkCopy` | Exige adaptador nativo para INSERT. |
| `Staged` | SQL Server e PostgreSQL. Cria uma tabela temporária com índice único, carrega os blocos e aplica um único UPSERT, UPDATE ou DELETE ao destino. |

Uma escolha explícita incompatível falha sem trocar de estratégia. `RequireOneRow` exige uma linha afetada por item. Zero, múltiplas linhas ou contagem desconhecida geram `DBConcurrencyException`. `ConfigureCommand` e `ParameterFactory` exigem execução individual. Conversores são aceitos em comandos e DbBatch. A carga nativa exige valores prontos para o driver.

**Chaves repetidas.** Em execução ordenada, cada ocorrência produz sua própria operação. Em Staged, uma repetição, mesmo entre blocos, falha antes de alterar o destino. O índice usa a comparação do banco. Staged exige permissões para tabelas temporárias e espaço proporcional à entrada no servidor. Gatilhos podem observar conjuntos inteiros.

**Uma linha no SQL Server.** Em `Auto`, `Upsert` e `BulkUpsert` com um array de um item podem validar o índice e executar um único `MERGE WITH (HOLDLOCK)` na mesma viagem. O resultado indica `Sequential`. Com transação ativa, a decisão de commit continua com o chamador. Sem transação ativa, o SQL Server confirma a instrução atomicamente. Cancelamento ou perda de conexão durante a confirmação podem deixar o resultado desconhecido. Retorno de chaves, cardinalidade obrigatória, validação do esquema, dialeto customizado, fábrica de parâmetros e configuração do comando preservam o fluxo geral. [Contrato](upsert-sqlserver.md) · [Medições atuais](upsert-nativo.md)

**Uma linha no PostgreSQL.** Com Npgsql e opções padrão, `Upsert` e `UpsertAsync` usam `ON CONFLICT`. Vincule a transação externa com `TramaSqlConnection.FromTransaction`. Se o banco rejeitar a operação, o TramaSql tenta revertê-la até seu próprio savepoint. O chamador mantém o controle do commit. Uma falha na recuperação fica em `Exception.Data["TramaSql.RollbackError"]`. Nas medições locais, `UpsertAsync` apresentou menor variação de latência com transação externa. [Resultados e limites](upsert-nativo.md)

**Limites.** Sem `BatchSize` explícito, o máximo é 16.384 itens para carga direta em SQL Server e PostgreSQL, 4.096 para Staged e 512 para demais blocos. O padrão também limita cada DbBatch a 2.000 parâmetros. `PayloadLimit` dispara o envio após adicionar uma linha que alcance 4 MiB de carga estimada. Não é limite rígido de memória para valores grandes ou tipos personalizados. O núcleo copia arrays de bytes em blocos. Outros valores mutáveis devem permanecer válidos até o envio. `CommandTimeout` se aplica ao comando ou bloco, sem prazo global.

**Falhas.** Com transação própria, a biblioteca tenta rollback mesmo após cancelamento. Com transação externa, cabe ao chamador reverter a operação inteira após erro, inclusive a criação da tabela temporária. Resultados nessa transação são provisórios. Falhas de conexão durante commit podem deixar o desfecho desconhecido. A biblioteca não repete comandos. `TramaSql.InputsConsumed` na exceção indica progresso da enumeração, sem comprovar persistência.

## Adaptadores opcionais

| Pacote | Implementação | Observações |
|---|---|---|
| TramaSql.SqlServer | `SqlServerBulkInsertProvider` | SqlBulkCopy com constraints, gatilhos, nulos e identidades explícitas preservados. UPSERT usa MERGE com HOLDLOCK. |
| TramaSql.PostgreSql | `PostgreSqlBulkInsertProvider` | COPY binário resolve os tipos do destino uma vez por operação. Exige acesso de leitura às colunas. |
| TramaSql.MySql | `MySqlBulkInsertProvider` | MySqlConnector com carga local habilitada explicitamente, apenas em servidor confiável. Avisos e linhas ignoradas fazem a carga falhar. UPSERT exige exatamente um índice único, completo e correspondente à chave. |
| TramaSql.Oracle | `OracleBulkInsertProvider` | Array binding com indicadores de nulo. Use os nomes exatos do catálogo. UPSERT usa MERGE. Uma corrida de inserções pode terminar em violação de unicidade. |

SQLite opera sem adaptador com comando e parâmetros reutilizados. MySQL e MariaDB precisam de tabelas transacionais. Todas as estratégias estão sujeitas a deadlock, isolamento e regras do banco. UPSERT concorrente foi exercitado em SQL Server, PostgreSQL e SQLite.

```csharp
var opcoes = new SessionOptions { BulkInsertProvider = new PostgreSqlBulkInsertProvider() };
await using var db = new TramaSqlConnection(new Npgsql.NpgsqlConnection(connectionString))
{
    Options = opcoes
};
var resultado = await db.BulkUpsertAsync(mapa, produtos,
    new WriteOptions { Strategy = WriteStrategy.Staged, BatchSize = 4096 },
    cancellationToken: ct);
```

Com o pacote opcional de DI, use a mesma configuração por banco.

```csharp
services.AddKeyedTramaSql("vendas",
    _ => new Npgsql.NpgsqlConnection(connectionString),
    _ => opcoes);
```

## Extensão para outros bancos

Implemente `IBulkInsertProvider` para cargas nativas. `BulkBlock` fornece nomes, tipos, valores por posição e um leitor ADO.NET. O bloco é reutilizado. Execute dentro da transação recebida e não guarde referências depois da chamada.

Implemente `IMappedWriteDialect` para gerar SQL específico. Receba nomes validados, papéis e marcadores dos parâmetros. Devolva o SQL de escrita, uma consulta vazia para verificar as colunas e, se o SQL não validar a chave, uma consulta de unicidade que devolva uma linha quando a chave for válida. O dialeto é código confiável. A sessão respeita esse SQL e desativa caminhos nativos que o ignorariam.

## Referências

[MERGE e concorrência no SQL Server](https://learn.microsoft.com/en-us/sql/t-sql/statements/merge-transact-sql) · [INSERT no PostgreSQL](https://www.postgresql.org/docs/current/sql-insert.html) · [UPSERT no SQLite](https://www.sqlite.org/lang_upsert.html) · [Chaves duplicadas no MySQL](https://dev.mysql.com/doc/refman/8.4/en/insert-on-duplicate.html)
