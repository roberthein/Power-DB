using System.Threading.Channels;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public sealed class BibliotheekStaat
{
    const int CacheMax = 4_000;
    readonly LibraryDatabase _db;
    readonly Dictionary<long, TrackRij> _map = [];
    readonly Queue<long> _volgorde = new();
    readonly Channel<Action> _schrijf = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });

    public BibliotheekStaat(LibraryDatabase db)
    {
        _db = db;
        _ = Task.Run(SchrijfLoop);
    }

    public LibraryDatabase Db => _db;

    public bool Heeft(long id) => _map.ContainsKey(id);

    public TrackRij? Zoek(long id) => Zorg(id);

    public void ZorgVenster(long[] ids, int index, int aantal)
    {
        if (ids.Length == 0)
            return;
        var start = Math.Clamp(index, 0, ids.Length - 1);
        var eind = Math.Min(ids.Length, start + Math.Max(1, aantal));
        var vraag = new List<long>(eind - start);
        for (var i = start; i < eind; i++)
        {
            if (!_map.ContainsKey(ids[i]))
                vraag.Add(ids[i]);
        }

        if (vraag.Count == 0)
            return;
        foreach (var track in _db.LeesVeel(vraag))
            Onthoud(new TrackRij(track));
    }

    public TrackRij? Zorg(long id)
    {
        if (_map.TryGetValue(id, out var rij))
            return rij;
        var track = _db.LeesEen(id);
        if (track is null)
            return null;
        return Plaats(track);
    }

    public TrackRij Plaats(Track track)
    {
        if (_map.TryGetValue(track.Id, out var bestaand))
            return bestaand;
        var rij = new TrackRij(track);
        Onthoud(rij);
        return rij;
    }

    public void Schrijf(Action werk) => _schrijf.Writer.TryWrite(werk);

    public void WachtSchrijf()
    {
        var klaar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_schrijf.Writer.TryWrite(() => klaar.TrySetResult()))
        {
            klaar.TrySetResult();
            return;
        }

        klaar.Task.Wait(TimeSpan.FromSeconds(8));
    }

    async Task SchrijfLoop()
    {
        await foreach (var werk in _schrijf.Reader.ReadAllAsync())
        {
            try
            {
                werk();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Schrijven mislukt: " + ex.Message);
            }
        }
    }

    public void Leeg()
    {
        _map.Clear();
        _volgorde.Clear();
    }

    void Onthoud(TrackRij rij)
    {
        if (!_map.TryAdd(rij.Id, rij))
            return;
        rij.Gewijzigd += OpBeoordeling;
        _volgorde.Enqueue(rij.Id);
        while (_map.Count > CacheMax && _volgorde.Count > 0)
        {
            var oud = _volgorde.Dequeue();
            if (oud != rij.Id)
                _map.Remove(oud);
        }
    }

    public void Noteer(long id, int count, DateTime wanneer)
    {
        if (_map.TryGetValue(id, out var rij))
            rij.NoteerAfspeel(count, wanneer);
    }

    public void ZetOntbreekt(long id, bool ontbreekt)
    {
        _db.ZetOntbreekt([(id, ontbreekt)]);
        if (_map.TryGetValue(id, out var rij))
            rij.ZetOntbreekt(ontbreekt);
    }

    public bool WerkBeschikbaarheidBij(IReadOnlyDictionary<long, bool?> perBron)
    {
        var veranderd = false;
        foreach (var rij in _map.Values)
        {
            if (!perBron.TryGetValue(rij.BronId, out var online) || rij.BronOnline == online)
                continue;
            rij.ZetBron(online);
            veranderd = true;
        }

        return veranderd;
    }

    void OpBeoordeling(TrackRij rij)
    {
        var id = rij.Id;
        var sterren = rij.Beoordeling;
        Schrijf(() => _db.ZetBeoordeling(id, sterren));
    }
}
