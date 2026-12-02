# Desempenho e escolha do materializador

Os números desta página registram a prévia anterior à otimização de POCOs com construtor vazio. A nova medição compara as duas implementações e repete as séries fria e aquecida contra o Dapper. [Resultados da primeira consulta](primeira-consulta.md)

## Decisão para a prévia

Manter o materializador do ConnectionFactory no runtime. O protótipo sobre Dapper foi suficiente para validar os dois campos de um POCO conhecido. Para oferecer a mesma experiência para tipos arbitrários, a biblioteca ainda precisaria resolver obrigatoriedade, aliases e erros por membro. O motor próprio já atende esses contratos e alcançou a meta exploratória de até 1,25× o tempo mediano e a alocação do Dapper na leitura aquecida de 1.000 linhas nos dois provedores. Dapper permanece como referência no projeto de benchmarks.

No experimento funcional, Dapper e ConnectionFactory leram um record com nomes de coluna correspondentes ao construtor. A consulta com alias `codigo` em `[property: Column("codigo")]` materializou o record no ConnectionFactory. Dapper com a configuração padrão rejeitou a assinatura do construtor nesse cenário. Na projeção parcial de um POCO, ambos os modos compatíveis preservaram o valor inicial de `Nome`. O modo estrito do ConnectionFactory apontou a coluna ausente e o membro `PedidoLinha.Nome`. O comando `--verify` também comparou integralmente IDs, nomes, quantidade e ordem das cinco implementações nos dois provedores.

## Condições de medição

BenchmarkDotNet 0.15.8, Dapper 2.1.79, Microsoft.Data.Sqlite.Core 10.0.14, Microsoft.Data.SqlClient 7.1.0, SQL Server LocalDB 17.0.4025.3. Windows 11 x64, Core i7-12700H, SDK 11.0.100, runtime .NET 10.0.15, Release. Cada cenário usa uma conexão aberta, tabela com 1.000 pedidos, consulta parametrizada com ordenação pela chave, duas colunas e uma lista materializada. SQLite usa banco em memória. LocalDB roda na mesma máquina. O tempo de abertura e a carga inicial da tabela ficam fora da medição.

Foram 60 combinações de provedor, estado do cache, tamanho e implementação. A série aquecida usou o job ShortRun com três iterações de aquecimento e três medidas. A série fria usou três processos, uma invocação medida por processo e zero iterações de aquecimento. “Fria” significa a primeira materialização do tipo após o preparo do banco. Setup já utiliza ADO.NET e Dapper Execute. Os intervalos amplos de alguns casos limitam conclusões sobre diferenças pequenas.

## Custo de materializar 1.000 linhas

| Provedor e cenário | Mediana ConnectionFactory | Mediana Dapper | Razão de tempo | Alocação ConnectionFactory | Alocação Dapper |
| --- | ---: | ---: | ---: | ---: | ---: |
| SQLite aquecido | 852,508 µs | 754,982 µs | 1,13× | 118,47 KB | 118,63 KB |
| SQL Server aquecido | 329,042 µs | 317,862 µs | 1,04× | 119,8 KB | 119,75 KB |
| SQLite frio | 40,176 ms | 25,946 ms | 1,55× | 120,12 KB | 118,67 KB |
| SQL Server frio | 47,431 ms | 35,829 ms | 1,32× | 121,46 KB | 119,8 KB |

O tempo da primeira consulta inclui a preparação do plano e a compilação da expressão. Nos processos de curta duração, esse custo merece uma medição com consultas e tipos representativos do consumidor. Os resultados de aquecimento e de primeira consulta descrevem situações diferentes. A medição exploratória do diagnóstico original também usava outro DTO e outro protocolo, o que impede calcular um ganho de versão dividindo os números dos dois relatórios.

## Reprodução

```powershell
dotnet run --project tests/ConnectionFactory.PerformanceTests -c Release -- --verify
dotnet run --project tests/ConnectionFactory.PerformanceTests -c Release -- --filter '*'
dotnet run --project tests/ConnectionFactory.PerformanceTests -c Release -- --cold --filter '*'
```

Com `CF_BENCH_SQLSERVER` definida, os mesmos comandos usam SQL Server. Sem a variável, usam SQLite. Para evitar interferência, execute um benchmark por vez. O comparativo com Dapper estrito é um protótipo específico para a projeção do benchmark. Ele consulta os ordinais obrigatórios e rejeita nulos antes de chamar o parser do Dapper.

## Resultados completos

O erro é a semiamplitude do intervalo de confiança reportado pelo BenchmarkDotNet. A alocação representa bytes gerenciados por operação, exibidos em KB pelo executor.

