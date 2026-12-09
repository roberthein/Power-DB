using System.Text.Json;

namespace PowerDB.Core;

public sealed class KolomStand
{
    public string Tag { get; set; } = "";
    public double Breedte { get; set; }
    public bool Zichtbaar { get; set; } = true;
    public int? Volgorde { get; set; }
}

public sealed class SorteerStand
{
    public string Scherm { get; set; } = "";
    public string Kolom { get; set; } = "standaard";
    public bool Af { get; set; }
}

public sealed class TabelGeheugen
{
    public List<KolomStand> Kolommen { get; set; } = [];
    public List<SorteerStand> Sorteer { get; set; } = [];
}

public sealed class TabelOpslag
{
    readonly LibraryDatabase _db;
    readonly TabelGeheugen _geheugen;

    public TabelOpslag(LibraryDatabase db)
    {
        _db = db;
        _geheugen = Lees();
    }

    public IReadOnlyList<KolomStand> Kolommen => _geheugen.Kolommen;

    public void ZetKolom(string tag, double breedte, bool zichtbaar)
    {
        SchrijfKolom(tag, breedte, zichtbaar);
        Bewaar();
    }

    public void ZetKolommen(IEnumerable<(string Tag, double Breedte, bool Zichtbaar, int Volgorde)> kolommen)
    {
        foreach (var (tag, breedte, zichtbaar, volgorde) in kolommen)
            SchrijfKolom(tag, breedte, zichtbaar, volgorde);
        Bewaar();
    }

    public (string Kolom, bool Af) SorteerVan(string scherm, string standaard, bool af)
    {
        var gevonden = _geheugen.Sorteer.FirstOrDefault(s => s.Scherm == scherm);
        return gevonden is null ? (standaard, af) : (gevonden.Kolom, gevonden.Af);
    }

    public void ZetSorteer(string scherm, string kolom, bool af)
    {
        var gevonden = _geheugen.Sorteer.FirstOrDefault(s => s.Scherm == scherm);
        if (gevonden is null)
            _geheugen.Sorteer.Add(new SorteerStand { Scherm = scherm, Kolom = kolom, Af = af });
        else
        {
            gevonden.Kolom = kolom;
            gevonden.Af = af;
        }

        Bewaar();
    }

    void SchrijfKolom(string tag, double breedte, bool zichtbaar, int? volgorde = null)
    {
        var bestaand = _geheugen.Kolommen.FirstOrDefault(k => k.Tag == tag);
        if (bestaand is null)
        {
            _geheugen.Kolommen.Add(new KolomStand
            {
                Tag = tag,
                Breedte = breedte,
                Zichtbaar = zichtbaar,
                Volgorde = volgorde
            });
            return;
        }

        bestaand.Breedte = breedte;
        bestaand.Zichtbaar = zichtbaar;
        if (volgorde is not null)
            bestaand.Volgorde = volgorde;
    }

    public event Action? Gewijzigd;

    void Bewaar()
    {
        _db.SchrijfInstelling("tabel", JsonSerializer.Serialize(_geheugen));
        Gewijzigd?.Invoke();
    }

    TabelGeheugen Lees()
    {
        var tekst = _db.LeesInstelling("tabel");
        if (string.IsNullOrWhiteSpace(tekst))
            return new TabelGeheugen();
        try
        {
            return JsonSerializer.Deserialize<TabelGeheugen>(tekst) ?? new TabelGeheugen();
        }
        catch (JsonException)
        {
            return new TabelGeheugen();
        }
    }
}
