# Modo compatível aquecido em consultas tipadas

O objetivo é reduzir o tempo de `Query<T>` em uma linha no SQLite e em 100 linhas no SQL Server, tomando como referência a versão de trabalho que produziu [a rodada anterior](listas-tipadas.md). Nela, as médias do BenchmarkDotNet favoreceram o TramaSql nos dois casos. Nos blocos alternados, porém, os intervalos de 95% da razão TramaSql/Dapper incluíram 1.

```mermaid
flowchart LR
    A[Congelar a versão atual] --> B[Medir vínculo e leitura]
    B --> C[SQLite: reduzir custo por consulta]
    B --> D[SQL Server: reduzir custo por linha]
    C --> E[Comparar APIs públicas e conferir dados]
    D --> E
    E --> F[Repetir matriz fria e aquecida]
```

## Implementação

- **SQLite, uma linha.** Medir separadamente o trabalho fixo de criar o comando, vincular o parâmetro e localizar o materializador. Testar a eliminação de trabalho repetido nos metadados do vínculo. Preservar a leitura do valor atual do objeto de parâmetros, os dialetos externos, a transação vigente e o descarte.
- **SQL Server, 100 linhas.** Testar a leitura de texto compatível com uma chamada ao leitor por coluna que já tenha o tipo esperado. Comparar com o caminho atual de sondagem de nulo seguida de leitura tipada. Conferir texto vazio, nulo, inicializador, tipos não coincidentes e mudança de projeção. Medir separadamente o ganho do vínculo compartilhado, se houver.
- **Decisão.** Comparar cada candidato com a versão congelada, manter as alterações que trouxerem benefício verificável e repetir a medição com o código escolhido. O consumidor continuará usando a mesma consulta pública, com parâmetros e materialização integral da lista.

## Critérios de verificação

1. Executar antes e depois o mesmo SQL e conferir quantidade, ordem e campos. Manter testes dos contratos compatível e estrito.
2. Nos dois casos-alvo, comparar candidato, referência e Dapper com cache aquecido, mesma conexão e ordem alternada. Usar 12 processos por caso na confirmação, com sementes predefinidas de 101 a 112. Calcular a razão por processo e um intervalo t de 95% sobre os logaritmos. Relatar separadamente o efeito da alteração e a posição diante do Dapper. Um limite superior abaixo de 1 sustenta a afirmação de vantagem nesse caso.
3. Repetir a matriz BenchmarkDotNet da rodada anterior nos dois bancos, nos dois modos, com 1, 100 e 1.000 pedidos e um Post de 13 campos. Frio corresponde à primeira consulta tipada em processo novo, com a conexão aberta. Aquecido usa três lançamentos, quatro iterações de aquecimento e seis de medição. Conferir também o recorte de listas da suíte original.
4. Apresentar médias, dispersão, alocações e razões diante do Dapper e da referência. Identificar ganhos, inversões e resultados inconclusivos individualmente. Verificar build Release e testes com SQL Server e SQLite.

[Resultados da implementação e dos ensaios](modo-compativel-aquecido.md)
