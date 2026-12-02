# ConnectionFactory.Samples.PostgreSqlAdapter

Este pacote de exemplo usa Npgsql para enviar valores `JsonElement` como parâmetros PostgreSQL `jsonb` e reconhecer transações concluídas. A configuração se aplica à sessão criada pelo adaptador.

```csharp
using System.Text.Json;
using Npgsql;
using PostgreSqlSample.Adapter;

await using var dataSource = NpgsqlDataSource.Create(connectionString);
await using var session = dataSource.CreateConnection().CreateSession();
var documento = JsonSerializer.SerializeToElement(new { codigo = 42 });
var tipo = await session.QuerySingleAsync<string>(
    "SELECT pg_typeof(@documento)::text", new { documento });
// tipo == "jsonb"
```

Para participar de uma transação aberta pela aplicação, passe `PostgreSqlAdapter.Options` a `CfConnection.FromTransaction(connection, transaction, options)`. A aplicação continua responsável pelo commit, rollback e descarte dessa transação.
