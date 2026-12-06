using System.IO.Compression;
using PowerDB.Core;

namespace PowerDB.Tests;

public class BijwerkTests : IDisposable
{
    readonly string _map = Directory.CreateTempSubdirectory("powerdb-bijwerk").FullName;

    public void Dispose() => Directory.Delete(_map, true);

    [Fact]
    public void Nieuwere_windows_release_wordt_herkend()
    {
        const string json = """
            {
              "tag_name": "v1.0.5",
              "assets": [
                {
                  "name": "PowerDB-1.0.5-win-x64.zip",
                  "browser_download_url": "https://github.com/roberthein/Power-DB/releases/download/v1.0.5/PowerDB-1.0.5-win-x64.zip"
                },
                {
                  "name": "broncode.zip",
                  "browser_download_url": "https://example.com/anders.zip"
                }
              ]
            }
            """;

        var aanbod = ReleaseLezer.Nieuwste(json, new Version(1, 0, 4));
        Assert.NotNull(aanbod);
        Assert.Equal("1.0.5", aanbod.Versie);
        Assert.Equal("PowerDB-1.0.5-win-x64.zip", aanbod.ZipNaam);
        Assert.Null(ReleaseLezer.Nieuwste(json, new Version(1, 0, 5, 0)));
        Assert.Null(ReleaseLezer.Nieuwste(json, new Version(1, 2, 0)));
    }

    [Fact]
    public void Uitpakken_slaat_de_database_over()
    {
        var zip = Path.Combine(_map, "update.zip");
        using (var archief = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Schrijf(archief, "PowerDB.exe", "exe");
            Schrijf(archief, "libvlc/win-x64/libvlc.dll", "dll");
            Schrijf(archief, "database.db", "sqlite");
            Schrijf(archief, "database.db-wal", "wal");
            Schrijf(archief, "database.db-shm", "shm");
            Schrijf(archief, "lib/bibliotheek.db", "oud");
            Schrijf(archief, "../buiten.txt", "nee");
        }

        var doel = Path.Combine(_map, "uit");
        BijwerkUitpakker.PakUit(zip, doel);

        Assert.Equal("exe", File.ReadAllText(Path.Combine(doel, "PowerDB.exe")));
        Assert.Equal("dll", File.ReadAllText(Path.Combine(doel, "libvlc", "win-x64", "libvlc.dll")));
        Assert.False(File.Exists(Path.Combine(doel, "database.db")));
        Assert.False(File.Exists(Path.Combine(doel, "database.db-wal")));
        Assert.False(File.Exists(Path.Combine(doel, "database.db-shm")));
        Assert.False(File.Exists(Path.Combine(doel, "lib", "bibliotheek.db")));
        Assert.False(File.Exists(Path.Combine(_map, "buiten.txt")));
    }

    [Fact]
    public void Programmamap_mag_de_database_niet_overlappen()
    {
        var data = Path.Combine(_map, "gegevens");
        var app = Path.Combine(_map, "Power DB");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(app);
        Assert.Null(BijwerkGrenzen.Weigering(app, data));
        Assert.NotNull(BijwerkGrenzen.Weigering(data, data));
        Assert.NotNull(BijwerkGrenzen.Weigering(Path.Combine(data, "app"), data));
        Assert.False(BijwerkGrenzen.Overlapt(Path.Combine(_map, "PowerDB"), Path.Combine(_map, "PowerDBExtra")));
    }

    static void Schrijf(ZipArchive archief, string naam, string tekst)
    {
        var entry = archief.CreateEntry(naam);
        using var schrijver = new StreamWriter(entry.Open());
        schrijver.Write(tekst);
    }
}
