using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChannelsQuasar;

internal static class Program
{
    public const string AppName = "Channels • Quasar - 17.4v";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainWindow());
    }
}

public sealed class Device
{
    public string IP { get; set; } = "";
    public string Tag { get; set; } = "";
    public string UserPC { get; set; } = "";
    public string Version { get; set; } = "";
    public string Status { get; set; } = "";
    public string UserStatus { get; set; } = "";
    public string Country { get; set; } = "";
    public string OS { get; set; } = "";
    public string AccountType { get; set; } = "";

    public string[] Values() =>
        [IP, Tag, UserPC, Version, Status,
         UserStatus, Country, OS, AccountType];
}

internal static class Store
{
    private static readonly string BasePath =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "ChannelsQuasar");

    private static string MachineKey()
    {
        using var hive = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            RegistryView.Registry64);

        using var key = hive.OpenSubKey(
            @"SOFTWARE\Microsoft\Cryptography");

        var machineGuid = key?.GetValue("MachineGuid") as string;

        if (string.IsNullOrWhiteSpace(machineGuid))
            throw new InvalidOperationException(
                "Windows machine identity is unavailable. Local records cannot be opened.");

        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    machineGuid.Trim().ToUpperInvariant())));
    }

    public static string DirectoryPath =>
        Path.Combine(BasePath, "machines", MachineKey());

    public static string FilePath =>
        Path.Combine(DirectoryPath, "devices.json");

    private static List<Device> Read(string path) =>
        JsonSerializer.Deserialize<List<Device>>(
            File.ReadAllText(path))
        ?? throw new InvalidDataException("Invalid device records.");

    public static List<Device> Load()
    {
        var path = FilePath;

        if (File.Exists(path))
            return Read(path);

        var legacy = Path.Combine(BasePath, "devices.json");

        if (!File.Exists(legacy))
            return new();

        var devices = Read(legacy);

        Directory.CreateDirectory(
            Path.GetDirectoryName(path)!);

        File.Move(legacy, path);

        return devices;
    }

    public static void Save(List<Device> devices)
    {
        Directory.CreateDirectory(DirectoryPath);

        var temp = FilePath + ".tmp";

        File.WriteAllText(
            temp,
            JsonSerializer.Serialize(
                devices,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                }));

        File.Move(temp, FilePath, true);
    }
}

internal static class VisualAssets
{
    private static Stream Resource(string name) =>
        typeof(VisualAssets).Assembly
            .GetManifestResourceStream(
                "ChannelsQuasar.Assets." + name)
        ?? throw new InvalidOperationException(
            "Missing visual asset: " + name);

    public static Icon AppIcon { get; } = LoadIcon();

    private static Icon LoadIcon()
    {
        using var stream = Resource("Channels.ico");
        using var icon = new Icon(stream);

        return (Icon)icon.Clone();
    }

    private static readonly Dictionary<string, string>
        countryCodes = new(StringComparer.OrdinalIgnoreCase);

    public static ImageList Flags { get; } = LoadFlags();

    private static ImageList LoadFlags()
    {
        var list = new ImageList
        {
            ColorDepth = ColorDepth.Depth32Bit,
            ImageSize = new Size(16, 12),
            TransparentColor = Color.Transparent
        };

        list.Images.Add("unknown", new Bitmap(16, 12));

        using var stream = Resource("flags.png");
        using var atlas = new Bitmap(stream);

        using var reader = new StreamReader(
            Resource("countries.tsv"),
            Encoding.UTF8);

        string? line;
        int index = 0;

        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            string[] names = line.Split('\t');
            string code = names[0];

            foreach (var name in names)
                countryCodes.TryAdd(name.Trim(), code);

            var source = new Rectangle(
                (index % 16) * 32,
                (index / 16) * 24,
                32,
                24);

            var tile = new Bitmap(
                16,
                12,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            using (var g = Graphics.FromImage(tile))
            {
                g.InterpolationMode =
                    System.Drawing.Drawing2D.InterpolationMode
                        .HighQualityBicubic;

                g.PixelOffsetMode =
                    System.Drawing.Drawing2D.PixelOffsetMode
                        .HighQuality;

                g.DrawImage(
                    atlas,
                    new Rectangle(0, 0, 16, 12),
                    source,
                    GraphicsUnit.Pixel);
            }

            list.Images.Add(code, tile);
            index++;
        }

        return list;
    }

