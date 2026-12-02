<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/marca/tramasql/logo/tramasql-assinatura-horizontal-escuro.svg">
    <img alt="TramaSql" src="docs/marca/tramasql/logo/tramasql-assinatura-horizontal.svg" height="72">
  </picture>
</p>

# ConnectionFactory.NetCore

Micro-ORM para aplicações .NET que escrevem SQL diretamente. A mesma sessão executa comandos, materializa escalares e records, valida projeções e lê grandes resultados sob demanda. O pacote usa ADO.NET e aceita o provedor instalado pela aplicação.

## Primeira consulta

Instale `ConnectionFactory.NetCore` e o provedor ADO.NET da sua aplicação. Para experimentar a prévia a partir deste repositório, gere o pacote com `dotnet pack src/ConnectionFactory -c Release -o artifacts/package` e use essa pasta como fonte NuGet. O Playground executa consultas completas com SQLite em memória. O processo de versão e publicação no NuGet está em [Publicação no NuGet](docs/publicacao-nuget.md).

```csharp
using ConnectionFactory;
using Microsoft.Data.Sqlite;

await using var session = new CfConnection(new SqliteConnection(connectionString), SqliteDialect.Instance);
var sql = Sql.Interpolated($"SELECT Id, Total FROM Pedido WHERE Id = {pedidoId}");
var options = new QueryOptions { StrictMapping = true, OperationName = "BuscarPedido", CommandTimeout = 15 };
PedidoResumo? pedido = await session.QuerySingleOrDefaultAsync<PedidoResumo>(sql, options, cancellationToken);
```

```csharp
public sealed record PedidoResumo(long Id, decimal Total);
```

`Sql.Interpolated` recebe a expressão interpolada diretamente e cria um parâmetro por valor. Para SQL preexistente, use `Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id", new { Id = pedidoId })`. As sobrecargas que recebem `string` tratam o argumento como SQL pronto. Passe valores externos via parâmetros e selecione identificadores dinâmicos a partir de nomes previamente definidos pela aplicação.

A partir de `2.0.0-preview.2`, o diagnóstico C# `CF0001` incluído no NuGet sinaliza uma expressão interpolada passada diretamente como SQL bruto. Na fachada legada, prefira `command.QueryFirstInterpolated<T>(...)` quando houver valores interpolados. [Guia de migração](docs/migracao-v2.md)

## Injeção de dependências

Com o pacote opcional `ConnectionFactory.NetCore.DependencyInjection`, registre uma função que cria uma conexão nova. A aplicação pode receber `ICfConnection` no construtor dos repositórios.

```csharp
var connectionString = builder.Configuration.GetConnectionString("Pedidos")
    ?? throw new InvalidOperationException("Conexão 'Pedidos' ausente.");

builder.Services.AddConnectionFactory(
    _ => new SqliteConnection(connectionString),
    _ => new SessionOptions { StrictMapping = true });
```

O escopo compartilha e descarta a sessão injetada. Para executar operações independentes no mesmo escopo, injete `ICfConnectionFactory` e use `await using var session = factory.CreateSession();`. [Configuração, substituição e propriedade das conexões](docs/injecao-de-dependencias.md)

