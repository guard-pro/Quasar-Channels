using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChannelsQuasar;

internal static class Program
{
    public const string AppName = "Channels • Quasar - 17.4v";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0)
            return CliRunner.Run(args);

        CliRunner.EnsureShellCommands();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainWindow());
        return 0;
    }
}

internal static class CliRunner
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    public static int Run(string[] args)
    {
        bool attached = !Console.IsOutputRedirected && AttachConsole(AttachParentProcess);

        try
        {
            if (attached)
                Console.WriteLine();

            string cmd = args[0].Trim().TrimStart('-', '/').ToLowerInvariant();
            string arg1 = args.Length > 1 ? args[1].Trim() : "";
            string rest = args.Length > 1 ? string.Join(" ", args.Skip(1)).Trim() : "";
            string arg2 = args.Length > 2 ? string.Join(" ", args.Skip(2)).Trim() : "";

            switch (cmd)
            {
                case "cld":
                    return PrintTable();

                case "cev":
                    return PrintFullEntries(rest);

                case "cef":
                    return PrintField(arg1, arg2);

                case "cej":
                    return PrintJson(rest);

                case "cec":
                    Console.WriteLine(Store.Load().Count);
                    return 0;

                case "gli":
                    return PrintGli();

                case "ceh":
                case "help":
                case "?":
                    PrintHelp();
                    return 0;

                default:
                    Console.Error.WriteLine($"Unknown command: {args[0]}");
                    PrintHelp();
                    return 1;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
        finally
        {
            Console.Out.Flush();
            Console.Error.Flush();
            if (attached)
                FreeConsole();
        }
    }

    private static List<Device> Filter(List<Device> devices, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return devices;

        if (int.TryParse(query, out int idx) && idx >= 1 && idx <= devices.Count)
            return [devices[idx - 1]];

        return devices.Where(d =>
            d.IP.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.Tag.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.UserPC.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.Version.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.Status.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.UserStatus.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.Country.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.OS.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            d.AccountType.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static int PrintTable()
    {
        var devices = Store.Load();
        if (devices.Count == 0)
        {
            Console.WriteLine("No entries found.");
            return 0;
        }

        Console.WriteLine(
            $"{"#",-3} {"IP Address",-16} {"Tag",-12} {"User@PC",-20} {"Ver",-8} {"Status",-11} {"Country",-15} {"OS",-20} {"Account"}");
        Console.WriteLine(new string('-', 120));

        for (int i = 0; i < devices.Count; i++)
        {
            var d = devices[i];
            Console.WriteLine(
                $"{i + 1,-3} {Clip(d.IP, 16),-16} {Clip(d.Tag, 12),-12} {Clip(d.UserPC, 20),-20} {Clip(d.Version, 8),-8} {Clip(d.Status, 11),-11} {Clip(d.Country, 15),-15} {Clip(d.OS, 20),-20} {d.AccountType}");
        }

        Console.WriteLine();
        Console.WriteLine($"Total entries: {devices.Count}");
        return 0;
    }

    private static int PrintFullEntries(string query)
    {
        var devices = Store.Load();
        var matches = Filter(devices, query);

        if (matches.Count == 0)
        {
            Console.WriteLine(string.IsNullOrWhiteSpace(query)
                ? "No entries found."
                : $"No entry matched \"{query}\".");
            return 0;
        }

        for (int i = 0; i < matches.Count; i++)
        {
            var d = matches[i];
            int originalIndex = devices.IndexOf(d) + 1;

            if (i > 0)
                Console.WriteLine(new string('-', 46));

            Console.WriteLine($"[Entry #{originalIndex}]");
            foreach (var (h, v) in UI.Headers.Zip(d.Values()))
                Console.WriteLine($"  {h + ":",-18} {v}");
        }

        return 0;
    }

    private static int PrintField(string field, string query)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            Console.Error.WriteLine("Specify a field: ip, tag, user, version, status, userstatus, country, os, account");
            return 1;
        }

        var devices = Filter(Store.Load(), query);
        if (devices.Count == 0)
        {
            Console.WriteLine("No entries found.");
            return 0;
        }

        string key = field.ToLowerInvariant();
        foreach (var d in devices)
        {
            string? val = key switch
            {
                "ip" => d.IP,
                "tag" => d.Tag,
                "user" or "userpc" => d.UserPC,
                "ver" or "version" => d.Version,
                "status" => d.Status,
                "userstatus" => d.UserStatus,
                "country" => d.Country,
                "os" => d.OS,
                "account" or "accounttype" => d.AccountType,
                _ => null
            };

            if (val is null)
            {
                Console.Error.WriteLine($"Unknown field: {field}");
                return 1;
            }

            Console.WriteLine($"{d.IP,-16} -> {val}");
        }

        return 0;
    }

    private static int PrintJson(string query)
    {
        var matches = Filter(Store.Load(), query);
        Console.WriteLine(JsonSerializer.Serialize(
            matches,
            new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int PrintGli()
    {
        string content = Store.LoadGli();
        Console.WriteLine(string.IsNullOrEmpty(content) ? "(empty)" : content);
        return 0;
    }

    public static void EnsureShellCommands()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return;

            string binDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChannelsQuasar",
                "bin");

            Directory.CreateDirectory(binDir);

            string[] directCommands = ["cld", "cev", "cef", "cej", "cec", "ceh", "gli"];
            foreach (string cmd in directCommands)
            {
                string[] lines =
                [
                    "@echo off",
                    "setlocal",
                    "set \"OUT=%TEMP%\\cq_%RANDOM%_%RANDOM%.tmp\"",
                    $"start \"\" /b /wait \"{exePath}\" {cmd} %* > \"%OUT%\" 2>&1",
                    "type \"%OUT%\"",
                    "del /q \"%OUT%\" >nul 2>&1"
                ];

                File.WriteAllText(
                    Path.Combine(binDir, cmd + ".cmd"),
                    string.Join("\r\n", lines) + "\r\n",
                    Encoding.ASCII);
            }

            string[] cqLines =
            [
                "@echo off",
                "setlocal",
                $"if \"%~1\"==\"\" (start \"\" \"{exePath}\" & exit /b 0)",
                "set \"OUT=%TEMP%\\cq_%RANDOM%_%RANDOM%.tmp\"",
                $"start \"\" /b /wait \"{exePath}\" %* > \"%OUT%\" 2>&1",
                "type \"%OUT%\"",
                "del /q \"%OUT%\" >nul 2>&1"
            ];

            File.WriteAllText(
                Path.Combine(binDir, "cq.cmd"),
                string.Join("\r\n", cqLines) + "\r\n",
                Encoding.ASCII);

            string currentPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            var parts = currentPath
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            bool exists = parts.Any(p =>
                string.Equals(p.TrimEnd('\\'), binDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

            if (!exists)
            {
                string updated = string.IsNullOrWhiteSpace(currentPath)
                    ? binDir
                    : currentPath.TrimEnd(';') + ";" + binDir;

                Environment.SetEnvironmentVariable("Path", updated, EnvironmentVariableTarget.User);
            }
        }
        catch
        {
            // Non-fatal if environment cannot be updated
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine(Program.AppName + " — Short CLI Commands");
        Console.WriteLine("  cld                      List all entries in a compact table");
        Console.WriteLine("  cev [num|ip|tag|text]    View EVERY field of all or matching entries");
        Console.WriteLine("  cef <field> [filter]     View one field (ip, tag, user, version, status, userstatus, country, os, account)");
        Console.WriteLine("  cej [num|ip|tag|text]    Export all or matching entries as JSON");
        Console.WriteLine("  cec                      Show total entry count");
        Console.WriteLine("  ceh                      Show this command list");
        Console.WriteLine("  gli                      Show saved GLI text from Manage");
        Console.WriteLine("  cq [command]             Short alias (no args opens the app)");
    }

    private static string Clip(string? text, int max)
    {
        string value = text ?? "";
        return value.Length <= max ? value : value[..(max - 1)] + "…";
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
    public bool Glitch { get; set; } = false;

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
                "Windows machine identity is unavailable. Client data cannot be opened.");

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

    public static string GliFilePath =>
        Path.Combine(DirectoryPath, "gli.txt");

    public static string LoadGli() =>
        File.Exists(GliFilePath)
            ? File.ReadAllText(GliFilePath, Encoding.UTF8)
            : "";

    public static void SaveGli(string text)
    {
        Directory.CreateDirectory(DirectoryPath);

        var temp = GliFilePath + ".tmp";
        File.WriteAllText(temp, text ?? "", Encoding.UTF8);
        File.Move(temp, GliFilePath, true);
    }
}

internal static class VisualAssets
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Stream Resource(string name) =>
        typeof(VisualAssets).Assembly
            .GetManifestResourceStream(
                "ChannelsQuasar.Assets." + name)
        ?? throw new InvalidOperationException(
            "Missing visual asset: " + name);

    public static Icon AppIcon { get; } = LoadIcon();

    public static Icon ClientMonitorIcon { get; } = CreateMonitorIcon();
    public static Icon FileManagerIcon { get; } = CreateFolderWindowIcon();
    public static Icon TerminalIcon { get; } = CreateTerminalWindowIcon();
    public static Icon TcpIcon { get; } = CreateTcpWindowIcon();
    public static Icon TaskManagerIcon { get; } = CreateTaskManagerWindowIcon();
    public static Icon StartupIcon { get; } = CreateStartupWindowIcon();
    public static Icon RegistryIcon { get; } = CreateRegistryWindowIcon();
    public static Icon ActivityIcon { get; } = CreateActivityWindowIcon();
    public static Icon SupportIcon { get; } = CreateSupportWindowIcon();

    private static Icon LoadIcon()
    {
        using var stream = Resource("Channels.ico");
        using var icon = new Icon(stream);

        return (Icon)icon.Clone();
    }

    private static Icon BitmapToIcon(Bitmap bmp)
    {
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static Icon CreateMonitorIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bezel = new SolidBrush(Color.FromArgb(45, 55, 72));
        using var screen = new LinearGradientBrush(
            new Rectangle(4, 5, 24, 15),
            Color.FromArgb(56, 189, 248),
            Color.FromArgb(2, 132, 199),
            LinearGradientMode.ForwardDiagonal);
        using var stand = new SolidBrush(Color.FromArgb(100, 116, 139));
        using var border = new Pen(Color.FromArgb(30, 41, 59), 1.5f);

        g.FillRectangle(bezel, 2, 3, 28, 19);
        g.DrawRectangle(border, 2, 3, 27, 18);
        g.FillRectangle(screen, 4, 5, 24, 15);
        g.FillRectangle(stand, 13, 22, 6, 4);
        g.FillRectangle(stand, 9, 26, 14, 3);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateFolderWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var tab = new SolidBrush(Color.FromArgb(217, 160, 10));
        using var body = new SolidBrush(Color.FromArgb(250, 204, 21));
        using var border = new Pen(Color.FromArgb(161, 98, 7), 1.5f);

        g.FillRectangle(tab, 3, 6, 11, 5);
        g.FillRectangle(body, 3, 10, 26, 17);
        g.DrawRectangle(border, 3, 10, 25, 16);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateTerminalWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bg = new SolidBrush(Color.FromArgb(24, 24, 27));
        using var top = new SolidBrush(Color.FromArgb(63, 63, 70));
        using var border = new Pen(Color.FromArgb(113, 113, 122), 1.5f);
        using var promptPen = new Pen(Color.FromArgb(74, 222, 128), 2.4f);

        g.FillRectangle(bg, 2, 4, 28, 24);
        g.FillRectangle(top, 2, 4, 28, 5);
        g.DrawRectangle(border, 2, 4, 27, 23);

        g.DrawLines(promptPen, [new Point(7, 13), new Point(12, 17), new Point(7, 21)]);
        g.DrawLine(promptPen, 15, 21, 23, 21);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateTcpWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var linePen = new Pen(Color.FromArgb(59, 130, 246), 2.2f);
        using var nodeBrush = new SolidBrush(Color.FromArgb(37, 99, 235));
        using var accentBrush = new SolidBrush(Color.FromArgb(14, 165, 233));

        g.DrawLine(linePen, 16, 8, 8, 22);
        g.DrawLine(linePen, 16, 8, 24, 22);
        g.DrawLine(linePen, 8, 22, 24, 22);

        g.FillEllipse(nodeBrush, 11, 3, 10, 10);
        g.FillEllipse(accentBrush, 3, 17, 10, 10);
        g.FillEllipse(accentBrush, 19, 17, 10, 10);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateTaskManagerWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bg = new SolidBrush(Color.FromArgb(240, 253, 244));
        using var border = new Pen(Color.FromArgb(22, 163, 74), 1.8f);
        using var wave = new Pen(Color.FromArgb(21, 128, 61), 2.4f);

        g.FillRectangle(bg, 3, 5, 26, 22);
        g.DrawRectangle(border, 3, 5, 25, 21);
        g.DrawLines(wave,
        [
            new Point(5, 18),
            new Point(10, 18),
            new Point(13, 10),
            new Point(17, 23),
            new Point(21, 14),
            new Point(27, 14)
        ]);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateStartupWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var circle = new SolidBrush(Color.FromArgb(37, 99, 235));
        using var play = new SolidBrush(Color.White);

        g.FillEllipse(circle, 3, 3, 26, 26);
        g.FillPolygon(play, [new Point(13, 9), new Point(23, 16), new Point(13, 23)]);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateRegistryWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var c1 = new SolidBrush(Color.FromArgb(14, 165, 233));
        using var c2 = new SolidBrush(Color.FromArgb(3, 105, 161));
        using var c3 = new SolidBrush(Color.FromArgb(56, 189, 248));
        using var border = new Pen(Color.FromArgb(12, 74, 110), 1.2f);

        g.FillRectangle(c1, 5, 14, 10, 10);
        g.DrawRectangle(border, 5, 14, 10, 10);

        g.FillRectangle(c2, 16, 16, 10, 10);
        g.DrawRectangle(border, 16, 16, 10, 10);

        g.FillRectangle(c3, 11, 5, 10, 10);
        g.DrawRectangle(border, 11, 5, 10, 10);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateActivityWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bg = new SolidBrush(Color.White);
        using var border = new Pen(Color.FromArgb(71, 85, 105), 1.5f);
        using var b1 = new SolidBrush(Color.FromArgb(0, 120, 215));
        using var b2 = new SolidBrush(Color.FromArgb(22, 163, 74));
        using var b3 = new SolidBrush(Color.FromArgb(245, 158, 11));

        g.FillRectangle(bg, 3, 4, 26, 24);
        g.DrawRectangle(border, 3, 4, 25, 23);

        g.FillRectangle(b1, 7, 16, 4, 9);
        g.FillRectangle(b2, 14, 10, 4, 15);
        g.FillRectangle(b3, 21, 13, 4, 12);

        return BitmapToIcon(bmp);
    }

    private static Icon CreateSupportWindowIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var circle = new SolidBrush(Color.FromArgb(2, 132, 199));
        using var font = new Font("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        g.FillEllipse(circle, 3, 3, 26, 26);
        g.DrawString("?", font, Brushes.White, new RectangleF(3, 3, 26, 26), sf);

        return BitmapToIcon(bmp);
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
                PixelFormat.Format32bppArgb);

            using (var g = Graphics.FromImage(tile))
            {
                g.InterpolationMode =
                    InterpolationMode.HighQualityBicubic;

                g.PixelOffsetMode =
                    PixelOffsetMode.HighQuality;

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

    public static ImageList FileIcons { get; } = BuildFileIcons();

    private static ImageList BuildFileIcons()
    {
        var list = new ImageList
        {
            ColorDepth = ColorDepth.Depth32Bit,
            ImageSize = new Size(16, 16),
            TransparentColor = Color.Transparent
        };

        list.Images.Add("folder", DrawFolderIcon());
        list.Images.Add("pdf", DrawDocIcon(Color.FromArgb(210, 42, 42), "PDF"));
        list.Images.Add("txt", DrawDocIcon(Color.FromArgb(100, 116, 139), "TXT"));
        list.Images.Add("docx", DrawDocIcon(Color.FromArgb(37, 99, 235), "DOC"));
        list.Images.Add("xlsx", DrawDocIcon(Color.FromArgb(22, 163, 74), "XLS"));

        return list;
    }

    private static Bitmap DrawFolderIcon()
    {
        var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var tabBrush = new SolidBrush(Color.FromArgb(234, 179, 8));
        using var bodyBrush = new SolidBrush(Color.FromArgb(250, 204, 21));
        using var pen = new Pen(Color.FromArgb(180, 130, 8), 1f);

        g.FillRectangle(tabBrush, 1, 3, 6, 3);
        g.FillRectangle(bodyBrush, 1, 5, 14, 9);
        g.DrawRectangle(pen, 1, 5, 13, 8);
        return bmp;
    }

    private static Bitmap DrawDocIcon(Color badgeColor, string tag)
    {
        var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var paper = new SolidBrush(Color.White);
        using var border = new Pen(Color.FromArgb(148, 163, 184), 1f);
        using var badge = new SolidBrush(badgeColor);
        using var font = new Font("Segoe UI", 4.5F, FontStyle.Bold);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        g.FillRectangle(paper, 2, 1, 12, 14);
        g.DrawRectangle(border, 2, 1, 11, 13);
        g.FillRectangle(badge, 2, 8, 12, 6);
        g.DrawString(tag, font, Brushes.White, new RectangleF(1, 8, 14, 6), sf);
        return bmp;
    }
}

internal static class DeviceSeed
{
    public static Random CreateRandom(Device device, string salt)
    {
        string key = $"{device.IP}|{device.UserPC}|{device.Tag}|{device.OS}|{salt}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        int seed = BitConverter.ToInt32(hash, 0);
        return new Random(seed);
    }

    public static string ExtractUser(Device device)
    {
        if (string.IsNullOrWhiteSpace(device.UserPC))
            return "User";

        int at = device.UserPC.IndexOf('@');
        string user = at > 0 ? device.UserPC[..at] : device.UserPC;
        string cleaned = Regex.Replace(user.Trim(), @"[^A-Za-z0-9._-]", "");
        return string.IsNullOrWhiteSpace(cleaned) ? "User" : cleaned;
    }

    public static string ShortLowerHash10()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(5);
        return Convert.ToHexString(bytes).ToLowerInvariant();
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
        [113, 62, 187, 60, 60, 79, 150, 180, 105];

    public static void Style(
        Form form,
        string title,
        int width,
        int height)
    {
        form.Text = title;
        form.Icon = VisualAssets.AppIcon;
        form.ShowIcon = true;
        form.BackColor = Color.White;
        form.ForeColor = Color.Black;
        form.Font = new Font("Segoe UI", 9F);

        form.StartPosition =
            FormStartPosition.CenterScreen;

        form.Size = new Size(width, height);

        form.MinimumSize = new Size(
            Math.Min(width, 720),
            Math.Min(height, 400));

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
            "Client data",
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
            702,
            330);

        MinimumSize = new Size(640, 300);

        grid.MultiSelect = true;
        grid.Font = new Font("Segoe UI", 9F);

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
            RenderMode = ToolStripRenderMode.System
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
                "\nKey:7ha561jp67ho (Keep this build private)." +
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
            Font = new Font("Segoe UI", 9F),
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
                VisualAssets.FileManagerIcon),

            ClientItem(
                "Startup Manager",
                VisualAssets.StartupIcon),

            ClientItem(
                "Task Manager",
                VisualAssets.TaskManagerIcon),

            ClientItem(
                "Remote Shell",
                VisualAssets.TerminalIcon),

            ClientItem(
                "TCP Connections",
                VisualAssets.TcpIcon),

            ClientItem(
                "Reverse Proxy",
                VisualAssets.TerminalIcon),

            ClientItem(
                "Registry Editor",
                VisualAssets.RegistryIcon)
        ]);

        var execute =
            Branch("Remote Execute", SystemIcons.Warning);

        execute.DropDownItems.AddRange(
        [
            ClientItem(
                "Local File...",
                VisualAssets.FileManagerIcon),

            ClientItem(
                "Web File...",
                VisualAssets.FileManagerIcon)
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

        var activityMonitorItem = ClientItem(
            "Activity Monitor",
            VisualAssets.ActivityIcon);

        var monitoring =
            Branch("Monitoring", SystemIcons.Information);

        monitoring.DropDownItems.AddRange(
        [
            UI.Item("View insights", ShowInsights),
            activityMonitorItem
        ]);

        var support =
            Branch("User Support", VisualAssets.SupportIcon);

        support.DropDownItems.AddRange(
        [
            UI.Item(
                "Copy device record",
                CopySelected),

            ClientItem(
                "Support preview",
                VisualAssets.SupportIcon)
        ]);

        var connectionPreviewItem = ClientItem(
            "Connection preview",
            VisualAssets.TerminalIcon);

        var management =
            Branch(
                "Client Management",
                SystemIcons.Application);

        management.DropDownItems.AddRange(
        [
            UI.Item("Manage records", Manage),
            connectionPreviewItem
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
            bool hasSingle = UI.Selected(grid) is not null;

            administration.Enabled = hasSingle;
            support.Enabled = hasSingle;
            activityMonitorItem.Enabled = hasSingle;
            connectionPreviewItem.Enabled = hasSingle;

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
                grid.HitTest(e.Location).Item?.Tag is Device device)
            {
                OpenConnectedSession(device);
            }
        };

        grid.SelectedIndexChanged += (_, _) =>
            UpdateStatus();

        FormClosed += (_, _) =>
            insights?.Close();

        RefreshRecords();

        Log("Client connections initialized");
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
            () => OpenEntryTool(text),
            icon);

    private void OpenConnectedSession(Device device)
    {
        Log($"Opened session window: {device.IP}");
        var window = new ConnectedClientWindow(device);
        window.Show(this);
    }

    private void OpenEntryTool(string action)
    {
        if (UI.Selected(grid) is not Device device)
            return;

        Log($"Client tool opened: {action} ({device.IP})");

        Form window = action switch
        {
            "File Manager" or "Local File..." or "Web File..." =>
                new FileManagerWindow(device, action),

            "Remote Shell" or "Reverse Proxy" or "Shutdown" or "Restart" or "Standby" or "Connection preview" =>
                new TerminalWindow(device, action),

            "TCP Connections" =>
                new TcpConnectionsWindow(device),

            "Task Manager" =>
                new TaskManagerWindow(device),

            "Startup Manager" =>
                new StartupManagerWindow(device),

            "Registry Editor" =>
                new RegistryEditorWindow(device),

            "Activity Monitor" =>
                new ActivityMonitorWindow(device),

            "Support preview" =>
                new SupportPreviewWindow(device),

            _ => new TerminalWindow(device, action)
        };

        window.Show(this);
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
            $"Live clients: {records.Count}  |  " +
            $"Selected: {grid.SelectedItems.Count}  |  " +
            "Client connections — live clients" +
            (storageAvailable
                ? ""
                : "  |  Client data error: editing disabled");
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

            Log("Client data reloaded");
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

            Log("Client data copied");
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
                    : "Client data exported");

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
                "Fix the client data error and use " +
                "File > Refresh records before editing.");

            return;
        }

        using var login = new LoginWindow();

        if (login.ShowDialog(this) != DialogResult.OK)
            return;

        Log("Client management window opened");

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

internal sealed class ToggleSwitch : Control
{
    private bool isChecked;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => isChecked;
        set
        {
            if (isChecked == value)
                return;
            isChecked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        Size = new Size(88, 24);
        Cursor = Cursors.Hand;
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Checked = !Checked;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.White);

        int trackW = 44;
        int trackH = 22;
        int trackY = (Height - trackH) / 2;
        var trackRect = new Rectangle(0, trackY, trackW, trackH);

        using var path = RoundedPill(trackRect);
        using var trackBrush = new SolidBrush(
            isChecked ? Color.FromArgb(0, 120, 215) : Color.FromArgb(180, 188, 198));
        g.FillPath(trackBrush, path);

        int knobSize = trackH - 4;
        int knobX = isChecked ? trackW - knobSize - 2 : 2;
        int knobY = trackY + 2;
        using var knobBrush = new SolidBrush(Color.White);
        g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);

        string label = isChecked ? "Yes" : "No";
        using var textFont = new Font("Segoe UI", 9F, isChecked ? FontStyle.Bold : FontStyle.Regular);
        using var textBrush = new SolidBrush(isChecked ? Color.FromArgb(0, 120, 215) : Color.DimGray);
        g.DrawString(label, textFont, textBrush, trackW + 8, (Height - 16) / 2f);
    }

    private static GraphicsPath RoundedPill(Rectangle rect)
    {
        int r = rect.Height;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, r, r, 90, 180);
        path.AddArc(rect.Right - r, rect.Y, r, r, 270, 180);
        path.CloseFigure();
        return path;
    }
}

