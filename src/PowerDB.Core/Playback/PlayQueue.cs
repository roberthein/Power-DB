namespace PowerDB.Core;

public enum RepeatMode
{
    Off,
    One,
    All
}

public sealed class PlayQueue
{
    readonly List<long> _ids = [];
    int _index = -1;

    public IReadOnlyList<long> Ids => _ids;
    public int Index => _index;
    public int Count => _ids.Count;
    public RepeatMode Repeat { get; set; } = RepeatMode.Off;
    public bool Shuffle { get; private set; }
    public bool AtStart => _index <= 0;
    public long? Current => _index >= 0 && _index < _ids.Count ? _ids[_index] : null;

    public void SetShuffle(bool on)
    {
        if (Shuffle == on)
            return;
        Shuffle = on;
        if (on && Current is not null)
            ShuffleRest();
    }

    public void Play(IReadOnlyList<long> ids, int start)
    {
        _ids.Clear();
        if (ids.Count == 0)
        {
            _index = -1;
            return;
        }

        _ids.AddRange(ids);
        _index = Math.Clamp(start, 0, _ids.Count - 1);
        if (Shuffle)
            ShuffleRest();
    }

    public void Enqueue(IReadOnlyList<long> ids) => _ids.AddRange(ids);

    public void EnqueueNext(IReadOnlyList<long> ids)
    {
        var plek = _index < 0 ? 0 : Math.Min(_index + 1, _ids.Count);
        _ids.InsertRange(plek, ids);
    }

    public long? StartOrResume()
    {
        if (_ids.Count == 0)
            return null;
        if (_index < 0)
            _index = 0;
        return _ids[_index];
    }

    public long? Advance(bool fromUser)
    {
        if (_ids.Count == 0 || _index < 0)
            return null;
        if (!fromUser && Repeat == RepeatMode.One)
            return _ids[_index];
        if (_index + 1 < _ids.Count)
        {
            _index++;
            return _ids[_index];
        }

        if (Repeat == RepeatMode.All)
        {
            _index = 0;
            return _ids[_index];
        }

        return null;
    }

    public long? Previous()
    {
        if (_ids.Count == 0 || _index < 0)
            return null;
        if (_index > 0)
        {
            _index--;
            return _ids[_index];
        }

        if (Repeat == RepeatMode.All)
        {
            _index = _ids.Count - 1;
            return _ids[_index];
        }

        return _ids[_index];
    }

    public long? Jump(int index)
    {
        if (index < 0 || index >= _ids.Count)
            return null;
        _index = index;
        return _ids[_index];
    }

    public long? RemoveAt(int index)
    {
        if (index < 0 || index >= _ids.Count)
            return Current;

        var huidige = index == _index;
        _ids.RemoveAt(index);
        if (_ids.Count == 0)
        {
            _index = -1;
            return null;
        }

        if (index < _index)
            _index--;
        else if (huidige && _index >= _ids.Count)
            _index = _ids.Count - 1;
        return Current;
    }

    public void Clear()
    {
        _ids.Clear();
        _index = -1;
    }

    void ShuffleRest()
    {
        if (_index < 0 || _index >= _ids.Count)
            return;

        var huidig = _ids[_index];
        var rest = new List<long>(_ids.Count - 1);
        for (var i = 0; i < _ids.Count; i++)
        {
            if (i != _index)
                rest.Add(_ids[i]);
        }

        for (var i = rest.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (rest[i], rest[j]) = (rest[j], rest[i]);
        }

        _ids.Clear();
        _ids.Add(huidig);
        _ids.AddRange(rest);
        _index = 0;
    }
}
