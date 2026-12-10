# DataRescue by RicoDessau – Benutzerhandbuch

## Vor dem Start

1. Lade das Windows-x64-Paket von der offiziellen RicoRecovery-Projektseite herunter und entpacke es vollständig.
2. Starte `DataRescue.exe`. Das Programm startet als normaler Benutzer. Für direkten Zugriff auf physische Datenträger sind Administratorrechte erforderlich: Nutze dafür in der Anwendung die Schaltfläche „Als Administrator neu starten“. Abbilddateien lassen sich auch ohne Administratorrechte öffnen.
3. Sobald ein Datenträger Daten verloren hat: sofort keine Dateien mehr darauf speichern, keine Programme installieren und möglichst keine weiteren Schreibzugriffe zulassen.
4. Bei einem instabilen oder physisch auffälligen Laufwerk zuerst ein sektorweises Abbild auf einem anderen Datenträger erstellen. Bei ungewöhnlichen Geräuschen, wiederholten Verbindungsabbrüchen oder stark zunehmenden Lesefehlern das Laufwerk ausschalten und professionelle Hilfe erwägen.

## Scan und Wiederherstellung

1. Wähle den betroffenen physischen Datenträger oder öffne eine vorhandene Abbilddatei.
2. Wähle das passende Verfahren:
   - **Schnellscan:** nutzt noch vorhandene Dateisystem-Metadaten. Dateinamen und Ordnerstruktur können erhalten bleiben.
   - **Tiefenscan:** sucht nach bekannten Dateisignaturen. Ergebnisse können ohne ursprünglichen Dateinamen/Ordner erscheinen und sind nicht immer vollständig.
   - **Partitionsanalyse:** sucht nach erkennbaren Partitionsstrukturen.
3. Prüfe Fund, Dateigröße, Dateityp und Integritätshinweise. Eine gute Einschätzung ist keine Garantie für den Inhalt.
4. Wähle nur die benötigten Dateien aus.
5. Speichere sie ausschließlich auf einem anderen physischen Datenträger. Die Anwendung blockiert erkannte Ziele auf dem Quelldatenträger.
6. Öffne wichtige wiederhergestellte Dateien und prüfe ihren Inhalt mit der passenden Anwendung.

## Wichtige Grenzen

- Überschriebene Daten können nicht aus dem Nichts rekonstruiert werden.
- SSD-TRIM und Garbage Collection können gelöschte Inhalte bereits endgültig entfernt haben.
- Signatur-Carving kann nur die Formate und Dateistrukturen rekonstruieren, für die ein passender Extent-Resolver existiert. Eine erkannte Kopfzeile allein belegt keine vollständige Datei.
- Fragmentierte Dateien können ohne ausreichende Dateisystem-Metadaten unvollständig bleiben. Die vorhandene Fragmentrekonstruktion deckt nur begrenzte Szenarien und ausgewählte Formate ab.
- Verschlüsselte, beschädigte, komprimierte oder proprietäre Formate können zusätzliche Schlüssel bzw. spezialisierte Parser erfordern.
- Bei Lesefehlern können Teile einer wiederhergestellten Datei fehlen. Prüfe die Ergebnisberichte und die Datei selbst.
- Gelöschte Dateien werden nie ohne Vorbehalt als vollständig wiederhergestellt gemeldet. Auch wenn die Cluster als frei markiert sind, können sie nach dem Löschen überschrieben oder vom System geleert worden sein. Diese Dateien erscheinen als „Wiederhergestellt mit Fehlern“ und müssen von dir geprüft werden.
- Es gibt keine Garantie, dass jede Datei gefunden oder wiederhergestellt werden kann.

## Abbilder und Wiederherstellung: Dateinamen

- Während der Erstellung eines Abbilds und beim Schreiben einer wiederhergestellten Datei trägt die Datei die Endung `.partial`. Erst nach erfolgreichem Abschluss erhält sie ihren endgültigen Namen. Eine `.partial`-Datei ist daher unvollständig.
- Eine unterbrochene Abbilderstellung kann fortgesetzt werden.
- Eine vorhandene Abbild-Datei wird nur nach deiner ausdrücklichen Bestätigung ersetzt. Bereits vorhandene wiederhergestellte Dateien werden nie überschrieben, stattdessen erhält die neue Datei einen eindeutigen Namen.

## Sicherer Umgang

- Niemals auf den Quelldatenträger wiederherstellen.
- Keine Wiederherstellungssoftware auf dem betroffenen Laufwerk installieren.
- Bei wichtigen Daten zuerst ein Abbild auf einem separaten Laufwerk erstellen und möglichst nur mit diesem Abbild arbeiten.
- Das Programm ersetzt keine professionelle Datenrettung bei mechanischen oder elektronischen Defekten.
