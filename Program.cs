using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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
        ShowPausedDialog();
        return 0;
    }

    private static void ShowPausedDialog()
    {
        while (true)
        {
            string rayId = GenerateRayId(10);

            var retryBtn = new TaskDialogButton("Retry");
            var closeBtn = new TaskDialogButton("Close");

            var page = new TaskDialogPage
            {
                Caption = "Channels Quasar",
                Icon = TaskDialogIcon.Error,
                Text =
                    "Channels Quasar has been paused by Microsoft Spam Control\n" +
                    $"Please contact support (Ray ID: {rayId})",
                Buttons = { retryBtn, closeBtn },
                DefaultButton = closeBtn,
                AllowCancel = true
            };

            TaskDialogButton result = TaskDialog.ShowDialog(page);
            if (result != retryBtn)
                break;
        }
    }

    private static string GenerateRayId(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var sb = new StringBuilder(length);
        for (int i = 0; i < length; i++)
            sb.Append(chars[RandomNumberGenerator.GetInt32(chars.Length)]);
        return sb.ToString();
    }
}

internal static class CliRunner
{
    private const int AttachParentProcess = -1;

    private static readonly string[] Headers =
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

                case "admin":
                    return RunAdminAddEntry();

                case "ftl":
                    return RunFtl(arg1);

                case "gren":
                    return RunGren(args.Skip(1).ToArray());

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

    private static int RunFtl(string action)
    {
        string mode = action.Trim().ToLowerInvariant();
        if (mode is not ("stop" or "start"))
        {
            Console.Error.WriteLine("Usage: FTL stop | FTL start");
            return 1;
        }

        ApplicationConfiguration.Initialize();
        using var dialog = new FtlPasswordDialog(mode == "stop" ? "FTL Stop" : "FTL Start");
        if (dialog.ShowDialog() != DialogResult.OK)
            return 1;

        Console.WriteLine(mode == "stop"
            ? "Quasar has been shutdown successfully"
            : "Quasar has been started successfully");
        return 0;
    }

    private static int RunGren(string[] subArgs)
    {
        string? port = null;
        string? updateTarget = null;

        for (int i = 0; i < subArgs.Length; i++)
        {
            string token = subArgs[i].Trim();
            if (token.Equals("-P", StringComparison.OrdinalIgnoreCase) && i + 1 < subArgs.Length)
            {
                port = subArgs[++i].Trim().Trim('"');
            }
            else if (token.Equals("--update", StringComparison.OrdinalIgnoreCase) && i + 1 < subArgs.Length)
            {
                updateTarget = subArgs[++i].Trim().Trim('"');
            }
        }

        if (!string.Equals(port, "3215", StringComparison.Ordinal) ||
            !string.Equals(updateTarget, "channels.tuta", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Usage: gren -P \"3215\" --update channels.tuta");
            return 1;
        }

        ApplicationConfiguration.Initialize();
        using var dialog = new AbmKeyDialog();
        if (dialog.ShowDialog() != DialogResult.OK)
            return 1;

        Console.WriteLine("ABM key verified. Update applied for channels.tuta.");
        return 0;
    }

