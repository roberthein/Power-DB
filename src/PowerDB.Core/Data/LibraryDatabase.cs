using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace PowerDB.Core;

public sealed partial class LibraryDatabase : IDisposable
{
    readonly SqliteConnection _conn;
    readonly object _poort = new();
    readonly object _leesPoort = new();
    readonly Dictionary<string, SqliteCommand> _voorbereid = new();
    SqliteConnection? _lees;
    TotalenDoos? _totalenDoos;

    public string Pad { get; }

    public LibraryDatabase(string pad)
    {
        Pad = pad;
        var map = Path.GetDirectoryName(pad);
        if (!string.IsNullOrEmpty(map))
            Directory.CreateDirectory(map);

        _conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = pad,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = false
        }.ToString());
        OpenVerbinding();
        Migreer();
        OpenLees();
    }

    public void Dispose()
    {
        lock (_leesPoort)
            SluitLeesBinnen();
        _conn.Dispose();
    }

    sealed class TotalenDoos(DatabaseTotalen waarde)
    {
        public DatabaseTotalen Waarde { get; } = waarde;
    }

    public long VoegBron(string pad, string label)
    {
        var schijf = Schijven.Van(pad);
        lock (_poort)
        {
            using var cmd = Opdracht("""
                INSERT INTO sources(path, label, added_utc, disk_name, disk_root)
                VALUES ($pad, $label, $toegevoegd, $schijf, $wortel);
                """);
            cmd.Parameters.AddWithValue("$pad", pad);
            cmd.Parameters.AddWithValue("$label", label);
            cmd.Parameters.AddWithValue("$toegevoegd", Tijd(DateTime.UtcNow));
            cmd.Parameters.AddWithValue("$schijf", schijf.Naam);
            cmd.Parameters.AddWithValue("$wortel", schijf.Wortel);
            try
            {
                cmd.ExecuteNonQuery();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                throw new InvalidOperationException("Deze map staat al in de database.");
            }

            return LaatsteId();
        }
    }

    public void VerwijderBron(long id)
    {
        lock (_poort)
        {
            Transactie(() =>
            {
                using (var issues = Opdracht("DELETE FROM scan_issues WHERE source_id = $id"))
                {
                    issues.Parameters.AddWithValue("$id", id);
                    issues.ExecuteNonQuery();
                }

                using var cmd = Opdracht("DELETE FROM sources WHERE id = $id");
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
                RuimHoezenBinnen();
                InvalideerLijst();
            });
            VernieuwSommenBinnen();
        }
    }

    public SourceFolder? Bron(long id) => Bronnen().FirstOrDefault(b => b.Id == id);

    public IReadOnlyList<SourceFolder> Bronnen()
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                SELECT id, path, label, added_utc, last_scan_utc, available, disk_name, disk_root
                FROM sources
                ORDER BY label, path
                """);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<SourceFolder>();
            while (lezer.Read())
                lijst.Add(LeesBron(lezer));
            return lijst;
        }
    }

    public void ZetBeschikbaar(long id, bool beschikbaar)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("UPDATE sources SET available = $ok WHERE id = $id");
            cmd.Parameters.AddWithValue("$ok", beschikbaar ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void ZetSchijf(long id, string naam, string wortel)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("UPDATE sources SET disk_name = $n, disk_root = $w WHERE id = $id");
            cmd.Parameters.AddWithValue("$n", naam);
            cmd.Parameters.AddWithValue("$w", wortel);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public DatabaseTotalen Totalen()
    {
        var doos = Volatile.Read(ref _totalenDoos);
        if (doos is not null)
            return doos.Waarde;
        var generatie = Volatile.Read(ref _lijstGeneratie);
        lock (_leesPoort)
        {
            doos = Volatile.Read(ref _totalenDoos);
            if (doos is not null)
                return doos.Waarde;
            using var cmd = OpdrachtLees("""
                SELECT
                    (SELECT COUNT(*) FROM tracks)
                  + (SELECT COUNT(*) FROM sources)
                  + (SELECT COUNT(*) FROM playlists)
                  + (SELECT COUNT(*) FROM playlist_tracks)
                  + (SELECT COUNT(*) FROM settings)
                  + (SELECT COUNT(*) FROM scan_issues)
                  + (SELECT COUNT(*) FROM covers),
                    (SELECT COUNT(*) FROM tracks),
                    (SELECT COUNT(DISTINCT album) FROM tracks WHERE album <> ''),
                    (SELECT COUNT(DISTINCT artist) FROM tracks WHERE artist <> '')
                """);
            using var lezer = cmd.ExecuteReader();
            lezer.Read();
            var totalen = new DatabaseTotalen(lezer.GetInt64(0), lezer.GetInt64(1), lezer.GetInt64(2), lezer.GetInt64(3));
            if (Volatile.Read(ref _lijstGeneratie) == generatie)
                Volatile.Write(ref _totalenDoos, new TotalenDoos(totalen));
            return totalen;
        }
    }

    public void ZetLaatsteScan(long id, DateTime utc)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("UPDATE sources SET last_scan_utc = $t, available = 1 WHERE id = $id");
            cmd.Parameters.AddWithValue("$t", Tijd(utc));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public IReadOnlyDictionary<string, Vingerafdruk> Vingerafdrukken(long sourceId)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                SELECT file_path, file_size, modified_utc, read_error
                FROM tracks
                WHERE source_id = $id
                """);
            cmd.Parameters.AddWithValue("$id", sourceId);
            using var lezer = cmd.ExecuteReader();
            var kaart = new Dictionary<string, Vingerafdruk>(StringComparer.OrdinalIgnoreCase);
            while (lezer.Read())
            {
                kaart[lezer.GetString(0)] = new Vingerafdruk(
                    lezer.GetInt64(1),
                    lezer.IsDBNull(2) ? "" : lezer.GetString(2),
                    !lezer.IsDBNull(3) && lezer.GetString(3).Length > 0);
            }

            return kaart;
        }
    }

    public IReadOnlyList<TrackPlek> Plekken(long sourceId)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("SELECT id, file_path, missing FROM tracks WHERE source_id = $id");
            cmd.Parameters.AddWithValue("$id", sourceId);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<TrackPlek>();
            while (lezer.Read())
                lijst.Add(new TrackPlek(lezer.GetInt64(0), lezer.GetString(1), lezer.GetInt64(2) != 0));
            return lijst;
        }
    }

    public void UpsertVeel(long sourceId, IReadOnlyList<TrackDraft> concepten, CancellationToken ct, Action<int, string>? voortgang)
    {
        const int blokGrootte = 250;
        for (var start = 0; start < concepten.Count; start += blokGrootte)
        {
            ct.ThrowIfCancellationRequested();
            var eind = Math.Min(start + blokGrootte, concepten.Count);
            lock (_poort)
                Transactie(() =>
                {
                    InvalideerLijst();
                    for (var i = start; i < eind; i++)
                        UpsertBinnen(sourceId, concepten[i]);
                });
            voortgang?.Invoke(eind, concepten[eind - 1].FileName);
        }

        if (concepten.Count > 0)
            VernieuwSommen();
    }

    public void ZetOntbreekt(IReadOnlyList<(long Id, bool Missing)> rijen)
    {
        if (rijen.Count == 0)
            return;
        lock (_poort)
        {
            Transactie(() =>
            {
                using var cmd = Opdracht("UPDATE tracks SET missing = $m WHERE id = $id");
                var id = cmd.Parameters.Add("$id", SqliteType.Integer);
                var missing = cmd.Parameters.Add("$m", SqliteType.Integer);
                foreach (var (rijId, rijMissing) in rijen)
                {
                    id.Value = rijId;
                    missing.Value = rijMissing ? 1 : 0;
                    cmd.ExecuteNonQuery();
                }

                InvalideerLijst();
            });
            VernieuwSommenBinnen();
        }
    }

    public int VerwijderTracks(IReadOnlyList<long> ids)
    {
        if (ids.Count == 0)
            return 0;
        lock (_poort)
        {
            var n = 0;
            Transactie(() =>
            {
                const int blok = 400;
                for (var start = 0; start < ids.Count; start += blok)
                {
                    var eind = Math.Min(start + blok, ids.Count);
                    var namen = new string[eind - start];
                    for (var i = 0; i < namen.Length; i++)
                        namen[i] = "$d" + i;
                    using var cmd = Opdracht("DELETE FROM tracks WHERE id IN (" + string.Join(", ", namen) + ")");
                    for (var i = 0; i < namen.Length; i++)
                        cmd.Parameters.AddWithValue(namen[i], ids[start + i]);
                    n += cmd.ExecuteNonQuery();
                }

                InvalideerLijst();
                RuimHoezenBinnen();
            });
            if (n > 0)
                VernieuwSommenBinnen();
            return n;
        }
    }

    public int VerwijderOntbrekend()
    {
        lock (_poort)
        {
            using var cmd = Opdracht("DELETE FROM tracks WHERE missing = 1");
            var n = cmd.ExecuteNonQuery();
            InvalideerLijst();
            if (n > 0)
                VernieuwSommenBinnen();
            return n;
        }
    }

    public int AantalOntbrekend()
    {
        lock (_poort)
        {
            using var cmd = Opdracht("SELECT COUNT(*) FROM tracks WHERE missing = 1");
            return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    public IReadOnlyList<Track> AlleTracks()
    {
        lock (_poort)
        {
            using var cmd = Opdracht(TrackSql + " ORDER BY t.id");
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<Track>();
            while (lezer.Read())
                lijst.Add(LeesTrack(lezer));
            return lijst;
        }
    }

    public TrackGegevens? ZetGegevens(long id, string titel, string artiest, string album, string componist)
    {
        lock (_poort)
        {
            string oudTitel;
            string oudArtiest;
            string albumArtiest;
            string oudAlbum;
            string oudComponist;
            int? schijf;
            int? nummer;
            using (var sel = Opdracht("""
                SELECT title, artist, album_artist, album, composer, disc_number, track_number
                FROM tracks WHERE id = $id
                """))
            {
                sel.Parameters.AddWithValue("$id", id);
                using var lezer = sel.ExecuteReader();
                if (!lezer.Read())
                    return null;
                oudTitel = lezer.GetString(0);
                oudArtiest = lezer.GetString(1);
                albumArtiest = lezer.GetString(2);
                oudAlbum = lezer.GetString(3);
                oudComponist = lezer.GetString(4);
                schijf = lezer.IsDBNull(5) ? null : lezer.GetInt32(5);
                nummer = lezer.IsDBNull(6) ? null : lezer.GetInt32(6);
            }

            titel = titel.Trim();
            artiest = artiest.Trim();
            album = album.Trim();
            componist = componist.Trim();
            if (titel.Length == 0)
                titel = oudTitel;
            if (artiest.Length == 0)
                artiest = Onbekend.Artiest;
            if (album.Length == 0)
                album = Onbekend.Album;
            var nieuwAlbumArtiest = Nl.Vouw(albumArtiest) == Nl.Vouw(oudArtiest) ? artiest : albumArtiest;
            if (titel == oudTitel && artiest == oudArtiest && album == oudAlbum && componist == oudComponist
                && nieuwAlbumArtiest == albumArtiest)
                return new TrackGegevens(titel, artiest, album, componist, albumArtiest);
            albumArtiest = nieuwAlbumArtiest;

            using var upd = Opdracht("""
                UPDATE tracks
                SET title = $t, artist = $a, album_artist = $aa, album = $al, composer = $c,
                    edited = 1, sorteer = $sorteer
                WHERE id = $id
                """);
            upd.Parameters.AddWithValue("$t", titel);
            upd.Parameters.AddWithValue("$a", artiest);
            upd.Parameters.AddWithValue("$aa", albumArtiest);
            upd.Parameters.AddWithValue("$al", album);
            upd.Parameters.AddWithValue("$c", componist);
            upd.Parameters.AddWithValue("$sorteer", SorteerSleutel.Maak(artiest, album, schijf, nummer, titel));
            upd.Parameters.AddWithValue("$id", id);
            upd.ExecuteNonQuery();
            InvalideerLijst();
            VernieuwSommenBinnen();
            return new TrackGegevens(titel, artiest, album, componist, albumArtiest);
        }
    }

    public void ZetBeoordeling(long id, int sterren)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("UPDATE tracks SET rating = $r WHERE id = $id");
            cmd.Parameters.AddWithValue("$r", Math.Clamp(sterren, 0, 5));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
            InvalideerVolgorde();
        }
    }

    public void NoteerAfspeel(long id, DateTime utc)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                UPDATE tracks
                SET play_count = play_count + 1, last_played_utc = $t
                WHERE id = $id
                """);
            cmd.Parameters.AddWithValue("$t", Tijd(utc));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
            InvalideerVolgorde();
        }
    }

    public long MaakAfspeellijst(string naam)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                INSERT INTO playlists(name, created_utc) VALUES ($n, $t)
                """);
            cmd.Parameters.AddWithValue("$n", naam.Trim());
            cmd.Parameters.AddWithValue("$t", Tijd(DateTime.UtcNow));
            cmd.ExecuteNonQuery();
            return LaatsteId();
        }
    }

    public void HernoemAfspeellijst(long id, string naam)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("UPDATE playlists SET name = $n WHERE id = $id");
            cmd.Parameters.AddWithValue("$n", naam.Trim());
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void VerwijderAfspeellijst(long id)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("DELETE FROM playlists WHERE id = $id");
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public IReadOnlyList<Playlist> Afspeellijsten()
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                SELECT p.id, p.name, p.created_utc, COUNT(pt.track_id)
                FROM playlists p
                LEFT JOIN playlist_tracks pt ON pt.playlist_id = p.id
                GROUP BY p.id
                ORDER BY p.name
                """);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<Playlist>();
            while (lezer.Read())
            {
                lijst.Add(new Playlist
                {
                    Id = lezer.GetInt64(0),
                    Name = lezer.GetString(1),
                    CreatedUtc = ParseTijd(lezer.GetString(2)),
                    Count = lezer.GetInt32(3)
                });
            }

            return lijst;
        }
    }

    public IReadOnlyList<long> AfspeellijstIds(long playlistId)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                SELECT track_id FROM playlist_tracks
                WHERE playlist_id = $id
                ORDER BY position, track_id
                """);
            cmd.Parameters.AddWithValue("$id", playlistId);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<long>();
            while (lezer.Read())
                lijst.Add(lezer.GetInt64(0));
            return lijst;
        }
    }

    public void VoegAanAfspeellijst(long playlistId, IReadOnlyList<long> trackIds)
    {
        if (trackIds.Count == 0)
            return;
        lock (_poort)
            Transactie(() =>
            {
                var positie = VolgendePositie(playlistId);
                using var cmd = Opdracht("""
                    INSERT OR IGNORE INTO playlist_tracks(playlist_id, track_id, position)
                    VALUES ($p, $t, $pos)
                    """);
                var p = cmd.Parameters.Add("$p", SqliteType.Integer);
                var t = cmd.Parameters.Add("$t", SqliteType.Integer);
                var pos = cmd.Parameters.Add("$pos", SqliteType.Integer);
                p.Value = playlistId;
                foreach (var id in trackIds)
                {
                    t.Value = id;
                    pos.Value = positie++;
                    cmd.ExecuteNonQuery();
                }
            });
    }

    public void HaalUitAfspeellijst(long playlistId, IReadOnlyList<long> trackIds)
    {
        if (trackIds.Count == 0)
            return;
        lock (_poort)
            Transactie(() =>
            {
                using (var cmd = Opdracht("""
                    DELETE FROM playlist_tracks
                    WHERE playlist_id = $p AND track_id = $t
                    """))
                {
                    var p = cmd.Parameters.Add("$p", SqliteType.Integer);
                    var t = cmd.Parameters.Add("$t", SqliteType.Integer);
                    p.Value = playlistId;
                    foreach (var id in trackIds)
                    {
                        t.Value = id;
                        cmd.ExecuteNonQuery();
                    }
                }

                Hernummer(playlistId);
            });
    }

    public void VerplaatsInAfspeellijst(long playlistId, long trackId, int delta)
    {
        if (delta == 0)
            return;
        lock (_poort)
            Transactie(() =>
            {
                var ids = IdsBinnen(playlistId);
                var index = ids.IndexOf(trackId);
                if (index < 0)
                    return;
                var nieuw = Math.Clamp(index + delta, 0, ids.Count - 1);
                if (nieuw == index)
                    return;
                ids.RemoveAt(index);
                ids.Insert(nieuw, trackId);
                SchrijfPosities(playlistId, ids);
            });
    }

    public void VervangProblemen(long sourceId, IReadOnlyList<ScanIssue> problemen)
    {
        lock (_poort)
            Transactie(() =>
            {
                using (var weg = Opdracht("DELETE FROM scan_issues WHERE source_id = $id"))
                {
                    weg.Parameters.AddWithValue("$id", sourceId);
                    weg.ExecuteNonQuery();
                }

                using var cmd = Opdracht("""
                    INSERT INTO scan_issues(source_id, file_path, message, created_utc)
                    VALUES ($s, $p, $m, $t)
                    """);
                var s = cmd.Parameters.Add("$s", SqliteType.Integer);
                var p = cmd.Parameters.Add("$p", SqliteType.Text);
                var m = cmd.Parameters.Add("$m", SqliteType.Text);
                var t = cmd.Parameters.Add("$t", SqliteType.Text);
                s.Value = sourceId;
                foreach (var probleem in problemen)
                {
                    p.Value = probleem.FilePath;
                    m.Value = probleem.Message;
                    t.Value = Tijd(probleem.CreatedUtc);
                    cmd.ExecuteNonQuery();
                }
            });
    }

    public IReadOnlyList<ScanIssue> Problemen()
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                SELECT source_id, file_path, message, created_utc
                FROM scan_issues
                ORDER BY id DESC
                LIMIT 300
                """);
            using var lezer = cmd.ExecuteReader();
            var lijst = new List<ScanIssue>();
            while (lezer.Read())
            {
                lijst.Add(new ScanIssue(
                    lezer.IsDBNull(0) ? null : lezer.GetInt64(0),
                    lezer.GetString(1),
                    lezer.GetString(2),
                    ParseTijd(lezer.GetString(3))));
            }

            return lijst;
        }
    }

    public string? LeesInstelling(string sleutel)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("SELECT value FROM settings WHERE key = $k");
            cmd.Parameters.AddWithValue("$k", sleutel);
            var waarde = cmd.ExecuteScalar();
            return waarde is string tekst ? tekst : null;
        }
    }

    public void SchrijfInstelling(string sleutel, string waarde)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("""
                INSERT INTO settings(key, value) VALUES ($k, $v)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value
                """);
            cmd.Parameters.AddWithValue("$k", sleutel);
            cmd.Parameters.AddWithValue("$v", waarde);
            cmd.ExecuteNonQuery();
        }
    }

    void UpsertBinnen(long sourceId, TrackDraft concept)
    {
        long? bestaand = null;
        var beoordeling = 0;
        var afspeelbeurten = 0;
        string? laatst = null;
        var toegevoegd = Tijd(DateTime.UtcNow);

        var bewerkt = false;
        using (var sel = Opdracht("""
            SELECT id, rating, play_count, last_played_utc, date_added_utc, edited
            FROM tracks WHERE path_key = $k
            """))
        {
            sel.Parameters.AddWithValue("$k", Paden.DatabaseSleutel(concept.FilePath));
            using var lezer = sel.ExecuteReader();
            if (lezer.Read())
            {
                bestaand = lezer.GetInt64(0);
                beoordeling = lezer.GetInt32(1);
                afspeelbeurten = lezer.GetInt32(2);
                laatst = lezer.IsDBNull(3) ? null : lezer.GetString(3);
                toegevoegd = lezer.GetString(4);
                bewerkt = !lezer.IsDBNull(5) && lezer.GetInt32(5) == 1;
            }
        }

        if (bestaand is long id)
        {
            using var upd = Opdracht(bewerkt
                ? """
                UPDATE tracks SET
                    source_id = $source, file_path = $pad, path_key = $sleutel, folder_path = $map, file_name = $naam,
                    file_size = $grootte, modified_utc = $gewijzigd, format = $formaat,
                    duration_ms = $duur, bitrate = $bitrate, sample_rate = $rate, channels = $kanalen,
                    genre = $genre, year = $jaar, track_number = $nummer, disc_number = $schijf,
                    comment = $opmerking, read_error = $fout, missing = 0
                WHERE id = $id
                """
                : """
                UPDATE tracks SET
                    source_id = $source, file_path = $pad, path_key = $sleutel, folder_path = $map, file_name = $naam,
                    file_size = $grootte, modified_utc = $gewijzigd, format = $formaat,
                    duration_ms = $duur, bitrate = $bitrate, sample_rate = $rate, channels = $kanalen,
                    title = $titel, artist = $artiest, album_artist = $albumartiest, album = $album,
                    genre = $genre, year = $jaar, track_number = $nummer, disc_number = $schijf,
                    composer = $componist, comment = $opmerking, read_error = $fout, missing = 0,
                    sorteer = $sorteer
                WHERE id = $id
                """);
            Vul(upd, sourceId, concept);
            upd.Parameters.AddWithValue("$sorteer", SorteerSleutel.Maak(concept.Artist, concept.Album, concept.DiscNumber, concept.TrackNumber, concept.Title));
            upd.Parameters.AddWithValue("$id", id);
            upd.ExecuteNonQuery();
            if (concept.Cover is { Length: > 32 } bestaandHoes)
                KoppelHoes(id, bestaandHoes);
            else
                MarkeerHoesLeeg(id);
            return;
        }

        using var ins = Opdracht("""
            INSERT INTO tracks(
                source_id, file_path, path_key, folder_path, file_name, file_size, modified_utc, format,
                duration_ms, bitrate, sample_rate, channels, title, artist, album_artist, album,
                genre, year, track_number, disc_number, composer, comment, rating, play_count,
                last_played_utc, date_added_utc, missing, read_error, sorteer)
            VALUES (
                $source, $pad, $sleutel, $map, $naam, $grootte, $gewijzigd, $formaat,
                $duur, $bitrate, $rate, $kanalen, $titel, $artiest, $albumartiest, $album,
                $genre, $jaar, $nummer, $schijf, $componist, $opmerking, $beoordeling, $beurten,
                $laatst, $toegevoegd, 0, $fout, $sorteer)
            """);
        Vul(ins, sourceId, concept);
        ins.Parameters.AddWithValue("$sorteer", SorteerSleutel.Maak(concept.Artist, concept.Album, concept.DiscNumber, concept.TrackNumber, concept.Title));
        ins.Parameters.AddWithValue("$beoordeling", beoordeling);
        ins.Parameters.AddWithValue("$beurten", afspeelbeurten);
        ins.Parameters.AddWithValue("$laatst", (object?)laatst ?? DBNull.Value);
        ins.Parameters.AddWithValue("$toegevoegd", toegevoegd);
        ins.ExecuteNonQuery();
        if (concept.Cover is { Length: > 32 } nieuweHoes)
            KoppelHoes(LaatsteId(), nieuweHoes);
        else
            MarkeerHoesLeeg(LaatsteId());
    }

    public byte[]? LeesHoes(long coverId)
    {
        lock (_poort)
        {
            using var cmd = Opdracht("SELECT bytes FROM covers WHERE id = $id");
            cmd.Parameters.AddWithValue("$id", coverId);
            using var lezer = cmd.ExecuteReader();
            if (!lezer.Read() || lezer.IsDBNull(0))
                return null;
            var bytes = (byte[])lezer.GetValue(0);
            return bytes.Length > 32 ? bytes : null;
        }
    }

    public int HerstelHoezen(int limiet = int.MaxValue)
    {
        List<(long Id, string Pad)> open;
        lock (_poort)
        {
            using var sel = Opdracht("""
                SELECT id, file_path
                FROM tracks
                WHERE cover_id IS NULL AND cover_leeg = 0 AND missing = 0
                LIMIT $limiet
                """);
            sel.Parameters.AddWithValue("$limiet", limiet);
            open = [];
            using var lezer = sel.ExecuteReader();
            while (lezer.Read())
                open.Add((lezer.GetInt64(0), lezer.GetString(1)));
        }

        var klaar = 0;
        foreach (var (id, pad) in open)
        {
            if (!File.Exists(pad))
                continue;
            var bytes = HoesLezer.Probeer(pad);
            lock (_poort)
            {
                if (bytes is null)
                    MarkeerHoesLeeg(id);
                else
                    KoppelHoes(id, bytes);
            }

            if (bytes is not null)
                klaar++;
        }

        if (klaar > 0)
            RuimHoezen();
        return klaar;
    }

    public void RuimHoezen()
    {
        lock (_poort)
            RuimHoezenBinnen();
    }

    void MarkeerHoesLeeg(long trackId)
    {
        using var cmd = Opdracht("UPDATE tracks SET cover_leeg = 1 WHERE id = $id AND cover_id IS NULL");
        cmd.Parameters.AddWithValue("$id", trackId);
        cmd.ExecuteNonQuery();
    }

    void KoppelHoes(long trackId, byte[] bytes)
    {
        if (bytes.Length is <= 32 or > HoesLezer.MaxBytes)
            return;
        var sha = Convert.ToHexString(SHA256.HashData(bytes));
        long coverId;
        using (var sel = Opdracht("SELECT id FROM covers WHERE sha = $s"))
        {
            sel.Parameters.AddWithValue("$s", sha);
            var bestaand = sel.ExecuteScalar();
            if (bestaand is not null && bestaand is not DBNull)
                coverId = Convert.ToInt64(bestaand, CultureInfo.InvariantCulture);
            else
            {
                using var ins = Opdracht("INSERT INTO covers(sha, bytes) VALUES ($s, $b)");
                ins.Parameters.AddWithValue("$s", sha);
                var blob = ins.Parameters.Add("$b", SqliteType.Blob);
                blob.Value = bytes;
                ins.ExecuteNonQuery();
                coverId = LaatsteId();
            }
        }

        using var upd = Opdracht("UPDATE tracks SET cover_id = $c, cover_leeg = 0 WHERE id = $id");
        upd.Parameters.AddWithValue("$c", coverId);
        upd.Parameters.AddWithValue("$id", trackId);
        upd.ExecuteNonQuery();
    }

    void RuimHoezenBinnen()
    {
        using var cmd = Opdracht("""
            DELETE FROM covers
            WHERE id NOT IN (SELECT cover_id FROM tracks WHERE cover_id IS NOT NULL)
            """);
        cmd.ExecuteNonQuery();
    }

    static void Vul(SqliteCommand cmd, long sourceId, TrackDraft concept)
    {
        cmd.Parameters.AddWithValue("$source", sourceId);
        cmd.Parameters.AddWithValue("$pad", concept.FilePath);
        cmd.Parameters.AddWithValue("$sleutel", Paden.DatabaseSleutel(concept.FilePath));
        cmd.Parameters.AddWithValue("$map", concept.FolderPath);
        cmd.Parameters.AddWithValue("$naam", concept.FileName);
        cmd.Parameters.AddWithValue("$grootte", concept.FileSize);
        cmd.Parameters.AddWithValue("$gewijzigd", concept.ModifiedUtc);
        cmd.Parameters.AddWithValue("$formaat", concept.Format);
        cmd.Parameters.AddWithValue("$duur", concept.DurationMs);
        cmd.Parameters.AddWithValue("$bitrate", (object?)concept.Bitrate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$rate", (object?)concept.SampleRate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$kanalen", (object?)concept.Channels ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$titel", concept.Title);
        cmd.Parameters.AddWithValue("$artiest", concept.Artist);
        cmd.Parameters.AddWithValue("$albumartiest", concept.AlbumArtist);
        cmd.Parameters.AddWithValue("$album", concept.Album);
        cmd.Parameters.AddWithValue("$genre", concept.Genre);
        cmd.Parameters.AddWithValue("$jaar", (object?)concept.Year ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$nummer", (object?)concept.TrackNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$schijf", (object?)concept.DiscNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$componist", concept.Composer);
        cmd.Parameters.AddWithValue("$opmerking", concept.Comment);
        cmd.Parameters.AddWithValue("$fout", (object?)concept.ReadError ?? DBNull.Value);
    }

    public void KopieerNaar(string doel)
    {
        if (string.IsNullOrWhiteSpace(doel))
            throw new ArgumentException("Kies een bestand.");
        if (ZelfdeBestand(doel, Pad))
            throw new InvalidOperationException("Kies een ander bestand dan de database die nu open is.");
        var map = Path.GetDirectoryName(doel);
        if (!string.IsNullOrEmpty(map))
            Directory.CreateDirectory(map);

        lock (_poort)
        {
            using (var checkpoint = Opdracht("PRAGMA wal_checkpoint(TRUNCATE);"))
                checkpoint.ExecuteNonQuery();
            using var bestemming = new SqliteConnection(Verbinding(doel));
            bestemming.Open();
            _conn.BackupDatabase(bestemming);
            using var checkpointDoel = bestemming.CreateCommand();
            checkpointDoel.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            checkpointDoel.ExecuteNonQuery();
        }
    }

    public void VervangBestand(string bron)
    {
        if (!File.Exists(bron))
            throw new FileNotFoundException("Het databasebestand is niet gevonden.", bron);
        if (ZelfdeBestand(bron, Pad))
            throw new InvalidOperationException("Kies een ander bestand dan de database die nu open is.");

        lock (_poort)
        {
            var tijdelijk = Pad + ".vorig";
            var inkomend = Pad + ".inkomend";
            using (var checkpoint = Opdracht("PRAGMA wal_checkpoint(TRUNCATE);"))
                checkpoint.ExecuteNonQuery();
            SluitBestand();
            try
            {
                File.Copy(Pad, tijdelijk, true);
                WisWal();
                KopieerSqlite(bron, inkomend);
                if (!BestandIsPowerDb(inkomend))
                    throw new InvalidDataException("Dit bestand is geen Power DB-database.");
                File.Copy(inkomend, Pad, true);
                WisWal();
                WisBijbestand(inkomend);
                OpenVerbinding();
                Migreer();
                OpenLees();
                HerstelOnbekendeAlbums();
                HerstelDuur();
                if (File.Exists(tijdelijk))
                    File.Delete(tijdelijk);
                if (File.Exists(inkomend))
                    File.Delete(inkomend);
            }
            catch
            {
                try
                {
                    SluitBestand();
                    if (File.Exists(tijdelijk))
                        File.Copy(tijdelijk, Pad, true);
                    WisWal();
                    OpenVerbinding();
                    OpenLees();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine("Database terugzetten mislukt: " + ex.Message);
                }

                throw;
            }
        }
    }

    public int VervangVoorvoegsel(string van, string naar)
    {
        lock (_poort)
        {
            try
            {
                var n = 0;
                Transactie(() =>
                {
                    n += Herschrijf("tracks", "file_path", van, naar);
                    n += Herschrijf("tracks", "folder_path", van, naar);
                    n += Herschrijf("sources", "path", van, naar);
                    n += Herschrijf("sources", "disk_root", van, naar);
                    n += Herschrijf("scan_issues", "file_path", van, naar);
                    WerkSchijvenBij();
                });
                InvalideerLijst();
                if (n > 0)
                    VernieuwSommenBinnen();
                return n;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                throw new InvalidOperationException("Twee paden zouden hetzelfde worden. Kies een ander begin.");
            }
        }
    }

    public int HerstelOnbekendeAlbums(int limiet = int.MaxValue)
    {
        long na = 0;
        var bijgewerkt = 0;
        var gezien = 0;
        while (gezien < limiet)
        {
            var stap = (int)Math.Min(400, (long)limiet - gezien);
            int gekozen;
            int klaar;
            lock (_poort)
                gekozen = HerstelAlbumsStap(ref na, stap, out klaar);
            if (gekozen == 0)
                break;
            gezien += gekozen;
            bijgewerkt += klaar;
        }

        if (bijgewerkt > 0)
        {
            InvalideerLijst();
            VernieuwSommen();
        }

        return bijgewerkt;
    }

    int HerstelAlbumsStap(ref long na, int limiet, out int bijgewerkt)
    {
        using var sel = Opdracht("""
            SELECT id, folder_path, artist, title, disc_number, track_number
            FROM tracks
            WHERE album = $album AND id > $na
            ORDER BY id
            LIMIT $limiet
            """);
        sel.Parameters.AddWithValue("$album", Onbekend.Album);
        sel.Parameters.AddWithValue("$na", na);
        sel.Parameters.AddWithValue("$limiet", limiet);
        var updates = new List<(long Id, string Album, string Sorteer)>();
        var gezien = 0;
        using (var lezer = sel.ExecuteReader())
        {
            while (lezer.Read())
            {
                gezien++;
                var id = lezer.GetInt64(0);
                na = id;
                var naam = AlbumNaam.UitMap(lezer.GetString(1));
                if (naam.Length == 0)
                    continue;
                var schijf = lezer.IsDBNull(4) ? (int?)null : lezer.GetInt32(4);
                var nummer = lezer.IsDBNull(5) ? (int?)null : lezer.GetInt32(5);
                updates.Add((id, naam, SorteerSleutel.Maak(lezer.GetString(2), naam, schijf, nummer, lezer.GetString(3))));
            }
        }

        using var upd = Opdracht("UPDATE tracks SET album = $album, sorteer = $sorteer WHERE id = $id");
        var album = upd.Parameters.Add("$album", SqliteType.Text);
        var sorteer = upd.Parameters.Add("$sorteer", SqliteType.Text);
        var idPar = upd.Parameters.Add("$id", SqliteType.Integer);
        foreach (var (trackId, naam, sleutel) in updates)
        {
            album.Value = naam;
            sorteer.Value = sleutel;
            idPar.Value = trackId;
            upd.ExecuteNonQuery();
        }

        bijgewerkt = updates.Count;
        return gezien;
    }

    public int HerstelDuur(int limiet = int.MaxValue)
    {
        long na = 0;
        var bijgewerkt = 0;
        var gezien = 0;
        while (gezien < limiet)
        {
            var stap = (int)Math.Min(200, (long)limiet - gezien);
            int gekozen;
            lock (_poort)
                gekozen = HerstelDuurStap(ref na, stap, ref bijgewerkt);
            if (gekozen == 0)
                break;
            gezien += gekozen;
        }

        if (bijgewerkt > 0)
        {
            InvalideerLijst();
            VernieuwSommen();
        }

        return bijgewerkt;
    }

    int HerstelDuurStap(ref long na, int limiet, ref int bijgewerkt)
    {
        using var sel = Opdracht("""
            SELECT id, file_path, file_size, bitrate
            FROM tracks
            WHERE duration_ms = 0 AND missing = 0 AND id > $na
            ORDER BY id
            LIMIT $limiet
            """);
        sel.Parameters.AddWithValue("$na", na);
        sel.Parameters.AddWithValue("$limiet", limiet);
        var rijen = new List<(long Id, string Pad, long Grootte, int? Bitrate)>();
        using (var lezer = sel.ExecuteReader())
        {
            while (lezer.Read())
            {
                var id = lezer.GetInt64(0);
                na = id;
                rijen.Add((id, lezer.GetString(1), lezer.GetInt64(2), lezer.IsDBNull(3) ? null : lezer.GetInt32(3)));
            }
        }

        if (rijen.Count == 0)
            return 0;

        using var upd = Opdracht("UPDATE tracks SET duration_ms = $duur WHERE id = $id");
        var duur = upd.Parameters.Add("$duur", SqliteType.Integer);
        var idPar = upd.Parameters.Add("$id", SqliteType.Integer);
        foreach (var (trackId, pad, grootte, bitrate) in rijen)
        {
            if (!File.Exists(pad))
                continue;
            var ms = AudioDuur.Milliseconden(pad, grootte, bitrate);
            if (ms <= 0)
                continue;
            duur.Value = ms;
            idPar.Value = trackId;
            upd.ExecuteNonQuery();
            bijgewerkt++;
        }

        return rijen.Count;
    }

    public static IReadOnlyList<string> BronPaden(string bestand)
    {
        if (!File.Exists(bestand))
            throw new FileNotFoundException("Het databasebestand is niet gevonden.", bestand);
        using var conn = new SqliteConnection(Verbinding(bestand, SqliteOpenMode.ReadOnly));
        conn.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'sources'";
            if (check.ExecuteScalar() is null)
                throw new InvalidDataException("Dit bestand is geen Power DB-database.");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT path FROM sources ORDER BY path";
        using var lezer = cmd.ExecuteReader();
        var lijst = new List<string>();
        while (lezer.Read())
            lijst.Add(lezer.GetString(0));
        return lijst;
    }

    int Herschrijf(string tabel, string kolom, string van, string naar)
    {
        using var sel = Opdracht($"SELECT rowid, {kolom} FROM {tabel}");
        var updates = new List<(long Id, string Pad)>();
        using (var lezer = sel.ExecuteReader())
        {
            while (lezer.Read())
            {
                if (lezer.IsDBNull(1))
                    continue;
                var huidig = lezer.GetString(1);
                var nieuw = PadVoorvoegsel.Vervang(huidig, van, naar);
                if (nieuw is null || nieuw == huidig)
                    continue;
                updates.Add((lezer.GetInt64(0), nieuw));
            }
        }

        var metSleutel = tabel == "tracks" && kolom == "file_path";
        using var upd = Opdracht(metSleutel
            ? "UPDATE tracks SET file_path = $n, path_key = $k WHERE rowid = $id"
            : $"UPDATE {tabel} SET {kolom} = $n WHERE rowid = $id");
        var pad = upd.Parameters.Add("$n", SqliteType.Text);
        var id = upd.Parameters.Add("$id", SqliteType.Integer);
        var sleutel = metSleutel ? upd.Parameters.Add("$k", SqliteType.Text) : null;
        foreach (var (rij, nieuw) in updates)
        {
            pad.Value = nieuw;
            id.Value = rij;
            if (sleutel is not null)
                sleutel.Value = Paden.DatabaseSleutel(nieuw);
            upd.ExecuteNonQuery();
        }

        return updates.Count;
    }

    void WerkSchijvenBij()
    {
        using var sel = Opdracht("SELECT id, path FROM sources");
        var rijen = new List<(long Id, string Pad)>();
        using (var lezer = sel.ExecuteReader())
        {
            while (lezer.Read())
                rijen.Add((lezer.GetInt64(0), lezer.GetString(1)));
        }

        using var upd = Opdracht("UPDATE sources SET disk_name = $n, disk_root = $w WHERE id = $id");
        var naam = upd.Parameters.Add("$n", SqliteType.Text);
        var wortel = upd.Parameters.Add("$w", SqliteType.Text);
        var id = upd.Parameters.Add("$id", SqliteType.Integer);
        foreach (var (bronId, pad) in rijen)
        {
            var schijf = Schijven.Van(pad);
            naam.Value = schijf.Naam;
            wortel.Value = schijf.Wortel;
            id.Value = bronId;
            upd.ExecuteNonQuery();
        }
    }

    void OpenVerbinding()
    {
        if (_conn.State != ConnectionState.Open)
            _conn.Open();
        using (var pragma = Opdracht("""
            PRAGMA foreign_keys=ON;
            PRAGMA busy_timeout=8000;
            PRAGMA cache_size=-131072;
            PRAGMA mmap_size=536870912;
            PRAGMA temp_store=MEMORY;
            """))
            pragma.ExecuteNonQuery();
        using var journal = Opdracht("PRAGMA journal_mode=WAL;");
        journal.ExecuteScalar();
        using var sync = Opdracht("PRAGMA synchronous=NORMAL;");
        sync.ExecuteNonQuery();
    }

    void OpenLees()
    {
        lock (_leesPoort)
        {
            SluitLeesBinnen();
            _lees = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Pad,
                Mode = SqliteOpenMode.ReadOnly,
                Cache = SqliteCacheMode.Shared,
                Pooling = false
            }.ToString());
            _lees.Open();
            using var pragma = _lees.CreateCommand();
            pragma.CommandText = """
                PRAGMA query_only=ON;
                PRAGMA busy_timeout=8000;
                PRAGMA cache_size=-65536;
                PRAGMA temp_store=MEMORY;
                """;
            pragma.ExecuteNonQuery();
        }
    }

    void SluitLeesBinnen()
    {
        foreach (var cmd in _voorbereid.Values)
            cmd.Dispose();
        _voorbereid.Clear();
        if (_lees is null)
            return;
        _lees.Dispose();
        _lees = null;
    }

    void SluitBestand()
    {
        lock (_leesPoort)
            SluitLeesBinnen();
        if (_conn.State != ConnectionState.Closed)
            _conn.Close();
    }

    public void VernieuwSommen()
    {
        lock (_poort)
            VernieuwSommenBinnen();
    }

    void VernieuwSommenBinnen()
    {
        using var cmd = Opdracht("""
            DELETE FROM som_album;
            INSERT INTO som_album(album_artist, album, aantal, duur_ms, cover_id, pad)
            SELECT t.album_artist, t.album, COUNT(*), COALESCE(SUM(t.duration_ms), 0),
                   COALESCE(MAX(t.cover_id), 0),
                   MIN(CASE WHEN t.missing = 0 AND COALESCE(s.available, 0) = 1 THEN t.file_path END)
            FROM tracks t
            JOIN sources s ON s.id = t.source_id
            GROUP BY t.album_artist, t.album;

            DELETE FROM som_artiest;
            INSERT INTO som_artiest(artist, aantal, albums, duur_ms)
            SELECT t.artist, COUNT(*), COUNT(DISTINCT t.album), COALESCE(SUM(t.duration_ms), 0)
            FROM tracks t
            GROUP BY t.artist;

            DELETE FROM som_genre;
            INSERT INTO som_genre(naam, aantal, duur_ms)
            SELECT CASE WHEN trim(t.genre) = '' THEN 'Zonder genre' ELSE t.genre END,
                   COUNT(*), COALESCE(SUM(t.duration_ms), 0)
            FROM tracks t
            GROUP BY 1;

            DELETE FROM som_map;
            INSERT INTO som_map(folder_path, source_id, aantal, duur_ms)
            SELECT t.folder_path, t.source_id, COUNT(*), COALESCE(SUM(t.duration_ms), 0)
            FROM tracks t
            GROUP BY t.folder_path, t.source_id;
            """);
        cmd.ExecuteNonQuery();
    }

    void WisWal() => WisBijbestand(Pad);

    static void WisBijbestand(string pad)
    {
        foreach (var extra in new[] { pad + "-wal", pad + "-shm" })
        {
            if (File.Exists(extra))
                File.Delete(extra);
        }
    }

    static void KopieerSqlite(string van, string naar)
    {
        if (File.Exists(naar))
            File.Delete(naar);
        WisBijbestand(naar);
        using var bron = new SqliteConnection(Verbinding(van));
        bron.Open();
        using var doel = new SqliteConnection(Verbinding(naar));
        doel.Open();
        bron.BackupDatabase(doel);
        using var checkpoint = doel.CreateCommand();
        checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        checkpoint.ExecuteNonQuery();
    }

    static bool BestandIsPowerDb(string pad)
    {
        using var conn = new SqliteConnection(Verbinding(pad, SqliteOpenMode.ReadOnly));
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type = 'table' AND name IN ('tracks', 'sources')
            """;
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == 2;
    }

    static string Verbinding(string pad, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = pad,
            Mode = mode,
            Pooling = false
        }.ToString();

    static bool ZelfdeBestand(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    const string TrackSql = """
        SELECT
            t.id, t.source_id, s.path, s.label, s.available,
            t.file_path, t.folder_path, t.file_name, t.file_size, t.modified_utc, t.format,
            t.duration_ms, t.bitrate, t.sample_rate, t.channels,
            t.title, t.artist, t.album_artist, t.album, t.genre, t.year, t.track_number, t.disc_number,
            t.composer, t.comment, t.rating, t.play_count, t.last_played_utc, t.date_added_utc,
            t.missing, t.read_error, s.disk_name, s.disk_root, t.cover_id
        FROM tracks t
        JOIN sources s ON s.id = t.source_id
        """;

    const string TrackVanFts = """
        SELECT
            t.id, t.source_id, s.path, s.label, s.available,
            t.file_path, t.folder_path, t.file_name, t.file_size, t.modified_utc, t.format,
            t.duration_ms, t.bitrate, t.sample_rate, t.channels,
            t.title, t.artist, t.album_artist, t.album, t.genre, t.year, t.track_number, t.disc_number,
            t.composer, t.comment, t.rating, t.play_count, t.last_played_utc, t.date_added_utc,
            t.missing, t.read_error, s.disk_name, s.disk_root, t.cover_id
        FROM tracks_fts
        JOIN tracks t ON t.id = tracks_fts.rowid
        JOIN sources s ON s.id = t.source_id
        """;

    void Migreer()
    {
        using var versieCmd = Opdracht("PRAGMA user_version");
        var versie = Convert.ToInt32(versieCmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (versie >= 7)
        {
            ZorgCoverLeeg();
            return;
        }

        if (versie == 0)
        {
            MaakSchema();
            MaakZoekindex();
            MaakPadSleutel();
            MaakSnelheid();
            return;
        }

        if (versie == 6)
        {
            MaakSnelheid();
            return;
        }

        if (versie == 1)
        {
            using var alter = Opdracht("""
                ALTER TABLE sources ADD COLUMN disk_name TEXT NOT NULL DEFAULT '';
                ALTER TABLE sources ADD COLUMN disk_root TEXT NOT NULL DEFAULT '';
                PRAGMA user_version = 2;
                """);
            alter.ExecuteNonQuery();
            versie = 2;
        }

        if (versie == 2)
        {
            MaakHoezen();
            versie = 3;
        }

        if (versie == 3)
        {
            ZorgCoverLeeg();
            MaakBewerking();
        }

        if (versie < 5)
            MaakZoekindex();
        MaakPadSleutel();
        MaakSnelheid();
    }

    void MaakSnelheid()
    {
        using (var info = Opdracht("SELECT COUNT(*) FROM pragma_table_info('tracks') WHERE name = 'sorteer'"))
        {
            if (Convert.ToInt32(info.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
            {
                using var alter = Opdracht("ALTER TABLE tracks ADD COLUMN sorteer TEXT NOT NULL DEFAULT ''");
                alter.ExecuteNonQuery();
            }
        }

        VulSorteer();
        using (var idx = Opdracht("CREATE INDEX IF NOT EXISTS idx_tracks_sorteer ON tracks(sorteer, id)"))
            idx.ExecuteNonQuery();
        MaakSommen();
        VernieuwSommenBinnen();
        using var versie = Opdracht("PRAGMA user_version = 7");
        versie.ExecuteNonQuery();
    }

    void VulSorteer()
    {
        while (true)
        {
            var rijen = new List<(long Id, string Sleutel)>();
            using (var sel = Opdracht("""
                SELECT id, artist, album, disc_number, track_number, title
                FROM tracks
                WHERE sorteer = ''
                LIMIT 2000
                """))
            using (var lezer = sel.ExecuteReader())
            {
                while (lezer.Read())
                {
                    rijen.Add((
                        lezer.GetInt64(0),
                        SorteerSleutel.Maak(
                            lezer.GetString(1),
                            lezer.GetString(2),
                            lezer.IsDBNull(3) ? null : lezer.GetInt32(3),
                            lezer.IsDBNull(4) ? null : lezer.GetInt32(4),
                            lezer.GetString(5))));
                }
            }

            if (rijen.Count == 0)
                return;
            Transactie(() =>
            {
                using var upd = Opdracht("UPDATE tracks SET sorteer = $s WHERE id = $id");
                var sleutel = upd.Parameters.Add("$s", SqliteType.Text);
                var id = upd.Parameters.Add("$id", SqliteType.Integer);
                foreach (var (spoor, waarde) in rijen)
                {
                    sleutel.Value = waarde;
                    id.Value = spoor;
                    upd.ExecuteNonQuery();
                }
            });
        }
    }

    void MaakSommen()
    {
        using var cmd = Opdracht("""
            CREATE TABLE IF NOT EXISTS som_album (
                album_artist TEXT NOT NULL,
                album TEXT NOT NULL,
                aantal INTEGER NOT NULL,
                duur_ms INTEGER NOT NULL,
                cover_id INTEGER NOT NULL,
                pad TEXT,
                PRIMARY KEY (album_artist, album)
            );
            CREATE TABLE IF NOT EXISTS som_artiest (
                artist TEXT NOT NULL PRIMARY KEY,
                aantal INTEGER NOT NULL,
                albums INTEGER NOT NULL,
                duur_ms INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS som_genre (
                naam TEXT NOT NULL PRIMARY KEY,
                aantal INTEGER NOT NULL,
                duur_ms INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS som_map (
                folder_path TEXT NOT NULL,
                source_id INTEGER NOT NULL,
                aantal INTEGER NOT NULL,
                duur_ms INTEGER NOT NULL,
                PRIMARY KEY (folder_path, source_id)
            );
            """);
        cmd.ExecuteNonQuery();
    }

    void MaakSchema()
    {
        using var cmd = Opdracht("""
            CREATE TABLE sources (
                id INTEGER PRIMARY KEY,
                path TEXT NOT NULL UNIQUE,
                label TEXT NOT NULL,
                added_utc TEXT NOT NULL,
                last_scan_utc TEXT,
                available INTEGER,
                disk_name TEXT NOT NULL DEFAULT '',
                disk_root TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE covers (
                id INTEGER PRIMARY KEY,
                sha TEXT NOT NULL UNIQUE,
                bytes BLOB NOT NULL
            );

            CREATE TABLE tracks (
                id INTEGER PRIMARY KEY,
                source_id INTEGER NOT NULL REFERENCES sources(id) ON DELETE CASCADE,
                file_path TEXT NOT NULL UNIQUE,
                folder_path TEXT NOT NULL,
                file_name TEXT NOT NULL,
                file_size INTEGER NOT NULL,
                modified_utc TEXT NOT NULL,
                format TEXT NOT NULL,
                duration_ms INTEGER NOT NULL,
                bitrate INTEGER,
                sample_rate INTEGER,
                channels INTEGER,
                title TEXT NOT NULL,
                artist TEXT NOT NULL,
                album_artist TEXT NOT NULL,
                album TEXT NOT NULL,
                genre TEXT NOT NULL,
                year INTEGER,
                track_number INTEGER,
                disc_number INTEGER,
                composer TEXT NOT NULL,
                comment TEXT NOT NULL,
                rating INTEGER NOT NULL DEFAULT 0,
                play_count INTEGER NOT NULL DEFAULT 0,
                last_played_utc TEXT,
                date_added_utc TEXT NOT NULL,
                missing INTEGER NOT NULL DEFAULT 0,
                read_error TEXT,
                cover_id INTEGER REFERENCES covers(id),
                cover_leeg INTEGER NOT NULL DEFAULT 0,
                edited INTEGER NOT NULL DEFAULT 0
            );

            CREATE INDEX idx_tracks_source ON tracks(source_id);
            CREATE INDEX idx_tracks_artist ON tracks(artist);
            CREATE INDEX idx_tracks_album ON tracks(album);
            CREATE INDEX idx_tracks_genre ON tracks(genre);

            CREATE TABLE playlists (
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                created_utc TEXT NOT NULL
            );

            CREATE TABLE playlist_tracks (
                playlist_id INTEGER NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
                track_id INTEGER NOT NULL REFERENCES tracks(id) ON DELETE CASCADE,
                position INTEGER NOT NULL,
                PRIMARY KEY (playlist_id, track_id)
            );

            CREATE TABLE settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE scan_issues (
                id INTEGER PRIMARY KEY,
                source_id INTEGER,
                file_path TEXT NOT NULL,
                message TEXT NOT NULL,
                created_utc TEXT NOT NULL
            );

            PRAGMA user_version = 4;
            """);
        cmd.ExecuteNonQuery();
    }

    void MaakHoezen()
    {
        using var cmd = Opdracht("""
            CREATE TABLE IF NOT EXISTS covers (
                id INTEGER PRIMARY KEY,
                sha TEXT NOT NULL UNIQUE,
                bytes BLOB NOT NULL
            );
            ALTER TABLE tracks ADD COLUMN cover_id INTEGER REFERENCES covers(id);
            ALTER TABLE tracks ADD COLUMN cover_leeg INTEGER NOT NULL DEFAULT 0;
            PRAGMA user_version = 3;
            """);
        cmd.ExecuteNonQuery();
        ZorgCoverLeeg();
    }

    void MaakBewerking()
    {
        using var cmd = Opdracht("""
            ALTER TABLE tracks ADD COLUMN edited INTEGER NOT NULL DEFAULT 0;
            PRAGMA user_version = 4;
            """);
        cmd.ExecuteNonQuery();
    }

    void MaakPadSleutel()
    {
        using (var info = Opdracht("SELECT COUNT(*) FROM pragma_table_info('tracks') WHERE name = 'path_key'"))
        {
            if (Convert.ToInt32(info.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
            {
                using var alter = Opdracht("ALTER TABLE tracks ADD COLUMN path_key TEXT NOT NULL DEFAULT ''");
                alter.ExecuteNonQuery();
            }
        }

        var rijen = new List<(long Id, string Sleutel, string Huidig, int Plays, int Rating)>();
        using (var sel = Opdracht("SELECT id, file_path, path_key, play_count, rating FROM tracks"))
        using (var lezer = sel.ExecuteReader())
        {
            while (lezer.Read())
            {
                var pad = lezer.GetString(1);
                rijen.Add((
                    lezer.GetInt64(0),
                    Paden.DatabaseSleutel(pad),
                    lezer.IsDBNull(2) ? "" : lezer.GetString(2),
                    lezer.GetInt32(3),
                    lezer.GetInt32(4)));
            }
        }

        var beste = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < rijen.Count; i++)
        {
            var rij = rijen[i];
            if (!beste.TryGetValue(rij.Sleutel, out var j))
            {
                beste[rij.Sleutel] = i;
                continue;
            }

            var houd = rijen[j];
            var beter = rij.Plays > houd.Plays
                || (rij.Plays == houd.Plays && rij.Rating > houd.Rating)
                || (rij.Plays == houd.Plays && rij.Rating == houd.Rating && rij.Id < houd.Id);
            if (beter)
                beste[rij.Sleutel] = i;
        }

        var weg = new List<long>();
        var bij = new List<(long Id, string Sleutel)>();
        for (var i = 0; i < rijen.Count; i++)
        {
            var rij = rijen[i];
            if (beste[rij.Sleutel] != i)
                weg.Add(rij.Id);
            else if (!string.Equals(rij.Huidig, rij.Sleutel, StringComparison.Ordinal))
                bij.Add((rij.Id, rij.Sleutel));
        }

        if (weg.Count > 0 || bij.Count > 0)
        {
            Transactie(() =>
            {
                if (weg.Count > 0)
                {
                    using var del = Opdracht("DELETE FROM tracks WHERE id = $id");
                    var id = del.Parameters.Add("$id", SqliteType.Integer);
                    foreach (var spoor in weg)
                    {
                        id.Value = spoor;
                        del.ExecuteNonQuery();
                    }
                }

                if (bij.Count > 0)
                {
                    using var upd = Opdracht("UPDATE tracks SET path_key = $k WHERE id = $id");
                    var id = upd.Parameters.Add("$id", SqliteType.Integer);
                    var sleutel = upd.Parameters.Add("$k", SqliteType.Text);
                    foreach (var (spoor, sleutelWaarde) in bij)
                    {
                        id.Value = spoor;
                        sleutel.Value = sleutelWaarde;
                        upd.ExecuteNonQuery();
                    }
                }
            });
        }

        using var idx = Opdracht("""
            CREATE UNIQUE INDEX IF NOT EXISTS idx_tracks_path_key ON tracks(path_key);
            CREATE INDEX IF NOT EXISTS idx_tracks_titel ON tracks(title COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS idx_tracks_bestand ON tracks(file_name COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS idx_tracks_duur ON tracks(duration_ms);
            CREATE INDEX IF NOT EXISTS idx_tracks_jaar ON tracks(year);
            CREATE INDEX IF NOT EXISTS idx_tracks_beoordeling ON tracks(rating);
            CREATE INDEX IF NOT EXISTS idx_tracks_toegevoegd ON tracks(date_added_utc);
            CREATE INDEX IF NOT EXISTS idx_tracks_afgespeeld ON tracks(play_count);
            CREATE INDEX IF NOT EXISTS idx_tracks_missing ON tracks(missing) WHERE missing = 1;
            CREATE INDEX IF NOT EXISTS idx_tracks_hoes ON tracks(cover_leeg, missing) WHERE cover_id IS NULL;
            CREATE INDEX IF NOT EXISTS idx_tracks_standaard ON tracks(
                artist COLLATE NOCASE, album COLLATE NOCASE, disc_number, track_number, title COLLATE NOCASE);
            PRAGMA user_version = 6;
            """);
        idx.ExecuteNonQuery();
    }

    void ZorgCoverLeeg()
    {
        using var info = Opdracht("SELECT COUNT(*) FROM pragma_table_info('tracks') WHERE name = 'cover_leeg'");
        if (Convert.ToInt32(info.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
            return;
        using var alter = Opdracht("ALTER TABLE tracks ADD COLUMN cover_leeg INTEGER NOT NULL DEFAULT 0");
        alter.ExecuteNonQuery();
    }

    int VolgendePositie(long playlistId)
    {
        using var cmd = Opdracht("SELECT COALESCE(MAX(position), -1) + 1 FROM playlist_tracks WHERE playlist_id = $p");
        cmd.Parameters.AddWithValue("$p", playlistId);
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    List<long> IdsBinnen(long playlistId)
    {
        using var cmd = Opdracht("""
            SELECT track_id FROM playlist_tracks
            WHERE playlist_id = $p
            ORDER BY position, track_id
            """);
        cmd.Parameters.AddWithValue("$p", playlistId);
        using var lezer = cmd.ExecuteReader();
        var ids = new List<long>();
        while (lezer.Read())
            ids.Add(lezer.GetInt64(0));
        return ids;
    }

    void Hernummer(long playlistId) => SchrijfPosities(playlistId, IdsBinnen(playlistId));

    void SchrijfPosities(long playlistId, IReadOnlyList<long> ids)
    {
        using var cmd = Opdracht("""
            UPDATE playlist_tracks SET position = $pos
            WHERE playlist_id = $p AND track_id = $t
            """);
        var p = cmd.Parameters.Add("$p", SqliteType.Integer);
        var t = cmd.Parameters.Add("$t", SqliteType.Integer);
        var pos = cmd.Parameters.Add("$pos", SqliteType.Integer);
        p.Value = playlistId;
        for (var i = 0; i < ids.Count; i++)
        {
            t.Value = ids[i];
            pos.Value = i;
            cmd.ExecuteNonQuery();
        }
    }

    void Transactie(Action werk)
    {
        using (var begin = Opdracht("BEGIN IMMEDIATE"))
            begin.ExecuteNonQuery();
        try
        {
            werk();
            using var commit = Opdracht("COMMIT");
            commit.ExecuteNonQuery();
        }
        catch
        {
            using var terug = Opdracht("ROLLBACK");
            terug.ExecuteNonQuery();
            throw;
        }
    }

    long LaatsteId()
    {
        using var cmd = Opdracht("SELECT last_insert_rowid()");
        return (long)cmd.ExecuteScalar()!;
    }

    SqliteCommand Opdracht(string sql)
    {
        var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd;
    }

    SqliteCommand OpdrachtLees(string sql)
    {
        if (_lees is null)
            throw new InvalidOperationException("De leesverbinding is nog niet open.");
        var cmd = _lees.CreateCommand();
        cmd.CommandText = sql;
        return cmd;
    }

    SqliteCommand Voorbereid(string sql)
    {
        if (_lees is null)
            throw new InvalidOperationException("De leesverbinding is nog niet open.");
        if (_voorbereid.TryGetValue(sql, out var bestaand))
        {
            bestaand.Parameters.Clear();
            return bestaand;
        }

        var cmd = _lees.CreateCommand();
        cmd.CommandText = sql;
        _voorbereid[sql] = cmd;
        return cmd;
    }

    static SourceFolder LeesBron(SqliteDataReader lezer) => new()
    {
        Id = lezer.GetInt64(0),
        Path = lezer.GetString(1),
        Label = lezer.GetString(2),
        AddedUtc = ParseTijd(lezer.GetString(3)),
        LastScanUtc = lezer.IsDBNull(4) ? null : ParseTijd(lezer.GetString(4)),
        Available = lezer.IsDBNull(5) ? null : lezer.GetInt64(5) != 0,
        DiskName = lezer.FieldCount > 6 && !lezer.IsDBNull(6) ? lezer.GetString(6) : "",
        DiskRoot = lezer.FieldCount > 7 && !lezer.IsDBNull(7) ? lezer.GetString(7) : ""
    };

    static Track LeesTrack(SqliteDataReader lezer) => new()
    {
        Id = lezer.GetInt64(0),
        SourceId = lezer.GetInt64(1),
        SourcePath = lezer.GetString(2),
        SourceLabel = lezer.GetString(3),
        SourceAvailable = lezer.IsDBNull(4) ? null : lezer.GetInt64(4) != 0,
        FilePath = lezer.GetString(5),
        FolderPath = lezer.GetString(6),
        FileName = lezer.GetString(7),
        FileSize = lezer.GetInt64(8),
        ModifiedUtc = lezer.IsDBNull(9) ? "" : lezer.GetString(9),
        Format = lezer.GetString(10),
        DurationMs = lezer.GetInt32(11),
        Bitrate = lezer.IsDBNull(12) ? null : lezer.GetInt32(12),
        SampleRate = lezer.IsDBNull(13) ? null : lezer.GetInt32(13),
        Channels = lezer.IsDBNull(14) ? null : lezer.GetInt32(14),
        Title = lezer.GetString(15),
        Artist = lezer.GetString(16),
        AlbumArtist = lezer.GetString(17),
        Album = lezer.GetString(18),
        Genre = lezer.GetString(19),
        Year = lezer.IsDBNull(20) ? null : lezer.GetInt32(20),
        TrackNumber = lezer.IsDBNull(21) ? null : lezer.GetInt32(21),
        DiscNumber = lezer.IsDBNull(22) ? null : lezer.GetInt32(22),
        Composer = lezer.GetString(23),
        Comment = lezer.GetString(24),
        Rating = lezer.GetInt32(25),
        PlayCount = lezer.GetInt32(26),
        LastPlayedUtc = lezer.IsDBNull(27) ? null : ParseTijd(lezer.GetString(27)),
        DateAddedUtc = ParseTijd(lezer.GetString(28)),
        Missing = lezer.GetInt64(29) != 0,
        ReadError = lezer.IsDBNull(30) ? null : lezer.GetString(30),
        DiskName = SchijfVeld(lezer, 31, lezer.GetString(2)),
        DiskRoot = SchijfVeld(lezer, 32, lezer.GetString(2), wortel: true),
        CoverId = lezer.FieldCount > 33 && !lezer.IsDBNull(33) ? lezer.GetInt64(33) : 0
    };

    static string SchijfVeld(SqliteDataReader lezer, int index, string bronPad, bool wortel = false)
    {
        var waarde = lezer.FieldCount > index && !lezer.IsDBNull(index) ? lezer.GetString(index) : "";
        if (!string.IsNullOrWhiteSpace(waarde))
            return waarde;
        var afgeleid = Schijven.Van(bronPad);
        return wortel ? afgeleid.Wortel : afgeleid.Naam;
    }

    static string Tijd(DateTime utc) =>
        utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    static DateTime ParseTijd(string tekst) =>
        DateTime.Parse(tekst, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
