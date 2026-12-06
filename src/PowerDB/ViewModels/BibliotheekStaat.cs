using PowerDB.Core;

namespace PowerDB.ViewModels;

public sealed class BibliotheekStaat
{
    readonly LibraryDatabase _db;
    readonly Dictionary<long, TrackRij> _map = [];

    public BibliotheekStaat(LibraryDatabase db) => _db = db;

    public LibraryDatabase Db => _db;

    public TrackRij? Zoek(long id) => Zorg(id);

    public TrackRij? Zorg(long id)
    {
        if (_map.TryGetValue(id, out var rij))
            return rij;
        var track = _db.LeesEen(id);
        if (track is null)
            return null;
        rij = new TrackRij(track);
        rij.Gewijzigd += OpBeoordeling;
        _map[id] = rij;
        return rij;
    }

    public void Leeg() => _map.Clear();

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

    void OpBeoordeling(TrackRij rij) => _db.ZetBeoordeling(rij.Id, rij.Beoordeling);
}