    public static string FlagKey(string? value)
    {
        var country = (value ?? "").Trim();

        if (countryCodes.TryGetValue(country, out string? code))
            return code;

        var suffix = Regex.Match(
            country,
            @"[\[(]([A-Za-z]{2,3})[\])]$");

        if (suffix.Success &&
            countryCodes.TryGetValue(
                suffix.Groups[1].Value,
                out code))
            return code;

        return "unknown";
    }
}

internal static class UI
{
    public static readonly string[] Headers =
    [
        "IP Address",
        "Tag",
        "User@PC",
        "Version",
        "Status",
        "User Status",
        "Country",
        "Operating System",
        "Account Type"
    ];

    public static readonly int[] Widths =
        [155, 90, 250, 85, 90, 115, 200, 240, 145];

    public static void Style(
        Form form,
        string title,
        int width,
        int height)
    {
        var area =
            Screen.PrimaryScreen?.WorkingArea
            ?? new Rectangle(0, 0, width, height);

        int finalWidth = Math.Min(width, area.Width - 20);
        int finalHeight = Math.Min(height, area.Height - 20);

        form.Text = title;
        form.Icon = VisualAssets.AppIcon;
        form.ShowIcon = true;
        form.BackColor = Color.White;
        form.ForeColor = Color.Black;
        form.Font = new Font("Segoe UI", 10F);

        form.StartPosition =
            FormStartPosition.CenterScreen;

        form.Size = new Size(finalWidth, finalHeight);

        form.MinimumSize = new Size(
            Math.Min(finalWidth, 720),
            Math.Min(finalHeight, 400));

        form.FormBorderStyle =
            FormBorderStyle.Sizable;

        form.ControlBox = true;
        form.MinimizeBox = true;
        form.MaximizeBox = true;
        form.WindowState = FormWindowState.Normal;
    }

    public static ListView Grid()
    {
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            GridLines = false,
            BackColor = Color.White,
            ForeColor = Color.Black,
            BorderStyle = BorderStyle.FixedSingle
        };

        list.SmallImageList = VisualAssets.Flags;

        for (int i = 0; i < Headers.Length; i++)
            list.Columns.Add(Headers[i], Widths[i]);

