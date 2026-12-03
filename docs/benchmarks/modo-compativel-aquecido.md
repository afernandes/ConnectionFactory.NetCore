# Modo compatível aquecido no SQLite e no SQL Server

A alteração selecionada atua no vínculo de parâmetros. O plano compilado guarda o nome já prefixado para os dialetos padrão de SQLite e SQL Server. Em cada chamada, o binder continua obtendo o valor atual da propriedade e criando o parâmetro do comando. Os dialetos definidos pelo consumidor recebem o nome original. Um teste alterna entre os dialetos com o mesmo plano aquecido, altera a propriedade e confere o valor devolvido pelo banco. [Implementação](../../src/TramaSql/Parameters/ParameterAccessors.cs) · [Teste de vínculo](../../tests/TramaSql.Tests/ExternalBindingTests.cs)

## Referência e método

A referência é a árvore de trabalho da [rodada anterior](listas-tipadas.md), congelada antes de editar os fontes. As duas versões foram carregadas com nomes de assembly distintos no mesmo processo para os controles emparelhados. O [plano](plano-compativel-aquecido.md) definiu previamente 12 sementes de confirmação. Em cada banco, cada processo executa vinte blocos de aquecimento e vinte medidos, com 192 operações por método por bloco. A ordem de Dapper e dos modos compatível e estrito das duas versões é sorteada em cada bloco. Os intervalos individuais de 95% usam o logaritmo da razão das médias de cada processo e a distribuição t com 11 graus de liberdade.

A matriz BenchmarkDotNet abrange 1, 100 e 1.000 pedidos e um Post da suíte oficial, em ambos os bancos. A consulta fria ocorre uma vez por processo em sete processos, com a conexão já aberta e a carga efetuada por ADO.NET. O cache do banco e o do sistema operacional podem estar aquecidos. A consulta aquecida usa três processos por método, quatro iterações de aquecimento e seis de medição por processo. O controle adicional de regressões usa cinco sementes com os cinco métodos alternados nas oito combinações de banco, projeção e cardinalidade, totalizando 4.000 blocos medidos. Todos os métodos devolvem listas inteiramente materializadas. O recorte original da suíte do Dapper aplica `.First()` à lista.

## Por que o leitor de texto foi mantido

A primeira candidata combinou os nomes de parâmetros pré-calculados com uma leitura de texto por `GetValue` no SqlClient. Em 100 pedidos no SQL Server, ficou a 0,960× do tempo do Dapper (IC 95% 0,939–0,982). Entretanto, com 1.000 pedidos no modo compatível, ficou **4,0% mais lenta que a referência TramaSql** nos processos alternados (IC 95% de 2,7% a 5,3%). Na mesma rodada, o BenchmarkDotNet colocava essa candidata 8,9% à frente do Dapper. O controle diante da própria biblioteca foi decisivo para rejeitar a mudança. A versão selecionada usa a leitura tipada da rodada anterior e mantém o teste que distingue texto nulo, vazio e Unicode nos dois modos. [Teste de integração no SQL Server](../../tests/TramaSql.Tests/SqlServerTests.cs)

Na matriz da candidata descartada, o modo estrito em 100 linhas no SQLite também produziu uma média de 77,19 µs contra 50,50 µs do Dapper. Nos cinco processos alternados, a razão desse mesmo caso foi 0,844 diante do Dapper (0,772–0,923) e 0,980 diante do TramaSql anterior (0,908–1,056). As execuções completas e os controles adicionais constam do arquivo de evidências.


## Confirmação da versão selecionada

| Caso aquecido | TramaSql atual | TramaSql anterior | Dapper | Atual / Dapper, IC 95% | Atual / anterior, IC 95% |
|---|---:|---:|---:|---:|---:|
| SQLite, 1 pedido | 7,60 µs | 7,65 µs | 10,17 µs | 0,741 (0,706–0,778) | 0,996 (0,947–1,047) |
| SQL Server, 100 pedidos | 75,12 µs | 75,76 µs | 77,49 µs | 0,970 (0,954–0,986) | 0,993 (0,978–1,009) |

O TramaSql ficou abaixo do Dapper em 12 dos 12 processos no SQLite e em 11 dos 12 no SQL Server. A otimização eliminou 40 bytes por consulta em ambos os casos. As alocações do programa de blocos passaram de 1.448 para 1.408 B no SQLite e de 12.008 para 11.968 B no SQL Server. A vantagem de latência frente ao Dapper se repetiu; os intervalos diante da versão anterior ainda admitem pequenas diferenças nos dois sentidos.

