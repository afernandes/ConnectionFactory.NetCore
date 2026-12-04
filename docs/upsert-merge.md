# Validação dentro do MERGE e custo da chamada individual

```mermaid
flowchart LR
    A[Uma linha] --> B{Sessão padrão e opções compatíveis?}
    B -->|Sim| C[Passar o item diretamente ao executor]
    B -->|Não| D[Respeitar o contrato do adaptador]
    C --> E[SQL Server verifica o índice]
    E -->|Válido| F[MERGE com HOLDLOCK]
    E -->|Inválido| G[Rejeitar sem gravar]
```

## O que foi adotado

O UPSERT escalar da sessão padrão recebe o item diretamente e usa `ValueTask` internamente. Isso dispensa o array intermediário e a alocação da tarefa concluída na chamada síncrona. A API pública assíncrona continua retornando `Task`. Sessões derivadas, adaptadores e opções incompatíveis continuam usando o contrato `IWriteSession`. O SQL de produção permanece o da [rodada anterior](upsert-padrao.md). Nenhuma conclusão sobre a validade do índice é guardada.

## Por que a validação dentro do MERGE foi descartada

A alternativa usou a condição de unicidade em `MERGE TOP (CASE WHEN ... THEN ... ELSE ... END)`. Consultar o catálogo no próprio comando evita uma checagem separada, mas os dois comportamentos de falha testados mudaram a semântica.

