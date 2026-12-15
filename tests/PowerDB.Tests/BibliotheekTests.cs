using PowerDB.Core;

namespace PowerDB.Tests;

public class BibliotheekTests : IDisposable
{
    readonly string _map = Directory.CreateTempSubdirectory("powerdb-lib").FullName;

    public void Dispose() => Directory.Delete(_map, true);

    [Fact]
    public async Task Scan_bewaart_beoordeling_en_haalt_verdwenen_bestanden_weg()
    {
        var muziek = Path.Combine(_map, "muziek");
        Directory.CreateDirectory(muziek);
        var blijven = Path.Combine(muziek, "blijven.wav");
        var weg = Path.Combine(muziek, "weg.wav");
        Wav.Schrijf(blijven);
        Wav.Schrijf(weg);
        Wav.Tag(blijven, "Blijven", "Ada", "Plaat", "Jazz", 2020, 1);
        Wav.Tag(weg, "Weg", "Ada", "Plaat", "Jazz", 2020, 2);
        File.WriteAllText(Path.Combine(muziek, "notitie.txt"), "geen muziek");

        using var db = new LibraryDatabase(Path.Combine(_map, "bib.db"));
        var bronId = db.VoegBron(Paden.Sleutel(muziek), "muziek");
        var scanner = new LibraryScanner(db);
        var eerste = await scanner.ScanAsync(bronId, null, CancellationToken.None);

        Assert.False(eerste.NietBereikbaar);
        Assert.Equal(2, eerste.Gevonden);
        var tracks = db.AlleTracks();
        Assert.Equal(2, tracks.Count);
        var blijvenTrack = Assert.Single(tracks, t => t.Title == "Blijven");
        Assert.Equal("Ada", blijvenTrack.Artist);
        Assert.Equal("Jazz", blijvenTrack.Genre);
        Assert.Equal(2020, blijvenTrack.Year);
        Assert.Equal(1, blijvenTrack.TrackNumber);
        Assert.True(blijvenTrack.DurationMs > 0);

        db.ZetBeoordeling(blijvenTrack.Id, 5);
        db.NoteerAfspeel(blijvenTrack.Id, new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc));
        var lijst = db.MaakAfspeellijst("Avond");
        db.VoegAanAfspeellijst(lijst, tracks.Select(t => t.Id).ToList());

        var opnieuw = await scanner.ScanAsync(bronId, null, CancellationToken.None);
        Assert.Equal(2, opnieuw.Gevonden);
        Assert.Equal(0, opnieuw.Verwijderd);
        Assert.Equal(2, db.AlleTracks().Count);

        File.Delete(weg);

        var tweede = await scanner.ScanAsync(bronId, null, CancellationToken.None);
        Assert.Equal(1, tweede.Gevonden);
        Assert.Equal(1, tweede.Verwijderd);
        tracks = db.AlleTracks();
        blijvenTrack = Assert.Single(tracks);
        Assert.Equal("Blijven", blijvenTrack.Title);
        Assert.Equal(5, blijvenTrack.Rating);
        Assert.Equal(1, blijvenTrack.PlayCount);
        Assert.False(blijvenTrack.Missing);
        Assert.Equal([blijvenTrack.Id], db.AfspeellijstIds(lijst));

