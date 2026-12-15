using System.Collections;
using System.Collections.Specialized;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public sealed class TrackVenster : IList, IList<TrackRij>, INotifyCollectionChanged
{
    readonly BibliotheekStaat _staat;
    readonly long[]? _ids;
    readonly int _totaal;
    readonly Func<int, int, IReadOnlyList<Track>>? _laad;
    readonly Func<long, int>? _positie;
    readonly Func<long[]>? _alleIds;
    Dictionary<long, int>? _index;
    TrackRij?[] _venster = [];
    int _start = -1;
    long[]? _idsCache;

    public TrackVenster(BibliotheekStaat staat, long[] ids)
    {
        _staat = staat;
        _ids = ids;
        _totaal = ids.Length;
    }

    public TrackVenster(
        BibliotheekStaat staat,
        int totaal,
        Func<int, int, IReadOnlyList<Track>> laad,
        Func<long, int> positie,
        Func<long[]> alleIds)
    {
        _staat = staat;
        _totaal = Math.Max(0, totaal);
        _laad = laad;
        _positie = positie;
        _alleIds = alleIds;
    }

    public long[] Ids => _ids ?? (_idsCache ??= _alleIds?.Invoke() ?? []);
    public int Count => _totaal;
    public bool IsReadOnly => true;
    public bool IsFixedSize => true;
    public bool IsSynchronized => false;
    public object SyncRoot => this;

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add { }
        remove { }
    }

    public TrackRij this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_totaal)
                throw new ArgumentOutOfRangeException(nameof(index));
            if (_ids is not null)
            {
                if (!_staat.Heeft(_ids[index]))
                    _staat.ZorgVenster(_ids, Math.Max(0, index - 8), 48);
                return _staat.Zorg(_ids[index]) ?? throw new InvalidOperationException("Nummer ontbreekt in de database.");
            }

            Zorg(index);
            return _venster[index - _start] ?? throw new InvalidOperationException("Nummer ontbreekt in de database.");
        }
        set => throw new NotSupportedException();
    }

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    public TrackRij? Zoek(long id)
    {
        if (_ids is not null)
        {
            var index = IndexVan(id);
            return index < 0 ? null : this[index];
        }

        var pos = _positie?.Invoke(id) ?? -1;
        if (pos < 0 || pos >= _totaal)
            return null;
        return this[pos];
    }

    public int IndexOf(TrackRij item)
    {
        if (_ids is not null)
            return IndexVan(item.Id);
        if (_start < 0)
            return -1;
        for (var i = 0; i < _venster.Length; i++)
        {
            if (_venster[i] is TrackRij rij && rij.Id == item.Id)
                return _start + i;
        }

        return -1;
    }

    public bool Contains(TrackRij item) => IndexOf(item) >= 0;

    public IEnumerator<TrackRij> GetEnumerator()
    {
        if (_ids is not null)
        {
            for (var i = 0; i < _ids.Length; i++)
                yield return this[i];
            yield break;
        }

        if (_start < 0 || _totaal == 0)
            yield break;
        for (var i = 0; i < _venster.Length; i++)
        {
            if (_venster[i] is TrackRij rij)
                yield return rij;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void CopyTo(TrackRij[] array, int arrayIndex)
    {
        var n = _ids?.Length ?? (_start < 0 ? 0 : _venster.Length);
        for (var i = 0; i < n; i++)
            array[arrayIndex + i] = _ids is not null ? this[i] : _venster[i]!;
    }

    public void CopyTo(Array array, int index)
    {
        if (_ids is not null)
        {
            for (var i = 0; i < _ids.Length; i++)
                array.SetValue(this[i], index + i);
            return;
        }

        for (var i = 0; i < _venster.Length; i++)
        {
            if (_venster[i] is TrackRij rij)
                array.SetValue(rij, index + i);
        }
    }

    int IList.IndexOf(object? value) => value is TrackRij rij ? IndexOf(rij) : -1;

    bool IList.Contains(object? value) => value is TrackRij rij && Contains(rij);

    void Zorg(int index)
    {
        if (_start >= 0 && index >= _start && index < _start + _venster.Length && _venster[index - _start] is not null)
            return;
        var start = Math.Max(0, index - 16);
        var aantal = Math.Min(48, _totaal - start);
        var tracks = _laad!(start, aantal);
        var rijen = new TrackRij?[aantal];
        for (var i = 0; i < tracks.Count && i < aantal; i++)
            rijen[i] = _staat.Plaats(tracks[i]);
        _start = start;
        _venster = rijen;
    }

    int IndexVan(long id)
    {
        _index ??= BouwIndex();
        return _index.TryGetValue(id, out var index) ? index : -1;
    }

    Dictionary<long, int> BouwIndex()
    {
        var ids = _ids ?? [];
        var map = new Dictionary<long, int>(ids.Length);
        for (var i = 0; i < ids.Length; i++)
            map[ids[i]] = i;
        return map;
    }

    public void Add(TrackRij item) => throw new NotSupportedException();
    public void Clear() => throw new NotSupportedException();
    public void Insert(int index, TrackRij item) => throw new NotSupportedException();
    public bool Remove(TrackRij item) => throw new NotSupportedException();
    public void RemoveAt(int index) => throw new NotSupportedException();
    int IList.Add(object? value) => throw new NotSupportedException();
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
}
