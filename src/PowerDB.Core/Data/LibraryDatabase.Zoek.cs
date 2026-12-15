using System.Globalization;
using Microsoft.Data.Sqlite;

namespace PowerDB.Core;

public readonly record struct NummerVenster(long[] Ids, int Totaal, bool Afgekapt, bool IndexBezig);

public readonly record struct NummerOverzicht(int Totaal, int Zichtbaar, bool Afgekapt, bool IndexBezig);

public readonly record struct NummerTelling(long Nummers, long Albums, long Artiesten, bool Volledig, bool Smal);

public sealed record GroepInfo(
    string Soort,
    string Sleutel,
    string Sleutel2,
    long BronId,
    string Titel,
    string Subtitel,
    int Aantal,
    int Extra,
    long DuurMs,
    long CoverId,
    string? Pad);

public sealed record GroepLading(IReadOnlyList<GroepInfo> Groepen, int Totaal, bool IndexBezig);

public sealed partial class LibraryDatabase
{
    public const int ZoekPlafond = 20_000;
    const int AlbumPlafond = 480;
    const int GroepPlafond = 8_000;
    const int DuplicaatPlafond = 500;
    const int SyncIndexGrens = 8_000;
    const int IndexBlok = 4_000;

    long[]? _lijstIds;
    string? _lijstSleutel;
    int _lijstGeneratie;
    int _indexBezig;
    int _indexStaat = -1;
    const int TelGrens = 8_000;

    public bool ZoekindexKlaar => IndexKlaarBinnen();

    public void BouwZoekindex()
    {
        if (Interlocked.CompareExchange(ref _indexBezig, 1, 0) != 0)
            return;
        try
        {
            if (ZoekindexKlaar)
                return;
            VulZoekindex();
            lock (_poort)
                IndexKlaarBinnen();
        }
        finally
        {
            Interlocked.Exchange(ref _indexBezig, 0);
        }
    }

