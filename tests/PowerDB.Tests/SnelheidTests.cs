using System.Diagnostics;
using Microsoft.Data.Sqlite;
using PowerDB.Core;

namespace PowerDB.Tests;

public class SnelheidTests : IDisposable
{
    readonly string _map = Directory.CreateTempSubdirectory("powerdb-snel").FullName;

    public void Dispose() => Directory.Delete(_map, true);

    [Fact]
    public void Zoeken_negeert_accenten_en_eist_elk_woord()
    {
        using var db = Open("zoek.db");
        var bron = db.VoegBron("/muziek", "Plank");
        db.UpsertVeel(bron, [
            Concept("a.wav", "Blauw", "Zoë", "Nacht", "Jazz", "Bach"),
            Concept("b.wav", "Rood", "Ada", "Dag", "Pop", "")
        ], CancellationToken.None, null);

        var zoe = db.ZoekNummers("zoe", "standaard", false);
        Assert.Equal(1, zoe.Totaal);
        var gezocht = db.TotalenVoorZoek("zoe");
        Assert.Equal(1, gezocht.Nummers);
        Assert.Equal(1, gezocht.Artiesten);
        Assert.Equal(1, gezocht.Albums);
        Assert.Equal(2, db.TotalenVoorZoek("   ").Nummers);
        Assert.Equal(0, db.TotalenVoorZoek("...").Nummers);
        Assert.Equal("Blauw", db.LeesEen(zoe.Ids[0])!.Title);

        var beide = db.ZoekNummers("zoe nacht", "standaard", false);
        Assert.Equal(1, beide.Totaal);
        Assert.Empty(db.ZoekNummers("zoe dag", "standaard", false).Ids);
        Assert.Empty(db.ZoekNummers("...", "standaard", false).Ids);

        db.ZetGegevens(zoe.Ids[0], "Hemel", "Zoë", "Nacht", "Bach");
        Assert.Equal(1, db.ZoekNummers("hemel", "standaard", false).Totaal);
        Assert.Empty(db.ZoekNummers("blauw", "standaard", false).Ids);

        db.ZetOntbreekt([(zoe.Ids[0], true)]);
        Assert.Equal(1, db.VerwijderOntbrekend());
        Assert.Empty(db.ZoekNummers("hemel", "standaard", false).Ids);
    }

    [Fact]
    public void Albums_komen_uit_een_telling_niet_uit_alle_rijen()
    {
        using var db = Open("albums.db");
        var bron = db.VoegBron("/muziek", "Plank");
        db.UpsertVeel(bron, [
            Concept("a.wav", "Een", "Ada", "Zomer", "Jazz", ""),
            Concept("b.wav", "Twee", "Ada", "Zomer", "Jazz", ""),
            Concept("c.wav", "Drie", "Ben", "Winter", "Pop", "")
        ], CancellationToken.None, null);

        var albums = db.ZoekAlbums(null);
        Assert.Equal(2, albums.Totaal);
        Assert.Contains(albums.Groepen, g => g.Titel == "Zomer" && g.Aantal == 2);

        var gezocht = db.ZoekAlbums("zomer");
        var groep = Assert.Single(gezocht.Groepen);
        Assert.Equal(2, groep.Aantal);
        var ids = db.IdsVan(groep.Soort, groep.Sleutel, groep.Sleutel2, groep.BronId, "zomer", true, "nummer", false);
        Assert.Equal(2, ids.Length);

        var artiest = Assert.Single(db.ZoekArtiesten("ada").Groepen);
        Assert.Equal(1, artiest.Extra);
        Assert.Equal(2, db.IdsVan("artiest", artiest.Sleutel, "", 0, "ada", false, "standaard", false).Length);

        db.UpsertVeel(bron, [Concept("d.wav", "Een", "Ada", "Zomer", "Jazz", "")], CancellationToken.None, null);
        var duplicaat = Assert.Single(db.ZoekDuplicaten(null).Groepen);
        Assert.Equal("Een", duplicaat.Titel);
        Assert.Equal(2, duplicaat.Aantal);
        Assert.Empty(db.ZoekDuplicaten("winter").Groepen);

        var lijst = db.MaakAfspeellijst("Avond");
        db.VoegAanAfspeellijst(lijst, db.ZoekNummers("een", "standaard", false).Ids);
        Assert.Contains(lijst, db.AfspeellijstenMet("ada"));
        Assert.Empty(db.AfspeellijstenMet("winter"));
        Assert.NotEmpty(db.AfspeellijstIdsVoor(lijst, "een", false));
    }