### SQLite aquecido

| Método | Linhas | Mediana | Média | Desvio padrão | Erro | Alocação |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DapperQuery | 1 | 11,540 µs | 11,572 μs | 0,0993 μs | 1,811 μs | 1,8 KB |
| ConnectionFactoryQuery | 1 | 10,750 µs | 10,881 μs | 0,2662 μs | 4,857 μs | 1,65 KB |
| ConnectionFactoryStrict | 1 | 10,789 µs | 10,801 μs | 0,0919 μs | 1,676 μs | 1,65 KB |
| DapperStrictPrototype | 1 | 12,478 µs | 12,504 μs | 0,1114 μs | 2,033 μs | 1,88 KB |
| AdoNet | 1 | 9,063 µs | 9,079 μs | 0,0806 μs | 1,470 μs | 1,16 KB |
| DapperQuery | 100 | 79,790 µs | 79,735 μs | 0,8953 μs | 16,333 μs | 13,15 KB |
| ConnectionFactoryQuery | 100 | 96,599 µs | 96,009 μs | 2,8547 μs | 52,080 μs | 12,99 KB |
| ConnectionFactoryStrict | 100 | 79,579 µs | 82,178 μs | 4,9731 μs | 90,727 μs | 12,99 KB |
| DapperStrictPrototype | 100 | 95,178 µs | 95,568 μs | 1,2020 μs | 21,929 μs | 13,23 KB |
| AdoNet | 100 | 62,064 µs | 62,031 μs | 0,4085 μs | 7,452 μs | 10,18 KB |
| DapperQuery | 1000 | 754,982 µs | 771,642 μs | 41,7242 μs | 761,206 μs | 118,63 KB |
| ConnectionFactoryQuery | 1000 | 852,508 µs | 850,223 μs | 9,5913 μs | 174,982 μs | 118,47 KB |
| ConnectionFactoryStrict | 1000 | 735,852 µs | 735,767 μs | 4,6653 μs | 85,113 μs | 118,47 KB |
| DapperStrictPrototype | 1000 | 890,237 µs | 901,062 μs | 41,3357 μs | 754,117 μs | 118,7 KB |
| AdoNet | 1000 | 535,316 µs | 539,608 μs | 22,7780 μs | 415,556 μs | 94,56 KB |

### SQL Server aquecido

| Método | Linhas | Mediana | Média | Desvio padrão | Erro | Alocação |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DapperQuery | 1 | 68,547 µs | 68,38 μs | 10,669 μs | 194,63 μs | 2,89 KB |
| ConnectionFactoryQuery | 1 | 64,438 µs | 65,47 μs | 4,090 μs | 74,61 μs | 2,95 KB |
| ConnectionFactoryStrict | 1 | 88,980 µs | 89,93 μs | 2,459 μs | 44,87 μs | 2,95 KB |
| DapperStrictPrototype | 1 | 67,687 µs | 68,22 μs | 2,702 μs | 49,29 μs | 3,05 KB |
| AdoNet | 1 | 58,659 µs | 59,84 μs | 2,119 μs | 38,66 μs | 2,59 KB |
| DapperQuery | 100 | 94,991 µs | 94,75 μs | 4,703 μs | 85,80 μs | 14,23 KB |
| ConnectionFactoryQuery | 100 | 89,346 µs | 88,85 μs | 1,872 μs | 34,15 μs | 14,29 KB |
| ConnectionFactoryStrict | 100 | 93,642 µs | 92,99 μs | 1,368 μs | 24,96 μs | 14,29 KB |
| DapperStrictPrototype | 100 | 105,565 µs | 105,25 μs | 3,857 μs | 70,36 μs | 14,4 KB |
| AdoNet | 100 | 107,146 µs | 104,54 μs | 17,773 μs | 324,25 μs | 11,62 KB |
| DapperQuery | 1000 | 317,862 µs | 314,82 μs | 5,443 μs | 99,29 μs | 119,75 KB |
| ConnectionFactoryQuery | 1000 | 329,042 µs | 330,95 μs | 11,732 μs | 214,03 μs | 119,8 KB |
| ConnectionFactoryStrict | 1000 | 349,558 µs | 363,49 μs | 60,383 μs | 1,101,61 μs | 119,8 KB |
| DapperStrictPrototype | 1000 | 336,011 µs | 347,74 μs | 21,248 μs | 387,64 μs | 119,91 KB |
| AdoNet | 1000 | 262,468 µs | 262,23 μs | 2,958 μs | 53,97 μs | 96,04 KB |

