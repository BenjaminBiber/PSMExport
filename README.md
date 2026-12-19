<p align="center">
  <img src="PSM-Download/wwwroot/favicon.svg" alt="PSM-Export Logo" width="96">
</p>

# PSM-Export

Blazor-Server-App, die Pflanzenschutzmittel („PSM“) aus der öffentlichen [BVL-PSM-API](https://psm-api.bvl.bund.de/ords/psm/api-v1/) als **CSV** exportiert: alle Mittel inklusive Wirkstoffen, Zulassungszeitraum und dekodierten Schadorganismen.

- .NET 9, Blazor Server (interaktives Server-Rendering), Bootstrap-Oberfläche
- Datenzugriff über den NuGet-Client [`BenjaminBiber.PSM-Api`](https://github.com/BenjaminBiber/BenjaminBiber.PSM-Api)
- Die BVL-API ist öffentlich, es sind keine Zugangsdaten nötig

## Funktionen

- **Spaltenauswahl:** Die Spalten des Mittel-Exports lassen sich einzeln an- und abwählen (standardmäßig alle).
- **Preview:** Lädt die Daten mit Fortschrittsanzeige (Anzahl fertig, geschätzte Restzeit) und zeigt die ersten 20 Einträge als Tabelle.
- **CSV-Export:** Erzeugt `psm-export.csv` mit den gewählten Spalten.
- **API-CSV-Downloads:** Für jede `GetAll…Async`-Methode des Clients gibt es einen eigenen CSV-Download (Dateiname aus dem Methodennamen, z. B. `GetAllKodeAsync` → `kode.csv`). Die Kode-Listen (`kode`, `kodeliste`, `kodeliste_feldname`) werden seitenweise direkt von der API geladen.
- **HTTP-Endpunkte** für Skripte:
  - `GET /export?columns=kennr,name,...` – Mittel-Export; ohne `columns` werden alle Spalten ausgegeben
  - `GET /api-export?method=GetAllKodeAsync` – CSV für eine `GetAll…Async`-Methode

## CSV-Format

- Trennzeichen `;`, Kodierung UTF-8 mit BOM (öffnet direkt in Excel)
- Felder mit Trennzeichen oder Zeilenumbruch werden in Anführungszeichen gesetzt
- Spalten des Mittel-Exports (IDs für `columns`, Definition im Client):

| ID | Spalte | Inhalt |
|---|---|---|
| `kennr` | Kennr | Zulassungsnummer |
| `name` | Mittelname | Name des Mittels |
| `zulassung_von` | Zulassung von | Datum, `yyyy-MM-dd` |
| `zulassung_bis` | Zulassung bis | Datum, `yyyy-MM-dd` |
| `wirkstoffe` | Wirkstoffe | Wirkstoff mit Gehalt und Einheit, getrennt mit `; ` |
| `schadorganismen` | Schadorganismen | `Kode (Text)`, getrennt mit `; ` |

Die API-CSV-Downloads nutzen die Eigenschaften der jeweiligen API-Antwort als Spalten (alphabetisch sortiert, Datumswerte formatiert).

## Start mit Docker Compose

```bash
docker compose up -d
```

Die App läuft danach unter http://localhost:8080. [docker-compose.yml](docker-compose.yml) zieht das Image `benjaminbiber/psmexport:latest` von Docker Hub und mappt Port `8080`.

Lokal bauen statt Image ziehen:

```bash
docker build -t psmexport .
docker run --rm -p 8080:8080 psmexport
```

## Lokal starten

Voraussetzung: .NET SDK 9 (siehe [global.json](global.json)).

```bash
cd PSM-Download
dotnet run --launch-profile http
```

Die App öffnet sich unter http://localhost:5232 (Profil `https`: https://localhost:7269).

## Konfiguration

Die App liest die ASP.NET-Core-Standardkonfiguration; Werte lassen sich in [PSM-Download/appsettings.json](PSM-Download/appsettings.json) oder per Umgebungsvariable setzen (`__` als Trenner).

| Einstellung / Variable | Bedeutung | Standard |
|---|---|---|
| `PsmApi:BaseUrl` / `PsmApi__BaseUrl` | Basis-URL der BVL-PSM-API | `https://psm-api.bvl.bund.de/ords/psm/api-v1/` |
| `PsmApi:PageSize` / `PsmApi__PageSize` | Einträge pro API-Seite | `1000` |
| `ASPNETCORE_URLS` | Lauschadresse (im Image gesetzt) | `http://+:8080` |
| `ASPNETCORE_ENVIRONMENT` | Umgebung (in Compose gesetzt) | `Production` |

## Docker-Image per GitHub Action

[.github/workflows/docker.yml](.github/workflows/docker.yml) baut das [Dockerfile](Dockerfile) (Multi-Stage, `dotnet/sdk:9.0` → `dotnet/aspnet:9.0`) mit QEMU und Buildx und pusht `benjaminbiber/psmexport:latest` nach Docker Hub. Ausgelöst wird der Workflow bei jedem Push auf `main` oder manuell (`workflow_dispatch`). Im GitHub-Repo werden dafür die Secrets `DOCKERHUB_USERNAME` und `DOCKERHUB_PASSWORD` benötigt.

## Lizenz

MIT – siehe [LICENSE](LICENSE).
