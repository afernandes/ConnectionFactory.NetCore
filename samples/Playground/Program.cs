using ConnectionFactory;
using Microsoft.Data.Sqlite;

await using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);
await session.ExecuteAsync("CREATE TABLE Pedido (Id INTEGER PRIMARY KEY, Total TEXT NOT NULL)");
const decimal total = 42.35m;
await session.ExecuteAsync(Sql.Interpolated($"INSERT INTO Pedido VALUES ({1}, {total})"));

var filter = Sql.Interpolated($"Id IN {Sql.List(new[] { 1, 2 })}");
var query = Sql.Interpolated($"SELECT Id, Total FROM Pedido WHERE {filter}");
var options = new QueryOptions { StrictMapping = true, OperationName = "ConsultarPedidos" };
var pedido = await session.QuerySingleAsync<PedidoResumo>(query, options);
if (pedido != new PedidoResumo(1, total)) throw new InvalidOperationException("Pedido divergente.");

await foreach (var item in session.StreamAsync<PedidoResumo>(query, options))
    Console.WriteLine($"Pedido {item.Id} — {item.Total:F2}");

await using var results = await session.QueryMultipleAsync(Sql.Text("SELECT Id FROM Pedido; SELECT Total FROM Pedido"));
var ids = await results.ReadAsync<long>();
var totais = await results.ReadAsync<decimal>();
if (ids.Single() != pedido.Id || totais.Single() != total)
    throw new InvalidOperationException("Conjuntos de resultados divergentes.");
