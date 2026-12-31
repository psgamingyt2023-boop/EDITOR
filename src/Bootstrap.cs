using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace BanasthaliEditor;

/// <summary>
/// The app carries the site and its own PHP inside the exe, so one double-click
/// is all it takes: nothing to install, no folder to pick, no pairing.
///
/// First run unpacks them into a folder beside the exe. If that folder is not
/// writable (running from a read-only place, or from inside the zip), it falls
/// back to %LOCALAPPDATA%\BanasthaliEditor. Everything the app writes lives in
/// that one folder: the site he edits, its storage, and its settings.
/// </summary>
public static class Bootstrap
{
    public static string DataFolder { get; private set; } = "";
    public static string SiteFolder => Path.Combine(DataFolder, "site");
    public static string PhpPath => Path.Combine(DataFolder, "php", "php.exe");
    public static bool Ready { get; private set; }

    public static void Prepare()
    {
        try
        {
            DataFolder = PickFolder();
            Directory.CreateDirectory(DataFolder);

            ExtractFile("php.exe", PhpPath);

            // Only unpack the site once: after that the folder is his, with his
            // edits in storage/content, and a later version must not overwrite it.
            if (!File.Exists(Path.Combine(SiteFolder, "index.php")))
            {
                ExtractSite();
            }

            Ready = File.Exists(PhpPath) && File.Exists(Path.Combine(SiteFolder, "index.php"));
        }
        catch
        {
            // If the payload cannot be unpacked the app still opens; it will ask
            // where the site is, which is better than refusing to start.
            Ready = false;
        }
    }

    private static string PickFolder()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "Banasthali-Editor-Data");

        // Opened straight from a zip, Windows runs the exe out of a temp folder
        // that is thrown away when the window closes. His edits must not go
        // there, so a temp location is treated as not writable for our purposes.
        if (IsTempFolder(AppContext.BaseDirectory))
        {
            return LocalData();
        }

        try
        {
            Directory.CreateDirectory(beside);
            var probe = Path.Combine(beside, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return beside;
        }
        catch
        {
            // Not writable: use the per-user folder instead.
        }

        return LocalData();
    }

    private static bool IsTempFolder(string folder)
    {
        var temp = Path.GetTempPath();
        return !string.IsNullOrEmpty(temp) &&
               folder.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
    }

    private static string LocalData()
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BanasthaliEditor");
        Directory.CreateDirectory(local);
        return local;
    }

    private static Stream? Resource(string suffix)
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return assembly.GetManifestResourceStream(name);
            }
        }
        return null;
    }

    private static void ExtractFile(string suffix, string target)
    {
        if (File.Exists(target))
        {
            return;
        }
        var folder = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }
        using var stream = Resource(suffix);
        if (stream is null)
        {
            return;
        }
        using var file = File.Create(target);
        stream.CopyTo(file);
    }

    private static void ExtractSite()
    {
        using var stream = Resource("site.zip");
        if (stream is null)
        {
            return;
        }
        Directory.CreateDirectory(SiteFolder);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        zip.ExtractToDirectory(SiteFolder, overwriteFiles: true);
    }
}
