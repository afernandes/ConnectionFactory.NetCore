# Injeção de dependências e propriedade da sessão

## Desenho e critérios de aceite

| Contexto | Decisão | Verificação |
| --- | --- | --- |
| Registro no host | Oferecer `AddConnectionFactory` num pacote opcional para o contêiner do .NET. O aplicativo fornece uma função que cria uma nova `DbConnection`. | Duas resoluções no mesmo escopo compartilham a sessão. Escopos diferentes recebem conexões distintas. |
| Sessões independentes | Oferecer uma fábrica tipada com vida por escopo. Cada chamada transfere a propriedade da sessão ao chamador. | Encerrar uma sessão independente libera sua conexão uma vez e permite continuar usando as outras. |
| Configuração | Resolver dialeto, opções por escopo e logger durante a composição da sessão. | Consultas respeitam o mapeamento estrito e enviam eventos ao logger configurado pelo host. |
| Substituição | `ICfConnection` expõe consultas, comandos, lotes, streaming e início de transações. Uma sessão que também implemente `IMultipleResultSession` oferece múltiplos conjuntos pela mesma instância. | Um consumidor pode trocar a sessão. A leitura usa a transação da sessão e respeita o cancelamento. |

```mermaid
flowchart LR
    H[Host] -->|AddConnectionFactory| E[Escopo]
    E -->|injeta sessão compartilhada| R[Repositório]
    E --> F[Fábrica de sessões]
    F -->|cria sob demanda| S[Sessão independente]
    R --> C1[Conexão da sessão compartilhada]
    S --> C2[Conexão da sessão independente]
```

O escopo descarta a sessão que ele fornece aos repositórios. Quem chama a fábrica descarta o resultado com `using` ou `await using` antes do fim do escopo. Cada sessão descarta sua própria conexão. A função de criação deve devolver uma conexão nova a cada chamada. Para um provedor com pool, a função pode chamar `CreateConnection()` no data source compartilhado. Uma transação e seus comandos usam a mesma sessão. Operações paralelas independentes usam sessões distintas.

## Registro e consumo

Instale `ConnectionFactory.NetCore.DependencyInjection` e o driver do banco. O exemplo usa `Microsoft.Data.Sqlite` em um host .NET.

```csharp
using ConnectionFactory;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

var connectionString = builder.Configuration.GetConnectionString("Pedidos")
    ?? throw new InvalidOperationException("Conexão 'Pedidos' ausente.");

builder.Services.AddConnectionFactory(
    _ => new SqliteConnection(connectionString),
    _ => new SessionOptions { StrictMapping = true });
```

```csharp
public sealed class ConsultaDePedidos(ICfConnection session)
{
    public Task<long> ContarAsync(CancellationToken cancellationToken) =>
        session.QuerySingleAsync<long>(
            Sql.Text("SELECT COUNT(*) FROM pedidos"),
            cancellationToken: cancellationToken);
}
```

O registro padrão expõe `ICfConnection` e `ICfConnectionFactory` como serviços por escopo. As opções são obtidas uma vez por escopo, a partir do argumento de configuração ou de um serviço `SessionOptions`. A fábrica usa o `ISqlDialect` registrado ou a detecção do provedor. O logger definido em `SessionOptions.Logger` tem precedência sobre `ILogger<CfConnection>` do host.

Para usar um data source já registrado, forneça `sp => sp.GetRequiredService<DbDataSource>().CreateConnection()` com o namespace `System.Data.Common`. Registrar uma conexão aberta no contêiner e devolvê-la nessa função dá a dois componentes a responsabilidade pelo descarte.

## Substituição e sessões independentes

O primeiro registro padrão prevalece quando a aplicação chama `AddConnectionFactory` mais de uma vez. Para trocar as duas formas de obter sessões, registre uma implementação de `ICfConnectionFactory` antes de chamar a extensão. A sessão injetada também será criada por essa fábrica. A substituição por chave segue a mesma regra com `AddKeyedScoped<ICfConnectionFactory>(chave, ...)`.

