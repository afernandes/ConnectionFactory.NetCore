# TramaSql — análise e plano de modernização

30 de novembro de 2026 · Diagnóstico do checkout local anterior à implementação

O plano foi aprovado e implementado na prévia 2.0.0. As evidências desta análise descrevem o código anterior. Os caminhos históricos aparecem como texto porque a estrutura de fontes mudou. [Guia de migração](migracao-v2.md) · [Medições após a implementação](desempenho.md)

## Decisão de produto

Recomendo posicionar a biblioteca para equipes .NET que escrevem o próprio SQL, têm esquemas legados e querem detectar cedo quando uma consulta deixa de preencher o modelo corretamente. O cenário de referência é uma consulta de pedido que precisa distinguir “pedido inexistente”, “total igual a zero” e “coluna de total deixou de ser mapeada”. A API atual pode devolver valores padrão em mais de um desses casos.

O primeiro marco deve ser uma versão com contratos verificáveis de leitura, parâmetros, conexões e transações. O diferencial a validar em seguida é reunir composição de SQL parametrizado, mapeamento estrito opcional e diagnósticos que indiquem a coluna e o membro afetados. Há concorrentes para cada peça isolada. O valor para o consumidor está em conseguir adotar as três em uma consulta existente, com migração incremental e comportamento documentado por provedor.

## O que foi verificado

Analisei os fontes em uso pela solução da raiz, incluindo a reorganização local ainda sem commit. Comparei a superfície com o commit `63a2ead` para identificar quebras de compatibilidade. O repositório irmão `ConnectionFactory.NET` fica fora deste diagnóstico.

