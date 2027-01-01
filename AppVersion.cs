using System;
using System.Reflection;

namespace KZip;

internal static class AppVersion
{
    public static string Display { get; } = Resolve();

    public static string Full { get; } =
        typeof(AppVersion).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    private static string Resolve()
    {
        var asm = typeof(AppVersion).Assembly;

        try
        {
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            if (!string.IsNullOrWhiteSpace(info))
            {
                var plus = info.IndexOf('+');

                return plus > 0 ? info[..plus] : info.Trim();
            }
        }
        catch
        {
        }

        var v = asm.GetName().Version;

        return v is null ? "0.0.0" : v.Major + "." + v.Minor + "." + v.Build;
    }
}
