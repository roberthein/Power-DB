using System.Reflection;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;

namespace PowerDB.Services;

public sealed class LibVlcAfspeler : IDisposable
{
    readonly object _poort = new();
    LibVLC? _lib;
    MediaPlayer? _speler;
    Media? _media;
    bool _gelijkVolume = true;
    Equalizer? _eq;
    bool _einde;
    bool _foutSignaal;

    public bool Beschikbaar { get; }
    public string Fout { get; } = "";

    public LibVlcAfspeler()
    {
        try
        {
            if (OperatingSystem.IsLinux())
                KoppelLinux();
            LibVLCSharp.Shared.Core.Initialize();
            _lib = new LibVLC("--no-video", "--quiet");
            _speler = new MediaPlayer(_lib);
            _speler.EndReached += (_, _) =>
            {
                lock (_poort)
                    _einde = true;
            };
            _speler.EncounteredError += (_, _) =>
            {
                lock (_poort)
                    _foutSignaal = true;
            };
            Beschikbaar = true;
        }
        catch (Exception ex)
        {
            Fout = ex.Message;
            System.Diagnostics.Trace.WriteLine(ex);
        }
    }

    static void KoppelLinux()
    {
        NativeLibrary.SetDllImportResolver(typeof(LibVLC).Assembly, (naam, _, _) =>
        {
            foreach (var pad in Kandidaten(naam))
            {
                if (File.Exists(pad) && NativeLibrary.TryLoad(pad, out var handle))
                    return handle;
            }

            return IntPtr.Zero;
        });
    }

    static IEnumerable<string> Kandidaten(string naam)
    {
        var bestanden = naam switch
        {
            "libvlc" => new[] { "libvlc.so.5", "libvlc.so" },
            "libvlccore" => new[] { "libvlccore.so.9", "libvlccore.so" },
            _ => Array.Empty<string>()
        };
        if (bestanden.Length == 0)
            yield break;

        var mappen = new List<string>();
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            mappen.Add("/usr/lib/x86_64-linux-gnu");
            mappen.Add("/lib/x86_64-linux-gnu");
        }
        else if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            mappen.Add("/usr/lib/aarch64-linux-gnu");
            mappen.Add("/lib/aarch64-linux-gnu");
        }

        mappen.Add("/usr/lib64");
        mappen.Add("/usr/local/lib");
        mappen.Add("/usr/lib");
        foreach (var map in mappen)
        {
            foreach (var bestand in bestanden)
                yield return Path.Combine(map, bestand);
        }
    }

    public bool PakEinde()
    {
        lock (_poort)
        {
            if (!_einde)
                return false;
            _einde = false;
            return true;
        }
    }

    public bool PakFout()
    {
        lock (_poort)
        {
            if (!_foutSignaal)
                return false;
            _foutSignaal = false;
            return true;
        }
    }

    public void SpeelBestand(string pad)
    {
        if (_lib is null || _speler is null)
            return;
        lock (_poort)
        {
            _einde = false;
            _foutSignaal = false;
        }

        _media?.Dispose();
        _media = new Media(_lib, pad, FromType.FromPath);
        if (_gelijkVolume)
        {
            foreach (var optie in GelijkVolume.Opties)
                _media.AddOption(optie);
        }

        _speler.Play(_media);
        if (_eq is not null)
            _speler.SetEqualizer(_eq);
    }

    public void Wissel()
    {
        if (_speler is null)
            return;
        if (_speler.IsPlaying)
            _speler.Pause();
        else
            _speler.Play();
    }

    public void Stop() => _speler?.Stop();

    public void Zoek(long ms)
    {
        if (_speler is not null)
            _speler.Time = Math.Max(0, ms);
    }

    public long Tijd => _speler?.Time ?? 0;
    public long Lengte => _speler?.Length ?? 0;
    public bool Speelt => _speler?.IsPlaying ?? false;

    public void ZetGelijkVolume(bool aan) => _gelijkVolume = aan;

    public void ZetVolume(int procent)
    {
        if (_speler is not null)
            _speler.Volume = Math.Clamp(procent, 0, 100);
    }

    public void ZetDempen(bool aan)
    {
        if (_speler is not null)
            _speler.Mute = aan;
    }

    public float[] Frequenties()
    {
        if (!Beschikbaar)
            return [];
        using var eq = new Equalizer();
        var aantal = (int)eq.BandCount;
        var lijst = new float[aantal];
        for (uint i = 0; i < aantal; i++)
            lijst[i] = eq.BandFrequency(i);
        return lijst;
    }

    public IReadOnlyList<(int Index, string Naam)> Presets()
    {
        if (!Beschikbaar)
            return [];
        using var eq = new Equalizer();
        var lijst = new List<(int, string)>();
        var aantal = eq.PresetCount;
        for (uint i = 0; i < aantal; i++)
        {
            var naam = eq.PresetName(i);
            if (!string.IsNullOrWhiteSpace(naam))
                lijst.Add(((int)i, naam));
        }

        return lijst;
    }

    public (float Preamp, float[] Banden) LeesPreset(int index)
    {
        using var eq = index < 0 ? new Equalizer() : new Equalizer((uint)index);
        var aantal = (int)eq.BandCount;
        var banden = new float[aantal];
        for (uint i = 0; i < aantal; i++)
            banden[i] = eq.Amp(i);
        return (eq.Preamp, banden);
    }

    public void ZetEqualizer(float preamp, IReadOnlyList<float> banden)
    {
        if (_speler is null)
            return;
        _eq?.Dispose();
        _eq = new Equalizer();
        _eq.SetPreamp(preamp);
        for (var i = 0; i < banden.Count; i++)
            _eq.SetAmp(banden[i], (uint)i);
        _speler.SetEqualizer(_eq);
    }

    public void Dispose()
    {
        _media?.Dispose();
        _eq?.Dispose();
        _speler?.Dispose();
        _lib?.Dispose();
    }
}

static class GelijkVolume
{
    public static readonly string[] Opties =
    [
        ":audio-replay-gain-mode=track",
        ":audio-replay-gain-preamp=0",
        ":audio-filter=compressor,normvol",
        ":compressor-rms-peak=0.1",
        ":compressor-attack=30",
        ":compressor-release=400",
        ":compressor-threshold=-16",
        ":compressor-ratio=3",
        ":compressor-knee=2.5",
        ":compressor-makeup-gain=6",
        ":norm-buff-size=12",
        ":norm-max-level=1.2"
    ];
}
