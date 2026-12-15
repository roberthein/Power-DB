# Power DB

Power DB is een database voor de muziek op één computer, door Henk Hooijmans. Je wijst een map of een hele schijf aan. Power DB leest die plek met alle submappen, en de bestanden blijven waar ze zijn. De database onthoudt de gegevens, het pad, beoordelingen, afspeelbeurten en afspeellijsten.

De app is in het Nederlands. Het thema is licht, donker of systeem, en de tekstgrootte is instelbaar. Het menu staat als balk bovenaan en volgt het thema. Licht en donker hebben elk één blauw. De app opent terwijl de database nog laadt.

De versie voor 64-bit Windows staat bij de [releases](https://github.com/roberthein/Power-DB/releases). Download `PowerDB-1.0.7-win-x64.zip`, pak de map uit en start `PowerDB.exe`.

![Startscherm](docs/start.png)

## Wat je ermee doet

1. Power DB opent meteen, ook terwijl de database nog laadt. De balk bovenaan blijft dan zichtbaar. Je ziet hoeveel nummers, artiesten en albums erin staan. Bestandsnaam is het eerste scherm. Er is één venster: nog een keer openen haalt dat venster naar voren.
2. Plak een pad (`D:\Muziek`, `\\nas\muziek` of `/Volumes/Muziek`), kies een map, of kies een schijf. Toevoegen leest alles, ook in submappen. Opnieuw inlezen voegt geen dubbele nummers toe en haalt nummers weg die niet meer in die map of op die schijf staan. Een schijf die niet is aangesloten blijft ongemoeid. Tijdens het schrijven naar de database blijft het importeerscherm in beeld.
3. Zoek, sorteer en blader via de balk bovenaan: Bestandsnaam, Nummers, Albums, Artiesten, Genres, Mappen en Afspeellijsten. Het zoekveld filtert alleen het scherm waar je bent. De tellers bovenaan volgen dat resultaat: nummers, artiesten en albums. Elk woord moet voorkomen; accenten en hoofdletters tellen niet mee.
4. Dubbelklik een nummer om het af te spelen zolang de schijf bereikbaar is. Ontbreekt de schijf, dan blijft het nummer in de speler staan, met de hoes als die er is, en een melding noemt de schijf bij naam.
5. Geef sterren, maak afspeellijsten en bekijk duplicaten. Power DB verwijdert geen muziekbestanden.
6. Onder Instellingen pas je thema, tekstgrootte en gelijk volume aan, lees je mappen opnieuw in, of haal je ontbrekende nummers uit de database. Gelijk volume zet nummers ongeveer even hard; je kunt het uitzetten. Daar bewaar je ook een kopie van de database, of lees je een kopie van een andere computer in.
7. Selecties toont vijf sterren, nooit afgespeeld, onlangs toegevoegd, wat er nu bereikbaar is, en wat ontbreekt.
8. Albums toont de hoezen als raster, met de nummers over de volle breedte eronder. Een hoes die bij het inlezen in het bestand zat, blijft in de database en is ook zichtbaar als de schijf later niet is aangesloten. Via Kolommen verberg je kolommen, en je versleept een kolomkop om de volgorde te wijzigen. Bestandsnaam staat vooraan. Breedte, volgorde, zichtbaarheid en sortering blijven bewaard. Componist en cd-nummer komen uit de tags. Een nummer zonder albumtag krijgt de mapnaam. Ontbreekt de duur, dan rekent Power DB die uit het bestand.
9. Onder Instellingen staat Bijwerken. Power DB kijkt bij het starten of GitHub een nieuwere Windows-versie heeft. De release is openbaar, dus daar is geen GitHub-account voor nodig. Bijwerken vervangt alleen het programma. De database en alles wat erin staat blijft staan.

![Nummers](docs/nummers.png)

![Albums](docs/albums.png)

![Selecties](docs/selecties.png)

![Afspeellijsten](docs/afspeellijsten.png)

![Instellingen](docs/instellingen.png)

![Database kopiëren](docs/database.png)

[Korte rondleiding](docs/rondleiding.mp4)

Spatie speelt of pauzeert. Ctrl+F zet de cursor in het zoekveld.

Een hoes die bij het inlezen in het bestand zat, wordt in de database bewaard. Die reist mee als je de database naar een andere computer kopieert. Rechtsklik een nummer en kies Gegevens wijzigen om titel, artiest, album of componist in de database te verbeteren. Selecteer een of meer nummers, klik opnieuw met de rechtermuisknop en kies Afdrukken. Het vel toont titel, artiest, album en duur in een letter die goed te lezen is. Power DB schrijft niets terug in de muziekbestanden, en een latere scan laat die verbetering staan.

Zoeken en bladeren lopen via een index in de database, zodat een grote collectie snel blijft. De nummerslijst tekent alleen de rijen die in beeld staan. Albums, artiesten, genres en mappen lezen een kant-en-klare telling, die mee verandert als je nummers toevoegt of weghaalt. Bij een zoekopdracht verschijnt het aantal nummers meteen; artiesten en albums volgen als de trefferlijst klein genoeg is. Een heel brede zoekopdracht toont daar een streep. De zoekindex wordt bij de eerste start van deze versie opgebouwd. Bij een grote database gebeurt dat op de achtergrond; tot die klaar is, meldt het zoekveld „Zoekindex wordt bijgewerkt…”. Een heel brede zoekopdracht toont de eerste 20.000 treffers en vraagt om de zoekopdracht te verfijnen. Het albumraster toont maximaal 480 hoezen tegelijk; de teller noemt het totaal. Sterren in de lijst zijn tekst; de beoordeling zet je met de rechtermuisknop. Een ontbrekend album of een duur van nul wordt na het eerste scherm aangevuld, een paar honderd nummers tegelijk.

## Donker thema

Donker gebruikt dezelfde indeling, met een donker menu en een lichter blauw.

![Startscherm in donker](docs/start-donker.png)

![Nummers in donker](docs/nummers-donker.png)

![Albums in donker](docs/albums-donker.png)

![Selecties in donker](docs/selecties-donker.png)

![Instellingen in donker](docs/instellingen-donker.png)

## Zelf draaien

Je hebt de [.NET 11 SDK](https://dotnet.microsoft.com/download) nodig.

```bash
dotnet run --project src/PowerDB/PowerDB.csproj
```

Op Linux moet LibVLC aanwezig zijn (`libvlc`). Op macOS haalt de build de LibVLC-bestanden zelf op. De database komt op deze computer te staan:

- Windows: `%LocalAppData%\PowerDB\database.db`
- macOS: `~/Library/Application Support/PowerDB/database.db`
- Linux: `~/.local/share/PowerDB/database.db`

Een oudere `bibliotheek.db` in die map wordt de eerste keer hernoemd naar `database.db`.

## Meenemen naar een andere computer

Beoordelingen, afspeelbeurten en afspeellijsten staan alleen in het databasebestand. Power DB schrijft niets terug in de muziekbestanden, omdat die schijven vaak niet aangesloten zijn.

Onder Instellingen kies je **Kopie opslaan…**. Het bestand heet bijvoorbeeld `PowerDB-2026-12-06.db`. Op de andere computer kies je **Database inlezen…**. De muziek zelf wordt niet gekopieerd: de schijf moet daar ook bereikbaar zijn. Als het pad anders begint, vul je het oude begin en het nieuwe begin in, bijvoorbeeld `D:\Muziek` en `/Volumes/Muziek`. Lege velden laten de paden staan zoals ze zijn.

## Windows

De kant-en-klare versie voor 64-bit Windows staat bij de [releases](https://github.com/roberthein/Power-DB/releases/tag/v1.0.7). Download `PowerDB-1.0.7-win-x64.zip`, pak hem uit en start `PowerDB.exe`. Er is geen installatieprogramma. De eerste keer kan Windows SmartScreen waarschuwen; kies dan Meer informatie en Toch uitvoeren.

`PowerDB.exe` heeft de andere bestanden in die map nodig. Daarin zit LibVLC van VideoLAN (LGPL) om mp3, wav, flac, m4a, ogg, opus, wma, ape en vergelijkbare bestanden af te spelen.

Zelf bouwen vanaf een Mac of Linux:

```bash
./scripts/publish-windows.sh
```

Dat maakt `dist/windows` met `PowerDB.exe`. Kopieer de hele map naar de Windows-pc.

Dit is alleen gecontroleerd op een Linux-machine: inlezen van submappen, het importeerscherm, zoeken, sorteren, hoezen, beoordelen, afspeellijsten, duplicaten, thema, tekstgrootte en afspelen. Op een echte Windows-pc controleer je nog stationsletters, UNC-paden naar een NAS, het audioapparaat, de schermschaal en de SmartScreen-melding.