internal sealed class ConnectedClientWindow : Form
{
    private static readonly Color WindowsBlue = Color.FromArgb(0, 120, 215);

    private readonly System.Windows.Forms.Timer animTimer = new();
    private readonly System.Windows.Forms.Timer delayTimer = new() { Interval = 300_000 };
    private readonly System.Windows.Forms.Timer? glitchExitTimer;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Random glitchRng = new();
    private readonly bool glitchMode;

    private bool showDelayedText;
    private double renderedElapsed;
    private int glitchOffsetX;
    private int glitchOffsetY;
    private int glitchTextDots = 2;

    private const int DotCount = 5;
    private const double CycleSeconds = 5.4;
    private const double DotDelaySeconds = 0.27;
    private const double ActiveSpanSeconds = 4.1;

    public ConnectedClientWindow(Device device)
    {
        glitchMode = device.Glitch;

        UI.Style(
            this,
            $"{device.IP} - Connected",
            820,
            520);

        Icon = VisualAssets.ClientMonitorIcon;
        BackColor = WindowsBlue;
        ForeColor = Color.White;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);
        UpdateStyles();

        animTimer.Interval = glitchMode ? 320 : 16;
        animTimer.Tick += (_, _) =>
        {
            if (glitchMode)
            {
                // Very laggy, stuttered frame progression
                if (glitchRng.Next(3) != 0)
                    renderedElapsed = clock.Elapsed.TotalSeconds;

                glitchOffsetX = glitchRng.Next(-2, 3);
                glitchOffsetY = glitchRng.Next(-1, 2);
                glitchTextDots = glitchRng.Next(1, 4);
                animTimer.Interval = glitchRng.Next(260, 780);
            }
            else
            {
                renderedElapsed = clock.Elapsed.TotalSeconds;
                glitchOffsetX = 0;
                glitchOffsetY = 0;
            }

            Invalidate();
        };