No controle geral, as 16 razões aquecidas diante do Dapper ficaram abaixo de 1. Com cinco processos, três intervalos de 95% incluíram o empate: um pedido compatível no SQLite e um e 1.000 pedidos estritos no SQL Server. O ensaio específico do primeiro caso, com 12 processos e mais aquecimento, teve intervalo mais estreito. Em relação à versão anterior do TramaSql, nenhum dos 16 intervalos indicou regressão estatisticamente identificável. O caso de 1.000 pedidos compatíveis no SQL Server passou a 0,981× do tempo da referência (0,908–1,060) e 0,928× do Dapper (0,880–0,978).

## Matriz final do BenchmarkDotNet

O TramaSql teve média menor que a do Dapper nos dois modos em todas as 16 combinações abaixo. A tabela registra o tempo de execução da consulta pública. A dispersão, as alocações e as razões sem arredondamento de apresentação estão no CSV. [Resultados da versão entregue](modo-compativel-aquecido.csv) · [Código dos ensaios, medições por processo e reprodução](modo-compativel-aquecido-evidencias.zip)

| Banco | Projeção | Linhas | Cache e unidade | Dapper | Compatível | Estrito |
|---|---|---:|---|---:|---:|---:|
| SQL Server | Pedido | 1 | Frio (ms) | 44,11 | 18,21 | 18,18 |
| SQL Server | Pedido | 100 | Frio (ms) | 38,13 | 17,90 | 19,00 |
| SQL Server | Pedido | 1000 | Frio (ms) | 41,03 | 18,45 | 19,00 |
| SQL Server | Pedido | 1 | Aquecido (µs) | 42,83 | 41,37 | 41,79 |
| SQL Server | Pedido | 100 | Aquecido (µs) | 65,58 | 64,69 | 63,00 |
| SQL Server | Pedido | 1000 | Aquecido (µs) | 254,63 | 247,44 | 218,66 |
| SQLite | Pedido | 1 | Frio (ms) | 41,18 | 16,15 | 15,48 |
| SQLite | Pedido | 100 | Frio (ms) | 39,05 | 16,98 | 15,19 |
| SQLite | Pedido | 1000 | Frio (ms) | 39,83 | 16,28 | 15,78 |
| SQLite | Pedido | 1 | Aquecido (µs) | 4,97 | 4,44 | 4,18 |
| SQLite | Pedido | 100 | Aquecido (µs) | 48,70 | 42,34 | 42,16 |
| SQLite | Pedido | 1000 | Aquecido (µs) | 431,50 | 376,59 | 379,51 |
| SQL Server | Post | 1 | Frio (ms) | 65,15 | 42,34 | 44,52 |
| SQL Server | Post | 1 | Aquecido (µs) | 62,82 | 60,56 | 61,49 |
| SQLite | Post | 1 | Frio (ms) | 54,23 | 26,44 | 28,92 |
| SQLite | Post | 1 | Aquecido (µs) | 9,95 | 7,86 | 7,78 |

O ambiente utilizou .NET 10.0.15 x64, BenchmarkDotNet 0.15.8, Windows 11 e processador Intel i7-12700H. A projeção de pedidos usa Dapper 2.1.79, Microsoft.Data.SqlClient 7.1.0 e Microsoft.Data.Sqlite.Core 10.0.14. Os casos com Post usam o Dapper da revisão b5e17f9 e SqlClient 7.0.1. Cada linha compara APIs com o mesmo driver, base e conteúdo.

Na reprodução final do recorte original do Dapper, a lista de um Post seguida de `.First()` no SQL Server levou 48,95 µs no compatível e 47,18 µs no estrito, contra 49,77 µs no Dapper. As alocações foram 14,98 KiB no TramaSql e 15,73 KiB no Dapper. A média compatível está próxima à do Dapper, com sobreposição dos intervalos de confiança individuais.

## Validação funcional

Os testes confirmaram os valores e nomes dos parâmetros ao alternar entre os dialetos padrão e um dialeto externo depois de aquecer o vínculo. A integração com SqlClient percorreu texto nulo, vazio e Unicode na mesma lista. Os 13 campos do Post foram conferidos nos dois bancos. A solução compilou em Release com zero avisos e zero erros. A suíte passou em 205 testes, com 14 testes condicionais de PostgreSQL ignorados. Dos 54 arquivos de código e projeto no manifesto da referência, somente ParameterAccessors.cs tem conteúdo diferente na biblioteca final.
