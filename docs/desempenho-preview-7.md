# Desempenho da prévia 7 frente ao Dapper

Com 1.000 linhas aquecidas, as medianas pareadas dos modos compatível e estrito ficaram abaixo do Dapper nos dois bancos, com intervalos inteiramente abaixo de 1,00. A primeira consulta estrita com 1.000 linhas no SQL Server manteve a economia de 22.528 B no BenchmarkDotNet. Nos perfis com maior variação, as repetições focadas favoreceram a biblioteca. A matriz principal ainda admite incerteza em 12 das 24 comparações.

## O que foi medido

A consulta síncrona parametrizada devolve todos os pares `Id` e `Nome` em ordem, em uma `List<T>`. Cada braço abre a conexão no preparo. Os três usam o mesmo SQL, os mesmos valores e a mesma classe de destino. A conferência independente verificou o conteúdo e a ordem nos dois bancos. O preparo da tabela, incluindo os inserts feitos com Dapper, ocorre antes do cronômetro. “Frio” significa a primeira consulta medida em um processo novo. O banco e o sistema operacional podem ter páginas em cache. [Benchmark e verificação de equivalência](../tests/ConnectionFactory.PerformanceTests/QueryBenchmarks.cs)

Ambiente local em Windows 11, Intel Core i7-12700H, .NET 10.0.15 e BenchmarkDotNet 0.15.8. Dapper 2.1.79, Microsoft.Data.Sqlite 10.0.14 em memória e Microsoft.Data.SqlClient 7.1.0 com SQL Server LocalDB. Os resultados tratam da API síncrona e dessa projeção. [Plano e critérios de aceite](plano-paridade-dapper-preview6.md)

## Mudanças no mapeamento

