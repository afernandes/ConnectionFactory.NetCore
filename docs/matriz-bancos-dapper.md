# Compatibilidade por banco de dados

Na **2.0.0-preview.4**, a sessão padrão passou nas 100 verificações desta matriz. O Dapper 2.1.79 passou em 94. O histórico abaixo documenta a prévia 3, inclusive os ajustes que motivaram as correções. [Matriz da prévia 4](paridade-provedores.md)

Validação de 1º de dezembro de 2026 com os pacotes NuGet **ConnectionFactory.NetCore 2.0.0-preview.3** e **Dapper 2.1.79**, em consumidores externos à solução. Cada par usou o mesmo driver, a mesma versão do banco e o mesmo processo de preparação dos dados. O ensaio principal executou em .NET 10 x64 no Windows.

## Resultados em bancos reais

Cada número representa casos aprovados de um total de dez. **Padrão** usa `new CfConnection(db)`. A coluna final descreve o que foi possível obter configurando o consumidor ou escrevendo o SQL do caso especial. Os bancos em memória também executaram seus motores reais.

| Banco e versão | Driver ADO.NET | Dapper | ConnectionFactory padrão | Resultado adicional verificado |
| --- | --- | ---: | ---: | --- |
| SQL Server LocalDB 17.0.4025 | Microsoft.Data.SqlClient 7.1.0 | 10/10 | 10/10 | Inclui chave com `OUTPUT INSERTED.id`. |
| PostgreSQL 17.2 | Npgsql 10.0.4 | 10/10 | 10/10 | O Dapper recebeu um array para `ANY`/`ALL`; o ConnectionFactory usou `Sql.List`. |
| SQLite 3.53.4 | Microsoft.Data.Sqlite.Core 10.0.14 | 10/10 | 10/10 | Banco em memória e chave com `RETURNING`. |
| MySQL 8.4.3 | MySqlConnector 2.6.2 | 10/10 | 10/10 | Inclui `LAST_INSERT_ID()` na mesma conexão. |
| MariaDB 11.4.14 | MySqlConnector 2.6.2 | 10/10 | 10/10 | Instância própria de MariaDB, independente do MySQL. |
| Oracle Database Free 23.26.4 | Oracle.ManagedDataAccess.Core 23.26.0 | 10/10 | 4/10 | **10/10** com dialeto `:` e `BindByName = true`. |
| Oracle XE 21.3 | Oracle.ManagedDataAccess.Core 23.26.0 | 8/10 | 4/10 | Com dialeto e binding por nome, **8/10**. Os dois chegaram a **10/10** com SQL explícito para o conjunto vazio. |
| Firebird 5.0.4 | FirebirdSql.Data.FirebirdClient 10.3.4 | 8/10 | 8/10 | **10/10** nos dois com SQL explícito para o conjunto vazio. |
| DuckDB 1.5.2 | DuckDB.NET.Data.Full 1.5.2 | 10/10 | 3/10 | **9/10** no ConnectionFactory com parâmetros ajustados. Persistiu a falha de transações consecutivas. |
| SQL Server Compact 4.0.8876.1 | Microsoft.SqlServer.Compact 4.0.8876.1 | 8/10 | 7/10 | Com SQL explícito para o conjunto vazio, **10/10** no Dapper e **9/10** no ConnectionFactory. Ensaio de compatibilidade legado. |

## O que os dez casos medem

1. Consulta escalar a uma tabela com dados conhecidos.
2. Projeção para um objeto com duas propriedades, verificando ambas. O ConnectionFactory usa `StrictMapping = true`.
3. Dois parâmetros nomeados. O código fornece `a=2, b=7` e o SQL calcula `b * 10 + a`. O único resultado correto é 72.
4. Comparação com um texto acentuado que contém apóstrofo. O Dapper recebe SQL parametrizado. O ConnectionFactory gera o parâmetro com `Sql.Interpolated`.
5. `IN` com lista preenchida.
6. `NOT IN` com lista preenchida.
7. `IN` com lista vazia.
8. `NOT IN` com lista vazia.
9. Inserção com retorno da chave. A verificação relê o identificador da linha inserida. No Oracle, a saída de `RETURNING id INTO :ret` passa por um parâmetro de saída.
10. Rollback e commit em duas transações consecutivas na mesma sessão. Após cada descarte, o teste consulta a tabela e verifica as linhas persistidas.

Foram 200 verificações na comparação principal. Os perfis adicionais repetiram os mesmos casos. A medição é funcional. Desempenho, cancelamento, LOBs, cursores de saída, bulk, failover e deploys gerenciados exigem evidência própria. SQLite, SQL Server e PostgreSQL também contam com a suíte permanente do repositório. [Validação anterior do PostgreSQL](postgresql.md)