Use `services.AddScoped<ICfConnection, MinhaSessao>()` antes de `AddConnectionFactory` para escolher a implementação que os repositórios recebem. O registro usa `TryAddScoped`. Para que a substituição também se aplique às sessões criadas explicitamente, registre sua implementação de `ICfConnectionFactory`. Cada chamada a `CreateSession()` deve produzir uma sessão independente que seu chamador possa descartar.

Para executar trabalho concorrente, cada operação cria e descarta a própria sessão. Uma implementação de logger, conversor ou outra extensão compartilhada pelas sessões daquele escopo precisa suportar o uso concorrente.

```csharp
await using var session = factory.CreateSession();
var total = await session.QuerySingleAsync<long>(
    Sql.Text("SELECT COUNT(*) FROM pedidos"),
    cancellationToken: cancellationToken);
```

## Vários bancos no mesmo host

Registre uma chave por banco. Cada chave seleciona sua própria fábrica de conexões, sessão por escopo, opções e dialeto. O primeiro registro para cada chave prevalece. As opções e o dialeto da chave podem ser registrados com `AddKeyedScoped`. O logger do host continua disponível para todas as sessões. A ausência de um dialeto para a chave ativa a detecção pelo driver.

```csharp
builder.Services.AddKeyedConnectionFactory("vendas",
    sp => sp.GetRequiredService<NpgsqlDataSource>().CreateConnection(),
    _ => new SessionOptions { StrictMapping = true });
builder.Services.AddKeyedConnectionFactory("arquivo",
    _ => new SqliteConnection(arquivoConnectionString));
```

O exemplo usa um `NpgsqlDataSource` já registrado no host e uma string de conexão SQLite. Injete `[FromKeyedServices("vendas")] ICfConnection` para compartilhar a transação da sessão de vendas ou `[FromKeyedServices("arquivo")] ICfConnectionFactory` para criar uma sessão independente no arquivo. As transações são locais a cada conexão.

## Leituras com múltiplos conjuntos

```csharp
await using var resultados = await session.QueryMultipleAsync(
    Sql.Text("SELECT id FROM pedidos WHERE id = @Id; SELECT id FROM itens WHERE pedido_id = @Id",
        new { Id = pedidoId }),
    cancellationToken: cancellationToken);
var id = await resultados.ReadSingleAsync<long>(cancellationToken);
var itens = await resultados.ReadAsync<long>(cancellationToken);
```

O método de extensão sobre `ICfConnection` verifica a capacidade `IMultipleResultSession` da própria sessão. Um substituto pode implementar a capacidade para fornecer outro `IQueryResults`. Uma sessão sem a capacidade lança `NotSupportedException` ao solicitar a operação. O consumidor descarta o leitor e lê um conjunto por vez. O encerramento antecipado do streaming de um conjunto avança para o próximo. Cancelamento ou falha de leitura encerram o leitor da implementação padrão.

## Execução ADO.NET fora da sessão

```csharp
await using var command = connection.CreateCommand();
command.Transaction = transaction;
var binding = Sql.Interpolated($"SELECT id FROM pedidos WHERE id IN {Sql.List(ids)}")
    .BindTo(command, options: sessionOptions);
await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
{
    while (await reader.ReadAsync(cancellationToken))
        pedidos.Add(reader.GetInt64(0));
}
binding.CopyOutputValues();
```

O chamador abre a conexão, fornece um comando com coleção de parâmetros vazia, define a transação e o timeout e descarta o comando. `BindTo` aplica o tipo do comando, o dialeto, os conversores e a fábrica de parâmetros da sessão. Em caso de falha de preparação, descarte o comando, pois o driver ou um callback pode ter alterado seu estado. Copie parâmetros de saída após executar com sucesso e encerrar o leitor, enquanto o comando está disponível. O método de cópia pode ser chamado novamente com segurança.