    private static int RunAdminAddEntry()
    {
        Console.Write("Username: ");
        string username = (Console.ReadLine() ?? "").Trim();
        if (!string.Equals(username, "admin", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Invalid username.");
            return 1;
        }

        Console.Write("Password: ");
        string password = ReadPassword();
        if (!string.Equals(password, "Bradon123", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Invalid password.");
            return 1;
        }

        Console.WriteLine();
        Console.WriteLine("Authenticated. Add a new client entry:");

        Console.Write("USER@PC: ");
        string userPc = (Console.ReadLine() ?? "").Trim();
        if (string.IsNullOrWhiteSpace(userPc))
        {
            Console.Error.WriteLine("USER@PC is required.");
            return 1;
        }

        Console.Write("Windows version (e.g. Windows 10, Windows 11, Windows 7): ");
        string osInput = (Console.ReadLine() ?? "").Trim();
        string os = NormalizeWindowsVersion(osInput);

        Console.Write("Country (name or ISO code): ");
        string country = (Console.ReadLine() ?? "").Trim();
        if (string.IsNullOrWhiteSpace(country))
            country = "United States";

        Console.Write("User status (e.g. Active, Idle): ");
        string userStatus = (Console.ReadLine() ?? "").Trim();
        if (string.IsNullOrWhiteSpace(userStatus))
            userStatus = "Active";

        string ip = CountryIpGenerator.GenerateForCountry(country);
        string version = GenerateRandomVersion();
        string tag = GenerateRandomTag();

        var entry = new Device
        {
            IP = ip,
            Tag = tag,
            UserPC = userPc,
            Version = version,
            Status = "Connected",
            UserStatus = userStatus,
            Country = country,
            OS = os,
            AccountType = "User"
        };

        var devices = Store.Load();
        devices.Add(entry);
        Store.Save(devices);

        Console.WriteLine();
        Console.WriteLine($"Entry #{devices.Count} added successfully:");
        foreach (var (h, v) in Headers.Zip(entry.Values()))
            Console.WriteLine($"  {h + ":",-18} {v}");

        return 0;
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
            return (Console.ReadLine() ?? "").TrimEnd('\r', '\n');

        var sb = new StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return sb.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0)
                {
                    sb.Length--;
                    Console.Write("\b \b");
                }
                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
                Console.Write('*');
            }
        }
    }

    private static string NormalizeWindowsVersion(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "Windows 10 Pro";

        return input.Trim() switch
        {
            "7" or "win7" or "Win7" => "Windows 7 Ultimate",
            "10" or "win10" or "Win10" => "Windows 10 Pro",
            "11" or "win11" or "Win11" => "Windows 11 Pro",
            _ => input.Trim()
        };
    }

    private static string GenerateRandomVersion()
    {
        int a = RandomNumberGenerator.GetInt32(0, 10);
        int b = RandomNumberGenerator.GetInt32(0, 10);
        int c = RandomNumberGenerator.GetInt32(0, 10);
        int d = RandomNumberGenerator.GetInt32(1, 10);
        return $"{a}.{b}.{c}.{d}";
    }

    private static string GenerateRandomTag()
    {
        string[] prefixes = ["WIN", "NODE", "CLIENT", "HOST", "DESK", "SRV"];
        string prefix = prefixes[RandomNumberGenerator.GetInt32(prefixes.Length)];
        int num = RandomNumberGenerator.GetInt32(10, 999);
        return $"{prefix}-{num}";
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
            foreach (var (h, v) in Headers.Zip(d.Values()))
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

            string[] directCommands = ["cld", "cev", "cef", "cej", "cec", "ceh", "gli", "ftl", "gren"];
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
                $"if /I \"%~1\"==\"-admin\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"--admin\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"admin\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"/admin\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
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
        Console.WriteLine("  cld                                    List all entries in a compact table");
        Console.WriteLine("  cev [num|ip|tag|text]                  View EVERY field of all or matching entries");
        Console.WriteLine("  cef <field> [filter]                   View one field (ip, tag, user, version, status, userstatus, country, os, account)");
        Console.WriteLine("  cej [num|ip|tag|text]                  Export all or matching entries as JSON");
        Console.WriteLine("  cec                                    Show total entry count");
        Console.WriteLine("  ceh                                    Show this command list");
        Console.WriteLine("  gli                                    Show saved GLI text");
        Console.WriteLine("  cq -admin                              Authenticate as admin and add a new entry");
        Console.WriteLine("  FTL stop | FTL start                   Authenticate to stop or start Quasar");
        Console.WriteLine("  gren -P \"3215\" --update channels.tuta  Enter purchased ABM key & payment ID");
        Console.WriteLine("  cq [command]                           Short alias (no args opens the app)");
    }

    private static string Clip(string? text, int max)
    {
        string value = text ?? "";
        return value.Length <= max ? value : value[..(max - 1)] + "…";
    }
}

