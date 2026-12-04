# UPSERT individual e transação externa

```mermaid
flowchart LR
    A[Uma linha] --> B{Banco}
    B -->|SQL Server| C[Validar o índice antes do MERGE]
    B -->|PostgreSQL| D{Transação externa?}
    D -->|Sim| E[Savepoint e ON CONFLICT]
    E --> F[Liberar no sucesso ou reverter a chamada na falha]
    D -->|Não| G[ON CONFLICT com commit implícito]
    B -->|SQLite| H[Reutilizar a estratégia atual]
```

## Resultado

O PostgreSQL superou o Dapper no UPSERT assíncrono e no síncrono autônomo. No síncrono com transação externa houve grande variação entre rodadas. No SQL Server houve ganho sobre a versão anterior, mas a validação ainda custa mais tempo do que o preparo economiza. SQLite manteve a vantagem. Nenhum cenário exige Change Tracking.

## Garantias e limites

- SQL Server consulta o catálogo a cada execução. Para uma coluna, busca primeiro o índice clustered e verifica unicidade, estado, ausência de filtro e composição exata. Recorre aos demais índices se necessário. Chaves compostas seguem a consulta geral. Índice incompatível interrompe o comando antes do `MERGE WITH (HOLDLOCK)`, inclusive sob `XACT_ABORT ON`. Com transação externa conhecida, o SQL dispensa o teste de transação implícita. O contrato cobre DDL entre chamadas. Não garante exclusão mútua entre DDL concorrente e a janela entre validação e escrita.
- PostgreSQL usa a inferência de índice de `ON CONFLICT`. O servidor [reanalisa comandos preparados após DDL](https://www.postgresql.org/docs/18/sql-prepare.html). Uma transação vinculada recebe um savepoint interno, liberado no sucesso. Para erros do servidor, o TramaSql tenta reverter só a operação. O preparo também é protegido. Uma conexão quebrada pode impedir a recuperação. O chamador continua responsável pelo commit ou rollback.
- Para parâmetros de tamanho fixo suportados, há até um comando ocioso por conexão e por forma de transação. No PostgreSQL a primeira chamada dispensa o preparo explícito. A segunda pode prepará-lo. Como o [Npgsql mantém o preparo por conexão física](https://www.npgsql.org/doc/prepare.html), o TramaSql admite até 64 textos de até 8.192 caracteres por instância carregada da biblioteca. Os demais seguem sem preparo explícito. Isso não limita o número de conexões nem os preparos feitos pelo usuário. A biblioteca não memoriza o resultado da verificação de unicidade.

## UPSERT escalar aquecido

Duas colunas inteiras. Dapper recebe um objeto e executa o mesmo tipo de escrita sem consultar o catálogo nem criar savepoint. No PostgreSQL e no SQLite, ambos usam `ON CONFLICT`, que exige a chave no próprio banco. Medianas em µs incluindo commit. Menor é melhor. A razão compara TramaSql com Dapper. Negrito identifica a menor mediana observada.

### Síncrono

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| SQL Server temporária | Nova | Externa | 220,20 | **205,80** | 1,074 [1,059–1,085] |
| SQL Server temporária | Nova | Autônoma | 173,75 | **140,20** | 1,208 [1,198–1,232] |
| SQLite | Nova | Externa | **22,50** | 40,00 | 0,560 [0,552–0,572] |
| SQLite | Nova | Autônoma | **18,90** | 31,10 | 0,612 [0,604–0,620] |
| PostgreSQL | Nova | Externa | 1262,70 | **486,15** | 2,584 [2,446–2,823] |
| PostgreSQL | Nova | Autônoma | **213,70** | 285,25 | 0,752 [0,747–0,758] |
| SQL Server permanente | Nova | Externa | 323,60 | **288,55** | 1,138 [1,126–1,147] |
| SQL Server permanente | Nova | Autônoma | 270,30 | **215,00** | 1,252 [1,234–1,280] |
| SQL Server temporária | Existente | Externa | 219,95 | **204,50** | 1,080 [1,066–1,090] |
| SQL Server temporária | Existente | Autônoma | 176,95 | **141,00** | 1,243 [1,228–1,258] |
| SQLite | Existente | Externa | **24,50** | 43,50 | 0,567 [0,562–0,571] |
| SQLite | Existente | Autônoma | **20,60** | 34,60 | 0,604 [0,598–0,609] |
| PostgreSQL | Existente | Externa | 1562,00 | **473,20** | 4,034 [3,435–4,383] |
| PostgreSQL | Existente | Autônoma | **209,70** | 280,55 | 0,753 [0,748–0,757] |
| SQL Server permanente | Existente | Externa | 307,90 | **266,65** | 1,159 [1,147–1,171] |
| SQL Server permanente | Existente | Autônoma | 256,35 | **198,10** | 1,282 [1,268–1,301] |

### Repetição síncrona no PostgreSQL

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| PostgreSQL | Nova | Externa | 489,00 | **485,50** | 1,016 [1,004–1,035] |
| PostgreSQL | Nova | Autônoma | **214,40** | 284,40 | 0,756 [0,749–0,764] |
| PostgreSQL | Existente | Externa | 504,15 | **483,90** | 1,054 [1,042–1,070] |
| PostgreSQL | Existente | Autônoma | **212,70** | 276,55 | 0,761 [0,755–0,768] |

A primeira rodada foi muito mais lenta com transação externa. Mesmo na repetição, o p95 de chave nova foi 1.230 µs contra 660 µs. Para chave existente, 1.798 µs contra 680 µs. A matriz com pausas também variou de 7.114 contra 678 µs a 674 contra 676 µs em uma repetição de 36 amostras. As duas rodadas permanecem no diagnóstico.

### Assíncrono

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| SQL Server temporária | Nova | Externa | 320,50 | **301,35** | 1,075 [1,056–1,090] |
| SQL Server temporária | Nova | Autônoma | 239,45 | **205,05** | 1,165 [1,150–1,194] |
| PostgreSQL | Nova | Externa | **463,20** | 527,35 | 0,882 [0,874–0,891] |
| PostgreSQL | Nova | Autônoma | **241,15** | 309,60 | 0,777 [0,767–0,783] |
| SQL Server temporária | Existente | Externa | 282,20 | **260,45** | 1,069 [1,058–1,087] |
| SQL Server temporária | Existente | Autônoma | 209,60 | **179,40** | 1,173 [1,165–1,182] |
| PostgreSQL | Existente | Externa | **500,35** | 563,10 | 0,884 [0,869–0,897] |
| PostgreSQL | Existente | Autônoma | **258,35** | 324,60 | 0,791 [0,781–0,804] |

No PostgreSQL, a média e o p95 também foram menores nas quatro combinações assíncronas. Com transação externa, as médias foram 513 contra 578 µs para chave nova e 596 contra 667 µs para existente. Prefira `UpsertAsync` nesse cenário.

[Medianas, médias, p95 e alocações](benchmarks/escritas-nativo-escalar.csv) · [Repetição PostgreSQL](benchmarks/escritas-nativo-retry.csv) · [Assíncrono](benchmarks/escritas-nativo-async.csv) · [SQL Server com 16 colunas](benchmarks/escritas-nativo-16.csv)

## Custo das garantias

Em um ensaio isolado no SQL Server, executei seis variantes intercaladas em ordem pseudoaleatória na mesma conexão e transação por amostra. Medianas da escrita em µs, excluindo o commit. Foram 2.140 amostras por variante após 60 aquecimentos.

| Variante | Nova | Existente |
|---|---:|---:|
| Comando preparado sem validação, apenas controle | 91,95 | 90,20 |
| Dapper sem validação | 118,45 | 112,40 |
| Validação anterior e MERGE preparado | 133,10 | 129,05 |
| Nova validação e MERGE preparado | 127,70 | 123,40 |
| Nova validação e escolha entre UPDATE e INSERT por EXISTS | 132,20 | 128,00 |
| Nova validação e UPDATE seguido de INSERT se necessário | 128,65 | 120,90 |

A diferença entre os dois MERGEs preparados com e sem a nova validação foi 35,75 e 33,20 µs. A vantagem sobre o Dapper sem a checagem teria sido de 26,50 e 22,20 µs. Retirar a consulta ao catálogo permitiria gravar após a perda do índice. Mantivemos o MERGE. No teste escalar de chave nova em tabela temporária com transação externa, as duas bibliotecas fizeram duas viagens incluindo commit. O TramaSql alocou 312 B contra 2.048 B. No protocolo com pausas, o TramaSql ficou em 300,4 µs contra 347,4 µs do Dapper com checagem e 249,9 µs sem ela.

No PostgreSQL comparei 1.240 amostras por variante. O controle preparado sem savepoint levou 382 µs com commit. Agrupar savepoint, escrita e liberação levou 445 µs e separar a liberação levou 560 µs. O lote explícito do Npgsql levou 443 µs. O [agendamento das instruções síncronas adicionais no Npgsql](https://github.com/npgsql/npgsql/blob/v10.0.4/src/Npgsql/NpgsqlCommand.cs#L1107-L1120) é uma possível fonte de variação. O experimento não isolou a causa dos picos. Mantivemos o comando agrupado e o fluxo assíncrono nativo.

[Controles isolados](benchmarks/escritas-nativo-controles.csv) · [SQL Server com e sem checagem](benchmarks/escritas-nativo-individual.csv)

## Matriz original e regressão

Medianas em ms, com transação externa e Dapper recebendo array. Uma linha usa chave nova. Os lotes misturam chaves novas e existentes.

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **49,346** | — | 59,474 |
| SQL Server | Aquecido | 1 | 0,300 | — | **0,250** |
| SQL Server | Frio | 100 | **79,336** | 126,732 | 81,802 |
| SQL Server | Aquecido | 100 | **1,822** | 24,316 | 8,636 |
| SQL Server | Frio | 1.000 | **214,744** | 232,942 | 304,709 |
| SQL Server | Aquecido | 1.000 | **15,947** | 35,635 | 103,152 |
| PostgreSQL | Frio | 1 | **86,312** | — | 110,622 |
| PostgreSQL | Aquecido | 1 | 7,114 | — | **0,678** |
| PostgreSQL | Frio | 100 | **47,274** | 71,026 | 64,544 |
| PostgreSQL | Aquecido | 100 | **4,898** | 7,451 | 21,016 |
| PostgreSQL | Frio | 1.000 | **68,317** | 70,351 | 155,985 |
| PostgreSQL | Aquecido | 1.000 | 18,111 | **9,642** | 75,603 |
| SQLite | Frio | 1 | **15,730** | — | 32,073 |
| SQLite | Aquecido | 1 | **0,037** | — | 0,065 |
| SQLite | Frio | 100 | **22,760** | — | 35,496 |
| SQLite | Aquecido | 100 | **0,283** | — | 0,396 |
| SQLite | Frio | 1.000 | **23,361** | — | 35,908 |
| SQLite | Aquecido | 1.000 | **2,044** | — | 2,557 |

Comparei também as DLLs anterior e atual na mesma conexão, alternando a ordem de execução e invertendo a DLL carregada como referência entre processos. A razão pareada para uma chave nova foi 0,974 no SQL Server e 0,961 no PostgreSQL, em 3.000 pares por banco. São ensaios separados da comparação com Dapper. No SQL Server, a razão foi 0,977 com índice secundário adicional e 0,992 com chave primária não clustered.

Nos dez casos de lote, todos os intervalos incluíram 1 e as alocações medianas se mantiveram. Os primeiros intervalos do SQL Server foram muito amplos. Repeti os quatro casos com 128 pares cada. As razões ficaram entre 0,999 e 1,009 e todos os limites superiores abaixo de 1,038. Não houve regressão detectável nesses lotes. A amostra não exclui diferenças pequenas.

[Matriz fria e aquecida](benchmarks/escritas-nativo.csv) · [Antes e depois](benchmarks/escritas-nativo-ab.csv) · [Índices](benchmarks/escritas-nativo-indices.csv) · [Repetição dos lotes](benchmarks/escritas-nativo-lotes.csv)

## Reprodução

.NET 10 Release, SQL Server LocalDB 17, PostgreSQL 18 local via Npgsql 10.0.4, SQLite em memória e Dapper 2.1.79. O [protocolo anterior](upsert-merge.md#reprodução) descreve a matriz, configuração e banco descartável. Cronometragem por `Stopwatch` com conexão já aberta. Início da transação externa, limpeza, carga inicial e verificação final ficam fora do cronômetro. Frio significa processo novo, com caches do banco e do sistema preservados. Não há medição de concorrência ou de latência em rede remota.

Para as tabelas escalares, execute três processos por combinação, descartando 40 das 840 rodadas de cada processo. A razão é a mediana de 300 razões entre medianas de oito rodadas consecutivas pareadas. O intervalo nominal de 95% usa estatísticas de ordem binomiais, assumindo independência entre blocos. No A/B, cada par de rodadas com ordem invertida gera uma razão geométrica. Os intervalos descrevem a rodada local e não capturam toda a variação entre execuções. Valores −1 indicam métrica indisponível. Alocação síncrona mede apenas a thread chamadora.

```powershell
dotnet build tests/TramaSql.WriteBenchmarks -c Release
$exe = "tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.WriteBenchmarks.dll"
foreach ($db in 'SqlServer','PostgreSql','SQLite') {
    foreach ($key in 'new','existing') {
        dotnet $exe $db 1 840 small Scalar $key
        if ($db -ne 'SQLite') { dotnet $exe $db 1 840 small ScalarAsync $key }
    }
}
```

| DLL .NET 10 | SHA-256 |
|---|---|
| Anterior | `B9DF252658DD49B249C1D7CB1F1F53339EFACCE849B18D2AFFC3AEE0D473045A` |
| Atual | `012CB7E4FD33F8A4AA0382E7A0A8813B70B407D86C030810D6101C5B6BDA4BBE` |
