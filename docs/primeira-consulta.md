# Primeira consulta e mapeamento estrito

Este relatório registra a implementação anterior à leitura única por propriedade. [Medições após otimizar o modo compatível](sqlite-modo-compativel.md)

A primeira leitura de um `PedidoLinha` com mapeamento estrito caiu de **39,78 para 31,46 ms no SQLite** e de **45,37 para 40,97 ms no SQL Server LocalDB**. Cada valor é a mediana de dez processos. Para 1.000 linhas, a redução foi de **20,4% no SQLite** e **16,5% no SQL Server**. A alteração beneficia classes concretas com construtor público sem parâmetros e propriedades graváveis, em runtimes com compilação dinâmica.

## Como o materializador funciona

O gerador resolve colunas e membros uma vez por projeção. Para uma classe com construtor vazio, emite um único método que cria a instância, lê os valores com `DataValue.Read<T>` e chama cada setter. Essa escolha elimina a montagem e compilação da árvore de expressões desse caminho. O mesmo leitor atende a primeira linha e as consultas seguintes que reutilizarem o plano.

```mermaid
flowchart TD
    A[Obter esquema e modo de mapeamento] --> B{Plano no cache?}
    B -->|Sim| F[Ler com o plano da projeção]
    B -->|Não| C[Resolver aliases, construtor e obrigatoriedade]
    C --> D{Classe concreta com construtor vazio e compilação dinâmica?}
    D -->|Sim| E[Emitir um leitor que chama os setters]
    D -->|Não| G[Preparar o leitor por expressão]
    E --> H[Guardar plano com o modo e o esquema]
    G --> H
    H --> F
```

O diagrama descreve projeções de objetos. A leitura escalar continua usando a primeira coluna. Records com construtor parametrizado e structs continuam com o materializador por expressão. As duas estratégias usam as mesmas regras para escolher o construtor, reconhecer `[Column]` e `[NotMapped]`, detectar colunas ambíguas e exigir membros obrigatórios. Em modo compatível, um `NULL` preserva o inicializador da propriedade. Em modo estrito, atribui nulo a um membro anulável e gera erro com coluna, ordinal, membro e tipo quando o destino exige valor.

## Antes e depois da primeira consulta

Cada célula de tempo é a mediana de dez primeiras consultas em processos novos. O ganho é `1 − mediana depois / mediana antes`. As rodadas alternaram a ordem dos executores. A última coluna conta em quantas rodadas a implementação nova foi mais rápida que a anterior.

| Banco | Linhas | Modo | Antes | Depois | Redução | Rodadas mais rápidas |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| SQLite | 1 | Compatível | 37,81 ms | 26,26 ms | 30,6% | 10/10 |
| SQLite | 1 | Estrito | 39,78 ms | 31,46 ms | 20,9% | 10/10 |
| SQLite | 1.000 | Compatível | 39,95 ms | 28,35 ms | 29,0% | 10/10 |
| SQLite | 1.000 | Estrito | 38,08 ms | 30,32 ms | 20,4% | 10/10 |
| SQL Server | 1 | Compatível | 45,27 ms | 36,39 ms | 19,6% | 8/10 |
| SQL Server | 1 | Estrito | 45,37 ms | 40,97 ms | 9,7% | 10/10 |
| SQL Server | 1.000 | Compatível | 46,40 ms | 37,45 ms | 19,3% | 10/10 |
| SQL Server | 1.000 | Estrito | 49,77 ms | 41,55 ms | 16,5% | 8/10 |

O controle do Dapper nesse ensaio mediu 25,44 e 26,37 ms para 1 e 1.000 linhas no SQLite, e 34,64 e 37,91 ms no SQL Server. O maior ganho absoluto em modo estrito foi de 8,32 ms na leitura de uma linha no SQLite. A ordem alternada ajuda a reduzir a influência das variações do ambiente entre execuções inteiras do BenchmarkDotNet.

## ConnectionFactory e Dapper após a alteração

Medianas do BenchmarkDotNet. A coluna Dapper usa `Query<T>` com configuração padrão. As colunas compatível e estrito usam a mesma API de consulta do ConnectionFactory. O arquivo de resultados inclui também ADO.NET manual e o protótipo que acrescenta verificações específicas ao Dapper para este DTO.

| Banco | Cache | Linhas | Dapper | ConnectionFactory compatível | ConnectionFactory estrito |
| --- | --- | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 25,02 ms | 28,59 ms | 29,57 ms |
| SQLite | Frio | 100 | 21,15 ms | 24,96 ms | 26,69 ms |
| SQLite | Frio | 1.000 | 21,86 ms | 25,04 ms | 29,67 ms |
| SQLite | Aquecido | 1 | 11,76 µs | 10,82 µs | 11,07 µs |
| SQLite | Aquecido | 100 | 85,02 µs | 93,00 µs | 76,83 µs |
| SQLite | Aquecido | 1.000 | 695,20 µs | 894,93 µs | 695,10 µs |
| SQL Server | Frio | 1 | 32,82 ms | 36,55 ms | 35,87 ms |
| SQL Server | Frio | 100 | 30,99 ms | 33,83 ms | 38,04 ms |
| SQL Server | Frio | 1.000 | 31,75 ms | 34,92 ms | 37,85 ms |
| SQL Server | Aquecido | 1 | 67,68 µs | 54,71 µs | 54,99 µs |
| SQL Server | Aquecido | 100 | 89,82 µs | 92,76 µs | 114,98 µs |
| SQL Server | Aquecido | 1.000 | 324,79 µs | 330,79 µs | 320,28 µs |

