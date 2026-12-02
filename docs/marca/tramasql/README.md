# TramaSql

**Seu SQL, seu contrato.**

Micro-ORM para .NET com mapeamento estrito opcional.

![TramaSql. Seu SQL, seu contrato. Exemplo de consulta que omite uma propriedade obrigatória do DTO.](arte/social.png)

## A decisão de nome

Recomendo **TramaSql**. A palavra “trama” descreve como as colunas da consulta se ligam às propriedades do objeto. Também dá origem a um símbolo próprio, um T formado por duas fitas entrelaçadas. “Sql” situa a marca nas buscas e nas conversas entre desenvolvedores. O descritor “micro-ORM para .NET” completa a apresentação na primeira menção. O nome também comporta sessões, transações, dialetos e funcionalidades futuras.

Dapper consegue usar uma palavra comum como marca. PetaPoco traz o vocabulário de seus usuários no próprio nome, com “Poco”. RepoDB usa o sufixo “DB” para situar a categoria. Essas são leituras dos nomes e de como os projetos se apresentam. Para uma biblioteca que ainda precisa ser descoberta, TramaSql aproveita as duas últimas ideias e preserva a história do projeto original, que já oferecia mapeamento de objetos a quem queria escrever SQL fora do XML. [Dapper](https://github.com/DapperLib/Dapper) · [PetaPoco](https://github.com/CollaboratingPlatypus/PetaPoco) · [RepoDB](https://github.com/mikependon/RepoDB) · [ConnectionFactory.NET original](https://github.com/afernandes/ConnectionFactory.NET)

| Nome | O que comunica | O que pesa na decisão |
| --- | --- | --- |
| **TramaSql** | A ligação entre SQL e tipos .NET | Melhor combinação de história, identidade visual e espaço para crescer. “Trama” exige apresentação em inglês e já aparece em outra marca de tecnologia. |
| **PactoSql** | O acordo entre consulta e DTO | Melhor alternativa se a validação dominar a percepção do produto. O nome também pode sugerir uma ferramenta de testes de contrato. |
| **PrumoSql** | Rigor e precisão | Tem uma imagem visual clara. Pode ser confundido com um analisador de qualidade de SQL. |
| **LinhaLivre** | Liberdade para escrever consultas | Expressa a motivação original de sair do XML. A categoria fica menos clara e a expressão já tem usos comerciais e técnicos. |

Na triagem de 2 de dezembro de 2026, a consulta de ID exato no NuGet retornou zero resultados para os quatro nomes e seus equivalentes com sufixo `.DependencyInjection`. A busca pública do GitHub por nome de repositório retornou zero para TramaSql, PactoSql e PrumoSql e um resultado para LinhaLivre. O RDAP da Verisign retornou 404 para os três primeiros com sufixo `.com` e um registro para `linhalivre.com`. “Trama” já identifica outro produto de tecnologia. A triagem orienta a escolha do candidato. Registro de marca, direitos de terceiros e reserva de identificadores pedem verificação própria antes de assumir o nome publicamente. [Busca de TramaSql no NuGet](https://azuresearch-usnc.nuget.org/query?q=packageid%3ATramaSql&prerelease=true) · [Busca de TramaSql no GitHub](https://github.com/search?q=TramaSql+in%3Aname&type=repositories) · [RDAP de tramasql.com](https://rdap.verisign.com/com/v1/domain/TRAMASQL.COM) · [Produto Trama](https://gotrama.com/) · [LinhaLivre em Portugal](https://linhalivre.pt/login)

## Por que alguém experimentaria

O público inicial é a equipe .NET que já escreve SQL e mantém DTOs de leitura. Um campo que ficou vazio pode ser um resultado válido ou uma coluna que sumiu durante uma refatoração. A demonstração põe as duas situações ao alcance de quem revisa o pull request.

| Decisão do usuário | O que o projeto entrega | Onde conferir |
| --- | --- | --- |
| “Como descubro que perdi uma coluna?” | Para um POCO com `Nome` obrigatório inicializado com string vazia, o Dapper padrão e o modo compatível preservam o inicializador em uma projeção parcial. Com `StrictMapping = true`, a biblioteca identifica a coluna ausente. É possível escolher por consulta ou sessão. | [Demonstração lado a lado](demo/Program.cs) |
| “Quanto custa a validação?” | Benchmark reproduzível da mesma consulta parametrizada, com o mesmo DTO, materialização completa e contagem de bytes por operação. A conclusão depende do banco, da cardinalidade e da versão. | [Medição com Dapper 2.1.100](medicao.md) · [Matriz da prévia 7 com Dapper 2.1.79](../../desempenho-preview-7.md) |
| “Como testo sem migrar meu repositório todo?” | Uma sessão pode usar a conexão existente com `leaveOpen: true`. Para participar de uma transação existente, há `CfConnection.FromTransaction`. O SQL e os parâmetros da leitura piloto podem ser reaproveitados. | [Demonstração](demo/Program.cs) · [Guia de migração](../../migracao-v2.md) |
| “E quando a aplicação crescer?” | A integração opcional de DI registra sessões por chave. A aplicação pode fornecer um dialeto para seu provedor ADO.NET e usar streaming ou múltiplos resultados nas consultas que precisam deles. | [DI e múltiplos bancos](../../injecao-de-dependencias.md) · [APIs e dialetos](../../../README.md) |

O Dapper já tem uma primeira consulta curta diretamente na conexão, multi-mapping por linha e leitura de vários conjuntos. O projeto Dapper.AOT também fornece análise em compilação. Quem depende de multi-mapping ou precisa de uma publicação NativeAOT já homologada tem razões concretas para preservar esse caminho. O piloto ideal é uma consulta de relatório ou integração com campos obrigatórios e um teste de regressão que conseguiria detectar a mudança. [Dapper](https://github.com/DapperLib/Dapper#multi-mapping) · [Dapper.AOT](https://aot.dapperlib.dev/) · [Escopo da prévia](../../migracao-v2.md#escopo-por-provedor)

Para investir na próxima versão, a prioridade de desempenho é explicar a divergência do SQL Server com Dapper 2.1.100. O experimento mais informativo seria alternar os métodos em blocos pareados no mesmo host, incluindo as duas versões do Dapper e mantendo o mesmo binário da biblioteca. Para facilitar a adoção, eu validaria com os pilotos um exemplo de teste de integração que detecta uma projeção quebrada antes do deploy, inclusive com zero linhas. O uso da própria consulta e do provedor real daria à equipe um segundo motivo para manter o pacote. A demanda por multi-mapping e NativeAOT pode ser medida separadamente nos pilotos.

## Identidade e materiais

- **Grafia:** TramaSql, inclusive em texto inglês. Na primeira menção, use “TramaSql, micro-ORM para .NET”. O nome proposto para o pacote é `TramaSql` e a integração opcional seguiria como `TramaSql.DependencyInjection`.
- **Slogan em português:** Seu SQL, seu contrato.
- **Slogan em inglês:** Your SQL. Your mapping contract.
- **Símbolo oficial:** Virada, aprovada em 2 de dezembro de 2026. É uma fita com meia-torção que mostra a face da consulta antes da virada e a face do objeto depois dela. Cores: Tinta `#141821`, Urucum `#E4572E` e Linho `#F4F0E8`. O nome usa Instrument Sans SemiBold, convertida em contornos.
- **Arquivos oficiais:** os SVGs para fundo claro, fundo escuro e monocromáticos, o favicon, o ícone do NuGet e a capa social estão em [logo/](logo/), com o [guia de uso](logo/README.md). As propostas comparadas estão em [propostas/claude/](propostas/claude/).
- **Arte anterior:** a pasta [arte/](arte/) guarda a proposta anterior, com o T de duas fitas em verde-petróleo e laranja. Ela foi mantida como histórico, inclusive a capa social com o exemplo de consulta, e deve ser substituída pela Virada nas próximas peças.

## Textos prontos para o lançamento

**Descrição curta para GitHub e prévia de busca**

> Micro-ORM para .NET com SQL escrito à mão e mapeamento estrito opcional entre consultas e DTOs.

**Abertura do README em português**

> **TramaSql · Seu SQL, seu contrato.** Escreva a consulta que precisa e escolha quais projeções devem preencher todos os campos obrigatórios do DTO. Experimente com uma consulta existente e veja o que acontece quando uma coluna desaparece do resultado.

**Descrição para NuGet e README em inglês**

> TramaSql is a .NET micro-ORM for handwritten SQL. Enable strict mapping on a query to catch missing required columns when materializing a DTO. Try it alongside Dapper using the same connection, SQL and parameters.

Tags sugeridas para NuGet: `micro-orm`, `dotnet`, `sql`, `ado-net`, `data-mapping`, `strict-mapping`. A descrição do pacote principal pode apontar para o pacote de DI a partir da publicação de ambos.

**Post de apresentação para LinkedIn ou comunidade .NET**

> O que acontece quando alguém remove `Nome` do SELECT e o DTO continua esperando essa propriedade? Em um dos nossos exemplos, o pedido chega com o identificador correto e o nome vazio. O teste passaria se conferisse só o identificador.
>
> O TramaSql nasceu de um projeto meu para sair dos mapeamentos em XML e voltar a escrever SQL diretamente em .NET. Hoje ele oferece uma escolha por consulta. Ao ativar o mapeamento estrito, o mesmo exemplo identifica a coluna ausente durante a leitura.
>
> A demo roda em SQLite em memória e compara os dois comportamentos com o Dapper. Experimente omitir uma coluna e depois recolocá-la. Se isso resolver um problema real do seu projeto, conte qual consulta você escolheria para um piloto.

Ao publicar o post, use a URL pública da [demonstração](demo/Program.cs) no repositório escolhido e a [capa social](arte/social.png). A partir da raiz deste checkout, com SDK .NET 10 ou compatível, o leitor pode executar:

```powershell
dotnet run -c Release --project docs/marca/tramasql/demo
```

## Como decidir e ganhar visibilidade

| Momento | Ação | Critério para decidir |
| --- | --- | --- |
| Antes de adotar o nome | Mostrar TramaSql e PactoSql, com o mesmo descritor e em ordem alternada, a oito desenvolvedores que usam SQL em .NET, quatro lusófonos e quatro anglófonos. Depois de alguns minutos, pedir que digitem o nome de memória e expliquem o propósito da biblioteca. | Critério proposto: pelo menos seis dos oito escrevem TramaSql corretamente e associam o produto a consultas e objetos .NET. Se PactoSql superar TramaSql nas duas medidas, reconsiderar a preferência. É um teste qualitativo inicial. |
| Preparação | Validar os nomes nos mercados pretendidos, reservar os identificadores decididos e oferecer README PT/EN, demo executável, guia de adoção de uma consulta e medições com fonte. | Um desenvolvedor externo consegue executar a demo a partir de um clone limpo e explicar o erro observado. |
| Semana de lançamento | Publicar os pacotes aprovados, usar o ícone no NuGet e a capa no GitHub. Compartilhar o exemplo no LinkedIn e em comunidades .NET que aceitem divulgação de projetos. | Acompanhar origens de tráfego, visitantes e clones únicos no GitHub. Registrar separadamente os relatos voluntários de execução e eventuais falhas de instalação. |
| Semanas 2 a 4 | Convidar cinco equipes com SQL manual a experimentar uma consulta. Coletar provedor, DTO, resultado e principal dificuldade. Publicar reproduções autorizadas, inclusive as que favorecerem o Dapper. | Metas iniciais: três pilotos executados, duas equipes repetindo o uso em uma segunda consulta e pelo menos uma reprodução independente do benchmark. |

Downloads contam transferências de pacotes. Para decidir o que construir depois, a medida de adoção será quantas equipes voltaram por conta própria para uma segunda consulta e por qual motivo.