- No SQLite, o plano reconhece os nomes e a ordem das colunas. O tipo de armazenamento pode mudar entre linhas e entre execuções. Para propriedades `long`, `double` e `string` de classes com construtor vazio, o materializador em IL consulta o tipo do **valor atual** pela API pública do SQLitePCLRaw que acompanha o driver. Quando coincide com o destino, chama o getter público do leitor. Os demais valores, inclusive `NULL`, seguem pelas regras de conversão e nulabilidade existentes. A biblioteca resolve a API na montagem do próprio driver e continua usando ADO.NET quando ela está indisponível. [Materializador SQLite](../src/ConnectionFactory/Mapping/SqliteStorageClass.cs) · [Leitura no driver de referência](https://github.com/dotnet/efcore/blob/v10.0.14/src/Microsoft.Data.Sqlite.Core/SqliteValueReader.cs)
- No SQL Server, o modo compatível também seleciona getters tipados para colunas de texto e inteiros com o tipo CLR exato. Um `NULL` mantém o inicializador da propriedade nesse modo. No modo estrito, a nulabilidade de escrita determina se o valor é aceito. O cache distingue o tipo concreto de leitor nos dois modos. [Seleção dos getters](../src/ConnectionFactory/Mapping/RowMaterializer.cs) · [Regras de leitura](../src/ConnectionFactory/Mapping/DataValue.cs)
- Na primeira consulta, uma classe pequena com construtor público vazio pode associar suas propriedades por posição depois de validar todos os nomes, setters, atributos e a ausência de duplicatas. Aliases, listas parciais, ordens diferentes e construtores com argumentos continuam usando a resolução por nome. [Resolução da projeção](../src/ConnectionFactory/Mapping/ProjectionResolver.cs)

## Método de confirmação

A matriz principal do BenchmarkDotNet tem 36 benchmarks. O perfil frio usa três processos por caso, uma operação por processo e nenhum aquecimento. O aquecido usa `ShortRun`, com três iterações medidas. A razão das médias foi calculada dos valores em nanossegundos, antes do arredondamento. As alocações vêm do `MemoryDiagnoser`.

O ensaio complementar compara também a DLL da prévia 6. A cada uma das 14 rodadas frias, cada braço inicia um processo novo, com a ordem sorteada e registrada. São 420 processos para seis combinações de banco e cardinalidade, com cinco braços em cada combinação. No aquecido, cada um dos 14 processos mede todos os braços e alterna sua ordem durante 24 blocos. Primeiro calcula-se a mediana das razões dentro do processo e depois a mediana entre processos. Cada processo contribui com uma única observação por comparação.

Os intervalos da tabela usam a segunda e a décima terceira razões ordenadas entre as 14 observações. Sob a hipótese de rodadas independentes, o limite de Bonferroni dá cobertura simultânea de pelo menos 95,6% para as 24 medianas contra o Dapper. O mesmo cálculo é apresentado separadamente no CSV para as 24 comparações contra a prévia 6. Se o intervalo cruza 1,00, a medição admite vantagem para qualquer lado.

## Latência contra o Dapper

Na matriz curta, 20 das 24 razões das médias ficaram em até 1,00. No ensaio pareado, 23 das 24 medianas ficaram abaixo de 1,00. Os intervalos simultâneos ficaram inteiramente abaixo de 1,00 em 12 comparações e cruzaram o alvo nas outras 12. O SQL Server estrito aquecido com uma linha teve mediana pareada de 1,0082. A paridade estatística para a matriz inteira permanece em aberto.

| Banco | Cache | Linhas | Média BenchmarkDotNet compatível / estrito | Compatível pareado [intervalo] | Estrito pareado [intervalo] |
| --- | --- | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 0,866 / 0,833 | 0,877 [0,639–0,985] | 0,858 [0,672–1,066] |
| SQLite | Frio | 100 | 0,765 / 0,815 | 0,790 [0,650–0,999] | 0,771 [0,690–1,014] |
| SQLite | Frio | 1.000 | 0,908 / 1,206 | 0,826 [0,732–0,996] | 0,880 [0,828–1,012] |
| SQLite | Aquecido | 1 | 0,843 / 0,865 | 0,899 [0,875–0,953] | 0,899 [0,879–0,921] |
| SQLite | Aquecido | 100 | 0,878 / 0,984 | 0,891 [0,822–0,909] | 0,889 [0,869–0,919] |
| SQLite | Aquecido | 1.000 | 0,913 / 0,906 | 0,893 [0,867–0,906] | 0,895 [0,875–0,902] |
| SQL Server | Frio | 1 | 0,994 / 0,803 | 0,876 [0,694–1,325] | 0,832 [0,693–1,052] |
| SQL Server | Frio | 100 | 1,052 / 1,071 | 0,903 [0,661–1,047] | 0,903 [0,665–1,032] |
| SQL Server | Frio | 1.000 | 0,863 / 0,826 | 0,920 [0,794–1,267] | 0,967 [0,789–1,131] |
| SQL Server | Aquecido | 1 | 0,877 / 0,844 | 0,985 [0,952–1,055] | 1,008 [0,949–1,037] |
| SQL Server | Aquecido | 100 | 0,996 / 1,296 | 0,982 [0,929–1,034] | 0,957 [0,930–0,983] |
| SQL Server | Aquecido | 1.000 | 0,897 / 0,687 | 0,954 [0,918–0,998] | 0,941 [0,913–0,975] |

### Repetições dos casos divergentes

Uma nova série BenchmarkDotNet mediu os quatro casos acima do alvo na matriz curta e a divergência de uma linha no ensaio pareado. Nas séries frias foram 20 processos por método. Nas aquecidas foram três processos, cinco iterações de aquecimento e nove de medição por processo, com o tratamento padrão de outliers do BenchmarkDotNet. A tabela mostra médias. Os relatórios originais e as observações por processo permanecem nas evidências.

| Banco, perfil e linhas | Dapper | Compatível | Estrito | Compatível / Dapper | Estrito / Dapper |
| --- | ---: | ---: | ---: | ---: | ---: |
| SQLite, frio, 1.000 | 25,47 ms | 22,39 ms | 22,46 ms | 0,879 | 0,882 |
| SQL Server, frio, 100 | 34,75 ms | 32,86 ms | 33,26 ms | 0,945 | 0,957 |
| SQL Server, aquecido, 100 | 101,30 µs | 92,45 µs | 96,12 µs | 0,913 | 0,949 |
| SQL Server, aquecido, 1 | 73,84 µs | 62,83 µs | 63,82 µs | 0,851 | 0,864 |

O caso de uma linha aquecida no SQL Server recebeu ainda uma confirmação pareada isolada. Cada um dos 40 novos processos mediu os três métodos na mesma conexão, com 36 blocos de 72 consultas por método e alternância de ordem. A mediana das razões foi **0,9870 no compatível [0,9803–0,9927]** e **0,9874 no estrito [0,9759–0,9983]**. Os limites são as observações ordenadas 13 e 28 de cada método, com cobertura simultânea mínima de 96,68% para essas duas medianas. Essa série focalizada explica a diferença de conclusão entre a matriz pareada original, com 14 processos, e a repetição com 40. Os intervalos dessa confirmação se aplicam somente ao caso de uma linha aquecida.

No diagnóstico por etapa da prévia 6, com uma linha no SQL Server a abertura do leitor levou cerca de 102 µs e a leitura com materialização, cerca de 6 µs. Esses tempos vieram do executor instrumentado e não são parcelas dos tempos do BenchmarkDotNet. Testamos também `SqlCommand.EnableOptimizedParameterBinding` em oito processos com a mesma consulta. Com uma linha, o tempo relativo a deixar a opção desativada foi 0,999 no compatível e 1,010 no estrito. A prévia mantém a configuração padrão do driver.

## Alocação por consulta com 1.000 linhas

| Banco | Cache | Dapper | Compatível | Estrito | Economia em cada modo |
| --- | --- | ---: | ---: | ---: | ---: |
| SQLite | Frio | 121.520 B | 98.736 B | 98.736 B | 22.784 B |
| SQLite | Aquecido | 121.472 B | 97.048 B | 97.048 B | 24.424 B |
| SQL Server | Frio | 122.680 B | 100.152 B | 100.152 B | 22.528 B |
| SQL Server | Aquecido | 122.624 B | 98.456 B | 98.456 B | 24.168 B |

Com uma linha fria, o custo fixo ainda deixa os dois modos acima do Dapper em bytes alocados. O CSV traz os valores absolutos de tempo e memória em todas as cardinalidades. [Matriz de latência, alocação e intervalos](benchmarks/preview7.csv)

O contador direto `GC.GetAllocatedBytesForCurrentThread` também envolveu a primeira chamada de cada processo, incluindo a criação do plano. No SQLite com 1.000 linhas, as medianas foram 144.112 B no Dapper, 124.128 B no compatível e 124.056 B no estrito. No SQL Server foram 148.416 B, 121.392 B e 133.592 B, respectivamente. Nesse último cenário, cada braço apresentou dois patamares separados por 12.336 B. Os 14 processos do estrito ficaram entre 121.256 B e 133.592 B. O menor valor observado do Dapper foi 148.416 B.

## Comparação com a prévia 6

Com 1.000 linhas aquecidas no SQLite, a mediana caiu **10,6% no compatível** e **9,6% no estrito**. Os intervalos ficaram abaixo de 1,00 nos dois modos. No SQL Server estrito com 1.000 linhas, as medianas relativas à prévia 6 foram 0,988 no frio e 1,024 no aquecido. Os dois intervalos admitem variação nas duas direções. A economia de 22.528 B na primeira consulta estrita ao SQL Server foi preservada. No conjunto, sete das 24 medianas ficaram acima da prévia 6, todas com intervalos que cruzam 1,00.

## Verificação funcional e reprodução

A solução compilou em Release com avisos tratados como erros. Os 118 testes passaram, com zero falhas e zero ignorados, incluindo SQLite, SQL Server LocalDB e PostgreSQL 18. Entre os novos casos estão conversão de colunas que alternam número e texto, limites de `Int64`, ponto flutuante, Unicode, `NULL` com inicializador e alternância de provedor para o mesmo DTO. Os pacotes do núcleo e de DI passaram pelo `pack` com a prévia 6 como referência de API e contêm assemblies para .NET 8, 9 e 10. O consumidor SQLite instalou o núcleo do feed local, executou as consultas e verificou os diagnósticos CF0001 e CF0002 nos três frameworks.

Para reproduzir a matriz curta, execute em PowerShell na raiz do repositório. O verificador confere os valores antes de iniciar a medição de cada banco.

```powershell
$project = 'tests/ConnectionFactory.PerformanceTests'
dotnet build $project -c Release
if ($LASTEXITCODE) { throw 'Falha de compilação' }
$methods = @('*DapperQuery*', '*ConnectionFactoryQuery*', '*ConnectionFactoryStrict*')
foreach ($database in 'sqlite', 'sqlserver') {
    $env:CF_BENCH_SQLSERVER = if ($database -eq 'sqlserver') {
        'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=tempdb;Encrypt=false'
    } else { $null }
    dotnet run --no-build -c Release --project $project -- --verify
    if ($LASTEXITCODE) { throw 'Falha de equivalência' }
    foreach ($profile in 'cold', 'warm') {
        $switches = if ($profile -eq 'cold') { @('--cold') } else { @() }
        $benchArgs = @($switches | Where-Object { $_ }) + @('--filter') + $methods +
            @('--exporters', 'json', '--artifacts', "artifacts/benchmarks/repeticao-preview7/$database-$profile")
        dotnet run --no-build -c Release --project $project -- @benchArgs
        if ($LASTEXITCODE) { throw 'Falha de benchmark' }
    }
}
```

As DLLs .NET 10 usadas no ensaio pareado foram conferidas contra os pacotes locais. SHA-256 da prévia 6 é `73ece56b6ebe215066ee5165468690e7af42a4bfac98a7604bbb7b0bfe6c07e0` e da prévia 7 é `7e2024c71fa4e1fda2aed5eaa97d44dacff3c15838206701a472fe43caac34a1`. O arquivo de evidências inclui DLLs, fontes do executor, observações por processo, relatórios do BenchmarkDotNet, configuração e resultado dos testes. [Evidências e reprodução do ensaio pareado](../artifacts/benchmarks/desempenho-preview7-evidencias.zip)