- Com limite negativo, o SQL Server bloqueou a escrita após a perda de unicidade. Com `XACT_ABORT ON`, retornou erro 127 e [XACT_STATE](https://learn.microsoft.com/en-us/sql/t-sql/functions/xact-state-transact-sql) igual a −1. O rollback perdeu também a alteração anterior, válida, da mesma transação.
- Com limite zero, a tabela de destino permaneceu vazia. Mesmo assim, uma trigger de INSERT e UPDATE executou duas vezes e gravou na tabela de auditoria.
- O teste de integração com a estratégia padrão recriou o índice sem unicidade, sob o mesmo nome e dentro da transação. O UPSERT falhou, o estado da transação permaneceu em 1 e o chamador confirmou a escrita anterior. O tratamento usa [RAISERROR e SET XACT_ABORT](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-xact-abort-transact-sql).

[Reprodução das duas falhas no SQL Server](../eng/benchmarks/Verify-MergeTop.sql) · [Teste de integração da proteção mantida](../tests/TramaSql.Tests/Writes/SqlServerSingleUpsertTests.cs). A detecção cobre DDL concluído entre chamadas. Como o SQL de produção consulta o catálogo e depois executa o MERGE, migrações simultâneas à escrita continuam exigindo coordenação.

### Tempo de execução isolado

Em ordem aleatória, 1.540 amostras após 60 de aquecimento por variante, na mesma conexão e com commit externo. O piloto usa comandos SqlClient preparados com parâmetros fixos. Testa o custo do SQL isoladamente, sem o mapeamento do TramaSql. Na série `combine`, a mediana do comando sem validação foi 108,80 µs. A checagem anterior à escrita levou 141,50 µs. A validação inserida no TOP com CASE para verificar primeiro o índice clusterizado e depois os demais levou 145,40 µs. Dapper escalar sem checagem levou 134,20 µs.

Os testes auxiliares variaram a qualificação do nome do catálogo, a origem do MERGE e as opções de bloqueio e de junção. Nenhuma dessas variantes com validação completa superou o Dapper na respectiva série. Os casos que verificam apenas o índice clusterizado servem como controle e não atendem ao contrato completo. [Medições dos pilotos](benchmarks/escritas-merge-pilotos.csv).

## Resultado principal com duas colunas

**A meta de paridade com o Dapper sem checagem continua pendente no SQL Server.** Ambas as bibliotecas receberam um único objeto. O banco de teste permanente foi criado sem Change Tracking. A tabela temporária local segue o protocolo histórico. A escrita autônoma no SQL Server usa confirmação implícita.

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| SQL Server temporária | Nova | Externa | 186,05 | **169,75** | 1,092 [1,083–1,105] |
| SQL Server temporária | Nova | Autônoma | 139,70 | **119,60** | 1,184 [1,165–1,201] |
| SQLite | Nova | Externa | **21,70** | 38,30 | 0,576 [0,565–0,585] |
| SQLite | Nova | Autônoma | **18,00** | 29,30 | 0,623 [0,618–0,628] |
| SQL Server permanente | Nova | Externa | 234,80 | **208,60** | 1,128 [1,121–1,138] |
| SQL Server permanente | Nova | Autônoma | 191,85 | **162,00** | 1,194 [1,181–1,202] |
| SQL Server temporária | Existente | Externa | 178,15 | **162,15** | 1,103 [1,093–1,116] |
| SQL Server temporária | Existente | Autônoma | 135,20 | **111,20** | 1,212 [1,189–1,221] |
| SQLite | Existente | Externa | **21,30** | 36,80 | 0,590 [0,586–0,593] |
| SQLite | Existente | Autônoma | **17,60** | 28,90 | 0,614 [0,611–0,616] |
| SQL Server permanente | Existente | Externa | 257,95 | **225,20** | 1,170 [1,156–1,182] |
| SQL Server permanente | Existente | Autônoma | 212,95 | **170,60** | 1,246 [1,228–1,261] |

Medianas em µs, com escrita e commit. A razão TramaSql/Dapper é a mediana das razões entre blocos pareados de oito rodadas. O intervalo de confiança de 95% por estatísticas de ordem pressupõe blocos independentes. Cada cenário usa três processos, 840 rodadas por método e descarte inicial de 40. A ordem se inverte a cada rodada. [Média, mediana, p95, bytes e viagens](benchmarks/escritas-merge-escalar.csv).

Mantivemos também a série principal com pausas e Dapper recebendo um array na transação externa. O TramaSql levou 342,15 µs, o Dapper sem checagem 303,70 µs e o controle Dapper com consulta ao catálogo 374,45 µs. O controle validado não substitui o Dapper original no critério de aceitação. [Série histórica e comparação contínua com array](benchmarks/escritas-merge-individual.csv).

## Controle com 16 colunas inteiras

Repetimos o ensaio escalar mantendo a chave simples e acrescentando 14 valores distintos. Conferimos todas as colunas após cada commit. A diferença relativa foi menor que na série de duas colunas, mas nenhum dos oito intervalos favoreceu o TramaSql. Esses dados complementam a comparação original. [Medições](benchmarks/escritas-merge-16.csv).

| Banco | Chave | Transação | TramaSql (µs) | Dapper (µs) | Razão pareada [IC 95%] |
|---|---|---|---:|---:|---:|
| SQL Server temporária | Nova | Externa | 176,05 | **173,05** | 1,021 [1,014–1,030] |
| SQL Server temporária | Nova | Autônoma | 136,35 | **128,15** | 1,073 [1,064–1,086] |
| SQL Server permanente | Nova | Externa | 240,85 | **226,40** | 1,071 [1,059–1,080] |
| SQL Server permanente | Nova | Autônoma | 195,20 | **177,60** | 1,101 [1,084–1,115] |
| SQL Server temporária | Existente | Externa | 184,10 | **177,90** | 1,037 [1,027–1,048] |
| SQL Server temporária | Existente | Autônoma | 143,50 | **129,30** | 1,100 [1,086–1,114] |
| SQL Server permanente | Existente | Externa | 223,05 | **201,40** | 1,133 [1,117–1,141] |
| SQL Server permanente | Existente | Autônoma | 180,05 | **158,85** | 1,132 [1,125–1,142] |

## Comparação direta com a DLL anterior

Dois processos trocam os papéis das versões e alternam a ordem das escritas na mesma conexão. O teste inclui criação da sessão, UPSERT e commit externo. Para uma linha, o modo `CompareOne` executa a API escalar nas duas versões. Nos lotes, `Compare` usa as estratégias ordenada e temporária disponíveis. A razão é a mediana das médias geométricas das razões de duas rodadas de ordem inversa.

| Uma chave nova | Tempo anterior (µs) | Atual (µs) | Bytes anteriores | Atuais | Razão atual/anterior [IC 95%] |
|---|---:|---:|---:|---:|---:|
| SQL Server | 147,20 | **145,90** | 504 | **400** | 0,995 [0,993–0,998] |
| SQLite | 20,30 | **19,90** | 1.248 | **1.144** | 0,980 [0,976–0,982] |

São 3.000 pares de escritas por banco. O ganho de 104 bytes é consistente. A redução relativa de latência no SQL Server é pequena e pode variar por ambiente. Todos os intervalos das dez combinações aquecidas de lote incluem 1 e todas mantiveram a alocação mediana. Com 64 pares por combinação, esses dados ainda admitem pequenas regressões. [Dados por estratégia](benchmarks/escritas-merge-ab.csv).

## Matriz original de três bancos

Medianas em ms com transação externa, uma chave nova ou lotes com metade das chaves existentes. O menor valor de cada linha aparece em negrito. A coluna temporária indica a estratégia opcional para lotes. A tabela de destino do SQL Server nessa matriz é sempre temporária. [Dados de 50 combinações de método e cenário](benchmarks/escritas-merge.csv).

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **48,219** | — | 61,370 |
| SQL Server | Aquecido | 1 | 0,342 | — | **0,304** |
| SQL Server | Frio | 100 | 75,296 | 107,957 | **66,839** |
| SQL Server | Aquecido | 100 | **1,827** | 21,801 | 8,136 |
| SQL Server | Frio | 1.000 | **82,172** | 112,008 | 135,261 |
| SQL Server | Aquecido | 1.000 | **9,617** | 22,514 | 59,256 |
| PostgreSQL | Frio | 1 | **65,488** | — | 89,085 |
| PostgreSQL | Aquecido | 1 | 0,556 | — | **0,516** |
| PostgreSQL | Frio | 100 | **74,831** | 101,049 | 103,162 |
| PostgreSQL | Aquecido | 100 | **5,024** | 7,179 | 19,275 |
| PostgreSQL | Frio | 1.000 | 117,438 | **111,049** | 276,410 |
| PostgreSQL | Aquecido | 1.000 | 40,773 | **13,444** | 143,630 |
| SQLite | Frio | 1 | **22,090** | — | 47,988 |
| SQLite | Aquecido | 1 | **0,053** | — | 0,091 |
| SQLite | Frio | 100 | **34,126** | — | 52,532 |
| SQLite | Aquecido | 100 | **0,658** | — | 0,767 |
| SQLite | Frio | 1.000 | **38,400** | — | 56,677 |
| SQLite | Aquecido | 1.000 | **6,137** | — | 7,385 |

### Duas confirmações adicionais

- **SQL Server, 100 linhas a frio.** Em 18 rodadas com processos novos e ordem rotativa entre três métodos, medimos 68,973 ms na versão atual, 71,382 ms na anterior e 68,270 ms no Dapper. Razões atual/anterior de 0,986 [0,911–1,061] e atual/Dapper de 1,034 [0,941–1,079]. Ambas inconclusivas.
- **PostgreSQL, uma linha aquecida.** A confirmação com 240 medições por método manteve a vantagem do Dapper. A razão atual/Dapper foi 1,064 [1,010–1,091]. A comparação entre DLLs com 1.600 pares ficou em 0,99419 [0,98892–1,00025], sem regressão detectada. A medição usa `BulkUpsert` sobre array de um item, como na matriz.

[Resultados das confirmações](benchmarks/escritas-merge-confirmacao.csv).

## Reprodução

.NET 10 Release, SQL Server LocalDB 17, PostgreSQL 18 local, SQLite em memória, Dapper 2.1.79. O [protocolo anterior](upsert-padrao.md#reprodução) detalha as variáveis de ambiente e a matriz original. Frio significa processo novo com conexão já aberta e caches do banco e do sistema operacional preservados. O cronômetro inclui o commit e exclui limpeza, carga inicial, abertura da conexão, início da transação externa e verificação dos valores. O ensaio contínuo omite a consulta de memória do processo entre chamadas.

Configure `TRAMASQL_TEST_SQLSERVER` para um banco descartável sem Change Tracking e com permissão de criar e remover tabelas no teste permanente. Omita `permanent` para medir a tabela temporária. Repita também com `existing`.

```powershell
dotnet build tests/TramaSql.WriteBenchmarks -c Release
$exe = "tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.WriteBenchmarks.dll"
dotnet $exe SqlServer 1 840 small Scalar new
dotnet $exe SqlServer 1 840 small Scalar new permanent
dotnet $exe SqlServer 1 840 fixed16 Scalar new permanent
dotnet $exe SqlServer 1 1540 small CompareOne new ./anterior/TramaSql.dll
dotnet $exe SQLite 1 840 small Scalar new
dotnet $exe PostgreSql 1000 16 small Pair mixed
```

| DLL do núcleo .NET 10 | SHA-256 |
|---|---|
| Anterior | `07DC79CD26DCF03198670CD140EBFCF71C54FA6F0012E36E7D1C93A11B5F5EE2` |
| Atual | `B9DF252658DD49B249C1D7CB1F1F53339EFACCE849B18D2AFFC3AEE0D473045A` |
