# Paridade por provedor na prévia 4

Em 1º de dezembro de 2026, um consumidor .NET 10 x64 no Windows instalou o pacote `ConnectionFactory.NetCore 2.0.0-preview.4` e executou dez operações em dez configurações reais. A sessão com o dialeto padrão acertou **100/100**. A prévia 3 havia acertado **76/100**. O Dapper 2.1.79 acertou **94/100** na repetição com os mesmos drivers e dados. [Protocolo e histórico da prévia 3](matriz-bancos-dapper.md)

| Banco | Driver ADO.NET | Prévia 3 | Prévia 4 | Dapper |
| --- | --- | ---: | ---: | ---: |
| SQL Server LocalDB 17.0.4025 | Microsoft.Data.SqlClient 7.1.0 | 10 | 10 | 10 |
| PostgreSQL 17.2 | Npgsql 10.0.4 | 10 | 10 | 10 |
| SQLite 3.53.4 | Microsoft.Data.Sqlite.Core 10.0.14 | 10 | 10 | 10 |
| MySQL 8.4.3 | MySqlConnector 2.6.2 | 10 | 10 | 10 |
| MariaDB 11.4.14 | MySqlConnector 2.6.2 | 10 | 10 | 10 |
| Oracle Database Free 23.26.4 | Oracle.ManagedDataAccess.Core 23.26.0 | 4 | 10 | 10 |
| Oracle Database XE 21.3 | Oracle.ManagedDataAccess.Core 23.26.0 | 4 | 10 | 8 |
| Firebird 5.0.4 | FirebirdSql.Data.FirebirdClient 10.3.4 | 8 | 10 | 8 |
| DuckDB 1.5.2 | DuckDB.NET.Data.Full 1.5.2 | 3 | 10 | 10 |
| SQL Server Compact 4.0.8876.1 | Microsoft.SqlServer.Compact 4.0.8876.1 | 7 | 10 | 8 |

Cada célula conta aprovações em dez operações. O verificador confere os **valores** devolvidos por uma consulta escalar, uma projeção estrita no ConnectionFactory, parâmetros em ordem inversa, um texto com apóstrofo, quatro combinações de listas (`IN` e `NOT IN`, preenchidas e vazias), a chave de uma inserção e uma sequência de rollback e commit. No PostgreSQL, o Dapper usa arrays com `ANY` e `ALL`. O SQL de retorno da chave segue a sintaxe do banco.

## Comportamento observado

- **Oracle.** A sessão habilita `BindByName` no comando. A expressão `b * 10 + a` voltou a devolver 72 ao receber `a=2` e `b=7` nessa ordem. No Oracle XE 21, o conjunto vazio usa uma subconsulta sobre `DUAL`. A configuração é local ao comando.
- **DuckDB.** O SQL usa o marcador `$p0` e o driver recebe o nome `p0`. A transação sem isolamento explícito usa o padrão aceito pelo driver. Após commit, rollback ou descarte, a sessão aceita outra transação.
- **Firebird e SQL Server Compact.** Para representar uma lista vazia, a biblioteca consulta uma relação de sistema com um predicado sempre falso. Os testes adicionais confirmam que `NOT IN` com conjunto vazio inclui até a linha cuja coluna contém `NULL`. O SQL Server Compact também passou no cenário de reutilização da sessão após a transação.