        delayTimer.Tick += (_, _) =>
        {
            delayTimer.Stop();
            showDelayedText = true;
            Invalidate();
        };

        if (glitchMode)
        {
            glitchExitTimer = new System.Windows.Forms.Timer { Interval = 15_000 };
            glitchExitTimer.Tick += (_, _) =>
            {
                glitchExitTimer.Stop();
                animTimer.Stop();
                delayTimer.Stop();
                Application.Exit();
            };
        }

        Shown += (_, _) =>
        {
            animTimer.Start();
            delayTimer.Start();
            glitchExitTimer?.Start();
        };

        Resize += (_, _) => Invalidate();
        SizeChanged += (_, _) => Invalidate();

        FormClosed += (_, _) =>
        {
            animTimer.Stop();
            animTimer.Dispose();
            delayTimer.Stop();
            delayTimer.Dispose();
            if (glitchExitTimer is not null)
            {
                glitchExitTimer.Stop();
                glitchExitTimer.Dispose();
            }
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Handled completely inside OnPaint to eliminate any flicker or box artifacts on resize/maximize
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(WindowsBlue);

        int w = ClientSize.Width;
        int h = ClientSize.Height;

        const float spinnerSize = 64f;
        const float gap1 = 18f;
        const float gap2 = 10f;

        string primaryText = glitchMode
            ? "Connecting" + new string('.', glitchTextDots) + " Please wait"
            : "Connecting.. Please wait";
        const string secondaryText = "It's taking longer than usual";

        using var primaryFont = new Font("Segoe UI", 15F, FontStyle.Regular);
        using var secondaryFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        using var primaryBrush = new SolidBrush(Color.White);
        using var secondaryBrush = new SolidBrush(Color.FromArgb(228, 240, 255));

        SizeF primarySize = g.MeasureString(primaryText, primaryFont);
        SizeF secondarySize = showDelayedText ? g.MeasureString(secondaryText, secondaryFont) : SizeF.Empty;

        float totalHeight = spinnerSize + gap1 + primarySize.Height +
                            (showDelayedText ? gap2 + secondarySize.Height : 0f);

        float startY = Math.Max(20f, (h - totalHeight) / 2f);
        float cx = (w / 2f) + glitchOffsetX;
        float cy = startY + (spinnerSize / 2f) + glitchOffsetY;
        float radius = spinnerSize * 0.36f;
        float dotRadius = 3.5f;

        double elapsed = renderedElapsed % CycleSeconds;

        for (int i = 0; i < DotCount; i++)
        {
            double tLocal = elapsed - (i * DotDelaySeconds);
            if (tLocal < 0 || tLocal > ActiveSpanSeconds)
                continue;

            double p = tLocal / ActiveSpanSeconds;

            double angleDeg = 90.0 + (p * 720.0) - (52.0 * Math.Sin(p * Math.PI * 4.0));
            double angleRad = angleDeg * Math.PI / 180.0;

            float x = cx + (float)(radius * Math.Cos(angleRad));
            float y = cy + (float)(radius * Math.Sin(angleRad));

            double alphaFactor = 1.0;
            if (p < 0.08)
                alphaFactor = p / 0.08;
            else if (p > 0.88)
                alphaFactor = (1.0 - p) / 0.12;

            int alpha = Math.Clamp((int)(alphaFactor * 255), 0, 255);

            using var dotBrush = new SolidBrush(Color.FromArgb(alpha, Color.White));
            g.FillEllipse(dotBrush, x - dotRadius, y - dotRadius, dotRadius * 2f, dotRadius * 2f);
        }

        float primaryY = startY + spinnerSize + gap1 + glitchOffsetY;
        g.DrawString(
            primaryText,
            primaryFont,
            primaryBrush,
            ((w - primarySize.Width) / 2f) + glitchOffsetX,
            primaryY);

        if (showDelayedText)
        {
            float secondaryY = primaryY + primarySize.Height + gap2;
            g.DrawString(
                secondaryText,
                secondaryFont,
                secondaryBrush,
                (w - secondarySize.Width) / 2f,
                secondaryY);
        }
    }
}