        Directory.Delete(muziek, true);
        var derde = await scanner.ScanAsync(bronId, null, CancellationToken.None);
        Assert.True(derde.NietBereikbaar);
        Assert.False(db.AlleTracks().Single(t => t.Title == "Blijven").Missing);
        Assert.False(db.Bron(bronId)!.Available);
    }

    [Fact]
    public async Task Scan_neemt_elke_submap_mee_en_telt_de_database()
    {
        var wortel = Path.Combine(_map, "schijf");
        var diep = Path.Combine(wortel, "Artiest", "Album", "cd2");
        Directory.CreateDirectory(diep);
        Directory.CreateDirectory(Path.Combine(wortel, "Artiest", "Leeg"));
        var top = Path.Combine(wortel, "top.wav");
        var mid = Path.Combine(wortel, "Artiest", "mid.wav");
        var onder = Path.Combine(diep, "onder.wav");
        Wav.Schrijf(top);
        Wav.Schrijf(mid);
        Wav.Schrijf(onder);
        Wav.Tag(top, "Top", "Ada", "Eerste", "Jazz", 2020, 1);
        Wav.Tag(mid, "Midden", "Ada", "Tweede", "Jazz", 2021, 1);
        Wav.Tag(onder, "Onder", "Ben", "Derde", "Pop", 2022, 1);

        using var db = new LibraryDatabase(Path.Combine(_map, "diep.db"));
        var bronId = db.VoegBron(Paden.Sleutel(wortel), "schijf");
        var voortgang = new SyncVoortgang();
        var resultaat = await new LibraryScanner(db).ScanAsync(bronId, voortgang, CancellationToken.None);

        Assert.Equal(3, resultaat.Gevonden);
        Assert.Equal(3, db.AlleTracks().Count);
        Assert.Contains(db.AlleTracks(), t => t.Title == "Onder" && t.FolderPath.Contains("cd2", StringComparison.Ordinal));
        Assert.Contains(ScanFase.Zoeken, voortgang.Fases);
        Assert.Contains(ScanFase.Opslaan, voortgang.Fases);
        var totalen = db.Totalen();
        Assert.Equal(3, totalen.Nummers);
        Assert.Equal(3, totalen.Albums);
        Assert.Equal(2, totalen.Artiesten);
        Assert.True(totalen.Records > totalen.Nummers);
        var bron = db.Bron(bronId)!;
        Assert.False(string.IsNullOrWhiteSpace(bron.DiskName));
        Assert.False(string.IsNullOrWhiteSpace(bron.DiskRoot));
    }

    [Fact]
    public void Bron_onthoudt_de_schijf_uit_het_pad()
    {
        using var db = new LibraryDatabase(Path.Combine(_map, "schijf.db"));
        var id = db.VoegBron("/media/henk/Seagate Backup/Jazz", "Jazz");
        var bron = db.Bron(id)!;
        Assert.Equal("Seagate Backup", bron.DiskName);
        Assert.Equal("/media/henk/Seagate Backup", bron.DiskRoot);
    }

    [Fact]
    public async Task Afspeellijst_houdt_volgorde_en_bron_verdwijnt_zonder_bestanden()
    {
        var muziek = Path.Combine(_map, "lijst");
        Directory.CreateDirectory(muziek);
        var een = Path.Combine(muziek, "een.wav");
        var twee = Path.Combine(muziek, "twee.wav");
        Wav.Schrijf(een);
        Wav.Schrijf(twee);
        Wav.Tag(een, "Een", "Ben", "Album", "Pop", 2021, 1);
        Wav.Tag(twee, "Twee", "Ben", "Album", "Pop", 2021, 2);

        using var db = new LibraryDatabase(Path.Combine(_map, "lijst.db"));
        var bronId = db.VoegBron(Paden.Sleutel(muziek), "lijst");
        Assert.Equal(2, (await new LibraryScanner(db).ScanAsync(bronId, null, CancellationToken.None)).Gevonden);
        var ids = db.AlleTracks().OrderBy(t => t.TrackNumber).Select(t => t.Id).ToList();

        var lijst = db.MaakAfspeellijst("Avond");
        db.VoegAanAfspeellijst(lijst, ids);
        db.VoegAanAfspeellijst(lijst, ids);
        Assert.Equal(ids, db.AfspeellijstIds(lijst));
        db.VerplaatsInAfspeellijst(lijst, ids[0], 1);
        Assert.Equal([ids[1], ids[0]], db.AfspeellijstIds(lijst));
        db.HaalUitAfspeellijst(lijst, [ids[1]]);
        Assert.Equal([ids[0]], db.AfspeellijstIds(lijst));

        var voorkeuren = new Voorkeuren { Thema = "donker", TekstProcent = 130, Volume = 40, Herhalen = "alles", Willekeurig = true };
        voorkeuren.SlaOp(db);
        var terug = Voorkeuren.Laad(db);
        Assert.Equal("donker", terug.Thema);
        Assert.Equal(130, terug.TekstProcent);
        Assert.Equal(40, terug.Volume);
        Assert.True(terug.GelijkVolume);
        voorkeuren.GelijkVolume = false;
        voorkeuren.SlaOp(db);
        Assert.False(Voorkeuren.Laad(db).GelijkVolume);
        Assert.True(terug.Willekeurig);
        Assert.Equal("alles", terug.Herhalen);

        db.VerwijderBron(bronId);
        Assert.Empty(db.AlleTracks());
        Assert.Empty(db.AfspeellijstIds(lijst));
    }

    [Fact]
    public void Hoes_wordt_uit_het_bestand_gelezen()
    {
        var pad = Path.Combine(_map, "hoes.wav");
        Wav.Schrijf(pad);
        Wav.Tag(pad, "Met hoes", "Cees", "Hoezen", "Soul", 1999, 1, metHoes: true);
        var bytes = HoesLezer.Probeer(pad);
        Assert.NotNull(bytes);
        Assert.True(bytes!.Length > 32);
        File.Delete(pad);
        Assert.Null(HoesLezer.Probeer(pad));
    }

    [Fact]
    public async Task Hoezen_blijven_in_de_database_als_het_bestand_weg_is()
    {
        var map = Path.Combine(_map, "hoezen");
        Directory.CreateDirectory(map);
        var een = Path.Combine(map, "een.wav");
        var twee = Path.Combine(map, "twee.wav");
        Wav.Schrijf(een);
        Wav.Schrijf(twee);
        Wav.Tag(een, "Een", "Cees", "Plaat", "Soul", 1999, 1, metHoes: true);
        Wav.Tag(twee, "Twee", "Cees", "Plaat", "Soul", 1999, 2, metHoes: true);

        var dbPad = Path.Combine(_map, "hoezen.db");
        byte[] bytes;
        long coverId;
        using (var db = new LibraryDatabase(dbPad))
        {
            var bron = db.VoegBron(Paden.Sleutel(map), "hoezen");
            await new LibraryScanner(db).ScanAsync(bron, null, CancellationToken.None);
            var tracks = db.AlleTracks().OrderBy(t => t.TrackNumber).ToList();
            Assert.Equal(2, tracks.Count);
            Assert.True(tracks[0].CoverId > 0);
            Assert.Equal(tracks[0].CoverId, tracks[1].CoverId);
            coverId = tracks[0].CoverId;
            bytes = db.LeesHoes(coverId)!;
            Assert.True(bytes.Length > 32);
        }

        File.Delete(een);
        File.Delete(twee);
        using (var db = new LibraryDatabase(dbPad))
        {
            var track = Assert.Single(db.AlleTracks(), t => t.Title == "Een");
            Assert.Equal(coverId, track.CoverId);
            Assert.Equal(bytes, db.LeesHoes(track.CoverId));
        }

        await using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPad}"))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tracks SET cover_id = NULL";
            await cmd.ExecuteNonQueryAsync();
        }

        Wav.Schrijf(een);
        Wav.Tag(een, "Een", "Cees", "Plaat", "Soul", 1999, 1, metHoes: true);
        using (var db = new LibraryDatabase(dbPad))
        {
            Assert.True(db.HerstelHoezen() >= 1);
            var track = Assert.Single(db.AlleTracks(), t => t.Title == "Een");
            Assert.True(track.CoverId > 0);
            Assert.Equal(bytes, db.LeesHoes(track.CoverId));
            Assert.Equal(0, Assert.Single(db.AlleTracks(), t => t.Title == "Twee").CoverId);
        }
    }

    [Fact]
    public async Task Aangepaste_gegevens_overleven_een_nieuwe_scan()
    {
        var map = Path.Combine(_map, "bewerk");
        Directory.CreateDirectory(map);
        var pad = Path.Combine(map, "een.wav");
        Wav.Schrijf(pad);
        Wav.Tag(pad, "Oud", "Ada", "Plaat", "Jazz", 2020, 1);

        using var db = new LibraryDatabase(Path.Combine(_map, "bewerk.db"));
        var bron = db.VoegBron(Paden.Sleutel(map), "bewerk");
        await new LibraryScanner(db).ScanAsync(bron, null, CancellationToken.None);
        var id = Assert.Single(db.AlleTracks()).Id;

        var gegevens = db.ZetGegevens(id, "Nieuw", "Zoë", "Andere", "Bach");
        Assert.NotNull(gegevens);
        Assert.Equal("Zoë", gegevens!.AlbumArtiest);
        var leeg = db.ZetGegevens(id, "  ", "", "", "");
        Assert.Equal("Nieuw", leeg!.Titel);
        Assert.Equal(Onbekend.Artiest, leeg.Artiest);
        Assert.Equal(Onbekend.Album, leeg.Album);

        db.ZetGegevens(id, "Nieuw", "Zoë", "Andere", "Bach");
        Wav.Tag(pad, "UitBestand", "Ada", "Plaat", "Soul", 2021, 3);
        await new LibraryScanner(db).ScanAsync(bron, null, CancellationToken.None);
        var track = Assert.Single(db.AlleTracks());
        Assert.Equal("Nieuw", track.Title);
        Assert.Equal("Zoë", track.Artist);
        Assert.Equal("Zoë", track.AlbumArtist);
        Assert.Equal("Andere", track.Album);
        Assert.Equal("Bach", track.Composer);
        Assert.Equal("Soul", track.Genre);
        Assert.Equal(2021, track.Year);
    }
}

