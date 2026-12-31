using System;
using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BanasthaliEditor;

/// <summary>
/// The app window: the school's own site, opened in edit mode, with the editor's
/// controls injected by the site itself. Nothing about the site is re-drawn here,
/// so what the office sees in this window is exactly what visitors get.
/// </summary>
public sealed class EditorForm : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly ToolStripStatusLabel _status = new("Starting…") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly AppSettings _settings;
    private readonly LocalServer _local = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private string _baseUrl = "";

    public EditorForm()
    {
        _settings = AppSettings.Load();

        Text = "Banasthali editor";
        Width = Math.Max(900, _settings.WindowWidth);
        Height = Math.Max(620, _settings.WindowHeight);
        MinimumSize = new Size(880, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(18, 26, 23);
        if (_settings.Maximised)
        {
            WindowState = FormWindowState.Maximized;
        }

        var status = new StatusStrip { SizingGrip = false };
        status.Items.Add(_status);
        Controls.Add(_web);
        Controls.Add(status);

        BuildMenu();
    }

    private void BuildMenu()
    {
        var menu = new MenuStrip { BackColor = Color.FromArgb(246, 244, 238) };

        var site = new ToolStripMenuItem("&Site");
        site.DropDownItems.Add(ItemAsync("&Change site…", ChangeSite));
        site.DropDownItems.Add(Item("&Reload", () => { if (_web.CoreWebView2 is not null) { _web.Reload(); } }));
        site.DropDownItems.Add(new ToolStripSeparator());
        site.DropDownItems.Add(ItemAsync("&Publish static demo", Publish));
        site.DropDownItems.Add(Item("Open the &public site", () => OpenExternal(PublicUrl())));
        site.DropDownItems.Add(new ToolStripSeparator());
        site.DropDownItems.Add(Item("E&xit", () => Close()));

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add(Item("&How this works", ShowHelp));
        help.DropDownItems.Add(Item("&About", ShowAbout));

        menu.Items.Add(site);
        menu.Items.Add(help);
        MainMenuStrip = menu;
        Controls.Add(menu);
    }

    /// <summary>
    /// True when the failure is the one missing piece this app does not carry:
    /// the WebView2 runtime. Matched by type name and message so the app builds
    /// against any version of the WebView2 SDK.
    /// </summary>
    private static bool IsWebView2Missing(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            if (e.GetType().Name.Contains("WebView2RuntimeNotFound", StringComparison.Ordinal))
            {
                return true;
            }
            if (e.Message.Contains("WebView2", StringComparison.OrdinalIgnoreCase) &&
                e.Message.Contains("not", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static ToolStripMenuItem Item(string text, Action action)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }

    private static ToolStripMenuItem ItemAsync(string text, Func<Task> action)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += async (_, _) => await action();
        return item;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        await StartAsync();
    }

    private async Task StartAsync()
    {
        // A build that carries the site opens it with no questions: this is the
        // double-click case, where the folder to edit is the one in the exe.
        if (Bootstrap.Ready &&
            (!_settings.IsPaired || !_settings.UseLocal ||
             !string.Equals(_settings.LocalFolder, Bootstrap.SiteFolder, StringComparison.OrdinalIgnoreCase)))
        {
            _settings.UseLocal = true;
            _settings.LocalFolder = Bootstrap.SiteFolder;
            _settings.Save();
        }

        if (!_settings.IsPaired)
        {
            if (!await Pair())
            {
                Close();
                return;
            }
        }
        await ConnectAsync();
    }

    private async Task<bool> Pair()
    {
        using var form = new PairingForm(_settings);
        return form.ShowDialog(this) == DialogResult.OK;
    }

    private async Task ChangeSite()
    {
        if (await Pair())
        {
            _web.CoreWebView2?.Stop();
            await ConnectAsync();
        }
    }

    private async Task ConnectAsync()
    {
        try
        {
            if (_settings.UseLocal)
            {
                _status.Text = "Starting the site on this PC…";
                _baseUrl = await _local.StartAsync(_settings.LocalFolder);
                _settings.Token = LocalServer.EnsureToken(_settings.LocalFolder);
                _settings.Save();
            }
            else
            {
                _baseUrl = _settings.BaseUrl.TrimEnd('/');
            }

            if (_web.CoreWebView2 is null)
            {
                _status.Text = "Starting the editor…";
                var dataFolder = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BanasthaliEditor", "webview");
                var env = await CoreWebView2Environment.CreateAsync(null, dataFolder, null);
                await _web.EnsureCoreWebView2Async(env);

                _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                _web.CoreWebView2.NewWindowRequested += (_, args) =>
                {
                    args.Handled = true;
                    OpenExternal(args.Uri);
                };
                _web.CoreWebView2.NavigationCompleted += (_, args) =>
                {
                    _status.Text = args.IsSuccess
                        ? (_settings.UseLocal ? "Editing the copy on this PC" : "Connected to " + _baseUrl)
                        : "The site did not load. Check it is running and the token is current.";
                };
            }

            // Trade the token for the session cookie here, over a header, so the
            // token never appears in a URL, a page or a log line. The cookie is
            // what the page runs on.
            _status.Text = "Signing in…";
            await ApplySessionCookieAsync();

            _status.Text = "Loading the site…";
            _web.Source = new Uri(_baseUrl + "/?edit=1");
            Text = "Banasthali editor · " + (_settings.UseLocal ? "this PC" : new Uri(_baseUrl).Host);
        }
        catch (Exception ex) when (IsWebView2Missing(ex))
        {
            // The one component this app does not carry. Say what it is, how to
            // fix it, and where to get it, in plain words.
            _status.Text = "Microsoft Edge WebView2 is missing.";
            MessageBox.Show(this,
                "This PC is missing Microsoft Edge WebView2, the part of Windows the editor draws its window with.\n\n" +
                "Install it once from Microsoft, free, then open BanasthaliEditor again:\n" +
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703",
                "Banasthali editor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        catch (Exception ex)
        {
            _status.Text = "Could not open the site.";
            MessageBox.Show(this, ex.Message, "Banasthali editor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>
    /// Ask the site for a signed session cookie and put it in the web view's
    /// cookie jar. The master token stays in this process.
    /// </summary>
    private async Task ApplySessionCookieAsync()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/api.php?action=session");
        req.Headers.Add("X-BPS-Token", _settings.Token);
        using var res = await Http.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                "The site would not open an editing session. " +
                ((int)res.StatusCode == 401
                    ? "The token is not current: run php tools/token.php on the server and pair again."
                    : "It answered " + (int)res.StatusCode + ". " + body));
        }
        using var doc = System.Text.Json.JsonDocument.Parse(body);
        var cookie = doc.RootElement.GetProperty("cookie");
        var name = cookie.GetProperty("name").GetString() ?? "bps_edit";
        var value = cookie.GetProperty("value").GetString() ?? "";
        var expires = cookie.GetProperty("expires").GetInt64();

        var host = new Uri(_baseUrl).Host;
        var manager = _web.CoreWebView2!.CookieManager;
        var c = manager.CreateCookie(name, value, host, "/");
        c.Expires = DateTimeOffset.FromUnixTimeSeconds(expires).UtcDateTime;
        c.IsHttpOnly = true;
        c.SameSite = CoreWebView2CookieSameSiteKind.Lax;
        c.IsSecure = _baseUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase);
        manager.AddOrUpdateCookie(c);
    }

    private string PublicUrl()
    {
        var url = _settings.UseLocal ? _baseUrl : _settings.BaseUrl.TrimEnd('/');
        return string.IsNullOrEmpty(url) ? "about:blank" : url + "/";
    }

    private async Task Publish()
    {
        try
        {
            _status.Text = "Publishing…";
            var req = new HttpRequestMessage(HttpMethod.Post, PublicUrl() + "api.php?action=publish");
            req.Headers.Add("X-BPS-Token", _settings.Token);
            using var res = await Http.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
            {
                MessageBox.Show(this, body, "Publish failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _status.Text = "Publish failed.";
                return;
            }
            _status.Text = "Static demo rebuilt.";
            MessageBox.Show(this,
                "The static demo has been rebuilt from what is on the site now.\n\n" +
                "It is the build/ folder inside the site, ready to open or zip.",
                "Published", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            _status.Text = "Publish failed.";
            MessageBox.Show(this, ex.Message, "Publish failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void OpenExternal(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Nothing to open.
        }
    }

    private void ShowHelp()
    {
        MessageBox.Show(this,
            "Click any words on the page to pick them out, and double-click (or tap twice) to type.\n\n" +
            "Photographs show Replace when you point at them. List rows show arrows and a cross for " +
            "moving, duplicating and deleting, and an Add button at the end.\n\n" +
            "Settings holds the page title, the search description and every image's alt text, " +
            "including the pieces that are not printed on the page.\n\n" +
            "Everything saves as you go. Publish rebuilds the static demo from what you have saved.",
            "How this works", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            "Banasthali editor 1.0\n\n" +
            "A window onto the school's own site. It edits the site's content through the site's " +
            "api.php, so the app and the website can never disagree.\n\n" +
            "Nothing is stored anywhere else: no cloud account, no subscription.",
            "About", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (WindowState == FormWindowState.Normal)
        {
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
        }
        _settings.Maximised = WindowState == FormWindowState.Maximized;
        _settings.Save();
        _local.Dispose();
        base.OnFormClosing(e);
    }
}
