using PowerDB.Core;

namespace PowerDB.Tests;

public class NlTests
{
    [Fact]
    public void Duur_korter_dan_een_uur_zonder_voorloop()
    {
        Assert.Equal("3:05", Nl.Duur(185_000));
        Assert.Equal("0:07", Nl.Duur(7_000));
        Assert.Equal("1:02:03", Nl.Duur(3_723_000));
    }

    [Fact]
    public void Vouw_haalt_accenten_weg_en_maakt_klein()
    {
        Assert.Equal("cafe", Nl.Vouw("Café"));
        Assert.Equal("zoe", Nl.Vouw("Zoë"));
    }

    [Fact]
    public void Zoeker_eist_alle_woorden()
    {
        Assert.True(Zoeker.Past("zoe jazz", "Zoë", "Blue", "Jazz"));
        Assert.False(Zoeker.Past("zoe rock", "Zoë", "Jazz"));
        Assert.True(Zoeker.Past("  ", "iets"));
    }
}

public class PadenTests
{
    [Fact]
    public void Overlapt_herkent_ouder_en_niet_een_naam_die_begint_met_dezelfde_letters()
    {
        var wortel = Path.Combine(Path.GetTempPath(), "powerdb-overlap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(wortel, "muziek", "jazz"));
        Directory.CreateDirectory(Path.Combine(wortel, "muziek2"));
        var muziek = Path.Combine(wortel, "muziek");
        var jazz = Path.Combine(wortel, "muziek", "jazz");
        var muziek2 = Path.Combine(wortel, "muziek2");

        Assert.True(Paden.Overlapt(muziek, jazz));
        Assert.True(Paden.Overlapt(jazz, muziek));
        Assert.True(Paden.Overlapt(muziek, muziek));
        Assert.False(Paden.Overlapt(muziek, muziek2));
    }

    [Fact]
    public void MapAanwezig_onderscheidt_wel_en_niet()
    {
        var map = Directory.CreateTempSubdirectory("powerdb-pad");
        Assert.True(Paden.MapAanwezig(map.FullName, 2000));
        map.Delete(true);
        Assert.False(Paden.MapAanwezig(map.FullName, 2000));
    }
}

public class SchijfTests
{
    [Fact]
    public void Uit_pad_noemt_windows_schijf_unc_en_linux_volumes()
    {
        var win = Schijven.UitPad(@"D:\Muziek\Jazz\a.mp3");
        Assert.Equal("D:", win!.Value.Naam);
        Assert.Equal(@"D:\", win.Value.Wortel);

        var unc = Schijven.UitPad(@"\\nas\muziek\jazz\a.flac");
        Assert.Equal(@"\\nas\muziek", unc!.Value.Naam);
        Assert.Equal(@"\\nas\muziek", unc.Value.Wortel);

        var media = Schijven.UitPad("/media/henk/Seagate Backup/Jazz/a.flac");
        Assert.Equal("Seagate Backup", media!.Value.Naam);
        Assert.Equal("/media/henk/Seagate Backup", media.Value.Wortel);

        var volumes = Schijven.UitPad("/Volumes/Muziek/a.mp3");
        Assert.Equal("Muziek", volumes!.Value.Naam);
        Assert.Equal("/Volumes/Muziek", volumes.Value.Wortel);

        var mnt = Schijven.UitPad("/mnt/NAS/map/a.mp3");
        Assert.Equal("NAS", mnt!.Value.Naam);

        var run = Schijven.UitPad("/run/media/henk/Elements/a.mp3");
        Assert.Equal("Elements", run!.Value.Naam);
        Assert.Equal("/run/media/henk/Elements", run.Value.Wortel);
    }

    [Fact]
    public void Melding_noemt_de_ontbrekende_schijf()
    {
        var tekst = Schijven.Ontbreekt("Blue in Green", "Seagate Backup", "/media/henk/Seagate Backup");
        Assert.Contains("Seagate Backup", tekst, StringComparison.Ordinal);
        Assert.Contains("/media/henk/Seagate Backup", tekst, StringComparison.Ordinal);
        Assert.Contains("Blue in Green", tekst, StringComparison.Ordinal);
        Assert.Contains("niet aangesloten", tekst, StringComparison.Ordinal);
    }
}

public class BronnenTests
{
    [Fact]
    public void Weigert_lege_invoer_en_overlap_en_gebruikt_de_map_van_een_bestand()
    {
        var map = Directory.CreateTempSubdirectory("powerdb-bron");
        var bestand = Path.Combine(map.FullName, "lied.mp3");
        File.WriteAllBytes(bestand, [1, 2, 3]);

        var leeg = Bronnen.ValideerNieuw("   ", []);
        Assert.False(leeg.Ok);

        var vanBestand = Bronnen.ValideerNieuw(bestand, [], isBestand: true);
        Assert.True(vanBestand.Ok);
        Assert.Equal(Paden.Sleutel(map.FullName), vanBestand.Pad);

        var kind = Path.Combine(map.FullName, "extra");
        Directory.CreateDirectory(kind);
        var overlap = Bronnen.ValideerNieuw(kind, [vanBestand.Pad]);
        Assert.False(overlap.Ok);
        Assert.Contains("overlapt", overlap.Fout, StringComparison.OrdinalIgnoreCase);
    }
}

public class OntbrekendTests
{
    [Fact]
    public void Beoordeelt_gezien_verdwenen_en_onleesbare_mappen()
    {
        var wortel = "/powerdb/muziek";
        var gezien = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/powerdb/muziek/a.mp3" };
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/powerdb/muziek", "/powerdb/muziek/rock" };
        var kinderen = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["/powerdb/muziek"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "/powerdb/muziek/rock",
                "/powerdb/muziek/dicht"
            },
            ["/powerdb/muziek/rock"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        };

        Assert.Equal(Ontbrekend.Oordeel.Aanwezig, Ontbrekend.Beoordeel(wortel, "/powerdb/muziek/a.mp3", gezien, listed, kinderen));
        Assert.Equal(Ontbrekend.Oordeel.Ontbreekt, Ontbrekend.Beoordeel(wortel, "/powerdb/muziek/rock/weg.mp3", gezien, listed, kinderen));
        Assert.Equal(Ontbrekend.Oordeel.Ontbreekt, Ontbrekend.Beoordeel(wortel, "/powerdb/muziek/verdwenen/x.mp3", gezien, listed, kinderen));
        Assert.Equal(Ontbrekend.Oordeel.Onbekend, Ontbrekend.Beoordeel(wortel, "/powerdb/muziek/dicht/x.mp3", gezien, listed, kinderen));
        Assert.Equal(
            Ontbrekend.Oordeel.Onbekend,
            Ontbrekend.Beoordeel(wortel, "/powerdb/muziek/a.wav", gezien, new HashSet<string>(StringComparer.OrdinalIgnoreCase), kinderen));
    }
}

public class DuplicateFinderTests
{
    [Fact]
    public void Groepeert_zelfde_artiest_en_titel_en_slaat_loze_titels_over()
    {
        var nummers = new[]
        {
            ("Ada", "Lied"),
            ("ada", "Lied"),
            ("Ada", "Anders"),
            (Onbekend.Artiest, "Track"),
            (Onbekend.Artiest, "Track"),
            ("Zoë", "Café")
        };

        var groepen = DuplicateFinder.Find(nummers, n => n.Item1, n => n.Item2);
        Assert.Single(groepen);
        Assert.Equal(2, groepen[0].Items.Count);
        Assert.Equal("Lied", groepen[0].Titel);
    }
}

public class PlayQueueTests
{
    [Fact]
    public void Volgende_vorige_en_herhalen_volgen_de_wachtrij()
    {
        var wachtrij = new PlayQueue();
        wachtrij.Play([10, 20, 30], 1);
        Assert.Equal(20, wachtrij.Current);

        Assert.Equal(30, wachtrij.Advance(fromUser: true));
        Assert.Null(wachtrij.Advance(fromUser: true));

        wachtrij.Repeat = RepeatMode.All;
        Assert.Equal(10, wachtrij.Advance(fromUser: true));

        wachtrij.Repeat = RepeatMode.One;
        Assert.Equal(10, wachtrij.Advance(fromUser: false));
        Assert.Equal(20, wachtrij.Advance(fromUser: true));
    }

