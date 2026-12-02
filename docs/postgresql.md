# Suporte ao PostgreSQL

## Usar no projeto

Referencie `ConnectionFactory.NetCore` a partir da versão `2.0.0-preview.3` e instale `Npgsql` na aplicação. Reutilize um `NpgsqlDataSource` por configuração de banco. Crie uma sessão para cada unidade de trabalho. O dialeto padrão da biblioteca aceita os parâmetros nomeados do Npgsql. [Conexões no Npgsql](https://www.npgsql.org/doc/basic-usage.html)

```csharp
await using var session = new CfConnection(dataSource.CreateConnection());
var insert = Sql.Interpolated($"INSERT INTO pedido (total) VALUES ({total}) RETURNING id");
var id = await session.QuerySingleAsync<long>(insert, cancellationToken: cancellationToken);
```

Em `Sql.List`, preserve o tipo da coleção. Por exemplo, passe `Array.Empty<int>()` para uma coluna `integer` ou `Array.Empty<Guid>()` para uma coluna `uuid`. Se a aplicação recebe uma lista sem tipo ou de `object`, converta-a para o tipo da coluna antes de compor o filtro. Assim `IN` devolve falso e `NOT IN` devolve verdadeiro para uma lista vazia, inclusive quando a coluna contém `NULL`.

Para gravar um instante em `timestamptz`, passe um `DateTimeOffset` com deslocamento zero. Para valores monetários em `numeric`, use `decimal`. Parâmetros enum chegam ao Npgsql como o enum CLR: registre o tipo com `NpgsqlDataSourceBuilder.MapEnum<T>()` para colunas enum nativas, ou um conversor em `SessionOptions.Converters` para gravar o valor inteiro. Encerre o bloco da transação após commit ou rollback. Uma sessão que recebe uma conexão já aberta com `leaveOpen: true` devolve ao chamador a conexão aberta. [Tipos no Npgsql](https://www.npgsql.org/doc/types/basic.html)

## Reproduzir a validação

Configure `CF_TEST_POSTGRESQL` com uma conexão a um banco de teste em que o usuário possa criar tabelas temporárias. A suíte de cancelamento observa apenas a consulta de outra sessão do mesmo usuário. Sem um banco próprio, defina `CF_TEST_TESTCONTAINERS=true` com o Docker em execução: a suíte sobe um contêiner `postgres:18-alpine` descartável via Testcontainers e o remove ao final. `CF_TEST_POSTGRESQL` tem precedência quando as duas variáveis estão definidas. Na raiz do repositório, execute:

```powershell
dotnet test tests/ConnectionFactory.Tests -c Release --filter "Provider=PostgreSQL"
dotnet run --project samples/PostgreSql -c Release
dotnet pack src/ConnectionFactory -c Release -o artifacts/package
./eng/Test-Package.ps1 -PackageDirectory artifacts/package -Provider PostgreSQL
```

O exemplo insere um pedido em uma tabela temporária, recupera a identidade, confirma a transação e lê o valor em modo estrito com um filtro vazio. O último comando executa esse consumidor fora da solução, instalando o pacote a partir do feed local.

## Evidência da terceira prévia

| Ambiente | Resultado |
| --- | --- |
| Windows, PostgreSQL 18.6 e Npgsql 10.0.4 | Os sete contratos PostgreSQL passaram. A suíte completa com SQLite e SQL Server LocalDB passou nos 62 testes. |
| Ubuntu 24.04 (WSL), PostgreSQL 16.15 e Npgsql 10.0.4 | Os 57 testes de SQLite e PostgreSQL passaram, além do exemplo que usa uma tabela temporária. |
| Consumidores isolados do NuGet no Windows | Instalação e execução do exemplo com Npgsql 10.0.4 em .NET 8, 9, 10 e 11. Os sete contratos PostgreSQL também passaram contra o pacote instalado com Npgsql 11.0.0 em .NET 10. |

A suíte prova o cancelamento em andamento observando o comando em `pg_stat_activity`. Após o cancelamento, confere o mesmo `pg_backend_pid()` em uma nova consulta. A integração contínua está configurada para testar as duas versões do driver. Para repetir a suíte com a versão 11, acrescente `-p:NpgsqlVersion=11.0.0` ao comando `dotnet test`.

## Plano de implementação e aceite

O consumidor de referência usa o pacote ConnectionFactory.NetCore, o driver Npgsql e um servidor PostgreSQL 18. A aplicação obtém uma conexão do `NpgsqlDataSource` e a entrega a `CfConnection`. Esse contrato mantém a escolha da versão do driver com a aplicação. [Conexões no Npgsql](https://www.npgsql.org/doc/basic-usage.html)

```mermaid
flowchart LR
    A[Consumidor do pacote] --> B[NpgsqlDataSource]
    B --> C[CfConnection]
    C --> D[Composição e parâmetros]
    D --> E[PostgreSQL 18]
    E --> F[Leitor e projeção]
    F --> A
```

| Contexto | Implementação prevista | Critério de aceite |
| --- | --- | --- |
| Conexão e comandos | Exercitar abertura, conexão emprestada, parâmetros nomeados e interpolados, listas preenchidas e vazias | Conferir os valores devolvidos, inclusive as duas condições `IN` e `NOT IN` sobre chaves inteiras |
| Projeções e tipos | Exercitar os modos compatível e estrito com inteiros, `uuid`, `numeric`, texto, nulos e instante UTC | Verificar os valores e a precisão e exigir erro de mapeamento para uma projeção estrita incompleta |
| Escrita e transações | Inserir com `RETURNING` e validar commit e rollback na mesma sessão | Recuperar a chave da linha inserida e conferir as linhas efetivamente persistidas após cada operação |
| Ciclo de vida | Exercitar múltiplos resultados, interrupção de streaming e cancelamento em andamento | Conseguir executar a próxima consulta na mesma sessão após liberar o leitor ou cancelar o comando |
| Integração contínua e consumo | Executar a suíte contra PostgreSQL real no CI e instalar o pacote em um consumidor externo | Validar os contratos do PostgreSQL, executar as suítes de SQLite e SQL Server e registrar as versões efetivamente testadas |

Para a chave gerada, o consumidor usa `INSERT ... RETURNING id`; o nome da coluna vem do esquema da aplicação. A expressão devolve o valor da própria linha. [Cláusula RETURNING no PostgreSQL](https://www.postgresql.org/docs/18/dml-returning.html)

Os testes usam tabelas temporárias de sessão e configuração por `CF_TEST_POSTGRESQL`. A validação local usa uma instância descartável. O fluxo de integração contínua inicia PostgreSQL 18 no Linux e executa tanto a suíte quanto o consumidor do pacote.

## Diagnóstico da versão 2.0.0-preview.2

Um consumidor .NET 10 externo à solução instalou o pacote do feed local e usou Npgsql 10.0.3 contra uma instância isolada do PostgreSQL 18.6. A instância foi encerrada ao fim da execução.

| Operação | Resultado observado |
| --- | --- |
| Inserir um nome com apóstrofo e um valor `numeric(12,2)` via `Sql.Interpolated`, obter a chave com `RETURNING id` e ler um record em modo estrito | A chave, o texto e o valor decimal corresponderam aos dados inseridos. |
| Filtrar chave inteira com `Sql.List` e dois valores | A consulta devolveu a linha esperada. |
| Aplicar o mesmo filtro com `Array.Empty<int>()` | PostgreSQL devolveu SQLSTATE `42883`. A subconsulta vazia emitida pelo binder tem tipo `text`, incompatível com a chave `integer`. |
| Executar outra consulta após `RollbackAsync` e o descarte da transação | `CfConnection.Transaction` acessou `NpgsqlTransaction.Connection` já descartada e lançou `ObjectDisposedException` antes de enviar a consulta ao banco. |

Esses dois últimos casos orientam as primeiras correções e seus testes de regressão.
