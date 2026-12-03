using TramaSql;
using Microsoft.Data.Sqlite;

await using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);
await session.ExecuteAsync("CREATE TABLE Pedido (Id INTEGER PRIMARY KEY, Total TEXT NOT NULL, ClienteId INTEGER)");
const decimal total = 42.35m;
await session.ExecuteAsync(Sql.Interpolated($"INSERT INTO Pedido (Id, Total, ClienteId) VALUES ({1}, {total}, {1})"));

var novosPedidos = new[] { new { Id = 2L, Total = 10m }, new { Id = 3L, Total = 20m } };
var inseridos = await session.ExecuteManyAsync(
    "INSERT INTO Pedido (Id, Total) VALUES (@Id, @Total)", novosPedidos);
if (inseridos != novosPedidos.Length) throw new InvalidOperationException("Lote incompleto.");

var totalEncontrado = session.QuerySingle<decimal>(
    Sql.Text("SELECT Total FROM Pedido WHERE Id = @Id", new { Id = 1L }));
if (totalEncontrado != total) throw new InvalidOperationException("Escalar divergente.");

using (var comando = session.CreateTramaSqlCommand())
{
    var linhas = comando.QueryForList("SELECT Id, Total FROM Pedido ORDER BY Id");
    if ((long)linhas[0].Id != 1 || linhas.Count != 3)
        throw new InvalidOperationException("Resultado dinâmico divergente.");
}

await session.ExecuteAsync("CREATE TABLE Cliente (Id INTEGER PRIMARY KEY, Nome TEXT NOT NULL)");
await session.ExecuteAsync(Sql.Text("INSERT INTO Cliente VALUES (@Id, @Nome)", new { Id = 1L, Nome = "Ana" }));
var pedidoComCliente = session.QuerySingle<PedidoComCliente>(
    Sql.Text("""
        SELECT p.Id, p.Total, c.Nome AS ClienteNome
        FROM Pedido p JOIN Cliente c ON c.Id = p.ClienteId
        WHERE p.Id = @Id
        """, new { Id = 1L }),
    new QueryOptions { StrictMapping = true });
if (pedidoComCliente != new PedidoComCliente(1L, total, "Ana"))
    throw new InvalidOperationException("Projeção do JOIN divergente.");

var filter = Sql.Interpolated($"Id IN {Sql.List(new[] { 1 })}");
var query = Sql.Interpolated($"SELECT Id, Total FROM Pedido WHERE {filter}");
var options = new QueryOptions { StrictMapping = true, OperationName = "ConsultarPedidos" };
var pedido = await session.QuerySingleAsync<PedidoResumo>(query, options);
if (pedido != new PedidoResumo(1, total)) throw new InvalidOperationException("Pedido divergente.");

var incompleta = Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id", new { Id = 1L });
try
{
    await session.QueryAsync<PedidoResumo>(incompleta, options);
    throw new InvalidOperationException("A projeção perdeu uma coluna obrigatória.");
}
catch (TramaSqlException erro) when (erro.Message.Contains("Total", StringComparison.Ordinal))
{
    Console.WriteLine(erro.Message);
}

await foreach (var item in session.StreamAsync<PedidoResumo>(query, options))
    Console.WriteLine($"Pedido {item.Id} — {item.Total:F2}");

await using var results = await session.QueryMultipleAsync(
    Sql.Text("SELECT Id FROM Pedido WHERE Id = @Id; SELECT Total FROM Pedido WHERE Id = @Id", new { Id = 1L }));
var ids = await results.ReadAsync<long>();
var totais = await results.ReadAsync<decimal>();
if (ids.Single() != pedido.Id || totais.Single() != total)
    throw new InvalidOperationException("Conjuntos de resultados divergentes.");