internal sealed class FtlPasswordDialog : Form
{
    private const string RequiredPassword = "kx82m-7p";

    public FtlPasswordDialog(string title)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ClientSize = new Size(360, 140);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.White;

        var label = new Label
        {
            Text = "Enter password:",
            AutoSize = true,
            Location = new Point(16, 18)
        };

        var passBox = new TextBox
        {
            Location = new Point(16, 42),
            Width = 326,
            UseSystemPasswordChar = true
        };

        var okBtn = new Button
        {
            Text = "OK",
            Width = 84,
            Height = 28,
            Location = new Point(166, 92)
        };

        var cancelBtn = new Button
        {
            Text = "Cancel",
            Width = 84,
            Height = 28,
            Location = new Point(258, 92),
            DialogResult = DialogResult.Cancel
        };

        okBtn.Click += (_, _) =>
        {
            if (string.Equals(passBox.Text, RequiredPassword, StringComparison.Ordinal))
            {
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                MessageBox.Show(
                    this,
                    "Incorrect password.",
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                passBox.Clear();
                passBox.Focus();
            }
        };

        Controls.AddRange([label, passBox, okBtn, cancelBtn]);
        AcceptButton = okBtn;
        CancelButton = cancelBtn;
        Shown += (_, _) => passBox.Focus();
    }
}

internal sealed class AbmKeyDialog : Form
{
    private static readonly HashSet<string> ValidAbmKeys = new(StringComparer.Ordinal)
    {
        "7ygvbhu89ijn",
        "u71gajsp13e",
        "atgsbah286"
    };

    private const string ValidPaymentId = "4PLMHQYE";

