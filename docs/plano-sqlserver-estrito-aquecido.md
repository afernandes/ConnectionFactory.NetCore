# SQL Server aquecido com 1.000 linhas

O objetivo é obter latência estrita igual ou inferior à do Dapper no BenchmarkDotNet, mantendo as regras de mapeamento e o ganho da primeira consulta. A referência é a DLL da entrega de alocações, com SHA-256 `50D9D1A18048FA4C8C3CF88AE4B71D30D55162EEDF72EB77E0F10223364A7FB3`. [Medições anteriores](alocacoes-primeira-consulta-estrita.md)

## O que os dados já mostram

No ensaio curto anterior, o BenchmarkDotNet usou um processo por método e três iterações medidas de 2.048 consultas cada. No estrito, as iterações custaram 318,68, 345,54 e 462,82 µs por consulta. No Dapper, custaram 313,49, 319,68 e 315,19 µs. O ensaio alternado usou quatro processos com ambos os métodos, em blocos de 24 consultas, com rotação da ordem. Nesse ensaio, a mediana de 96 razões estrito/Dapper foi 0,9019×. A diferença de dispersão, duração dos blocos e isolamento de processos merece investigação. Os números históricos não identificam, por si sós, uma causa no driver, no runtime ou na máquina.

## Investigação e implementação

```mermaid
flowchart TD
    A[Congelar a DLL e verificar a consulta] --> B[Repetir o BenchmarkDotNet curto e prolongado]
    B --> C[Comparar iterações, processos e blocos alternados]
    C --> D[Medir o custo por linha no leitor e no materializador]
    D --> E[Testar mudança no caminho público estrito]
    E --> F[Comparar candidato, DLL anterior e Dapper]
    F --> G[Validar primeira consulta, matriz dos dois bancos e testes]
```

| Contexto | Execução e critério |
| --- | --- |
| SQL Server aquecido | Usar a mesma consulta parametrizada, conexão aberta, DTO, ordenação e lista integral. Reproduzir o perfil curto publicado. Confirmar com três lançamentos, cinco iterações de aquecimento e nove de medição por lançamento. A meta é mediana estrito/Dapper ≤ 1,00× no perfil curto e razões entre as médias e entre as medianas ≤ 1,00× na série prolongada. Publicar valores por lançamento e dispersão. |
| Custo do materializador | Medir separadamente onde houver indício de custo por linha, incluindo leitura do inteiro e do texto e preenchimento do objeto. Testar uma mudança aplicável a outras projeções. Validar nulabilidade, conversões, aliases, construtores, erros e troca de provedor. Manter a mesma política de benchmark nos dois lados e registrar os ensaios que divergirem. |
| Primeira consulta | No SQL Server com 1.000 linhas, repetir 15 processos por método e 30 rodadas alternadas com o binário anterior. Preservar mediana igual ou menor que a do Dapper com cache frio e a economia de referência de 22.448 B na comparação sob as mesmas condições. Conferir os bytes da primeira chamada na thread e investigar eventual piora reproduzível frente à DLL anterior. |
| SQLite e SQL Server | Executar Dapper, compatível e estrito com 1, 100 e 1.000 linhas, caches frio e aquecido. Publicar as 36 combinações com latência e bytes. Revalidar o limite de 1,25× do SQLite compatível aquecido com 1.000 linhas e investigar regressões com execuções alternadas. |

As medições usam o caminho público de consulta em Release e verificam os IDs e nomes dos pedidos. O resultado incluirá os dados brutos, as condições de reprodução, o resultado da suíte de testes e a distinção entre causas comprovadas e hipóteses.

A implementação e as medições finais estão no [relatório do SQL Server aquecido](sqlserver-estrito-aquecido.md).

## Reprodução com a DLL anterior

As quatro séries abaixo executaram a mesma consulta no SQL Server LocalDB com o binário identificado acima. Os valores são microssegundos por consulta de 1.000 linhas. A verificação de IDs, nomes e ordem passou antes das medições.

| Configuração do BenchmarkDotNet | Mediana Dapper | Mediana estrito | Média Dapper | Média estrito |
| --- | ---: | ---: | ---: | ---: |
| Perfil curto original | 302,22 | 346,72 | 328,38 | 341,53 |
| Três processos, cinco aquecimentos e nove medidas | 278,86 | 237,36 | 277,11 | 239,82 |
| Três processos, oito aquecimentos, nove medidas e blocos fixos de 24 | 491,58 | 591,05 | 502,46 | 589,65 |
| Três processos, oito aquecimentos, nove medidas e blocos fixos de 2.048 | 264,46 | 258,21 | 263,78 | 275,45 |

O perfil curto reproduziu a desvantagem. Na série prolongada, cada uma das três medianas por processo do estrito ficou abaixo das três do Dapper. As duas séries com blocos fixos usaram o mesmo fator de desenrolamento de 1. Mudar o tamanho do bloco também muda o total de consultas executadas durante o aquecimento. O BenchmarkDotNet sinalizou iterações mínimas inferiores a 10 ms nos blocos de 24. Com blocos de 2.048, média e mediana ordenaram os métodos de formas diferentes. Os dados mostram sensibilidade ao regime de medição e não isolam uma causa única no código ou no runtime.
