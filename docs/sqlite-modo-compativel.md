# Leitura de propriedades no modo compatível

Com cache aquecido e 1.000 linhas, a mediana do modo compatível no SQLite foi **699,65 µs**, frente a **718,00 µs** do Dapper. A razão de **0,97×** atende ao limite de 1,25×. Na implementação anterior medida nesta rodada, a razão era 1,35×. As alocações ficaram em 121.312 B no ConnectionFactory e 121.472 B no Dapper.

## Escopo e critério de aceite

Comparar as medianas de `ConnectionFactoryQuery` e `DapperQuery` no SQLite em memória, com projeção aquecida de 1.000 linhas. A meta é uma razão de tempo de até 1,25. Repetir também as séries fria e aquecida no SQL Server LocalDB, com 1, 100 e 1.000 linhas, nos modos compatível e estrito. A referência é uma cópia da implementação imediatamente anterior. Cada cenário usa a mesma consulta parametrizada, DTO, conexão aberta e lista de resultados.

```mermaid
flowchart LR
    A[Propriedade no modo compatível] --> B[Ler a coluna uma vez]
    B --> C{Valor é DBNull?}
    C -->|Sim| D[Preservar o inicializador]
    C -->|Não| E[Obter valor tipado ou converter]
    E --> F[Chamar setter]
```

O plano mantém a resolução de aliases, nulabilidade, obrigatoriedade e diagnóstico por membro. Os testes exercitam nulos entre valores válidos e conversões com o tipo variando entre linhas da mesma projeção.

## Como o Dapper materializa esta consulta