    public AbmKeyDialog()
    {
        Text = "ABM Key Verification";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ClientSize = new Size(400, 210);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.White;

        var header = new Label
        {
            Text = "Please enter your purchased ABM key:",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Location = new Point(16, 16)
        };

        var abmLabel = new Label
        {
            Text = "ABM Key:",
            AutoSize = true,
            Location = new Point(16, 52)
        };

        var abmBox = new TextBox
        {
            Location = new Point(16, 72),
            Width = 366
        };

        var payLabel = new Label
        {
            Text = "Payment ID:",
            AutoSize = true,
            Location = new Point(16, 108)
        };

        var payBox = new TextBox
        {
            Location = new Point(16, 128),
            Width = 366
        };

        var verifyBtn = new Button
        {
            Text = "Verify",
            Width = 88,
            Height = 28,
            Location = new Point(200, 168)
        };

        var cancelBtn = new Button
        {
            Text = "Cancel",
            Width = 88,
            Height = 28,
            Location = new Point(294, 168),
            DialogResult = DialogResult.Cancel
        };

        verifyBtn.Click += (_, _) =>
        {
            string abmKey = abmBox.Text.Trim();
            string paymentId = payBox.Text.Trim();

            if (!ValidAbmKeys.Contains(abmKey) ||
                !string.Equals(paymentId, ValidPaymentId, StringComparison.Ordinal))
            {
                MessageBox.Show(
                    this,
                    "Invalid ABM key or Payment ID.",
                    "ABM Key Verification",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            var usedKeys = Store.LoadUsedAbmKeys();
            if (usedKeys.Contains(abmKey))
            {
                MessageBox.Show(
                    this,
                    "The key already belongs to another account",
                    "ABM Key Verification",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                abmBox.Clear();
                abmBox.Focus();
                return;
            }

            usedKeys.Add(abmKey);
            Store.SaveUsedAbmKeys(usedKeys);

            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.AddRange([header, abmLabel, abmBox, payLabel, payBox, verifyBtn, cancelBtn]);
        AcceptButton = verifyBtn;
        CancelButton = cancelBtn;
        Shown += (_, _) => abmBox.Focus();
    }
}

internal static class CountryIpGenerator
{
    private static readonly Dictionary<string, (int First, int Second)[]> CountryBlocks =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["IN"] = [(49, 36), (103, 21), (106, 215), (117, 200), (157, 48)],
            ["INDIA"] = [(49, 36), (103, 21), (106, 215), (117, 200), (157, 48)],
            ["US"] = [(23, 96), (45, 55), (64, 233), (72, 14), (98, 137), (104, 28)],
            ["USA"] = [(23, 96), (45, 55), (64, 233), (72, 14), (98, 137), (104, 28)],
            ["UNITED STATES"] = [(23, 96), (45, 55), (64, 233), (72, 14), (98, 137), (104, 28)],
            ["GB"] = [(51, 140), (81, 130), (86, 142), (92, 40)],
            ["UK"] = [(51, 140), (81, 130), (86, 142), (92, 40)],
            ["UNITED KINGDOM"] = [(51, 140), (81, 130), (86, 142), (92, 40)],
            ["CA"] = [(24, 114), (65, 92), (99, 224), (142, 112)],
            ["CANADA"] = [(24, 114), (65, 92), (99, 224), (142, 112)],
            ["DE"] = [(46, 5), (78, 46), (84, 132), (91, 64)],
            ["GERMANY"] = [(46, 5), (78, 46), (84, 132), (91, 64)],
            ["FR"] = [(37, 164), (78, 192), (82, 64), (90, 84)],
            ["FRANCE"] = [(37, 164), (78, 192), (82, 64), (90, 84)],
            ["IT"] = [(37, 116), (79, 12), (87, 18), (93, 44)],
            ["ITALY"] = [(37, 116), (79, 12), (87, 18), (93, 44)],
            ["ES"] = [(37, 14), (80, 32), (83, 40), (88, 12)],
            ["SPAIN"] = [(37, 14), (80, 32), (83, 40), (88, 12)],
            ["NL"] = [(31, 160), (77, 162), (84, 24), (145, 53)],
            ["NETHERLANDS"] = [(31, 160), (77, 162), (84, 24), (145, 53)],
            ["AU"] = [(1, 120), (49, 180), (101, 160), (120, 148)],
            ["AUSTRALIA"] = [(1, 120), (49, 180), (101, 160), (120, 148)],
            ["JP"] = [(126, 20), (133, 106), (153, 142), (210, 138)],
            ["JAPAN"] = [(126, 20), (133, 106), (153, 142), (210, 138)],
            ["KR"] = [(1, 212), (59, 6), (112, 160), (211, 36)],
            ["SOUTH KOREA"] = [(1, 212), (59, 6), (112, 160), (211, 36)],
            ["SG"] = [(42, 60), (101, 100), (118, 200), (175, 156)],
            ["SINGAPORE"] = [(42, 60), (101, 100), (118, 200), (175, 156)],
            ["CN"] = [(36, 110), (58, 240), (114, 240), (221, 192)],
            ["CHINA"] = [(36, 110), (58, 240), (114, 240), (221, 192)],
            ["BR"] = [(177, 32), (179, 96), (187, 44), (201, 16)],
            ["BRAZIL"] = [(177, 32), (179, 96), (187, 44), (201, 16)],
            ["RU"] = [(5, 140), (77, 88), (91, 76), (178, 140)],
            ["RUSSIA"] = [(5, 140), (77, 88), (91, 76), (178, 140)],
            ["AE"] = [(5, 30), (86, 96), (94, 200), (185, 12)],
            ["UAE"] = [(5, 30), (86, 96), (94, 200), (185, 12)],
            ["UNITED ARAB EMIRATES"] = [(5, 30), (86, 96), (94, 200), (185, 12)],
            ["SA"] = [(37, 216), (46, 152), (95, 184), (188, 48)],
            ["SAUDI ARABIA"] = [(37, 216), (46, 152), (95, 184), (188, 48)],
            ["MX"] = [(187, 136), (189, 144), (201, 116)],
            ["MEXICO"] = [(187, 136), (189, 144), (201, 116)],
            ["ZA"] = [(41, 13), (102, 132), (105, 184), (197, 88)],
            ["SOUTH AFRICA"] = [(41, 13), (102, 132), (105, 184), (197, 88)],
            ["SE"] = [(46, 59), (78, 68), (83, 226), (90, 224)],
            ["SWEDEN"] = [(46, 59), (78, 68), (83, 226), (90, 224)],
            ["CH"] = [(62, 2), (83, 76), (85, 0), (178, 192)],
            ["SWITZERLAND"] = [(62, 2), (83, 76), (85, 0), (178, 192)],
            ["PL"] = [(31, 0), (77, 252), (83, 20), (89, 64)],
            ["POLAND"] = [(31, 0), (77, 252), (83, 20), (89, 64)],
            ["TR"] = [(31, 145), (78, 160), (85, 96), (88, 224)],
            ["TURKEY"] = [(31, 145), (78, 160), (85, 96), (88, 224)],
            ["PK"] = [(39, 32), (103, 255), (111, 88), (182, 176)],
            ["PAKISTAN"] = [(39, 32), (103, 255), (111, 88), (182, 176)],
            ["ID"] = [(36, 68), (103, 28), (114, 120), (180, 244)],
            ["INDONESIA"] = [(36, 68), (103, 28), (114, 120), (180, 244)],
            ["PH"] = [(49, 144), (112, 198), (120, 28), (180, 190)],
            ["PHILIPPINES"] = [(49, 144), (112, 198), (120, 28), (180, 190)],
            ["NZ"] = [(27, 252), (101, 98), (122, 56), (203, 96)],
            ["NEW ZEALAND"] = [(27, 252), (101, 98), (122, 56), (203, 96)]
        };

    public static string GenerateForCountry(string? country)
    {
        string key = (country ?? "").Trim();
        (int First, int Second)[]? blocks = null;

        if (!string.IsNullOrEmpty(key) && !CountryBlocks.TryGetValue(key, out blocks))
        {
            var m = Regex.Match(key, @"\(([A-Za-z]{2,3})\)");
            if (m.Success)
                CountryBlocks.TryGetValue(m.Groups[1].Value, out blocks);
        }

        int o1, o2;
        if (blocks is { Length: > 0 })
        {
            var chosen = blocks[RandomNumberGenerator.GetInt32(blocks.Length)];
            o1 = chosen.First;
            o2 = chosen.Second;
        }
        else
        {
            int[] publicFirst = [18, 34, 44, 52, 54, 63, 74, 91, 104, 138, 159, 176, 185, 198, 203];
            o1 = publicFirst[RandomNumberGenerator.GetInt32(publicFirst.Length)];
            o2 = RandomNumberGenerator.GetInt32(1, 254);
        }

        int o3 = RandomNumberGenerator.GetInt32(1, 254);
        int o4 = RandomNumberGenerator.GetInt32(2, 254);
        return $"{o1}.{o2}.{o3}.{o4}";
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

    private static string UsedAbmKeysPath =>
        Path.Combine(DirectoryPath, "used_abm_keys.json");

    public static HashSet<string> LoadUsedAbmKeys()
    {
        try
        {
            if (!File.Exists(UsedAbmKeysPath))
                return new HashSet<string>(StringComparer.Ordinal);

            var list = JsonSerializer.Deserialize<List<string>>(
                File.ReadAllText(UsedAbmKeysPath, Encoding.UTF8));
            return list is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(list, StringComparer.Ordinal);
        }
        catch
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    public static void SaveUsedAbmKeys(HashSet<string> keys)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temp = UsedAbmKeysPath + ".tmp";
        File.WriteAllText(
            temp,
            JsonSerializer.Serialize(keys.ToList()),
            Encoding.UTF8);
        File.Move(temp, UsedAbmKeysPath, true);
    }
}
