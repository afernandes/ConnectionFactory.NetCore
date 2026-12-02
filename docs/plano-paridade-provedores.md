# Plano de correção da paridade com o Dapper

## Critério de aceite

A referência é a matriz funcional de dez operações em dez combinações de banco e versão. O consumidor deve instalar o novo NuGet, construir a sessão com `new TramaSqlConnection(db)` e passar nos **100 casos**. O comparador deve verificar cada resultado e valor esperado, inclusive os cenários em que o Dapper também falhou. Um caso pulado, uma preparação mal-sucedida ou um resultado numérico incorreto impedem a aprovação daquela combinação. [Matriz de referência](matriz-bancos-dapper.md)

O arquivo de resultados registra **76/100** para a prévia 3 no perfil padrão e **94/100** para o Dapper 2.1.79. O pacote arquivado e o NuGet local têm o mesmo SHA-256, `6A355054613E2F2A563733EEA63BED78B46B62C60684713B91D7A1185BCDB54D`. Uma nova execução do verificador original confirmou os resultados de partida em DuckDB (3/10), SQL Server Compact (7/10) e SQLite (10/10).

## Fluxo e responsabilidades

```mermaid
flowchart TD
    A[Consumidor com DbConnection] --> B[Selecionar comportamento do provedor na sessão]
    B --> C[Preparar comando e vincular parâmetros]
    B --> D[Compor listas e conjuntos vazios]
    B --> E[Abrir e acompanhar a transação]
    C --> F[Executar no banco real]
    D --> F
    E --> F
    F --> G[Conferir dados e reutilização da sessão]
    G --> H[Comparar por banco e operação]
```

| Contexto | Correção prevista | Evidência de aceite |
| --- | --- | --- |
| Sessão e dialeto | Selecionar o comportamento conhecido a partir da conexão. Respeitar o dialeto fornecido explicitamente e a extensibilidade para outros drivers. Manter as dependências de drivers nos consumidores e nos testes. | Construtor padrão nos dez alvos e testes dos dialetos personalizados existentes. |
| Comandos e parâmetros | No Oracle, configurar binding por nome no comando e usar `:` no SQL. No DuckDB, distinguir o marcador `$p0` no SQL do nome `p0` na coleção. Aplicar o mesmo comportamento aos caminhos síncronos, assíncronos e da fachada legada que executam esses comandos. | A expressão `b * 10 + a` com `a=2` e `b=7` devolve 72. Conferir também interpolação, texto com apóstrofo e parâmetros de saída. |
| Listas | Gerar um conjunto vazio válido para Oracle 21 e 23, Firebird e SQL Server Compact. Preservar o tipo, os operadores `IN` e `NOT IN` e a semântica para uma coluna nula. | Mesma chamada a `Sql.List` com conjuntos cheios e vazios. Nenhuma tabela de negócio ou subconsulta manual exigida do consumidor. |
| Transações | Usar o isolamento padrão adequado ao provedor quando omitido e respeitar a escolha explícita do chamador. Corrigir a identificação de transações concluídas em DuckDB e SQL Server Compact. Preservar o acesso à transação do driver para integração com ADO.NET. | Rollback, nova consulta, nova transação, commit e conferência dos dados na mesma sessão. Cobrir também tentativa de iniciar uma segunda transação ainda ativa e descarte sem commit. |
| Regressão e entrega | Transformar os cenários corrigidos em testes repetíveis. Executar a matriz contra o pacote candidato e o Dapper 2.1.79, nas mesmas condições, além das suítes atuais e da verificação de compatibilidade pública. | Matriz por operação, pacote local instalável, resultados brutos e comparação com a `preview.3`. Preservar o modo estrito e conferir a primeira consulta e o cache aquecido nos benchmarks existentes de SQLite e SQL Server. |

## Ordem de execução

1. Congelar os resultados da prévia anterior e reproduzir as falhas com o verificador original.
2. Corrigir binding por nome e composição de listas. Começar pelo Oracle, onde a troca de valores pode passar silenciosamente.
3. Corrigir o ciclo de vida das transações e testar as demais integrações que usam o mesmo código.
4. Instalar o pacote candidato fora da solução, executar a matriz completa e comparar as medições de desempenho. Registrar o banco, o driver, o volume e o estado de cache junto de cada resultado de tempo.

A cobertura funcional deste plano inclui SQL Server, PostgreSQL, SQLite, MySQL, MariaDB, Oracle Free 23, Oracle XE 21, Firebird, DuckDB e SQL Server Compact no ambiente legado Windows validado. A meta de 100/100 se refere a essas operações e versões. O relatório de desempenho deve apresentar latência e alocações separadamente da contagem funcional.

## Entrega da prévia 4

O pacote alcançou 100/100 nos dez alvos, com seis aprovações adicionais em relação ao Dapper e 24 em relação à prévia 3. O comparativo de versões inclui medições pareadas da primeira consulta e do cache aquecido com o mesmo DTO e os mesmos drivers. [Relatório funcional e de desempenho](paridade-provedores.md)
