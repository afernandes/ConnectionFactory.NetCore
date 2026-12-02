# Revisão de design e contratos públicos

Os achados abaixo registram a árvore de trabalho anterior à implementação aprovada em 1º de dezembro de 2026. A segunda prévia corrige os dois caminhos de leitura, ajusta o descarte e entrega o aviso de compilação para a fachada legada. [Mudanças para consumidores](migracao-v2.md) · [Validação de desempenho da segunda prévia](desempenho-solid.md)

## Achados

### P1 · O modo estrito pode devolver um struct vazio para uma projeção incompleta

`RowMapper<T>.Compile` só rejeita a falta de construtor compatível quando o destino é um tipo de referência. Para um struct com propriedades somente de leitura, o caminho seguinte pode criar `default(T)` e ignorar todas as colunas. Em SQLite, uma projeção contendo apenas `Value = 'Ana'`, lida como `KeyValuePair<long, string>` com `StrictMapping = true`, devolveu chave zero e valor nulo. Inclusive o dado presente foi perdido. O teste atual para esse tipo cobre o construtor com todos os argumentos.

**Correção.** Na resolução do plano, distinguir structs que podem ser preenchidos por setters dos que exigem um construtor para receber os dados. No segundo caso, validar os argumentos obrigatórios antes de ler as linhas e informar as colunas ausentes. Cobrir esse erro com resultado vazio e com uma linha, além do caso válido de um struct mutável. [Seleção de construtor](../src/ConnectionFactory/Mapping/ProjectionResolver.cs) · [Teste existente](../tests/ConnectionFactory.Tests/MappingTests.cs)

### P1 · O leitor legado pode trocar os valores de duas propriedades

`CfCommand.LazyLoadForObjects<T>(IEnumerable<IDataReader>)` decide se pode reutilizar o materializador comparando a referência do leitor. ADO.NET permite avançar o mesmo leitor para um segundo conjunto com outro esquema. Em SQLite, ao enumerar dois conjuntos com as colunas em ordem inversa, o segundo pedido, com `Id=20` e `Quantidade=80`, saiu com `Id=80` e `Quantidade=20`. As duas colunas eram inteiras, por isso a conversão foi bem-sucedida.

**Correção.** No adaptador público que recebe uma sequência arbitrária, revalidar o esquema antes de reutilizar o plano. No caminho interno de conjunto único, resolver o delegado uma vez antes do laço. A API moderna de múltiplos resultados já resolve o mapa a cada chamada a `Read<T>`. Cobrir os dois conjuntos no mesmo leitor com colunas reordenadas e tipos iguais. [Adaptador legado](../src/ConnectionFactory/Compatibility/CfCommand.LazyLoad.cs) · [Comparação de esquemas existente](../src/ConnectionFactory/Mapping/ProjectionPlan.cs)

### P1 · A fachada legada oferece duas interpretações para a mesma chamada interpolada

`CfCommand.QueryFirst<T>` possui sobrecargas para `string` e `FormattableString`. Uma expressão interpolada passada diretamente selecionou a sobrecarga `string`, confirmado pela assinatura escolhida pelo compilador. Nela, o valor já foi incorporado ao texto antes de chegar ao binder. A mesma API também oferece `QueryFirstInterpolated<T>`, que conserva os argumentos como parâmetros. Isso afeta a correção para valores dependentes de aspas ou cultura e pode expor aplicações que interpolam entradas externas.

**Correção.** Direcionar o uso novo para `Sql.Interpolated` ou para os métodos com sufixo explícito. Para os chamadores existentes, planejar uma migração que preserve a compatibilidade binária. Um diagnóstico de compilação direcionado a uma expressão interpolada entregue à sobrecarga de SQL bruto alcança o caso problemático. Marcar apenas a sobrecarga `FormattableString` como obsoleta deixa essa chamada sem aviso. [Sobrecargas](../src/ConnectionFactory/Compatibility/CfCommand.Text.cs) · [Teste do método com nome explícito](../tests/ConnectionFactory.Tests/LegacyContractTests.cs)

### P2 · O descarte assíncrono ignora a limpeza de uma sessão derivada

`CfConnection` é pública e extensível. Uma subclasse pode liberar recursos próprios sobrescrevendo `Dispose(bool)`. Em uma subclasse de teste, `Dispose()` executou a limpeza e `DisposeAsync()` a ignorou. A implementação assíncrona ainda suprime a finalização do objeto.

**Correção.** Definir um contrato de descarte comum aos dois caminhos e um ponto de extensão assíncrono. Verificar a liberação exatamente uma vez tanto para subclasses existentes que sobrescrevem o descarte síncrono quanto para subclasses que precisem de limpeza assíncrona. Incluir a propriedade da conexão emprestada nos testes. [Descarte da sessão](../src/ConnectionFactory/Connections/CfConnection.cs) · [Padrão de descarte assíncrono do .NET](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-disposeasync)

### P2 · Um comando descartado pode abrir uma conexão antes de falhar

No leitor bruto legado, a verificação de descarte está no getter de `Options`. `Reader` e `ReaderAsync` consultam essa propriedade depois de abrir a sessão. No caso síncrono verificado, uma conexão emprestada estava fechada antes da chamada e ficou aberta depois da `ObjectDisposedException`.