    [Fact]
    public void Venster_leest_een_stuk_en_houdt_de_standaardvolgorde()
    {
        using var db = Open("venster.db");
        var bron = db.VoegBron("/muziek", "Plank");
        db.UpsertVeel(bron, [
            Concept("a.wav", "Zee", "Ben", "Album", "Jazz", ""),
            Concept("b.wav", "Aap", "Ada", "Album", "Jazz", ""),
            Concept("c.wav", "Maan", "Ada", "Album", "Jazz", "")
        ], CancellationToken.None, null);

        var alles = db.ZoekNummers(null, "standaard", false);
        Assert.Equal(["Aap", "Maan", "Zee"], alles.Ids.Select(id => db.LeesEen(id)!.Title).ToArray());
        Assert.Equal("Maan", Assert.Single(db.LeesRijen(null, "standaard", false, 1, 1)).Title);
        Assert.Equal(2, db.Positie(alles.Ids[2], null, "standaard", false));

        var leeg = db.TelNummers(null);
        Assert.True(leeg.Volledig);
        Assert.Equal(3, leeg.Nummers);
        Assert.Equal(2, leeg.Artiesten);
        var smal = db.TelNummers("ada");
        Assert.False(smal.Volledig);
        Assert.True(smal.Smal);
        Assert.Equal(2, smal.Nummers);
        Assert.Equal(2, db.ZoekAlbums(null).Totaal);
    }

    [Fact]
    public void Bestaande_database_krijgt_een_zoekindex()
    {
        var pad = Path.Combine(_map, "oud.db");
        long id;
        using (var db = new LibraryDatabase(pad))
        {
            var bron = db.VoegBron("/muziek", "Plank");
            db.UpsertVeel(bron, [Concept("a.wav", "Café", "Zoë", "Nacht", "Jazz", "")], CancellationToken.None, null);
            id = db.AlleTracks().Single().Id;
        }

        using (var conn = new SqliteConnection($"Data Source={pad};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM tracks_fts; PRAGMA user_version = 4;";
            cmd.ExecuteNonQuery();
        }

        using var opnieuw = new LibraryDatabase(pad);
        var gevonden = opnieuw.ZoekNummers("cafe", "standaard", false);
        Assert.Equal([id], gevonden.Ids);
        Assert.True(opnieuw.ZoekindexKlaar);
    }

    [Fact]
    public void Duizenden_nummers_blijven_snel_zoekbaar()
    {
        using var db = Open("veel.db");
        var bron = db.VoegBron("/muziek", "Plank");
        var concepten = new List<TrackDraft>(2500);
        for (var i = 0; i < 2500; i++)
            concepten.Add(Concept($"n{i}.wav", $"Titel {i}", i % 2 == 0 ? "Ada" : "Ben", $"Album {i % 40}", "Jazz", ""));
        concepten.Add(Concept("bijzonder.wav", "Zeer bijzonder", "Zoë", "Nacht", "Soul", "Bach"));
        db.UpsertVeel(bron, concepten, CancellationToken.None, null);

        var klok = Stopwatch.StartNew();
        var alles = db.ZoekNummers(null, "standaard", false);
        klok.Stop();
        Assert.Equal(2501, alles.Totaal);
        Assert.True(klok.ElapsedMilliseconds < 1500, $"lijst duurde {klok.ElapsedMilliseconds} ms");

        klok.Restart();
        var gezocht = db.ZoekNummers("bijzonder zoe", "standaard", false);
        klok.Stop();
        Assert.Equal(1, gezocht.Totaal);
        Assert.False(gezocht.Afgekapt);
        Assert.True(klok.ElapsedMilliseconds < 400, $"zoeken duurde {klok.ElapsedMilliseconds} ms");

        klok.Restart();
        var albums = db.ZoekAlbums("nacht");
        klok.Stop();
        Assert.Contains(albums.Groepen, g => g.Titel == "Nacht");
        Assert.True(klok.ElapsedMilliseconds < 400, $"albums duurde {klok.ElapsedMilliseconds} ms");
    }

    LibraryDatabase Open(string naam) => new(Path.Combine(_map, naam));

    static TrackDraft Concept(string naam, string titel, string artiest, string album, string genre, string componist) => new()
    {
        FilePath = "/muziek/" + naam,
        FolderPath = "/muziek",
        FileName = naam,
        FileSize = 1000,
        ModifiedUtc = "2026-12-06T00:00:00.0000000Z",
        Format = "wav",
        DurationMs = 1000,
        Title = titel,
        Artist = artiest,
        AlbumArtist = artiest,
        Album = album,
        Genre = genre,
        Composer = componist
    };
}
