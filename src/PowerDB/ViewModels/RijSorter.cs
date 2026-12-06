using PowerDB.Core;

namespace PowerDB.ViewModels;

public static class RijSorter
{
    public static bool EerstHoog(string kolom) =>
        kolom is "beoordeling" or "afspeelbeurten" or "laatst" or "toegevoegd";

    public static List<TrackRij> Sorteer(IEnumerable<TrackRij> rijen, string kolom, bool aflopend)
    {
        var lijst = rijen.ToList();
        lijst.Sort((a, b) => Vergelijk(a, b, kolom, aflopend));
        return lijst;
    }

    static int Vergelijk(TrackRij a, TrackRij b, string kolom, bool af)
    {
        if (kolom is "jaar" or "laatst")
            return kolom == "jaar"
                ? NullInt(a.Jaar, b.Jaar, af)
                : NullDatum(a.LaatstAfgespeeld, b.LaatstAfgespeeld, af);

        var basis = kolom switch
        {
            "titel" => Tekst(a.Titel, b.Titel),
            "artiest" => Tekst(a.Artiest, b.Artiest),
            "album" => Tekst(a.Album, b.Album),
            "genre" => Tekst(a.Genre, b.Genre),
            "formaat" => Tekst(a.Formaat, b.Formaat),
            "status" => Tekst(a.StatusTekst, b.StatusTekst),
            "locatie" => Tekst(a.Pad, b.Pad),
            "duur" => a.DuurMs.CompareTo(b.DuurMs),
            "beoordeling" => a.Beoordeling.CompareTo(b.Beoordeling),
            "afspeelbeurten" => a.Afspeelbeurten.CompareTo(b.Afspeelbeurten),
            "nummer" => Cijfer(a.Schijf, b.Schijf, a.Nummer, b.Nummer, a.Titel, b.Titel),
            "componist" => Tekst(a.Composer, b.Composer),
            "cd" => (a.Schijf ?? 0).CompareTo(b.Schijf ?? 0),
            "toegevoegd" => a.Toegevoegd.CompareTo(b.Toegevoegd),
            _ => Standaard(a, b)
        };
        if (basis == 0 && kolom is not "nummer" and not "standaard")
            basis = Tekst(a.Titel, b.Titel);
        return af ? -basis : basis;
    }

    static int Standaard(TrackRij a, TrackRij b)
    {
        var c = Tekst(a.Artiest, b.Artiest);
        if (c != 0) return c;
        c = Tekst(a.Album, b.Album);
        if (c != 0) return c;
        return Cijfer(a.Schijf, b.Schijf, a.Nummer, b.Nummer, a.Titel, b.Titel);
    }

    static int Cijfer(int? schijfA, int? schijfB, int? nummerA, int? nummerB, string titelA, string titelB)
    {
        var c = (schijfA ?? 0).CompareTo(schijfB ?? 0);
        if (c != 0) return c;
        c = (nummerA ?? 0).CompareTo(nummerB ?? 0);
        return c != 0 ? c : Tekst(titelA, titelB);
    }

    static int Tekst(string a, string b) => Nl.Vergelijk.Compare(a, b);

    static int NullInt(int? a, int? b, bool af)
    {
        if (a is null && b is null) return 0;
        if (a is null) return 1;
        if (b is null) return -1;
        var c = a.Value.CompareTo(b.Value);
        return af ? -c : c;
    }

    static int NullDatum(DateTime? a, DateTime? b, bool af)
    {
        if (a is null && b is null) return 0;
        if (a is null) return 1;
        if (b is null) return -1;
        var c = a.Value.CompareTo(b.Value);
        return af ? -c : c;
    }
}