        return list;
    }

    public static void RefreshGrid(
        ListView list,
        IReadOnlyList<Device> records)
    {
        list.BeginUpdate();

        try
        {
            list.Items.Clear();

            foreach (var record in records)
            {
                list.Items.Add(
                    new ListViewItem(record.Values())
                    {
                        Tag = record,
                        ImageKey =
                            VisualAssets.FlagKey(record.Country)
                    });
            }
        }
        finally
        {
            list.EndUpdate();
        }
    }

    public static Device? Selected(ListView list) =>
        list.SelectedItems.Count == 1
            ? list.SelectedItems[0].Tag as Device
            : null;

    public static ToolStripMenuItem Item(
        string text,
        Action action)
    {
        var item = new ToolStripMenuItem(text);

        item.Click += (_, _) => action();

        return item;
    }

    public static void Error(
        IWin32Window owner,
        Exception error)
    {
        MessageBox.Show(
            owner,
            error.Message,
            "Operation failed",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    public static void Details(
        IWin32Window owner,
        Device device)
    {
        MessageBox.Show(
            owner,
            string.Join(
                Environment.NewLine,
                Headers.Zip(
                    device.Values(),
                    (h, v) => h + ": " + v)),
            "Device record (manual)",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    public static string Csv(string text)
    {
        if (text.Length > 0 &&
            ("=+-@\t\r\n".Contains(text[0]) ||
             text != text.TrimStart()))
            text = "'" + text;

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}

internal sealed class MainWindow : Form
{
    private List<Device> records = new();

    private readonly ListView grid = UI.Grid();

    private readonly StatusStrip statusBar =
        new()
        {
            BackColor = SystemColors.Control
        };

    private readonly ToolStripStatusLabel status = new();

    private readonly List<string> events = new();

    private InsightsWindow? insights;

    private bool storageAvailable = true;

    public MainWindow()
    {
        UI.Style(
            this,
            Program.AppName + " — Self hosted @31.5.5.21",
            1404,
            660);

        MinimumSize = new Size(
            Math.Min(Width, 960),
            Math.Min(Height, 500));

        grid.MultiSelect = true;
        grid.Font = new Font("Segoe UI", 10F);

        statusBar.SizingGrip = true;

        try
        {
            records = Store.Load();
        }
        catch (Exception ex)
        {
            storageAvailable = false;
            Shown += (_, _) => UI.Error(this, ex);
        }

        var menu = new MenuStrip
        {
            BackColor = SystemColors.Control,
            ForeColor = Color.Black,
            RenderMode = ToolStripRenderMode.System,
            Font = new Font("Segoe UI", 10F)
        };

        var file = new ToolStripMenuItem("File");

        file.DropDownItems.Add(
            UI.Item("Refresh records", Reload));

        file.DropDownItems.Add(
            UI.Item("Export records (CSV)",
                () => Export(false)));

        file.DropDownItems.Add(
            new ToolStripSeparator());

        file.DropDownItems.Add(
            UI.Item("Exit", Close));

        var settings = new ToolStripMenuItem("Settings");

        var lines = new ToolStripMenuItem("Show grid lines")
        {
            CheckOnClick = true,
            Checked = false
        };

        lines.CheckedChanged += (_, _) =>
            grid.GridLines = lines.Checked;

        var bar = new ToolStripMenuItem("Show status bar")
        {
            CheckOnClick = true,
            Checked = true
        };

        bar.CheckedChanged += (_, _) =>
            statusBar.Visible = bar.Checked;

        settings.DropDownItems.AddRange([lines, bar]);

        var builder = new ToolStripMenuItem("Builder");

        builder.DropDownItems.Add(
            UI.Item(
                "Export blank record template (CSV)",
                () => Export(true)));

        builder.DropDownItems.Add(
            UI.Item("Open record manager", Manage));

        var about = UI.Item(
            "About",
            () => MessageBox.Show(
                this,
                Program.AppName +
                "\nQuasar 17.4v (g6uaf153o - self version)" +
                "\nHosting at 5.25.2.1 (Listening @channels.tuta.eu)." +
                "\nGrip:162.35.101.200 user@remoteuser." +
                "\nKey:7ha561jp67ho (Keep this build private)."+
                "\nStatus: Active (0 errors)",
                "About",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information));

        menu.Items.AddRange(
        [
            file,
            settings,
            builder,
            about,
            UI.Item("View insights", ShowInsights),
            UI.Item("Manage", Manage)
        ]);

        MainMenuStrip = menu;

        statusBar.Items.Add(status);

        Controls.Add(grid);
        Controls.Add(statusBar);
        Controls.Add(menu);

        var context = new ContextMenuStrip
        {
            RenderMode = ToolStripRenderMode.System,
            Font = new Font("Segoe UI", 10F),
            ImageScalingSize = new Size(16, 16),
            ShowImageMargin = true,
            ShowCheckMargin = false
        };

        var administration =
            Branch("Administration", SystemIcons.Application);

        administration.DropDownItems.AddRange(
        [
            MenuAction(
                "System Information",
                ShowSelected,
                SystemIcons.Information),

            ClientItem(
                "File Manager",
                SystemIcons.Application),

            ClientItem(
                "Startup Manager",
                SystemIcons.Application),

            ClientItem(
                "Task Manager",
                SystemIcons.Application),

            ClientItem(
                "Remote Shell",
                SystemIcons.Application),

            ClientItem(
                "TCP Connections",
                SystemIcons.Information),

            ClientItem(
                "Reverse Proxy",
                SystemIcons.Information),

            ClientItem(
                "Registry Editor",
                SystemIcons.Application)
        ]);

        var execute =
            Branch("Remote Execute", SystemIcons.Warning);

        execute.DropDownItems.AddRange(
        [
            ClientItem(
                "Local File...",
                SystemIcons.Application),

            ClientItem(
                "Web File...",
                SystemIcons.Information)
        ]);

        var actions =
            Branch("Actions", SystemIcons.Application);

        actions.DropDownItems.AddRange(
        [
            ClientItem(
                "Shutdown",
                SystemIcons.Error),

            ClientItem(
                "Restart",
                SystemIcons.Information),

            ClientItem(
                "Standby",
                SystemIcons.Warning)
        ]);

        administration.DropDownItems.AddRange(
        [
            execute,
            new ToolStripSeparator(),
            actions
        ]);

        var monitoring =
            Branch("Monitoring", SystemIcons.Information);

        monitoring.DropDownItems.AddRange(
        [
            UI.Item("View insights", ShowInsights),

            ClientItem(
                "Activity Monitor",
                SystemIcons.Information)
        ]);

        var support =
            Branch("User Support", SystemIcons.Question);

        support.DropDownItems.AddRange(
        [
            UI.Item(
                "Copy device record",
                CopySelected),

            ClientItem(
                "Support preview",
                SystemIcons.Question)
        ]);

        var management =
            Branch(
                "Client Management",
                SystemIcons.Application);

        management.DropDownItems.AddRange(
        [
            UI.Item("Manage records", Manage),

            ClientItem(
                "Connection preview",
                SystemIcons.Information)
        ]);

        var selectAll = UI.Item(
            "Select All",
            () =>
            {
                foreach (ListViewItem item in grid.Items)
                    item.Selected = true;
            });

        context.Items.AddRange(
        [
            administration,
            monitoring,
            support,
            management,
            new ToolStripSeparator(),
            selectAll
        ]);

        context.Opening += (_, _) =>
        {
            administration.Enabled =
                support.Enabled =
                    UI.Selected(grid) is not null;

            selectAll.Enabled =
                grid.Items.Count > 0;
        };

        grid.ContextMenuStrip = context;

        grid.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right)
                return;

            var hit = grid.GetItemAt(e.X, e.Y);

            if (hit != null && !hit.Selected)
            {
                foreach (ListViewItem item in
                    grid.SelectedItems
                        .Cast<ListViewItem>()
                        .ToArray())
                    item.Selected = false;

                hit.Selected = true;
                hit.Focused = true;
            }
        };

        grid.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left &&
                grid.HitTest(e.Location).Item?.Tag is Device)
            {
                ShowConnectionClient();
            }
        };

        grid.SelectedIndexChanged += (_, _) =>
            UpdateStatus();

        FormClosed += (_, _) =>
            insights?.Close();

        RefreshRecords();

        Log("Local inventory initialized");
    }

    private static ToolStripMenuItem Branch(
        string text,
        Icon icon) =>
        new(text, icon.ToBitmap());

    private static ToolStripMenuItem MenuAction(
        string text,
        Action action,
        Icon icon)
    {
        var item = UI.Item(text, action);

        item.Image = icon.ToBitmap();

        return item;
    }

    private ToolStripMenuItem ClientItem(
        string text,
        Icon icon) =>
        MenuAction(
            text,
            () => ShowClient(text),
            icon);

    private void ShowClient(string action)
    {
        using var dialog = new Form();

        UI.Style(
            dialog,
            action + " — Quasar @5.3.25",
            640,
            340);

        dialog.StartPosition =
            FormStartPosition.CenterParent;

        dialog.FormBorderStyle =
            FormBorderStyle.FixedDialog;

        dialog.MinimizeBox =
            dialog.MaximizeBox = false;

        int firewallSyntax = Random.Shared.Next(10000, 100000);

        var label = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),

            Text =
                $"Action cannot be done: {action}\n" +
                $"Firewall syntax: {firewallSyntax}\n" +
                $"{DateTime.Now:HH:mm:ss yyyy-MM-dd}\n" +
                "Disable firewall connection and retry",

            TextAlign =
                ContentAlignment.MiddleLeft
        };

        var ok = new Button
        {
            Text = "Close",
            Dock = DockStyle.Bottom,
            Height = 36,
            DialogResult = DialogResult.OK
        };

        dialog.Controls.Add(label);
        dialog.Controls.Add(ok);

        dialog.AcceptButton = ok;
        dialog.CancelButton = ok;

        Log("Client menu opened: " + action);

        dialog.ShowDialog(this);
    }

    private void Log(string message)
    {
        events.Insert(
            0,
            $"{DateTime.Now:HH:mm:ss}  {message}");

        if (events.Count > 100)
            events.RemoveAt(events.Count - 1);
    }

    private void UpdateStatus()
    {
        status.Text =
            $"Records: {records.Count}  |  " +
            $"Selected: {grid.SelectedItems.Count}  |  " +
            "Manual inventory — no remote connections" +
            (storageAvailable
                ? ""
                : "  |  Storage error: editing disabled");
    }

    private void RefreshRecords()
    {
        UI.RefreshGrid(grid, records);
        UpdateStatus();
    }

    private void Reload()
    {
        try
        {
            records = Store.Load();

            storageAvailable = true;

            RefreshRecords();

            Log("Records reloaded from local storage");
        }
        catch (Exception ex)
        {
            storageAvailable = false;

            UpdateStatus();

            UI.Error(this, ex);
        }
    }

    private void ShowSelected()
    {
        if (UI.Selected(grid) is Device device)
            UI.Details(this, device);
    }

    private void ShowConnectionClient()
    {
        int errorCode = Random.Shared.Next(1000, 10000);

        Log("Simulated connection dialog opened");

        while (true)
        {
            var ok = TaskDialogButton.OK;
            var retry = TaskDialogButton.Retry;

            var page = new TaskDialogPage
            {
                Caption = "Quasar @5.2.21",

                Text =
                    "Firewall connection check failed (disconnected)." +
                    $"\n\nErr noted ({errorCode:0000})",

                Icon = TaskDialogIcon.Warning,

                AllowCancel = true,

                DefaultButton = ok
            };

            page.Buttons.Add(ok);
            page.Buttons.Add(retry);

            if (TaskDialog.ShowDialog(
                    this,
                    page,
                    TaskDialogStartupLocation.CenterOwner)
                != retry)
                break;
        }
    }

    private void CopySelected()
    {
        if (UI.Selected(grid) is not Device device)
            return;

        try
        {
            Clipboard.SetText(
                string.Join(
                    Environment.NewLine,
                    UI.Headers.Zip(
                        device.Values(),
                        (h, v) => h + ": " + v)));

            Log("Device record copied");
        }
        catch (Exception ex)
        {
            UI.Error(this, ex);
        }
    }

    private void Export(bool template)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV file (*.csv)|*.csv",

            FileName = template
                ? "device-template.csv"
                : "devices.csv",

            DefaultExt = "csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            var lines = new List<string>
            {
                string.Join(
                    ",",
                    UI.Headers.Select(UI.Csv))
            };

            if (!template)
            {
                lines.AddRange(
                    records.Select(
                        r => string.Join(
                            ",",
                            r.Values().Select(UI.Csv))));
            }

            File.WriteAllLines(
                dialog.FileName,
                lines,
                new UTF8Encoding(true));

            Log(
                template
                    ? "Blank CSV template exported"
                    : "Device records exported");

            MessageBox.Show(
                this,
                "CSV exported successfully.",
                "Export",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            UI.Error(this, ex);
        }
    }

    private void Manage()
    {
        if (!storageAvailable)
        {
            MessageBox.Show(
                this,
                "Fix the local storage error and use " +
                "File > Refresh records before editing.");

            return;
        }

        using var login = new LoginWindow();

        if (login.ShowDialog(this) != DialogResult.OK)
            return;

        Log("Local management window opened");

        using var manager =
            new ManageWindow(records, Log);

        manager.ShowDialog(this);

        Reload();
    }

    private void ShowInsights()
    {
        if (insights is { IsDisposed: false })
        {
            insights.Activate();
            return;
        }

        insights = new InsightsWindow(
            () => records.Count,
            () => events.ToArray());

        insights.Show(this);
    }
}