    public DatabaseTotalen TotalenVoorZoek(string? zoek)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new DatabaseTotalen(0, 0, 0, 0);
            if (stand != ZoekStand.Termen || match is null)
                return Totalen();
            using var cmd = OpdrachtLees("""
                SELECT
                    COUNT(*),
                    COUNT(DISTINCT CASE WHEN t.album <> '' THEN t.album END),
                    COUNT(DISTINCT CASE WHEN t.artist <> '' THEN t.artist END)
                FROM tracks t
                JOIN tracks_fts ON tracks_fts.rowid = t.id
                WHERE tracks_fts MATCH $m
                """);
            cmd.Parameters.AddWithValue("$m", match);
            using var lezer = cmd.ExecuteReader();
            lezer.Read();
            var nummers = lezer.GetInt64(0);
            return new DatabaseTotalen(nummers, nummers, lezer.GetInt64(1), lezer.GetInt64(2));
        }
    }

    public NummerTelling TelNummers(string? zoek)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new NummerTelling(0, 0, 0, true, true);
            if (stand != ZoekStand.Termen || match is null)
            {
                var totaal = Totalen();
                return new NummerTelling(totaal.Nummers, totaal.Albums, totaal.Artiesten, true, true);
            }

            var cmd = Voorbereid("SELECT count(*) FROM tracks_fts WHERE tracks_fts MATCH $m");
            cmd.Parameters.AddWithValue("$m", match);
            var n = AlsLang(cmd.ExecuteScalar());
            return new NummerTelling(n, -1, -1, false, n <= TelGrens);
        }
    }

    public NummerOverzicht Overzicht(string? zoek)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new NummerOverzicht(0, 0, false, false);
            if (stand == ZoekStand.Bezig)
                return new NummerOverzicht(0, 0, false, true);
            if (stand == ZoekStand.Alles)
            {
                using var tel = OpdrachtLees("SELECT COUNT(*) FROM tracks");
                var n = AlsInt(tel.ExecuteScalar());
                return new NummerOverzicht(n, n, false, false);
            }

            var cmd = Voorbereid("SELECT count(*) FROM tracks_fts WHERE tracks_fts MATCH $m");
            cmd.Parameters.AddWithValue("$m", match);
            var totaal = AlsInt(cmd.ExecuteScalar());
            var zichtbaar = Math.Min(totaal, ZoekPlafond);
            return new NummerOverzicht(totaal, zichtbaar, totaal > zichtbaar, false);
        }
    }

    public Track[] LeesRijen(string? zoek, string kolom, bool af, int eerste, int aantal)
    {
        if (aantal <= 0 || eerste < 0)
            return [];
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand is ZoekStand.Niets or ZoekStand.Bezig)
                return [];
            if (stand == ZoekStand.Termen)
            {
                if (eerste >= ZoekPlafond)
                    return [];
                aantal = Math.Min(aantal, ZoekPlafond - eerste);
            }

            var order = stand == ZoekStand.Termen && kolom == "standaard"
                ? "tracks_fts.rank"
                : SorteerSql(kolom, af);
            var sql = stand == ZoekStand.Alles
                ? $"{TrackSql} ORDER BY {order} LIMIT $n OFFSET $o"
                : $"{TrackVanFts} WHERE tracks_fts MATCH $m ORDER BY {order} LIMIT $n OFFSET $o";
            var cmd = Voorbereid(sql);
            if (match is not null)
                cmd.Parameters.AddWithValue("$m", match);
            cmd.Parameters.AddWithValue("$n", aantal);
            cmd.Parameters.AddWithValue("$o", eerste);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<Track>(aantal);
            while (lezer.Read())
                lijst.Add(LeesTrack(lezer));
            return lijst.ToArray();
        }
    }

    public int Positie(long id, string? zoek, string kolom, bool af)
    {
        if (!string.IsNullOrWhiteSpace(zoek) || (kolom.Length > 0 && kolom != "standaard"))
        {
            var ids = ZoekNummers(zoek, kolom, af).Ids;
            for (var i = 0; i < ids.Length; i++)
            {
                if (ids[i] == id)
                    return i;
            }

            return -1;
        }

        lock (_leesPoort)
        {
            using var sel = OpdrachtLees("SELECT sorteer FROM tracks WHERE id = $id");
            sel.Parameters.AddWithValue("$id", id);
            if (sel.ExecuteScalar() is not string sleutel)
                return -1;
            var sql = af
                ? "SELECT COUNT(*) FROM tracks WHERE sorteer > $s OR (sorteer = $s AND id > $id)"
                : "SELECT COUNT(*) FROM tracks WHERE sorteer < $s OR (sorteer = $s AND id < $id)";
            var cmd = Voorbereid(sql);
            cmd.Parameters.AddWithValue("$s", sleutel);
            cmd.Parameters.AddWithValue("$id", id);
            return AlsInt(cmd.ExecuteScalar());
        }
    }

    public IReadOnlyList<Track> LeesVeel(IReadOnlyList<long> ids)
    {
        if (ids.Count == 0)
            return [];
        lock (_leesPoort)
        {
            var namen = new string[ids.Count];
            for (var i = 0; i < namen.Length; i++)
                namen[i] = "$v" + i;
            using var cmd = OpdrachtLees(TrackSql + " WHERE t.id IN (" + string.Join(", ", namen) + ")");
            for (var i = 0; i < ids.Count; i++)
                cmd.Parameters.AddWithValue(namen[i], ids[i]);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<Track>(ids.Count);
            while (lezer.Read())
                lijst.Add(LeesTrack(lezer));
            return lijst;
        }
    }

    public NummerVenster ZoekNummers(string? zoek, string kolom, bool af)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new NummerVenster([], 0, false, false);
            if (stand == ZoekStand.Bezig)
                return new NummerVenster([], 0, false, true);
            if (stand == ZoekStand.Alles)
            {
                var alles = GesorteerdeIdsBinnen(kolom, af);
                return new NummerVenster(alles, alles.Length, false, false);
            }

            using var tel = OpdrachtLees("SELECT count(*) FROM tracks_fts WHERE tracks_fts MATCH $m");
            tel.Parameters.AddWithValue("$m", match);
            var totaal = AlsInt(tel.ExecuteScalar());
            var order = kolom == "standaard" ? "tracks_fts.rank" : SorteerSql(kolom, af);
            using var cmd = OpdrachtLees($"""
                SELECT t.id
                FROM tracks_fts
                JOIN tracks t ON t.id = tracks_fts.rowid
                JOIN sources s ON s.id = t.source_id
                WHERE tracks_fts MATCH $m
                ORDER BY {order}
                LIMIT {ZoekPlafond}
                """);
            cmd.Parameters.AddWithValue("$m", match);
            var ids = LeesIdLijst(cmd);
            return new NummerVenster(ids, totaal, totaal > ids.Length, false);
        }
    }

    public Track? LeesEen(long id)
    {
        lock (_leesPoort)
        {
            using var cmd = OpdrachtLees(TrackSql + " WHERE t.id = $id");
            cmd.Parameters.AddWithValue("$id", id);
            using var lezer = cmd.ExecuteReader();
            return lezer.Read() ? LeesTrack(lezer) : null;
        }
    }

    public GroepLading ZoekAlbums(string? zoek) =>
        ZoekGegroepeerd(zoek, AlbumKern, AlbumZoekKern, LeesAlbum, AlbumPlafond);

    public GroepLading ZoekArtiesten(string? zoek) =>
        ZoekGegroepeerd(zoek, ArtiestKern, ArtiestZoekKern, LeesArtiest, GroepPlafond);

    public GroepLading ZoekGenres(string? zoek) =>
        ZoekGegroepeerd(zoek, GenreKern, GenreZoekKern, LeesGenre, GroepPlafond);

    public GroepLading ZoekMappen(string? zoek) =>
        ZoekGegroepeerd(zoek, MapKern, MapZoekKern, LeesMap, GroepPlafond);

    public GroepLading ZoekDuplicaten(string? zoek) =>
        ZoekGegroepeerd(zoek, DuplicaatKern, DuplicaatZoekKern, LeesDuplicaat, DuplicaatPlafond, onbekend: true);

    public GroepLading ZoekSelecties(string? zoek)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new GroepLading([], 0, false);

            var lijst = new List<GroepInfo>();
            void Voeg(string code, string titel, string sub, string where)
            {
                var naamPast = Zoeker.Past(zoek, titel, sub);
                if (stand == ZoekStand.Bezig && !naamPast)
                    return;
                if (stand == ZoekStand.Termen && !naamPast && Tel(where, match) == 0)
                    return;
                lijst.Add(new GroepInfo("selectie", code, "", 0, titel, sub, Tel(where, null), 0, 0, 0, null));
            }

            Voeg("vijf", "Vijf sterren", "Beoordeling 5", "t.rating = 5");
            Voeg("nooit", "Nooit afgespeeld", "Nog geen afspeelbeurt", "t.play_count = 0");
            Voeg("recent", "Onlangs toegevoegd", "De laatste 90 dagen", "t.date_added_utc >= $grens");
            Voeg("hier", "Op deze schijf", "Nu bereikbaar", "t.missing = 0 AND COALESCE(s.available, 0) = 1");
            Voeg("mist", "Ontbrekend", "Niet bereikbaar", "t.missing = 1 OR COALESCE(s.available, 0) = 0");

            using var schijven = OpdrachtLees("""
                SELECT COALESCE(NULLIF(trim(s.disk_name), ''), s.label) AS naam,
                       MAX(CASE WHEN s.available = 1 THEN 1 ELSE 0 END),
                       COUNT(*)
                FROM tracks t
                JOIN sources s ON s.id = t.source_id
                GROUP BY naam
                ORDER BY naam COLLATE NOCASE
                """);
            using (var lezer = schijven.ExecuteReader())
            {
                while (lezer.Read())
                {
                    var naam = lezer.GetString(0);
                    var online = lezer.GetInt64(1) == 1;
                    var aantal = AlsInt(lezer.GetValue(2));
                    var sub = online ? "Aangesloten" : "Niet aangesloten";
                    var naamPast = Zoeker.Past(zoek, naam, sub);
                    if (stand == ZoekStand.Bezig && !naamPast)
                        continue;
                    if (stand == ZoekStand.Termen
                        && !naamPast
                        && Tel("COALESCE(NULLIF(trim(s.disk_name), ''), s.label) = $s", match, ("$s", naam)) == 0)
                        continue;
                    lijst.Add(new GroepInfo("selectie", naam, "schijf", 0, naam, sub, aantal, 0, 0, 0, null));
                }
            }

            return new GroepLading(lijst, lijst.Count, stand == ZoekStand.Bezig);
        }
    }

    public long[] IdsVan(string soort, string sleutel, string sleutel2, long bronId, string? zoek, bool alles, string kolom, bool af)
    {
        lock (_leesPoort)
        {
            string? match = null;
            if (!alles)
            {
                var (stand, termen) = LeesStand(zoek);
                if (stand is ZoekStand.Niets or ZoekStand.Bezig)
                    return [];
                match = termen;
            }

            var (where, pars) = soort switch
            {
                "album" => ("t.album_artist = $s AND t.album = $s2", new (string, object)[] { ("$s", sleutel), ("$s2", sleutel2) }),
                "artiest" => ("t.artist = $s", new (string, object)[] { ("$s", sleutel) }),
                "genre" => ("CASE WHEN trim(t.genre) = '' THEN 'Zonder genre' ELSE t.genre END = $s", new (string, object)[] { ("$s", sleutel) }),
                "map" => ("t.folder_path = $s AND t.source_id = $b", new (string, object)[] { ("$s", sleutel), ("$b", bronId) }),
                "duplicaat" => ("lower(t.artist) = lower($s) AND lower(trim(t.title)) = lower($s2)", new (string, object)[] { ("$s", sleutel), ("$s2", sleutel2) }),
                "selectie" => SelectieFilter(sleutel, sleutel2),
                _ => ("1 = 0", Array.Empty<(string, object)>())
            };
            return LeesIds(where, pars, match, kolom, af);
        }
    }

    public HashSet<long> AfspeellijstenMet(string? zoek)
    {
        lock (_poort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand != ZoekStand.Termen)
                return [];
            using var cmd = Opdracht("""
                SELECT DISTINCT pt.playlist_id
                FROM playlist_tracks pt
                JOIN tracks_fts ON tracks_fts.rowid = pt.track_id
                WHERE tracks_fts MATCH $m
                """);
            cmd.Parameters.AddWithValue("$m", match);
            using var lezer = cmd.ExecuteReader();
            var ids = new HashSet<long>();
            while (lezer.Read())
                ids.Add(lezer.GetInt64(0));
            return ids;
        }
    }

    public long[] AfspeellijstIdsVoor(long playlistId, string? zoek, bool alles)
    {
        if (alles)
            return [.. AfspeellijstIds(playlistId)];

        lock (_poort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand is ZoekStand.Alles or ZoekStand.Bezig)
                return [.. IdsBinnen(playlistId)];
            if (stand == ZoekStand.Niets)
                return [];
            using var cmd = Opdracht("""
                SELECT pt.track_id
                FROM playlist_tracks pt
                JOIN tracks_fts ON tracks_fts.rowid = pt.track_id
                WHERE pt.playlist_id = $p AND tracks_fts MATCH $m
                ORDER BY pt.position, pt.track_id
                """);
            cmd.Parameters.AddWithValue("$p", playlistId);
            cmd.Parameters.AddWithValue("$m", match);
            return LeesIdLijst(cmd);
        }
    }

    void MaakZoekindex()
    {
        using (var cmd = Opdracht("""
            CREATE VIRTUAL TABLE IF NOT EXISTS tracks_fts USING fts5(
                title, artist, album_artist, album, genre, composer,
                file_name, file_path, audio, bron,
                tokenize = 'unicode61 remove_diacritics 2'
            );

            CREATE TRIGGER IF NOT EXISTS tracks_fts_ai AFTER INSERT ON tracks BEGIN
                INSERT INTO tracks_fts(
                    rowid, title, artist, album_artist, album, genre, composer,
                    file_name, file_path, audio, bron)
                VALUES (
                    new.id, new.title, new.artist, new.album_artist, new.album, new.genre, new.composer,
                    new.file_name, new.file_path, new.format,
                    (SELECT label FROM sources WHERE id = new.source_id));
            END;

            CREATE TRIGGER IF NOT EXISTS tracks_fts_ad AFTER DELETE ON tracks BEGIN
                DELETE FROM tracks_fts WHERE rowid = old.id;
            END;

            CREATE TRIGGER IF NOT EXISTS tracks_fts_au
            AFTER UPDATE OF title, artist, album_artist, album, genre, composer, file_name, folder_path, file_path, format
            ON tracks BEGIN
                DELETE FROM tracks_fts WHERE rowid = old.id;
                INSERT INTO tracks_fts(
                    rowid, title, artist, album_artist, album, genre, composer,
                    file_name, file_path, audio, bron)
                VALUES (
                    new.id, new.title, new.artist, new.album_artist, new.album, new.genre, new.composer,
                    new.file_name, new.file_path, new.format,
                    (SELECT label FROM sources WHERE id = new.source_id));
            END;

            CREATE INDEX IF NOT EXISTS idx_tracks_album_artiest ON tracks(album_artist, album);
            CREATE INDEX IF NOT EXISTS idx_tracks_artiest_titel ON tracks(artist, title);
            CREATE INDEX IF NOT EXISTS idx_tracks_map ON tracks(source_id, folder_path);
            PRAGMA user_version = 5;
            """))
            cmd.ExecuteNonQuery();

        if (AantalTracks() <= SyncIndexGrens)
            VulZoekindex();
    }

    void VulZoekindex()
    {
        var laatste = 0L;
        while (VolgendeBlok(ref laatste, true))
        {
        }

        laatste = 0;
        while (VolgendeBlok(ref laatste, false))
        {
        }
    }

    bool VolgendeBlok(ref long laatste, bool cursor)
    {
        var n = 0;
        var nieuw = laatste;
        var vanaf = laatste;
        lock (_poort)
            Transactie(() =>
            {
                var filter = cursor ? "AND t.id > $laatste" : "";
                using var cmd = Opdracht($"""
                    INSERT INTO tracks_fts(
                        rowid, title, artist, album_artist, album, genre, composer,
                        file_name, file_path, audio, bron)
                    SELECT t.id, t.title, t.artist, t.album_artist, t.album, t.genre, t.composer,
                           t.file_name, t.file_path, t.format, s.label
                    FROM tracks t
                    JOIN sources s ON s.id = t.source_id
                    WHERE NOT EXISTS (SELECT 1 FROM tracks_fts WHERE tracks_fts.rowid = t.id)
                    {filter}
                    ORDER BY t.id
                    LIMIT {IndexBlok}
                    RETURNING rowid
                    """);
                if (cursor)
                    cmd.Parameters.AddWithValue("$laatste", vanaf);
                using var lezer = cmd.ExecuteReader();
                while (lezer.Read())
                {
                    nieuw = lezer.GetInt64(0);
                    n++;
                }
            });
        if (n == 0)
            return false;
        laatste = nieuw;
        return true;
    }

    void InvalideerLijst()
    {
        Interlocked.Increment(ref _lijstGeneratie);
        _lijstIds = null;
        _lijstSleutel = null;
        Volatile.Write(ref _totalenDoos, null);
    }

    void InvalideerVolgorde()
    {
        Interlocked.Increment(ref _lijstGeneratie);
        _lijstIds = null;
        _lijstSleutel = null;
    }

    bool IndexKlaarBinnen()
    {
        if (_indexStaat == 1)
            return true;
        lock (_leesPoort)
        {
            if (_indexStaat == 1)
                return true;
            if (_lees is null)
                return false;
            using var tracks = OpdrachtLees("SELECT COUNT(*) FROM tracks");
            using var fts = OpdrachtLees("SELECT COUNT(*) FROM tracks_fts");
            var klaar = AlsLang(tracks.ExecuteScalar()) == AlsLang(fts.ExecuteScalar());
            if (klaar)
                _indexStaat = 1;
            return klaar;
        }
    }

    int AantalTracks()
    {
        using var cmd = Opdracht("SELECT COUNT(*) FROM tracks");
        return AlsInt(cmd.ExecuteScalar());
    }

    long[] GesorteerdeIdsBinnen(string kolom, bool af)
    {
        var sleutel = kolom + (af ? "|1" : "|0");
        if (_lijstIds is not null && _lijstSleutel == sleutel)
            return _lijstIds;
        var generatie = Volatile.Read(ref _lijstGeneratie);
        using var cmd = OpdrachtLees($"""
            SELECT t.id
            FROM tracks t
            JOIN sources s ON s.id = t.source_id
            ORDER BY {SorteerSql(kolom, af)}
            """);
        var ids = LeesIdLijst(cmd);
        if (Volatile.Read(ref _lijstGeneratie) == generatie)
        {
            _lijstIds = ids;
            _lijstSleutel = sleutel;
        }

        return ids;
    }

    GroepLading ZoekGegroepeerd(
        string? zoek,
        string kern,
        string zoekKern,
        Func<SqliteDataReader, GroepInfo> lees,
        int limiet,
        bool onbekend = false)
    {
        lock (_leesPoort)
        {
            var (stand, match) = LeesStand(zoek);
            if (stand == ZoekStand.Niets)
                return new GroepLading([], 0, false);
            if (stand == ZoekStand.Bezig)
                return new GroepLading([], 0, true);
            return LeesGroepen(stand == ZoekStand.Termen ? zoekKern : kern, lees, limiet, match, onbekend);
        }
    }

    GroepLading LeesGroepen(string kern, Func<SqliteDataReader, GroepInfo> lees, int limiet, string? match, bool onbekend)
    {
        using var tel = OpdrachtLees($"SELECT COUNT(*) FROM ({kern})");
        Bind(tel, match, onbekend);
        var totaal = AlsInt(tel.ExecuteScalar());
        using var cmd = OpdrachtLees($"{kern} LIMIT {limiet}");
        Bind(cmd, match, onbekend);
        using var lezer = cmd.ExecuteReader();
        var lijst = new List<GroepInfo>();
        while (lezer.Read())
            lijst.Add(lees(lezer));
        return new GroepLading(lijst, totaal, false);
    }

    static void Bind(SqliteCommand cmd, string? match, bool onbekend)
    {
        if (match is not null)
            cmd.Parameters.AddWithValue("$m", match);
        if (onbekend)
            cmd.Parameters.AddWithValue("$onbekend", Onbekend.Artiest.ToLowerInvariant());
    }

    int Tel(string where, string? match, params (string Naam, object Waarde)[] extra)
    {
        var sql = match is null
            ? $"SELECT COUNT(*) FROM tracks t JOIN sources s ON s.id = t.source_id WHERE {where}"
            : $"""
                SELECT COUNT(*)
                FROM tracks_fts
                JOIN tracks t ON t.id = tracks_fts.rowid
                JOIN sources s ON s.id = t.source_id
                WHERE tracks_fts MATCH $m AND ({where})
                """;
        using var cmd = OpdrachtLees(sql);
        if (match is not null)
            cmd.Parameters.AddWithValue("$m", match);
        if (where.Contains("$grens", StringComparison.Ordinal))
            cmd.Parameters.AddWithValue("$grens", Tijd(DateTime.UtcNow.AddDays(-90)));
        foreach (var (naam, waarde) in extra)
            cmd.Parameters.AddWithValue(naam, waarde);
        return AlsInt(cmd.ExecuteScalar());
    }

    long[] LeesIds(string where, IReadOnlyList<(string Naam, object Waarde)> pars, string? match, string kolom, bool af)
    {
        var order = match is not null && kolom == "standaard" ? "tracks_fts.rank" : SorteerSql(kolom, af);
        var sql = match is null
            ? $"""
                SELECT t.id
                FROM tracks t
                JOIN sources s ON s.id = t.source_id
                WHERE {where}
                ORDER BY {order}
                """
            : $"""
                SELECT t.id
                FROM tracks_fts
                JOIN tracks t ON t.id = tracks_fts.rowid
                JOIN sources s ON s.id = t.source_id
                WHERE tracks_fts MATCH $m AND ({where})
                ORDER BY {order}
                """;
        using var cmd = OpdrachtLees(sql);
        if (match is not null)
            cmd.Parameters.AddWithValue("$m", match);
        if (where.Contains("$grens", StringComparison.Ordinal))
            cmd.Parameters.AddWithValue("$grens", Tijd(DateTime.UtcNow.AddDays(-90)));
        foreach (var (naam, waarde) in pars)
            cmd.Parameters.AddWithValue(naam, waarde);
        return LeesIdLijst(cmd);
    }

    (string Where, (string, object)[] Pars) SelectieFilter(string sleutel, string sleutel2)
    {
        if (sleutel2 == "schijf")
            return ("COALESCE(NULLIF(trim(s.disk_name), ''), s.label) = $s", [("$s", sleutel)]);
        return sleutel switch
        {
            "vijf" => ("t.rating = 5", []),
            "nooit" => ("t.play_count = 0", []),
            "recent" => ("t.date_added_utc >= $grens", []),
            "hier" => ("t.missing = 0 AND COALESCE(s.available, 0) = 1", []),
            "mist" => ("t.missing = 1 OR COALESCE(s.available, 0) = 0", []),
            _ => ("1 = 0", [])
        };
    }

    static long[] LeesIdLijst(SqliteCommand cmd)
    {
        using var lezer = cmd.ExecuteReader();
        var lijst = new List<long>();
        while (lezer.Read())
            lijst.Add(lezer.GetInt64(0));
        return lijst.ToArray();
    }

    static string SorteerSql(string kolom, bool af)
    {
        var dir = af ? "DESC" : "ASC";
        return kolom switch
        {
            "titel" => $"t.title COLLATE NOCASE {dir}, t.id",
            "artiest" => $"t.artist COLLATE NOCASE {dir}, t.title COLLATE NOCASE, t.id",
            "album" => $"t.album COLLATE NOCASE {dir}, t.title COLLATE NOCASE, t.id",
            "genre" => $"t.genre COLLATE NOCASE {dir}, t.title COLLATE NOCASE, t.id",
            "formaat" => $"t.format COLLATE NOCASE {dir}, t.title COLLATE NOCASE, t.id",
            "locatie" => $"t.file_name COLLATE NOCASE {dir}, t.file_path COLLATE NOCASE, t.id",
            "duur" => $"t.duration_ms {dir}, t.id",
            "beoordeling" => $"t.rating {dir}, t.title COLLATE NOCASE, t.id",
            "afspeelbeurten" => $"t.play_count {dir}, t.title COLLATE NOCASE, t.id",
            "componist" => $"t.composer COLLATE NOCASE {dir}, t.title COLLATE NOCASE, t.id",
            "cd" => $"COALESCE(t.disc_number, 0) {dir}, t.title COLLATE NOCASE, t.id",
            "nummer" => $"COALESCE(t.disc_number, 0) {dir}, COALESCE(t.track_number, 0) {dir}, t.title COLLATE NOCASE {dir}, t.id",
            "toegevoegd" => $"t.date_added_utc {dir}, t.id",
            "jaar" => $"t.year IS NULL, t.year {dir}, t.id",
            "laatst" => $"t.last_played_utc IS NULL, t.last_played_utc {dir}, t.id",
            "status" => $"t.missing {dir}, COALESCE(s.available, 0) {dir}, t.title COLLATE NOCASE, t.id",
            _ => af ? "t.sorteer DESC, t.id DESC" : "t.sorteer, t.id"
        };
    }

    (ZoekStand Stand, string? Match) LeesStand(string? zoek)
    {
        if (Zoektaal.IsLeeg(zoek))
            return (ZoekStand.Alles, null);
        var match = Zoektaal.Match(zoek);
        if (string.IsNullOrEmpty(match))
            return (ZoekStand.Niets, null);
        if (!IndexKlaarBinnen())
            return (ZoekStand.Bezig, null);
        return (ZoekStand.Termen, match);
    }

    static GroepInfo LeesAlbum(SqliteDataReader lezer) => new(
        "album",
        lezer.GetString(0),
        lezer.GetString(1),
        0,
        lezer.GetString(1),
        lezer.GetString(0),
        AlsInt(lezer.GetValue(2)),
        0,
        lezer.GetInt64(3),
        lezer.GetInt64(4),
        lezer.IsDBNull(5) ? null : lezer.GetString(5));

    static GroepInfo LeesArtiest(SqliteDataReader lezer) => new(
        "artiest",
        lezer.GetString(0),
        "",
        0,
        lezer.GetString(0),
        "",
        AlsInt(lezer.GetValue(1)),
        AlsInt(lezer.GetValue(2)),
        lezer.GetInt64(3),
        0,
        null);

    static GroepInfo LeesGenre(SqliteDataReader lezer) => new(
        "genre",
        lezer.GetString(0),
        "",
        0,
        lezer.GetString(0),
        "",
        AlsInt(lezer.GetValue(1)),
        0,
        lezer.GetInt64(2),
        0,
        null);

    static GroepInfo LeesMap(SqliteDataReader lezer)
    {
        var pad = lezer.GetString(0);
        return new GroepInfo(
            "map",
            pad,
            "",
            lezer.GetInt64(1),
            PadNaam(pad),
            pad,
            AlsInt(lezer.GetValue(2)),
            0,
            lezer.GetInt64(3),
            0,
            null);
    }

    static GroepInfo LeesDuplicaat(SqliteDataReader lezer) => new(
        "duplicaat",
        lezer.GetString(0),
        lezer.GetString(1),
        0,
        lezer.GetString(1),
        lezer.GetString(0),
        AlsInt(lezer.GetValue(2)),
        0,
        0,
        lezer.GetInt64(3),
        lezer.IsDBNull(4) ? null : lezer.GetString(4));

    static string PadNaam(string pad)
    {
        var naam = Path.GetFileName(pad.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(naam) ? pad : naam;
    }

    static int AlsInt(object? waarde)
    {
        var n = AlsLang(waarde);
        return n > int.MaxValue ? int.MaxValue : (int)n;
    }

    static long AlsLang(object? waarde) =>
        Convert.ToInt64(waarde, CultureInfo.InvariantCulture);

    const string AlbumKern = """
        SELECT album_artist, album, aantal, duur_ms, cover_id, pad
        FROM som_album
        ORDER BY album_artist COLLATE NOCASE, album COLLATE NOCASE
        """;

    const string AlbumZoekKern = """
        WITH hit AS (
            SELECT DISTINCT t.album_artist AS aa, t.album AS al
            FROM tracks_fts
            JOIN tracks t ON t.id = tracks_fts.rowid
            WHERE tracks_fts MATCH $m
        )
        SELECT s.album_artist, s.album, s.aantal, s.duur_ms, s.cover_id, s.pad
        FROM hit
        JOIN som_album s ON s.album_artist = hit.aa AND s.album = hit.al
        ORDER BY s.album_artist COLLATE NOCASE, s.album COLLATE NOCASE
        """;

    const string ArtiestKern = """
        SELECT artist, aantal, albums, duur_ms
        FROM som_artiest
        ORDER BY artist COLLATE NOCASE
        """;

    const string ArtiestZoekKern = """
        WITH hit AS (
            SELECT DISTINCT t.artist AS naam
            FROM tracks_fts
            JOIN tracks t ON t.id = tracks_fts.rowid
            WHERE tracks_fts MATCH $m
        )
        SELECT s.artist, s.aantal, s.albums, s.duur_ms
        FROM hit
        JOIN som_artiest s ON s.artist = hit.naam
        ORDER BY s.artist COLLATE NOCASE
        """;

    const string GenreKern = """
        SELECT naam, aantal, duur_ms
        FROM som_genre
        ORDER BY naam COLLATE NOCASE
        """;

    const string GenreZoekKern = """
        WITH hit AS (
            SELECT DISTINCT CASE WHEN trim(t.genre) = '' THEN 'Zonder genre' ELSE t.genre END AS naam
            FROM tracks_fts
            JOIN tracks t ON t.id = tracks_fts.rowid
            WHERE tracks_fts MATCH $m
        )
        SELECT s.naam, s.aantal, s.duur_ms
        FROM hit
        JOIN som_genre s ON s.naam = hit.naam
        ORDER BY s.naam COLLATE NOCASE
        """;

    const string MapKern = """
        SELECT folder_path, source_id, aantal, duur_ms
        FROM som_map
        ORDER BY folder_path COLLATE NOCASE
        """;

    const string MapZoekKern = """
        WITH hit AS (
            SELECT DISTINCT t.folder_path AS pad, t.source_id AS bron
            FROM tracks_fts
            JOIN tracks t ON t.id = tracks_fts.rowid
            WHERE tracks_fts MATCH $m
        )
        SELECT s.folder_path, s.source_id, s.aantal, s.duur_ms
        FROM hit
        JOIN som_map s ON s.folder_path = hit.pad AND s.source_id = hit.bron
        ORDER BY s.folder_path COLLATE NOCASE
        """;

    const string DuplicaatKern = """
        SELECT MIN(t.artist), MIN(t.title), COUNT(*),
               COALESCE(MAX(t.cover_id), 0),
               MIN(CASE WHEN t.missing = 0 AND COALESCE(s.available, 0) = 1 THEN t.file_path END)
        FROM tracks t
        JOIN sources s ON s.id = t.source_id
        WHERE length(trim(t.title)) >= 2
        GROUP BY lower(t.artist), lower(trim(t.title))
        HAVING COUNT(*) > 1
           AND NOT (
                lower(t.artist) = $onbekend
                AND lower(trim(t.title)) IN (
                    'track', 'audio', 'untitled', 'onbekend', 'unknown', 'titel', 'nummer',
                    'song', 'muziek', 'music', 'spoor', 'title')
           )
        ORDER BY COUNT(*) DESC, MIN(t.artist) COLLATE NOCASE, MIN(t.title) COLLATE NOCASE
        """;

    const string DuplicaatZoekKern = """
        WITH hit AS (
            SELECT DISTINCT lower(t.artist) AS a, lower(trim(t.title)) AS tt
            FROM tracks_fts
            JOIN tracks t ON t.id = tracks_fts.rowid
            WHERE tracks_fts MATCH $m
              AND length(trim(t.title)) >= 2
        )
        SELECT MIN(t.artist), MIN(t.title), COUNT(*),
               COALESCE(MAX(t.cover_id), 0),
               MIN(CASE WHEN t.missing = 0 AND COALESCE(s.available, 0) = 1 THEN t.file_path END)
        FROM hit
        JOIN tracks t ON lower(t.artist) = hit.a AND lower(trim(t.title)) = hit.tt
        JOIN sources s ON s.id = t.source_id
        GROUP BY hit.a, hit.tt
        HAVING COUNT(*) > 1
           AND NOT (
                hit.a = $onbekend
                AND hit.tt IN (
                    'track', 'audio', 'untitled', 'onbekend', 'unknown', 'titel', 'nummer',
                    'song', 'muziek', 'music', 'spoor', 'title')
           )
        ORDER BY COUNT(*) DESC, MIN(t.artist) COLLATE NOCASE, MIN(t.title) COLLATE NOCASE
        """;

    enum ZoekStand
    {
        Alles,
        Niets,
        Bezig,
        Termen
    }
}
