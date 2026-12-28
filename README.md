# Scope Audio RTX

VST3-Plugin für Sprache in Elgato Wave Link unter Windows x64. Es verarbeitet das Mikrofonsignal lokal mit dem NVIDIA Audio Effects SDK. Der Einrichter lädt die benötigten NVIDIA-Dateien und prüft die Effekte mit einem Testsignal.

**[Windows-Setup herunterladen](https://github.com/ScopeBotlul/ScopeAudioRTX/releases/latest)** · [Einrichtung und Hilfe](START.txt) · [Selbst kompilieren](BUILD.txt)

![Scope Audio RTX mit den Sprachfiltern und der Updateprüfung im Testhost](plugin.png)

## Funktionen

- Geräuschunterdrückung und Raumechoentfernung lassen sich einzeln oder kombiniert verwenden.
- Studio Voice Low Latency bietet die vier Profile Default, Bright, Full und Warm. Bei aktivem Studio Voice pausieren die beiden anderen Filter.
- Mit Bypass lässt sich das Originalsignal vergleichen.
- **Auf Updates prüfen** ruft das aktuelle GitHub-Release für das Plugin ab. Der Einrichter prüft separat auf **NVIDIA-Updates**.

## Voraussetzungen

Das aktuelle Zielsystem ist Windows x64 mit einer GeForce RTX 4080 (Ada), 48 kHz und Wave Link 3. Der Einrichter verwendet das Windows Audio Effects SDK 3.1.0.27 für x86_64 und die passenden Ada-Modelle. Andere Grafikkarten und Hosts sind nicht geprüft. Für den Download benötigt das NVIDIA-Konto Zugriff auf den NGC Catalog und die betreffenden Ressourcen.

## Installation

1. Die EXE unter [Releases](https://github.com/ScopeBotlul/ScopeAudioRTX/releases) herunterladen und starten. Die ZIP enthält dieselbe EXE. Sie ist unsigniert.
2. **Automatisch laden** wählen. Falls nötig bei NVIDIA einen persönlichen Schlüssel mit der Berechtigung **NGC Catalog** erstellen und nur im lokalen Eingabefeld einfügen. Eine eigene SDK-ZIP ist optional.
3. Sind SDK und Modelle schon vorhanden, **Effekte testen** wählen. Der Test läuft ohne Mikrofonaufnahme.
4. Wave Link vollständig beenden. **VST3 installieren** oder **VST3 aktualisieren** wählen und die Windows-Rückfrage bestätigen.
5. Den Einrichter schließen. In Wave Link am Mikrofoneingang **Effekt hinzufügen → Scope Audio RTX** auswählen.

![Scope Audio RTX Einrichtung unter Windows](setup.png)

## Betrieb und Datenschutz

Während der Nutzung muss Wave Link laufen. Der Einrichter und die separate Broadcast-App können geschlossen bleiben. Das SDK und die Modelle müssen lokal verfügbar bleiben. Der Einrichter speichert den NGC-Schlüssel nur auf Wunsch verschlüsselt für das aktuelle Windows-Konto. Das Plugin nutzt für die Versionsprüfung die öffentliche GitHub-API ohne Schlüssel. Die Prüfung wird nur per Klick ausgelöst.

Bei fehlenden Modellen, beim Laden oder bei Überlastung kann das unverarbeitete Eingangssignal hörbar sein. Das Plugin ist kein Ersatz für die Stummschaltung. Die Sprachverarbeitung arbeitet mit Mono und verursacht zusätzliche Latenz.

## Entwicklung

Build und Testablauf stehen in [BUILD.txt](BUILD.txt). Das Repository enthält die Quellen für den VST3-Effekt, die Einrichtung, den lokalen Prüfer und die Tests. Die NVIDIA-Bibliotheken und Modelle werden separat von NVIDIA bezogen. Für sie gelten die Bedingungen von NVIDIA.

Unabhängiges Projekt ohne Verbindung zu NVIDIA, Elgato oder Steinberg.
