using System.Collections;
using System.Collections.Specialized;
using PowerDB.Core;

namespace PowerDB.ViewModels;

public sealed class TrackVenster : IList, IList<TrackRij>, INotifyCollectionChanged
{
    readonly BibliotheekStaat _staat;
    readonly long[] _ids;
    Dictionary<long, int>? _index;

    public TrackVenster(BibliotheekStaat staat, long[] ids)
    {
        _staat = staat;
        _ids = ids;
    }

    public long[] Ids => _ids;
    public int Count => _ids.Length;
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
            if (!_staat.Heeft(_ids[index]))
                _staat.ZorgVenster(_ids, Math.Max(0, index - 8), 48);
            return _staat.Zorg(_ids[index]) ?? throw new InvalidOperationException("Nummer ontbreekt in de database.");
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
        var index = IndexVan(id);
        return index < 0 ? null : this[index];
    }

    public int IndexOf(TrackRij item) => IndexVan(item.Id);

    public bool Contains(TrackRij item) => IndexOf(item) >= 0;

    public IEnumerator<TrackRij> GetEnumerator()
    {
        for (var i = 0; i < _ids.Length; i++)
            yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void CopyTo(TrackRij[] array, int arrayIndex)
    {
        for (var i = 0; i < _ids.Length; i++)
            array[arrayIndex + i] = this[i];
    }

    public void CopyTo(Array array, int index)
    {
        for (var i = 0; i < _ids.Length; i++)
            array.SetValue(this[i], index + i);
    }

    int IList.IndexOf(object? value) => value is TrackRij rij ? IndexOf(rij) : -1;

    bool IList.Contains(object? value) => value is TrackRij rij && Contains(rij);

    int IndexVan(long id)
    {
        _index ??= BouwIndex();
        return _index.TryGetValue(id, out var index) ? index : -1;
    }

    Dictionary<long, int> BouwIndex()
    {
        var map = new Dictionary<long, int>(_ids.Length);
        for (var i = 0; i < _ids.Length; i++)
            map[_ids[i]] = i;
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