## Oracle

O problema de maior impacto ocorreu com SQL bruto que já usava `:a` e `:b`. Com o padrão do ODP.NET, o ConnectionFactory recebeu **27** de uma consulta que deveria devolver **72**. Ajustar apenas o prefixo corrigiu o SQL interpolado, mas a troca de valores continuou. O Dapper identifica a propriedade `BindByName` no comando e a habilita. No ConnectionFactory, a configuração abaixo passou no teste das duas versões. [Inicialização do comando no Dapper 2.1.79](https://github.com/DapperLib/Dapper/blob/72a54c475f75e18cb93cba0809d00a5e6e49efd9/Dapper/CommandDefinition.cs#L155-L175) · [Binding do ODP.NET](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/ConnectionBindByName.html)

```csharp
public sealed class OracleDialect : GenericDialect
{
    public override string ParameterPrefix => ":";
}
```

```csharp
var db = new OracleConnection(connectionString) { BindByName = true };
await using var session = new CfConnection(db, new OracleDialect());
```

No XE 21.3, a subconsulta que os dois micro-ORMs geram para uma lista vazia falhou com `ORA-00923`. No Free 23.26.4, a mesma operação passou com o binding configurado. A alternativa testada no 21.3 foi fornecer `(SELECT id FROM pedido WHERE 1=0)` para `IN` e `NOT IN`. O nome da tabela e o da coluna são identificadores fixos do SQL da aplicação. Oracle 19c ficou fora da execução.

## Firebird, DuckDB e SQL Server Compact

- **Firebird.** A subconsulta gerada pelas duas bibliotecas para listas vazias falhou com SQLCODE `-104` no token `WHERE`. A subconsulta explícita com uma tabela e uma coluna do mesmo tipo passou nos dois operadores.
- **DuckDB.** O SQL usa `$p0`, enquanto o parâmetro precisa chegar ao driver com o nome `p0`. Um dialeto do consumidor que deixa `ParameterPrefix` vazio e retorna `"$" + name` em `CreateParameterName` resolveu o binding. O driver rejeitou o padrão `ReadCommitted` usado por `CfConnection.BeginTransactionAsync()`. Com `IsolationLevel.Unspecified`, o rollback funcionou, mas o ConnectionFactory ainda considerou a transação ativa ao iniciar a seguinte.
- **SQL Server Compact.** O pacote oficial do provedor tem como alvo .NET Framework 4.0. O Dapper também passou em uma escrita e leitura parametrizadas em .NET Framework 4.8. Para comparar os dois em .NET 10 no Windows x64, foi preciso copiar os binários nativos e acrescentar `System.Security.Permissions` 10.0.0. Os dois rejeitaram o parâmetro na subconsulta vazia. Com SQL explícito, o ConnectionFactory ainda falhou ao acessar a transação encerrada. O suporte estendido da Microsoft ao SQL CE terminou em 2021. [Pacote do provedor](https://www.nuget.org/packages/Microsoft.SqlServer.Compact/4.0.8876.1) · [Ciclo de vida na Microsoft](https://learn.microsoft.com/en-us/lifecycle/products/microsoft-sql-server-compact-40)

## O que o Dapper declara e o que ficou sem execução

O README do Dapper cita SQLite, SQL CE, Firebird, Oracle, MariaDB, MySQL, PostgreSQL e SQL Server. A tag avaliada também traz testes específicos de DuckDB e Snowflake. No workflow da tag há serviços de MySQL, PostgreSQL e SQL Server. A presença de testes tem alcances distintos: o caso específico de Firebird está marcado para pular e os testes de Snowflake dependem de uma conexão externa. [README da versão avaliada](https://github.com/DapperLib/Dapper/blob/2.1.79/Readme.md#will-dapper-work-with-my-db-provider) · [Testes por provedor](https://github.com/DapperLib/Dapper/tree/2.1.79/tests/Dapper.Tests/Providers) · [Workflow da tag](https://github.com/DapperLib/Dapper/blob/2.1.79/.github/workflows/main.yml)

Snowflake, IBM Db2, SAP HANA e as ofertas gerenciadas Azure SQL, Amazon Aurora e Google Cloud SQL ficaram **sem validação de execução** nesta matriz. Para esses produtos, a existência de um driver ADO.NET ou a compatibilidade de protocolo por si só deixa em aberto autenticação, parâmetros e transações no serviço real.
