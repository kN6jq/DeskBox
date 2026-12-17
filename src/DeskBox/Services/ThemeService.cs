using System.Windows;
using Microsoft.Win32;
using ThemeMode = DeskBox.Models.ThemeMode;

namespace DeskBox.Services;


public interface IThemeService
{
    ThemeMode Current { get; }

    void Apply(ThemeMode mode);
}

public sealed class ThemeService : IThemeService
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public ThemeMode Current { get; private set; } = ThemeMode.System;

    public void Apply(ThemeMode mode)
    {
        Current = mode;
        var effective = mode == ThemeMode.System
            ? (IsSystemLightTheme() ? ThemeMode.Light : ThemeMode.Dark)
            : mode;

        var uri = new Uri(
            effective == ThemeMode.Dark
                ? "pack://application:,,,/DeskBox;component/Themes/Dark.xaml"
                : "pack://application:,,,/DeskBox;component/Themes/Light.xaml",
            UriKind.Absolute);

        try
        {
            var dictionary = new ResourceDictionary { Source = uri };
            var merged = Application.Current.Resources.MergedDictionaries;

            if (merged.Count > 0) merged[0] = dictionary;
            else merged.Add(dictionary);
        }
        catch (Exception)
        {
        }
    }

    private static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, false);
            
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch
        {
            return true;
        }
    }
}
