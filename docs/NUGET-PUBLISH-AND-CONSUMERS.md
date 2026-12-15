# nerd-components NuGet — publish og forbruger-workflow

Gælder alle host-projekter der refererer **NuGet**-pakker fra [nerd-components](https://github.com/janhjordie/nerd-components) (fx `TheNerdCollective.Integrations.Dar`).

## Publicering (kun nerd-components repo)

1. Bump `<Version>` i det relevante `*.csproj`.
2. Commit og push til **`main`** på `janhjordie/nerd-components`.
3. GitHub Actions (*Publish NuGet Packages*) bygger og pusher til [nuget.org](https://www.nuget.org).

**Stop her** i forhold til host-projekter — gå ikke videre til consumer-trin før pakken er synlig.

## NuGet-indeksering (forventet forsinkelse)

Efter workflow *Your package was pushed* kan der gå **fra få minutter til længere** før versionen kan restores:

- CI i host-repo fejler med **NU1102** (*Nearest version: X.Y.Z-1*) indtil pakken er live.
- Verificér før consumer-bump:

```bash
curl -sS "https://api.nuget.org/v3-flatcontainer/<package-id.lower>/index.json" | grep "<version>"
# eller
dotnet restore path/to/Consumer.csproj
```

## Forbruger-host (DN-Turmodul, BilletSalg, …)

**Aldrig** i samme omgang som nerd-components publish:

1. Vent til NuGet-versionen findes (ovenfor).
2. Opdatér `PackageReference` (og evt. git **submodule**-pointer til nerd-components commit).
3. Commit og push **host-repo** alene.

### To commits, to pushes

| Trin | Repo | Indhold |
|------|------|---------|
| 1 | nerd-components | Version bump + fix/feature |
| 2 | Host (efter NuGet er klar) | `PackageReference`, submodule SHA, evt. kode der kræver ny pakke |

## Cursor-regel for agenter

Host-projekter kan installere reglen fra:

`docs/cursor-rules/nerd-components-nuget-consumer.mdc`

Kopiér filen til host-projektets `.cursor/rules/` med `alwaysApply: true`.