using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using PowerDB.Core;

namespace PowerDB.Services;

public static class AfdrukDienst
{
    public static IReadOnlyList<AfdrukPrinter> Printers()
    {
        if (OperatingSystem.IsWindows())
        {
            var (code, uit) = Run("powershell.exe",
            [
                "-NoProfile",
                "-NonInteractive",
                "-Command",
                """Get-CimInstance Win32_Printer | ForEach-Object { $_.Name + "`t" + [int]$_.Default }"""
            ]);
            return code == 0 ? AfdrukOpmaak.PrintersUitWindows(uit) : [];
        }

        var (cupsCode, cupsUit) = Run("lpstat", "-a");
        if (cupsCode != 0)
            return [];
        var (_, standaard) = Run("lpstat", "-d");
        return AfdrukOpmaak.PrintersUitCups(cupsUit, standaard);
    }

    public static void DrukAf(string printer, IReadOnlyList<AfdrukPagina> paginas)
    {
        if (string.IsNullOrWhiteSpace(printer))
            throw new InvalidOperationException("Kies een printer.");
        if (paginas.Count == 0)
            throw new InvalidOperationException("Er is niets om af te drukken.");
        if (OperatingSystem.IsWindows())
            Windows(printer, paginas);
        else
            Cups(printer, paginas);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void Windows(string printer, IReadOnlyList<AfdrukPagina> paginas)
    {
        using var doc = new PrintDocument();
        doc.DocumentName = "Power DB";
        doc.PrinterSettings.PrinterName = printer;
        if (!doc.PrinterSettings.IsValid)
            throw new InvalidOperationException("De printer is niet beschikbaar.");
        foreach (PaperSize maat in doc.PrinterSettings.PaperSizes)
        {
            if (maat.Kind == PaperKind.A4)
            {
                doc.DefaultPageSettings.PaperSize = maat;
                break;
            }
        }

        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        var index = 0;
        doc.PrintPage += (_, e) =>
        {
            if (index >= paginas.Count || e.Graphics is null)
            {
                e.HasMorePages = false;
                return;
            }

            Teken(e.Graphics, paginas[index]);
            index++;
            e.HasMorePages = index < paginas.Count;
        };
        doc.Print();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void Teken(Graphics beeld, AfdrukPagina pagina)
    {
        beeld.PageUnit = GraphicsUnit.Point;
        using var zwart = new SolidBrush(Color.Black);
        using var grijs = new SolidBrush(Color.FromArgb(102, 102, 102));
        var fonts = new Dictionary<(float Grootte, bool Vet), Font>();
        try
        {
            foreach (var stuk in AfdrukOpmaak.Stukken(pagina))
            {
                var sleutel = ((float)stuk.Grootte, stuk.Vet);
                if (!fonts.TryGetValue(sleutel, out var font))
                {
                    font = new Font("Arial", sleutel.Item1, stuk.Vet ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
                    fonts[sleutel] = font;
                }

                beeld.DrawString(stuk.Tekst, font, stuk.Grijs ? grijs : zwart, (float)stuk.X, (float)stuk.Y);
            }
        }
        finally
        {
            foreach (var font in fonts.Values)
                font.Dispose();
        }
    }

    static void Cups(string printer, IReadOnlyList<AfdrukPagina> paginas)
    {
        var map = Path.Combine(Path.GetTempPath(), "PowerDB-afdruk");
        Directory.CreateDirectory(map);
        var pad = Path.Combine(map, "selectie.pdf");
        File.WriteAllBytes(pad, AfdrukPdf.Maak(paginas));
        try
        {
            var (code, fout) = Run("lp", ["-d", printer, "-o", "media=A4", "-t", "Power DB", pad]);
            if (code != 0)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(fout)
                    ? "Afdrukken lukte niet."
                    : "Afdrukken lukte niet. " + EersteRegel(fout));
        }
        finally
        {
            try { File.Delete(pad); } catch { /* het tijdelijke vel mag blijven liggen */ }
        }
    }

    static string EersteRegel(string tekst)
    {
        var regel = tekst.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        return regel.Length > 180 ? regel[..180] : regel;
    }

    static (int Code, string Uit) Run(string bestand, string argumenten) =>
        Run(bestand, argumenten.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    static (int Code, string Uit) Run(string bestand, IReadOnlyList<string> argumenten)
    {
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = bestand,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in argumenten)
                info.ArgumentList.Add(argument);
            using var proces = Process.Start(info);
            if (proces is null)
                return (-1, "");
            var uit = proces.StandardOutput.ReadToEnd();
            var fout = proces.StandardError.ReadToEnd();
            if (!proces.WaitForExit(20_000))
            {
                try { proces.Kill(entireProcessTree: true); } catch { /* het proces stopt vanzelf */ }
                return (-1, "");
            }

            var tekst = string.IsNullOrWhiteSpace(uit) ? fout : uit;
            return (proces.ExitCode, tekst);
        }
        catch
        {
            return (-1, "");
        }
    }
}