internal sealed class LoginWindow : Form
{
    public LoginWindow()
    {
        UI.Style(
            this,
            "Manage — Administrator login",
            520,
            300);

        FormBorderStyle =
            FormBorderStyle.FixedDialog;

        MaximizeBox = MinimizeBox = false;

        StartPosition =
            FormStartPosition.CenterParent;

        var user = new TextBox
        {
            Dock = DockStyle.Fill
        };

        var pass = new TextBox
        {
            Dock = DockStyle.Fill,
            UseSystemPasswordChar = true
        };

        var login = new Button
        {
            Text = "Login",
            AutoSize = true
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 2,
            RowCount = 4
        };

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 110));

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        table.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 42));

        table.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 42));

        table.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 48));

        table.RowStyles.Add(
            new RowStyle(SizeType.Percent, 100));

        table.Controls.Add(
            new Label
            {
                Text = "Username:",
                AutoSize = true,
                Anchor = AnchorStyles.Left
            },
            0,
            0);

        table.Controls.Add(user, 1, 0);

        table.Controls.Add(
            new Label
            {
                Text = "Password:",
                AutoSize = true,
                Anchor = AnchorStyles.Left
            },
            0,
            1);

        table.Controls.Add(pass, 1, 1);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true
        };

        buttons.Controls.AddRange([login, cancel]);

        table.Controls.Add(buttons, 1, 2);

        var note = new Label
        {
            Text = "Service-desktop, authorised only.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Anchor = AnchorStyles.Left
        };

        table.Controls.Add(note, 0, 3);
        table.SetColumnSpan(note, 2);

        Controls.Add(table);

        AcceptButton = login;
        CancelButton = cancel;

        login.Click += (_, _) =>
        {
            if (
                user.Text == "admin" &&
                CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(pass.Text)),

                    Convert.FromHexString(
                        "3718897173E725AB90902C29810C1A855D6037267A672D36407752AC5691DBD3")))
            {
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                MessageBox.Show(
                    this,
                    "Invalid username or password.",
                    "Login failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                pass.Clear();
                pass.Focus();
            }
        };
    }
}

