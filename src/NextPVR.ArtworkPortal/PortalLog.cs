namespace NextPVR.ArtworkPortal;

public static class PortalLog
{
    private static readonly object Gate = new();

    public static void Info(string message)
    {
        lock (Gate) Console.WriteLine($"[artwork-portal] {message}");
    }

    public static void Warn(string message)
    {
        lock (Gate) Console.WriteLine($"[artwork-portal] WARN {message}");
    }

    public static void Error(string message, Exception? ex = null)
    {
        lock (Gate)
        {
            Console.Error.WriteLine($"[artwork-portal] ERROR {message}");
            if (ex != null) Console.Error.WriteLine(ex);
        }
    }

    public static string LogT(string key, IReadOnlyDictionary<string, object?>? vars = null)
        => PortalI18n.Translate(PortalI18n.ResolveSystem(), key, vars);
}
