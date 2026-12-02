# Evolução do ConnectionFactory após os benchmarks de leitura

Revisão de 1º de dezembro de 2026. A prioridade é tornar a escrita previsível para quem usa a API e permitir que o micro-ORM participe de uma transação já aberta pela aplicação. Em desempenho, há uma alocação reproduzível na consulta ao cache e uma oportunidade de reduzir o trabalho de associar parâmetros a cada comando.

## Implementação

As cinco frentes foram implementadas. A API pública inclui `ExecuteMany`, `FromTransaction`, configurações da sessão, conversores por tipo e leitura individual ou em streaming por conjunto. O diagnóstico `CF0002` acompanha o pacote NuGet. A validação compara as DLLs anterior e final e mede os caminhos novos em SQLite e SQL Server. As reproduções abaixo descrevem o ponto de partida da revisão. [Exemplos de uso](../README.md#escrita-de-vários-registros) · [Resultados e condições dos ensaios](evolucao-sessao-medicoes.md)

## Comportamento reproduzido

Os ensaios funcionais usaram a biblioteca do checkout em Release com .NET 10, Dapper 2.1.79, Microsoft.Data.Sqlite.Core 10.0.14 em memória e Microsoft.Data.SqlClient 7.1.0 em SQL Server LocalDB. As tabelas continham uma coluna inteira `n` com valor padrão 9. Cada caso começou com a tabela vazia. A contagem foi feita com um segundo comando na mesma conexão.

| Chamada com dois itens, de valores 11 e 22 | ConnectionFactory no SQLite e no SQL Server | Dapper nos mesmos bancos |
| --- | --- | --- |
| `Execute("INSERT INTO t(n) VALUES (@n)", itens)` | O banco informa que falta `@n`. A tabela fica vazia. | Retorna 2 e grava duas linhas. |
| `Execute("INSERT INTO t DEFAULT VALUES", itens)` | Retorna 1 e grava uma linha. | Retorna 2 e grava duas linhas. |

No exemplo, `itens` é uma `List<T>` de objetos anônimos com a propriedade `n`. O overload aceita `object`. O binder inspeciona as propriedades da própria lista e `Execute` envia um único comando. A diferença pode passar despercebida quando o SQL é válido sem parâmetros. O próprio preparo de dados do benchmark usa a execução repetida do Dapper. [Binder de parâmetros](../src/ConnectionFactory/Parameters/ParameterBinder.cs) · [Execução pública](../src/ConnectionFactory/Execution/CfConnection.Queries.cs) · [Preparo do benchmark](../tests/ConnectionFactory.PerformanceTests/QueryBenchmarks.cs) · [Contrato do Dapper para execução repetida](https://github.com/DapperLib/Dapper/blob/2.1.79/Readme.md#execute-a-command-multiple-times)

Outros casos verificados nesta revisão:

| Cenário | Resultado observado |
| --- | --- |
| SQLite, `QuerySingle<long>("SELECT @codigo", new CfParameter("codigo", 42))` | O provedor aponta que falta `@codigo`. A mesma chamada com um array contendo o parâmetro retorna 42. |
| SQL Server, `SELECT 1` via `CfConnection` sobre uma conexão com transação local aberta pelo chamador | O SqlClient rejeita o comando porque sua propriedade `Transaction` está vazia. Na mesma conexão, o Dapper aceita a transação explícita e retorna 1. |
| SQLite, `StreamAsync<long>(Sql.Text("SELECT 1"))` com um `ActivityListener` | A consulta entrega a linha e publica a operação com o nome padrão `QueryMultiple`. |
| .NET 10, consulta ao último plano estrito já aquecido | Três séries de 100.000 chamadas a `RowMapper<long>.For` alocaram 3.200.000 B cada, ou **32 B por busca**. |

O ensaio de alocação usou um `DataTableReader` de uma coluna `long`, um delegado criado uma vez antes da medição, 100.000 chamadas de aquecimento e a diferença de `GC.GetAllocatedBytesForCurrentThread()` antes e depois de cada série. O custo é por busca de plano. Na leitura de uma lista a busca ocorre uma vez por conjunto, antes de percorrer as linhas. O ensaio não mede a latência do banco. [Cache](../src/ConnectionFactory/Mapping/RowMapper.cs) · [Leitura de linhas](../src/ConnectionFactory/Execution/RowReader.cs)

## Melhorias em ordem de entrega

O fluxo aprovado mantém a conexão, a transação e as extensões no escopo da sessão. O comando pertence à operação e cada conjunto valida seu próprio esquema.

```mermaid
flowchart LR
    A["Aplicação"] --> S["Sessão e opções"]
    T["Transação do chamador"] --> S
    S --> C["Comando do provedor"]
    P["DTO ou parâmetros explícitos"] --> B["Associação de parâmetros"]
    B --> C
    C --> W["Escrita por item"]
    C --> R["Leitor e conjuntos sequenciais"]
    R --> M["Plano validado para o esquema"]
    H["Conversores da sessão"] --> B
    H --> M
```

### 1. Tornar explícita a cardinalidade das escritas

Oferecer `ExecuteMany` e `ExecuteManyAsync` com um conjunto de parâmetros por item. No caminho portátil, reutilizar o comando quando o texto e o formato dos parâmetros permitirem. Para o overload atual, acrescentar um diagnóstico que identifique uma coleção de registros passada como um único objeto e indique a API correta. Preservar dicionários e coleções de `CfParameter`, que representam os parâmetros de um só comando. Aceitar também um `CfParameter` avulso. O analisador Roslyn distribuído com o pacote já oferece um ponto para orientar a migração em tempo de compilação. [Binder](../src/ConnectionFactory/Parameters/ParameterBinder.cs) · [Analisador existente](../src/ConnectionFactory.Analyzers/InterpolatedSqlAnalyzer.cs)

**Aceite.** Verificar 0, 1 e 1.000 itens, enumeração única da entrada, valores persistidos, contagem de linhas e cancelamento ou falha no meio da sequência. Com transação explícita, o chamador deve conseguir reverter o lote inteiro. Documentar o efeito de falhas sem transação e o significado do retorno para comandos cujo provedor informa `-1`. Medir operações por segundo em SQLite e SQL Server com a mesma transação usada pelo Dapper. Investigar `DbBatch` separadamente em provedores que o anunciam, medindo idas ao servidor. [Capacidade de batch no ADO.NET](https://learn.microsoft.com/en-us/dotnet/api/system.data.common.dbconnection.cancreatebatch?view=net-10.0)

### 2. Participar de transações criadas pelo chamador

Adicionar uma forma explícita de associar uma `DbTransaction` existente à sessão. Isso permite combinar comandos ADO.NET, EF Core e ConnectionFactory na mesma unidade de trabalho. Hoje `leaveOpen` controla a conexão e `BeginTransaction` registra somente a transação criada pela sessão. A API proposta deve validar que a conexão é a mesma e manter commit, rollback e descarte da transação externa sob responsabilidade de seu criador. [Sessão e ciclo de vida](../src/ConnectionFactory/Connections/CfConnection.cs) · [Associação ao comando](../src/ConnectionFactory/Execution/CommandLease.cs)

**Aceite.** Iniciar a transação em ADO.NET, escrever pelos dois caminhos, descartar a sessão e fazer rollback no chamador. Conferir zero linhas em uma consulta subsequente. Repetir com commit, transação encerrada e tentativa de usar transação de outra conexão.

### 3. Reduzir alocações na leitura e no preparo de parâmetros

- **Cache de projeção.** A busca secundária usa um predicado que captura o leitor e o modo. Experimentar retirar essa captura e repetir o ensaio dos 32 B. A decisão de reutilizar um plano deve continuar levando em conta a ordem, os nomes, os tipos, o modo e, no estrito, o tipo concreto do leitor. Avaliar contenção separadamente com 1, 8, 32 e 33 projeções do mesmo DTO e conexões independentes. O limite atual é de 32 planos por tipo. [Busca no cache](../src/ConnectionFactory/Mapping/RowMapper.cs) · [Condições de reutilização](../src/ConnectionFactory/Mapping/ProjectionPlan.cs)
- **Parâmetros de entrada.** O cache guarda os `PropertyInfo`, mas cada execução ainda chama `GetValue` e cria um `CfParameter` intermediário por propriedade do DTO. Comparar acessores reutilizáveis e associação direta ao comando para entradas simples. Manter a semântica de `DBNull`, nomes do dialeto, tipo explícito, tamanho, precisão, escala e cópia dos parâmetros de saída. Usar 0, 1, 8 e 32 parâmetros para comparar o primeiro uso, o caminho aquecido e as alocações. A economia total depende do provedor e ainda precisa ser medida. [Associação por reflexão](../src/ConnectionFactory/Parameters/ParameterBinder.cs) · [Criação do parâmetro do provedor](../src/ConnectionFactory/Parameters/CfParameter.cs)

**Aceite.** No ensaio isolado, buscar zero bytes adicionais ao reutilizar o último plano. Na API pública, conferir resultados, tempo e bytes por operação, inclusive para consultas vazias, esquemas reordenados e campos obrigatórios ausentes. Medir a primeira consulta em processos novos, pois a compilação antecipada de acessores pode trocar economia no uso repetido por custo na inicialização.

### 4. Tornar o modo estrito e a leitura assíncrona mais fáceis de usar

Permitir configurar o mapeamento estrito como padrão da sessão e substituí-lo por chamada. Hoje o padrão está em `QueryOptions.StrictMapping` e omitir as opções seleciona o modo compatível. Uma política de sessão deve distinguir «herdar» de «desativar explicitamente» e preservar o comportamento de quem usa o construtor atual. No diagnóstico, atribuir a `StreamAsync` seu próprio nome padrão e respeitar `OperationName` quando fornecido. [Opções](../src/ConnectionFactory/Execution/QueryOptions.cs) · [Execução e streaming](../src/ConnectionFactory/Execution/CfConnection.Queries.cs)

Para relatórios com cabeçalho e milhares de itens, acrescentar leitura de um único registro e streaming **por conjunto** em `QueryResults`. O streaming da consulta simples já existe. Hoje os métodos públicos para múltiplos conjuntos retornam uma lista inteira por leitura. Especificar como avançar ao conjunto seguinte após `break`, impedir leituras simultâneas no mesmo leitor e verificar descarte, cancelamento e disponibilidade de parâmetros de saída. Medir tempo até a primeira linha e memória consumida ao percorrer os itens. [Leitura de múltiplos resultados](../src/ConnectionFactory/Execution/QueryResults.cs)

### 5. Abrir pontos de extensão para tipos de domínio e provedores

Começar pelos conversores de leitura e escrita, por exemplo para persistir um `PedidoId` como `BIGINT`. Hoje a biblioteca reconhece uma lista interna de tipos escalares. Um registro imutável por configuração permite reutilizar um conversor em parâmetros, projeções escalares e membros de DTO. A chave ou o escopo do cache de mapeamento precisa distinguir configurações com conversores diferentes. Testar leitura e escrita, `NULL` estrito e duas sessões simultâneas que tratam o mesmo tipo de formas diferentes. Comparar o caminho padrão com o benchmark atual para quantificar o custo de oferecer a extensão. [Conversões atuais](../src/ConnectionFactory/Mapping/DataValue.cs) · [TypeHandler do Dapper](https://github.com/DapperLib/Dapper/blob/2.1.79/Dapper/SqlMapper.TypeHandler.cs)

Para adaptações de provedores, a biblioteca já aceita `ISqlDialect`. A configuração do comando, como `BindByName` do Oracle, é interna e escolhida pelo tipo da conexão. Se houver demanda de integração com conexões encapsuladas, expor um configurador opcional de `DbCommand` por sessão e validá-lo com o provedor afetado. Isso permite integrar um novo driver sem exigir que cada dialeto existente implemente mais métodos. [Dialeto público](../src/ConnectionFactory/Providers/ISqlDialect.cs) · [Comportamentos por provedor](../src/ConnectionFactory/Providers/ProviderBehavior.cs)

## Referência de desempenho para a implementação

Na medição prolongada já registrada de 1.000 linhas aquecidas no SQL Server LocalDB, as medianas foram **328,24 µs no estrito** e **361,70 µs no Dapper**. Na primeira consulta estrita, o relatório registra **32,39 contra 32,86 ms** e **22.448 B a menos** no diagnóstico de memória. No SQLite aquecido, as medianas foram **815,78 µs no estrito**, **857,51 µs no compatível** e **776,18 µs no Dapper**. O compatível ficou 10,48% acima do Dapper, dentro do teto de 25%. São resultados históricos para uma lista síncrona de duas colunas, com conexão aberta. [Relatório e condições das medições](sqlserver-estrito-aquecido.md)

Ao implementar, repetir essa matriz nas mesmas condições. Para as novas funcionalidades, comparar operações equivalentes com o mesmo SQL, transação e volume. Medir escrita repetida, streaming com consumo parcial e total, consultas assíncronas e projeções mais largas. Isso permite identificar se uma mudança melhora o uso real e se preserva a primeira consulta e o mapeamento estrito.