    [Fact]
    public void Invoegen_en_verwijderen_houdt_het_huidige_nummer_vast()
    {
        var wachtrij = new PlayQueue();
        wachtrij.Play([1, 2, 3], 1);
        wachtrij.EnqueueNext([9]);
        Assert.Equal([1, 2, 9, 3], wachtrij.Ids);
        Assert.Equal(2, wachtrij.Current);

        Assert.Equal(2, wachtrij.RemoveAt(0));
        Assert.Equal(2, wachtrij.Current);

        var nieuw = wachtrij.RemoveAt(wachtrij.Index);
        Assert.Equal(9, nieuw);
    }

    [Fact]
    public void Willekeurig_zet_het_huidige_nummer_vooraan()
    {
        var wachtrij = new PlayQueue();
        wachtrij.Play([1, 2, 3, 4, 5], 2);
        wachtrij.SetShuffle(true);
        Assert.Equal(3, wachtrij.Current);
        Assert.Equal(0, wachtrij.Index);
        Assert.Equal(5, wachtrij.Count);
        Assert.Contains(3L, wachtrij.Ids);
    }
}

public class ToonregelingTests
{
    [Fact]
    public void Json_rondrit_klemt_waarden()
    {
        var toon = new Toonregeling { Preset = "Rock", Preamp = 40, Banden = [1, 2, 3] };
        var terug = Toonregeling.UitJson(toon.NaarJson());
        Assert.Equal("Rock", terug.Preset);
        Assert.Equal(20, terug.Preamp);
        Assert.Equal(1, terug.Banden[0]);
        Assert.NotNull(Toonregeling.UitJson("kapot").Banden);
    }
}