### SQLite frio

| Método | Linhas | Mediana | Média | Desvio padrão | Erro | Alocação |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DapperQuery | 1 | 25,545 ms | 25,988 ms | 0,9423 ms | 17,190 ms | 1,85 KB |
| ConnectionFactoryQuery | 1 | 34,567 ms | 35,280 ms | 1,7816 ms | 32,502 ms | 3,3 KB |
| ConnectionFactoryStrict | 1 | 36,649 ms | 37,226 ms | 3,0436 ms | 55,527 ms | 3,3 KB |
| DapperStrictPrototype | 1 | 20,141 ms | 20,679 ms | 1,1608 ms | 21,177 ms | 2,08 KB |
| AdoNet | 1 | 4,491 ms | 4,684 ms | 0,6146 ms | 11,213 ms | 1,2 KB |
| DapperQuery | 100 | 22,686 ms | 22,265 ms | 0,9403 ms | 17,154 ms | 13,2 KB |
| ConnectionFactoryQuery | 100 | 33,461 ms | 36,600 ms | 6,0570 ms | 110,502 ms | 14,64 KB |
| ConnectionFactoryStrict | 100 | 36,925 ms | 38,322 ms | 4,1342 ms | 75,424 ms | 14,64 KB |
| DapperStrictPrototype | 100 | 21,037 ms | 20,785 ms | 0,4426 ms | 8,075 ms | 13,42 KB |
| AdoNet | 100 | 4,979 ms | 4,939 ms | 0,2398 ms | 4,375 ms | 10,23 KB |
| DapperQuery | 1000 | 25,946 ms | 26,481 ms | 1,9375 ms | 35,348 ms | 118,67 KB |
| ConnectionFactoryQuery | 1000 | 40,176 ms | 40,013 ms | 2,1682 ms | 39,556 ms | 120,12 KB |
| ConnectionFactoryStrict | 1000 | 41,959 ms | 42,347 ms | 1,7739 ms | 32,362 ms | 120,12 KB |
| DapperStrictPrototype | 1000 | 25,567 ms | 26,104 ms | 1,6945 ms | 30,914 ms | 118,9 KB |
| AdoNet | 1000 | 5,554 ms | 5,521 ms | 0,1214 ms | 2,214 ms | 94,61 KB |

### SQL Server frio

| Método | Linhas | Mediana | Média | Desvio padrão | Erro | Alocação |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DapperQuery | 1 | 35,167 ms | 35,34 ms | 0,645 ms | 11,759 ms | 2,95 KB |
| ConnectionFactoryQuery | 1 | 50,652 ms | 50,66 ms | 1,027 ms | 18,745 ms | 4,6 KB |
| ConnectionFactoryStrict | 1 | 46,104 ms | 47,60 ms | 2,723 ms | 49,681 ms | 4,6 KB |
| DapperStrictPrototype | 1 | 31,798 ms | 31,72 ms | 0,754 ms | 13,749 ms | 3,26 KB |
| AdoNet | 1 | 14,735 ms | 15,22 ms | 1,367 ms | 24,943 ms | 2,65 KB |
| DapperQuery | 100 | 31,912 ms | 31,89 ms | 0,435 ms | 7,941 ms | 14,29 KB |
| ConnectionFactoryQuery | 100 | 45,035 ms | 44,62 ms | 2,680 ms | 48,900 ms | 15,95 KB |
| ConnectionFactoryStrict | 100 | 48,044 ms | 49,15 ms | 2,742 ms | 50,028 ms | 15,95 KB |
| DapperStrictPrototype | 100 | 34,868 ms | 36,16 ms | 4,821 ms | 87,953 ms | 14,6 KB |
| AdoNet | 100 | 18,551 ms | 17,73 ms | 1,700 ms | 31,017 ms | 11,67 KB |
| DapperQuery | 1000 | 35,829 ms | 36,29 ms | 1,792 ms | 32,693 ms | 119,8 KB |
| ConnectionFactoryQuery | 1000 | 47,431 ms | 46,95 ms | 1,959 ms | 35,736 ms | 121,46 KB |
| ConnectionFactoryStrict | 1000 | 49,707 ms | 51,85 ms | 5,992 ms | 109,314 ms | 121,46 KB |
| DapperStrictPrototype | 1000 | 31,188 ms | 32,36 ms | 2,762 ms | 50,398 ms | 120,12 KB |
| AdoNet | 1000 | 15,666 ms | 16,66 ms | 2,053 ms | 37,452 ms | 96,09 KB |
