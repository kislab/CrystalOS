# Crystal OS

Windows 11 Home (Deutsch, x64) mit eigenem schwarz-goldenen Setup, automatischer Programminstallation, Widgets und Kontrollcenter.

![USB-Ersteller](Bilder/auswahl.png)

## USB-Stick erstellen

Du brauchst einen USB-Stick ab 16 GB und die deutsche [Windows-11-ISO von Microsoft](https://www.microsoft.com/de-de/software-download/windows11). Liegt sie im Ordner „Downloads“, wird sie von selbst gefunden.

**Windows** (PowerShell, fragt nach Administratorrechten):

```powershell
irm https://raw.githubusercontent.com/kislab/CrystalOS/main/install.ps1 | iex
```

**Mac** (Terminal, braucht [Homebrew](https://brew.sh/de/)):

```bash
curl -fsSL https://raw.githubusercontent.com/kislab/CrystalOS/main/install.sh | bash
```

Danach im Fenster den Stick wählen. **Alles auf dem Stick wird gelöscht.** Am Ende wird jede Datei zurückgelesen und verglichen. Über „Protokoll öffnen“ siehst du jeden Schritt.

![Fortschritt](Bilder/fortschritt.png)

## Was passiert dabei?

Hier liegen kein Windows und keine Programme anderer Hersteller. Der Ersteller nimmt deine ISO von Microsoft, lädt die Programme direkt bei ihren Herstellern und setzt alles auf deinem PC zusammen. Unter Windows wird die Unterschrift jedes Herstellers sofort geprüft, bei einem am Mac erstellten Stick vor der Installation.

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
