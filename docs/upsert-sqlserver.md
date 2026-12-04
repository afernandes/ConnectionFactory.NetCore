# UPSERT individual no SQL Server

Esta medição antecede a reutilização do comando preparado. Consulte a [comparação atual com o Dapper sem checagem](validacao-upsert.md).

[Resultado final nos três bancos](#resultado-final) · [Lotes após o ajuste do SQLite](#lotes-após-o-ajuste-do-sqlite)

O relatório preserva duas etapas. A primeira mede a otimização do SQL Server. A segunda acrescenta um ajuste no SQLite após detectar um aumento de latência nos lotes grandes. Use a seção de resultado final para a versão entregue.

## Desenho

```mermaid
flowchart LR
    A[Mapa tipado] --> B{Uma linha conhecida?}
    B -->|Sim, SQL Server padrão| C[Comando com validação no servidor]
    C --> D{Chave única utilizável?}
    D -->|Sim| E[MERGE com HOLDLOCK]
    D -->|Não| F[Erro sem escrita]
    B -->|Outros casos| G[Pipeline de lotes]
```

Otimizar a ida ao servidor sem armazenar a validade de um índice. Comparar com a DLL anterior e com Dapper, com commit e verificação dos dados, em SQL Server, PostgreSQL e SQLite. Conferir também rejeição de chaves inválidas, mudanças de esquema, cancelamento, transação externa e disputas pela mesma chave.

## Resultado para uma chave nova

A primeira escrita ficou mais rápida que o SQL original do Dapper. Com cache aquecido, a comparação com o Dapper que verifica o índice indica tempos próximos. **A meta de igualar o Dapper sem checagem não foi atingida a quente.**

| Mediana, duas colunas | TramaSql anterior | TramaSql atual | Dapper com validação | Dapper sem validação |
|---|---:|---:|---:|---:|
| Processo novo, transação externa (ms) | 73,260 | **44,138** | 71,882 | 72,344 |
| Aquecido, transação externa (µs) | 491,80 | 303,90 | 308,20 | **220,35** |
| Aquecido, sem transação externa (µs) | 609,30 | 262,05 | 264,40 | **179,15** |
| Bytes alocados, aquecido, transação externa | 3.952 | **1.952** | 2.048 | 2.080 |
| Viagens com commit externo | 3 | **2** | **2** | **2** |
| Viagens sem transação externa | 4 | **1** | **1** | **1** |

O Dapper sem validação também escreve em uma tabela com chave primária. A diferença é que seu SQL não verifica a configuração do índice. Acrescentar essa verificação ao Dapper elevou a mediana em 87,85 µs com commit externo. A diferença do TramaSql para a referência original foi de 83,55 µs. Essa comparação sustenta o custo do catálogo como principal explicação local. Não demonstra um limite absoluto para otimizações futuras.

O foco aquecido usa 3 processos por DLL, alternando a ordem entre as versões. Em cada processo, os sete métodos alternam posições ao longo de 200 rodadas. Descartamos as 40 primeiras, totalizando 480 observações por método. As colunas Dapper referem-se aos processos da DLL atual. Dividindo as rodadas em blocos consecutivos de oito por processo e comparando medianas dentro de cada bloco, a razão TramaSql/Dapper com transação externa foi 1,377 sem validação e 0,995 com validação. Os intervalos por estatísticas de ordem da mediana, com cobertura nominal de pelo menos 95%, foram [1,336, 1,478] e [0,972, 1,022]. Eles pressupõem blocos independentes e são exploratórios. A comparação com validação não demonstrou superioridade.

## O que é validado

O mapa guarda somente o SQL. Para uma chave simples, a consulta verifica objeto, unicidade e estado em [sys.indexes](https://learn.microsoft.com/en-us/sql/relational-databases/system-catalog-views/sys-indexes-transact-sql). Com [INDEX_COL](https://learn.microsoft.com/en-us/sql/t-sql/functions/index-col-transact-sql), exige o nome certo no primeiro ordinal e ausência de um segundo. Uma coluna INCLUDE não é uma coluna da chave. A chave composta usa a consulta geral, independente da ordem. O caminho otimizado só entra em ação para o provedor e dialeto padrão e uma entrada de cardinalidade fixa. Os demais casos mantêm o pipeline de lotes.

O SQL testa o índice antes do MERGE na mesma chamada. O MERGE preserva HOLDLOCK. A chamada parametrizada evita deixar uma transação implícita aberta e mantém as opções do chamador ao terminar. Uma transação externa nunca é confirmada pela biblioteca. Como no fluxo anterior, não execute migrações de esquema durante a escrita. Mudanças entre chamadas são revalidadas.

## Método

SQL Server LocalDB 17, PostgreSQL 18 via loopback, SQLite em memória e .NET 10 Release. Tabela vazia ou com valores iniciais conhecidos. A medição inclui escrita, construção do plano do mapa no primeiro uso e commit. Exclui abertura, preparação dos DTOs, início da transação externa, limpeza, carga inicial e conferência. A chamada independente da DLL anterior abre sua transação durante a medição. Verificamos todas as colunas após cada commit. São ensaios síncronos locais, sem latência de rede artificial.

Frio significa processo novo, biblioteca sem aquecimento e conexão já aberta. O cache do servidor e o do sistema operacional permanecem intactos. Para uma chave nova, são sete processos por método. A comparação de lotes usa também o mapa sobre arrays e uma medição suplementar na mesma conexão.

O executável é o mesmo nas comparações primárias. Apenas a DLL do núcleo difere. Hashes SHA-256 dos arquivos usados no ensaio.

| Arquivo | SHA-256 |
|---|---|
| Núcleo anterior | `547BA32FED73D9FAD3D7914341E4F37B52A99F3FB642EF8D0A397255675ECE5F` |
| Núcleo atual | `D01CD52D670625A5FC942F5A2E617786944FF072191CA74D350C735CD96744DD` |
| Comparador primário | `E133710E7C3468DAACBD99777B5CE765153DED7C8C659AACF699D4D5CEA7AA93` |

## Comparação nos três bancos

Medianas em milissegundos da DLL atual contra o Dapper sem checagem adicional. O menor tempo entre os métodos de cada linha está em negrito. Para uma chave simples em SQL Server, usamos a medição focada de `Upsert`. Nos outros dois bancos, a operação é `BulkUpsert` com array de um item. A primeira execução e a repetição aquecida usam transação externa e incluem o commit.

| Banco | Cache | Uma chave nova, TramaSql | Dapper |
|---|---|---:|---:|
| SQL Server | Frio | **44,138** | 72,344 |
| SQL Server | Aquecido | 0,304 | **0,220** |
| PostgreSQL | Frio | **72,184** | 93,089 |
| PostgreSQL | Aquecido | 0,574 | **0,558** |
| SQLite | Frio | **34,337** | 52,432 |
| SQLite | Aquecido | **0,088** | 0,091 |

A matriz ampla alterna a ordem de execução de Dapper e das estratégias disponíveis. São três processos por DLL com nove rodadas, das quais as duas primeiras são descartadas. As entradas incluem 1, 100 e 1.000 itens, duas e oito colunas, INSERT e UPSERT com chaves novas, existentes e mistas. Abaixo, UPSERT misto de duas colunas, com metade das chaves já existentes, cache aquecido e 21 amostras por célula.

| Banco | Linhas | Ordenado | Temporária | Dapper |
|---|---:|---:|---:|---:|
| SQL Server | 100 | **1,705** | 26,324 | 8,402 |
| SQL Server | 1.000 | **9,328** | 22,696 | 62,783 |
| PostgreSQL | 100 | **4,640** | 7,380 | 15,687 |
| PostgreSQL | 1.000 | 40,751 | **13,305** | 141,707 |
| SQLite | 100 | **0,410** | — | 0,457 |
| SQLite | 1.000 | **2,205** | — | 2,756 |

O ensaio amplo com um array de uma linha no SQL Server registrou 0,486 ms para `BulkUpsert` e 0,400 ms para o Dapper. O número de aquecimentos, as APIs e a composição das rodadas diferem do ensaio focado. As duas medições apontam na mesma direção.

## Reprodução

Prepare dois diretórios com o mesmo executável, adaptadores e dependências. Troque somente `TramaSql.dll` no diretório de referência. Configure `TRAMASQL_TEST_SQLSERVER` e `TRAMASQL_TEST_POSTGRESQL` para instâncias de teste.

```powershell
$comparacao = @{
    Before = 'artifacts/anterior/TramaSql.WriteBenchmarks.dll'
    After = 'tests/TramaSql.WriteBenchmarks/bin/Release/net10.0/TramaSql.WriteBenchmarks.dll'
    Output = 'artifacts/comparacao'
}
foreach ($etapa in 'Focus','Cold','Warm') {
    ./eng/benchmarks/Compare-Upserts.ps1 @comparacao -Phase $etapa
}
./eng/benchmarks/Compare-Upserts.ps1 @comparacao -Phase Cold -RepeatColdBatches
dotnet $comparacao.After SqlServer 1000 26 small Compare all artifacts/anterior/TramaSql.dll
```

[Medianas, extremos e alocação](benchmarks/escritas-upsert.csv) · [Comparações pareadas dos lotes](benchmarks/escritas-regressao.csv)

## Regressão dos lotes

Na primeira chamada de UPSERT misto com 1.000 linhas e duas colunas, as medianas de 12 processos novos foram as seguintes, em milissegundos.

| Banco | Ordenado | Temporária | Dapper |
|---|---:|---:|---:|
| SQL Server | **84,550** | 108,058 | 130,510 |
| PostgreSQL | 127,698 | **109,746** | 291,624 |
| SQLite | **34,657** | — | 50,461 |

Nos dez cenários frios de 100 e 1.000 linhas, pareamos os processos anterior e atual de cada rodada. Todos os intervalos para a mediana das razões incluem 1. Os extremos das estimativas centrais foram 0,921 no SQL Server e 1,070 no PostgreSQL, ambos no modo ordenado com 1.000 itens. Há variação suficiente para impedir uma garantia de ausência de regressão.

Na confirmação aquecida, cada par usa a mesma conexão e o mesmo driver, em transações independentes. O comparador carrega as duas DLLs em contextos de assembly separados. Invertemos a ordem de execução a cada rodada e, em outro processo, trocamos a DLL carregada no contexto padrão. O CSV usa a versão real em ambas as execuções. O DTO tem oito campos e projeta duas ou oito colunas. O INSERT usa o tamanho de bloco padrão do driver. Os UPSERTs ordenados usam blocos de 250 e os temporários, de 4.096.

Calculamos a média geométrica das razões atual/anterior de duas rodadas adjacentes com ordens opostas e a mediana dos blocos resultantes. Os limites inferior e superior usam estatísticas de ordem e caudas binomiais de até 2,5% cada. A razão pareada pode diferir da divisão das medianas de tempo. Os intervalos são exploratórios, sem correção por múltiplas comparações. Como critério de investigação, tratamos limite inferior acima de 1,05 como evidência de aumento superior a 5%. Esse critério não muda a meta de 1,00 para o UPSERT individual.

Nos 72 cenários aquecidos com 48 pares por cenário, nenhum limite inferior excedeu 1,00. Em 46 cenários o limite superior foi de até 1,05. Nos 26 restantes, a dispersão impede descartar aumentos superiores a 5%. O número de viagens no SQL Server permaneceu igual. A maior variação positiva da mediana de bytes alocados foi de 0,03%.

| Banco | Cenários | Menor razão pareada | Mediana das razões | Maior razão pareada |
|---|---:|---:|---:|---:|
| SQL Server | 28 | 0,960 | 1,000 | 1,041 |
| PostgreSQL | 28 | 0,969 | 1,004 | 1,034 |
| SQLite | 16 | 0,871 | 1,002 | 1,031 |

Também verificamos os valores após UPSERT misto de 100 mil linhas, duas colunas, em três rodadas pareadas sem descarte. O número reduzido de rodadas serve como alerta e não sustenta uma conclusão sobre paridade. As razões foram 0,980 e 1,003 no SQL Server, 0,952 e 0,958 no PostgreSQL, nas estratégias ordenada e temporária, respectivamente. O SQLite registrou 1,059, motivando uma repetição específica.

## Ajuste final para SQLite

A primeira versão otimizada para SQL Server, identificada acima como núcleo atual, apresentou um aumento pequeno no SQLite com 100 mil linhas. O primeiro teste de confirmação teve razão 1,015 em 48 pares e o segundo, 1,012 em 96 pares. A razão agregada foi 1,0124 [1,0077, 1,0189].

A revisão final mantém o SQL Server e otimiza também a reutilização de parâmetros do SQLite. Quando a projeção, a ordem e a quantidade de parâmetros são fixas, atribui os valores por posição. Mantém a extração e as verificações de chave a cada item. Conversores, fábricas, configuração de comandos e SQL de forma variável continuam no fluxo anterior. Não há alteração no mapeamento de leitura.

O primeiro teste suplementar carregou o alvo net8.0 do núcleo no runtime .NET 10. Descartamos essa confirmação por diferença no alvo de compilação. Os resultados primários, anteriores à otimização do SQLite, já usavam net10.0 em ambos os braços. O comparador agora rejeita DLLs cujo TargetFrameworkAttribute difere do alvo do executável. Repetimos a confirmação com a DLL de lib/net10.0 extraída do pacote local. Seu SHA-256 é `28F25608473471F402A9275725358386398206386CFDB121E6A4708122A59A99`.

## Resultado final

Repetimos a comparação direta da DLL final com Dapper em duas colunas. Uma linha é sempre uma chave nova. Nos lotes, metade das chaves já existe. Medianas em milissegundos incluindo commit, com o menor valor observado por linha em negrito. A frio, sete processos novos por célula. A quente, três processos com 120 rodadas e descarte de 40 no foco SQL Server, ou 16 rodadas e descarte de quatro nos demais cenários. Use o comparador com as opções `Single new`, `Pair new` ou `Pair mixed` para reproduzir a repetição aquecida. Para o ensaio frio, invoque um método por processo e uma rodada.

| Banco | Cache | Linhas | TramaSql ordenado | TramaSql temporária | Dapper original |
|---|---|---:|---:|---:|---:|
| SQL Server | Frio | 1 | **39,763** | — | 62,314 |
| SQL Server | Aquecido | 1 | 0,290 | — | **0,214** |
| SQL Server | Frio | 100 | 68,977 | 102,001 | **67,828** |
| SQL Server | Aquecido | 100 | **1,546** | 20,397 | 6,877 |
| SQL Server | Frio | 1.000 | **84,317** | 109,236 | 140,942 |
| SQL Server | Aquecido | 1.000 | **9,117** | 22,950 | 59,359 |
| PostgreSQL | Frio | 1 | **62,517** | — | 81,996 |
| PostgreSQL | Aquecido | 1 | 0,600 | — | **0,588** |
| PostgreSQL | Frio | 100 | **75,527** | 101,457 | 104,242 |
| PostgreSQL | Aquecido | 100 | **4,846** | 7,097 | 18,749 |
| PostgreSQL | Frio | 1.000 | 116,767 | **109,470** | 281,721 |
| PostgreSQL | Aquecido | 1.000 | 41,504 | **13,220** | 144,603 |
| SQLite | Frio | 1 | **31,077** | — | 46,752 |
| SQLite | Aquecido | 1 | **0,096** | — | 0,098 |
| SQLite | Frio | 100 | **31,701** | — | 45,840 |
| SQLite | Aquecido | 100 | **0,664** | — | 0,799 |
| SQLite | Frio | 1.000 | **39,344** | — | 59,564 |
| SQLite | Aquecido | 1.000 | **5,850** | — | 6,668 |

Com transação externa, uma chave nova no SQL Server levou 289,60 µs após aquecimento. Dapper levou 214,30 µs sem verificar o índice e 291,85 µs com a verificação. O acréscimo da checagem no controle foi de 77,55 µs e a diferença entre TramaSql e Dapper original foi de 75,30 µs. A razão pareada por blocos foi 1,336 [1,273, 1,370] sem validação e 0,987 [0,954, 1,018] com validação. Sem transação externa, as medianas foram 249,90 µs, 166,80 µs e 251,70 µs, respectivamente. A versão final mantém as alocações aquecidas e as viagens do ensaio focado anterior.

**Conclusão.** O TramaSql superou o Dapper convencional na primeira chamada e teve mediana ligeiramente menor com a mesma validação a quente. A diferença entre as implementações validadas é inconclusiva. Não houve paridade com o SQL original aquecido. O Dapper também teve mediana menor no lote frio de 100 linhas do SQL Server. O desempenho relativo a Dapper e a regressão relativa à DLL anterior são comparações distintas.

### Lotes após o ajuste do SQLite

[Comparação final com Dapper](benchmarks/escritas-upsert-final.csv) · [Regressões pareadas finais](benchmarks/escritas-regressao-final.csv)

Refizemos a comparação na mesma conexão nos 72 cenários de 100 e 1.000 linhas, com 48 pares por cenário. Nenhum limite inferior ultrapassou 1,00. Em 55 cenários o limite superior foi de até 1,05. Nos demais 17, os dados não descartam uma regressão superior a 5%. As viagens no SQL Server ficaram iguais. A maior variação positiva na mediana de bytes foi inferior a 0,003%.

| Banco | Cenários | Menor razão | Mediana das razões | Maior razão |
|---|---:|---:|---:|---:|
| SQL Server | 28 | 0,955 | 0,998 | 1,019 |
| PostgreSQL | 28 | 0,980 | 0,997 | 1,029 |
| SQLite | 16 | 0,883 | 0,939 | 1,036 |

O INSERT de 1.000 linhas com oito colunas no PostgreSQL ficou em 0,997 [0,968, 1,026]. O aumento observado no teste suplementar com alvos diferentes não se reproduziu.

No SQLite com 100 mil linhas, duas colunas e chaves mistas, a razão foi **1,003 [0,993, 1,015]** em 144 pares de seis processos. As medianas anterior e final foram 195,914 e 196,564 ms. Ambas alocaram 39.202.520 bytes na thread. A pequena regressão da primeira etapa deixou de ser distinguível da variação local. Nos outros bancos, a avaliação de 100 mil linhas restringiu-se à primeira etapa com três pares.