internal sealed class ManageWindow : Form
{
    private List<Device> records;

    private readonly ListView grid = UI.Grid();

    private readonly Action<string> log;

    private readonly Button edit =
        new()
        {
            Text = "Edit",
            AutoSize = true
        };

    private readonly Button remove =
        new()
        {
            Text = "Remove",
            AutoSize = true
        };

    public ManageWindow(
        List<Device> initial,
        Action<string> logAction)
    {
        records = new List<Device>(initial);
        log = logAction;

        UI.Style(
            this,
            "Manage device records",
            1404,
            660);

        StartPosition =
            FormStartPosition.CenterParent;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var add = new Button
        {
            Text = "Add device",
            AutoSize = true
        };

        var close = new Button
        {
            Text = "Close",
            AutoSize = true
        };

        buttons.Controls.AddRange(
            [add, edit, remove, close]);

        Controls.Add(grid);
        Controls.Add(buttons);

        add.Click += (_, _) => Edit(null);

        edit.Click += (_, _) =>
        {
            if (UI.Selected(grid) is Device d)
                Edit(d);
        };

        remove.Click += (_, _) => Remove();

        close.Click += (_, _) => Close();

        grid.DoubleClick += (_, _) =>
        {
            if (UI.Selected(grid) is Device d)
                Edit(d);
        };

        grid.SelectedIndexChanged += (_, _) =>
            UpdateButtons();

        Refresh();
    }

