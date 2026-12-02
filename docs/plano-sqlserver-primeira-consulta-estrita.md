# Primeira consulta estrita no SQL Server

## Meta e referência

Para a consulta existente de 1.000 pedidos no SQL Server LocalDB, a mediana do tempo de `ConnectionFactoryStrict` deve ser menor ou igual à de `DapperQuery` (razão ≤ 1,00 antes do arredondamento). A referência funcional e de regressão é a DLL do NuGet `2.0.0-preview.4`. O comparador usa Dapper 2.1.79, a mesma conexão já aberta, os mesmos dados e o mesmo DTO com `Id` e `Nome`. Cada amostra fria começa em um processo novo. A medição inclui a obtenção do esquema, a criação do materializador e a leitura das 1.000 linhas.

Na entrega anterior, o BenchmarkDotNet registrou 26,16 ms no estrito e 21,65 ms no Dapper. O ensaio alternado registrou uma razão de 1,03×. Essa diferença entre métodos justifica usar mais processos e alternar a ordem das bibliotecas. [Resultados da prévia 4](paridade-provedores.md#desempenho)

Na reprodução anterior a qualquer alteração, a mesma DLL do pacote (SHA-256 conferido) mediu **45,7163 ms** no modo estrito e **43,1825 ms** no Dapper, medianas de 15 processos por método. O modo estrito consumiu **2,5338 ms a mais (5,87%)** e alocou 124.768 B por consulta, frente a 123.216 B do Dapper. A verificação funcional conferiu ordem e valores nas cinco implementações do ensaio. [Resultados e reprodução](sqlserver-primeira-consulta-estrita.md)

## Fluxo

```mermaid
flowchart LR
    A[Primeira consulta] --> B[Resolver esquema e contrato do DTO]
    B --> C[Criar leitor estrito]
    C --> D[Ler e validar cada linha]
    D --> E[Conferir os 1.000 pedidos]
    E --> F[Comparar tempo e alocação]
```

| Contexto | Trabalho proposto | Como conferir |
| --- | --- | --- |
| Construção da projeção | Medir a resolução de membros, nulabilidade e geração do leitor separadamente da execução SQL. Reduzir o trabalho identificado no primeiro uso. | Comparar a primeira leitura de 1 e de 1.000 linhas. A validação do esquema também deve funcionar quando a consulta retorna zero linhas. |
| Leitura dos valores | Testar o retorno direto quando o driver já entrega o tipo CLR da propriedade. Hoje o caminho estrito chama o conversor genérico mesmo para um valor do tipo exato. Avaliar leitores tipados apenas se a medição apontar custo adicional relevante. | Conferir valores, conversões, nulos permitidos e obrigatórios, colunas ausentes ou ambíguas, aliases, construtores e detalhes das exceções. |
| Paridade com o Dapper | Repetir o caso-alvo em Release, com 15 processos por método, uma consulta por processo e zero aquecimento. Confirmar com 30 pares de processos novos, alternando a ordem, e publicar a dispersão e as duas razões de tempo. | Exigir razão ≤ 1,00 nas medianas do BenchmarkDotNet e na mediana das razões pareadas. Preservar o mesmo preparo dos dados e manter a construção do leitor dentro da consulta medida. |
| Regressão | Repetir a matriz no SQLite e no SQL Server, em cache frio e aquecido, com 1, 100 e 1.000 linhas. Medir Dapper, modo compatível e modo estrito. Comparar o candidato com a DLL da prévia 4 na mesma máquina. | Publicar as 36 combinações com latência e bytes por consulta. Repetir diferenças desfavoráveis em ordem alternada. Conferir também o teto de 1,25× no SQLite compatível aquecido com 1.000 linhas. |

A implementação deve funcionar pelo caminho público de `Query<T>` e se aplicar a outros DTOs com o mesmo contrato de projeção. O aceite inclui a suíte de mapeamento, a conferência dos valores e da ordem nos dois bancos e os dados brutos das medições.

## Resultado do plano

O candidato atingiu 0,9323× o Dapper no caso-alvo do BenchmarkDotNet e 0,8513× nas 30 rodadas alternadas. A suíte completa passou em 83 de 83 testes. [Matriz de regressão e dados da entrega](sqlserver-primeira-consulta-estrita.md#regressão-no-sqlite-e-no-sql-server)