Para registrar mais de um banco, use `AddKeyedConnectionFactory("vendas", ...)` e injete `[FromKeyedServices("vendas")] ICfConnection`. A chave também identifica a fábrica de sessões independentes. A sessão injetada aceita `QueryMultipleAsync` para ler vários conjuntos dentro da mesma transação. O pacote principal também permite preparar um comando ADO.NET da aplicação com `Sql.BindTo(command)`. [Bancos por chave e exemplos](docs/injecao-de-dependencias.md#vários-bancos-no-mesmo-host)

## Escolha da operação

| Operação | Resultado |
| --- | --- |
| `Query<T>` e `QueryAsync<T>` | Materializam todas as linhas. Uma consulta vazia retorna uma coleção vazia. |
| `QueryFirst<T>` / `QueryFirstOrDefault<T>` | Leem a primeira linha. A primeira variante lança exceção se faltar a linha. |
| `QuerySingle<T>` / `QuerySingleOrDefault<T>` | Verificam unicidade. Ambas lançam exceção com duas linhas. A segunda devolve o padrão de `T` na ausência. Para distinguir ausência de zero, use `int?`. |
| `StreamAsync<T>` | Entrega uma linha por vez. `await foreach` libera leitor e comando no término, em erro, cancelamento ou `break`. |
| `QueryMultiple` / `QueryMultipleAsync` | Entregam conjuntos em ordem. Consuma-os por `Read<T>` ou `ReadAsync<T>` e descarte o objeto se encerrar antes do último. |
| `Execute` / `ExecuteAsync` | Retornam a contagem de linhas afetadas fornecida pelo provedor. |

Consultas escalares leem a primeira coluna. POCOs usam propriedades públicas graváveis. Records posicionais usam os nomes dos argumentos do construtor ou o alias de `[property: Column("nome_no_banco")]`. O mapeamento é insensível a maiúsculas e minúsculas. Propriedades com `[NotMapped]` ficam fora do mapeamento.

Por exemplo, considere um DTO com construtor vazio, `long Id` e `string Nome { get; set; } = string.Empty`. Para `SELECT Id FROM Pedido`, o Dapper padrão e o modo compatível deixam `Nome` com seu valor inicial. Com `StrictMapping = true`, a ausência de `Nome` gera uma `CfException`, inclusive em um resultado vazio. Se a coluna estiver presente e uma linha trouxer `NULL`, o erro identifica a coluna, o ordinal e o membro. Declarar `string?` permite receber esse nulo. A validação respeita a nulabilidade de escrita e colunas exigidas por `required`.

O modo estrito também rejeita nomes de coluna duplicados e verifica os parâmetros obrigatórios do construtor escolhido. Colunas extras com nomes distintos são aceitas. As conversões continuam disponíveis, por exemplo de texto numérico para `long`. Exceções de mapeamento trazem o nome lógico em `Data["ConnectionFactory.Operation"]`. [Exemplo executável comparado com o Dapper](tests/ConnectionFactory.PerformanceTests/MappingExperiment.cs)

## Filtros, streaming e múltiplos resultados

```csharp
var filtro = Sql.Interpolated($"Id IN {Sql.List(ids)} AND Ativo = {true}");
var consulta = Sql.Interpolated($"SELECT Id, Total FROM Pedido WHERE {filtro}");
await foreach (var linha in session.StreamAsync<PedidoResumo>(consulta, cancellationToken: cancellationToken))
{
    await exportador.EscreverAsync(linha, cancellationToken);
}
```

`Sql.List` gera os parênteses e um parâmetro por elemento. Uma lista vazia representa um conjunto vazio, inclusive com `NOT IN`. Para listas grandes, observe o limite de parâmetros do provedor. Use `Sql.Interpolated` nos fragmentos parametrizados para que os nomes sejam atribuídos durante a composição final.

```csharp
var leitura = Sql.Text(
    "SELECT Id, Total FROM Pedido WHERE Id = @Id; SELECT Produto FROM Item WHERE PedidoId = @Id",
    new { Id = pedidoId });
await using var resultados = await session.QueryMultipleAsync(leitura, cancellationToken: cancellationToken);
var cabecalho = await resultados.ReadSingleAsync<PedidoResumo>(cancellationToken);
await foreach (var produto in resultados.StreamAsync<string>(cancellationToken))
    Console.WriteLine(produto);
```

Cada conjunto aceita uma leitura por vez. Ao sair do streaming do conjunto com `break`, o enumerador descarta as linhas restantes desse conjunto e posiciona o leitor no próximo. Erros de leitura, cardinalidade ou mapeamento encerram o leitor. A operação simples `session.StreamAsync` emite a atividade `StreamAsync`, personalizável com `QueryOptions.OperationName`.

## Escrita de vários registros

Com a conexão `db` já aberta, a aplicação pode compartilhar a mesma transação entre o lote e os demais comandos.

```csharp
await using var transacao = await db.BeginTransactionAsync(cancellationToken);
await using (var sessao = CfConnection.FromTransaction(db, transacao))
{
    var afetados = await sessao.ExecuteManyAsync(
        "INSERT INTO Item (Id, Total) VALUES (@Id, @Total)", itens,
        cancellationToken: cancellationToken);
}
await transacao.CommitAsync(cancellationToken);
```

`ExecuteMany` e `ExecuteManyAsync` enumeram a entrada uma vez e executam um comando por item, na ordem recebida. A entrada vazia retorna zero. O retorno soma as linhas afetadas ou vale `-1` quando o provedor informa contagem desconhecida. Uma falha interrompe a sequência. Com autocommit, itens anteriores podem já estar persistidos. Para atomicidade, use uma transação e faça rollback em caso de falha. A sessão criada por `FromTransaction` exige a conexão aberta da transação e deixa seu ciclo de vida, commit e rollback com o chamador.

Use `Execute` para um DTO, dicionário, `CfParameter` avulso ou coleção de parâmetros de um só comando. O diagnóstico `CF0002` aponta usos de uma coleção de registros nos overloads de texto de `Execute` e `ExecuteAsync`. Para parâmetros em `IN` use `Sql.List`.

## Configuração por sessão

Um pacote externo pode fornecer um dialeto, uma fábrica de parâmetros nativos e um inspetor do estado das transações. A aplicação escolhe as capacidades por sessão. O exemplo PostgreSQL compila o adaptador em outra DLL e associa JSON ao tipo `jsonb` do driver. [Como criar um adaptador](docs/adaptadores-de-provedor.md)

```csharp
var conversores = TypeConverters.Empty.With<PedidoId>(
    valor => new PedidoId(Convert.ToInt64(valor)),
    id => id.Valor);

await using var sessao = new CfConnection(db, dialect: null, leaveOpen: true)
{
    Options = new SessionOptions { StrictMapping = true, Converters = conversores }
};
var id = await sessao.QuerySingleAsync<PedidoId>(
    Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id", new { Id = pedidoId }),
    cancellationToken: cancellationToken);
```

O exemplo usa um tipo de domínio `public readonly record struct PedidoId(long Valor)`. O registro de conversores é imutável e pode ser compartilhado. Ele atende parâmetros de entrada, listas interpoladas, resultados escalares, propriedades e argumentos de construtor. A biblioteca trata `NULL` de acordo com a nulabilidade do destino antes de chamar o conversor. Parâmetros de saída explícitos recebem o valor do provedor.

O padrão de uma sessão é compatível. Uma sessão estrita aceita exceções por chamada com `new QueryOptions { StrictMapping = false }`. Opções que configuram apenas o timeout ou o nome da operação herdam o modo da sessão. Para ajustar propriedades específicas do driver, use `SessionOptions.ConfigureCommand`. O callback recebe o comando após associar parâmetros e transação, antes de cada execução. Nos lotes, o comando é reutilizado.

## Conexões, transações e diagnóstico

Na fachada `CfCommand`, o logger em nível `Debug` registra o nome da operação e, em caso de erro, o tipo da exceção. O registro preserva os valores dos parâmetros em sigilo e permite que uma sequência de parâmetros seja enumerada uma única vez durante a vinculação. As falhas do provedor podem ser propagadas diretamente. [Contratos da fachada em .NET 8](test/ConnectionFactory.NetCore.Tests/CommandTests.cs) · [Comportamento na migração](docs/migracao-v2.md)

O construtor padrão transfere a propriedade da conexão à sessão. Use `new CfConnection(db, dialect, leaveOpen: true)` para emprestar uma conexão. Ao descartar a sessão, uma conexão emprestada que já estava aberta continua aberta. Uma que a sessão precisou abrir é fechada. Use uma sessão por fluxo de execução e consuma um leitor por vez. Caches de projeção são compartilhados entre sessões.

```csharp
await using var tx = await session.BeginTransactionAsync(cancellationToken: cancellationToken);
await session.ExecuteAsync(Sql.Text("UPDATE Pedido SET Total = @Total WHERE Id = @Id",
    new { Total = total, Id = pedidoId }), cancellationToken: cancellationToken);
await tx.CommitAsync(cancellationToken);
```

O comando participa da transação ativa. O descarte de uma transação pendente permite o rollback pelo provedor. Para stored procedures use `Sql.Procedure` e `CfParameter` com tipo, tamanho, precisão, escala e direção. Os resultados de saída ficam disponíveis ao completar o comando ou descartar o leitor de múltiplos resultados. Na API de leitor bruto legada, descarte também o `CfCommand`.

No PostgreSQL, obtenha a chave com `INSERT ... RETURNING id`. A sessão recebe a conexão criada pelo `NpgsqlDataSource` da aplicação. [Guia do PostgreSQL](docs/postgresql.md)

```csharp
await using var session = new CfConnection(dataSource.CreateConnection());
var insert = Sql.Interpolated($"INSERT INTO pedido (total) VALUES ({total}) RETURNING id");
long id = await session.QuerySingleAsync<long>(insert, cancellationToken: cancellationToken);
```

No SQLite e no SQL Server, o dialeto oferece a recuperação da chave no mesmo lote do `INSERT`.

```csharp
if (session.Dialect is IIdentityDialect identity)
{
    var insert = Sql.Text("INSERT INTO Pedido (Total) VALUES (@Total)" + identity.GetLastIdentitySql(),
        new { Total = total });
    var id = await session.QuerySingleAsync<long>(insert, cancellationToken: cancellationToken);
}
```

Para coletar rastros com OpenTelemetry, registre a fonte `ConnectionFactory.NetCore` no seu provedor de tracing. Defina `OperationName` com um nome estável. A instrumentação da biblioteca registra duração e tipo de falha sem incluir valores dos parâmetros ou texto SQL.

## Compatibilidade e validação

A prévia 4 passou em **100/100** verificações com a sessão padrão. O Dapper 2.1.79 passou em **94/100** usando os mesmos bancos e drivers. A diferença ocorreu com listas vazias no Oracle XE 21, Firebird e SQL Server Compact. A matriz também inclui Oracle Free 23, MySQL, MariaDB, DuckDB, SQLite, PostgreSQL e SQL Server. [Versões, operações e resultados por banco](docs/paridade-provedores.md)

| Ambiente | Cobertura |
| --- | --- |
| SQLite com Microsoft.Data.Sqlite | Consultas, listas, composição, streaming, transações, múltiplos resultados e descarte. O provedor executa I/O de forma síncrona. |
| SQL Server com Microsoft.Data.SqlClient | Transação, retorno de chave, parâmetros de saída e cancelamento com servidor real. |
| PostgreSQL com Npgsql | Identidade via `RETURNING`, tipos nativos, projeções, listas, transações, streaming, múltiplos resultados e cancelamento no servidor. |
| Outros provedores ADO.NET | A sessão aceita `DbConnection`. A semântica específica do provedor exige validação do consumidor. |

Base de desenvolvimento em .NET 10 LTS. O pacote mantém assets para .NET 8 e 9 durante a migração e inclui um asset .NET 10. O consumidor .NET 11 utiliza o asset compatível. A matriz funcional e as decisões de evolução estão no guia. [Migração e suporte](docs/migracao-v2.md)

```sh
dotnet test tests/ConnectionFactory.Tests -c Release
dotnet run --project samples/Playground -c Release
dotnet run --project tests/ConnectionFactory.PerformanceTests -c Release -- --filter '*'
```

Configure `CF_TEST_POSTGRESQL`, `CF_TEST_SQLSERVER`, `CF_TEST_ORACLE`, `CF_TEST_ORACLEXE` e `CF_TEST_FIREBIRD` com as conexões dos bancos de teste que deseja incluir. Oracle e Firebird precisam de permissão para criar e remover tabelas de nomes exclusivos. Os testes PostgreSQL usam tabelas temporárias de sessão; sem `CF_TEST_POSTGRESQL`, defina `CF_TEST_TESTCONTAINERS=true` para que a suíte suba um PostgreSQL descartável no Docker via Testcontainers. No SQL Server, o teste de identidade cria tabelas e um trigger em uma transação revertida no `tempdb`. SQLite e DuckDB executam em memória. O teste do SQL Server Compact usa um arquivo temporário no Windows x64.

A evolução da sessão inclui comparações das consultas frias e aquecidas, da escrita em lote, da associação de parâmetros e do streaming. [Medições nos dois bancos](docs/evolucao-sessao-medicoes.md)

Os benchmarks comparam o Dapper e os modos compatível e estrito em 1, 100 e 1.000 linhas. SQLite é o padrão. Defina `CF_BENCH_SQLSERVER` para usar SQL Server e passe `--cold` para medir a primeira consulta. [SQL Server aquecido e comparação com o SQLite](docs/sqlserver-estrito-aquecido.md) · [Alocações da primeira consulta](docs/alocacoes-primeira-consulta-estrita.md) · [Primeira consulta estrita no SQL Server](docs/sqlserver-primeira-consulta-estrita.md) · [Resultados da prévia 4](docs/paridade-provedores.md#desempenho) · [Resultados da segunda prévia](docs/desempenho-solid.md) · [Histórico da primeira consulta](docs/primeira-consulta.md)

A prévia 7 inclui a comparação pareada com a prévia 6 e os resultados de latência e alocação contra o Dapper. [Resultados por cenário e método de confirmação](docs/desempenho-preview-7.md)
