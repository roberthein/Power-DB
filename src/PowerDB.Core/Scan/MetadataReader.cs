namespace PowerDB.Core;

public readonly record struct LeesResultaat(TrackDraft Draft, string? Fout);

public static class MetadataReader
{
    public static LeesResultaat Lees(string pad)
    {
        var info = new FileInfo(pad);
        try
        {
            using var bestand = TagLib.File.Create(pad);
            return new LeesResultaat(VanTags(info, bestand), null);
        }
        catch (Exception ex)
        {
            return new LeesResultaat(ZonderTags(info) with { ReadError = ex.Message }, ex.Message);
        }
    }

    static TrackDraft VanTags(FileInfo info, TagLib.File bestand)
    {
        var tag = bestand.Tag;
        var artiest = Schoon(tag.FirstPerformer);
        if (artiest.Length == 0)
            artiest = Schoon(tag.FirstAlbumArtist);
        if (artiest.Length == 0)
            artiest = Onbekend.Artiest;

        var albumArtiest = Schoon(tag.FirstAlbumArtist);
        if (albumArtiest.Length == 0)
            albumArtiest = artiest;

        var titel = Schoon(tag.Title);
        if (titel.Length == 0)
            titel = Path.GetFileNameWithoutExtension(info.Name);

        var hoes = HoesLezer.UitTags(bestand);
        int duur = 0;
        int? bitrate = null;
        int? sampleRate = null;
        int? kanalen = null;
        try
        {
            var eigenschappen = bestand.Properties;
            if (eigenschappen is not null)
            {
                duur = (int)Math.Clamp(eigenschappen.Duration.TotalMilliseconds, 0, int.MaxValue);
                bitrate = LeegAlsNul(eigenschappen.AudioBitrate);
                sampleRate = LeegAlsNul(eigenschappen.AudioSampleRate);
                kanalen = LeegAlsNul(eigenschappen.AudioChannels);
            }
        }
        catch (Exception ex)
        {
            return ZonderTags(info) with { ReadError = ex.Message, Title = titel, Artist = artiest, AlbumArtist = albumArtiest, Cover = hoes };
        }

        if (duur <= 0)
            duur = AudioDuur.Milliseconden(info.FullName, info.Exists ? info.Length : 0, bitrate);

        var jaar = tag.Year is > 0 and < 3000 ? (int)tag.Year : (int?)null;
        return new TrackDraft
        {
            FilePath = Paden.Sleutel(info.FullName),
            FolderPath = Paden.Sleutel(info.DirectoryName ?? info.FullName),
            FileName = info.Name,
            FileSize = info.Exists ? info.Length : 0,
            ModifiedUtc = Paden.Stempel(info.LastWriteTimeUtc),
            Format = AudioFormats.FormaatVan(info.Name),
            DurationMs = duur,
            Bitrate = bitrate,
            SampleRate = sampleRate,
            Channels = kanalen,
            Title = Knip(titel),
            Artist = Knip(artiest),
            AlbumArtist = Knip(albumArtiest),
            Album = Knip(AlbumNaam.Kies(Schoon(tag.Album), info.DirectoryName ?? "")),
            Genre = Knip(Schoon(tag.FirstGenre)),
            Year = jaar,
            TrackNumber = tag.Track == 0 ? null : (int)tag.Track,
            DiscNumber = tag.Disc == 0 ? null : (int)tag.Disc,
            Composer = Knip(Schoon(tag.FirstComposer)),
            Comment = Knip(Schoon(tag.Comment), 4000),
            ReadError = null,
            Cover = hoes
        };
    }

    static TrackDraft ZonderTags(FileInfo info) => new()
    {
        FilePath = Paden.Sleutel(info.FullName),
        FolderPath = Paden.Sleutel(info.DirectoryName ?? info.FullName),
        FileName = info.Name,
        FileSize = info.Exists ? info.Length : 0,
        ModifiedUtc = info.Exists ? Paden.Stempel(info.LastWriteTimeUtc) : "",
        Format = AudioFormats.FormaatVan(info.Name),
        DurationMs = AudioDuur.Milliseconden(info.FullName, info.Exists ? info.Length : 0, null),
        Title = Path.GetFileNameWithoutExtension(info.Name),
        Artist = Onbekend.Artiest,
        AlbumArtist = Onbekend.Artiest,
        Album = AlbumNaam.Kies("", info.DirectoryName ?? ""),
        Genre = ""
    };

    static string Schoon(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
            return "";
        return tekst.Replace("\0", "").Trim();
    }

    static string Knip(string tekst, int max = 2000) => tekst.Length <= max ? tekst : tekst[..max];

    static int? LeegAlsNul(int waarde) => waarde <= 0 ? null : waarde;
}

public static class HoesLezer
{
    public const int MaxBytes = 4_000_000;

    public static byte[]? Probeer(string pad)
    {
        if (!File.Exists(pad))
            return null;
        try
        {
            using var bestand = TagLib.File.Create(pad);
            return UitTags(bestand);
        }
        catch
        {
            return null;
        }
    }

    public static byte[]? UitTags(TagLib.File bestand)
    {
        try
        {
            var plaatjes = bestand.Tag.Pictures;
            if (plaatjes is null || plaatjes.Length == 0)
                return null;
            var plaat = plaatjes.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? plaatjes[0];
            var data = plaat.Data?.Data;
            return data is { Length: > 32 and <= MaxBytes } ? data : null;
        }
        catch
        {
            return null;
        }
    }
}