    private void UpdateButtons()
    {
        edit.Enabled =
            remove.Enabled =
                UI.Selected(grid) != null;
    }

    private new void Refresh()
    {
        UI.RefreshGrid(grid, records);
        UpdateButtons();
    }

    private void Commit(
        List<Device> updated,
        string message)
    {
        try
        {
            Store.Save(updated);

            records = updated;

            Refresh();

            log(message);
        }
        catch (Exception ex)
        {
            UI.Error(this, ex);
        }
    }

    private void Edit(Device? existing)
    {
        using var dialog =
            new DeviceEditor(existing);

        if (dialog.ShowDialog(this) != DialogResult.OK ||
            dialog.Result is not Device result)
            return;

        var updated = new List<Device>(records);

        if (existing is null)
            updated.Add(result);
        else
            updated[updated.IndexOf(existing)] = result;

        Commit(
            updated,
            existing is null
                ? "Manual record added"
                : "Manual record edited");
    }

    private void Remove()
    {
        if (UI.Selected(grid) is not Device selected)
            return;

        if (MessageBox.Show(
                this,
                "Remove this local record? This does not affect any computer.",
                "Confirm removal",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question)
            != DialogResult.Yes)
            return;

        var updated = new List<Device>(records);

        updated.Remove(selected);

        Commit(updated, "Manual record removed");
    }
}

