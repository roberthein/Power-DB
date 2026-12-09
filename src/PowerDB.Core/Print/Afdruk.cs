using System.Globalization;
using System.Text;

namespace PowerDB.Core;

public sealed record AfdrukRegel(string Titel, string Artiest, string Album, string Duur);

public readonly record struct AfdrukStuk(string Tekst, double X, double Y, double Grootte, bool Vet, bool Grijs);

public sealed class AfdrukBlok
{
    public required IReadOnlyList<string> TitelRegels { get; init; }
    public required string Artiest { get; init; }
    public required string Album { get; init; }
    public required string Duur { get; init; }
}

public sealed class AfdrukPagina
{
    public required int Nummer { get; init; }
    public required int Totaal { get; init; }
    public required IReadOnlyList<AfdrukBlok> Blokken { get; init; }
}

public sealed class AfdrukPrinter
{
    public required string Naam { get; init; }
    public bool Standaard { get; init; }
    public override string ToString() => Naam;
}

public static class AfdrukOpmaak
{
    public const double PaginaBreedte = 595;
    public const double PaginaHoogte = 842;
    public const double Marge = 50;
    public const double TitelGrootte = 16;
    public const double ArtiestGrootte = 14;
    public const double AlbumGrootte = 14;
    public const double DuurGrootte = 14;
    public const double VoetGrootte = 10;
    public const double DuurKolom = 78;
    public const double Tussen = 14;

    public static IReadOnlyList<AfdrukPagina> Paginas(IReadOnlyList<AfdrukRegel> regels)
    {
        var blokken = regels.Select(MaakBlok).ToList();
        var groepen = new List<List<AfdrukBlok>>();
        var huidig = new List<AfdrukBlok>();
        double y = 0;
        var ruimte = PaginaHoogte - Marge - Marge - 36;
        foreach (var blok in blokken)
        {
            var nodig = Hoogte(blok) + (huidig.Count > 0 ? Tussen : 0);
            if (huidig.Count > 0 && y + nodig > ruimte)
            {
                groepen.Add(huidig);
                huidig = [];
                y = 0;
                nodig = Hoogte(blok);
            }

            huidig.Add(blok);
            y += nodig;
        }

        if (huidig.Count > 0 || groepen.Count == 0)
            groepen.Add(huidig);

        return groepen.Select((groep, index) => new AfdrukPagina
        {
            Nummer = index + 1,
            Totaal = groepen.Count,
            Blokken = groep
        }).ToList();
    }

    public static IReadOnlyList<AfdrukStuk> Stukken(AfdrukPagina pagina)
    {
        var lijst = new List<AfdrukStuk>();
        double y = Marge;
        var links = Marge;
        var eerst = true;
        foreach (var blok in pagina.Blokken)
        {
            if (!eerst)
                y += Tussen;
            eerst = false;
            var duurBreedte = Breedte(blok.Duur, DuurGrootte, true);
            var duurY = y + (RegelHoogte(TitelGrootte) - RegelHoogte(DuurGrootte)) / 2;
            lijst.Add(new AfdrukStuk(blok.Duur, PaginaBreedte - Marge - duurBreedte, duurY, DuurGrootte, true, false));
            foreach (var regel in blok.TitelRegels)
            {
                lijst.Add(new AfdrukStuk(regel, links, y, TitelGrootte, true, false));
                y += RegelHoogte(TitelGrootte);
            }

            if (blok.Artiest.Length > 0)
            {
                lijst.Add(new AfdrukStuk(blok.Artiest, links, y, ArtiestGrootte, false, false));
                y += RegelHoogte(ArtiestGrootte);
            }

            if (blok.Album.Length > 0)
            {
                lijst.Add(new AfdrukStuk(blok.Album, links, y, AlbumGrootte, false, false));
                y += RegelHoogte(AlbumGrootte);
            }
        }

        var voetY = PaginaHoogte - Marge - VoetGrootte;
        lijst.Add(new AfdrukStuk("Power DB", Marge, voetY, VoetGrootte, false, true));
        var nummer = $"{pagina.Nummer} / {pagina.Totaal}";
        lijst.Add(new AfdrukStuk(nummer, PaginaBreedte - Marge - Breedte(nummer, VoetGrootte, false), voetY, VoetGrootte, false, true));
        return lijst;
    }

    public static double Breedte(string tekst, double grootte, bool vet)
    {
        var basis = vet ? 0.6 : 0.54;
        double som = 0;
        foreach (var teken in tekst)
        {
            var factor = teken switch
            {
                ' ' or 'i' or 'l' or 'I' or 'j' or 't' or 'f' or 'r' or '.' or ':' or ',' or '\'' or '|' => 0.34,
                'm' or 'w' or 'M' or 'W' => 0.92,
                _ => basis
            };
            som += factor * grootte;
        }

        return som;
    }

