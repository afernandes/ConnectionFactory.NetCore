# TramaSql: propostas de marca (Claude)

Abra primeiro a **[prancha.html](prancha.html)** no navegador. Ela funciona offline e mostra as duas propostas lado a lado, com os mesmos tamanhos e fundos, ícones em 16, 32 e 128 px em tamanho real e os pixels ampliados.

## As duas propostas

### 01 · Laçada (T entrelaçado)

A barra do T é uma alça fechada. A haste é o fio que a atravessa: passa por cima da borda de baixo e some sob a borda de cima, como a linha no buraco da agulha. São dois traços que se entrelaçam de fato. Tipografia: Geist SemiBold.

Funciona bem a partir de 32 px. A 16 px as folgas de 1 px que mostram o cruzamento desaparecem, e sobra um T com alça.

### 02 · Encaixe (recomendada)

Duas peças idênticas, giradas 180°, que se encaixam como uma junta de marcenaria. Uma é a consulta e a outra é o objeto: cada coluna ocupa o lugar de uma propriedade, sem XML e sem cola. A junta entre as peças desenha um **S**, de Sql. Tipografia: Space Grotesk SemiBold.

### 03 · Virada (liberdade total)

Uma fita com meia-torção. Antes da virada ela mostra a face da consulta e, depois, a face do objeto: é a mesma faixa de dados vista do outro lado. As bordas se cruzam no centro, que é o ponto da trama, e a silhueta lembra o ⋈ da junção relacional. Os cortes em V nas pontas indicam que é uma fita. Tipografia: Instrument Sans SemiBold.

Veja a comparação com a Encaixe em **[prancha-03.html](prancha-03.html)**. Os arquivos estão em `proposta-03/` e seguem os mesmos nomes de `final/`.

### Por que a 02

- **Leitura pequena:** é um bloco cheio cortado por uma junta, por isso continua nítido no favicon de 16 px e ocupa bem o quadrado do NuGet.
- **Relação com o produto:** mostra duas metades independentes que se encaixam peça a peça, que é o mapeamento entre colunas e propriedades.
- **Reconhecimento:** um quadrado com uma junta em S não se parece com Dapper, com o roxo do .NET nem com cilindros, raios ou chaves.

## Slogan

**Seu SQL, bem tramado.**
Em inglês (NuGet, README): **Plain SQL, tightly woven.**

Alternativas: "Do SQL ao objeto, sem costura aparente.", "Cada coluna no seu lugar.", "SQL in. Objects out. Nothing in between."

## Arquivos finais (proposta 02)

Todos os SVGs usam apenas `<path>` com `viewBox`. O texto está convertido em contornos e não há fontes, imagens raster nem referências externas.

| Arquivo | Uso |
| --- | --- |
| `final/tramasql-simbolo.svg` | Símbolo para fundo claro |
| `final/tramasql-simbolo-escuro.svg` | Símbolo para fundo escuro |
| `final/tramasql-simbolo-mono.svg` / `-mono-branco.svg` | Símbolo em uma cor (preto / branco) |
| `final/tramasql-assinatura-horizontal.svg` | Símbolo + nome, fundo claro |
| `final/tramasql-assinatura-horizontal-escuro.svg` | Símbolo + nome, fundo escuro |
| `final/tramasql-assinatura-horizontal-mono.svg` / `-mono-branco.svg` | Assinatura em uma cor |
| `final/tramasql-icone.svg` / `-escuro.svg` | Ícone quadrado 128 com margem |
| `final/tramasql-favicon-16.svg` | Ícone ajustado à grade de 16 px (linhas de 3 px, juntas de 1 px) |
| `final/tramasql-nuget-128.png` | PNG 128 × 128 com fundo transparente, para o NuGet |

Cada SVG separa as partes por classe (`base`, `acento`, `nome`) para facilitar a edição em Figma, Illustrator ou Inkscape.

### GitHub (README com tema claro e escuro)

```html
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/marca/tramasql/propostas/claude/final/tramasql-assinatura-horizontal-escuro.svg">
  <img alt="TramaSql" src="docs/marca/tramasql/propostas/claude/final/tramasql-assinatura-horizontal.svg" height="64">
</picture>
```

### NuGet

```xml
<PropertyGroup>
  <PackageIcon>tramasql-nuget-128.png</PackageIcon>
</PropertyGroup>
<ItemGroup>
  <None Include="..\docs\marca\tramasql\propostas\claude\final\tramasql-nuget-128.png" Pack="true" PackagePath="\" />
</ItemGroup>
```

A Virada é a mais memorável das três e tem mais personalidade, mas é mais abstrata e preenche menos o quadrado do ícone. Para pacote, favicon e documentação técnica, a Encaixe continua sendo a recomendação. Se a prioridade for personalidade, a Virada é a escolha.

## Paleta

| Nome | Hex | Uso |
| --- | --- | --- |
| Tinta | `#141821` | Peça da consulta e nome em fundo claro |
| Linho | `#F4F0E8` | Peça da consulta e nome em fundo escuro |
| Anil | `#3551D6` | Peça do objeto em fundo claro |
| Anil no escuro | `#7D93FF` | Peça do objeto em fundo escuro |
| Urucum | `#E4572E` | Acento da proposta 01 |
| Urucum no escuro | `#F26A3F` | Acento da proposta 01 em fundo escuro |

## Uso

- Respeite a grafia **TramaSql**, com T e S maiúsculos.
- Mantenha ao redor do símbolo uma área livre de pelo menos 1/4 da altura dele.
- Abaixo de 24 px use `tramasql-favicon-16.svg`.
- Não separe as duas peças, não gire o símbolo e não troque as cores entre as peças.

## Fontes tipográficas

Geist (Vercel) e Space Grotesk (Florian Karsten) são licenciadas pela SIL Open Font License 1.1. Os nomes foram convertidos em contornos; nenhuma fonte é distribuída com os arquivos.
