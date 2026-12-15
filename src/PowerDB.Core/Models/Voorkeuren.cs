using System.Text.Json;

namespace PowerDB.Core;

public sealed class Toonregeling
{
    public string Preset { get; set; } = "Plat";
    public float Preamp { get; set; }
    public float[] Banden { get; set; } = new float[10];

    public string NaarJson() => JsonSerializer.Serialize(this);

    public static Toonregeling UitJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Toonregeling();
        try
        {
            var gelezen = JsonSerializer.Deserialize<Toonregeling>(json) ?? new Toonregeling();
            if (gelezen.Banden is not { Length: > 0 })
                gelezen.Banden = new float[10];
            gelezen.Preamp = Math.Clamp(gelezen.Preamp, -20f, 20f);
            for (var i = 0; i < gelezen.Banden.Length; i++)
                gelezen.Banden[i] = Math.Clamp(gelezen.Banden[i], -20f, 20f);
            return gelezen;
        }
        catch (JsonException)
        {
            return new Toonregeling();
        }
    }
}

public sealed class Voorkeuren
{
    public const int TekstMin = 90;
    public const int TekstMax = 160;

    public string Thema { get; set; } = "systeem";
    public int TekstProcent { get; set; } = 100;
    public int Volume { get; set; } = 80;
    public bool GelijkVolume { get; set; } = true;
    public bool Willekeurig { get; set; }
    public string Herhalen { get; set; } = "uit";
    public double VensterBreedte { get; set; } = 1240;
    public double VensterHoogte { get; set; } = 800;
    public string EqualizerJson { get; set; } = "";

    public void Normaliseer()
    {
        Thema = Thema switch
        {
            "licht" or "donker" or "systeem" => Thema,
            _ => "systeem"
        };
        TekstProcent = Math.Clamp(TekstProcent, TekstMin, TekstMax);
        Volume = Math.Clamp(Volume, 0, 100);
        Herhalen = Herhalen switch
        {
            "uit" or "een" or "alles" => Herhalen,
            _ => "uit"
        };
        if (VensterBreedte < 960 || VensterBreedte > 4000)
            VensterBreedte = 1240;
        if (VensterHoogte < 640 || VensterHoogte > 2500)
            VensterHoogte = 800;
    }

    public static Voorkeuren Laad(LibraryDatabase db)
    {
        var voorkeuren = new Voorkeuren
        {
            Thema = db.LeesInstelling("thema") ?? "systeem",
            Volume = Parse(db.LeesInstelling("volume"), 80),
            GelijkVolume = db.LeesInstelling("gelijkvolume") != "0",
            TekstProcent = Parse(db.LeesInstelling("tekst"), 100),
            Willekeurig = db.LeesInstelling("shuffle") == "1",
            Herhalen = db.LeesInstelling("herhalen") ?? "uit",
            VensterBreedte = ParseDubbel(db.LeesInstelling("breedte"), 1240),
            VensterHoogte = ParseDubbel(db.LeesInstelling("hoogte"), 800),
            EqualizerJson = db.LeesInstelling("eq") ?? ""
        };
        voorkeuren.Normaliseer();
        return voorkeuren;
    }

    public void SlaOp(LibraryDatabase db)
    {
        Normaliseer();
        db.SchrijfInstelling("thema", Thema);
        db.SchrijfInstelling("volume", Volume.ToString(System.Globalization.CultureInfo.InvariantCulture));
        db.SchrijfInstelling("gelijkvolume", GelijkVolume ? "1" : "0");
        db.SchrijfInstelling("tekst", TekstProcent.ToString(System.Globalization.CultureInfo.InvariantCulture));
        db.SchrijfInstelling("shuffle", Willekeurig ? "1" : "0");
        db.SchrijfInstelling("herhalen", Herhalen);
        db.SchrijfInstelling("breedte", VensterBreedte.ToString(System.Globalization.CultureInfo.InvariantCulture));
        db.SchrijfInstelling("hoogte", VensterHoogte.ToString(System.Globalization.CultureInfo.InvariantCulture));
        db.SchrijfInstelling("eq", EqualizerJson);
    }

    static int Parse(string? tekst, int anders) =>
        int.TryParse(tekst, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var getal)
            ? getal
            : anders;

    static double ParseDubbel(string? tekst, double anders) =>
        double.TryParse(tekst, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var getal)
            ? getal
            : anders;
}