internal sealed class FileManagerWindow : Form
{
    private readonly System.Windows.Forms.Timer errorTimer = new() { Interval = 2000 };
    private readonly ListView fileList = new();
    private readonly TextBox pathBox = new();

    private static readonly string[] FolderNames =
    [
        "Documents", "Invoices", "Contracts", "Reports", "Exports",
        "Backups", "Archives", "Receipts", "Templates", "Projects",
        "Downloads", "Statements", "Work", "Scans"
    ];

    private static readonly string[] PdfPrefixes =
    [
        "Invoice", "Report", "Booking", "Statement", "Summary",
        "Contract", "Receipt", "Form", "Record", "Audit",
        "Order", "Schedule", "Brief", "Account"
    ];

    private static readonly string[] DocPrefixes =
    [
        "notes", "log", "draft", "memo", "checklist",
        "budget", "roster", "manifest", "config", "export"
    ];

    public FileManagerWindow(Device device, string titlePrefix)
    {
        string user = DeviceSeed.ExtractUser(device);
        string initialPath = titlePrefix == "Web File..."
            ? $@"C:\Users\{user}\Downloads"
            : $@"C:\Users\{user}\Desktop";

        UI.Style(
            this,
            $"{titlePrefix} — {device.IP} ({device.UserPC})",
            900,
            560);

        Icon = VisualAssets.FileManagerIcon;

        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(8, 6, 8, 6),
            BackColor = SystemColors.Control
        };

        var backBtn = new Button { Text = "←", Width = 30, Dock = DockStyle.Left };
        var upBtn = new Button { Text = "↑", Width = 30, Dock = DockStyle.Left };
        var refreshBtn = new Button { Text = "Refresh", Width = 68, Dock = DockStyle.Right };

        pathBox.Dock = DockStyle.Fill;
        pathBox.Text = initialPath;
        pathBox.ReadOnly = true;
        pathBox.BackColor = Color.White;

