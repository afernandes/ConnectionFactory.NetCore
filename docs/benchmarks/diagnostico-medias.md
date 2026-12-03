# Onde o TramaSql perde tempo na suíte do Dapper

Análise de 2 de dezembro de 2026. A consulta principal entrega um `Post` de 13 colunas por chave primária, com 2.000 caracteres de texto e nove contadores nulos. Ela expõe tanto o custo fixo por consulta quanto o custo de ler o registro. A referência é o TramaSql `6fa4547`, o Dapper `b5e17f9`, o .NET 10.0.15 e a instância SQL Server LocalDB da reprodução. [Configuração e CSV das 58 médias](comparacao-dapper.md) · [Código dos casos de TramaSql](../../eng/benchmarks/DapperComparison/TramaSqlBenchmarks.cs)

**Resultado da investigação.** Duas atribuições redundantes ao comando do SqlClient explicam cerca de 1,6 KB por operação nos sete caminhos. Uma variante que as evita reduziu a memória em todos eles. As médias das duas listas tipadas pioraram no BenchmarkDotNet dessa variante. O preparo explícito tem evidência independente de ganho em consultas repetidas e conserva o mapeamento estrito. O pacote de evidências contém os programas de diagnóstico, os blocos individuais, as tabelas do BenchmarkDotNet e instruções de reprodução. [Fontes, CSVs e reprodução](diagnostico-medias.zip)

## Sete casos do TramaSql

As três primeiras colunas numéricas vêm da rodada completa do BenchmarkDotNet. A última é uma experiência independente com os mesmos caminhos de consulta, em três processos, com a ordem dos blocos sorteada a cada repetição. Os percentuais dessa coluna são a diferença entre as **médias de cada processo** e seu respectivo Dapper, arredondada. Um valor negativo favorece o TramaSql.

| Operação | TramaSql (µs) | Dapper equivalente (µs) | Outra referência relevante na rodada completa | Diferença para Dapper nos três processos |
|---|---:|---:|---|---|
| Lista tipada, compatível | 121,84 | 58,26 | Dapper materializa a lista antes de `First()` | +1,4%, +4,8%, −0,3% |
| Lista tipada, estrito | 76,33 | 58,26 | Mesmo resultado neste esquema. Dapper não valida o contrato estrito | −3,2%, −2,7%, +1,1% |
| Primeira linha tipada, compatível | 72,80 | 55,51 | Dapper tem a menor média entre as APIs de primeira linha tipada | +4,5%, +8,2%, +5,4% |
| Primeira linha tipada, estrito | 71,16 | 55,51 | ADO.NET manual chegou a 52,02 com comando preparado, `TOP 1` e ordinais fixos | −1,2%, −11,9%, +2,4% |
| Lista dinâmica | 77,61 | 64,46 | Mighty 54,40 e Massive 60,83 interrompem um iterador no primeiro item | −0,9%, −5,2%, +1,6% |
| Fluxo tipado interrompido na primeira linha | 74,03 | 81,52 | Mighty 56,66 com driver legado. LINQ to DB 58,33 com a API de SQL e `First()` | −33,2%, −32,5%, −29,0% |
| Fluxo dinâmico interrompido na primeira linha | 62,83 | 86,76 | Mighty 54,40 com driver legado. Massive 60,83 com driver moderno | −33,5%, −33,9%, −34,2% |

A média de 121,84 µs tinha desvio-padrão de 20,78 µs. A primeira reprodução já havia invertido o ranking da lista compatível (59,63 contra 76,42 µs). O experimento intercalado registrou 99,25 contra 97,19 µs na média agregada. Há um diferencial de alocação reproduzível neste caso, cerca de 920 B por operação no ensaio intercalado. Os dados sustentam investigar esse custo. Atribuir ao mapeador os 63,58 µs de diferença da rodada completa exigiria evidência adicional.

## O que os líderes fazem

