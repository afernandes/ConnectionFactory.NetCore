# Alocações da primeira consulta estrita

## Critérios de aceite

No SQL Server LocalDB, a primeira consulta estrita de 1.000 linhas deve alocar **no máximo tantos bytes quanto o Dapper**. A referência é o binário da entrega de latência, que mediu 124.768 B contra 123.216 B do Dapper 2.1.79. Na mesma entrega, os tempos foram 32,50 ms contra 34,86 ms em 15 processos por método. A mediana das razões nas 30 rodadas alternadas foi 0,8513×. [Relatório da referência](sqlserver-primeira-consulta-estrita.md)

| Contexto | Mudança ou medição | Critério |
| --- | --- | --- |
| Memória | Reproduzir o resultado do MemoryDiagnoser e contar separadamente os bytes da thread durante a primeira chamada síncrona em processo novo. Usar a mesma consulta, os mesmos parâmetros, o mesmo DTO e a lista materializada completa. | Diferença candidato menos Dapper ≤ 0 B no caso-alvo. Registrar também os valores absolutos na medição direta, isolando o preparo da tabela e a conferência das linhas. |
| Implementação | Distinguir custo fixo de custo por linha. Medir a preparação do plano, a leitura de valores e o crescimento da lista. Priorizar a redução comprovada com menor impacto no código. A leitura tipada de valores numéricos é uma hipótese para evitar boxing. | Implementação pelo caminho público de consulta, aplicável a outros DTOs e volumes. Preservar conversões, nulabilidade, aliases, construtores e diagnósticos. |
| Latência | Comparar Dapper, binário anterior e candidato no mesmo ambiente. Usar 15 processos por método no BenchmarkDotNet e 30 rodadas alternadas no alvo. | Manter a mediana estrita igual ou inferior à do Dapper nas duas medições e verificar a mudança de latência contra o binário anterior nas mesmas rodadas. Investigar pioras reproduzíveis. |
| Regressão | Reexecutar Dapper, compatível e estrito em SQLite e SQL Server, com cache frio e aquecido, para 1, 100 e 1.000 linhas. | Publicar latência e bytes nas 36 combinações. Verificar o limite de 1,25× no SQLite compatível aquecido com 1.000 linhas e confirmar diferenças desfavoráveis em séries alternadas. |

```mermaid
flowchart LR
    A[Processo novo e tabela pronta] --> B[Iniciar contadores]
    B --> C[Vincular parâmetros e obter esquema]
    C --> D[Validar projeção e materializar linhas]
    D --> E[Encerrar contadores]
    E --> F[Conferir valores e ordem]
    F --> G[Comparar Dapper, referência e candidato]
```

O plano, os metadados e o materializador são criados durante a primeira consulta medida. Se a otimização depender de um contrato específico do driver, o cache de projeções deverá distinguir leitores com semânticas diferentes. Os testes devem incluir `DBNull`, conversões numéricas, campos ausentes em resultado vazio e a reutilização do mesmo DTO entre leitores.

Os resultados da implementação, as 36 combinações e a comparação com a DLL anterior estão no [relatório de alocações e latência](alocacoes-primeira-consulta-estrita.md).