    public static IReadOnlyList<string> Breek(string tekst, double beschikbaar, double grootte, bool vet)
    {
        var schoon = Schoon(tekst);
        if (schoon.Length == 0)
            return [""];
        var regels = new List<string>();
        var huidig = "";
        foreach (var woord in schoon.Split(' '))
        {
            var kandidaat = huidig.Length == 0 ? woord : huidig + " " + woord;
            if (Breedte(kandidaat, grootte, vet) <= beschikbaar)
            {
                huidig = kandidaat;
                continue;
            }

            if (huidig.Length > 0)
            {
                regels.Add(huidig);
                huidig = "";
            }

            if (Breedte(woord, grootte, vet) <= beschikbaar)
            {
                huidig = woord;
                continue;
            }

            var deel = "";
            foreach (var teken in woord)
            {
                var volgende = deel + teken;
                if (deel.Length > 0 && Breedte(volgende, grootte, vet) > beschikbaar)
                {
                    regels.Add(deel);
                    deel = teken.ToString();
                }
                else
                    deel = volgende;
            }

            huidig = deel;
        }

        if (huidig.Length > 0)
            regels.Add(huidig);
        return regels.Count == 0 ? [""] : regels;
    }

    public static IReadOnlyList<AfdrukPrinter> PrintersUitWindows(string tekst)
    {
        var lijst = new List<AfdrukPrinter>();
        foreach (var ruw in tekst.Split('\n'))
        {
            var regel = ruw.Trim().TrimStart('\uFEFF');
            var tab = regel.LastIndexOf('\t');
            if (tab <= 0)
                continue;
            var naam = regel[..tab].Trim();
            if (naam.Length == 0)
                continue;
            var vlag = regel[(tab + 1)..].Trim();
            lijst.Add(new AfdrukPrinter { Naam = naam, Standaard = vlag is "1" or "True" or "true" });
        }

        return lijst;
    }

    public static IReadOnlyList<AfdrukPrinter> PrintersUitCups(string beschikbaar, string standaardTekst)
    {
        var namen = new List<string>();
        foreach (var ruw in beschikbaar.Split('\n'))
        {
            var regel = ruw.Trim();
            if (regel.Length == 0)
                continue;
            var naam = regel.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(naam))
                namen.Add(naam);
        }

