using Microsoft.Data.Sqlite;
using PowerDB.Core;

namespace PowerDB.Tests;

public class VerhuisTests : IDisposable
{
    readonly string _map = Directory.CreateTempSubdirectory("powerdb-verhuis").FullName;

    public void Dispose() => Directory.Delete(_map, true);

    [Fact]
    public void Mapnaam_wordt_het_album_als_de_tag_leeg_is()
    {
        Assert.Equal("Zomer", AlbumNaam.Kies("", @"D:\Muziek\Zomer"));
        Assert.Equal("Zomer", AlbumNaam.Kies(Onbekend.Album, "/muziek/Zomer"));
        Assert.Equal("Plaat", AlbumNaam.Kies("Plaat", "/muziek/Zomer"));
        Assert.Equal(Onbekend.Album, AlbumNaam.Kies("", @"C:\"));
    }

    [Fact]
    public void Wav_duur_komt_uit_het_bestand()
    {
        var pad = Path.Combine(_map, "twee.wav");
        Wav.Schrijf(pad, 2);
        var ms = AudioDuur.Milliseconden(pad, new FileInfo(pad).Length, null);
        Assert.InRange(ms, 1900, 2100);
    }

    [Fact]
    public void Voorvoegsel_vervangt_alleen_het_begin()
    {
        Assert.Equal(
            "/Volumes/Muziek/A/b.mp3",
            PadVoorvoegsel.Vervang(@"D:\Muziek\A\b.mp3", @"D:\Muziek", "/Volumes/Muziek"));
        Assert.Null(PadVoorvoegsel.Vervang(@"D:\MuziekExtra\a.mp3", @"D:\Muziek", "/Volumes/Muziek"));
        Assert.Equal("/Volumes/Muziek", PadVoorvoegsel.Vervang(@"D:\Muziek\", @"D:\Muziek", "/Volumes/Muziek"));
    }

    [Fact]
    public async Task Kopie_en_voorvoegsel_verhuizen_de_database()
    {
        var bronMap = Path.Combine(_map, "bron", "Ada");
        Directory.CreateDirectory(bronMap);
        var bestand = Path.Combine(bronMap, "een.wav");
        Wav.Schrijf(bestand, 2);

        var dbPad = Path.Combine(_map, "verhuis.db");
        var oud = Paden.Sleutel(Path.Combine(_map, "bron"));
        var nieuw = Paden.Sleutel(Path.Combine(_map, "elders"));
        using (var db = new LibraryDatabase(dbPad))
        {
            var bronId = db.VoegBron(oud, "bron");
            await new LibraryScanner(db).ScanAsync(bronId, null, CancellationToken.None);
            var track = Assert.Single(db.AlleTracks());
            Assert.Equal("Ada", track.Album);
            Assert.InRange(track.DurationMs, 1500, 2500);

            var kopie = Path.Combine(_map, "PowerDB-kopie.db");
            db.KopieerNaar(kopie);
            Assert.Equal([oud], LibraryDatabase.BronPaden(kopie));
            using (var gelezen = new LibraryDatabase(kopie))
            {
                gelezen.VervangVoorvoegsel(oud, nieuw);
                var na = Assert.Single(gelezen.AlleTracks());
                Assert.StartsWith(nieuw, na.FilePath);
                Assert.Equal(nieuw, Assert.Single(gelezen.Bronnen()).Path);
            }

            db.VervangBestand(kopie);
            Assert.StartsWith(nieuw, Assert.Single(db.AlleTracks()).FilePath);
        }
    }

    [Fact]
    public async Task Onbekend_album_en_nulduur_worden_hersteld()
    {
        var map = Path.Combine(_map, "Zomer");
        Directory.CreateDirectory(map);
        var wav = Path.Combine(map, "los.wav");
        Wav.Schrijf(wav, 2);
        var gelezen = MetadataReader.Lees(wav);
        Assert.Equal("Zomer", gelezen.Draft.Album);
        Assert.InRange(gelezen.Draft.DurationMs, 1500, 2500);

        var dbPad = Path.Combine(_map, "herstel.db");
        long id;
        using (var db = new LibraryDatabase(dbPad))
        {
            var bron = db.VoegBron(Paden.Sleutel(map), "Zomer");
            await new LibraryScanner(db).ScanAsync(bron, null, CancellationToken.None);
            id = Assert.Single(db.AlleTracks()).Id;
        }

        await using (var conn = new SqliteConnection($"Data Source={dbPad}"))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE tracks SET album = 'Onbekend album', duration_ms = 0 WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }

        using (var db = new LibraryDatabase(dbPad))
        {
            db.HerstelOnbekendeAlbums();
            db.HerstelDuur();
            var track = Assert.Single(db.AlleTracks());
            Assert.Equal("Zomer", track.Album);
            Assert.InRange(track.DurationMs, 1500, 2500);
        }
    }

    [Fact]
    public void Kolommen_en_sortering_blijven_in_de_database()
    {
        using var db = new LibraryDatabase(Path.Combine(_map, "tabel.db"));
        var tabel = new TabelOpslag(db);
        tabel.ZetKolom("titel", 240, false);
        tabel.ZetKolommen([("locatie", 220, true, 0), ("titel", 240, false, 3)]);
        tabel.ZetSorteer("nummers", "album", true);

        var opnieuw = new TabelOpslag(db);
        var kolom = Assert.Single(opnieuw.Kolommen, k => k.Tag == "titel");
        Assert.False(kolom.Zichtbaar);
        Assert.Equal(240, kolom.Breedte);
        Assert.Equal(3, kolom.Volgorde);
        var bestandsnaam = Assert.Single(opnieuw.Kolommen, k => k.Tag == "locatie");
        Assert.Equal(0, bestandsnaam.Volgorde);
        Assert.True(bestandsnaam.Zichtbaar);
        var (sorteer, af) = opnieuw.SorteerVan("nummers", "standaard", false);
        Assert.Equal("album", sorteer);
        Assert.True(af);
    }
}