Com 1.000 linhas e cache frio, a distância do modo estrito para o Dapper foi de **7,81 ms no SQLite** e **6,10 ms no SQL Server**. Com cache aquecido, as medianas do modo estrito ficaram a menos de 0,1% e 1,4% das do Dapper, respectivamente. Cada caso tem três medidas. Diferenças dessa ordem devem ser lidas como proximidade de desempenho.

No SQLite aquecido com 1.000 linhas, o modo compatível levou **1,29×** o tempo do Dapper, acima da referência exploratória de 1,25× da prévia. Na base medida nesta rodada, essa razão era 1,23×. O caminho compatível verifica `IsDBNull` antes de ler as propriedades para preservar seus inicializadores. A comparação entre modos mede o custo total da consulta e não isola essa verificação. Nas dez rodadas alternadas, a mediana aquecida suplementar desse caso ficou 2,3% acima da anterior. No modo estrito, essa mesma medida caiu 9,5% no SQLite e 7,3% no SQL Server. Para uma linha estrita no SQL Server, ela subiu 10,0%. Essas amostras após 48 repetições descrevem o começo da reutilização do plano. O ShortRun usa iterações mais longas.

### Alocação para 1.000 linhas

Bytes gerenciados por operação reportados pelo `MemoryDiagnoser`. Os dois modos do ConnectionFactory tiveram a mesma alocação dentro de cada perfil.

| Banco | Cache | Dapper | ConnectionFactory compatível ou estrito |
| --- | --- | ---: | ---: |
| SQLite | Frio | 121.520 B | 123.000 B |
| SQLite | Aquecido | 121.472 B | 121.312 B |
| SQL Server | Frio | 122.680 B | 124.376 B |
| SQL Server | Aquecido | 122.624 B | 122.680 B |

A solução compilou em Release para os três frameworks de destino. Passaram 35 testes no Windows, incluindo SQL Server LocalDB, e os 31 testes portáveis no Linux. A suíte cobre membro obrigatório anulável ausente em uma consulta sem linhas, setter herdado com alias, nulo com inicializador, diagnóstico de conversão inválida e struct com parâmetros em ordem diferente das colunas.

## Condições e reprodução

O BenchmarkDotNet 0.15.8 executou o mesmo SQL parametrizado, ordenado por chave, com `Id` e `Nome`, nos volumes de 1, 100 e 1.000 linhas. Todas as implementações materializaram uma lista. O DTO, os pacotes e a máquina foram os mesmos. O comando `--verify` conferiu valores e ordem das linhas das cinco implementações nos dois bancos e exercitou a projeção parcial e o record com alias.

- **Cache frio.** Três processos separados por caso, uma primeira invocação por processo, sem aquecimento. A conexão já estava aberta e a tabela já continha 1.000 pedidos. O preparo usou Dapper `Execute`. A medição inclui o primeiro uso da consulta tipada e do leitor. O cache de páginas do banco e o cache do sistema operacional puderam ser reaproveitados.
- **Cache aquecido.** BenchmarkDotNet ShortRun com três iterações de aquecimento e três medidas. Cada iteração agrupa múltiplas consultas. Os quatro perfis de provedor e cache rodaram em sequência.
- **Comparação entre versões.** A base foi uma cópia dos fontes imediatamente anteriores à alteração. Como o tempo do próprio Dapper variou entre séries completas, o ensaio antes/depois alternou cinco casos em dez rodadas com 1 e 1.000 linhas. Cada caso rodou em processo novo, com o mesmo executável e diretório. Só o assembly do ConnectionFactory foi alternado entre as versões. O executor conferiu o resultado da primeira leitura de cada processo.
- **Ambiente.** Windows 11 x64, Intel Core i7-12700H, SDK 11.0.100 e runtime .NET 10.0.15 em Release. Dapper 2.1.79, Microsoft.Data.Sqlite.Core 10.0.14 com banco em memória, Microsoft.Data.SqlClient 7.1.0 e SQL Server LocalDB 17.0.4025.3 na mesma máquina.

Execute na raiz do repositório, em PowerShell, com uma instância LocalDB disponível.

```powershell
$project = 'tests/ConnectionFactory.PerformanceTests'
dotnet build $project -c Release
foreach ($provider in 'sqlite', 'sqlserver') {
    if ($provider -eq 'sqlite') {
        Remove-Item Env:CF_BENCH_SQLSERVER -ErrorAction SilentlyContinue
    } else {
        $env:CF_BENCH_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Initial Catalog=tempdb;Encrypt=false'
    }

    dotnet run --no-build -c Release --project $project -- --verify
    dotnet run --no-build -c Release --project $project -- --cold --filter '*' --exporters json --artifacts "artifacts/benchmarks/$provider-frio"
    dotnet run --no-build -c Release --project $project -- --filter '*' --exporters json --artifacts "artifacts/benchmarks/$provider-aquecido"
}
```

A entrega local `artifacts/benchmarks/primeira-consulta.zip` inclui os oito relatórios JSON do BenchmarkDotNet, a consolidação dos 96 casos das duas versões no CSV, as 200 observações pareadas e o executor com os dois assemblies medidos e seus hashes.
