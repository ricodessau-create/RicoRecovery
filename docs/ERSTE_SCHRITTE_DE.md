# Erste Schritte – DataRescue by RicoDessau

**Wichtig:** Wenn Daten fehlen, beende die Nutzung des betroffenen Datenträgers sofort. Jeder weitere Schreibvorgang kann Daten überschreiben.

## Empfohlener Ablauf

1. Starte DataRescue auf einem anderen Laufwerk als dem betroffenen Datenträger.
2. Wenn möglich, erstelle zunächst ein vollständiges Datenträgerabbild auf einem separaten Laufwerk.
3. Scanne bevorzugt das Abbild, damit das Original nicht unnötig belastet wird.
4. Nutze zuerst den Schnellscan, wenn Dateisystemstrukturen noch vorhanden sein könnten.
5. Nutze den Tiefenscan, wenn der Schnellscan nicht die benötigten Dateien findet oder das Dateisystem fehlt.
6. Prüfe Integritätsstatus und Vorschau. „Gefunden“ bedeutet nicht automatisch „vollständig“. Gelöschte Dateien erscheinen bewusst nur „mit Fehlern“ wiederhergestellt, weil ihr Inhalt nicht bestätigt werden kann.
7. Stelle Dateien auf einem anderen physischen Datenträger wieder her.
8. Kontrolliere die wiederhergestellten Dateien manuell.

## Bedeutung der Scan-Ergebnisse

- **Gültig:** Die unterstützte Dateistruktur wurde geprüft. Das ist keine Garantie für fehlerfreien fachlichen Inhalt.
- **Plausibel:** Die Struktur wirkt plausibel, konnte aber nicht vollständig verifiziert werden.
- **Unverified / Nicht verifiziert:** Dateigrenzen oder Größe beruhen auf einer Heuristik.
- **Beschädigt / Abgeschnitten:** Strukturfehler oder fehlendes Dateiende; die Datei kann unvollständig sein.

Bei kritischen Daten, physischen Defekten oder unklaren Ergebnissen sollte ein professioneller Datenrettungsdienst hinzugezogen werden.