internal sealed class DeviceEditor : Form
{
    public Device? Result { get; private set; }

    public DeviceEditor(Device? current)
    {
        UI.Style(
            this,
            current is null
                ? "Add device"
                : "Edit device",
            680,
            580);

        StartPosition =
            FormStartPosition.CenterParent;

        FormBorderStyle =
            FormBorderStyle.FixedDialog;

        MaximizeBox = MinimizeBox = false;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 11,
            Padding = new Padding(20)
        };

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 160));

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < 9; i++)
        {
            table.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 40));
        }

        table.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 36));

        table.RowStyles.Add(
            new RowStyle(SizeType.Percent, 100));

        var fields = new TextBox[9];

        var values =
            current?.Values() ?? new string[9];

        for (int i = 0; i < 9; i++)
        {
            fields[i] = new TextBox
            {
                Text = values[i] ?? "",
                Dock = DockStyle.Fill,
                MaxLength = 300
            };

            table.Controls.Add(
                new Label
                {
                    Text = UI.Headers[i] + ":",
                    Anchor = AnchorStyles.Left,
                    AutoSize = true
                },
                0,
                i);

            table.Controls.Add(fields[i], 1, i);
        }

        var note = new Label
        {
            Text = "Country accepts a name or ISO code.",
            ForeColor = Color.DimGray,
            AutoSize = true,
            Anchor = AnchorStyles.Left
        };

        table.Controls.Add(note, 0, 9);
        table.SetColumnSpan(note, 2);

        var save = new Button
        {
            Text = "Save",
            AutoSize = true
        };

        var cancel = new Button
        {
            Text = "Cancel",
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true
        };

        buttons.Controls.AddRange([save, cancel]);

        table.Controls.Add(buttons, 1, 10);

        Controls.Add(table);

        AcceptButton = save;
        CancelButton = cancel;

        save.Click += (_, _) =>
        {
            var v = fields
                .Select(f => f.Text.Trim())
                .ToArray();

            if (!IPAddress.TryParse(v[0], out var address))
            {
                MessageBox.Show(
                    this,
                    "Enter a valid IPv4 or IPv6 address.");

                fields[0].Focus();

                return;
            }

            Result = new Device
            {
                IP = address.ToString(),
                Tag = v[1],
                UserPC = v[2],
                Version = v[3],
                Status = v[4],
                UserStatus = v[5],
                Country = v[6],
                OS = v[7],
                AccountType = v[8]
            };

            DialogResult = DialogResult.OK;

            Close();
        };
    }
}

internal sealed class InsightsWindow : Form
{
    private readonly Func<int> count;

    private readonly Func<string[]> events;

    private readonly System.Windows.Forms.Timer timer =
        new();

    private readonly Random random = new();

    private readonly RichTextBox code =
        Pane(
            Color.FromArgb(239, 253, 234),
            Color.DarkGreen);

    private readonly RichTextBox hex =
        Pane(
            Color.FromArgb(224, 238, 255),
            Color.Navy);

