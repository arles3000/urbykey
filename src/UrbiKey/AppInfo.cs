namespace UrbiKey;

public static class AppInfo
{
    /// <summary>Sale del &lt;Version&gt; del .csproj. Cambiarla solo ahí.</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static string Title => $"UrbiKey v{Version}";
}
