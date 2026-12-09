using System.Text;
using PowerDB.Core;

namespace PowerDB.Tests;

public class AfdrukTests
{
    [Fact]
    public void Een_nummer_staat_groot_op_een_pagina()
    {
        var paginas = AfdrukOpmaak.Paginas([new AfdrukRegel("Blue Monday", "New Order", "Power, Corruption & Lies", "7:29")]);

        Assert.Single(paginas);
        var blok = Assert.Single(paginas[0].Blokken);
        Assert.Equal(["Blue Monday"], blok.TitelRegels);
        Assert.Equal("New Order", blok.Artiest);
        Assert.Equal("Power, Corruption & Lies", blok.Album);
        Assert.Equal("7:29", blok.Duur);

        var stukken = AfdrukOpmaak.Stukken(paginas[0]);
        var titel = stukken.Single(s => s.Tekst == "Blue Monday");
        var duur = stukken.Single(s => s.Tekst == "7:29");
        Assert.True(titel.Vet);
        Assert.Equal(AfdrukOpmaak.TitelGrootte, titel.Grootte);
        Assert.True(duur.Vet);
        Assert.Equal(AfdrukOpmaak.DuurGrootte, duur.Grootte);
        Assert.InRange(duur.Grootte, 14, 16);
        Assert.True(duur.X > titel.X);
        BlijftOpHetVel(stukken);
    }

    [Fact]
    public void Lange_titel_breekt_en_de_duur_blijft_rechts()
    {
        var titel = string.Join(' ', Enumerable.Repeat("Wonderlijk", 12));
        var paginas = AfdrukOpmaak.Paginas([new AfdrukRegel(titel, "Artiest", "Album", "12:34")]);
        var blok = Assert.Single(Assert.Single(paginas).Blokken);
        Assert.True(blok.TitelRegels.Count > 1);
        Assert.All(blok.TitelRegels, regel =>
            Assert.True(AfdrukOpmaak.Breedte(regel, AfdrukOpmaak.TitelGrootte, true)
                <= AfdrukOpmaak.PaginaBreedte - AfdrukOpmaak.Marge * 2 - AfdrukOpmaak.DuurKolom));
        BlijftOpHetVel(AfdrukOpmaak.Stukken(paginas[0]));
    }

    [Fact]
    public void Veel_nummers_gaan_naar_een_volgende_pagina()
    {
        var regels = Enumerable.Range(1, 12)
            .Select(n => new AfdrukRegel($"Nummer {n}", "Artiest", "Album", "3:05"))
            .ToList();
        var paginas = AfdrukOpmaak.Paginas(regels);

        Assert.True(paginas.Count > 1);
        Assert.Equal(12, paginas.Sum(p => p.Blokken.Count));
        Assert.Equal("Nummer 1", paginas[0].Blokken[0].TitelRegels[0]);
        Assert.Equal(paginas.Count, paginas[^1].Totaal);
        Assert.Equal(paginas.Count, paginas[^1].Nummer);
        Assert.All(paginas, pagina => BlijftOpHetVel(AfdrukOpmaak.Stukken(pagina)));
    }

    [Fact]
    public void Lege_artiest_of_album_krijgt_geen_regel()
    {
        var blok = Assert.Single(Assert.Single(AfdrukOpmaak.Paginas([
            new AfdrukRegel("Alleen", "", "  ", "0:07")
        ])).Blokken);
        Assert.Equal("", blok.Artiest);
        Assert.Equal("", blok.Album);
        var stukken = AfdrukOpmaak.Stukken(new AfdrukPagina { Nummer = 1, Totaal = 1, Blokken = [blok] });
        Assert.Contains(stukken, s => s.Tekst == "Alleen");
        Assert.DoesNotContain(stukken, s => s.Tekst.Length == 0);
    }

    [Fact]
    public void Pdf_bevat_de_tekst_en_ontsnapt_haakjes()
    {
        var paginas = AfdrukOpmaak.Paginas([
            new AfdrukRegel("Café (live)", "Beyoncé", "Album", "4:01")
        ]);
        var pdf = AfdrukPdf.Maak(paginas);
        var tekst = Encoding.ASCII.GetString(pdf);

        Assert.StartsWith("%PDF-1.4", tekst);
        Assert.Contains("%%EOF", tekst);
        Assert.Contains("Caf\\351", tekst);
        Assert.Contains("\\(live\\)", tekst);
        Assert.Contains("/BaseFont /Helvetica-Bold", tekst);
        Assert.Contains("4:01", tekst);
        Assert.Equal(1, Count(tekst, "/Type /Page /Parent"));
    }

    [Fact]
    public void Printerlijsten_herkennen_de_standaardprinter()
    {
        var windows = AfdrukOpmaak.PrintersUitWindows("HP LaserJet\t0\nBrother HL\t1\n");
        Assert.Equal(["HP LaserJet", "Brother HL"], windows.Select(p => p.Naam));
        Assert.Equal("Brother HL", windows.Single(p => p.Standaard).Naam);

        var cups = AfdrukOpmaak.PrintersUitCups(
            "Kantoor accepting requests since Tue\nThuis accepting requests since Tue\n",
            "system default destination: Thuis\n");
        Assert.Equal("Thuis", cups.Single(p => p.Standaard).Naam);
    }

    static void BlijftOpHetVel(IReadOnlyList<AfdrukStuk> stukken)
    {
        Assert.NotEmpty(stukken);
        foreach (var stuk in stukken)
        {
            Assert.InRange(stuk.X, AfdrukOpmaak.Marge - 0.1, AfdrukOpmaak.PaginaBreedte - AfdrukOpmaak.Marge);
            Assert.InRange(stuk.Y, AfdrukOpmaak.Marge - 0.1, AfdrukOpmaak.PaginaHoogte - AfdrukOpmaak.Marge);
            var rechts = stuk.X + AfdrukOpmaak.Breedte(stuk.Tekst, stuk.Grootte, stuk.Vet);
            Assert.True(rechts <= AfdrukOpmaak.PaginaBreedte - AfdrukOpmaak.Marge + 1);
        }
    }

    static int Count(string tekst, string deel)
    {
        var n = 0;
        var van = 0;
        while ((van = tekst.IndexOf(deel, van, StringComparison.Ordinal)) >= 0)
        {
            n++;
            van += deel.Length;
        }

        return n;
    }
}
