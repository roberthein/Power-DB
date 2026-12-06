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

    public static string DatabasePad() => Path.Combine(GegevensMap(), "bibliotheek.db");
}