**ADO.NET manual.** O preparo cria um `SqlCommand`, adiciona um parâmetro SQL `int` e chama `Prepare()`. A operação cronometrada só muda o valor, abre o leitor com `SingleRow | SingleResult` e constrói o DTO com ordinais constantes. Os auxiliares usam `GetValue` para o texto e os contadores anuláveis. A variante de 53,90 µs também reutiliza a tabela, limpa as linhas e devolve um `DataRow`. Um consumidor de objetos dinâmicos com propriedades nomeadas recebe outro contrato. [Comando e DataTable](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/Benchmarks.HandCoded.cs#L17-L88) · [Getters manuais](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/SqlDataReaderHelper.cs)

**Dapper tipado.** O Dapper cria o comando a cada operação. Guarda o vinculador de parâmetros por identidade da consulta e o desserializador em IL. Na consulta aquecida, ainda percorre nomes e tipos das colunas para calcular o hash. O TramaSql também já emite IL, guarda o plano por projeção e compila os acessores de parâmetros após as primeiras chamadas. Substituir reflexão por IL de forma genérica duplicaria mecanismos já existentes. As diferenças a medir são a configuração de parâmetros pelo driver, a leitura do esquema, a leitura de cada valor e o encerramento do leitor. [Execução e hash no Dapper](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/SqlMapper.cs#L1229-L1296) · [Plano do TramaSql](../../src/TramaSql/Mapping/ProjectionPlan.cs) · [Materializador](../../src/TramaSql/Mapping/RowMaterializer.cs) · [Vinculador](../../src/TramaSql/Parameters/ParameterAccessors.cs)

**Dapper dinâmico e streaming.** O Dapper guarda nomes e ordinais em uma tabela compartilhada, cria um vetor de valores por linha e normaliza `DBNull`. O TramaSql devolve um `ExpandoObject`, chama `GetName` e `IsDBNull` por coluna e usa `GetValue` para as preenchidas. Em streaming com `.First()`, o iterador do Dapper entra no `finally` antes de esgotar a leitura e chama `Cancel()` se o leitor estiver aberto. O do TramaSql descarta o leitor. Essa diferença é observável no código. Para quantificar a parcela da latência causada pelo cancelamento, seria preciso variar apenas esse fator. A suíte mede abandono antecipado de uma consulta que devolve uma linha, e uma aplicação que consome o fluxo inteiro tem outro perfil. [DapperRow](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/SqlMapper.cs#L2038-L2101) · [Leitura dinâmica](../../src/TramaSql/Compatibility/TramaSqlExtensions.cs) · [Iterador do TramaSql](../../src/TramaSql/Compatibility/TramaSqlCommand.LazyLoad.cs)

**Mighty e Massive.** No Mighty 3.3.0, `Query` cria um iterador. Ele usa `SingleResult`, resolve os membros uma vez por leitor, reutiliza um vetor para `GetValues` e cria um objeto por linha. `SingleFromQuery` chama `FirstOrDefault()` nesse iterador. O SQL usa parâmetro posicional e o adaptador usa `System.Data.SqlClient`. O Massive recebe a conexão moderna e faz `yield return` de um `ExpandoObject`, preenchido diretamente com `rdr[i]`. Isso pode entregar `DBNull.Value` onde TramaSql e Mighty entregam `null`. O acesso do consumidor precisa continuar correto se a implementação dinâmica mudar. [Mighty 3.3.0, leitura](https://github.com/MightyOrm/MightyOrm/blob/926b7f08e22b54790b12b5ac6d07b3229e476248/src/MightyOrm_Class_Sync.cs#L549-L659) · [Mighty, primeira linha](https://github.com/MightyOrm/MightyOrm/blob/926b7f08e22b54790b12b5ac6d07b3229e476248/src/MightyOrm_Redirects_Sync.cs#L86-L105) · [Massive na suíte](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/Massive/Massive.cs)

**Uma linha upstream devolve `null`.** O caso Dapper `QueryFirstOrDefault<dynamic>` de 56,59 µs chama `.First()` *depois* de receber a linha dinâmica. O metaobjeto resolve essa chamada como acesso ao campo `First`. O esquema de `Posts` não tem esse campo. Executamos o método original em três processos e obtivemos `null` nos três. O banco foi consultado e a linha foi materializada. Corrigindo apenas a chamada do consumidor para devolver a linha, obtivemos 92,59 µs contra 94,31 µs de `TramaSqlCommand.QueryForObject` no diagnóstico intercalado. Esta comparação suplementar preserva a tabela histórica original. [Caso upstream](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/Benchmarks.Dapper.cs#L58-L64) · [Resolução do membro dinâmico](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/SqlMapper.DapperRowMetaObject.cs)

## Controles que mudam a decisão

| Experimento intercalado | Médias em µs por operação | Interpretação |
|---|---|---|
| ADO.NET manual, mesmo SQL, mesmo DTO, mesmo código de leitura e comando novo, alternando apenas o driver | Moderno 91,24 · legado 80,31 | A média com o legado foi menor nos três processos. As medianas de alocação foram 15.016 e 11.360 B. Comparar o Mighty com TramaSql no driver moderno inclui esse efeito. |
| Primeira linha compatível sobre a mesma conexão por driver | TramaSql moderno 101,39 · legado 86,67 · Dapper moderno 95,41 · legado 84,91 | A diferença entre drivers também aparece nas APIs públicas. A diferença entre os ORMs no driver legado ainda merece medição. O teste não estabelece que o driver explica toda a vantagem do Mighty. |
| ADO.NET com leitura manual, comando novo, flags do leitor | Padrão 91,24 · `SequentialAccess` 92,18 | Este caso não dá base para habilitar acesso sequencial global. DTOs com construtores e membros fora da ordem das colunas também exigem cuidado. |
| Mesmo materializador estrito do TramaSql, SQL e parâmetro tipado | Novo 86,27 · reutilizado 80,08 · reutilizado e preparado 73,06 | O leitor valida o esquema em toda execução. O custo de criar o comando, o parâmetro e preparar a execução pode ser amortizado em consultas repetidas. |
| API estrita completa contra o experimento preparado | 84,79 contra 73,06 | O preparado teve menor média nos três processos e em 42 dos 48 blocos. Alocação média de 16.897 contra 9.744 B. Inclui vínculo simplificado e vida útil diferente. |
| Mesma criação de comando e `ExpandoObject`, variando só a leitura | Atual 84,54 · um `GetValue` por coluna 83,36 · `GetValues` com vetor 85,48 | A leitura única alternou de posição entre processos. O vetor acrescentou cerca de 123 B por operação. Reutilizar um vetor por leitor precisa de um teste com várias linhas antes de adotá-lo. |

No diagnóstico de 25 caminhos foram usados quatro blocos de aquecimento e 16 blocos medidos de 256 chamadas por processo. O diagnóstico dos dez fatores usou 384 chamadas por bloco. Cada experimento foi repetido em três processos sequenciais com sementes 175, 521 e 937. As médias agregadas dão peso igual aos 48 blocos. Tempo inclui ida ao banco, mapeamento e descarte. A alocação por thread cobre a chamada síncrona no cliente. O diagnóstico dos fatores confrontou os 13 membros da primeira linha antes da medição. O intercalado conferiu o ID do último retorno de cada bloco. Os nove contadores nulos dessa base limitam as conclusões sobre conversões numéricas de valores presentes.

### Verificação no BenchmarkDotNet

Repetimos a primeira linha tipada no BenchmarkDotNet 0.15.8 com três lançamentos por método, três iterações de aquecimento e dez de medição. Os seis métodos usam o mesmo SQL, `Post`, driver moderno, sequência de IDs e conexão já aberta. O preparo confirma os 13 membros. Os dois protótipos preparados usam o mesmo comando com parâmetro SQL `int` e o mesmo comportamento do leitor. O protótipo TramaSql invoca `RowReader.One` estrito por delegado criado no preparo. O do Dapper obtém `GetRowParser<Post>()` a cada leitor. A criação do comando e o `Prepare()` ficam fora do cronômetro apenas nesses dois casos.

| Primeira linha tipada | Média | Mediana | Desvio-padrão | Alocado |
|---|---:|---:|---:|---:|
| API pública Dapper | 80,57 µs | 69,27 µs | 21,47 µs | 15,46 KB |
| API pública TramaSql estrito | 59,42 µs | 59,36 µs | 2,83 µs | 16,56 KB |
| Estrito com callback vazio | 59,18 µs | 59,81 µs | 2,81 µs | 16,56 KB |
| Estrito com callback que explicita `DbType.Int32` | 70,13 µs | 66,55 µs | 13,64 µs | 16,56 KB |
| Comando preparado + materializador estrito | 54,44 µs | 53,63 µs | 4,07 µs | 9,52 KB |
| Comando preparado + parser Dapper | 55,44 µs | 53,72 µs | 4,75 µs | 9,56 KB |

O preparo reduziu a média em 8,4% e a alocação em 42,5% frente à API estrita nessa rodada. Entre os dois materializadores preparados, a diferença de média foi de 1,00 µs, e a das medianas, 0,09 µs. Os intervalos de confiança publicados pelo BDN se sobrepõem. A primeira linha estrita pública ficou à frente nesta execução e atrás na rodada original. O excesso de bytes da API pública permaneceu nas duas. Explicitar o tipo do parâmetro pelo callback não eliminou esse excesso.

### Custo de configurar um comando novo

No ensaio por etapa, o mapeamento estrito do mesmo registro alocou **6.216 B** em todos os seis caminhos. Alternar o vínculo manual e `Sql.BindTo` mudou principalmente os bytes da etapa anterior a `ExecuteReader`. Em outro ensaio, isolamos cada setter sem executar SQL. Criar e descartar o comando custou 1.224 B. A mesma operação com a atribuição de `DbCommand.Transaction = null` custou 2.312 B. Acrescentar essa atribuição à montagem manual completa também adicionou exatamente **1.088 B**. Atribuir `CommandType.Text` a um comando que já informa esse tipo acrescentou **592 B** isoladamente. Foram quatro blocos de 10.000 chamadas após o aquecimento.

O código do SqlClient 7.0.1 explica por que a atribuição tem custo. O setter de `DbTransaction` chama o setter de `SqlTransaction`. Ambos passam mensagens interpoladas para o mecanismo de diagnóstico. O getter de `CommandType` já devolve `Text` quando o campo interno vale zero, mas o setter compara o campo interno com o valor recebido e pode construir outra mensagem. O TramaSql atribui as duas propriedades em `CommandLease`. O Dapper só atribui a transação se o comando recebeu uma. A evidência corresponde a esta versão do driver e à API `DbCommand` no processo observado. [SqlClient, Transaction](https://github.com/dotnet/SqlClient/blob/1b18a276671cd9b4d2c0a7cf0bab6c4aaf6472c9/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/SqlCommand.cs#L764-L798) · [SqlClient, DbTransaction](https://github.com/dotnet/SqlClient/blob/1b18a276671cd9b4d2c0a7cf0bab6c4aaf6472c9/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/SqlCommand.cs#L936-L947) · [SqlClient, CommandType](https://github.com/dotnet/SqlClient/blob/1b18a276671cd9b4d2c0a7cf0bab6c4aaf6472c9/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/SqlCommand.cs#L590-L618) · [Dapper, SetupCommand](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Dapper/CommandDefinition.cs#L121-L141)

Para conferir o efeito no código público, compilamos duas variantes temporárias a partir da mesma revisão. A primeira deixa de reatribuir a transação quando o valor da sessão e o do comando são ambos nulos. A segunda também verifica o tipo efetivo antes de atribuí-lo. O fluxo ainda consulta `session.GetTransaction(command)`, respeita qualquer transação existente e preserva a escolha de stored procedure. O experimento alterou somente a configuração do comando. A biblioteca do repositório continua sendo a referência para posterior implementação.

| Mediana de bytes por operação aquecida | Original | Só a condição de transação | As duas condições | Dapper no mesmo ensaio com as duas condições |
|---|---:|---:|---:|---:|
| Lista de DTOs, compatível ou estrito | 16.984 | 15.912 | 15.328 | 16.064 |
| Primeira linha de DTO, compatível ou estrito | 16.896 | 15.824 | 15.240 | 15.784 |
| Lista dinâmica | 17.850 | 16.778 | 16.194 | 16.144 |
| Fluxo tipado interrompido na primeira linha | 17.208 | 16.136 | 15.552 | 17.160 |

As diferenças de bytes do ensaio sem SQL e do ensaio público variam ligeiramente. Os contadores por thread e as medianas acima foram calculados na execução de ponta a ponta. No ensaio intercalado da variante com as duas condições, a média da primeira linha compatível foi 77,01 µs, contra 80,27 µs no Dapper. As médias por processo foram inferiores nos três. Na lista compatível foram 81,73 contra 79,83 µs, com uma inversão de posição entre as sementes. O experimento isolado não pressupõe uma vitória geral de latência.

### Resultado da variante nas sete APIs públicas

O BenchmarkDotNet executou 19 métodos no mesmo job. Cada método teve três lançamentos, quatro iterações de aquecimento, oito de medição e 2.048 chamadas por iteração. Os dois assemblies do TramaSql foram carregados com nomes distintos. O preparo conferiu os 13 valores retornados pelos métodos e usou o mesmo driver moderno e a mesma conexão aberta. Valores são médias em µs, com as alocações da variante e do Dapper nas duas últimas colunas.

| Operação | Original | Variante | Dapper | Variante (KB) | Dapper (KB) |
|---|---:|---:|---:|---:|---:|
| Lista tipada compatível | 71,01 | 80,46 | 73,86 | 14,97 | 15,69 |
| Lista tipada estrita | 71,24 | 84,80 | 73,86 | 14,97 | 15,69 |
| Primeira linha compatível | 91,70 | 74,44 | 74,28 | 14,88 | 15,41 |
| Primeira linha estrita | 74,05 | 73,38 | 74,28 | 14,88 | 15,41 |
| Fluxo tipado, primeiro item | 80,31 | 72,34 | 136,60 | 15,19 | 16,76 |
| Lista dinâmica | 89,24 | 84,46 | 83,29 | 15,80 | 15,77 |
| Fluxo dinâmico, primeiro item | 86,11 | 91,47 | 127,45 | 15,94 | 16,80 |

A variante ultrapassou a média do Dapper em **8,9% e 14,8%** nas listas compatível e estrita. Suas medianas também subiram diante da implementação original. Nas mesmas listas, os blocos intercalados deram diferenças de **+2,4% e −5,0%** para o Dapper. A perda de latência registrada pelo BDN permanece em aberto. O caminho de lista cria a coleção, adiciona o DTO, percorre o leitor até o final e devolve o primeiro item ao chamador do benchmark. O Dapper também materializa a coleção. Atribuir a perda à lista ou à validação estrita somente por inspeção seria indevido. O próximo controle deve cronometrar criação do comando, abertura, validação do esquema, materialização, segunda chamada a `Read()` e descarte, com 0, 1 e 1.000 linhas e as duas DLLs em ordem alternada.

A lista dinâmica da variante teve mediana de 64,43 µs, média de 84,46 µs e desvio-padrão de 43,45 µs. O Dapper teve mediana de 80,95 µs e média de 83,29 µs. A distribuição não permite atribuir uma diferença de 1,17 µs ao formato da linha. Nos dois caminhos de fluxo, a variante ficou abaixo da média do Dapper, mas o fluxo dinâmico também ficou acima da implementação original. Por isso a tabela informa as três médias.

Um controle adicional usou o Mighty 3.3.0 e a variante na **mesma conexão aberta de System.Data.SqlClient**. No fluxo tipado foram 108,19 µs para Mighty e 105,10 µs para TramaSql. No dinâmico foram 108,85 e 105,42 µs. Com Microsoft.Data.SqlClient, no mesmo ensaio, a variante teve 124,42 e 127,03 µs. Conferimos os 13 campos em cada caminho antes de medir. A escolha de driver altera o ranking observado. O resultado orienta a comparação e o trabalho sobre o caminho moderno.

A referência e a variante passaram nas verificações dirigidas de projeção vazia com campo ausente, `NULL` em campo obrigatório, coluna duplicada, stored procedure, uso e rollback de transação e rejeição de transação externa encerrada. Esses controles exercitaram apenas o SQL Server local.

### Controles de cache e de leitura assíncrona


Executamos dois textos SQL com `Execute` e `QueryFirst<Foo>`, reutilizando os argumentos como na suíte upstream. A verificação de valores conferiu `Id == 42` e `Name == "abc"`. O experimento usou 12 blocos medidos de 128 chamadas e três blocos de aquecimento em cada um de três processos. O mesmo programa mediu a primeira linha assíncrona com `await` por operação, usando o SQL `TOP 1` do Belgrade. Os IDs e o comprimento do texto foram conferidos no fim de cada bloco assíncrono.

| Caso | Dapper | TramaSql compatível | Referência adicional |
|---|---:|---:|---|
| Execute com parâmetros | 104,60 µs | 107,24 µs | Mesmo SQL e objeto de argumentos |
| Execute sem parâmetros | 149,70 µs | 145,77 µs | Mesmas constantes SQL |
| QueryFirst com parâmetros | 111,74 µs | 109,76 µs | Mesmo DTO e valores |
| QueryFirst sem parâmetros | 164,77 µs | 159,87 µs | Mesmo DTO e conversão de texto para inteiro |
| Primeira linha async, conexão aberta | 470,89 µs | 475,66 µs | Conexão mantida pelo consumidor |
| Primeira linha async, conexão por chamada | 598,54 µs | 610,70 µs | Belgrade no adaptador original 632,61 µs |

As médias absolutas dessa série foram mais altas que as da tabela histórica, inclusive para o Dapper. Compare as colunas dentro da série. Nenhum desses quatro controles de cache desabilita o cache, e o ensaio assíncrono mede latência com um único pedido em voo.

## Outras linhas da tabela e o contrato que medem

Todos os valores abaixo são médias em µs da rodada de 58 casos. Os sete casos TramaSql já aparecem acima. Os grupos a seguir cobrem os 51 métodos externos, inclusive os executados por APIs diferentes para obter um registro parecido. [Adaptadores da suíte na revisão medida](https://github.com/DapperLib/Dapper/tree/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance)

| Projeto e quantidade | Métodos e médias | Como usar o resultado |
|---|---|---|
| Dapper (7) | Lista tipada 58,26 e dinâmica 64,46. Fluxo tipado 81,52 e dinâmico 86,76. Primeira linha tipada 55,51 e dinâmica 56,59. Contrib por chave 59,31 | Os seis caminhos de leitura foram examinados acima. Contrib recebe uma chave e produz o SQL para a entidade. Ele é a referência de API por chave entre os adaptadores medidos. |
| ADO.NET manual (2) | SqlCommand 52,02. DataTable 53,90 | Medir isoladamente preparo, reuso, ordinais conhecidos e representação da linha. |
| Mighty (4) | Query tipado 56,66 e dinâmico 54,40. SingleFromQuery tipado 66,29 e dinâmico 56,43 | Comparar fluxo e primeira linha pelo respectivo método, com controle de driver. |
| Massive (1) | Query dinâmico 60,83 | Referência de iterador com Expando no driver moderno. Conferir `DBNull` e consumo até o fim. |
| Dapper cache impact (8) | Execute com parâmetro 58,16 em cache e 404,42 em NoCache, sem parâmetro 77,81 e 78,16. QueryFirst com parâmetro 41,94 e 434,00, sem parâmetro 79,49 e 81,06 | São duas expressões constantes ou dois parâmetros, sem tabela `Posts`. O objeto de argumentos é reutilizado. `NoCache` controla a inserção no cache de consultas e o processo é isolado por método. O TramaSql não expõe a mesma política por comando. Comparar `Execute` e `QueryFirst<Foo>` no mesmo SQL e medir primeira chamada em processo novo em outra série. [Código dos oito casos](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance/DapperCacheImpact.cs) |
| SqlMarshal (1) | SqlCommand 71,02 | Método parcial gerado recebe SQL `TOP 1` e um inteiro. É referência para consulta conhecida em compilação. A marca de 71,02 por si só não justifica construir um gerador. |
| LINQ to DB (3) | SQL tipado 58,33. First compilado 67,18. First 102,07 | SQL direto chama `Query<Post>(...).First()`. O compilado reutiliza uma expressão criada por `CompiledQuery.Compile`. É a menor média de LINQ compilado da rodada. Para comparar o custo de compilar uma expressão, os dois concorrentes precisam aceitar o mesmo tipo de entrada. |
| RepoDB (5) | ExecuteQuery 75,93. QueryField 80,36. QueryDynamic 82,48. QueryWhere 90,36. Query por chave 102,38 | O primeiro executa SQL fornecido. Os demais constroem filtro por campo, objeto anônimo, expressão ou chave. `QueryDynamic` descreve o filtro e devolve um `Post` tipado. |
| ServiceStack (1) | SingleById 74,20 | OrmLite recebe a chave e usa a configuração da entidade para gerar a consulta. Comparar essa facilidade com Contrib e RepoDB, além do SQL explícito do TramaSql. |
| DevExpress.XPO (3) | FindObject 78,47. GetObjectByKey 82,40. Query 88,01 | Usa `UnitOfWork` e mapa de identidade forte. Os casos passam, respectivamente, critério, chave com recarga ou expressão LINQ. Para medir o mesmo serviço seria necessário incluir identidade e vida útil da entidade. |
| EF Core (4) | First compilado 88,89. SQL bruto 119,13. First 128,60. First sem rastreamento 129,81 | Mede consulta compilada, `FromSqlRaw(...).First()`, LINQ e `AsNoTracking`. O contexto tem ciclo de vida próprio. O TramaSql entrega DTOs e não acompanha mudanças. |
| EF 6 (3) | SqlQuery 73,61. First sem rastreamento 129,13. First 151,96 | `Database.SqlQuery<Post>` é a comparação mais próxima de SQL explícito neste projeto. A rodada precisou do driver legado. |
| NHibernate (5) | HQL 104,95. Get 123,39. SQL 135,04. Criteria 153,99. LINQ 671,84 | A suíte usa sessões **stateless**. SQL usa `AliasToBean<Post>` e lista. As outras linhas recebem HQL, chave, critério ou LINQ. Atribuir os tempos a rastreamento seria incorreto nesse adaptador. |
| Norm (3) | Tupla posicional 90,11. Classe 97,50. Tupla nomeada 99,18 | As tuplas materializam 12 campos, até `Counter8`. O DTO tem 13. Um braço equivalente precisa conferir todos os elementos das duas tuplas ou mapear a mesma classe. |
| Belgrade (1) | FirstOrDefault 99,81 | É `Task<Post>` com mapeamento explícito por ordinal. Comparar com `QueryFirstOrDefaultAsync<Post>`, SQL idêntico e a mesma política de abertura da conexão. A tabela histórica contém apenas TramaSql síncrono. |

## Decisão de engenharia

1. **Evitar setters redundantes no comando novo.** Esta é a primeira alteração candidata para a API pública. Resolver a transação da sessão em toda chamada, atribuí-la quando existir e continuar limpando uma transação pré-associada quando o provedor exigir. Configurar o tipo quando o solicitado difere do efetivo, inclusive para stored procedures. Começar pelo SqlClient medido. Verificar comandos com valores iniciais próprios, transações emprestadas encerradas e provedores como DuckDB antes de ampliar a regra. Em seguida medir construção de `Sql`, materialização e encerramento do leitor separadamente. [Criação e vínculo](../../src/TramaSql/Execution/CommandLease.cs) · [Comportamento por provedor](../../src/TramaSql/Providers/ProviderBehavior.cs)
2. **Oferecer preparo explícito se o ganho sobreviver à API pública.** O candidato é um comando preparado com vida útil por conexão, parâmetro tipado atualizável e descarte determinístico. O mesmo materializador continua validando nomes, tipos e nulabilidade. Medir o custo do primeiro uso e o número de reutilizações para amortizá-lo. Testar troca de transação, leituras simultâneas, saída/timeout, reconexão e descarte durante enumeração. As operações que competem pela mesma instância precisam de semântica explícita. Um cache global de comandos mutáveis introduziria compartilhamento de parâmetros e transações.
3. **Tratar o dinâmico pelo contrato de retorno.** Começar com o mesmo `ExpandoObject` e menos trabalho por campo, agrupar os nomes por resultado e evitar iteradores extras no caminho síncrono. Preservar mutabilidade, acesso por chave, colunas repetidas e `DBNull` convertido para `null`. Um novo tipo de linha com nomes compartilhados e vetor pode seguir como API optativa, se vencer em 1, 100 e 1.000 linhas incluindo o acesso posterior aos campos. A leitura de um único registro ainda não demonstrou vantagem consistente de `GetValues`.
4. **Decidir paridade por operação.** Medir as APIs públicas com SQL, parâmetros, representação, driver e consumo iguais. Para streaming, medir primeiro item e consumo completo. Para resultados dinâmicos, validar os valores devolvidos. Separar comando novo e preparado, processo frio e aquecido. Repetir a matriz SQLite e SQL Server em 1, 100 e 1.000 linhas, incluindo inversão da ordem das colunas, projeção vazia, nulos e contadores preenchidos. Publicar média, dispersão, bytes e intervalo da razão em execuções independentes. Para afirmar superioridade, exigir o limite superior do intervalo da razão TramaSql/referência abaixo de 1. Se o intervalo cruzar 1, registrar resultado inconclusivo.

A medição atual não estabelece um limite físico que impeça o TramaSql de superar algum concorrente. Ela identifica contratos diferentes e hipóteses testáveis. Em particular, as marcas de 41,94 µs para duas constantes parametrizadas, 52,02 µs para ADO.NET preparado e 54,40 µs para streaming dinâmico no driver legado representam objetivos experimentais distintos.

A implementação e a repetição dos ensaios de listas tipadas estão no [relatório de SQL Server e SQLite](listas-tipadas.md).