sealed class SyncVoortgang : IProgress<ScanProgress>
{
    public List<ScanFase> Fases { get; } = [];
    public void Report(ScanProgress value) => Fases.Add(value.Fase);
}

static class Wav
{
    public static void Schrijf(string pad, int seconden = 1)
    {
        const int sampleRate = 8000;
        var samples = sampleRate * seconden;
        using var stroom = File.Create(pad);
        using var schrijver = new BinaryWriter(stroom);
        var dataLengte = samples * 2;
        schrijver.Write("RIFF"u8);
        schrijver.Write(36 + dataLengte);
        schrijver.Write("WAVE"u8);
        schrijver.Write("fmt "u8);
        schrijver.Write(16);
        schrijver.Write((short)1);
        schrijver.Write((short)1);
        schrijver.Write(sampleRate);
        schrijver.Write(sampleRate * 2);
        schrijver.Write((short)2);
        schrijver.Write((short)16);
        schrijver.Write("data"u8);
        schrijver.Write(dataLengte);
        for (var i = 0; i < samples; i++)
            schrijver.Write((short)(i % 40 == 0 ? 6000 : 0));
    }

    public static void Tag(string pad, string titel, string artiest, string album, string genre, uint jaar, uint nummer, bool metHoes = false)
    {
        using var bestand = TagLib.File.Create(pad);
        bestand.Tag.Title = titel;
        bestand.Tag.Performers = [artiest];
        bestand.Tag.AlbumArtists = [artiest];
        bestand.Tag.Album = album;
        bestand.Tag.Genres = [genre];
        bestand.Tag.Year = jaar;
        bestand.Tag.Track = nummer;
        if (metHoes)
        {
            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
            bestand.Tag.Pictures =
            [
                new TagLib.Picture(new TagLib.ByteVector(png))
                {
                    Type = TagLib.PictureType.FrontCover,
                    MimeType = "image/png",
                    Description = "hoes"
                }
            ];
        }

        bestand.Save();
    }
}
