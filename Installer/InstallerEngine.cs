using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace CatCursorSetup;

public static class InstallerEngine
{
    public const string AppName = "CatCursor";
    public const string AppVersion = "2.2.0";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CatCursor";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    public static string InstalledExePath => Path.Combine(InstallDir, "CatCursor.exe");
    public static string InstalledIconPath => Path.Combine(InstallDir, "CatCursor.ico");
    public static string InstalledUninstallerPath => Path.Combine(InstallDir, "CatCursor-Setup.exe");

    public static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CatCursor.lnk");

    public static string StartMenuDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", AppName);

    public static bool IsAlreadyInstalled() => File.Exists(InstalledExePath);

    public static void Install(
        bool addToStartup,
        bool createDesktopShortcut,
        bool createStartMenuShortcut,
        bool launchAfterInstall,
        Action<string>? reportStatus = null)
    {
        reportStatus?.Invoke("Stopping any running CatCursor instance...");
        StopRunningCatCursor();

        reportStatus?.Invoke($"Installing files to {InstallDir}...");
        Directory.CreateDirectory(InstallDir);

        ExtractEmbeddedPayload(InstallDir);
        ExtractEmbeddedIcon(InstalledIconPath);

        // Copy this setup executable into InstallDir so Windows "Uninstall" works cleanly later
        var currentSetupExe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(currentSetupExe) &&
            File.Exists(currentSetupExe) &&
            !string.Equals(Path.GetFullPath(currentSetupExe), Path.GetFullPath(InstalledUninstallerPath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(currentSetupExe, InstalledUninstallerPath, overwrite: true);
        }

        // Configure Windows Startup registry key + sync settings.json
        reportStatus?.Invoke(addToStartup ? "Adding CatCursor to Windows Startup..." : "Configuring startup preference...");
        SetWindowsStartup(addToStartup);
        UpdateAppSettingsStartupFlag(addToStartup);

        // Shortcuts
        if (createDesktopShortcut)
        {
            reportStatus?.Invoke("Creating Desktop shortcut...");
            CreateShortcut(DesktopShortcutPath, InstalledExePath, "", InstalledIconPath, "CatCursor Desktop Companion");
        }

        if (createStartMenuShortcut)
        {
            reportStatus?.Invoke("Creating Start Menu shortcuts...");
            Directory.CreateDirectory(StartMenuDir);
            CreateShortcut(
                Path.Combine(StartMenuDir, "CatCursor.lnk"),
                InstalledExePath,
                "",
                InstalledIconPath,
                "CatCursor Desktop Companion");
            CreateShortcut(
                Path.Combine(StartMenuDir, "Uninstall CatCursor.lnk"),
                InstalledUninstallerPath,
                "--uninstall",
                InstalledIconPath,
                "Uninstall CatCursor");
        }

        // Register in Windows Installed Apps (Add/Remove Programs)
        reportStatus?.Invoke("Registering in Windows Installed Apps...");
        RegisterUninstallEntry();

        if (launchAfterInstall && File.Exists(InstalledExePath))
        {
            reportStatus?.Invoke("Launching CatCursor...");
            Process.Start(new ProcessStartInfo
            {
                FileName = InstalledExePath,
                WorkingDirectory = InstallDir,
                UseShellExecute = true
            });
        }

        reportStatus?.Invoke("Installation complete!");
    }

    public static void Uninstall(Action<string>? reportStatus = null)
    {
        reportStatus?.Invoke("Stopping CatCursor...");
        StopRunningCatCursor();

        reportStatus?.Invoke("Removing from Windows Startup...");
        SetWindowsStartup(false);

        reportStatus?.Invoke("Removing shortcuts...");
        TryDeleteFile(DesktopShortcutPath);
        TryDeleteDirectory(StartMenuDir);

        reportStatus?.Invoke("Removing Windows Installed Apps entry...");
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch { }

        reportStatus?.Invoke("Removing installed files...");
        if (Directory.Exists(InstallDir))
        {
            var currentExe = Environment.ProcessPath ?? string.Empty;
            foreach (var file in Directory.GetFiles(InstallDir))
            {
                if (!string.Equals(Path.GetFullPath(file), Path.GetFullPath(currentExe), StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(file);
                }
            }
        }

        reportStatus?.Invoke("CatCursor has been uninstalled.");
    }

    private static void StopRunningCatCursor()
    {
        foreach (var proc in Process.GetProcessesByName("CatCursor"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(2000);
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }
        Thread.Sleep(250);
    }

    private static void ExtractEmbeddedPayload(string destinationDir)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("CatCursorPayload.zip")
            ?? throw new InvalidOperationException("Embedded CatCursorPayload.zip not found.");
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var outPath = Path.Combine(destinationDir, entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            entry.ExtractToFile(outPath, overwrite: true);
        }
    }

    private static void ExtractEmbeddedIcon(string iconPath)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("CatCursor.ico");
        if (stream == null) return;
        using var fs = File.Create(iconPath);
        stream.CopyTo(fs);
    }

    private static void SetWindowsStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (enabled)
        {
            key.SetValue(AppName, $"\"{InstalledExePath}\" --minimized");
        }
        else if (key.GetValue(AppName) != null)
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }

    private static void UpdateAppSettingsStartupFlag(bool enabled)
    {
        try
        {
            var settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
            Directory.CreateDirectory(settingsDir);
            var settingsPath = Path.Combine(settingsDir, "settings.json");

            JsonObject obj;
            if (File.Exists(settingsPath))
            {
                obj = JsonNode.Parse(File.ReadAllText(settingsPath)) as JsonObject ?? new JsonObject();
            }
            else
            {
                obj = new JsonObject();
            }

            obj["StartWithWindows"] = enabled;
            File.WriteAllText(settingsPath, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private static void RegisterUninstallEntry()
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath, writable: true);
        key.SetValue("DisplayName", "CatCursor — Desktop Companion");
        key.SetValue("DisplayVersion", AppVersion);
        key.SetValue("Publisher", "CatCursor");
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("DisplayIcon", InstalledIconPath);
        key.SetValue("UninstallString", $"\"{InstalledUninstallerPath}\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void CreateShortcut(string lnkPath, string targetPath, string arguments, string iconPath, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic? shell = Activator.CreateInstance(shellType);
        if (shell == null) return;

        try
        {
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = targetPath;
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = Path.GetDirectoryName(targetPath);
            shortcut.IconLocation = iconPath;
            shortcut.Description = description;
            shortcut.Save();
        }
        catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
