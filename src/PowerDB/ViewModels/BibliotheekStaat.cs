using PowerDB.Core;

namespace PowerDB.ViewModels;

public sealed class BibliotheekStaat
{
    readonly LibraryDatabase _db;
    Dictionary<long, TrackRij> _map = [];

    public BibliotheekStaat(LibraryDatabase db) => _db = db;

    public List<TrackRij> Nummers { get; private set; } = [];
    public event Action? Veranderd;

    public void Vervang(IReadOnlyList<Track> tracks)
    {
        var rijen = new List<TrackRij>(tracks.Count);
        foreach (var track in tracks)
        {
            var rij = new TrackRij(track);
            rij.Gewijzigd += OpBeoordeling;
            rijen.Add(rij);
        }

        Nummers = rijen;
        _map = rijen.ToDictionary(r => r.Id);
        Veranderd?.Invoke();
    }

    public TrackRij? Zoek(long id) => _map.GetValueOrDefault(id);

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
        foreach (var rij in Nummers)
        {
            if (!perBron.TryGetValue(rij.BronId, out var online) || rij.BronOnline == online)
                continue;
            rij.ZetBron(online);
            veranderd = true;
        }

        return veranderd;
    }

    void OpBeoordeling(TrackRij rij) => _db.ZetBeoordeling(rij.Id, rij.Beoordeling);
}
