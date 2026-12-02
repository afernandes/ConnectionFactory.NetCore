using TramaSql;
using Dapper;
using Microsoft.Data.Sqlite;
using TramaSqlDemo;

using var db = new SqliteConnection("Data Source=:memory:");
db.Open();
db.Execute("CREATE TABLE Pedido (Id INTEGER PRIMARY KEY, Nome TEXT NOT NULL)");
var dados = new { Id = 7L, Nome = "Ana" };
db.Execute("INSERT INTO Pedido (Id, Nome) VALUES (@Id, @Nome)", dados);

using var sessao = new TramaSqlConnection(db, dialect: null, leaveOpen: true);
var estrito = new QueryOptions { StrictMapping = true };
var parametros = new { dados.Id };
const string parcial = "SELECT Id FROM Pedido WHERE Id = @Id";

var dapper = db.QuerySingle<Pedido>(parcial, parametros);
var compativel = sessao.QuerySingle<Pedido>(Sql.Text(parcial, parametros));
if (dapper.Id != dados.Id || compativel.Id != dados.Id ||
    dapper.Nome != string.Empty || compativel.Nome != string.Empty)
    throw new InvalidOperationException("Resultado inesperado para a projeção parcial.");

Console.WriteLine($"Dapper padrão e modo compatível: Id = {dados.Id}, Nome = \"\".");
try
{
    sessao.QuerySingle<Pedido>(Sql.Text(parcial, parametros), estrito);
    throw new InvalidOperationException("A projeção parcial deveria falhar no modo estrito.");
}
catch (TramaSqlException erro) when (erro.Message.Contains("Missing column 'Nome'", StringComparison.Ordinal))
{
    Console.WriteLine(erro.Message);
}

const string completa = "SELECT Id, Nome FROM Pedido WHERE Id = @Id";
var valido = sessao.QuerySingle<Pedido>(Sql.Text(completa, parametros), estrito);
if (valido.Id != dados.Id || valido.Nome != dados.Nome)
    throw new InvalidOperationException("Resultado inesperado para a projeção completa.");

Console.WriteLine($"Projeção completa: Id = {valido.Id}, Nome = {valido.Nome}.");
