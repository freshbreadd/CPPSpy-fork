using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace CppSpy.App.Services;

public static class ThemeBus
{
    public static bool IsDark { get; private set; }
    public static event Action? Changed;

    public static void Update()
    {
        bool systemDark = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme",
            1) is int value && value == 0;
        IsDark = Application.Current.ThemeMode == ThemeMode.Dark
            || Application.Current.ThemeMode == ThemeMode.System && systemDark;
        Changed?.Invoke();
    }
}