| Verificação | Resultado |
| --- | --- |
| Build da solução | `dotnet build TramaSql.sln -c Release`, SDK 11.0.100, 0 erros e 68 avisos nesta execução. A contagem inclui repetições entre projetos e frameworks, avisos de nulabilidade e avisos do ambiente. |
| Testes da solução atual | Um teste xUnit passou. O corpo de `Test1` está vazio. No commit de referência havia dois testes com asserções para parâmetros dinâmicos e `ExpandoObject`. |
| Exemplo público | Executei o Playground em Release. Em SQLite em memória, ele criou a tabela, inseriu duas linhas, consultou objetos, localizou uma linha por interpolação e verificou a atualização. O exemplo captura exceções e apenas as imprime. Um teste de CI deve verificar também o resultado. |
| Desempenho existente | O projeto referencia BenchmarkDotNet, Dapper e EF Core SQLite. Seu ponto de entrada só imprime `Hello, World!`. A medição apresentada abaixo foi executada separadamente. |
| Distribuição | O build gerou `TramaSql.1.0.0.nupkg` com DLLs para `net8.0` e `net9.0`. O arquivo de empacotamento legado declara 1.0.1. O pacote gerado não inclui README. A raiz tem uma solução com quatro projetos e há outra solução em `src/TramaSql` só com a biblioteca. |
| Dependências | O restore reportou `NU1903` para `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 nos projetos de teste e desempenho. A biblioteca distribuída não declara dependência de SQLite. Atualizar a cadeia usada para validação e verificar o grafo resolvido. [Aviso do pacote](https://github.com/advisories/GHSA-2m69-gcr7-jv3q) |

### Falhas observadas pela API pública

As verificações usaram uma aplicação temporária `net10.0`, Microsoft.Data.Sqlite 10.0.1 e o projeto local em Release. Os comandos foram executados contra SQLite em memória, com valores sintéticos.

| Prioridade | Operação | Resultado e impacto | Ponto de correção |
| --- | --- | --- | --- |
| P0 | Ler `SELECT 42` | `cf.Query<int>(...).Single()` devolveu **0**, enquanto o Dapper devolveu **42**. Já `TramaSqlCommand.ExecuteScalar<int>` lançou `TramaSqlException` ao converter o `Int64` do SQLite para `Int32`. São dois defeitos distintos na leitura do mesmo valor. | Mapeamento por propriedade (`TramaSqlCommand.QueryForList.cs`, linha 60) e cast do escalar (`TramaSqlCommand.ExecuteScalar.cs`, linha 29). Selecionar o materializador por tipo, ler a primeira coluna para escalares e converter com verificação de limites e política explícita de nulos. |
| P0 | Reutilizar a sessão após `Commit` e descarte da transação | O comando seguinte falhou porque recebeu a transação já concluída. A sessão guarda a referência retornada ao chamador e a atribui aos comandos seguintes. | Criação de comandos (`TramaSqlConnection.cs`, linha 61). Dar ao escopo transacional a responsabilidade por finalizar a associação. Testar commit, rollback, exceção e descarte. |
| P0 | Chamar a extensão `QueryForList` em `DbConnection` já aberta | A conexão SQLite passou de `Open` para `Closed`. A extensão cria e descarta um wrapper que descarta a conexão do chamador. O caminho de leitura adiada também usa `CloseConnection`. | Extensão (`TramaSqlExtensions.cs`, linha 24), descarte (`TramaSqlConnection.cs`, linha 83) e leitura adiada (`TramaSqlCommand.LazyLoad.cs`, linha 27). Especificar quem abre, fecha e possui cada recurso, inclusive quando a enumeração é interrompida. |
| P0 | Executar a mesma expressão com `QueryFirstInterpolated` | A fachada da conexão devolveu o ID **7**. O método de mesmo nome em `TramaSqlCommand` entregou `{0}` ao SQLite e falhou. Esse caminho passa o formato composto e o array de argumentos diretamente à API de texto. | Fachada da conexão (`TramaSqlConnection.Modern.cs`, linha 59) e sobrecargas do comando (`TramaSqlCommand.Modern.cs`, linha 126). Direcionar todas as variantes a um único preparador de parâmetros. |
| P1 | Consultar zero linhas com `QueryFirst<Linha>` | A fachada devolveu `null` apesar do retorno declarado como `T`. Dapper lançou `InvalidOperationException`. Código que confia no contrato pode falhar depois, longe da consulta. | Fachada (`TramaSqlConnection.Modern.cs`, linha 47) e materialização (`TramaSqlCommand.QueryForObject.cs`, linha 84). Definir `First`, `FirstOrDefault`, `Single` e `SingleOrDefault` para zero, uma e duas linhas. Tratar a mudança de semântica na migração. |
| P1 | Enviar um `IEnumerable<TramaSqlParameter>` produzido por LINQ à fachada | A chamada lançou `InvalidCastException`. O conversor identifica um enumerável e o converte diretamente em `IList<TramaSqlParameter>`. | Binder atual (`TramaSqlCommand.cs`, linha 99). Aceitar a sequência pelo contrato declarado. Incluir array, lista, iterador, dicionário e objeto anônimo nos testes. |

### Achados de inspeção

| Área | Evidência | Decisão recomendada |
| --- | --- | --- |
| Async e cancelamento | A lista e o objeto aguardam a criação do reader e depois chamam o materializador síncrono com `Read()`. A fachada de consulta e execução não recebe `CancellationToken`. Lista (`TramaSqlCommand.QueryForList.cs`, linha 113) · Objeto (`TramaSqlCommand.QueryForObject.cs`, linha 46) · Reader (`TramaSqlCommand.ExecuteReader.cs`, linha 41) | Propagar o token até abertura, comando e leitura. Preservar `OperationCanceledException`. Cobrir interrupção durante a leitura em um provedor de rede. Microsoft.Data.Sqlite executa suas APIs assíncronas de forma síncrona. [Documentação da Microsoft](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async) |
| Cache e custo por linha | O cache global usa `Dictionary` com escrita sem sincronização e chave por nome completo. O mesmo nome em assemblies diferentes pode reutilizar metadados incompatíveis. O loop ainda resolve nomes, faz `ToUpper()` e usa reflexão por coluna e linha. A corrida é um risco identificado no código. Cache (`CfMapCache.cs`, linha 44) · Materialização (`TramaSqlCommand.QueryForList.cs`, linha 65) | Usar `Type` como identidade e comparar nomes com `OrdinalIgnoreCase`. Separar metadados do tipo de planos por projeção (ordem, nomes e tipos das colunas). Publicar planos imutáveis com segurança entre threads e definir limite para projeções variáveis. |
| Contratos de mapeamento | Lista e objeto aplicam `Convert.ChangeType`. O caminho lazy atribui diretamente. As consultas exigem `new()`. Coluna ausente e `DBNull` podem deixar o valor inicial da propriedade. A lista dinâmica vazia devolve `null`. Os caminhos dinâmicos que abrem o próprio reader não o descartam explicitamente. Lazy (`TramaSqlCommand.LazyLoadForObjects.cs`, linha 63) · Lista dinâmica (`TramaSqlCommand.QueryForList.cs`, linha 185) · Objeto dinâmico (`TramaSqlCommand.QueryForObject.cs`, linha 168) | Um materializador compartilhado para escalares, POCOs, construtores e records, com regras explícitas para nulo, enum, Guid e tipos temporais. Tornar opcional a validação de membros obrigatórios. Descartar o reader no componente que o adquiriu. |
| Parâmetros e provedores | `Size` e `IsNullable` de `TramaSqlParameter` não são copiados pelo caminho que constrói o `DbParameter`. `ParamDirection` admite só entrada. O dialeto genérico expõe SQL de identidade específico do SQL Server, também herdado pelo dialeto SQL Server. Não encontrei uso interno desse método. Binder (`TramaSqlCommand.cs`, linha 69) · Parâmetro (`TramaSqlParameter.cs`, linha 184) · Dialetos (`ISqlDialect.cs`, linha 25) | Preservar metadados declarados e testar a devolução de parâmetros de saída em provedor compatível. Manter SQL de identidade nos adaptadores, com teste de inserção que envolva trigger antes de expor geração automática de chave. |
| Evolução e pacote | O assembly do commit de referência tinha `netstandard2.0`, a propriedade `Configuration` e `CreateTransaction`. O construtor por nome e `CreateDataAdapter` estavam comentados no fonte histórico. Mesmo o antigo construtor com um `DbConnection` virou um construtor de dois argumentos com o segundo opcional. O fonte com um argumento pode recompilar, mas binários existentes procuram a assinatura antiga. Construtor atual (`TramaSqlConnection.cs`, linha 17) · Projeto (`TramaSql.csproj`, linha 4) | Inventariar a API pública contra o último artefato efetivamente distribuído. Definir shims, migração ou versão principal por quebra. Consolidar a publicação em `dotnet pack`, incluir licença, README e metadados de repositório, e instalar o pacote gerado em aplicação de consumo na CI. |

## Comparação de produto

| Referência | Experiência que ela entrega | O que isso muda na proposta |
| --- | --- | --- |
| Dapper | Consultas e comandos sobre a conexão existente, expansão de listas em `IN`, multi-mapping de uma linha e `QueryMultiple` para vários conjuntos de resultados. Tem leitura assíncrona sem buffering. [Dapper](https://github.com/DapperLib/Dapper#features) · [Implementação de streaming](https://github.com/DapperLib/Dapper/blob/main/Dapper/SqlMapper.Async.cs) | Escalares corretos, cardinalidade e cancelamento são requisitos de entrada. Para a segunda entrega, priorizar listas e `QueryMultiple` se os consumidores precisarem buscar cabeçalho e itens em uma ida ao banco. |
| PetaPoco | Oferece CRUD por convenção, suporte a POCOs com ou sem atributos, paginação com total e um construtor de SQL. [Recursos oficiais](https://github.com/CollaboratingPlatypus/PetaPoco#features-at-a-glance) | Para quem quer manutenção cadastral com pouco código, já existe uma alternativa pronta. Colocar CRUD e paginação no backlog sob demanda, com política de chaves e dialetos definida. |
| RepoDB | Combina SQL escrito pelo consumidor com operações por entidade e extensões de bulk por provedor. [Projeto oficial](https://github.com/mikependon/RepoDB#bulk-operations-support) | Carga em lote exige implementação, transações e testes específicos de provedor. Só investir quando houver um caso de importação com volume e meta mensuráveis. |
| Ecossistema Dapper | InterpolatedSql.Dapper já compõe filtros parametrizados. Dapper.AOT oferece geração de código e diagnósticos em compilação. [InterpolatedSql](https://github.com/Drizin/InterpolatedSql) · [Dapper.AOT](https://aot.dapperlib.dev/) | Interpolação ou AOT sozinhos têm pouco poder de diferenciação. O primeiro diferencial proposto é a experiência de **diagnosticar divergência entre SQL e modelo**, com migração seletiva por consulta. |

### Medição exploratória contra Dapper

Consulta síncrona parametrizada `SELECT Id, Nome FROM itens ORDER BY Id LIMIT @Limite`, duas propriedades graváveis, tabela com 1.000 registros. Mesma conexão SQLite em memória já aberta, mesmo SQL, mesmo DTO, resultados materializados e comparados integralmente antes da medição. Dapper 2.1.66, Microsoft.Data.Sqlite 10.0.1, .NET 10, Windows, Release. Aquecimento de 100 consultas por biblioteca em cada tamanho. Nove rodadas com ordem alternada, mediana das médias por operação. Cada rodada executou 500 consultas para uma linha e 20 para mil linhas. Alocações da thread medidas com `GC.GetAllocatedBytesForCurrentThread()`.

| Linhas | TramaSql por consulta | Dapper por consulta | Alocação TramaSql | Alocação Dapper |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 75,21 µs | 57,17 µs | 1.808 B | 1.888 B |
| 1.000 | 2,49 ms | 1,53 ms | 266.040 B | 114.256 B |

Em mil linhas, o TramaSql levou cerca de **1,63× o tempo** e alocou **2,33× os bytes** do Dapper. Em uma linha alocou 80 bytes a menos. Houve dispersão no tempo das mil linhas (1,82–8,27 ms no TramaSql e 1,09–5,45 ms no Dapper). A medição cobre este cenário local e orienta onde investigar. Para sustentar uma alegação pública de desempenho, repetir com BenchmarkDotNet, intervalos de erro, ADO.NET manual como controle e pelo menos um provedor de rede.

## Arquitetura e experiência de uso propostas

Manter inicialmente um projeto de runtime, com pastas por responsabilidade funcional e um tipo por arquivo. A fachada atual pode encaminhar chamadas ao mesmo núcleo utilizado pela API nova. Isso permite corrigir conversão e liberação de recursos uma vez, inclusive para consumidores que ainda usam `TramaSqlCommand`.

```mermaid
flowchart LR
    A["TramaSqlConnection e TramaSqlCommand existentes"] --> E["Execution"]
    B["Sessão e operações tipadas"] --> E
    S["Sql e Parameters"] --> E
    E --> P["DbConnection, DbCommand e DbTransaction"]
    D["Providers e capacidades"] --> S
    P --> R["DbDataReader"]
    R --> M["Mapping por tipo e projeção"]
    M --> T["Escalar, objeto, lista ou stream"]
    E -.-> O["Diagnostics"]
    M -.-> O
