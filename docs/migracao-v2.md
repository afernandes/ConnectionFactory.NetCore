# Migração para TramaSql

## Adoção dos novos nomes

Use os pacotes `TramaSql` e `TramaSql.DependencyInjection` e atualize os imports para `TramaSql` e `TramaSql.DependencyInjection`. Recompile a aplicação e as extensões que referenciam a biblioteca, incluindo adaptadores próprios. Os assemblies e os tipos públicos têm novos nomes.

- Sessão e fábrica: `TramaSqlConnection`, `ITramaSqlConnection` e `ITramaSqlConnectionFactory`.
- Fachada de comandos: `TramaSqlCommand`, `TramaSqlCommandType` e `CreateTramaSqlCommand`.
- Parâmetros, transações e exceções: `TramaSqlParameter`, `TramaSqlTransaction` e `TramaSqlException`.
- Injeção de dependências: `AddTramaSql` e `AddKeyedTramaSql`.
- Diagnósticos: use a fonte `TramaSql` na configuração de observabilidade e atualize as supressões do analisador para `TRAMASQL0001` e `TRAMASQL0002`.

Os scripts de teste e benchmark usam variáveis com os prefixos `TRAMASQL_TEST_` e `TRAMASQL_BENCH_`. [Configuração de DI](injecao-de-dependencias.md) · [Publicação dos pacotes](publicacao-nuget.md)

## Da terceira para a quarta prévia

- **Sessão padrão.** Passe a conexão nativa para `new TramaSqlConnection(db)`. A sessão reconhece os drivers de Oracle, DuckDB, Firebird, SQL Server Compact, SQLite e SQL Server. PostgreSQL, MySQL e MariaDB passaram na matriz com o dialeto genérico. Um dialeto passado ao construtor continua tendo precedência na geração de SQL.
- **Oracle e DuckDB.** O Oracle recebe parâmetros por nome em cada comando criado pela biblioteca. O SQL interpolado usa `:p0` no Oracle e `$p0` no DuckDB. Na coleção do driver, o nome é `p0`. Ao fornecer SQL bruto, escreva os marcadores aceitos pelo banco.
- **Transações.** Ao omitir o isolamento em `BeginTransaction`, `BeginTransactionAsync`, `CreateTransaction` ou `CreateTransactionAsync`, o driver escolhe seu padrão. Se a aplicação depender de `ReadCommitted`, informe-o explicitamente em um banco que o suporte. O compilador C# incorpora valores de argumentos opcionais no consumidor. Recompile chamadas feitas contra a prévia 3 para adotar o novo padrão, em especial no DuckDB.
- **Dialetos próprios.** As implementações existentes de `ISqlDialect` recebem padrões para `GetParameterName` e `EmptySetSql`. Implemente o primeiro quando o nome na coleção ADO.NET diferir do marcador no SQL. Para listas vazias, o segundo aceita uma subconsulta entre parênteses que devolva zero linhas. O padrão preserva o parâmetro tipado da versão anterior.
- **SQL Server Compact.** A validação legada utilizou Windows x64, DLLs nativas do SQL CE 4.0 e `System.Security.Permissions` com o asset .NET Framework do driver. Consulte os requisitos do verificador antes de reproduzir esse cenário em .NET moderno. [Resultados por provedor](paridade-provedores.md)

## Da segunda para a terceira prévia

O PostgreSQL passa a ter testes de integração via Npgsql. Use uma coleção com o tipo da coluna em `Sql.List`, inclusive quando vazia. Descarte a transação ao fim de seu bloco `using` ou `await using`; a sessão fica disponível para o próximo comando. Para recuperar a chave da linha inserida, use `RETURNING` no próprio SQL. [Uso e validação do PostgreSQL](postgresql.md)

## Da primeira para a segunda prévia

- **SQL interpolado.** O pacote inclui o analisador C# `TRAMASQL0001`. O aviso identifica chamadas que entregam uma expressão interpolada diretamente a um parâmetro de SQL do tipo `string`. Para valores, use `session.Query<int>(Sql.Interpolated($"SELECT {id}"))`, `command.QueryFirstInterpolated<int>($"SELECT {id}")` ou parâmetros nomeados em `Sql.Text`. A sobrecarga original permanece disponível para consumidores já compilados. O analisador examina a expressão da chamada e não rastreia a origem de variáveis de texto.
- **Projeção de structs.** Em modo estrito, quando um struct precisa do construtor para preencher os membros e faltam argumentos obrigatórios, a leitura lança `TramaSqlException`, inclusive em uma consulta vazia. Structs com propriedades graváveis continuam aceitando inicialização por setters.
- **Leitores e descarte.** O adaptador legado revalida a projeção quando o chamador fornece uma sequência de leitores. Um comando descartado rejeita a leitura antes de abrir a conexão. Em uma sessão derivada, `DisposeAsyncCore()` trata os recursos assíncronos da subclasse. O caminho de `await using` chama esse método, depois o override existente de `Dispose(bool)` com `true` e por fim libera os recursos ADO.NET. Atribua cada recurso a um único ponto de limpeza. O descarte síncrono continua chamando `Dispose(bool)`.
- **Dialetos.** Um novo provedor pode implementar somente `ParameterPrefix` e `CreateParameterName` em `ISqlDialect`. Para anunciar recuperação de identidade, implemente também `IIdentityDialect`. Em subclasses de `GenericDialect`, sobrescreva o método público `GetLastIdentitySql()`. A chamada histórica continua atendendo os dialetos já compilados, inclusive os anteriores à nova interface.

