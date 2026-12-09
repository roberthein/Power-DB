namespace PowerDB.Core;

public static class Onbekend
{
    public const string Artiest = "Onbekende artiest";
    public const string Album = "Onbekend album";
}

public sealed record TrackDraft
{
    public required string FilePath { get; init; }
    public required string FolderPath { get; init; }
    public required string FileName { get; init; }
    public long FileSize { get; init; }
    public required string ModifiedUtc { get; init; }
    public required string Format { get; init; }
    public int DurationMs { get; init; }
    public int? Bitrate { get; init; }
    public int? SampleRate { get; init; }
    public int? Channels { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string AlbumArtist { get; init; }
    public required string Album { get; init; }
    public required string Genre { get; init; }
    public int? Year { get; init; }
    public int? TrackNumber { get; init; }
    public int? DiscNumber { get; init; }
    public string Composer { get; init; } = "";
    public string Comment { get; init; } = "";
    public string? ReadError { get; init; }
    public byte[]? Cover { get; init; }
}

public sealed class Track
{
    public long Id { get; init; }
    public long SourceId { get; init; }
    public required string SourcePath { get; init; }
    public required string SourceLabel { get; init; }
    public bool? SourceAvailable { get; init; }
    public required string FilePath { get; init; }
    public required string FolderPath { get; init; }
    public required string FileName { get; init; }
    public long FileSize { get; init; }
    public required string ModifiedUtc { get; init; }
    public required string Format { get; init; }
    public int DurationMs { get; init; }
    public int? Bitrate { get; init; }
    public int? SampleRate { get; init; }
    public int? Channels { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string AlbumArtist { get; init; }
    public required string Album { get; init; }
    public required string Genre { get; init; }
    public int? Year { get; init; }
    public int? TrackNumber { get; init; }
    public int? DiscNumber { get; init; }
    public string Composer { get; init; } = "";
    public string Comment { get; init; } = "";
    public int Rating { get; init; }
    public int PlayCount { get; init; }
    public DateTime? LastPlayedUtc { get; init; }
    public DateTime DateAddedUtc { get; init; }
    public bool Missing { get; init; }
    public string? ReadError { get; init; }
    public string DiskName { get; init; } = "";
    public string DiskRoot { get; init; } = "";
    public long CoverId { get; init; }
    public bool IsAvailable => SourceAvailable == true && !Missing;
}

public sealed class SourceFolder
{
    public long Id { get; init; }
    public required string Path { get; init; }
    public required string Label { get; init; }
    public DateTime AddedUtc { get; init; }
    public DateTime? LastScanUtc { get; init; }
    public bool? Available { get; init; }
    public string DiskName { get; init; } = "";
    public string DiskRoot { get; init; } = "";
}

public sealed class Playlist
{
    public long Id { get; init; }
    public required string Name { get; init; }
    public DateTime CreatedUtc { get; init; }
    public int Count { get; init; }
}

public sealed record ScanIssue(long? SourceId, string FilePath, string Message, DateTime CreatedUtc);

public readonly record struct TrackPlek(long Id, string FilePath, bool Missing);

public readonly record struct Vingerafdruk(long Size, string ModifiedUtc, bool HadFout);

public readonly record struct DatabaseTotalen(long Records, long Nummers, long Albums, long Artiesten);

public sealed record TrackGegevens(string Titel, string Artiest, string Album, string Componist, string AlbumArtiest);

public sealed record DuplicateGroep<T>(string Artiest, string Titel, IReadOnlyList<T> Items);
