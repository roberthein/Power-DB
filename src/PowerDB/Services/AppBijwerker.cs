using System.Diagnostics;
using System.Reflection;
using PowerDB.Core;

namespace PowerDB.Services;

public static class AppBijwerker
{
    public const string ReleaseApi = "https://api.github.com/repos/roberthein/Power-DB/releases/latest";

    public static Version HuidigeVersie =>
        ReleaseLezer.Norm(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0));

    public static string VersieTekst => ReleaseLezer.Tekst(HuidigeVersie);

    public static async Task<ReleaseAanbod?> Controleer(CancellationToken ct)
    {
        using var http = MaakClient(TimeSpan.FromSeconds(20));
        using var antwoord = await http.GetAsync(ReleaseApi, ct);
        if (antwoord.IsSuccessStatusCode)
        {
            var json = await antwoord.Content.ReadAsStringAsync(ct);
            return ReleaseLezer.Nieuwste(json, HuidigeVersie);
        }

        if ((int)antwoord.StatusCode is 401 or 404)
        {
            var viaGh = await ViaGh("api repos/roberthein/Power-DB/releases/latest", ct);
            if (viaGh is not null)
                return ReleaseLezer.Nieuwste(viaGh, HuidigeVersie);
            throw new InvalidOperationException(
                "De repository is privé. Meld je op deze computer aan met GitHub CLI, dan kan Power DB nieuwe versies zien.");
        }

        antwoord.EnsureSuccessStatusCode();
        return null;
    }

    public static async Task<string> Download(ReleaseAanbod aanbod, IProgress<string>? voortgang, CancellationToken ct)
    {
        var map = Path.Combine(Path.GetTempPath(), "PowerDB-update", "pakket");
        if (Directory.Exists(map))
            Directory.Delete(map, true);
        Directory.CreateDirectory(map);
        var zip = Path.Combine(map, aanbod.ZipNaam);
        using var http = MaakClient(TimeSpan.FromMinutes(10));
        using var antwoord = await http.GetAsync(aanbod.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        if ((int)antwoord.StatusCode is 401 or 404)
        {
            var (code, _) = await Gh(
                $"release download v{aanbod.Versie} --repo roberthein/Power-DB --pattern \"{aanbod.ZipNaam}\" --dir \"{map}\" --clobber",
                ct);
            if (code != 0 || !File.Exists(zip))
                throw new InvalidOperationException("Het pakket kon niet worden opgehaald. De database is niet aangeraakt.");
            voortgang?.Report("Downloaden… 100%");
            return zip;
        }

        antwoord.EnsureSuccessStatusCode();
        var totaal = antwoord.Content.Headers.ContentLength;
        await using var bron = await antwoord.Content.ReadAsStreamAsync(ct);
        await using var doel = File.Create(zip);
        var buffer = new byte[81_920];
        long gelezen = 0;
        int n;
        while ((n = await bron.ReadAsync(buffer, ct)) > 0)
        {
            await doel.WriteAsync(buffer.AsMemory(0, n), ct);
            gelezen += n;
            if (totaal is > 0)
                voortgang?.Report($"Downloaden… {gelezen * 100 / totaal.Value}%");
            else
                voortgang?.Report("Downloaden…");
        }

        return zip;
    }

    public static void Start(string zip)
    {
        if (!OperatingSystem.IsWindows())
            throw new InvalidOperationException("Bijwerken installeert de Windows-versie. Op deze computer blijft alles staan.");

        var programma = Path.GetDirectoryName(Environment.ProcessPath);
        var database = AppPaden.GegevensMap();
        var weigering = BijwerkGrenzen.Weigering(programma, database);
        if (weigering is not null)
            throw new InvalidOperationException(weigering);

        var uit = Path.Combine(Path.GetTempPath(), "PowerDB-update", "bestanden");
        if (Directory.Exists(uit))
            Directory.Delete(uit, true);
        BijwerkUitpakker.PakUit(zip, uit);
        if (!File.Exists(Path.Combine(uit, "PowerDB.exe")))
            throw new InvalidOperationException("Het pakket bevat geen PowerDB.exe. Er is niets vervangen.");

        var script = Path.Combine(Path.GetTempPath(), "PowerDB-update", "bijwerken.ps1");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.WriteAllText(script, Script);
        var info = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c start \"\" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\" {Environment.ProcessId} \"{uit}\" \"{programma}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        };
        Process.Start(info);
    }

    static async Task<string?> ViaGh(string argumenten, CancellationToken ct)
    {
        var (code, uitvoer) = await Gh(argumenten, ct);
        return code == 0 && uitvoer.TrimStart().StartsWith('{') ? uitvoer : null;
    }

    static async Task<(int Code, string Uitvoer)> Gh(string argumenten, CancellationToken ct)
    {
        Process? proces = null;
        try
        {
            proces = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "gh",
                    Arguments = argumenten,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!proces.Start())
                return (-1, "");
            var uit = proces.StandardOutput.ReadToEndAsync(ct);
            var fout = proces.StandardError.ReadToEndAsync(ct);
            await Task.WhenAll(uit, fout);
            await proces.WaitForExitAsync(ct);
            return (proces.ExitCode, await uit);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return (-1, "");
        }
        finally
        {
            proces?.Dispose();
        }
    }

    static HttpClient MaakClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PowerDB");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    const string Script = """
        param([int]$Proces, [string]$Bron, [string]$Doel)
        while (Get-Process -Id $Proces -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 1 }
        & robocopy $Bron $Doel /E /R:2 /W:1 /NFL /NDL /NJH /NJS /nc /ns /np /XF *.db *.db-wal *.db-shm *.db-journal | Out-Null
        $exe = Join-Path $Doel 'PowerDB.exe'
        if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe }
        Remove-Item -LiteralPath $Bron -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
        """;
}