**Correção.** Validar o comando, ou capturar as opções já validadas, antes de liberar o leitor anterior ou abrir a conexão. Cobrir as entradas síncrona e assíncrona, verificando a exceção e o estado da conexão. [Ordem de abertura e validação](../src/ConnectionFactory/Compatibility/CfCommand.cs)

## Decisões de arquitetura

| Princípio | Aplicação ao projeto |
| --- | --- |
| Responsabilidade única | Extrair de `RowMapper<T>` a resolução do esquema, do construtor e dos membros. O plano resolvido alimenta os geradores de IL e expressões. O cache continua responsável pela reutilização, e o laço de leitura recebe um só delegado. Isso permite testar o contrato estrito sem depender da estratégia de geração. |
| Aberto/fechado | O dialeto já permite acrescentar comportamento por provedor. Concentrar as regras de projeção no plano comum também permite mudar a estratégia de geração com um conjunto compartilhado de testes de semântica. |
| Substituição | Uma sessão derivada deve poder substituir `CfConnection` em consumidores que usam tanto `using` quanto `await using`. A divergência de descarte é um caso concreto para corrigir antes de ampliar extensões públicas. |
| Segregação de interfaces | `ISqlDialect` obriga todo dialeto a expor recuperação de identidade, inclusive `GenericDialect`, que lança `NotSupportedException`. Na evolução da API, oferecer essa operação como capacidade opcional e preservar a chamada existente durante a migração. [Contrato](../src/ConnectionFactory/Providers/ISqlDialect.cs) · [Implementação genérica](../src/ConnectionFactory/Providers/GenericDialect.cs) |
| Inversão de dependência | Receber `DbConnection` e `ISqlDialect` já mantém a sessão independente dos drivers concretos. O acoplamento que vale reduzir está em `Sql.Bind`: a composição recebe um `CommandLease` completo para apenas adicionar parâmetros. Um contrato interno mínimo, ou um método de binding desacoplado do ciclo de vida, permitiria testar composição e nomes sem criar sessão, atividade e comando executável. [Composição de SQL](../src/ConnectionFactory/Sql/Sql.cs) |

## Ordem de intervenção e evidência

O diagrama mostra o fluxo aprovado para a implementação.

```mermaid
flowchart LR
    A[Esquema e destino] --> B[Resolver construtor e propriedades]
    B --> C[Compilar leitor por IL ou expressão]
    C --> D[Reutilizar delegado por projeção]
    E[SQL e dialeto] --> F[Vincular parâmetros]
    F --> G[Executar comando]
    H[Consumidor C#] --> I[Diagnóstico de interpolação no build]
```

1. Fixar em testes os dois casos de dados incorretos e corrigir a resolução e a reutilização de planos nos respectivos caminhos.
2. Tornar explícita a escolha de SQL parametrizado na fachada legada e corrigir os dois contratos de ciclo de vida.
3. Com esses testes protegendo o comportamento, extrair o resolvedor de projeções. Medir a primeira consulta e a projeção aquecida de 1.000 linhas nos dois provedores. O critério existente para SQLite compatível é até 1,25× a mediana do Dapper. [Referência de desempenho](sqlite-modo-compativel.md)

Na revisão inicial passaram os **39 testes em Release no Windows**, incluindo SQL Server LocalDB. As verificações adicionais usaram um consumidor temporário separado da solução, SQLite em memória e inspeção da sobrecarga selecionada pelo compilador.

## Implementação da segunda prévia

| Contexto | Resultado |
| --- | --- |
| Projeção | `ProjectionResolver` resolve os argumentos e setters uma vez. `RowMaterializer<T>` compila o plano escolhido e `RowMapper<T>` guarda o delegado por esquema e modo. [Resolvedor](../src/ConnectionFactory/Mapping/ProjectionResolver.cs) · [Materializador](../src/ConnectionFactory/Mapping/RowMaterializer.cs) |
| Compatibilidade | O iterador externo revalida o esquema. O iterador interno de conjunto único guarda o delegado. As assinaturas históricas de SQL bruto e interpolado continuam acessíveis. O analisador C# do pacote identifica a chamada que perdeu a parametrização. [Adaptador](../src/ConnectionFactory/Compatibility/CfCommand.LazyLoad.cs) · [Analisador](../src/ConnectionFactory.Analyzers/InterpolatedSqlAnalyzer.cs) |
| Descarte | O comando verifica seu estado antes de abrir a conexão. A sessão coordena o descarte síncrono, o assíncrono, a limpeza já implementada pelas subclasses e a propriedade da conexão. [Sessão](../src/ConnectionFactory/Connections/CfConnection.cs) |
| Dialetos e SQL | `IIdentityDialect` anuncia a recuperação de identidade. A composição depende apenas de `ISqlParameterSink` para vincular parâmetros. O teste de composição exercita fragmentos, listas, valores e nomes de parâmetros sem abrir uma conexão. [Capacidade de identidade](../src/ConnectionFactory/Providers/IIdentityDialect.cs) · [Teste de composição](../tests/ConnectionFactory.Tests/SqlCompositionTests.cs) |
