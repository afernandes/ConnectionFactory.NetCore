# Adaptadores de provedor fora do núcleo

Um pacote externo pode referenciar o TramaSql e o driver ADO.NET, implementar apenas as capacidades que o driver exige e expor um método de criação de sessão. A aplicação escolhe o adaptador ao criar a sessão. As sessões que compartilham um tipo de conexão podem usar configurações diferentes.

```mermaid
flowchart LR
    A["Aplicação"] --> P["Pacote do adaptador"]
    P --> S["TramaSqlConnection com dialeto e SessionOptions"]
    S --> D["Marcadores e listas com ISqlDialect"]
    S --> T["Verificação com ITransactionStateInspector"]
    S --> F["Parâmetro nativo com IProviderParameterFactory"]
    F -->|parâmetro| C["DbCommand do driver"]
    F -->|null| B["Associação padrão e TypeConverters"]
    B --> C
```

## Contratos e critérios de aceite

- **Dialeto.** O adaptador passa seu `ISqlDialect` ao construtor ou a `FromTransaction`. O SQL bruto permanece sob controle da aplicação.
- **Transação.** `SessionOptions.TransactionStateInspector` substitui a verificação de atividade do provedor na sessão. A verificação também acontece ao associar uma transação externa. A conexão fornecida deve ser a mesma de `DbTransaction.Connection`. O descarte, commit e rollback de uma transação externa pertencem ao chamador.
- **Parâmetro.** `SessionOptions.ParameterFactory` recebe o comando, o nome final na coleção do driver, o valor de entrada original e a definição de `TramaSqlParameter` quando explícita. Para SQL NULL recebe `DBNull.Value`. Ela pode devolver um parâmetro novo com valor e tipo nativos ou devolver `null` para usar o caminho padrão, incluindo os conversores da sessão. O núcleo aplica nome, metadados explícitos e controle dos valores de saída, e insere o parâmetro no comando. `ConfigureCommand` recebe o comando já vinculado.
- **Validação.** Usar uma biblioteca externa consumindo o NuGet local, conferir o parâmetro nativo e o resultado da consulta, exercitar transações próprias e emprestadas e verificar isolamento entre sessões. Repetir os testes dos caminhos existentes de leitura, lote e saída.

## Exemplo com PostgreSQL

O projeto `PostgreSqlAdapter` compila em uma DLL separada. Ele associa `JsonElement` a `NpgsqlParameter` com `NpgsqlDbType.Jsonb`. Para os demais valores, devolve `null`. O inspetor usa a propriedade pública `IsolationLevel` do Npgsql, que verifica se a transação já terminou, inclusive no intervalo entre commit e descarte. O exemplo exercita essas duas capacidades em um servidor PostgreSQL. [Adaptador](../samples/PostgreSql/Adapter/PostgreSqlAdapter.cs) · [Fábrica de parâmetros](../samples/PostgreSql/Adapter/JsonbParameterFactory.cs) · [Inspetor](../samples/PostgreSql/Adapter/PostgreSqlTransactionStateInspector.cs) · [Implementação do Npgsql 10.0.4](https://github.com/npgsql/npgsql/blob/v10.0.4/src/Npgsql/NpgsqlTransaction.cs#L49-L55)

```csharp
using System.Text.Json;
using PostgreSqlSample.Adapter;

await using var session = dataSource.CreateConnection().CreateSession();
var documento = JsonSerializer.SerializeToElement(new { codigo = 42 });
var tipo = await session.QuerySingleAsync<string>(
    "SELECT pg_typeof(@documento)::text", new { documento });
// tipo == "jsonb"
```

Para uma transação aberta pelo chamador, use `TramaSqlConnection.FromTransaction(db, tx, PostgreSqlAdapter.Options)`. Um adaptador com dialeto próprio também pode passá-lo no argumento `dialect`. A mesma configuração pode ser reutilizada por várias sessões. Nesse caso, as implementações compartilhadas devem admitir chamadas concorrentes.

O exemplo gera o pacote `TramaSql.Samples.PostgreSqlAdapter` com `dotnet pack samples/PostgreSql/Adapter -c Release`. No teste de distribuição, `eng/Test-Package.ps1 -Provider PostgreSQL` compila esse pacote contra o NuGet local do núcleo. Em seguida, um aplicativo separado restaura os dois pacotes e verifica o tipo recebido pelo servidor. O driver Npgsql é uma dependência do adaptador.

A fábrica também atende parâmetros de DTOs, dicionários, interpolação, listas expandidas e cada item de `ExecuteMany`. Cabe à fábrica configurar o valor e o tipo específicos do driver. O núcleo aplica o nome definido pelo dialeto, a direção e a nulabilidade. Valores explícitos de `DbType`, tamanho, precisão e escala seguem as regras de `TramaSqlParameter` e têm precedência sobre os valores iniciais da fábrica. Saídas são copiadas para a definição original quando a operação termina ou quando o leitor é descartado.

Se a preparação falhar, os parâmetros de saída do comando que ainda não executou preservam seus valores originais. No lote, cada item concluído atualiza suas próprias saídas antes da preparação do seguinte.
