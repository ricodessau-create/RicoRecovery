# DataRescue by RicoDessau

**Windows-Datenrettung – lokal, transparent und ohne Abo.**

DataRescue ist eine Windows-Desktop-Anwendung zum Analysieren von Datenträgern, Auffinden wiederherstellbarer Dateien und Speichern gefundener Daten auf einem separaten Zielmedium.

> Wichtig: Eine Datenrettung kann nie garantiert werden. Bei Datenverlust die betroffene Festplatte möglichst sofort nicht mehr verwenden. Wiederhergestellte Dateien niemals auf das Quelllaufwerk schreiben.

## Funktionen

- Datenträger auswählen und Abbilder öffnen
- Analyse von NTFS, FAT, exFAT und EXT
- Schnellscan nach gelöschten Dateisystemeinträgen
- Tiefenscan anhand von Dateisignaturen
- Suche nach verlorenen MBR- und GPT-Partitionen
- Datei-Prüfung, Duplikaterkennung und Wiederherstellungsberichte
- Scan-Sitzungen und Protokolle

Der tatsächliche Funktionsumfang hängt vom Datenträger, Dateisystem und Zustand der Daten ab. **Signaturerkennung ist nicht gleich vollständige Wiederherstellung:** Einige Katalogeinträge werden derzeit nur heuristisch abgegrenzt und ausdrücklich als nicht verifiziert markiert. Fragmentierte Dateien lassen sich beim reinen Carving nicht allgemein rekonstruieren. SSD-TRIM, Überschreiben, Verschlüsselung oder ein physischer Defekt können eine Wiederherstellung unmöglich machen. Die detaillierte, ehrliche Abdeckungsmatrix steht in [RECOVERY_SUPPORT.md](RECOVERY_SUPPORT.md).

## Sicherheit

1. Den betroffenen Datenträger nach Datenverlust nicht weiter beschreiben.
2. Den betroffenen Datenträger ausschließlich als Quelle auswählen.
3. Warnungen vor dem Scan beachten.
4. Wiederhergestellte Dateien immer auf einem anderen physischen Datenträger speichern.
5. Bei ungewöhnlichen Geräuschen oder physischem Defekt das Laufwerk ausschalten und professionelle Hilfe erwägen.

Die Anwendung ist darauf ausgelegt, Quelldatenträger schreibgeschützt zu öffnen. Das ersetzt keinen Hardware-Schreibblocker und garantiert nicht, dass sich jeder Controller oder Treiber fehlerfrei verhält. Für unwiederbringliche oder beweisrelevante Daten ist vorab ein geprüftes Abbild und ein geeigneter forensischer Ablauf erforderlich.

## Systemanforderungen

- Windows 10 oder Windows 11, 64-Bit
- Die Anwendung startet als normaler Benutzer. Für den direkten Zugriff auf physische Datenträger startet sie auf Wunsch über die Schaltfläche „Als Administrator neu starten“ mit Administratorrechten neu
- Bei Self-contained-Builds ist die .NET-Laufzeit enthalten

## Download und Start

Nach Veröffentlichung eines Versions-Tags findest du das Windows-x64-Paket inklusive SHA-256-Prüfsumme unter [GitHub Releases](https://github.com/ricodessau-create/RicoRecovery/releases). Entpacke die ZIP-Datei vollständig in einen eigenen Ordner und starte anschließend `DataRescue.exe`. Für den direkten Zugriff auf physische Datenträger sind Administratorrechte erforderlich; die Anwendung bietet dafür den Neustart als Administrator an. Die aktuelle Version ist eine Vorabversion (0.9.0). Der zugehörige Actions-Build bleibt zusätzlich 90 Tage als Artefakt verfügbar.

## Entwicklung

Voraussetzung: .NET 10 SDK.

```powershell
dotnet restore RicoRecovery.slnx
dotnet build RicoRecovery.slnx -c Release --no-restore
dotnet test tests/RicoRecovery.Tests/RicoRecovery.Tests.csproj -c Release
dotnet publish src/RicoRecovery.App/RicoRecovery.App.csproj -c Release -r win-x64 --self-contained true -o publish
```

## Projektstruktur

- `src/RicoRecovery.App` — WPF-Desktop-Anwendung
- `src/RicoRecovery.Core` — Domänenmodelle und Sicherheitsregeln
- `src/RicoRecovery.Storage` — Datenträgerzugriff
- `src/RicoRecovery.FileSystems` — Dateisystem-Analyse
- `src/RicoRecovery.Recovery` — Scan, Imaging und Wiederherstellung
- `src/RicoRecovery.Infrastructure` — Infrastruktur und Protokollierung
- `tests/RicoRecovery.Tests` — automatisierte Tests

## Lizenz und Nutzung

DataRescue ist proprietäre Software und kein Open Source. Alle Rechte liegen bei RicoDessau. Ohne ausdrückliche schriftliche Erlaubnis darf die Software weder genutzt noch kopiert, verändert oder weitergegeben werden; der sichtbare Quelltext räumt keine Nutzungsrechte ein. Der genaue Wortlaut steht in der Datei [LICENSE](LICENSE). Es wird ohne Gewähr bereitgestellt. Vor jedem Rettungsversuch sollte nach Möglichkeit ein separates Abbild erstellt werden. RicoDessau übernimmt keine Garantie für eine erfolgreiche Wiederherstellung oder Haftung für Datenverluste durch die Nutzung.

**DataRescue by RicoDessau**
