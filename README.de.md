<p align="center"><img src="images/banner.png" alt="Eorzean Vault" width="100%"></p>

# Eorzean Vault

[Português](README.md) · [English](README.en.md) · [日本語](README.ja.md) · **Deutsch** · [Français](README.fr.md)

Alle deine FFXIV-Lager in einem Tresor.

## Funktionen

- Ein Feld pro Lager mit eigenem Symbol, alle gleichzeitig sichtbar
- Gegenstände zum Verschieben von Feld zu Feld **ziehen**
- Haupt-Tab mit allem, was überall öffnet; Gehilfen und Lager in einem zweiten Tab
- Öffnet die Satteltasche unsichtbar mit dem Tresor (abschaltbar)
- Suche, Filter nach Kategorie und Lager, Sortierung
- Zeigt, wo jeder Gegenstand liegt und wie viele du besitzt
- Tab **Ordnen**: welche Stapel du zusammenlegen kannst, um Platz zu schaffen
- Oberfläche auf Portugiesisch (Standard), Englisch, Japanisch, Deutsch und Französisch

> Eorzean Vault erhöht **nicht** das Lagerlimit des Spiels. Es verbindet deine Inventare: alles auf einen Blick und dazwischen verschieben.

## Unterstützte Lager

| Lager | Wann gelesen |
|---|---|
| Inventar | Automatisch |
| Arsenal | Automatisch |
| Satteltasche | Beim Öffnen der Satteltasche |
| Premium-Satteltasche | Mit Abo, beim Öffnen |
| Gehilfen-Inventar | Beim Öffnen jedes Gehilfen-Inventars |
| Wohnungslager | Beim Öffnen des Lagers im Haus |

Gelesene Daten werden auf deinem Computer gespeichert und bleiben sichtbar, auch wenn Gehilfe oder Haus geschlossen sind.

## Gegenstände verschieben

Klicke einen Gegenstand an und wähle Stapel und Ziel. Jeder Klick verschiebt **einen Stapel**; keine Warteschlange, keine Automatik.

| Von | Nach |
|---|---|
| Inventar | Arsenal (Ausrüstung), Satteltaschen, offener Gehilfe, Lager (Einrichtung) |
| Arsenal | Inventar, Satteltaschen, offener Gehilfe |
| Satteltaschen | Inventar, Arsenal |
| Gehilfe | Inventar (Ausrüstung kann im Arsenal landen) |
| Wohnungslager | Inventar |

Satteltasche, Gehilfe oder Lager müssen im Spiel geöffnet sein. Das Wohnungslager nimmt nur Einrichtung, ist **experimentell** und anfangs deaktiviert.

## Installation

1. Gib im Spiel `/xlsettings` ein und öffne den Tab **Experimental**
2. Füge unter **Custom Plugin Repositories** die Adresse unten ein, klicke auf **+** und speichere
3. Gib `/xlplugins` ein, suche **Eorzean Vault** und installiere es

```
https://raw.githubusercontent.com/yurammaruy/EorzeanVault/main/repo.json
```

## Verwendung

`/evault` öffnet den Tresor. `/evault Trank` sucht direkt. Die Sprache änderst du im Einstellungs-Tab.

## Hinweis

Drittanbieter-Plugins sind laut den Nutzungsbedingungen von Square Enix nicht erlaubt. Nutzung auf eigene Gefahr. FINAL FANTASY XIV © SQUARE ENIX. Fanprojekt ohne Verbindung zu Square Enix.

## Markierungen und Sammelaktionen

- **Rechtsklick** auf ein Item öffnet das Spielmenü mit Extras: *verkaufen*, *gegen Siegel verkaufen*, *Müll*, *Materia extrahieren*.
- **Verkaufen / Siegel:** Beim NPC-Shop oder der Expertenlieferung erscheint ein Fenster mit den markierten Items; nach Bestätigung wird einzeln verkauft.
- **Müll löschen** und **Materia extrahieren:** Schaltflächen unten, immer mit Bestätigungsliste. Gearset-Items und Items mit Materia werden nie weggeworfen.
- Filter **Anzeigen**: extrahierbar, bereit (100 %) oder markiert.
- Alles läuft über die Spielfenster, ein Item nach dem anderen, jederzeit stoppbar. Automatisierung kann gegen die Nutzungsbedingungen verstoßen; auf eigenes Risiko.
