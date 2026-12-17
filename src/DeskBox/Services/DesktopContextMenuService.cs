using Microsoft.Win32;

namespace DeskBox.Services;


public interface IDesktopContextMenuService
{
    void Apply(bool enabled);
}

public sealed class DesktopContextMenuService : IDesktopContextMenuService
{
    private const string ShellRoot = @"Software\Classes\DesktopBackground\Shell";
    private const string MenuKeyName = "DeskBox";
    private const string MenuText = "DeskBox 桌面整理";

    private readonly string _commandPrefix;

    private static readonly (string Key, string Text, string Argument)[] Items =
    {
        ("01organize", "一键整理桌面", "--organize"),
        ("02restore", "还原整理", "--restore"),
        ("03show", "打开管理窗口", "--show")
    };

    public DesktopContextMenuService()
        : this(BuildCommandPrefix())
    {
    }

    public DesktopContextMenuService(string commandPrefix)
    {
        _commandPrefix = commandPrefix;
    }

    public static string BuildCommandPrefix()
    {
        var processPath = Environment.ProcessPath;

        if (!string.IsNullOrWhiteSpace(processPath) &&
            Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var dll = GetManagedEntryPath();
            if (!string.IsNullOrWhiteSpace(dll))
            {
                return $"\"{processPath}\" \"{dll}\"";
            }
        }

        if (!string.IsNullOrWhiteSpace(processPath))
        {
            return $"\"{processPath}\"";
        }

        var entry = GetManagedEntryPath();
        return string.IsNullOrWhiteSpace(entry) ? string.Empty : $"\"{entry}\"";
    }

    private static string? GetManagedEntryPath()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 0 &&
            args[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(args[0]))
        {
            return Path.GetFullPath(args[0]);
        }

        var candidate = Path.Combine(AppContext.BaseDirectory, "DeskBox.dll");
        return File.Exists(candidate) ? candidate : null;
    }

    public void Apply(bool enabled)
    {
        try
        {
            foreach (var name in new[] { "DeskBoxOrganize", "DeskBoxRestore", "DeskBoxShow" })
            {
                Registry.CurrentUser.DeleteSubKeyTree($@"{ShellRoot}\{name}", throwOnMissingSubKey: false);
            }

            var menuPath = $@"{ShellRoot}\{MenuKeyName}";

            if (!enabled || string.IsNullOrWhiteSpace(_commandPrefix))
            {
                Registry.CurrentUser.DeleteSubKeyTree(menuPath, throwOnMissingSubKey: false);
                return;
            }

            using var menuKey = Registry.CurrentUser.CreateSubKey(menuPath);
            if (menuKey is null) return;

            menuKey.DeleteValue(string.Empty, throwOnMissingValue: false);
            menuKey.SetValue("MUIVerb", MenuText, RegistryValueKind.String);
            menuKey.SetValue("SubCommands", string.Empty, RegistryValueKind.String);
            menuKey.SetValue("Icon", IconValue(), RegistryValueKind.String);
            menuKey.SetValue("Position", "Bottom", RegistryValueKind.String);

            foreach (var (name, text, argument) in Items)
            {
                using var itemKey = menuKey.CreateSubKey($@"shell\{name}");
                if (itemKey is null) continue;

                itemKey.SetValue(string.Empty, text, RegistryValueKind.String);
                itemKey.SetValue("MUIVerb", text, RegistryValueKind.String);
                itemKey.SetValue("Icon", IconValue(), RegistryValueKind.String);

                using var commandKey = itemKey.CreateSubKey("command");
                commandKey?.SetValue(string.Empty, $"{_commandPrefix} {argument}", RegistryValueKind.String);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("ContextMenu", ex);
        }
    }

    private static string IconValue()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{processPath}\",0";
        }

        var entry = GetManagedEntryPath();
        return string.IsNullOrWhiteSpace(entry) ? string.Empty : $"\"{entry}\",0";
    }
}