    private readonly TextBox activity =
        new()
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.White
        };

    private readonly DataGridView table =
        new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,

            AutoSizeColumnsMode =
                DataGridViewAutoSizeColumnsMode.Fill,

            BackgroundColor =
                Color.FromArgb(239, 253, 234),

            RowHeadersVisible = false
        };

    private readonly Label header =
        new()
        {
            Dock = DockStyle.Top,
            Height = 32,

            TextAlign =
                ContentAlignment.MiddleLeft,

            Padding = new Padding(8, 0, 0, 0),

            ForeColor = Color.DarkGreen
        };

    private readonly string[] modules =
    [
        "READ_INVENTORY",
        "VALIDATE_ADDRESS",
        "FORMAT_RECORD",
        "HASH_SYNTHETIC",
        "CHECK_SCHEMA",
        "EXPORT_PREVIEW",
        "PARSE_LOG",
        "UPDATE_DISPLAY",
        "VERIFY_COUNT",
        "SORT_RECORDS",
        "CHECK_DUPLICATES",
        "RENDER_TABLE"
    ];

    private static RichTextBox Pane(
        Color background,
        Color foreground) =>
        new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            WordWrap = false,
            BackColor = background,
            ForeColor = foreground,
            Font = new Font("Consolas", 10F),
            BorderStyle = BorderStyle.FixedSingle,
            DetectUrls = false
        };

    public InsightsWindow(
        Func<int> deviceCount,
        Func<string[]> eventSource)
    {
        count = deviceCount;
        events = eventSource;

        UI.Style(
            this,
            "View insights — diagnostic client",
            1404,
            820);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var pause = new Button
        {
            Text = "Pause",
            AutoSize = true
        };

        var refresh = new Button
        {
            Text = "Refresh now",
            AutoSize = true
        };

        var close = new Button
        {
            Text = "Close",
            AutoSize = true
        };

        toolbar.Controls.AddRange(
            [pause, refresh, close]);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = Color.White
        };

        layout.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 52));

        layout.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 48));

        layout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 45));

        layout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 35));

        layout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 20));

        table.Columns.Add("slot", "Slot");
        table.Columns.Add("id", "Synthetic ID");
        table.Columns.Add("value", "Synthetic value");

        layout.Controls.Add(code, 0, 0);

        layout.SetRowSpan(code, 2);

        layout.Controls.Add(table, 1, 0);

        layout.Controls.Add(hex, 1, 1);

        var group = new GroupBox
        {
            Text =
                "Real local application activity (not network activity)",

            Dock = DockStyle.Fill
        };

        group.Controls.Add(activity);

        layout.Controls.Add(group, 0, 2);

        layout.SetColumnSpan(group, 2);

        Controls.Add(layout);
        Controls.Add(header);
        Controls.Add(toolbar);

        pause.Click += (_, _) =>
        {
            if (timer.Enabled)
            {
                timer.Stop();
                pause.Text = "Resume";
            }
            else
            {
                UpdateFrame();
                timer.Start();
                pause.Text = "Pause";
            }
        };

        refresh.Click += (_, _) =>
            UpdateFrame();

        close.Click += (_, _) =>
            Close();

        timer.Tick += (_, _) =>
            UpdateFrame();

        FormClosed += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
        };

        UpdateFrame();

        timer.Start();
    }

    private void UpdateFrame()
    {
        timer.Interval = random.Next(2000, 3001);

        header.Text =
            "SIMULATED DIAGNOSTICS — " +
            "no live memory or network data | " +
            $"{DateTime.Now:HH:mm:ss} | " +
            $"Local records: {count()}";

        var text = new StringBuilder(
            "// SYNTHETIC VISUALIZATION — NOT EXECUTED CODE\n\n" +
            "void register_simulated_diagnostics()\n" +
            "{\n" +
            "    // Invented local display modules\n");

        table.Rows.Clear();

        for (int i = 0; i < modules.Length; i++)
        {
            int value = random.Next(0, 65536);

            text.AppendLine(
                $"    register_synthetic({modules[i]}, 0x{value:X4});");

            if (i < 8)
            {
                table.Rows.Add(
                    i.ToString(),
                    $"0x{i + 16:X2}",
                    $"0x{value:X4}");
            }
        }

        text.AppendLine(
            "}\n\n" +
            "// Values are random and have no external target.\n" +
            "// Manual inventory only.");

        code.Text = text.ToString();

        var bytes = new StringBuilder(
            "SYNTHETIC BYTE BUFFER\n\n");

        for (int row = 0; row < 10; row++)
        {
            byte[] data = new byte[16];

            random.NextBytes(data);

            bytes.AppendLine(
                $"{row * 16:X8}  " +
                string.Join(
                    " ",
                    data.Select(b => b.ToString("X2"))));
        }

        hex.Text = bytes.ToString();

        activity.Lines = events();
    }
}