        var standaard = "";
        var idx = standaardTekst.LastIndexOf(':');
        if (idx >= 0)
            standaard = standaardTekst[(idx + 1)..].Trim();
        return namen.Distinct(StringComparer.Ordinal).Select(naam => new AfdrukPrinter
        {
            Naam = naam,
            Standaard = naam == standaard
        }).ToList();
    }

    static AfdrukBlok MaakBlok(AfdrukRegel regel)
    {
        var titel = Schoon(regel.Titel);
        if (titel.Length == 0)
            titel = "Zonder titel";
        var breedte = PaginaBreedte - Marge - Marge - DuurKolom - 16;
        return new AfdrukBlok
        {
            TitelRegels = Breek(titel, breedte, TitelGrootte, true),
            Artiest = Schoon(regel.Artiest),
            Album = Schoon(regel.Album),
            Duur = Schoon(regel.Duur).Length == 0 ? "0:00" : Schoon(regel.Duur)
        };
    }

    static double Hoogte(AfdrukBlok blok)
    {
        double hoogte = blok.TitelRegels.Count * RegelHoogte(TitelGrootte);
        if (blok.Artiest.Length > 0)
            hoogte += RegelHoogte(ArtiestGrootte);
        if (blok.Album.Length > 0)
            hoogte += RegelHoogte(AlbumGrootte);
        return hoogte;
    }

    static double RegelHoogte(double grootte) => grootte * 1.35;

    static string Schoon(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
            return "";
        return string.Join(' ', tekst.Split(['\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries));
    }
}

public static class AfdrukPdf
{
    public static byte[] Maak(IReadOnlyList<AfdrukPagina> paginas)
    {
        var aantal = Math.Max(paginas.Count, 1);
        var objecten = new List<byte[]>
        {
            Array.Empty<byte>(),
            Array.Empty<byte>(),
            Array.Empty<byte>(),
            Array.Empty<byte>()
        };
        var kids = new StringBuilder();
        for (var i = 0; i < aantal; i++)
        {
            var pagina = i < paginas.Count ? paginas[i] : new AfdrukPagina { Nummer = 1, Totaal = 1, Blokken = [] };
            var paginaNr = 5 + i * 2;
            var inhoudNr = paginaNr + 1;
            if (kids.Length > 0)
                kids.Append(' ');
            kids.Append(paginaNr).Append(" 0 R");
            objecten.Add(Object(paginaNr,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Punt(AfdrukOpmaak.PaginaBreedte)} {Punt(AfdrukOpmaak.PaginaHoogte)}] /Contents {inhoudNr} 0 R /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> >>"));
            var stroom = Inhoud(pagina);
            objecten.Add(Object(inhoudNr, $"<< /Length {stroom.Length} >>\nstream\n", stroom, "\nendstream"));
        }

        objecten[0] = Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        objecten[1] = Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {aantal} >>");
        objecten[2] = Object(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        objecten[3] = Object(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>");

        using var bestand = new MemoryStream();
        bestand.Write("%PDF-1.4\n"u8);
        var offsets = new List<long> { 0 };
        foreach (var objectData in objecten)
        {
            offsets.Add(bestand.Position);
            bestand.Write(objectData);
        }

        var xref = bestand.Position;
        using (var schrijver = new StreamWriter(bestand, new UTF8Encoding(false), 128, leaveOpen: true))
        {
            schrijver.NewLine = "\n";
            schrijver.Write($"xref\n0 {offsets.Count}\n");
            schrijver.Write("0000000000 65535 f \n");
            for (var i = 1; i < offsets.Count; i++)
                schrijver.Write($"{offsets[i]:0000000000} 00000 n \n");
            schrijver.Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\n");
            schrijver.Write($"startxref\n{xref}\n%%EOF");
            schrijver.Flush();
        }

        return bestand.ToArray();
    }

    static byte[] Inhoud(AfdrukPagina pagina)
    {
        var tekst = new StringBuilder();
        foreach (var stuk in AfdrukOpmaak.Stukken(pagina))
        {
            var font = stuk.Vet ? "/F2" : "/F1";
            var basis = AfdrukOpmaak.PaginaHoogte - (stuk.Y + stuk.Grootte * 0.82);
            tekst.Append(stuk.Grijs ? "0.4 0.4 0.4 rg\n" : "0 0 0 rg\n");
            tekst.Append("BT\n");
            tekst.Append(font).Append(' ').Append(Punt(stuk.Grootte)).Append(" Tf\n");
            tekst.Append("1 0 0 1 ").Append(Punt(stuk.X)).Append(' ').Append(Punt(basis)).Append(" Tm\n");
            tekst.Append('(').Append(Escape(stuk.Tekst)).Append(") Tj\nET\n");
        }

        return Encoding.ASCII.GetBytes(tekst.ToString());
    }

    static byte[] Object(int nummer, string kop, byte[]? stroom = null, string? staart = null)
    {
        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes($"{nummer} 0 obj\n{kop}"));
        if (stroom is not null)
            ms.Write(stroom);
        if (staart is not null)
            ms.Write(Encoding.ASCII.GetBytes(staart));
        ms.Write("\nendobj\n"u8);
        return ms.ToArray();
    }

    static string Escape(string tekst)
    {
        var bouwer = new StringBuilder(tekst.Length);
        foreach (var teken in tekst)
        {
            if (teken is '(' or ')' or '\\')
            {
                bouwer.Append('\\').Append(teken);
                continue;
            }

            var byteWaarde = WinAnsi(teken);
            if (byteWaarde is null)
            {
                bouwer.Append('?');
                continue;
            }

            if (byteWaarde is < 32 or > 126)
                bouwer.Append('\\').Append(Convert.ToString(byteWaarde.Value, 8).PadLeft(3, '0'));
            else
                bouwer.Append((char)byteWaarde.Value);
        }

        return bouwer.ToString();
    }

    static int? WinAnsi(char teken)
    {
        if (teken < 128)
            return teken;
        if (teken is >= '\u00A0' and <= '\u00FF')
            return teken;
        return teken switch
        {
            '\u20AC' => 0x80,
            '\u201A' => 0x82,
            '\u201E' => 0x84,
            '\u2026' => 0x85,
            '\u2018' => 0x91,
            '\u2019' => 0x92,
            '\u201C' => 0x93,
            '\u201D' => 0x94,
            '\u2022' => 0x95,
            '\u2013' => 0x96,
            '\u2014' => 0x97,
            _ => null
        };
    }

    static string Punt(double waarde) => waarde.ToString("0.##", CultureInfo.InvariantCulture);
}
