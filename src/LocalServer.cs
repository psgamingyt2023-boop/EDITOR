using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BanasthaliEditor;

/// <summary>
/// Runs the site on this machine with the PHP that ships beside the app, so the
/// editor works with nothing installed: no XAMPP, no terminal, no PHP on PATH.
/// </summary>
public sealed class LocalServer : IDisposable
{
    private Process? _process;

    public int Port { get; private set; }

    public string Url => $"http://127.0.0.1:{Port}";

    public static string PhpPath =>
        File.Exists(Bootstrap.PhpPath)
            ? Bootstrap.PhpPath
            : Path.Combine(AppContext.BaseDirectory, "php", "php.exe");

    public static bool PhpAvailable => File.Exists(PhpPath);

    /// <summary>The editor token this site uses, read from its storage folder.</summary>
    public static string? ReadToken(string folder)
    {
        var file = Path.Combine(folder, "storage", "app-token.php");
        if (!File.Exists(file))
        {
            return null;
        }
        var match = Regex.Match(File.ReadAllText(file), @"'token'\s*=>\s*'([a-f0-9]{32,})'");
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// A folder that has never been paired gets a token now, by running the
    /// site's own tools/token.php. The app owns the folder in local mode, so
    /// there is nobody else to ask.
    /// </summary>
    public static string EnsureToken(string folder)
    {
        var existing = ReadToken(folder);
        if (existing is not null)
        {
            return existing;
        }
        var script = Path.Combine(folder, "tools", "token.php");
        if (!File.Exists(script))
        {
            throw new FileNotFoundException(
                "That folder has no tools/token.php, so it is not the school site folder.");
        }
        var info = new ProcessStartInfo(PhpPath, "\"" + script + "\"")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(info) ?? throw new InvalidOperationException("PHP did not run.");
        process.WaitForExit(15000);
        return ReadToken(folder) ?? throw new InvalidOperationException("Could not create a token in that folder.");
    }

    public async Task<string> StartAsync(string folder, CancellationToken cancel = default)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException("That folder does not exist: " + folder);
        }
        if (!PhpAvailable)
        {
            throw new FileNotFoundException("The bundled PHP runtime is missing from the app folder.");
        }

        Port = FreePort();
        var router = Path.Combine(folder, "router.php");
        var args = router.Length > 0 && File.Exists(router)
            ? $"-S 127.0.0.1:{Port} -t \"{folder}\" \"{router}\""
            : $"-S 127.0.0.1:{Port} -t \"{folder}\"";

        var info = new ProcessStartInfo(PhpPath, args)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        _process = Process.Start(info) ?? throw new InvalidOperationException("PHP did not start.");
        _process.OutputDataReceived += (_, _) => { };
        _process.ErrorDataReceived += (_, _) => { };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();

        for (var i = 0; i < 60; i++)
        {
            cancel.ThrowIfCancellationRequested();
            if (_process.HasExited)
            {
                throw new InvalidOperationException("PHP stopped immediately. Check the site folder has an index.php.");
            }
            if (CanConnect(Port))
            {
                return Url;
            }
            await Task.Delay(150, cancel);
        }
        throw new TimeoutException("PHP did not answer on port " + Port + ".");
    }

    private static bool CanConnect(int port)
    {
        try
        {
            using var client = new TcpClient();
            var task = client.ConnectAsync("127.0.0.1", port);
            return task.Wait(300) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static int FreePort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public void Dispose()
    {
        try
        {
            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // The process is already gone.
        }
        _process?.Dispose();
        _process = null;
    }
}