        topBar.Controls.Add(pathBox);
        topBar.Controls.Add(refreshBtn);
        topBar.Controls.Add(upBtn);
        topBar.Controls.Add(backBtn);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 190,
            FixedPanel = FixedPanel.Panel1
        };

        var navTree = new TreeView
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            ImageList = VisualAssets.FileIcons,
            ImageKey = "folder",
            SelectedImageKey = "folder"
        };

        var quickAccess = new TreeNode("Quick access", 0, 0);
        quickAccess.Nodes.Add(new TreeNode("Desktop", 0, 0));
        quickAccess.Nodes.Add(new TreeNode("Documents", 0, 0));
        quickAccess.Nodes.Add(new TreeNode("Downloads", 0, 0));
        quickAccess.Nodes.Add(new TreeNode("Pictures", 0, 0));

        var thisPc = new TreeNode("This PC", 0, 0);
        thisPc.Nodes.Add(new TreeNode("Local Disk (C:)", 0, 0));
        thisPc.Nodes.Add(new TreeNode("Shared Volume (D:)", 0, 0));

        navTree.Nodes.Add(quickAccess);
        navTree.Nodes.Add(thisPc);
        navTree.ExpandAll();

        fileList.Dock = DockStyle.Fill;
        fileList.View = View.Details;
        fileList.FullRowSelect = true;
        fileList.BorderStyle = BorderStyle.FixedSingle;
        fileList.SmallImageList = VisualAssets.FileIcons;

        fileList.Columns.Add("Name", 290);
        fileList.Columns.Add("Date modified", 150);
        fileList.Columns.Add("Type", 130);
        fileList.Columns.Add("Size", 95, HorizontalAlignment.Right);

        PopulateDeterministicFiles(device);

        split.Panel1.Controls.Add(navTree);
        split.Panel2.Controls.Add(fileList);

        var statusStrip = new StatusStrip { BackColor = SystemColors.Control };
        statusStrip.Items.Add(new ToolStripStatusLabel(
            $"{fileList.Items.Count} items  |  Connected: {device.IP}"));

        Controls.Add(split);
        Controls.Add(statusStrip);
        Controls.Add(topBar);

        errorTimer.Tick += (_, _) =>
        {
            errorTimer.Stop();

            if (IsDisposed || !IsHandleCreated)
                return;

            string errorId = DeviceSeed.ShortLowerHash10();

            MessageBox.Show(
                this,
                "Internal Error: Contact windows support\n" +
                "Diagnosis and system error has been shared with Microsoft\n" +
                $"Error ID: {errorId}",
                "Windows Support",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            Close();
        };

        Shown += (_, _) => errorTimer.Start();

        FormClosed += (_, _) =>
        {
            errorTimer.Stop();
            errorTimer.Dispose();
        };
    }

    private void PopulateDeterministicFiles(Device device)
    {
        var rng = DeviceSeed.CreateRandom(device, "file_manager_v1");
        var baseDate = new DateTime(2026, 11, 20, 9, 0, 0);

        int folderCount = rng.Next(2, 5);
        var usedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < folderCount; i++)
        {
            string name = FolderNames[rng.Next(FolderNames.Length)];
            while (!usedFolders.Add(name))
                name = FolderNames[rng.Next(FolderNames.Length)] + "_" + rng.Next(10, 99);

            DateTime dt = baseDate.AddDays(-rng.Next(1, 240)).AddMinutes(rng.Next(0, 1440));
            fileList.Items.Add(new ListViewItem(
                [name, dt.ToString("yyyy-MM-dd HH:mm"), "File folder", ""])
            {
                ImageKey = "folder"
            });
        }

        int pdfCount = rng.Next(5, 9);
        var usedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < pdfCount; i++)
        {
            string prefix = PdfPrefixes[rng.Next(PdfPrefixes.Length)];
            int num = rng.Next(1000, 9999);
            string name = rng.Next(2) == 0 ? $"{num}.pdf" : $"{prefix}_{num}.pdf";
            while (!usedFiles.Add(name))
                name = $"{prefix}_{rng.Next(1000, 9999)}.pdf";

            DateTime dt = baseDate.AddDays(-rng.Next(1, 180)).AddMinutes(rng.Next(0, 1440));
            int sizeKb = rng.Next(48, 4850);

            fileList.Items.Add(new ListViewItem(
                [name, dt.ToString("yyyy-MM-dd HH:mm"), "PDF Document", $"{sizeKb:N0} KB"])
            {
                ImageKey = "pdf"
            });
        }

        int otherCount = rng.Next(4, 8);
        string[] exts = ["txt", "docx", "xlsx"];

        for (int i = 0; i < otherCount; i++)
        {
            string ext = exts[rng.Next(exts.Length)];
            string prefix = DocPrefixes[rng.Next(DocPrefixes.Length)];
            int num = rng.Next(100, 9999);
            string name = ext == "txt" && rng.Next(2) == 0
                ? $"{num}.txt"
                : $"{prefix}_{num}.{ext}";

            while (!usedFiles.Add(name))
                name = $"{prefix}_{rng.Next(100, 9999)}.{ext}";

            string typeLabel = ext switch
            {
                "txt" => "Text Document",
                "docx" => "Microsoft Word Document",
                _ => "Microsoft Excel Worksheet"
            };

            DateTime dt = baseDate.AddDays(-rng.Next(1, 180)).AddMinutes(rng.Next(0, 1440));
            int sizeKb = rng.Next(2, 640);

            fileList.Items.Add(new ListViewItem(
                [name, dt.ToString("yyyy-MM-dd HH:mm"), typeLabel, $"{sizeKb:N0} KB"])
            {
                ImageKey = ext
            });
        }
    }
}

internal sealed class TerminalWindow : Form
{
    private readonly RichTextBox output = new();
    private readonly TextBox input = new();
    private readonly string promptPrefix;
    private readonly Device device;

    public TerminalWindow(Device target, string mode)
    {
        device = target;
        string user = DeviceSeed.ExtractUser(device);
        promptPrefix = $@"C:\Users\{user}> ";

        UI.Style(
            this,
            $"{mode} — {device.IP}",
            820,
            500);

        Icon = VisualAssets.TerminalIcon;
        BackColor = Color.FromArgb(12, 12, 12);
        ForeColor = Color.FromArgb(204, 204, 204);

        output.Dock = DockStyle.Fill;
        output.ReadOnly = true;
        output.BackColor = Color.FromArgb(12, 12, 12);
        output.ForeColor = Color.FromArgb(204, 204, 204);
        output.Font = new Font("Consolas", 10F);
        output.BorderStyle = BorderStyle.None;
        output.DetectUrls = false;

        var inputBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            BackColor = Color.FromArgb(20, 20, 20),
            Padding = new Padding(6, 4, 6, 4)
        };

        var promptLabel = new Label
        {
            Text = promptPrefix,
            AutoSize = true,
            Dock = DockStyle.Left,
            ForeColor = Color.FromArgb(74, 222, 128),
            Font = new Font("Consolas", 10F),
            TextAlign = ContentAlignment.MiddleLeft
        };

        input.Dock = DockStyle.Fill;
        input.BackColor = Color.FromArgb(20, 20, 20);
        input.ForeColor = Color.White;
        input.BorderStyle = BorderStyle.None;
        input.Font = new Font("Consolas", 10F);

        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;

