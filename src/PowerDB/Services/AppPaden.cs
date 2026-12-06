namespace PowerDB.Services;

public static class AppPaden
{
    public static string GegevensMap()
    {
        string root;
        if (OperatingSystem.IsMacOS())
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
        else if (OperatingSystem.IsWindows())
            root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        else
            root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var map = Path.Combine(root, "PowerDB");
        Directory.CreateDirectory(map);
        return map;
    }

    public static string DatabasePad()
    {
        var map = GegevensMap();
        var nieuw = Path.Combine(map, "database.db");
        var oud = Path.Combine(map, "bibliotheek.db");
        if (!File.Exists(nieuw) && File.Exists(oud))
        {
            File.Move(oud, nieuw);
            Verplaats(oud + "-wal", nieuw + "-wal");
            Verplaats(oud + "-shm", nieuw + "-shm");
        }

        return nieuw;
    }

    static void Verplaats(string van, string naar)
    {
        if (File.Exists(van) && !File.Exists(naar))
            File.Move(van, naar);
    }
}