O comparador registrou falhas do Dapper nos dois casos de lista vazia em Oracle XE 21, Firebird e Compact. O estudo anterior também verificou que o consumidor do Dapper pode contornar os seis casos escrevendo uma subconsulta específica. SQL Server Compact exigiu Windows x64, o runtime nativo e o pacote legado do driver via fallback de .NET Framework. Outras versões de Oracle, operações de bulk, LOBs e cursores de saída ficam fora da cobertura desta matriz. [Compatibilidade declarada pelo Dapper](https://github.com/DapperLib/Dapper#will-dapper-work-with-my-db-provider)

## Desempenho

O benchmark mede a materialização de um DTO com duas colunas, com a mesma consulta parametrizada, ordenação e quantidade de linhas para as três implementações. A verificação anterior à medição compara cada campo de cada linha. A conexão já está aberta e a tabela está populada. No ensaio frio, cada primeira consulta usa um novo processo, com os caches da biblioteca vazios. O banco, o sistema operacional e o driver podem conservar caches próprios.

BenchmarkDotNet 0.15.8 em .NET 10.0.15, Windows x64, Intel Core i7-12700H. O perfil aquecido usou três iterações de aquecimento e três medidas. O frio usou três processos por caso e uma invocação medida por processo. O preparo usa Dapper `Execute` para popular a tabela nas três implementações. As razões dividem as medianas no mesmo banco, cache e volume.

Para reduzir o custo da primeira consulta, o vinculador entrega os parâmetros diretamente ao comando. O plano de projeção armazena nomes e tipos das colunas em uma única passagem e identifica o construtor público sem argumentos antes de procurar construtores parametrizados. O resolvedor consulta a nulabilidade quando o modo estrito exige essa verificação.

| Banco | Cache | Linhas | Dapper | Compatível | Estrito | Compatível / Dapper |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | 21,97 ms | 19,01 ms | 16,90 ms | 0,87× |
| SQLite | Frio | 100 | 14,99 ms | 14,10 ms | 15,18 ms | 0,94× |
| SQLite | Frio | 1.000 | 13,77 ms | 13,83 ms | 16,32 ms | 1,00× |
| SQLite | Aquecido | 1 | 4,83 µs | 4,55 µs | 4,86 µs | 0,94× |
| SQLite | Aquecido | 100 | 49,28 µs | 50,89 µs | 48,36 µs | 1,03× |
| SQLite | Aquecido | 1.000 | 461,81 µs | 589,87 µs | 428,64 µs | 1,28× |
| SQL Server | Frio | 1 | 22,30 ms | 23,15 ms | 22,66 ms | 1,04× |
| SQL Server | Frio | 100 | 20,22 ms | 20,69 ms | 22,31 ms | 1,02× |
| SQL Server | Frio | 1.000 | 21,65 ms | 21,46 ms | 26,16 ms | 0,99× |
| SQL Server | Aquecido | 1 | 58,02 µs | 70,50 µs | 140,44 µs | 1,22× |
| SQL Server | Aquecido | 100 | 192,11 µs | 229,06 µs | 123,17 µs | 1,19× |
| SQL Server | Aquecido | 1.000 | 322,63 µs | 256,13 µs | 308,62 µs | 0,79× |

### Confirmações com mais amostras

No SQLite aquecido com 1.000 linhas, a série curta registrou 1,28× no compatível e o ensaio com 48 pares alternados registrou 1,03×. Repetimos o BenchmarkDotNet com **três lançamentos, cinco iterações de aquecimento e nove medidas por lançamento**. As medianas foram **448,52 µs no compatível**, **472,11 µs no estrito** e **560,66 µs no Dapper** (25, 24 e 26 observações retidas, respectivamente). A razão compatível/Dapper foi **0,80×**, dentro do teto de 1,25×. A variação entre as séries impede transformar esse número em garantia para qualquer máquina ou carga.

No SQL Server aquecido com uma linha, a série curta mediu 58,02 µs no Dapper, 70,50 µs no compatível e 140,44 µs no estrito. Com o mesmo protocolo prolongado usado no SQLite, as medianas ficaram em **63,34 µs no Dapper**, **53,95 µs no compatível** e **51,47 µs no estrito** (25, 26 e 26 observações retidas). O pico da série curta não se repetiu nas 48 rodadas alternadas nem na confirmação prolongada.

### Alocações por consulta

Valores em bytes do MemoryDiagnoser. Os modos compatível e estrito registraram as mesmas alocações em cada combinação. Com cache aquecido, a prévia 4 alocou 304 B a menos que o Dapper no SQLite e 88 B a menos no SQL Server por consulta. Com cache frio, alocou 1.336 B a mais no SQLite e 1.552 B a mais no SQL Server.

| Banco e cache | Dapper, 1 linha | Prévia 4, 1 linha | Dapper, 100 linhas | Prévia 4, 100 linhas | Dapper, 1.000 linhas | Prévia 4, 1.000 linhas |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| SQLite, frio | 1.896 | 3.232 | 13.512 | 14.848 | 121.520 | 122.856 |
| SQLite, aquecido | 1.848 | 1.544 | 13.464 | 13.160 | 121.472 | 121.168 |
| SQL Server, frio | 3.016 | 4.568 | 14.632 | 16.184 | 122.680 | 124.232 |
| SQL Server, aquecido | 2.960 | 2.872 | 14.576 | 14.488 | 122.624 | 122.536 |

### Comparação direta com a prévia 3

O ensaio aquecido carrega a DLL de cada prévia em um contexto separado no mesmo processo. São 24 rodadas com ordem alternada, repetidas em um segundo processo com a ordem inicial invertida, totalizando 48 pares por banco, volume e modo. No frio, cada medida usa um novo processo e as duas versões e o Dapper alternam de posição por dez rodadas. As colunas abaixo usam a **mediana das razões de cada par**. Variação negativa indica menor latência na prévia 4.

| Banco | Cache | Linhas | Compatível vs. prévia 3 | Estrito vs. prévia 3 | Compatível / Dapper | Estrito / Dapper |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| SQLite | Frio | 1 | −22,7% | −3,1% | 0,87× | 1,06× |
| SQLite | Frio | 1.000 | −17,2% | −16,9% | 0,90× | 0,94× |
| SQLite | Aquecido | 1 | −0,4% | −0,8% | 0,93× | 0,93× |
| SQLite | Aquecido | 100 | −0,7% | +1,7% | 0,97× | 0,98× |
| SQLite | Aquecido | 1.000 | +1,1% | −2,7% | 1,03× | 0,99× |
| SQL Server | Frio | 1 | −13,6% | −13,5% | 0,96× | 0,99× |
| SQL Server | Frio | 1.000 | −14,6% | −14,2% | 0,93× | 1,03× |
| SQL Server | Aquecido | 1 | −3,1% | −2,8% | 0,99× | 1,01× |
| SQL Server | Aquecido | 100 | +2,4% | +0,3% | 1,00× | 0,98× |
| SQL Server | Aquecido | 1.000 | +2,2% | −1,5% | 0,99× | 0,97× |

A primeira consulta compatível caiu entre 13,6% e 22,7% frente à prévia 3 nas quatro combinações pareadas. No modo estrito, caiu entre 3,1% e 16,9%. No cache aquecido, as variações dos dois modos frente à prévia 3 ficaram entre −3,1% e +2,4%. O comparativo de 1.000 linhas aquecidas ficou em +1,1% no modo compatível do SQLite e +2,2% no do SQL Server.

## Reprodução

A suíte completa no Windows executou 81 testes, com 81 aprovações. Para exercitar os servidores, informe as conexões de teste indicadas no README. O projeto de desempenho aceita `--verify`, `--cold` e os filtros de métodos do BenchmarkDotNet. Os comandos para alternar SQLite e SQL Server e repetir a confirmação aquecida estão no relatório da série anterior. [Comandos de benchmark](desempenho-solid.md#reprodução)

No repositório, `artifacts/compatibilidade/matriz-dapper-2.1.79-preview.4.zip` reúne o NuGet local, os fontes do consumidor, as verificações por operação, os relatórios do BenchmarkDotNet e as amostras pareadas. Na pasta extraída, siga `LEIA-ME.md` para restaurar os pacotes e rodar `Verificar.ps1` por provedor. O verificador exige as dez operações e falha se qualquer resultado da prévia 4 divergir do esperado.