O pacote Dapper 2.1.79 identifica o desserializador pelo tipo e pelo esquema da projeção, incluindo nomes, tipos e ordem das colunas. Em `QueryImpl<T>`, obtém o delegado antes do laço de leitura. Para um objeto como `PedidoLinha`, gera um `DynamicMethod` com as atribuições aos membros. O ConnectionFactory já reutilizava um leitor gerado para esse DTO. [Consulta e emissão do Dapper](https://github.com/DapperLib/Dapper/blob/72a54c475f75e18cb93cba0809d00a5e6e49efd9/Dapper/SqlMapper.cs#L1198-L1250) · [Cache por projeção](https://github.com/DapperLib/Dapper/blob/72a54c475f75e18cb93cba0809d00a5e6e49efd9/Dapper/SqlMapper.TypeDeserializerCache.cs#L139-L158)

Para as propriedades `long` e `string` medidas aqui, o Dapper carrega o valor pelo ordinal e testa `DBNull` no objeto já obtido. Tipos configurados para `GetFieldValue<T>` têm outro caminho. No Microsoft.Data.Sqlite, tanto `IsDBNull` quanto `GetValue` checam o estado da linha, e a obtenção do valor também consulta seu tipo SQLite. Verificar o nulo antes de pedir um valor presente duplicava parte do trabalho do provedor. [Leitura de valores no Dapper](https://github.com/DapperLib/Dapper/blob/72a54c475f75e18cb93cba0809d00a5e6e49efd9/Dapper/SqlMapper.cs#L3728-L3765) · [SqliteDataRecord](https://github.com/dotnet/efcore/blob/v10.0.14/src/Microsoft.Data.Sqlite.Core/SqliteDataRecord.cs#L45-L60) · [SqliteValueReader](https://github.com/dotnet/efcore/blob/v10.0.14/src/Microsoft.Data.Sqlite.Core/SqliteValueReader.cs#L370-L380)

No ConnectionFactory, o novo leitor compatível usa `GetValue` uma vez por propriedade. Um `DBNull` pula o setter e preserva o inicializador. Um valor que já tem o tipo do membro segue para o setter. Outros tipos passam pela conversão existente com diagnóstico de coluna, ordinal, membro e tipo. A decisão pelo tipo do valor a cada linha permite ler, por exemplo, um inteiro e um decimal em texto na mesma coluna SQLite. O materializador por expressão usa a mesma regra para as propriedades graváveis após o construtor. [Tipagem dos valores no SQLite](https://sqlite.org/datatype3.html)

A API medida devolve uma lista de objetos e strings que sobrevivem ao fechamento do leitor. O custo identificado estava nas chamadas ao provedor. A implementação usa uma variável local tipada para passar o valor ao setter e dispensa buffers auxiliares, cópias de memória e pinning.

## BenchmarkDotNet nos dois bancos

Medianas das três medidas por caso. As duas últimas colunas expressam o tempo do modo compatível dividido pelo tempo do Dapper na respectiva série. Uma razão abaixo de 1 indica tempo mediano menor. As duas implementações consultaram exatamente os mesmos IDs e nomes.

| Banco | Cache | Linhas | Dapper | Compatível | Estrito | Razão antes | Razão depois |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| SQLite | Aquecido | 1 | 16,89 µs | 14,79 µs | 11,24 µs | 1,02× | 0,88× |
| SQLite | Aquecido | 100 | 78,52 µs | 77,04 µs | 77,49 µs | 0,82× | 0,98× |
| SQLite | Aquecido | 1.000 | 718,00 µs | 699,65 µs | 696,75 µs | 1,35× | 0,97× |
| SQLite | Frio | 1 | 14,91 ms | 16,24 ms | 15,55 ms | 1,39× | 1,09× |
| SQLite | Frio | 100 | 13,90 ms | 15,11 ms | 16,07 ms | 0,99× | 1,09× |
| SQLite | Frio | 1.000 | 14,72 ms | 16,71 ms | 20,06 ms | 1,27× | 1,14× |
| SQL Server | Aquecido | 1 | 56,35 µs | 56,04 µs | 55,47 µs | 0,97× | 0,99× |
| SQL Server | Aquecido | 100 | 68,75 µs | 82,36 µs | 75,84 µs | 1,66× | 1,20× |
| SQL Server | Aquecido | 1.000 | 209,91 µs | 211,69 µs | 210,89 µs | 1,37× | 1,01× |
| SQL Server | Frio | 1 | 22,03 ms | 22,67 ms | 20,04 ms | 1,26× | 1,03× |
| SQL Server | Frio | 100 | 19,41 ms | 20,16 ms | 20,90 ms | 1,21× | 1,04× |
| SQL Server | Frio | 1.000 | 21,60 ms | 20,77 ms | 21,36 ms | 1,24× | 0,96× |

No alvo de 1.000 linhas aquecidas no SQLite, a média também ficou dentro da meta (695,96 µs contra 710,03 µs). A alocação dos dois modos do ConnectionFactory foi de 121.312 B por consulta nas duas versões no SQLite. No SQL Server, passou de 122.681 B para 122.680 B. Na série final o Dapper alocou 121.472 B e 122.624 B, respectivamente.

O ShortRun variou entre execuções inteiras. Por exemplo, com 1.000 linhas aquecidas no SQL Server, o controle Dapper passou de 546,12 µs para 209,91 µs. Atribuir essa variação inteira à mudança no materializador misturaria o efeito do código com o do ambiente. O ensaio alternado abaixo compara as duas versões ao longo das mesmas rodadas.

## Antes e depois com ordem alternada

Cada célula mostra a variação percentual do tempo da implementação nova em relação à anterior. Valores negativos indicam redução. A primeira tabela usa dez pares por célula e processos separados para cada medição.

| Banco | Linhas | Frio compatível | Frio estrito | Aquecido compatível | Aquecido estrito |
| --- | ---: | ---: | ---: | ---: | ---: |
| SQLite | 1 | -10,3% | -7,7% | -0,1% | +9,0% |
| SQLite | 100 | -3,3% | -7,1% | -6,1% | -5,2% |
| SQLite | 1.000 | -12,8% | -3,2% | -20,8% | +3,3% |
| SQL Server | 1 | +9,6% | -8,3% | -1,1% | +2,7% |
| SQL Server | 100 | -14,4% | +5,6% | -0,4% | -17,7% |
| SQL Server | 1.000 | -5,2% | -8,0% | -4,9% | +3,8% |

Nas dez rodadas, o SQLite compatível com 1.000 linhas aquecidas melhorou em todos os pares. O SQL Server compatível melhorou em oito dos dez pares nesse volume. Para o SQLite estrito de uma linha aquecida, a primeira tabela sugeriu aumento de 9,0% em tempo, com sete pares mais lentos. No SQL Server frio, os sinais que mereceram repetição foram o compatível de uma linha e o estrito de 100 linhas, ambos com sete pares mais lentos.

### Confirmação aquecida no mesmo processo

Em dois processos independentes, a sonda carregou as duas versões em contextos de carregamento separados, compartilhando Dapper e os provedores. Cada versão abriu sua própria conexão e preparou a mesma tabela. Após aquecer os seis métodos por pelo menos 96 ciclos e 1,5 s, alternou os blocos dos dois modos e do controle Dapper de cada contexto durante 24 rodadas por processo. A segunda execução inverteu a ordem de carregamento, os bancos e os volumes. A tabela mostra a mediana de 48 variações pareadas por célula. O controle compara o mesmo Dapper nos dois contextos.

| Banco | Linhas | Compatível | Estrito | Controle Dapper |
| --- | ---: | ---: | ---: | ---: |
| SQLite | 1 | -4,1% | +2,2% | +3,2% |
| SQLite | 100 | -16,9% | -1,6% | +1,3% |
| SQLite | 1.000 | -18,9% | +3,9% | +0,7% |
| SQL Server | 1 | -1,0% | +1,0% | +0,4% |
| SQL Server | 100 | -2,2% | -0,4% | -1,6% |
| SQL Server | 1.000 | -6,6% | +1,9% | +0,1% |

O ganho do SQLite compatível com 1.000 linhas foi de 18,9% nesse protocolo, com redução em 46 dos 48 pares. No SQL Server, o ganho foi de 6,6%, com redução em 42 de 48. No caso de uma linha estrita no SQLite, o aumento observado caiu de 9,0% para 2,2% (26 de 48 pares mais lentos), e o controle Dapper variou +3,2%. Para 1.000 linhas estritas, a variação foi de +3,9% no SQLite e +1,9% no SQL Server, com 28 de 48 pares mais lentos em ambos. Os resultados distinguem o ganho recorrente no modo compatível das diferenças pequenas observadas no modo estrito.

### Confirmação fria no SQL Server

Outros 24 pares por cenário repetiram as duas combinações com aumentos na primeira série fria. Cada primeira consulta ocorreu em processo novo. A ordem das versões e dos dois volumes alternou entre as rodadas. A última coluna usa a mediana das razões de cada par.

| Cenário | Antes | Depois | Pares mais lentos | Variação pareada |
| --- | ---: | ---: | ---: | ---: |
| Compatível, 1 linha | 40,71 ms | 39,98 ms | 11/24 | −2,7% |
| Estrito, 100 linhas | 43,80 ms | 43,80 ms | 9/24 | −3,9% |

Os aumentos iniciais de 9,6% e 5,6% não se repetiram nessa medição dedicada. As observações acima são locais e dependem do DTO, do provedor e do tamanho da consulta.

## Contratos verificados

A solução compilou em Release para os três frameworks de destino, sem avisos nem erros, e passou na verificação de formatação. Passaram 39 testes no Windows, incluindo SQL Server LocalDB, e os 35 testes portáveis no Linux. O comando `--verify` confirmou a equivalência das cinco implementações em ambos os bancos para 1, 100 e 1.000 linhas.

Um teste com um leitor instrumentado confirmou quatro chamadas a `GetValue` e zero chamadas a `IsDBNull` na fronteira do materializador para duas linhas de duas propriedades, incluindo um valor nulo. Outros contratos exercitam projeção estrita inválida mesmo sem linhas, conversão com a coluna mudando de tipo, inicializador de propriedade após construtor parametrizado e diagnóstico de conversão com alias.

## Protocolo de medição

Windows 11 x64, Intel Core i7-12700H, SDK 11.0.100, runtime .NET 10.0.15 e Release. BenchmarkDotNet 0.15.8, Dapper 2.1.79, Microsoft.Data.Sqlite.Core 10.0.14 em memória, Microsoft.Data.SqlClient 7.1.0 e SQL Server LocalDB 17.0.4025.3 na mesma máquina. Cada provedor usa a mesma tabela com 1.000 pedidos, filtro parametrizado por quantidade e ordenação por chave. O preparo usa Dapper `Execute`. Cada método retorna a lista materializada de IDs e nomes. O teste `--verify` confere valores e ordem para as cinco implementações. A abertura da conexão e a carga da tabela ficam fora da medição.

- **Frio.** O BenchmarkDotNet cria três processos e mede uma primeira invocação por processo, com zero iterações de aquecimento. O cache do banco e o do sistema operacional seguem a política normal da máquina.
- **Aquecido.** O job ShortRun executa três iterações de aquecimento e três medidas. Comparamos a mediana do ConnectionFactory com a mediana do Dapper para o mesmo banco, volume, versão e estado de cache.
- **Regressões.** O ensaio adicional alterna as duas versões e o controle Dapper em dez rodadas por volume e banco, totalizando 300 processos. As cinco variantes ocupam cada posição duas vezes. Cada processo mede a primeira consulta, confere a lista inteira, aquece por pelo menos 64 consultas e 400 ms e mede nove blocos de 32 consultas. O valor aquecido de cada processo é a mediana dos nove blocos. Na tabela de regressões, a variação é a mediana das dez diferenças percentuais pareadas, calculadas contra a versão anterior da mesma rodada. Por isso ela pode diferir da variação entre duas medianas do ShortRun.

Para reproduzir as séries do BenchmarkDotNet, execute os comandos na raiz do repositório, com SQL Server LocalDB disponível.

```powershell
$project = 'tests/ConnectionFactory.PerformanceTests'
dotnet build $project -c Release
foreach ($provider in 'sqlite','sqlserver') {
    if ($provider -eq 'sqlserver') {
        $env:CF_BENCH_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=tempdb;Encrypt=false'
    } else {
        Remove-Item Env:CF_BENCH_SQLSERVER -ErrorAction SilentlyContinue
    }
    dotnet run --no-build -c Release --project $project -- --verify
    dotnet run --no-build -c Release --project $project -- --filter '*' --exporters json --artifacts "artifacts/benchmarks/$provider-aquecido"
    dotnet run --no-build -c Release --project $project -- --cold --filter '*' --exporters json --artifacts "artifacts/benchmarks/$provider-frio"
}
```

A entrega local `artifacts/benchmarks/sqlite-modo-compativel.zip` reúne as amostras do BenchmarkDotNet e dos ensaios pareados, os executores e os assemblies comparados.
