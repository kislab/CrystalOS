# Crystal OS

Windows 11 Home (Deutsch, x64) mit eigenem schwarz-goldenen Setup, automatischer Programminstallation, Widgets und Kontrollcenter.

![USB-Ersteller](Bilder/auswahl.png)

## USB-Stick erstellen

Du brauchst nur einen USB-Stick ab 16 GB, rund 25 GB freien Platz und Internet. Den Rest holt der Ersteller selbst: Windows 11 direkt bei Microsoft (etwa 6 GB) und die Programme bei ihren Herstellern.

**Windows:**

1. **Windows + R** drücken, `powershell` eingeben und **Enter** drücken.
2. Diese Zeile in das neue Fenster einfügen, **Enter** drücken und die Frage nach Administratorrechten bestätigen:

```powershell
irm https://raw.githubusercontent.com/kislab/CrystalOS/main/install.ps1 | iex
```

**Mac mit Apple-Chip** (Terminal, installiert [Homebrew](https://brew.sh/de/) und wimlib von selbst, falls sie fehlen, und fragt dafür nach dem Mac-Passwort):

```bash
curl -fsSL https://raw.githubusercontent.com/kislab/CrystalOS/main/install.sh | bash
```

Danach im Fenster den Stick wählen. **Alles auf dem Stick wird gelöscht.** Am Ende wird jede Datei zurückgelesen und verglichen. Über „Protokoll öffnen“ siehst du jeden Schritt.

![Fortschritt](Bilder/fortschritt.png)

## Was passiert dabei?

Hier liegen kein Windows und keine Programme anderer Hersteller. Der Ersteller lädt Windows bei Microsoft, vergleicht die Prüfsumme, lädt die Programme direkt bei ihren Herstellern und setzt alles auf deinem PC zusammen. Unter Windows wird die Unterschrift jedes Herstellers sofort geprüft, bei einem am Mac erstellten Stick vor der Installation.

Du brauchst eine eigene Windows-Lizenz. Für die Programme gelten die Bedingungen ihrer Hersteller. Crystal OS ist kein Produkt von Microsoft.

## Updates

Im Fenster „Crystal OS“ steht oben rechts, ob es hier eine neuere Version gibt. Ein Klick lädt sie und tauscht die eigenen Programme aus. Geht etwas schief, bleibt die alte Version erhalten.

## Fremde Bestandteile

| Teil | Lizenz |
| --- | --- |
| [wimlib](https://wimlib.net/) | GPLv3 oder LGPLv3, Texte liegen bei |
| [macOS-Mauszeiger für Windows](https://github.com/antiden/macOS-cursors-for-Windows) von antiden | MIT |
| Windhawk-Mods „Windows 11 File Explorer Styler“ und „Windows 11 Notification Center Styler“ von m417z | GPLv3, Quelltext liegt bei |
| Windhawk-Mod „Translucent Windows“ von Undisputed00x | MIT, Quelltext liegt bei |
| „Crystal OS Explorer“, abgeleitet vom File Explorer Styler | GPLv3, Quelltext liegt bei |
