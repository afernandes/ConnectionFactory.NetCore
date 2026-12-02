# Publicação no NuGet

Os pacotes `TramaSql` e `TramaSql.DependencyInjection` são gerados só pelo SDK do .NET (`dotnet pack`). Não há `.nuspec`, `nuget.exe` nem scripts locais de publicação: o nuget.org recebe apenas o que o workflow [`release.yml`](../.github/workflows/release.yml) empacota a partir de uma tag.

## Onde ficam versão e metadados

| O quê | Arquivo |
| --- | --- |
| Versão única dos pacotes | `src/Directory.Build.props` (`<Version>`) |
| Autor, licença MIT, URLs, ícone, README, SourceLink e símbolos | `src/Directory.Build.props` |
| `PackageId`, descrição, tags e conteúdo extra de cada pacote | o `.csproj` de cada projeto em `src/` |

O SourceLink vem embutido no SDK do .NET 8 ou superior. Cada pacote sai com o commit de origem no `.nuspec`, um `.snupkg` de símbolos e, no CI, build determinístico (`ContinuousIntegrationBuild`), o que permite depurar o código da biblioteca direto do GitHub.

## Como lançar uma versão

1. Atualize `<Version>` em `src/Directory.Build.props` (por exemplo, `2.0.0-preview.8` ou `2.0.0`) e faça o merge na `master`.
2. Crie e envie a tag com o mesmo número, prefixado por `v`:

   ```bash
   git tag v2.0.0-preview.8
   git push origin v2.0.0-preview.8
   ```

3. O workflow **Publicar no NuGet** confere que a tag é igual à versão do projeto, compila, roda os testes com SQLite, empacota, instala os pacotes em consumidores isolados e, só então, publica no nuget.org e cria o release no GitHub com os `.nupkg` e `.snupkg` anexados. Versões com sufixo (`-preview.8`) viram pré-lançamento.

Se a tag não bater com a versão, o workflow falha antes de publicar. Apague a tag (`git push origin :refs/tags/vX`), corrija e envie de novo. O envio usa `--skip-duplicate`, então rodar o mesmo release outra vez não duplica pacotes.

## Configuração única no nuget.org e no GitHub

A publicação usa **Trusted Publishing** (OIDC): o GitHub troca um token de curta duração por uma chave temporária do nuget.org. Não existe chave de API guardada no repositório.

1. No nuget.org, em **Trusted Publishing**, crie uma política com:
   - Repository owner: `afernandes`
   - Repository: `TramaSql`
   - Workflow file: `release.yml`
   - Environment: `nuget`
2. No GitHub, em **Settings > Secrets and variables > Actions**, crie o segredo `NUGET_USER` com o seu nome de usuário do nuget.org (o nome do perfil, não o e-mail).
3. Em **Settings > Environments**, crie o ambiente `nuget`. Recomenda-se marcar **Required reviewers** para aprovar manualmente cada publicação e limitar as tags permitidas a `v*`.

Antes da primeira publicação com a nova marca, confirme que a política cobre `TramaSql` e `TramaSql.DependencyInjection` e aponta para a nova URL do repositório.

## Validar localmente

```bash
dotnet pack src/TramaSql -c Release -o artifacts/package
dotnet pack src/TramaSql.DependencyInjection -c Release -o artifacts/package
pwsh ./eng/Test-Package.ps1 -PackageDirectory artifacts/package -Framework net10.0
```
