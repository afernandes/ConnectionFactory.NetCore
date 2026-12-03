<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/marca/tramasql/logo/tramasql-assinatura-horizontal-escuro.svg">
    <img alt="TramaSql" src="docs/marca/tramasql/logo/tramasql-assinatura-horizontal.svg" height="72">
  </picture>
</p>

# TramaSql

**Seu SQL, seu contrato.** TramaSql é um micro-ORM para .NET com SQL explícito e mapeamento estrito opcional. Comece com uma consulta que já existe e ative a validação onde o resultado precisa respeitar o contrato do DTO.

[![TramaSql no NuGet](https://img.shields.io/nuget/vpre/TramaSql)](https://www.nuget.org/packages/TramaSql/) [![Integração de DI no NuGet](https://img.shields.io/nuget/vpre/TramaSql.DependencyInjection)](https://www.nuget.org/packages/TramaSql.DependencyInjection/)

| Quando você precisa de | Use |
| --- | --- |
| Descobrir que uma coluna obrigatória desapareceu do `SELECT` | Mapeamento estrito por consulta ou sessão, inclusive quando o resultado está vazio. |
| Reaproveitar filtros com valores dinâmicos | `Sql.Interpolated` e `Sql.List` geram parâmetros, inclusive em fragmentos compostos e listas vazias. |
| Adotar em um repositório que já usa ADO.NET ou Dapper | Reaproveite a conexão, a transação e os parâmetros de uma consulta piloto. |
| Configurar vários bancos na mesma aplicação | DI opcional por chave, conversores por sessão e pontos de extensão para dialetos e parâmetros do provedor. |

[Primeira consulta](#primeira-consulta) · [Padrões comuns](#padrões-comuns-de-consulta) · [Comparação de funcionalidades](#comparação-de-funcionalidades) · [Mapeamento estrito](#mapeamento-estrito) · [Desempenho](#desempenho) · [Injeção de dependências](#injeção-de-dependências)

## Primeira consulta

Instale a prévia e o provedor ADO.NET da sua aplicação. Este exemplo usa .NET 10 e SQLite em memória.

```sh
dotnet add package TramaSql --version 2.0.0-preview.7
dotnet add package Microsoft.Data.Sqlite --version 10.0.14
```

```csharp
using TramaSql;
using Microsoft.Data.Sqlite;

await using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
await session.ExecuteAsync("CREATE TABLE Pedido (Id INTEGER PRIMARY KEY, Total TEXT NOT NULL)");
const long pedidoId = 1;
const decimal total = 42.35m;
await session.ExecuteAsync(Sql.Interpolated($"INSERT INTO Pedido VALUES ({pedidoId}, {total})"));

var sql = Sql.Interpolated($"SELECT Id, Total FROM Pedido WHERE Id = {pedidoId}");
var options = new QueryOptions { StrictMapping = true, OperationName = "BuscarPedido" };
PedidoResumo pedido = await session.QuerySingleAsync<PedidoResumo>(sql, options);
Console.WriteLine(pedido.Total);
public sealed record PedidoResumo(long Id, decimal Total);
```

`Sql.Interpolated` recebe a expressão interpolada diretamente e cria um parâmetro por valor. Para SQL preexistente, use `Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id", new { Id = pedidoId })`. As sobrecargas que recebem `string` tratam o argumento como SQL pronto. Passe valores externos via parâmetros e selecione identificadores dinâmicos a partir de nomes previamente definidos pela aplicação.

O diagnóstico C# `TRAMASQL0001` incluído no NuGet sinaliza uma expressão interpolada passada diretamente como SQL bruto. Na fachada de comandos, use `command.QueryFirstInterpolated<T>(...)` quando houver valores interpolados. [Guia de migração](docs/migracao-v2.md)

## Comparação de funcionalidades

| Recurso | TramaSql | Dapper |
| --- | --- | --- |
| Consultar DTOs e obter uma linha | `Query<T>` materializa uma `List<T>`. As famílias `QueryFirst` e `QuerySingle` expressam a cardinalidade. | `Query<T>` usa buffer por padrão. Também oferece `QueryFirst`, `QuerySingle` e as variantes `OrDefault`. |
| Detectar quebra no contrato do DTO | `StrictMapping` por sessão ou consulta detecta coluna obrigatória ausente até em resultado vazio e rejeita `NULL` em membro obrigatório. | O mapeamento padrão por propriedades aceita projeções parciais. A aplicação pode validar o esquema explicitamente. |
| Mapear um `JOIN` em vários objetos | Projeção em um DTO com aliases e composição dos objetos no código da aplicação. | Multi-mapping com função de composição e `splitOn` para delimitar os objetos da linha. |
| Compor filtros e listas para `IN` | `Sql.Interpolated` combina fragmentos parametrizados. `Sql.List` expande a coleção e o dialeto trata o conjunto vazio. | Expansão de coleções em `IN @Ids`, `DynamicParameters` para filtros opcionais e pacote complementar `Dapper.SqlBuilder` para composição. |
| Ler em streaming ou consumir vários resultados | `StreamAsync<T>` para leitura progressiva. `QueryMultiple` e `QueryMultipleAsync` para conjuntos sucessivos. | `QueryUnbufferedAsync<T>` para leitura progressiva. `QueryMultiple` e `QueryMultipleAsync` com `GridReader`. |
| Repetir uma escrita parametrizada | `ExecuteMany` e `ExecuteManyAsync` recebem a coleção e reutilizam o comando. | `Execute` e `ExecuteAsync` aceitam uma coleção de objetos de parâmetros. |
| Converter tipos da aplicação | Registro imutável de `TypeConverters`, escolhido por sessão. | Registro estático de handlers por tipo via `SqlMapper.AddTypeHandler`. |
| Usar DI com vários bancos | Pacote opcional `TramaSql.DependencyInjection` com `AddKeyedTramaSql` para registrar sessões e fábricas por chave. | Métodos de extensão sobre a conexão ADO.NET. A aplicação registra e seleciona a conexão ou a fábrica no contêiner de DI. |

[Contratos e exemplos do Dapper](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Readme.md#features) · [Handlers do Dapper](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/SqlMapper.cs) · [Streaming assíncrono do Dapper](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/SqlMapper.Async.cs) · [Adaptadores do TramaSql](docs/adaptadores-de-provedor.md) · [DI no TramaSql](docs/injecao-de-dependencias.md)

## Padrões comuns de consulta

Os exemplos reutilizam a sessão e a tabela do início rápido. `Query<T>` materializa a lista, `QuerySingle<T>` exige exatamente uma linha, e `QueryFirstOrDefault<T>` retorna a primeira ou o valor padrão do tipo.

```csharp
var pedidos = session.Query<PedidoResumo>(Sql.Text("SELECT Id, Total FROM Pedido ORDER BY Id"));
var totalEncontrado = session.QuerySingle<decimal>(
    Sql.Text("SELECT Total FROM Pedido WHERE Id = @Id", new { Id = pedidoId }));

using var comando = session.CreateTramaSqlCommand();
var dinamicos = comando.QueryForList("SELECT Id, Total FROM Pedido ORDER BY Id");
Console.WriteLine(dinamicos[0].Id);
```

Para escrita, `Execute` devolve a contagem informada pelo provedor. Use `ExecuteMany` para repetir a mesma instrução sobre uma coleção de parâmetros.

```csharp
var afetados = session.Execute(
    Sql.Text("UPDATE Pedido SET Total = @Total WHERE Id = @Id", new { Total = 50m, Id = pedidoId }));

var itens = new[] { new { Id = 2L, Total = 10m }, new { Id = 3L, Total = 20m } };
var inseridos = await session.ExecuteManyAsync("INSERT INTO Pedido (Id, Total) VALUES (@Id, @Total)", itens);
```

Use `QueryMultiple` para conjuntos retornados pelo mesmo comando. Para ler dados de várias entidades de um `JOIN`, projete as colunas com aliases em um DTO. O exemplo abaixo usa o esquema em que `Pedido.ClienteId` referencia `Cliente.Id`.

```csharp
var consulta = Sql.Text("""
    SELECT p.Id, p.Total, c.Nome AS ClienteNome
    FROM Pedido p JOIN Cliente c ON c.Id = p.ClienteId
    WHERE p.Id = @Id
    """, new { Id = pedidoId });
var pedidoComCliente = session.QuerySingle<PedidoComCliente>(consulta, options);

public sealed record PedidoComCliente(long Id, decimal Total, string ClienteNome);
```

A API atual não oferece o equivalente direto ao `splitOn` do Dapper para materializar vários objetos da mesma linha. O DTO mantém os nomes da projeção explícitos e permite montar os objetos no código. [Exemplo executável](samples/Playground/Program.cs) · [Multi-mapping no Dapper](https://github.com/DapperLib/Dapper/blob/main/Readme.md#multi-mapping)

## Injeção de dependências

Com o pacote opcional `TramaSql.DependencyInjection`, registre uma função que cria uma conexão nova. A aplicação pode receber `ITramaSqlConnection` no construtor dos repositórios.

```csharp
var connectionString = builder.Configuration.GetConnectionString("Pedidos")
    ?? throw new InvalidOperationException("Conexão 'Pedidos' ausente.");

builder.Services.AddTramaSql(
    _ => new SqliteConnection(connectionString),
    _ => new SessionOptions { StrictMapping = true });
```

O escopo compartilha e descarta a sessão injetada. Para executar operações independentes no mesmo escopo, injete `ITramaSqlConnectionFactory` e use `await using var session = factory.CreateSession();`. [Configuração, substituição e propriedade das conexões](docs/injecao-de-dependencias.md)

Para registrar mais de um banco, use `AddKeyedTramaSql("vendas", ...)` e injete `[FromKeyedServices("vendas")] ITramaSqlConnection`. A chave também identifica a fábrica de sessões independentes. A sessão injetada aceita `QueryMultipleAsync` para ler vários conjuntos dentro da mesma transação. O pacote principal também permite preparar um comando ADO.NET da aplicação com `Sql.BindTo(command)`. [Bancos por chave e exemplos](docs/injecao-de-dependencias.md#vários-bancos-no-mesmo-host)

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

## Mapeamento estrito

Se a consulta do início rápido passar a retornar apenas `Id`, a projeção para `PedidoResumo` falhará porque o construtor ainda exige `Total`.

```csharp
var incompleta = Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id", new { Id = pedidoId });
var estrito = new QueryOptions { StrictMapping = true };
await session.QueryAsync<PedidoResumo>(incompleta, estrito); // TramaSqlException
```

Por exemplo, considere um DTO com construtor vazio, `long Id` e `string Nome { get; set; } = string.Empty`. Para `SELECT Id FROM Pedido`, o Dapper padrão e o modo compatível deixam `Nome` com seu valor inicial. Com `StrictMapping = true`, a ausência de `Nome` gera uma `TramaSqlException`, inclusive em um resultado vazio. Se a coluna estiver presente e uma linha trouxer `NULL`, o erro identifica a coluna, o ordinal e o membro. Declarar `string?` permite receber esse nulo. A validação respeita a nulabilidade de escrita e colunas exigidas por `required`.

O modo estrito também rejeita nomes de coluna duplicados e verifica os parâmetros obrigatórios do construtor escolhido. Colunas extras com nomes distintos são aceitas. As conversões continuam disponíveis, por exemplo de texto numérico para `long`. Exceções de mapeamento trazem o nome lógico em `Data["TramaSql.Operation"]`. [Exemplo executável comparado com o Dapper](tests/TramaSql.PerformanceTests/MappingExperiment.cs)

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
await using (var sessao = TramaSqlConnection.FromTransaction(db, transacao))
{
    var afetados = await sessao.ExecuteManyAsync(
        "INSERT INTO Item (Id, Total) VALUES (@Id, @Total)", itens,
        cancellationToken: cancellationToken);
}
await transacao.CommitAsync(cancellationToken);
```

`ExecuteMany` e `ExecuteManyAsync` enumeram a entrada uma vez e executam um comando por item, na ordem recebida. A entrada vazia retorna zero. O retorno soma as linhas afetadas ou vale `-1` quando o provedor informa contagem desconhecida. Uma falha interrompe a sequência. Com autocommit, itens anteriores podem já estar persistidos. Para atomicidade, use uma transação e faça rollback em caso de falha. A sessão criada por `FromTransaction` exige a conexão aberta da transação e deixa seu ciclo de vida, commit e rollback com o chamador.

Use `Execute` para um DTO, dicionário, `TramaSqlParameter` avulso ou coleção de parâmetros de um só comando. O diagnóstico `TRAMASQL0002` aponta usos de uma coleção de registros nos overloads de texto de `Execute` e `ExecuteAsync`. Para parâmetros em `IN` use `Sql.List`.

## Configuração por sessão

Um pacote externo pode fornecer um dialeto, uma fábrica de parâmetros nativos e um inspetor do estado das transações. A aplicação escolhe as capacidades por sessão. O exemplo PostgreSQL compila o adaptador em outra DLL e associa JSON ao tipo `jsonb` do driver. [Como criar um adaptador](docs/adaptadores-de-provedor.md)

```csharp
var conversores = TypeConverters.Empty.With<PedidoId>(
    valor => new PedidoId(Convert.ToInt64(valor)),
    id => id.Valor);

await using var sessao = new TramaSqlConnection(db, dialect: null, leaveOpen: true)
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

Na fachada `TramaSqlCommand`, o logger em nível `Debug` registra o nome da operação e, em caso de erro, o tipo da exceção. O registro preserva os valores dos parâmetros em sigilo e permite que uma sequência de parâmetros seja enumerada uma única vez durante a vinculação. As falhas do provedor podem ser propagadas diretamente. [Contratos da fachada em .NET 8](test/TramaSql.Legacy.Tests/CommandTests.cs) · [Comportamento na migração](docs/migracao-v2.md)

O construtor padrão transfere a propriedade da conexão à sessão. Use `new TramaSqlConnection(db, dialect, leaveOpen: true)` para emprestar uma conexão. Ao descartar a sessão, uma conexão emprestada que já estava aberta continua aberta. Uma que a sessão precisou abrir é fechada. Use uma sessão por fluxo de execução e consuma um leitor por vez. Caches de projeção são compartilhados entre sessões.

```csharp
await using var tx = await session.BeginTransactionAsync(cancellationToken: cancellationToken);
await session.ExecuteAsync(Sql.Text("UPDATE Pedido SET Total = @Total WHERE Id = @Id",
    new { Total = total, Id = pedidoId }), cancellationToken: cancellationToken);
await tx.CommitAsync(cancellationToken);
```

O comando participa da transação ativa. O descarte de uma transação pendente permite o rollback pelo provedor. Para stored procedures use `Sql.Procedure` e `TramaSqlParameter` com tipo, tamanho, precisão, escala e direção. Os resultados de saída ficam disponíveis ao completar o comando ou descartar o leitor de múltiplos resultados. Na API de leitor bruto legada, descarte também o `TramaSqlCommand`.

O exemplo abaixo usa uma sessão SQL Server. O parâmetro de saída recebe o valor assim que `ExecuteAsync` termina.

```csharp
await session.ExecuteAsync(
    "CREATE PROCEDURE #total @valor decimal(12,3) OUTPUT AS SET @valor = 19.875");
var saida = new TramaSqlParameter(
    "valor", System.Data.DbType.Decimal, 0, System.Data.ParameterDirection.Output, false, 12, 3, null);
await session.ExecuteAsync(Sql.Procedure("#total", new[] { saida }));
Console.WriteLine((decimal)saida.ParamValue!);
```

Para uma coluna `varchar` no SQL Server, declare explicitamente o tipo ANSI e o tamanho do parâmetro quando precisar acompanhar a definição da coluna.

```csharp
var nome = new TramaSqlParameter("Nome", "Ana", System.Data.DbType.AnsiString) { Size = 80 };
var id = session.QuerySingle<long>(
    Sql.Text("SELECT Id FROM Cliente WHERE Nome = @Nome", new[] { nome }));
```

No PostgreSQL, obtenha a chave com `INSERT ... RETURNING id`. A sessão recebe a conexão criada pelo `NpgsqlDataSource` da aplicação. [Guia do PostgreSQL](docs/postgresql.md)

```csharp
await using var session = new TramaSqlConnection(dataSource.CreateConnection());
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

Para coletar rastros com OpenTelemetry, registre a fonte `TramaSql` no seu provedor de tracing. Defina `OperationName` com um nome estável. A instrumentação da biblioteca registra duração e tipo de falha sem incluir valores dos parâmetros ou texto SQL.

## Desempenho

Na rodada de 2 de dezembro de 2026, os dois modos do TramaSql tiveram média inferior à do Dapper nos 16 cenários de listas tipadas em SQLite e SQL Server. O **negrito** marca a menor média de cada linha. As diferenças pequenas devem ser lidas junto com a dispersão. O ensaio usou .NET 10.0.15, BenchmarkDotNet 0.15.8 e um Intel Core i7-12700H com Windows 11. [Relatório e intervalos de confiança](docs/benchmarks/modo-compativel-aquecido.md) · [CSV com médias, desvios e alocações](docs/benchmarks/modo-compativel-aquecido.csv)

**Frio** mede a primeira consulta tipada em processo novo, com a conexão aberta. **Aquecido** mede consultas repetidas. `Pedido` retorna duas colunas, enquanto `Post` retorna 13 colunas e inclui um texto de 2.000 caracteres. Cada chamada materializa a lista completa.

| Banco | Projeção | Linhas | Cache e unidade | Dapper | TramaSql compatível | TramaSql estrito |
| --- | --- | ---: | --- | ---: | ---: | ---: |
| SQLite | Pedido | 1 | Frio (ms) | 41,18 | 16,15 | **15,48** |
| SQLite | Pedido | 100 | Frio (ms) | 39,05 | 16,98 | **15,19** |
| SQLite | Pedido | 1.000 | Frio (ms) | 39,83 | 16,28 | **15,78** |
| SQLite | Post | 1 | Frio (ms) | 54,23 | **26,44** | 28,92 |
| SQLite | Pedido | 1 | Aquecido (µs) | 4,97 | 4,44 | **4,18** |
| SQLite | Pedido | 100 | Aquecido (µs) | 48,70 | 42,34 | **42,16** |
| SQLite | Pedido | 1.000 | Aquecido (µs) | 431,50 | **376,59** | 379,51 |
| SQLite | Post | 1 | Aquecido (µs) | 9,95 | 7,86 | **7,78** |
| SQL Server | Pedido | 1 | Frio (ms) | 44,11 | 18,21 | **18,18** |
| SQL Server | Pedido | 100 | Frio (ms) | 38,13 | **17,90** | 19,00 |
| SQL Server | Pedido | 1.000 | Frio (ms) | 41,03 | **18,45** | 19,00 |
| SQL Server | Post | 1 | Frio (ms) | 65,15 | **42,34** | 44,52 |
| SQL Server | Pedido | 1 | Aquecido (µs) | 42,83 | **41,37** | 41,79 |
| SQL Server | Pedido | 100 | Aquecido (µs) | 65,58 | 64,69 | **63,00** |
| SQL Server | Pedido | 1.000 | Aquecido (µs) | 254,63 | 247,44 | **218,66** |
| SQL Server | Post | 1 | Aquecido (µs) | 62,82 | **60,56** | 61,49 |

Nos dois casos que motivaram a otimização, um ensaio independente alternou as bibliotecas na mesma conexão em 12 processos. A razão de tempo **TramaSql compatível / Dapper** foi **0,741×** no SQLite com uma linha (IC 95% de 0,706 a 0,778) e **0,970×** no SQL Server com 100 linhas (0,954 a 0,986). Frente ao TramaSql anterior, o vínculo economizou **40 bytes por consulta** nos dois casos. Os intervalos de latência entre as versões do TramaSql incluíram o empate. [Dados e scripts de reprodução](docs/benchmarks/modo-compativel-aquecido-evidencias.zip)

<details>
<summary>Memória alocada por consulta (bytes)</summary>

O **negrito** marca a menor alocação por linha, incluindo empates.

| Banco | Projeção | Linhas | Cache | Dapper | TramaSql compatível | TramaSql estrito |
| --- | --- | ---: | --- | ---: | ---: | ---: |
| SQLite | Pedido | 1 | Frio | **1.896** | 3.088 | 3.088 |
| SQLite | Pedido | 100 | Frio | **13.512** | 24.664 | 24.664 |
| SQLite | Pedido | 1.000 | Frio | 121.520 | **111.072** | **111.072** |
| SQLite | Post | 1 | Frio | 8.848 | **7.960** | **7.960** |
| SQLite | Pedido | 1 | Aquecido | 1.848 | **1.360** | **1.360** |
| SQLite | Pedido | 100 | Aquecido | 13.464 | **10.600** | **10.600** |
| SQLite | Pedido | 1.000 | Aquecido | 121.472 | **97.008** | **97.008** |
| SQLite | Post | 1 | Aquecido | 8.800 | **6.184** | **6.184** |
| SQL Server | Pedido | 1 | Frio | **3.016** | 4.632 | 4.632 |
| SQL Server | Pedido | 100 | Frio | 14.632 | **13.872** | **13.872** |
| SQL Server | Pedido | 1.000 | Frio | 122.680 | **100.320** | **100.320** |
| SQL Server | Post | 1 | Frio | **16.040** | 17.112 | 17.112 |
| SQL Server | Pedido | 1 | Aquecido | 2.960 | **2.728** | **2.728** |
| SQL Server | Pedido | 100 | Aquecido | 14.576 | **11.968** | **11.968** |
| SQL Server | Pedido | 1.000 | Aquecido | 122.624 | **98.417** | **98.417** |
| SQL Server | Post | 1 | Aquecido | 16.112 | **15.328** | **15.328** |

</details>

### Recorte da suíte oficial do Dapper

No SQL Server, o método original busca um `Post` por chave, materializa a lista e chama `.First()`. A tabela mostra a rodada final desse método. As médias de latência têm intervalos individuais sobrepostos. [Metodologia e resultados](docs/benchmarks/modo-compativel-aquecido.md)

| Métrica por consulta | Dapper | TramaSql compatível | TramaSql estrito |
| --- | ---: | ---: | ---: |
| Latência média | 49,77 µs | 48,95 µs | **47,18 µs** |
| Memória alocada | 15,73 KiB | **14,98 KiB** | **14,98 KiB** |

<details>
<summary>Rodada histórica completa com 58 métodos, incluindo os demais ORMs</summary>

Esta rodada antecede a otimização das listas tipadas. Inclui consultas, comandos e estratégias de leitura diferentes. EF 6 e Mighty usaram `System.Data.SqlClient` para carregar os adaptadores da suíte. [Metodologia e versões](docs/benchmarks/comparacao-dapper.md) · [CSV da rodada completa](docs/benchmarks/comparacao-dapper-resultados.csv)

| ORM | Method | Return | Mean | StdDev | Error | Gen0 | Gen1 | Gen2 | Allocated |
| -------------------- | ---------------------------------- | ------------- | ----------: | ----------: | ----------: | -------: | -------: | ---: | ----------: |
| Dapper cache impact | QueryFirstParameters_Cache | Void | 41.94 μs | 1.065 μs | 2.036 μs | 0.5000 | - | - | 6.71 KB |
| Hand Coded | SqlCommand | Post | 52.02 μs | 1.052 μs | 1.590 μs | 0.6875 | 0.6250 | - | 8.44 KB |
| Hand Coded | DataTable | dynamic | 53.90 μs | 1.642 μs | 2.482 μs | 0.7500 | - | - | 10.38 KB |
| Mighty | Query&lt;dynamic&gt; | dynamic | 54.40 μs | 2.395 μs | 3.621 μs | 1.0000 | 0.9375 | - | 12.37 KB |
| Dapper | QueryFirstOrDefault&lt;T&gt; | Post | 55.51 μs | 1.988 μs | 3.341 μs | 1.2500 | 1.1250 | - | 15.46 KB |
| Mighty | SingleFromQuery&lt;dynamic&gt; | dynamic | 56.43 μs | 2.770 μs | 4.655 μs | 1.0000 | 0.9375 | - | 12.37 KB |
| Dapper | QueryFirstOrDefault&lt;dynamic&gt; | dynamic | 56.59 μs | 1.297 μs | 1.961 μs | 1.2500 | - | - | 15.5 KB |
| Mighty | Query&lt;T&gt; | Post | 56.66 μs | 1.370 μs | 2.302 μs | 0.9375 | 0.8750 | - | 11.88 KB |
| Dapper cache impact | ExecuteParameters_Cache | Void | 58.16 μs | 10.327 μs | 15.613 μs | 0.5000 | - | - | 6.23 KB |
| Dapper | &#39;Query&lt;T&gt; (buffered)&#39; | Post | 58.26 μs | 2.901 μs | 4.385 μs | 1.2500 | 1.1250 | - | 15.73 KB |
| LINQ to DB | Query&lt;T&gt; | Post | 58.33 μs | 1.854 μs | 3.545 μs | 1.2500 | 1.1875 | - | 15.69 KB |
| Dapper | &#39;Contrib Get&lt;T&gt;&#39; | Post | 59.31 μs | 2.125 μs | 3.213 μs | 1.2500 | 1.1250 | - | 16.27 KB |
| Massive | &#39;Query (dynamic)&#39; | dynamic | 60.83 μs | 1.391 μs | 2.103 μs | 1.2500 | 1.1250 | - | 15.66 KB |
| TramaSql | &#39;Query&lt;dynamic&gt; (unbuffered)&#39; | dynamic | 62.83 μs | 2.099 μs | 3.174 μs | 1.2500 | 1.0000 | - | 17.55 KB |
| Dapper | &#39;Query&lt;dynamic&gt; (buffered)&#39; | dynamic | 64.46 μs | 9.534 μs | 14.414 μs | 1.2500 | 1.1250 | - | 15.81 KB |
| Mighty | SingleFromQuery&lt;T&gt; | Post | 66.29 μs | 14.063 μs | 21.261 μs | 0.9375 | 0.8750 | - | 11.88 KB |
| LINQ to DB | &#39;First (Compiled)&#39; | Post | 67.18 μs | 8.536 μs | 12.905 μs | 1.3750 | 1.2500 | - | 17.95 KB |
| SqlMarshal | SqlCommand | Post | 71.02 μs | 1.149 μs | 1.737 μs | 1.1250 | 1.0000 | - | 14.2 KB |
| TramaSql | &#39;QueryFirstOrDefault&lt;T&gt; (strict)&#39; | Post | 71.16 μs | 3.983 μs | 6.022 μs | 1.2500 | 1.0000 | - | 16.5 KB |
| TramaSql | QueryFirstOrDefault&lt;T&gt; | Post | 72.80 μs | 0.924 μs | 1.766 μs | 1.2500 | 1.1250 | - | 16.56 KB |
| EF 6 | SqlQuery | Post | 73.61 μs | 8.150 μs | 12.321 μs | 1.8750 | 1.7500 | - | 23.17 KB |
| TramaSql | &#39;Query&lt;T&gt; (unbuffered)&#39; | Post | 74.03 μs | 1.914 μs | 2.894 μs | 1.3750 | 1.2500 | - | 16.87 KB |
| ServiceStack | SingleById&lt;T&gt; | Post | 74.20 μs | 1.196 μs | 2.010 μs | 1.1250 | 1.0000 | - | 15.13 KB |
| RepoDB | ExecuteQuery&lt;T&gt; | Post | 75.93 μs | 1.087 μs | 1.644 μs | 1.2500 | 1.1250 | - | 15.45 KB |
| TramaSql | &#39;Query&lt;T&gt; (buffered, strict)&#39; | Post | 76.33 μs | 3.587 μs | 5.424 μs | 1.2500 | 1.0000 | - | 16.59 KB |
| TramaSql | &#39;Query&lt;dynamic&gt; (buffered)&#39; | dynamic | 77.61 μs | 1.992 μs | 3.011 μs | 1.3750 | 1.2500 | - | 17.48 KB |
| Dapper cache impact | ExecuteNoParameters_Cache | Void | 77.81 μs | 1.612 μs | 2.437 μs | 0.3750 | - | - | 5.97 KB |
| Dapper cache impact | ExecuteNoParameters_NoCache | Void | 78.16 μs | 1.920 μs | 2.902 μs | 0.3750 | - | - | 5.97 KB |
| DevExpress.XPO | FindObject&lt;T&gt; | Post | 78.47 μs | 1.372 μs | 2.074 μs | 2.7500 | - | - | 34.24 KB |
| Dapper cache impact | QueryFirstNoParameters_Cache | Void | 79.49 μs | 2.484 μs | 3.756 μs | 0.3750 | - | - | 5.52 KB |
| RepoDB | QueryField&lt;T&gt; | Post | 80.36 μs | 2.253 μs | 3.406 μs | 1.5000 | 1.2500 | - | 18.52 KB |
| Dapper cache impact | QueryFirstNoParameters_NoCache | Void | 81.06 μs | 1.509 μs | 2.536 μs | 0.3750 | - | - | 5.6 KB |
| Dapper | &#39;Query&lt;T&gt; (unbuffered)&#39; | Post | 81.52 μs | 2.791 μs | 4.690 μs | 1.2500 | 1.0000 | - | 16.76 KB |
| DevExpress.XPO | GetObjectByKey&lt;T&gt; | Post | 82.40 μs | 1.801 μs | 2.723 μs | 2.7500 | 0.7500 | - | 35.78 KB |
| RepoDB | QueryDynamic&lt;T&gt; | Post | 82.48 μs | 1.757 μs | 2.657 μs | 1.5000 | 1.2500 | - | 18.52 KB |
| Dapper | &#39;Query&lt;dynamic&gt; (unbuffered)&#39; | dynamic | 86.76 μs | 5.535 μs | 9.301 μs | 1.3750 | 1.2500 | - | 16.87 KB |
| DevExpress.XPO | Query&lt;T&gt; | Post | 88.01 μs | 0.865 μs | 1.654 μs | 3.0000 | - | - | 37.67 KB |
| EF Core | &#39;First (Compiled)&#39; | Post | 88.89 μs | 2.239 μs | 3.385 μs | 0.7500 | - | - | 12.18 KB |
| Norm | &#39;Read&lt;&gt; (tuples)&#39; | ValueTuple`8 | 90.11 μs | 6.127 μs | 10.296 μs | 1.2500 | 1.0000 | - | 16.52 KB |
| RepoDB | QueryWhere&lt;T&gt; | Post | 90.36 μs | 4.181 μs | 6.321 μs | 1.5000 | 1.2500 | - | 19.33 KB |
| Norm | &#39;Read&lt;&gt; (class)&#39; | Post | 97.50 μs | 4.014 μs | 6.069 μs | 1.5000 | 1.2500 | - | 21.22 KB |
| Norm | &#39;Read&lt;()&gt; (named tuples)&#39; | ValueTuple`8 | 99.18 μs | 16.514 μs | 24.967 μs | 1.2500 | 1.0000 | - | 18.28 KB |
| Belgrade | FirstOrDefault | Task`1 | 99.81 μs | 4.694 μs | 7.096 μs | 1.5000 | 1.2500 | - | 20.06 KB |
| LINQ to DB | First | Post | 102.07 μs | 14.236 μs | 21.523 μs | 1.5000 | 1.2500 | - | 20.48 KB |
| RepoDB | Query&lt;T&gt; | Post | 102.38 μs | 13.048 μs | 19.726 μs | 1.5000 | 1.0000 | - | 18.59 KB |
| NHibernate | HQL | Post | 104.95 μs | 2.074 μs | 3.485 μs | 2.5000 | 1.7500 | - | 30.85 KB |
| EF Core | SqlQuery | Post | 119.13 μs | 3.862 μs | 7.383 μs | 1.5000 | - | - | 23.02 KB |
| TramaSql | &#39;Query&lt;T&gt; (buffered)&#39; | Post | 121.84 μs | 20.778 μs | 31.413 μs | 1.2500 | 1.0000 | - | 16.59 KB |
| NHibernate | Get&lt;T&gt; | Post | 123.39 μs | 10.215 μs | 15.444 μs | 2.2500 | 2.0000 | - | 28.91 KB |
| EF Core | First | Post | 128.60 μs | 29.421 μs | 49.440 μs | 1.0000 | - | - | 16.33 KB |
| EF 6 | &#39;First (No Tracking)&#39; | Post | 129.13 μs | 25.450 μs | 42.767 μs | 3.5000 | 1.0000 | - | 48.27 KB |
| EF Core | &#39;First (No Tracking)&#39; | Post | 129.81 μs | 23.583 μs | 39.629 μs | 1.5000 | 1.0000 | - | 23.38 KB |
| NHibernate | SQL | Post | 135.04 μs | 4.426 μs | 6.692 μs | 6.0000 | 0.5000 | - | 79.55 KB |
| EF 6 | First | Post | 151.96 μs | 36.102 μs | 54.581 μs | 3.0000 | - | - | 41.72 KB |
| NHibernate | Criteria | Post | 153.99 μs | 17.760 μs | 29.844 μs | 4.5000 | 1.0000 | - | 55.31 KB |
| Dapper cache impact | ExecuteParameters_NoCache | Void | 404.42 μs | 3.974 μs | 6.679 μs | 1.0000 | 0.5000 | - | 13.72 KB |
| Dapper cache impact | QueryFirstParameters_NoCache | Void | 434.00 μs | 38.769 μs | 58.613 μs | 1.0000 | - | - | 14.24 KB |
| NHibernate | LINQ | Post | 671.84 μs | 19.150 μs | 36.614 μs | 3.0000 | 1.0000 | - | 44.25 KB |

</details>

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
dotnet test tests/TramaSql.Tests -c Release
dotnet run --project samples/Playground -c Release
dotnet run --project tests/TramaSql.PerformanceTests -c Release -- --filter '*'
```

Configure `TRAMASQL_TEST_POSTGRESQL`, `TRAMASQL_TEST_SQLSERVER`, `TRAMASQL_TEST_ORACLE`, `TRAMASQL_TEST_ORACLEXE` e `TRAMASQL_TEST_FIREBIRD` com as conexões dos bancos de teste que deseja incluir. Oracle e Firebird precisam de permissão para criar e remover tabelas de nomes exclusivos. Os testes PostgreSQL usam tabelas temporárias de sessão; sem `TRAMASQL_TEST_POSTGRESQL`, defina `TRAMASQL_TEST_TESTCONTAINERS=true` para que a suíte suba um PostgreSQL descartável no Docker via Testcontainers. No SQL Server, o teste de identidade cria tabelas e um trigger em uma transação revertida no `tempdb`. SQLite e DuckDB executam em memória. O teste do SQL Server Compact usa um arquivo temporário no Windows x64.

A evolução da sessão inclui comparações das consultas frias e aquecidas, da escrita em lote, da associação de parâmetros e do streaming. [Medições nos dois bancos](docs/evolucao-sessao-medicoes.md)

Os benchmarks comparam o Dapper e os modos compatível e estrito em 1, 100 e 1.000 linhas. SQLite é o padrão. Defina `TRAMASQL_BENCH_SQLSERVER` para usar SQL Server e passe `--cold` para medir a primeira consulta. [SQL Server aquecido e comparação com o SQLite](docs/sqlserver-estrito-aquecido.md) · [Alocações da primeira consulta](docs/alocacoes-primeira-consulta-estrita.md) · [Primeira consulta estrita no SQL Server](docs/sqlserver-primeira-consulta-estrita.md) · [Resultados da prévia 4](docs/paridade-provedores.md#desempenho) · [Resultados da segunda prévia](docs/desempenho-solid.md) · [Histórico da primeira consulta](docs/primeira-consulta.md)

A prévia 7 inclui a comparação pareada com a prévia 6 e os resultados de latência e alocação contra o Dapper. [Resultados por cenário e método de confirmação](docs/desempenho-preview-7.md)