```

| Contexto | Contrato a manter |
| --- | --- |
| `Connections/` e `Transactions/` | Sessão com conexão própria ou emprestada declarada na criação. Quem recebe conexão aberta conserva seu estado. O escopo transacional associa e desassocia a transação inclusive em falha. Conexões e sessões individuais têm política de uso concorrente documentada. |
| `Sql/` e `Parameters/` | Texto e parâmetros viajam juntos. A entrada interpolada aceita `FormattableString` ou handler dedicado e preserva os valores como parâmetros. Texto SQL preexistente tem entrada distinta. Fragmentos compostos recebem parâmetros sem colisão. Identificadores dinâmicos usam seleção explícita de nomes permitidos. |
| `Execution/` | Cria o comando por operação, aplica timeout, transação e token e possui o reader enquanto materializa. O iterador possui os recursos durante o streaming e os libera no fim, em `break`, erro ou cancelamento. |
| `Mapping/` | Um plano por projeção para leitura simples, lista, múltiplos resultados e streaming. Modo compatível preserva mapeamentos parciais. Modo estrito informa membro obrigatório ausente, nulo incompatível ou conversão inválida. A mensagem inclui operação, coluna, ordinal e tipo esperado. |
| `Providers/` | Declarar capacidades comprovadas para SQLite e SQL Server. Separar convenção de parâmetros, retorno de chave e operações específicas. Um novo provedor entra na matriz quando seus testes de integração passam. |
| `Diagnostics/` | Duração, resultado, cancelamento e falhas de mapeamento via `ActivitySource` e integração opcional com log. Usar nome lógico da operação. Parâmetros e conteúdo das linhas ficam fora da telemetria padrão. |

**Exemplo de DX pretendida.** Uma consulta que admite ausência de pedido declara essa intenção no nome, recebe o token da requisição e usa o construtor de um record. O trecho ilustra o contrato proposto para aprovação.

```csharp
public sealed record PedidoResumo(long Id, decimal Total);
```

```csharp
var consulta = Sql.Interpolated(
    $"SELECT Id, Total FROM Pedido WHERE Id = {pedidoId}");

