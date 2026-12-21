using System.Reflection;

namespace CrowLink;

public static class AppIdentity
{
    public static Version Version => typeof(AppIdentity).Assembly.GetName().Version is { } version
        ? new Version(version.Major, version.Minor, Math.Max(0, version.Build)) : new Version(2, 5, 0);
    public static string DisplayVersion
    {
        get
        {
            var value = typeof(AppIdentity).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;
            return string.IsNullOrWhiteSpace(value)
                ? Version.ToString(3)
                : value.Split('+', 2)[0];
        }
    }

    public static string Title => $"CrowLink {DisplayVersion}";
    public static string SettingsTitle => $"{Title} 설정";
    public static string SettingsSubtitle => $"{Title} · 연결, 승인 및 휴대폰";
    public static string HelpTitle => $"{Title} 도움말";
}
