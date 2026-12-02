# Plano de desempenho a partir da prévia 6

## Comparação e critério de aceite

A referência é o pacote local `2.0.0-preview.6`. A comparação usa Dapper 2.1.79 padrão, SQLite em memória e SQL Server LocalDB, consulta síncrona parametrizada, conexão já aberta, a mesma projeção e a lista inteiramente materializada. A matriz cobre 1, 100 e 1.000 linhas, primeira consulta e cache aquecido, nos modos compatível e estrito. São 24 comparações com o Dapper. Outras operações, redes, drivers e projeções exigem medições próprias.

O alvo de latência é razão biblioteca/Dapper de no máximo 1,00 em cada célula, sem margem positiva declarada como empate. Medir também o tempo relativo à prévia 6 e os bytes alocados por operação. Validar todos os IDs, nomes e a ordem dos resultados fora do cronômetro. Uma mudança que altere o resultado ou enfraqueça a validação estrita é descartada.

## Fluxo

```mermaid
flowchart LR
    A[Reproduzir as diferenças] --> B[Isolar custo por consulta e por linha]
    B --> C[Testar uma hipótese por vez]
    C --> D[Verificar contratos e rodar matriz]
    D --> E[Confirmar casos lentos ou inconclusivos]
```

| Contexto | Trabalho | Evidência |
| --- | --- | --- |
| Diagnóstico | Comparar Dapper, prévia 6 e ADO.NET no mesmo driver. Isolar criação do comando e parâmetros, resolução do plano, primeira materialização e leitura das linhas. | Medidas por fase e distinção entre custo fixo, custo por linha e variação do servidor. |
| Primeira consulta | Investigar alocações e compilação do plano para classes com setters. Medir em processos novos sem aquecer a consulta avaliada. | Tempo e bytes, inclusive quando a projeção está vazia ou incompleta. |
| Cache aquecido | Investigar leituras tipadas, boxing, conversões e consultas repetidas aos metadados. Uma especialização por driver exige um critério de reutilização do plano que considere o leitor relevante. | Comparação com o caminho geral, incluindo SQLite com tipos que variam entre linhas e SQL Server com NULL. |
| Regressão | Testar nulos, aliases, conversores, colunas duplicadas, ordem e cardinalidade, além da suíte existente. Repetir a matriz BenchmarkDotNet com configuração idêntica para os concorrentes. | Relatórios brutos de latência e alocação, DLLs identificadas por hash e testes Release. |

Nos casos próximos do alvo, comparar execuções pareadas com ordem alternada. Usar processos independentes como unidades de repetição e reportar a mediana das razões com intervalo de confiança. Intervalo que atravessa 1,00 é inconclusivo quanto à vantagem. A alegação de paridade ou vantagem para a matriz inteira exige considerar a incerteza das múltiplas comparações. Manter no relatório os resultados desfavoráveis. O perfil frio se refere ao processo e ao mapeamento da consulta, com a preparação do banco fora do cronômetro.

## Ponto de partida

Na matriz curta da prévia 6, o modo estrito aquecido do SQL Server ficou 8,7% acima da média do Dapper com uma linha e 14,4% acima com 100 linhas. O compatível aquecido do SQLite ficou 1,3% acima com 1.000 linhas. As alocações frias adicionais no SQLite foram 1.256 bytes em cada cardinalidade. A repetição de 20 processos no SQL Server frio com 1.000 linhas inverteu a ordem de latência observada na rodada curta. Esses dados orientam a investigação e não isolam sua causa. [Medições e metodologia da prévia 6](arquitetura-preview-6.md)
