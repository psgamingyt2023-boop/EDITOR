using System;
using System.Drawing;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BanasthaliEditor;

/// <summary>
/// First run, and "Change site". The app needs two things once: where the site
/// is, and the token printed by `php tools/token.php` on that server. With a
/// folder on this PC it starts its own PHP instead, and needs only the folder.
/// </summary>
public sealed class PairingForm : Form
{
    private readonly TextBox _url = new() { Dock = DockStyle.Fill };
    private readonly TextBox _token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill };
    private readonly CheckBox _local = new() { Text = "Use a copy of the site on this PC", AutoSize = true };
    private readonly Label _state = new() { AutoSize = true, ForeColor = Color.FromArgb(90, 100, 96) };
    private readonly Button _test = new() { Text = "Test", AutoSize = true };
    private readonly Button _ok = new() { Text = "Save and open", AutoSize = true, DialogResult = DialogResult.None };
    private readonly Button _cancel = new() { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public AppSettings Settings { get; }

    public PairingForm(AppSettings settings)
    {
        Settings = settings;

        Text = "Connect to the school site";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(580, 400);
        Font = new Font("Segoe UI", 9.5f);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(18, 16, 18, 8),
        };
        for (var r = 0; r < 6; r++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var intro = new Label
        {
            Text = "Point the editor at the site, then paste the token that tools/token.php printed on the server.",
            AutoSize = true,
            MaximumSize = new Size(510, 0),
            Padding = new Padding(0, 0, 0, 10),
        };
        grid.Controls.Add(intro, 0, 0);
        grid.SetColumnSpan(intro, 2);

        grid.Controls.Add(new Label { Text = "Site address", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_url, 1, 1);

        grid.Controls.Add(new Label { Text = "Token", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        grid.Controls.Add(_token, 1, 2);

        grid.Controls.Add(new Label { Text = "", AutoSize = true }, 0, 3);
        grid.Controls.Add(_local, 1, 3);

        grid.Controls.Add(new Label { Text = "Site folder", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        var folderRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        var browse = new Button { Text = "Browse…", Dock = DockStyle.Fill };
        browse.Click += (_, _) => BrowseFolder();
        folderRow.Controls.Add(_folder, 0, 0);
        folderRow.Controls.Add(browse, 1, 0);
        grid.Controls.Add(folderRow, 1, 4);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Padding = new Padding(0, 12, 0, 0),
        };
        buttons.Controls.Add(_ok);
        buttons.Controls.Add(_test);
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_state);
        grid.Controls.Add(buttons, 0, 5);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);

        AcceptButton = _ok;
        CancelButton = _cancel;

        _local.CheckedChanged += (_, _) => SyncMode();
        _ok.Click += async (_, _) => await SaveAndClose();
        _test.Click += async (_, _) => await TestOnly();

        _url.Text = settings.BaseUrl;
        _token.Text = settings.Token;
        _folder.Text = settings.LocalFolder;
        _local.Checked = settings.UseLocal;
        SyncMode();
    }

    private void SyncMode()
    {
        var local = _local.Checked;
        _url.Enabled = !local;
        _token.Enabled = !local;
        _folder.Enabled = local;
        _ok.Text = local ? "Open this folder" : "Save and open";
        if (local && !LocalServer.PhpAvailable)
        {
            _state.Text = "This build has no bundled PHP, so local mode is unavailable.";
            _state.ForeColor = Color.FromArgb(160, 80, 60);
        }
        else
        {
            _state.Text = "";
        }
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose the site folder (the one with index.php)" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _folder.Text = dialog.SelectedPath;
        }
    }

    private bool Collect()
    {
        if (_local.Checked)
        {
            if (string.IsNullOrWhiteSpace(_folder.Text))
            {
                _state.Text = "Choose the site folder first.";
                return false;
            }
            Settings.UseLocal = true;
            Settings.LocalFolder = _folder.Text.Trim();
            Settings.BaseUrl = "";
            Settings.Token = "";
            return true;
        }

        var url = _url.Text.Trim().TrimEnd('/');
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            _state.Text = "That address does not look like a web address.";
            return false;
        }
        if (_token.Text.Trim().Length < 20)
        {
            _state.Text = "Paste the token from tools/token.php (it is long).";
            return false;
        }
        Settings.UseLocal = false;
        Settings.BaseUrl = url;
        Settings.Token = _token.Text.Trim();
        return true;
    }

    private bool _connected;

    private async Task TestOnly()
    {
        if (!Collect())
        {
            return;
        }
        _test.Enabled = false;
        _connected = false;
        _state.Text = "Checking…";
        _state.ForeColor = Color.FromArgb(90, 100, 96);
        try
        {
            if (Settings.UseLocal)
            {
                if (!System.IO.Directory.Exists(Settings.LocalFolder))
                {
                    _state.Text = "That folder does not exist.";
                    _state.ForeColor = Color.FromArgb(160, 80, 60);
                    return;
                }
                if (!LocalServer.PhpAvailable)
                {
                    _state.Text = "This build has no bundled PHP, so it cannot serve a folder.";
                    _state.ForeColor = Color.FromArgb(160, 80, 60);
                    return;
                }
                _state.Text = "Folder looks usable.";
                _state.ForeColor = Color.FromArgb(30, 116, 96);
                _connected = true;
                return;
            }
            var req = new HttpRequestMessage(HttpMethod.Get, Settings.BaseUrl + "/api.php?action=ping");
            req.Headers.Add("X-BPS-Token", Settings.Token);
            var res = await Http.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
            {
                _state.Text = "The site answered " + (int)res.StatusCode + ". " + Shorten(body);
                _state.ForeColor = Color.FromArgb(160, 80, 60);
                return;
            }
            _state.Text = "Connected.";
            _state.ForeColor = Color.FromArgb(30, 116, 96);
            _connected = true;
        }
        catch (Exception ex)
        {
            _state.Text = "Could not reach it: " + ex.Message;
            _state.ForeColor = Color.FromArgb(160, 80, 60);
        }
        finally
        {
            _test.Enabled = true;
        }
    }

    private async Task SaveAndClose()
    {
        if (!Collect())
        {
            return;
        }
        if (!Settings.UseLocal)
        {
            await TestOnly();
            if (!_connected)
            {
                return;
            }
        }
        Settings.Save();
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string Shorten(string text) =>
        text.Length > 160 ? text[..160] + "…" : text;
}
