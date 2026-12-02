using ConnectionFactory;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddKeyedConnectionFactory("vendas", _ => new SqliteConnection("Data Source=:memory:"));
services.AddKeyedConnectionFactory("arquivo", _ => new SqliteConnection("Data Source=:memory:"));
await using var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
await using var scope = root.CreateAsyncScope();
var sales = scope.ServiceProvider.GetRequiredKeyedService<ICfConnection>("vendas");
var archive = scope.ServiceProvider.GetRequiredKeyedService<ICfConnection>("arquivo");
await sales.ExecuteAsync(Sql.Text("CREATE TABLE pedidos (id INTEGER)"));
await using (var tx = await sales.BeginTransactionAsync())
{
    await sales.ExecuteAsync(Sql.Text("INSERT INTO pedidos VALUES (10), (11)"));
    await using var results = await sales.QueryMultipleAsync(Sql.Text("SELECT COUNT(*) FROM pedidos; SELECT id FROM pedidos ORDER BY id"));
    await ConferirPedidoAsync(results);
    await tx.RollbackAsync();
}
if (await archive.QuerySingleAsync<int>(Sql.Text("SELECT COUNT(*) FROM sqlite_schema WHERE name = 'pedidos'")) != 0)
    throw new InvalidOperationException("Database registrations overlap.");

// An application-owned executor uses only public ADO.NET and binding APIs.
await using var db = new SqliteConnection("Data Source=:memory:");
await db.OpenAsync();
await using var cmd = db.CreateCommand();
var condition = Sql.Interpolated($"{2} IN {Sql.List(new[] { 1, 2 })}");
var name = "D'Ávila";
var statement = Sql.Interpolated($"SELECT {name} WHERE {condition} AND 1 NOT IN {Sql.List(Array.Empty<int>())}");
var binding = statement.BindTo(cmd);
if (!Equals(await cmd.ExecuteScalarAsync(), name) || cmd.CommandText.Contains(name, StringComparison.Ordinal))
    throw new InvalidOperationException("External parameter binding failed.");
binding.CopyOutputValues();

// Exercise a second implementation of the result contract through the same consumer API.
await using IQueryResults fixture = new BufferedQueryResults(new object[][] { [2], [10, 11] });
await ConferirPedidoAsync(fixture);
Console.WriteLine("DI, multiple results and external ADO.NET binding verified.");

static async Task ConferirPedidoAsync(IQueryResults results)
{
    if (await results.ReadSingleAsync<int>() != 2 || !(await results.ReadAsync<int>()).SequenceEqual(new[] { 10, 11 }))
        throw new InvalidOperationException("Unexpected order items.");
}
