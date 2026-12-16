#if DEBUG
using PowerDB.Core;

namespace PowerDB.Services;

public static class DebugBibliotheek
{
    const string Merk = "debug-seed";

    public static void Zorg(LibraryDatabase db)
    {
        if (!OperatingSystem.IsLinux())
            return;
        if (db.LeesInstelling(Merk) == "1")
            return;

        var wortel = Path.Combine(AppPaden.GegevensMap(), "debug");
        Directory.CreateDirectory(wortel);
        var concepten = new List<TrackDraft>();
        foreach (var stuk in Stukken())
        {
            var map = Path.Combine(wortel, stuk.Artiest, stuk.Album);
            Directory.CreateDirectory(map);
            var bestand = Path.Combine(map, stuk.Bestand);
            SchrijfWav(bestand, stuk.Seconden);
            ZetTags(bestand, stuk);
            concepten.Add(MetadataReader.Lees(bestand).Draft);
        }

        var sleutel = Paden.Sleutel(wortel);
        var bestaand = db.Bronnen().FirstOrDefault(bron => bron.Path == sleutel);
        var bronId = bestaand?.Id ?? db.VoegBron(sleutel, "Debug");
        db.UpsertVeel(bronId, concepten, CancellationToken.None, null);
        db.ZetBeschikbaar(bronId, true);
        db.ZetLaatsteScan(bronId, DateTime.UtcNow);

        var ids = db.ZoekNummers(null, "standaard", false).Ids;
        if (ids.Length > 0)
            db.ZetBeoordeling(ids[0], 5);
        if (ids.Length > 2)
            db.ZetBeoordeling(ids[2], 4);
        if (ids.Length > 3)
        {
            var lijst = db.MaakAfspeellijst("Avond");
            db.VoegAanAfspeellijst(lijst, ids.Take(4).ToArray());
        }

        db.SchrijfInstelling(Merk, "1");
    }

    static void ZetTags(string pad, Stuk stuk)
    {
        using var bestand = TagLib.File.Create(pad);
        bestand.Tag.Title = stuk.Titel;
        bestand.Tag.Performers = [stuk.Artiest];
        bestand.Tag.AlbumArtists = [stuk.Artiest];
        bestand.Tag.Album = stuk.Album;
        bestand.Tag.Genres = [stuk.Genre];
        bestand.Tag.Year = stuk.Jaar;
        bestand.Tag.Track = stuk.Nummer;
        if (stuk.Componist.Length > 0)
            bestand.Tag.Composers = [stuk.Componist];
        bestand.Save();
    }

    static void SchrijfWav(string pad, int seconden)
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

    static IEnumerable<Stuk> Stukken()
    {
        yield return new("01 Aap.wav", "Aap", "Ada van Dijk", "Zomer", "Jazz", 1978, 1, 3, "Bach");
        yield return new("02 Maan.wav", "Maan", "Ada van Dijk", "Zomer", "Jazz", 1978, 2, 2, "Bach");
        yield return new("03 Zee.wav", "Zee", "Ada van Dijk", "Zomer", "Jazz", 1978, 3, 4, "");
        yield return new("01 Avondrood.wav", "Avondrood", "Ben de Wit", "Winterlicht", "Pop", 1984, 1, 3, "");
        yield return new("02 Stil water.wav", "Stil water", "Ben de Wit", "Winterlicht", "Pop", 1984, 2, 2, "");
        yield return new("01 Nacht.wav", "Nacht", "Zoë Bakker", "Nacht", "Soul", 1991, 1, 3, "");
        yield return new("02 Hemel.wav", "Hemel", "Zoë Bakker", "Nacht", "Soul", 1991, 2, 2, "");
        yield return new("01 Avondrood.wav", "Avondrood", "Ben de Wit", "Opnieuw", "Pop", 1999, 1, 2, "");
    }

    sealed record Stuk(
        string Bestand,
        string Titel,
        string Artiest,
        string Album,
        string Genre,
        uint Jaar,
        uint Nummer,
        int Seconden,
        string Componist);
}
#endif
