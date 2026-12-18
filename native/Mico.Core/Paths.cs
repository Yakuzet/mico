namespace Mico.Core;

/// <summary>Where the MICO folder (mico.js, carts/, mico.ico) and the user profile are.</summary>
public static class Paths
{
    static string? root;

    /// <summary>The MICO folder: MICO_ROOT, else the first folder above the program that has carts/ and mico.ico.</summary>
    public static string Root => root ??= FindRoot();

    public static string Carts => Path.Combine(Root, "carts");

    /// <summary>Settings and saved state (%APPDATA%\MICO); MICO_PROFILE replaces it.</summary>
    public static string Profile
    {
        get
        {
            var p = Environment.GetEnvironmentVariable("MICO_PROFILE");
            if (string.IsNullOrEmpty(p)) p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MICO");
            Directory.CreateDirectory(p);
            return p;
        }
    }

    static string FindRoot()
    {
        var env = Environment.GetEnvironmentVariable("MICO_ROOT");
        if (!string.IsNullOrEmpty(env)) return Path.GetFullPath(env);
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "carts")) && File.Exists(Path.Combine(d.FullName, "mico.ico")))
                return d.FullName;
        return AppContext.BaseDirectory;
    }
}
