# Dateiformate und technische Grenzen

DataRescue kombiniert Dateisystemanalyse mit Signatur-Carving. Diese Verfahren liefern unterschiedliche Arten von Ergebnissen.

## Dateisystemanalyse

Die Anwendung enthält Analyzer für:

- NTFS
- FAT16
- FAT32
- exFAT
- EXT2
- EXT3
- EXT4

Die Analyse wurde automatisiert mit echten, vom Betriebssystem erzeugten Abbildern geprüft: NTFS, FAT32 und exFAT unter Windows sowie ext2, ext3 und ext4 mit mke2fs. Geprüft wurde das Finden und identische Wiederherstellen aktiver Dateien. Der Inhalt gelöschter Dateien konnte in dieser Prüfung nicht belegt werden, weil das Testsystem freigegebene Bereiche leerte. Fragmentierte oder beschädigte ext-Dateisysteme und der Zugriff auf echte Hardware wurden nicht geprüft.

Ob gelöschte Dateien wiederherstellbar sind, hängt unter anderem davon ab, ob Metadaten und Datenbereiche noch vorhanden sind und ob die betreffenden Cluster überschrieben wurden.

## Signatur-Carving

Für ausgewählte Formate existieren strukturbasierte Extent-Resolver, die Dateigrenzen anhand von Formatstrukturen ermitteln. Dazu zählen unter anderem JPEG, PNG, GIF, BMP, RIFF/WAV, MP4, Matroska, MPEG-Programmstrom, MP3, AAC/ADTS, Ogg, OLE, ZIP, 7z, RAR, TAR, PDF, RTF, SQLite und UTF-8-Text mit BOM.

Weitere Einträge im Signaturkatalog werden heuristisch erkannt. Bei ihnen kann die Dateigröße nur geschätzt werden oder bis zu einer Obergrenze reichen. Solche Funde werden als nicht verifiziert gekennzeichnet und dürfen nicht mit einer vollständig rekonstruierten Datei gleichgesetzt werden.

## Fragmentierung

Fragment-Rekonstruktion ist keine universelle Funktion. Der aktuelle Rekonstruktor unterstützt begrenzte Heuristiken für ausgewählte Strategien (PNG, ZIP, 7z, MP4, Ogg, GIF und JPEG). Eine sichere Rekonstruktion beliebig fragmentierter Dateien ist ohne zusätzliche Metadaten nicht allgemein möglich.

## Was nicht versprochen wird

Es wird weder garantiert, dass alle Dateitypen erkannt werden, noch dass alle gefundenen Dateien vollständig und lesbar sind. Überschriebene oder durch TRIM verworfene Daten können nicht wiederhergestellt werden. Vor dem produktiven Einsatz muss das konkrete Laufwerksszenario mit Testdaten geprüft werden.