PedidoResumo? pedido = await session.QuerySingleOrDefaultAsync<PedidoResumo>(
    consulta,
    cancellationToken: cancellationToken);
```

Com zero linhas, o resultado é `null`. Com duas, a consulta falha por cardinalidade. Com mapeamento estrito, uma alteração de alias que remova `Total` gera um erro que identifica o membro. Para uma projeção intencionalmente menor, o consumidor pode preferir um DTO menor ou optar pelo modo compatível. A conversão de um valor monetário preserva `decimal`. O arredondamento de negócio cabe à aplicação.

### Fluxo de migração e decisão sobre o motor

```mermaid
flowchart LR
    A["Congelar API e reproduzir falhas"] --> B["Corrigir contratos na fachada atual"]
    B --> C["Validar nova API em consulta de consumo"]
    C --> D{"O motor próprio agrega valor mensurável?"}
    D -->|Sim| E["Otimizar e manter o materializador"]
    D -->|Não| F["Usar Dapper internamente onde atender aos contratos"]
    E --> G["Publicar prévia e guia de migração"]
    F --> G
```

O teste de decisão deve usar o mesmo conjunto de casos nas duas alternativas. Comparar suporte a records, `[Column]`, projeções parciais, modo estrito, memória e qualidade do diagnóstico. Uma implementação sobre Dapper reduz o custo de manter cardinalidade, parâmetros e leitores. O custo a verificar é recuperar metadados suficientes para diagnosticar membros ausentes, sem duplicar o trabalho por linha. A escolha do motor fica aberta até esse experimento.

## Entregas e critérios de aceite

| Ordem | Entrega | Como saber que terminou |
| --- | --- | --- |
| **1. Estabilização e compatibilidade** | Portar os dois cenários de parâmetros do histórico, criar regressões para os seis casos reproduzidos e caracterizar também as sobrecargas async e lazy. Corrigir o núcleo compartilhado. Definir comportamento de assinatura legada antes de alterar `QueryFirst` ou o descarte de conexões. | A suíte verifica zero/uma/duas linhas, escalar, transação seguida de novo comando, conexão emprestada, interpolação equivalente e enumerável. O comparador de API aponta cada quebra como preservada por adaptador ou documentada para versão principal. |
| **2. API e pacote utilizáveis** | Entrada de SQL inequívoca, timeout, cancelamento, tipos de retorno coerentes, construtores/records e descartes determinísticos. Consolidar solução, dependências e empacotamento. README com instalação, primeira consulta e migração. | CI em Windows e Linux compila, executa testes, gera o NuGet e instala o artefato em um consumidor externo à solução. SQLite cobre contratos rápidos. SQL Server real cobre transações, cancelamento e recursos anunciados para o provedor. |
| **3. Diferencial e comparação reproduzível** | Prototipar mapeamento estrito, composição e diagnóstico em uma consulta de leitura real. Comparar o motor atual, a alternativa sobre Dapper e ADO.NET manual. Implementar BenchmarkDotNet com alocações, primeira execução, cache aquecido, 1/100/1.000 linhas e mesma materialização. | O consumidor localiza a coluna divergente pelo erro e pode migrar uma consulta de cada vez. Publicar ambiente, código, dispersão e resultados. A meta inicial proposta para 1.000 linhas é manter o tempo mediano e os bytes alocados em até 1,25× os valores do Dapper no cenário definido. Medir separadamente o custo do modo estrito. |
| **4. Expansão orientada a uso** | Entregar `IAsyncEnumerable<T>` com cancelamento para exportações, listas parametrizadas para filtros e `QueryMultiple` para consultas de cabeçalho/itens, conforme o fluxo prioritário do primeiro consumidor. Avaliar multi-mapping, PostgreSQL, bulk, CRUD e AOT segundo uso observado. | Cada recurso tem um exemplo executável, matriz por provedor e teste do caso limite relevante (interrupção do stream, lista vazia ou consumo parcial dos resultados). AOT exige publicação e execução de um consumidor com trimming/NativeAOT antes de anunciar suporte. |

**Política de frameworks proposta.** A biblioteca atual gera assets para .NET 8/9, enquanto os testes rodam no .NET 10 e o exemplo no .NET 9. Segundo a Microsoft, os runtimes 8 e 9 encerraram suporte em 10/11/2026. Adotar .NET 10 LTS como base da próxima versão principal e testar o consumo também em .NET 11. Condicionar a retirada de assets legados ao inventário de consumidores e publicar a matriz de compatibilidade de cada linha. [Política oficial do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)

**Decisão solicitada.** Aprovar a etapa 1 como primeiro lote de implementação. SQLite e SQL Server são os provedores iniciais propostos porque já constam no código. A validação executada nesta análise foi em SQLite. A definição do motor, mudança de versão principal e publicação ficam para os marcos com evidência correspondente.
