using TramaSql;
using Npgsql;
using PostgreSqlSample.Adapter;
using System.Text.Json;

var connectionString = Environment.GetEnvironmentVariable("TRAMASQL_TEST_POSTGRESQL")
    ?? throw new InvalidOperationException("Defina TRAMASQL_TEST_POSTGRESQL com a conexão do banco de teste.");
await using var dataSource = NpgsqlDataSource.Create(connectionString);
await using var session = dataSource.CreateConnection().CreateSession();
await session.ExecuteAsync("CREATE TEMP TABLE pedido (id bigint GENERATED ALWAYS AS IDENTITY, total numeric(12,2))");

const decimal total = 42.35m;
long id;
await using (var transaction = await session.BeginTransactionAsync())
{
    var insert = Sql.Interpolated($"INSERT INTO pedido (total) VALUES ({total}) RETURNING id");
    id = await session.QuerySingleAsync<long>(insert);
    await transaction.CommitAsync();
    if (session.Transaction != null)
        throw new InvalidOperationException("A sessão reteve a transação concluída.");
}

var excluidos = Array.Empty<long>();
var query = Sql.Interpolated($"SELECT id, total FROM pedido WHERE id = {id} AND id NOT IN {Sql.List(excluidos)}");
var pedido = await session.QuerySingleAsync<PedidoResumo>(query, new QueryOptions { StrictMapping = true });
if (pedido != new PedidoResumo(1, total))
    throw new InvalidOperationException("A projeção divergiu da linha inserida.");
Console.WriteLine($"PostgreSQL — pedido {pedido.Id}, total {pedido.Total:F2}");

var documento = JsonSerializer.SerializeToElement(new { codigo = 42 });
bool jsonb = await session.QuerySingleAsync<bool>(
    "SELECT pg_typeof(@documento)::text = 'jsonb' AND @documento ->> 'codigo' = '42'", new { documento });
if (!jsonb) throw new InvalidOperationException("O servidor recebeu tipo ou conteúdo de JSON inesperado.");
Console.WriteLine("Adaptador externo — parâmetro jsonb e transação concluída verificados.");
