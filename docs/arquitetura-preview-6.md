# Versão 2.0.0-preview.6

A integração com o contêiner do .NET está no pacote opcional `ConnectionFactory.NetCore.DependencyInjection`. A API ADO.NET de preparação de comandos, a sessão e os contratos de leitura estão em `ConnectionFactory.NetCore`. Ambos os pacotes têm assemblies para .NET 8, 9 e 10.

## Contratos entregues

| Necessidade da aplicação | API e propriedade |
| --- | --- |
| Um banco por escopo | `AddConnectionFactory` fornece `ICfConnection` com descarte pelo escopo. Registros repetidos preservam a primeira configuração. |
| Vários bancos ou destinos | `AddKeyedConnectionFactory` associa conexão, opções, dialeto e fábrica à chave. A sessão padrão e cada chave são independentes. Uma fábrica substituta registrada para a chave também cria a sessão compartilhada daquela chave. |
| Várias leituras na mesma transação | `ICfConnection.QueryMultipleAsync` é uma extensão que usa `IMultipleResultSession` da própria instância. O consumidor recebe `IQueryResults` e o descarta. As assinaturas existentes de `CfConnection` continuam retornando `QueryResults` e `Task<QueryResults>`. |
| Executor ADO.NET próprio | `Sql.BindTo` prepara um comando da aplicação com parâmetros, conversores e regras do dialeto. `CopyOutputValues()` copia as saídas após a execução e o fechamento do leitor. |
| Falha em uma extensão | O comando fica protegido desde a criação da atividade. Um erro do logger durante o relato da falha preserva a exceção original. O caminho de descarte tenta liberar leitor, comando e atividade. |

As implementações concretas de mapeamento e a fachada de compatibilidade continuam disponíveis. O consumidor externo exercita as duas implementações de leitor, uma com SQLite e outra com resultados em memória, usando a mesma rotina para conferir um pedido e seus itens. [Guia de DI e ADO.NET](injecao-de-dependencias.md) · [Consumidor do NuGet](../tests/PackageConsumer/Program.cs)

## Validação funcional

A solução compilou em Release com avisos tratados como erros. Passaram **113 testes**, com zero falhas e zero ignorados, incluindo SQLite, SQL Server LocalDB e PostgreSQL 18. O teste de múltiplos bancos resolveu SQLite e SQL Server no mesmo escopo e repetiu a operação com SQLite e PostgreSQL. Outros casos verificaram transação com rollback, parâmetros de saída em SQL Server, falta da capacidade em sessão substituta e falhas nos callbacks de diagnóstico.

O consumidor instalou o pacote de DI de um feed local em diretórios isolados e executou no .NET 8, 9 e 10. O consumidor do núcleo verificou também os diagnósticos CF0001 e CF0002 no .NET 10. O SDK comparou as APIs dos dois pacotes com os respectivos pacotes da prévia 5. No CI, o pack valida os frameworks contidos no pacote. Em pull requests, a comparação usa os projetos presentes na revisão de destino. [Workflow](../.github/workflows/ci.yml) · [Verificador de pacote](../eng/Test-Package.ps1)

## Desempenho das consultas

BenchmarkDotNet 0.15.8, .NET 10, Dapper 2.1.79, mesma consulta parametrizada e mesmo DTO. Cada banco executou 1, 100 e 1.000 linhas nos modos compatível, estrito e Dapper. A matriz teve 36 combinações. O perfil frio usou três processos por caso, uma chamada medida por processo e zero aquecimentos. O perfil aquecido usou o piloto de throughput e três iterações medidas. A preparação dos dados ocorre antes do cronômetro e utiliza Dapper para inserção. O cache de projeção da consulta é frio no primeiro perfil. O cache de páginas do servidor e o sistema operacional podem estar aquecidos.

| Banco e perfil, 1.000 linhas | Média Dapper | Média compatível | Média estrito | Alocação Dapper / compatível / estrito |
| --- | ---: | ---: | ---: | ---: |
| SQLite, frio | 23,04 ms | 22,49 ms | 22,93 ms | 121.520 / 122.776 / 122.776 B |
| SQLite, aquecido | 740,10 µs | 749,74 µs | 710,67 µs | 121.472 / 121.088 / 121.088 B |
| SQL Server, frio | 31,43 ms | 33,86 ms | 35,94 ms | 122.680 / 124.152 / 100.152 B |
| SQL Server, aquecido | 389,48 µs | 327,00 µs | 366,15 µs | 122.624 / 122.456 / 98.456 B |

No SQL Server frio, a média inicial do estrito ficou 14,3% acima do Dapper. Uma repetição focada com **20 processos por método** deu **32,50 ms no estrito e 35,24 ms no Dapper**, com medianas de 32,92 e 33,84 ms. A alocação do estrito foi **22.528 B menor** nos dois ensaios frios de SQL Server. A inversão na ordem das médias mostra a sensibilidade da latência fria à amostragem. A rodada inicial continua incluída na tabela.

### Comparação direta com a prévia 5

O ensaio adicional carregou as DLLs dos pacotes das duas versões. Para a primeira consulta usou 15 rodadas por banco e 1.000 linhas, com um processo novo por braço e ordem alternada. Para cache aquecido usou dois processos, 24 rodadas por processo e alternância de ordem entre as versões. A tabela mostra a mediana das razões de tempo emparelhadas, expressa como variação da prévia 6 sobre a 5.

| Banco, 1.000 linhas | Compatível frio | Estrito frio | Compatível aquecido | Estrito aquecido |
| --- | ---: | ---: | ---: | ---: |
| SQLite | −6,1% | +5,9% | +1,4% | −0,4% |
| SQL Server | −8,6% | +0,9% | +2,3% | +2,5% |

Os resultados admitem pequenas regressões de latência em alguns recortes. No SQLite aquecido com 1.000 linhas, a média do compatível ficou 1,3% acima do Dapper, dentro da margem de 25% definida para esse caso. Em SQL Server, a mediana das razões do estrito sobre o Dapper na comparação direta foi 0,944 na primeira consulta e 0,897 com aquecimento.

### Custo de composição

Uma medição separada criou e encerrou 10.000 escopos por bloco, com 20 blocos e ordem alternada. Cada escopo resolveu uma sessão SQLite nova e descartou a conexão fechada. As medianas por escopo foram 721 ns no registro padrão e 883 ns no registro por chave, com 832 B por operação em ambos. Essa medição inclui o ciclo de vida do escopo e exclui abertura da conexão e execução de SQL.

Os relatórios originais, o CSV das 36 combinações, os dados pareados e os fontes de medição estão no [pacote de evidências](../artifacts/benchmarks/arquitetura-preview6-evidencias.zip).
