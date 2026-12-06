# Power DB

Power DB is een muziekbibliotheek voor één computer, door Henk Hooijmans. Je wijst mappen aan op een schijf of het netwerk. De bestanden blijven waar ze zijn. Power DB onthoudt de gegevens, het pad, beoordelingen, afspeelbeurten en afspeellijsten.

De app is in het Nederlands, met een licht, donker of systeemthema, en de tekstgrootte is instelbaar.

## Wat je ermee doet

1. Open de bibliotheek vanaf het startscherm.
2. Plak een pad (`D:\Muziek`, `\\nas\muziek` of `/Volumes/Muziek`) of kies een map, en klik op Toevoegen. Je kunt ook een map op het venster slepen.
3. Zoek, sorteer en blader via Nummers, Albums, Artiesten, Genres en Mappen.
4. Dubbelklik een nummer om het af te spelen zolang de schijf of het netwerk bereikbaar is.
5. Geef sterren, maak afspeellijsten en bekijk duplicaten. Power DB verwijdert geen muziekbestanden.
6. Onder Instellingen pas je thema en tekstgrootte aan, lees je mappen opnieuw in, of haal je ontbrekende nummers uit de bibliotheek.

Spatie speelt of pauzeert. Ctrl+F zet de cursor in het zoekveld.

Hoezen worden uit het bestand gelezen zolang het bereikbaar is. Er is geen hoesarchief op schijf. Beoordelingen en afspeellijsten staan alleen in de bibliotheek van Power DB, niet in de muziekbestanden.

## Zelf draaien

Je hebt de [.NET 11 SDK](https://dotnet.microsoft.com/download) nodig.

```bash
dotnet run --project src/PowerDB/PowerDB.csproj
```

Op Linux moet LibVLC aanwezig zijn (`libvlc`). Op macOS haalt de build de LibVLC-bibliotheken zelf op. De bibliotheek komt op deze computer te staan:

- Windows: `%LocalAppData%\PowerDB\bibliotheek.db`
- macOS: `~/Library/Application Support/PowerDB/bibliotheek.db`
- Linux: `~/.local/share/PowerDB/bibliotheek.db`

Een bibliotheek verhuist niet mee naar een andere computer. Paden op een Mac zijn andere paden dan op Windows.

## Windows-map maken

Vanaf een Mac of Linux:

```bash
./scripts/publish-windows.sh
```

Dat maakt `dist/windows` met `PowerDB.exe`. Kopieer de hele map naar de Windows-pc en start `PowerDB.exe`. Er is geen installatieprogramma. De eerste keer kan Windows SmartScreen waarschuwen; kies dan Meer informatie en Toch uitvoeren.

De map bevat LibVLC van VideoLAN (LGPL) om mp3, wav, flac, m4a, ogg, opus, wma, ape en vergelijkbare bestanden af te spelen.

Dit is alleen gecontroleerd op een Linux-machine: inlezen, zoeken, sorteren, hoezen, beoordelen, afspeellijsten, duplicaten, thema, tekstgrootte en afspelen. Op een echte Windows-pc controleer je nog stationsletters, UNC-paden naar een NAS, het audioapparaat, de schermschaal en de SmartScreen-melding.