## Atualizar um consumidor

1. Identifique o framework do consumidor. Os assets da prévia cobrem `net8.0`, `net9.0` e `net10.0`. A linha histórica em `netstandard2.0` atendia também outros runtimes. Mantenha o pacote histórico até a aplicação migrar para um dos frameworks compatíveis.
2. Construa sua `DbConnection` com a configuração da aplicação. `TramaSqlConnection.Configuration`, presente no assembly histórico, foi removida. O construtor com um `DbConnection` e a fábrica legada `CreateTransaction` continuam disponíveis. `TramaSqlTransaction` agora também oferece `Rollback`, `CommitAsync`, `RollbackAsync` e `DisposeAsync`, e `CreateTransactionAsync` cria a transação de forma assíncrona.
3. Troque `QueryFirst<T>` por `QueryFirstOrDefault<T>` nas leituras que admitem ausência. O mesmo vale para a variante assíncrona. O método legado `QueryForObject<T>` mantém o retorno padrão quando a consulta vem vazia.
4. Em cada projeção, valide nomes, tipos e nulos. Adote `StrictMapping` primeiro nas leituras em que um valor padrão pode esconder perda de dados. Para nomes diferentes, use um alias no SQL ou `[Column]` no DTO.
5. Para filtros dinâmicos, migre para `Sql.Interpolated` e `Sql.List`. Passe o token de cancelamento às operações assíncronas e ao consumo de cada conjunto de resultados.
6. Gere o pacote com `dotnet pack`. O script `eng/Test-Package.ps1` instala o pacote em uma aplicação fora da solução e executa o exemplo público.

## Comportamentos que exigem atenção

| Comportamento | Contrato desta versão |
| --- | --- |
| Resultado ausente | `First` e `Single` lançam exceção. Use as variantes `OrDefault` se isso fizer parte do fluxo. Listas tipadas e dinâmicas retornam coleção vazia. |
| Escalares | `Query<int>` lê a primeira coluna. Conversões numéricas respeitam os limites do destino. Na API compatível, um escalar SQL nulo devolve o padrão de `T`. Para distinguir nulo de zero, use um tipo anulável. |
| Conexão externa | Extensões sobre `DbConnection` preservam o estado original ao terminar. Construtores tradicionais de `TramaSqlConnection` assumem a propriedade da conexão. Use `leaveOpen` para recursos emprestados. |
| Transação | O escopo opera sobre uma única sessão. Uma segunda transação simultânea é rejeitada. Commit ou rollback libera o próximo comando da associação à transação concluída nos provedores testados. |
| Erros | Falhas de projeção levantam `TramaSqlException`. Cardinalidade usa `InvalidOperationException`. Erros do banco podem propagar a exceção original do provedor. Código legado que capturava apenas `TramaSqlException` deve revisar seus filtros. Cancelamento mantém `OperationCanceledException`. |
| Dialeto genérico | Ao solicitar SQL para identidade, use o dialeto concreto. SQL Server usa `SCOPE_IDENTITY()` no mesmo lote do INSERT. SQLite usa `last_insert_rowid()` na mesma conexão. |
| Leitor bruto e SQL legado | `ExecuteReader` exige manter o `TramaSqlCommand` vivo e descartar leitor e comando após o consumo. Use `Sql.Interpolated` para novos comandos com valores interpolados. A fachada histórica também oferece métodos com sufixo `Interpolated`. |

## Verificação de API

A referência histórica foi compilada do commit `63a2ead`. O pacote local `1.0.0` foi preservado antes da substituição do runtime e serviu como segunda referência. O comparador de assemblies avalia assinaturas e herança. Testes de comportamento complementam essa comparação. O construtor por nome e `CreateDataAdapter` estavam comentados no histórico. O guia lista a remoção efetiva de `Configuration` e a mudança de frameworks.

Com as referências do framework resolvidas, o APICompat 11.0.100 não encontrou quebras de assinatura entre o asset local anterior e o novo em .NET 8. Na comparação do assembly histórico com o novo, a única remoção reportada foi `TramaSqlConnection.Configuration.get`. A distribuição efetivamente usada por cada aplicação precisa ser identificada pelo consumidor.

O pacote foi instalado e executado em consumidores externos à solução nos runtimes .NET 8, 9, 10 e 11 no Windows. O consumidor .NET 10 também executou no Ubuntu. A suíte no Windows incluiu LocalDB; no Ubuntu a execução cobriu os contratos em SQLite.

Na segunda prévia, um consumidor compilado contra o assembly anterior executou com a nova DLL, incluindo seu dialeto personalizado, sem recompilação. O aviso C# `TRAMASQL0001` é verificado durante a compilação dos consumidores do pacote.

## Escopo por provedor

SQLite, SQL Server, PostgreSQL, DuckDB, Oracle, Firebird e SQL Server Compact têm testes de regressão no projeto. O verificador de consumidor publicado junto às evidências inclui também MySQL e MariaDB. Bulk exige uma carga de importação com volumes e semântica de transação definidos. CRUD por convenção depende de decisões sobre chaves e concorrência. Multi-mapping fica para um caso que precise montar dois objetos por linha. Trimming e NativeAOT exigem testes específicos de publicação e execução. A prévia usa reflexão e expressões para construir os planos. [Cobertura da prévia 4](paridade-provedores.md)

As medições e a escolha do motor estão no relatório. [Desempenho e escolha do materializador](desempenho.md)