            e.SuppressKeyPress = true;
            HandleCommand(input.Text.Trim());
            input.Clear();
        };

        inputBar.Controls.Add(input);
        inputBar.Controls.Add(promptLabel);

        Controls.Add(output);
        Controls.Add(inputBar);

        WriteInitialBanner(mode, user);

        Shown += (_, _) => input.Focus();
    }

    private void WriteInitialBanner(string mode, string user)
    {
        var rng = DeviceSeed.CreateRandom(device, "term_" + mode);
        var sb = new StringBuilder();

        sb.AppendLine("Microsoft Windows [Version 10.0.19045.5131]");
        sb.AppendLine("(c) Microsoft Corporation. All rights reserved.");
        sb.AppendLine();

        switch (mode)
        {
            case "Remote Shell":
                sb.AppendLine($"[*] Attached console session to {device.IP} ({device.UserPC})");
                sb.AppendLine($"[*] OS: {device.OS}");
                sb.AppendLine();
                sb.AppendLine($"{promptPrefix}whoami");
                sb.AppendLine(string.IsNullOrWhiteSpace(device.UserPC) ? user : device.UserPC);
                sb.AppendLine();
                sb.AppendLine($"{promptPrefix}echo %COMPUTERNAME%");
                sb.AppendLine($"DESKTOP-{rng.Next(100000, 999999)}");
                break;

            case "Reverse Proxy":
                int port = rng.Next(1080, 9080);
                sb.AppendLine($"[*] Initializing SOCKS5 reverse proxy channel -> {device.IP}");
                sb.AppendLine($"[*] Local bind: 127.0.0.1:{port}");
                sb.AppendLine("[*] Tunnel cipher: TLS 1.3 / AES-256-GCM");
                sb.AppendLine($"[+] Handshake established ({rng.Next(18, 64)} ms)");
                sb.AppendLine("[*] Waiting for forwarded streams...");
                break;

            case "Shutdown":
                sb.AppendLine($"{promptPrefix}power-action --mode shutdown");
                sb.AppendLine($"[*] Power-off request queued for {device.IP} ({device.UserPC})");
                sb.AppendLine("[*] Awaiting endpoint acknowledgement...");
                break;

            case "Restart":
                sb.AppendLine($"{promptPrefix}power-action --mode restart");
                sb.AppendLine($"[*] Reboot request queued for {device.IP} ({device.UserPC})");
                sb.AppendLine("[*] Awaiting endpoint acknowledgement...");
                break;

            case "Standby":
                sb.AppendLine($"{promptPrefix}power-action --mode standby");
                sb.AppendLine($"[*] Standby transition queued for {device.IP} ({device.UserPC})");
                sb.AppendLine("[*] Awaiting endpoint acknowledgement...");
                break;

            case "Connection preview":
                sb.AppendLine($"{promptPrefix}ping {device.IP}");
                sb.AppendLine();
                sb.AppendLine($"Pinging {device.IP} with 32 bytes of data:");
                for (int i = 0; i < 4; i++)
                {
                    sb.AppendLine($"Reply from {device.IP}: bytes=32 time={rng.Next(14, 72)}ms TTL={rng.Next(52, 128)}");
                }
                sb.AppendLine();
                sb.AppendLine($"Ping statistics for {device.IP}:");
                sb.AppendLine("    Packets: Sent = 4, Received = 4, Lost = 0 (0% loss)");
                break;

            default:
                sb.AppendLine($"[*] Terminal session active for {device.IP} ({mode})");
                break;
        }

        sb.AppendLine();
        output.Text = sb.ToString();
        output.SelectionStart = output.TextLength;
        output.ScrollToCaret();
    }

    private void HandleCommand(string cmd)
    {
        if (string.IsNullOrEmpty(cmd))
            return;

        if (cmd.Equals("cls", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            output.Clear();
            return;
        }

        if (cmd.Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            Close();
            return;
        }

        output.AppendText($"{promptPrefix}{cmd}{Environment.NewLine}");

        if (cmd.Equals("whoami", StringComparison.OrdinalIgnoreCase))
        {
            output.AppendText($"{device.UserPC}{Environment.NewLine}{Environment.NewLine}");
        }
        else if (cmd.Equals("ipconfig", StringComparison.OrdinalIgnoreCase))
        {
            output.AppendText(
                $"Ethernet adapter Ethernet0:{Environment.NewLine}" +
                $"   IPv4 Address. . . . . . . . . . . : {device.IP}{Environment.NewLine}" +
                $"   Subnet Mask . . . . . . . . . . . : 255.255.255.0{Environment.NewLine}{Environment.NewLine}");
        }
        else if (cmd.Equals("cev", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var (h, v) in UI.Headers.Zip(device.Values()))
                output.AppendText($"  {h + ":",-18} {v}{Environment.NewLine}");
            output.AppendText(Environment.NewLine);
        }
        else if (cmd.Equals("cld", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var all = Store.Load();
                foreach (var d in all)
                    output.AppendText($"{d.IP,-16} {d.Tag,-12} {d.UserPC,-22} {d.Status,-10} {d.Country}{Environment.NewLine}");
                output.AppendText($"Total: {all.Count}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (Exception ex)
            {
                output.AppendText($"Error: {ex.Message}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        else if (cmd.Equals("gli", StringComparison.OrdinalIgnoreCase))
        {
            string content = Store.LoadGli();
            output.AppendText((string.IsNullOrEmpty(content) ? "(empty)" : content) + Environment.NewLine + Environment.NewLine);
        }
        else if (cmd.Equals("help", StringComparison.OrdinalIgnoreCase) ||
                 cmd.Equals("ceh", StringComparison.OrdinalIgnoreCase))
        {
            output.AppendText($"Available commands: cld, cev, gli, whoami, ipconfig, cls, exit{Environment.NewLine}{Environment.NewLine}");
        }
        else
        {
            output.AppendText($"'{cmd}' is awaiting remote host response...{Environment.NewLine}{Environment.NewLine}");
        }

        output.SelectionStart = output.TextLength;
        output.ScrollToCaret();
    }
}

internal sealed class TcpConnectionsWindow : Form
{
    public TcpConnectionsWindow(Device device)
    {
        UI.Style(
            this,
            $"TCP Connections — {device.IP} ({device.UserPC})",
            880,
            500);

        Icon = VisualAssets.TcpIcon;

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var refresh = new Button { Text = "Refresh", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };
        toolbar.Controls.AddRange([refresh, close]);

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BorderStyle = BorderStyle.FixedSingle
        };

        list.Columns.Add("Process", 145);
        list.Columns.Add("Local Address", 130);
        list.Columns.Add("Local Port", 85);
        list.Columns.Add("Remote Address", 135);
        list.Columns.Add("Remote Port", 90);
        list.Columns.Add("State", 120);

        void Populate()
        {
            list.BeginUpdate();
            list.Items.Clear();

            var rng = DeviceSeed.CreateRandom(device, "tcp_v1");
            string[] procs = ["svchost.exe", "chrome.exe", "msedge.exe", "System", "OneDrive.exe", "Teams.exe", "SearchHost.exe"];
            string[] states = ["ESTABLISHED", "ESTABLISHED", "ESTABLISHED", "LISTENING", "TIME_WAIT", "CLOSE_WAIT"];
            int[] remotePorts = [443, 80, 443, 8443, 5228, 3389, 53];

            int rows = rng.Next(10, 18);
            for (int i = 0; i < rows; i++)
            {
                string state = states[rng.Next(states.Length)];
                string remoteIp = state == "LISTENING"
                    ? "0.0.0.0"
                    : $"{rng.Next(13, 210)}.{rng.Next(1, 254)}.{rng.Next(1, 254)}.{rng.Next(1, 254)}";
                string remotePort = state == "LISTENING"
                    ? "0"
                    : remotePorts[rng.Next(remotePorts.Length)].ToString();

                list.Items.Add(new ListViewItem(
                [
                    procs[rng.Next(procs.Length)],
                    device.IP,
                    rng.Next(49152, 65000).ToString(),
                    remoteIp,
                    remotePort,
                    state
                ]));
            }

            list.EndUpdate();
        }

        Populate();

        refresh.Click += (_, _) => Populate();
        close.Click += (_, _) => Close();

        var statusBar = new StatusStrip { BackColor = SystemColors.Control };
        statusBar.Items.Add(new ToolStripStatusLabel($"Active TCP endpoints: {list.Items.Count}  |  Host: {device.IP}"));

        Controls.Add(list);
        Controls.Add(statusBar);
        Controls.Add(toolbar);
    }
}

internal sealed class TaskManagerWindow : Form
{
    private readonly System.Windows.Forms.Timer tickTimer = new() { Interval = 2000 };
    private readonly ListView list = new();
    private readonly ToolStripStatusLabel summary = new();
    private readonly Random liveRng = new();

    public TaskManagerWindow(Device device)
    {
        UI.Style(
            this,
            $"Task Manager — {device.IP} ({device.UserPC})",
            840,
            520);

        Icon = VisualAssets.TaskManagerIcon;

        list.Dock = DockStyle.Fill;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.GridLines = true;
        list.BorderStyle = BorderStyle.FixedSingle;

        list.Columns.Add("Name", 210);
        list.Columns.Add("PID", 75);
        list.Columns.Add("Status", 95);
        list.Columns.Add("CPU", 80);
        list.Columns.Add("Memory", 105);
        list.Columns.Add("User", 160);

        string user = DeviceSeed.ExtractUser(device);
        var rng = DeviceSeed.CreateRandom(device, "tasks_v1");

        (string Name, string Owner, int MemBase)[] baseProcs =
        [
            ("explorer.exe", user, 94),
            ("chrome.exe", user, 412),
            ("msedge.exe", user, 245),
            ("dwm.exe", "DWM-1", 68),
            ("svchost.exe", "SYSTEM", 38),
            ("RuntimeBroker.exe", user, 29),
            ("SearchHost.exe", user, 54),
            ("csrss.exe", "SYSTEM", 12),
            ("lsass.exe", "SYSTEM", 19),
            ("ShellExperienceHost.exe", user, 44),
            ("SecurityHealthService.exe", "SYSTEM", 26),
            ("spoolsv.exe", "SYSTEM", 17)
        ];

        foreach (var p in baseProcs)
        {
            int pid = rng.Next(420, 18400);
            double cpu = Math.Round(rng.NextDouble() * 4.5, 1);
            int mem = p.MemBase + rng.Next(-8, 42);

            list.Items.Add(new ListViewItem(
                [p.Name, pid.ToString(), "Running", $"{cpu:0.0}%", $"{mem} MB", p.Owner]));
        }

        var statusBar = new StatusStrip { BackColor = SystemColors.Control };
        statusBar.Items.Add(summary);

        void RefreshMetrics()
        {
            double totalCpu = 0;
            int totalMem = 0;

            foreach (ListViewItem item in list.Items)
            {
                double cpu = Math.Round(liveRng.NextDouble() * 3.8, 1);
                totalCpu += cpu;
                item.SubItems[3].Text = $"{cpu:0.0}%";

                if (int.TryParse(item.SubItems[4].Text.Replace(" MB", ""), out int m))
                    totalMem += m;
            }

            summary.Text = $"Processes: {list.Items.Count}  |  CPU: {Math.Min(99, (int)totalCpu)}%  |  Memory: {totalMem:N0} MB";
        }

        RefreshMetrics();
        tickTimer.Tick += (_, _) => RefreshMetrics();
        tickTimer.Start();

        FormClosed += (_, _) =>
        {
            tickTimer.Stop();
            tickTimer.Dispose();
        };

        Controls.Add(list);
        Controls.Add(statusBar);
    }
}

internal sealed class StartupManagerWindow : Form
{
    public StartupManagerWindow(Device device)
    {
        UI.Style(
            this,
            $"Startup Manager — {device.IP} ({device.UserPC})",
            860,
            460);

        Icon = VisualAssets.StartupIcon;

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BorderStyle = BorderStyle.FixedSingle
        };

        list.Columns.Add("Name", 175);
        list.Columns.Add("Publisher", 155);
        list.Columns.Add("Status", 90);
        list.Columns.Add("Startup Impact", 105);
        list.Columns.Add("Location", 280);

        var rng = DeviceSeed.CreateRandom(device, "startup_v1");

        (string Name, string Pub, string Impact, string Loc)[] items =
        [
            ("Microsoft OneDrive", "Microsoft Corporation", "High", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run"),
            ("Windows Security", "Microsoft Corporation", "Low", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run"),
            ("Microsoft Edge Auto-Launch", "Microsoft Corporation", "Medium", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run"),
            ("Realtek HD Audio", "Realtek Semiconductor", "Low", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run"),
            ("Microsoft Teams", "Microsoft Corporation", "High", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run"),
            ("Adobe Updater", "Adobe Inc.", "Medium", @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")
        ];

        foreach (var entry in items)
        {
            string state = rng.Next(4) == 0 ? "Disabled" : "Enabled";
            list.Items.Add(new ListViewItem([entry.Name, entry.Pub, state, entry.Impact, entry.Loc]));
        }

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var toggle = new Button { Text = "Enable / Disable", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };

        toggle.Click += (_, _) =>
        {
            if (list.SelectedItems.Count != 1)
                return;

            var row = list.SelectedItems[0];
            row.SubItems[2].Text = row.SubItems[2].Text == "Enabled" ? "Disabled" : "Enabled";
        };

        close.Click += (_, _) => Close();
        bar.Controls.AddRange([toggle, close]);

        Controls.Add(list);
        Controls.Add(bar);
    }
}

internal sealed class RegistryEditorWindow : Form
{
    public RegistryEditorWindow(Device device)
    {
        UI.Style(
            this,
            $"Registry Editor — {device.IP} ({device.UserPC})",
            900,
            540);

        Icon = VisualAssets.RegistryIcon;

        var pathBar = new TextBox
        {
            Dock = DockStyle.Top,
            ReadOnly = true,
            BackColor = Color.White,
            Text = @"Computer\HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run"
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 260
        };

        var tree = new TreeView
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            ImageList = VisualAssets.FileIcons,
            ImageKey = "folder",
            SelectedImageKey = "folder"
        };

        var values = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BorderStyle = BorderStyle.FixedSingle
        };

        values.Columns.Add("Name", 190);
        values.Columns.Add("Type", 110);
        values.Columns.Add("Data", 300);

        var root = new TreeNode("Computer");
        root.Nodes.Add("HKEY_CLASSES_ROOT");

        var hkcu = new TreeNode("HKEY_CURRENT_USER");
        var hkcuSw = new TreeNode("Software");
        var hkcuMs = new TreeNode("Microsoft");
        var hkcuWin = new TreeNode("Windows");
        var hkcuCv = new TreeNode("CurrentVersion");
        var hkcuRun = new TreeNode("Run");
        hkcuCv.Nodes.Add(hkcuRun);
        hkcuCv.Nodes.Add("Explorer");
        hkcuWin.Nodes.Add(hkcuCv);
        hkcuMs.Nodes.Add(hkcuWin);
        hkcuSw.Nodes.Add(hkcuMs);
        hkcu.Nodes.Add(hkcuSw);

        var hklm = new TreeNode("HKEY_LOCAL_MACHINE");
        hklm.Nodes.Add("HARDWARE");
        hklm.Nodes.Add("SOFTWARE");
        hklm.Nodes.Add("SYSTEM");

        root.Nodes.Add(hkcu);
        root.Nodes.Add(hklm);
        root.Nodes.Add("HKEY_USERS");
        root.Nodes.Add("HKEY_CURRENT_CONFIG");

        tree.Nodes.Add(root);
        root.Expand();
        hkcu.Expand();
        hkcuSw.Expand();
        hkcuMs.Expand();
        hkcuWin.Expand();
        hkcuCv.Expand();

        string user = DeviceSeed.ExtractUser(device);

        void ShowValues(string path)
        {
            pathBar.Text = path;
            values.Items.Clear();
            values.Items.Add(new ListViewItem(["(Default)", "REG_SZ", "(value not set)"]));

            if (path.EndsWith(@"\Run", StringComparison.OrdinalIgnoreCase))
            {
                values.Items.Add(new ListViewItem(["OneDrive", "REG_SZ", $@"""C:\Users\{user}\AppData\Local\Microsoft\OneDrive\OneDrive.exe"" /background"]));
                values.Items.Add(new ListViewItem(["SecurityHealth", "REG_EXPAND_SZ", @"%windir%\system32\SecurityHealthSystray.exe"]));
            }
            else if (path.EndsWith(@"\Explorer", StringComparison.OrdinalIgnoreCase))
            {
                values.Items.Add(new ListViewItem(["Logon User Name", "REG_SZ", user]));
                values.Items.Add(new ListViewItem(["ShellState", "REG_BINARY", "24 00 00 00 3C 28 00 00"]));
            }
            else
            {
                values.Items.Add(new ListViewItem(["HostAddress", "REG_SZ", device.IP]));
                values.Items.Add(new ListViewItem(["ClientOS", "REG_SZ", device.OS]));
            }
        }

        tree.AfterSelect += (_, e) =>
        {
            if (e.Node is not null)
                ShowValues(e.Node.FullPath);
        };

        tree.SelectedNode = hkcuRun;
        ShowValues(hkcuRun.FullPath);

        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(values);

        Controls.Add(split);
        Controls.Add(pathBar);
    }
}

internal sealed class ActivityMonitorWindow : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private readonly Queue<int> cpuHistory = new();
    private readonly Queue<int> netHistory = new();
    private readonly Panel chartPanel = new();
    private readonly ListBox feed = new();
    private readonly Label statsLabel = new();
    private readonly Random rng = new();

    public ActivityMonitorWindow(Device device)
    {
        UI.Style(
            this,
            $"Activity Monitor — {device.IP} ({device.UserPC})",
            820,
            520);

        Icon = VisualAssets.ActivityIcon;

        for (int i = 0; i < 40; i++)
        {
            cpuHistory.Enqueue(rng.Next(8, 35));
            netHistory.Enqueue(rng.Next(5, 40));
        }

        statsLabel.Dock = DockStyle.Top;
        statsLabel.Height = 32;
        statsLabel.Padding = new Padding(10, 6, 10, 0);
        statsLabel.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        statsLabel.BackColor = SystemColors.Control;

        chartPanel.Dock = DockStyle.Top;
        chartPanel.Height = 210;
        chartPanel.BackColor = Color.White;
        typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(chartPanel, true);

        chartPanel.Paint += (_, e) => DrawCharts(e.Graphics, chartPanel.ClientRectangle);

        feed.Dock = DockStyle.Fill;
        feed.Font = new Font("Consolas", 9.5F);
        feed.BorderStyle = BorderStyle.FixedSingle;

        string[] activities =
        [
            "Window focus: File Explorer",
            "Window focus: Microsoft Edge",
            "Heartbeat acknowledged",
            "Clipboard state: idle",
            "Desktop session active",
            "Network socket healthy"
        ];

        void Step()
        {
            int cpu = rng.Next(6, 48);
            int net = rng.Next(4, 65);

            cpuHistory.Dequeue();
            cpuHistory.Enqueue(cpu);

            netHistory.Dequeue();
            netHistory.Enqueue(net);

            statsLabel.Text = $"Host: {device.IP}  |  CPU: {cpu}%  |  Network: {net} KB/s  |  Status: {device.UserStatus}";
            feed.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}  {activities[rng.Next(activities.Length)]}");
            if (feed.Items.Count > 50)
                feed.Items.RemoveAt(feed.Items.Count - 1);

            chartPanel.Invalidate();
        }

        Step();
        timer.Tick += (_, _) => Step();
        timer.Start();

        FormClosed += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
        };

        Controls.Add(feed);
        Controls.Add(chartPanel);
        Controls.Add(statsLabel);
    }

    private void DrawCharts(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);

        int halfW = (bounds.Width - 30) / 2;
        var leftRect = new Rectangle(10, 12, halfW, bounds.Height - 24);
        var rightRect = new Rectangle(leftRect.Right + 10, 12, halfW, bounds.Height - 24);

        DrawSingleChart(g, leftRect, "CPU Usage (%)", cpuHistory.ToArray(), Color.FromArgb(0, 120, 215));
        DrawSingleChart(g, rightRect, "Network I/O (KB/s)", netHistory.ToArray(), Color.FromArgb(22, 163, 74));
    }

    private static void DrawSingleChart(Graphics g, Rectangle rect, string title, int[] values, Color color)
    {
        using var border = new Pen(Color.FromArgb(200, 200, 200));
        using var gridPen = new Pen(Color.FromArgb(238, 238, 238));
        using var linePen = new Pen(color, 2f);
        using var fillBrush = new SolidBrush(Color.FromArgb(35, color));
        using var titleFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);

        g.DrawRectangle(border, rect);
        g.DrawString(title, titleFont, Brushes.Black, rect.X + 6, rect.Y + 4);

        var plot = new Rectangle(rect.X + 6, rect.Y + 24, rect.Width - 12, rect.Height - 30);
        for (int i = 1; i <= 3; i++)
        {
            int y = plot.Y + (plot.Height * i / 4);
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
        }

        if (values.Length < 2)
            return;

        var pts = new PointF[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            float x = plot.Left + (plot.Width * i / (float)(values.Length - 1));
            float y = plot.Bottom - (plot.Height * Math.Clamp(values[i], 0, 100) / 100f);
            pts[i] = new PointF(x, y);
        }

        var poly = new PointF[pts.Length + 2];
        poly[0] = new PointF(plot.Left, plot.Bottom);
        Array.Copy(pts, 0, poly, 1, pts.Length);
        poly[^1] = new PointF(plot.Right, plot.Bottom);

        g.FillPolygon(fillBrush, poly);
        g.DrawLines(linePen, pts);
    }
}

internal sealed class SupportPreviewWindow : Form
{
    public SupportPreviewWindow(Device device)
    {
        UI.Style(
            this,
            $"Support Preview — {device.IP}",
            520,
            340);

        Icon = VisualAssets.SupportIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        var box = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.White,
            Font = new Font("Segoe UI", 9.5F),
            BorderStyle = BorderStyle.None,
            Text =
                $"Remote Support Session Overview{Environment.NewLine}" +
                $"----------------------------------------{Environment.NewLine}" +
                $"IP Address:        {device.IP}{Environment.NewLine}" +
                $"User@PC:           {device.UserPC}{Environment.NewLine}" +
                $"Operating System:  {device.OS}{Environment.NewLine}" +
                $"Country:           {device.Country}{Environment.NewLine}" +
                $"Account Type:      {device.AccountType}{Environment.NewLine}" +
                $"Client Status:     {device.Status} ({device.UserStatus}){Environment.NewLine}{Environment.NewLine}" +
                $"Support Channel:   Ready"
        };

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16), BackColor = Color.White };
        panel.Controls.Add(box);

        var close = new Button
        {
            Text = "Close",
            Dock = DockStyle.Bottom,
            Height = 32,
            DialogResult = DialogResult.OK
        };

        Controls.Add(panel);
        Controls.Add(close);
        AcceptButton = close;
        CancelButton = close;
    }
}

internal sealed class LoginWindow : Form
{
    public LoginWindow()
    {
        UI.Style(
            this,
            "Manage — Administrator login",
            385,
            230);

        FormBorderStyle =
            FormBorderStyle.FixedDialog;

        MaximizeBox = MinimizeBox = false;

        StartPosition =
            FormStartPosition.CenterParent;

        var user = new TextBox
        {
            Width = 220
        };

        var pass = new TextBox
        {
            Width = 220,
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
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 4
        };

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 90));

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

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
            ForeColor = Color.DimGray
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
            1150,
            480);

        StartPosition =
            FormStartPosition.CenterParent;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };

        var add = new Button
        {
            Text = "Add device",
            AutoSize = true
        };

        var gli = new Button
        {
            Text = "gli",
            AutoSize = true
        };

        var close = new Button
        {
            Text = "Close",
            AutoSize = true
        };

        buttons.Controls.AddRange(
            [add, edit, remove, gli, close]);

        Controls.Add(grid);
        Controls.Add(buttons);

        add.Click += (_, _) => Edit(null);
        gli.Click += (_, _) => EditGli();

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
                ? "Client data added"
                : "Client data edited");
    }

    private void Remove()
    {
        if (UI.Selected(grid) is not Device selected)
            return;

        if (MessageBox.Show(
                this,
                "Remove this client record?",
                "Confirm removal",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question)
            != DialogResult.Yes)
            return;

        var updated = new List<Device>(records);

        updated.Remove(selected);

        Commit(updated, "Client data removed");
    }

    private void EditGli()
    {
        try
        {
            using var dialog = new GliEditor(Store.LoadGli());
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            Store.SaveGli(dialog.ContentText);
            log("GLI text updated");
        }
        catch (Exception ex)
        {
            UI.Error(this, ex);
        }
    }
}

internal sealed class GliEditor : Form
{
    private readonly TextBox input = new();

    public string ContentText => input.Text;

    public GliEditor(string initialText)
    {
        UI.Style(
            this,
            "gli — Command output",
            620,
            400);

        StartPosition = FormStartPosition.CenterParent;

        input.Dock = DockStyle.Fill;
        input.Multiline = true;
        input.AcceptsReturn = true;
        input.AcceptsTab = true;
        input.WordWrap = true;
        input.ScrollBars = ScrollBars.Vertical;
        input.Font = new Font("Consolas", 10F);
        input.Text = initialText;

        var contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12)
        };
        contentPanel.Controls.Add(input);

        var save = new Button
        {
            Text = "Save",
            AutoSize = true,
            DialogResult = DialogResult.OK
        };

        var cancel = new Button
        {
            Text = "Cancel",
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 8, 12, 8),
            BackColor = SystemColors.Control
        };

        bar.Controls.AddRange([cancel, save]);

        Controls.Add(contentPanel);
        Controls.Add(bar);

        CancelButton = cancel;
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
            530,
            530);

        StartPosition =
            FormStartPosition.CenterParent;

        FormBorderStyle =
            FormBorderStyle.FixedDialog;

        MaximizeBox = MinimizeBox = false;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 12,
            Padding = new Padding(16)
        };

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 135));

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < 9; i++)
        {
            table.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 34));
        }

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

        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        var glitchToggle = new ToggleSwitch
        {
            Checked = current?.Glitch ?? false,
            Anchor = AnchorStyles.Left
        };

        table.Controls.Add(
            new Label
            {
                Text = "Glitch:",
                Anchor = AnchorStyles.Left,
                AutoSize = true
            },
            0,
            9);

        table.Controls.Add(glitchToggle, 1, 9);

        var note = new Label
        {
            Text = "Country accepts a name or ISO code.",
            ForeColor = Color.DimGray,
            AutoSize = true
        };

        table.Controls.Add(note, 0, 10);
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

        table.Controls.Add(buttons, 1, 11);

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
                AccountType = v[8],
                Glitch = glitchToggle.Checked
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
            Height = 28,

            TextAlign =
                ContentAlignment.MiddleLeft,

            Padding = new Padding(8, 0, 0, 0),

            ForeColor = Color.DarkGreen
        };

    private readonly string[] modules =
    [
        "READ_CLIENT_DATA",
        "VALIDATE_ADDRESS",
        "FORMAT_RECORD",
        "HASH_CLIENT",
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
            "View insights — live clients",
            1040,
            720);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(5),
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
        table.Columns.Add("id", "Client ID");
        table.Columns.Add("value", "Client value");

        layout.Controls.Add(code, 0, 0);

        layout.SetRowSpan(code, 2);

        layout.Controls.Add(table, 1, 0);

        layout.Controls.Add(hex, 1, 1);

        var group = new GroupBox
        {
            Text =
                "Live clients & client connections",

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
            "LIVE CLIENTS — " +
            "client connections & client data | " +
            $"{DateTime.Now:HH:mm:ss} | " +
            $"Live clients: {count()}";

        var text = new StringBuilder(
            "// LIVE CLIENT DIAGNOSTICS\n\n" +
            "void register_client_diagnostics()\n" +
            "{\n" +
            "    // Active client modules\n");

        table.Rows.Clear();

        for (int i = 0; i < modules.Length; i++)
        {
            int value = random.Next(0, 65536);

            text.AppendLine(
                $"    register_client({modules[i]}, 0x{value:X4});");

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
            "// Live clients & client connections.\n" +
            "// Client data stream active.");

        code.Text = text.ToString();

        var bytes = new StringBuilder(
            "CLIENT DATA BUFFER\n\n");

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
