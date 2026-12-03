# Comparação com a suíte de desempenho do Dapper

A tabela do Dapper é a saída do BenchmarkDotNet para a suíte `Dapper.Tests.Performance`. O relatório no README upstream é de .NET 8.0.0 e BenchmarkDotNet 0.13.7. Para reproduzir o desenho do experimento com projetos e dependências fixados, a nossa execução usa o commit `b5e17f95e19ab8c10d0287bda1c3f16951c20a5f`, cujo alvo moderno é .NET 10. [README de referência](https://github.com/DapperLib/Dapper/blob/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/Readme.md#performance) · [Suíte upstream](https://github.com/DapperLib/Dapper/tree/b5e17f95e19ab8c10d0287bda1c3f16951c20a5f/benchmarks/Dapper.Tests.Performance)

## Como a comparação funciona

O launcher faz um checkout isolado da revisão, adiciona o projeto TramaSql e a classe de benchmark e troca a instância padrão por um SQL Server LocalDB dedicado. A suíte upstream inicializa a tabela `Posts` com 5.002 registros. Cada post tem 13 colunas, incluindo um texto de 2.000 caracteres e nove contadores anuláveis. O cenário principal consulta a chave primária, percorrendo os IDs 1 a 5.000. Os casos do TramaSql reutilizam o mesmo modelo, a mesma consulta, o mesmo provedor, a mesma conexão aberta no preparo e a mesma sequência de IDs. O preparo confere a igualdade da projeção estrita com o Dapper. [Métodos do TramaSql](../../eng/benchmarks/DapperComparison/TramaSqlBenchmarks.cs)

O `ShortRun` da revisão upstream usa um processo por caso, dois aquecimentos e dez iterações de medição, com o diagnóstico de memória do BenchmarkDotNet. `Mean`, `StdDev` e `Error` são estatísticas do BenchmarkDotNet. `Gen0`, `Gen1` e `Gen2` medem coletas por mil operações. `Allocated` é memória gerenciada alocada por operação.

## Rodadas de 2 de dezembro de 2026

Execuções em Windows 11, Intel Core i7-12700H, SDK 11.0.100, .NET 10.0.15, BenchmarkDotNet 0.15.8 e LocalDB 17.0.4025.3. O código do TramaSql é o do commit `6fa4547`, versão `2.0.0-preview.7`. O Dapper foi compilado direto da revisão upstream, com `Microsoft.Data.SqlClient` 7.0.1 como driver padrão.

| Rodada | Casos com medição | Resultado |
| --- | ---: | --- |
| Drivers upstream | 51 de 58 | Os três casos do EF 6 não reconheceram o provedor da conexão. Os quatro do Mighty falharam ao convertê-la para o tipo do driver legado. [CSV original](comparacao-dapper-drivers-upstream.csv) |
| Driver explícito para EF 6 e Mighty | 58 de 58 | Inclui todos os projetos do README de referência. A coluna `Gen2` aparece com traço na tabela do README porque o exportador omitiu a coluna sem valores nesta rodada. [CSV final](comparacao-dapper-resultados.csv) · [Tabela completa](../../README.md#desempenho) |

Na consulta tipada materializada, a primeira rodada registrou **59,63 µs no TramaSql compatível e 76,42 µs no Dapper**. Na rodada completa, as médias foram **121,84 µs e 58,26 µs**, respectivamente. O caminho estrito passou de **60,43 µs** para **76,33 µs**. Cada método roda em seu próprio processo. As duas rodadas mostram variação suficiente para evitar uma conclusão geral de paridade ou superioridade nesse cenário.

Compare métodos equivalentes. Uma linha com `Query<T> (buffered)` materializa o resultado e retorna o primeiro elemento, enquanto `QueryFirstOrDefault<T>` usa uma operação com contrato de primeira linha. As APIs de entidades, os métodos dinâmicos e os testes de cache usam abstrações ou SQL distintos. A tabela descreve o custo desses casos na mesma execução. Ela não representa a primeira consulta em processo novo, cargas concorrentes, rede remota ou a leitura de milhares de linhas. [Cenários de cardinalidade e primeira consulta](../desempenho-preview-7.md)

## Reprodução

O diagnóstico posterior cobre os 58 métodos, o efeito do driver usado pelo Mighty, o retorno efetivo do caso dinâmico de primeira linha do Dapper e o custo de preparar o comando mantendo o materializador estrito. [Análise por operação e experimentos controlados](diagnostico-medias.md)

Use PowerShell no Windows, Git, SQL Server LocalDB e um SDK .NET que compile o alvo `net10.0`. A instância dedicada usa apenas dados sintéticos e o checkout fica sob `artifacts/`.

```powershell
./eng/benchmarks/Invoke-DapperComparison.ps1
```

Para listar os casos, use `-List`. Para medir um subconjunto, passe, por exemplo, `-Filter '*DapperBenchmarks*','*TramaSqlBenchmarks*'`. O executor mantém os relatórios do BenchmarkDotNet na pasta `report` da execução.

O EF 6 e o Mighty da revisão upstream falham ao usar a conexão `Microsoft.Data.SqlClient` entregue pelo código base. O adaptador de reprodução abre `System.Data.SqlClient` apenas para esses dois projetos, antes do cronômetro. As consultas e os métodos medidos permanecem os mesmos. Use `-UpstreamDrivers` para reproduzir a configuração original de drivers e suas falhas. [Alterações nos dois adaptadores](../../eng/benchmarks/DapperComparison/legacy-sqlclient.patch)
