# Power DB

Power DB is een database voor de muziek op één computer, door Henk Hooijmans. Je wijst een map of een hele schijf aan. Power DB leest die plek met alle submappen, en de bestanden blijven waar ze zijn. De database onthoudt de gegevens, het pad, beoordelingen, afspeelbeurten en afspeellijsten.

De app is in het Nederlands. Het thema is licht, donker of systeem, en de tekstgrootte is instelbaar. Het menu links volgt het thema: wit in licht, donker in donker. Licht en donker hebben elk één blauw.

![Startscherm](docs/start.png)

## Wat je ermee doet

1. Open de database vanaf het startscherm. Daar zie je meteen hoeveel records, nummers en albums erin staan.
2. Plak een pad (`D:\Muziek`, `\\nas\muziek` of `/Volumes/Muziek`), kies een map, of kies een schijf. Toevoegen leest alles, ook in submappen. Tijdens het schrijven naar de database blijft het importeerscherm in beeld.
3. Zoek, sorteer en blader via Nummers, Albums, Artiesten, Genres en Mappen.
4. Dubbelklik een nummer om het af te spelen zolang de schijf bereikbaar is. Ontbreekt de schijf, dan noemt een melding de schijf bij naam.
5. Geef sterren, maak afspeellijsten en bekijk duplicaten. Power DB verwijdert geen muziekbestanden.
6. Onder Instellingen pas je thema en tekstgrootte aan, lees je mappen opnieuw in, of haal je ontbrekende nummers uit de database.

![Nummers](docs/nummers.png)

![Afspeellijsten](docs/afspeellijsten.png)

[Korte rondleiding](docs/rondleiding.mp4)

Spatie speelt of pauzeert. Ctrl+F zet de cursor in het zoekveld.

Hoezen worden uit het bestand gelezen zolang het bereikbaar is. Er is geen hoesarchief op schijf. Beoordelingen en afspeellijsten staan alleen in de database van Power DB, niet in de muziekbestanden.

## Zelf draaien

Je hebt de [.NET 11 SDK](https://dotnet.microsoft.com/download) nodig.

```bash
dotnet run --project src/PowerDB/PowerDB.csproj
```

Op Linux moet LibVLC aanwezig zijn (`libvlc`). Op macOS haalt de build de LibVLC-bestanden zelf op. De database komt op deze computer te staan:

- Windows: `%LocalAppData%\PowerDB\database.db`
- macOS: `~/Library/Application Support/PowerDB/database.db`
- Linux: `~/.local/share/PowerDB/database.db`

Een oudere `bibliotheek.db` in die map wordt de eerste keer hernoemd naar `database.db`. De database verhuist niet mee naar een andere computer. Paden op een Mac zijn andere paden dan op Windows.

## Windows-map maken

Vanaf een Mac of Linux:

```bash
./scripts/publish-windows.sh
```

Dat maakt `dist/windows` met `PowerDB.exe`. Kopieer de hele map naar de Windows-pc en start `PowerDB.exe`. Er is geen installatieprogramma. De eerste keer kan Windows SmartScreen waarschuwen; kies dan Meer informatie en Toch uitvoeren.

De map bevat LibVLC van VideoLAN (LGPL) om mp3, wav, flac, m4a, ogg, opus, wma, ape en vergelijkbare bestanden af te spelen.

Dit is alleen gecontroleerd op een Linux-machine: inlezen van submappen, het importeerscherm, zoeken, sorteren, hoezen, beoordelen, afspeellijsten, duplicaten, thema, tekstgrootte en afspelen. Op een echte Windows-pc controleer je nog stationsletters, UNC-paden naar een NAS, het audioapparaat, de schermschaal en de SmartScreen-melding.
