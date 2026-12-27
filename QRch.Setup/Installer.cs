using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace QRch.Setup;

internal static class Installer
{
    public const string AppName = "QRch";
    public const string AppVersion = "1.0.0";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\QRch";
    private const string PayloadResource = "QRchPayload.zip";

    public static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", AppName);

    public static string? GetInstalledDirectory()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        return key?.GetValue("InstallLocation") as string;
    }

    public static void Install(string targetDir, bool startMenuShortcut, bool desktopShortcut,
        IProgress<(int Percent, string Message)> progress, CancellationToken cancellationToken)
    {
        progress.Report((2, "Preparing installation..."));
        Directory.CreateDirectory(targetDir);

        var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource)
            ?? throw new InvalidOperationException("Application payload is missing from the installer.");

        var root = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using (payload)
        using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
        {
            var total = zip.Entries.Count;
            var done = 0;
            foreach (var entry in zip.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var dest = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Invalid entry in application payload.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (!entry.FullName.EndsWith('/'))
                {
                    entry.ExtractToFile(dest, overwrite: true);
                }

                done++;
                if (done % 3 == 0 || done == total)
                {
                    var percent = 5 + (int)((double)done / total * 80);
                    progress.Report((percent, $"Copying application files ({done}/{total})..."));
                }
            }
        }

        var appExe = Path.Combine(targetDir, "QRch.exe");
        if (!File.Exists(appExe))
        {
            throw new InvalidOperationException("QRch.exe was not found in the extracted files.");
        }

        progress.Report((88, "Creating shortcuts..."));
        var programsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
        var startMenuLink = Path.Combine(programsDir, $"{AppName}.lnk");
        var desktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            $"{AppName}.lnk");

        if (startMenuShortcut)
        {
            Directory.CreateDirectory(programsDir);
            CreateShortcut(startMenuLink, appExe, targetDir, "Turn links into QR codes — offline");
        }
        else if (File.Exists(startMenuLink))
        {
            File.Delete(startMenuLink);
        }

        if (desktopShortcut)
        {
            CreateShortcut(desktopLink, appExe, targetDir, "Turn links into QR codes — offline");
        }
        else if (File.Exists(desktopLink))
        {
            File.Delete(desktopLink);
        }

        progress.Report((94, "Registering with Windows..."));
        var setupExe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(setupExe) && File.Exists(setupExe) &&
            !string.Equals(Path.GetFullPath(setupExe), Path.GetFullPath(appExe), StringComparison.OrdinalIgnoreCase))
        {
            var uninstaller = Path.Combine(targetDir, "Uninstall.exe");
            if (!string.Equals(Path.GetFullPath(setupExe), Path.GetFullPath(uninstaller), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(setupExe, uninstaller, overwrite: true);
            }
        }

        WriteUninstallRegistry(targetDir, Path.Combine(targetDir, "Uninstall.exe"));
        progress.Report((100, "Installation complete."));
    }

    private static void WriteUninstallRegistry(string targetDir, string uninstaller)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", AppVersion);
        key.SetValue("Publisher", AppName);
        key.SetValue("InstallLocation", targetDir);
        key.SetValue("UninstallString", $"\"{uninstaller}\" --uninstall");
        key.SetValue("DisplayIcon", Path.Combine(targetDir, "QRch.exe"));
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        var sizeKb = Directory.Exists(targetDir)
            ? Directory.GetFiles(targetDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024
            : 0;
        key.SetValue("EstimatedSize", (int)Math.Min(sizeKb, int.MaxValue), RegistryValueKind.DWord);
    }

    public static void Uninstall(string runningExe)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
        {
            var targetDir = key?.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(targetDir) && Directory.Exists(targetDir) && IsSafeToDelete(targetDir))
            {
                DeleteDirectoryExceptSelf(targetDir, runningExe);
            }
        }

        var programsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
        DeleteIfExists(Path.Combine(programsDir, $"{AppName}.lnk"));
        DeleteIfExists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            $"{AppName}.lnk"));

        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
    }

    private static bool IsSafeToDelete(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var userProfile = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return full.StartsWith(userProfile + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
               File.Exists(Path.Combine(full, "QRch.exe"));
    }

    private static void DeleteDirectoryExceptSelf(string dir, string runningExe)
    {
        var fullDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
        var self = string.IsNullOrWhiteSpace(runningExe) ? string.Empty : Path.GetFullPath(runningExe);

        foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFullPath(file), self, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try { File.Delete(file); } catch (IOException) { }
        }

        foreach (var sub in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories)
                     .OrderByDescending(p => p.Length))
        {
            try { if (!Directory.EnumerateFileSystemEntries(sub).Any()) Directory.Delete(sub); } catch (IOException) { }
        }

        if (!string.IsNullOrEmpty(self) && self.StartsWith(fullDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            // Windows cannot delete the currently running uninstaller; remove it at next logoff/restart.
            MoveFileEx(self, null, MoveFileDelayUntilReboot);
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException) { }
        }
        else
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static void DeleteIfExists(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    private const uint MoveFileDelayUntilReboot = 0x00000004;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

    private static void CreateShortcut(string linkPath, string targetPath, string workingDir, string description)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(targetPath);
            link.SetWorkingDirectory(workingDir);
            link.SetDescription(description);
            link.SetIconLocation(targetPath, 0);
            ((IPersistFile)link).Save(linkPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010C-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}
