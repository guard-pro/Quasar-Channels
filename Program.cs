using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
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
    private const int StdInputHandle = -10;
    private const int StdOutputHandle = -11;
    private const int StdErrorHandle = -12;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileTypeDisk = 0x0001;
    private const uint FileTypePipe = 0x0003;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(IntPtr hFile);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    private static bool TryAttachParentConsole()
    {
        IntPtr existingOut = GetStdHandle(StdOutputHandle);
        if (existingOut != IntPtr.Zero && existingOut != new IntPtr(-1))
        {
            uint fileType = GetFileType(existingOut);
            if (fileType == FileTypeDisk || fileType == FileTypePipe)
                return false;
        }

        if (!AttachConsole(AttachParentProcess))
            return false;

        IntPtr hOut = CreateFileW("CONOUT$", GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (hOut != IntPtr.Zero && hOut != new IntPtr(-1))
        {
            SetStdHandle(StdOutputHandle, hOut);
            SetStdHandle(StdErrorHandle, hOut);
        }

        IntPtr hIn = CreateFileW("CONIN$", GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (hIn != IntPtr.Zero && hIn != new IntPtr(-1))
        {
            SetStdHandle(StdInputHandle, hIn);
        }

        try
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
            Console.SetIn(new StreamReader(Console.OpenStandardInput()));
        }
        catch
        {
        }

        return true;
    }

    public static int Run(string[] args)
    {
        bool attached = TryAttachParentConsole();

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
                    return RunAdminInfo();

                case "admin-505":
                    return RunAdmin505AddEntry();

                case "ftl":
                    return RunFtl(arg1);

                case "gren":
                    return RunGren(args.Skip(1).ToArray());

                default:
                    Console.Error.WriteLine($"Unknown command: {args[0]}");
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

    private static int RunAdminInfo()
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
        if (!string.Equals(password, "12345678", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Invalid password.");
            return 1;
        }

        string apiHash24 = Convert
            .ToHexString(SHA256.HashData(RandomNumberGenerator.GetBytes(32)))
            .ToLowerInvariant()[..24];

        Console.WriteLine();
        Console.WriteLine($"Channels Tuta API (Professional): {apiHash24}");
        Console.WriteLine("Port: Self");
        Console.WriteLine("Quasar is currently listening to the Host, Manage from the Host Server settings 87163g21@162.35.101.200");
        return 0;
    }

    private static int RunAdmin505AddEntry()
    {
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
        foreach (var (h, v) in UI.Headers.Zip(entry.Values()))
            Console.WriteLine($"  {h + ":",-18} {v}");

        return 0;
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

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
            return (Console.ReadLine() ?? "").TrimEnd('\r', '\n');

        var sb = new StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key;
            try
            {
                key = Console.ReadKey(intercept: true);
            }
            catch
            {
                return (Console.ReadLine() ?? "").TrimEnd('\r', '\n');
            }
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

            string[] directCommands = ["cld", "cev", "cef", "cej", "cec", "gli", "ftl", "gren"];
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
                $"if /I \"%~1\"==\"--admin-505\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"-admin-505\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"admin-505\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
                $"if /I \"%~1\"==\"/admin-505\" (start \"\" /b /wait \"{exePath}\" %* & exit /b %ERRORLEVEL%)",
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

    private static string Clip(string? text, int max)
    {
        string value = text ?? "";
        return value.Length <= max ? value : (max > 3 ? value[..(max - 3)] + "..." : value[..max]);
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
    public bool Glitch { get; set; } = false;
    public bool SelfDesktop { get; set; } = false;
    public bool FullSelf { get; set; } = false;
    public bool ShowLoginScreen { get; set; } = false;
    public bool AutoCloseLogin { get; set; } = false;
    public string LoginWindowsVersion { get; set; } = "Windows 10";
    public string LoginDisplayName { get; set; } = "";
    public string LoginPassword { get; set; } = "Bradon123";
    public string LoginWallpaperPath { get; set; } = "";
    public bool ShowDesktop { get; set; } = false;
    public bool CloseDesktopAfter20s { get; set; } = false;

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

    public static string WallpapersDirectory =>
        Path.Combine(DirectoryPath, "wallpapers");

    public static string SaveWallpaperCopy(string sourcePath)
    {
        Directory.CreateDirectory(WallpapersDirectory);
        string ext = Path.GetExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(ext))
            ext = ".png";
        string dest = Path.Combine(
            WallpapersDirectory,
            Guid.NewGuid().ToString("N") + ext.ToLowerInvariant());
        File.Copy(sourcePath, dest, true);
        return dest;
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
        list.Images.Add("pptx", DrawDocIcon(Color.FromArgb(217, 70, 23), "PPT"));
        list.Images.Add("csv", DrawDocIcon(Color.FromArgb(16, 185, 129), "CSV"));
        list.Images.Add("zip", DrawDocIcon(Color.FromArgb(202, 138, 4), "ZIP"));
        list.Images.Add("json", DrawDocIcon(Color.FromArgb(8, 145, 178), "JSN"));
        list.Images.Add("xml", DrawDocIcon(Color.FromArgb(13, 148, 136), "XML"));
        list.Images.Add("log", DrawDocIcon(Color.FromArgb(71, 85, 105), "LOG"));
        list.Images.Add("md", DrawDocIcon(Color.FromArgb(51, 65, 85), "MD"));
        list.Images.Add("mp4", DrawDocIcon(Color.FromArgb(79, 70, 229), "MP4"));
        list.Images.Add("mp3", DrawDocIcon(Color.FromArgb(219, 39, 119), "MP3"));
        list.Images.Add("png", DrawImageSymbolIcon(Color.FromArgb(124, 58, 237)));
        list.Images.Add("jpg", DrawImageSymbolIcon(Color.FromArgb(234, 88, 12)));

        return list;
    }

    public static string FileIconKeyForExtension(string ext)
    {
        string clean = (ext ?? "").TrimStart('.').ToLowerInvariant();
        return clean switch
        {
            "pdf" => "pdf",
            "doc" or "docx" or "rtf" => "docx",
            "xls" or "xlsx" => "xlsx",
            "ppt" or "pptx" => "pptx",
            "csv" => "csv",
            "zip" or "rar" or "7z" or "tar" or "gz" => "zip",
            "json" => "json",
            "xml" or "html" or "htm" => "xml",
            "log" or "ini" or "cfg" => "log",
            "md" => "md",
            "mp4" or "mkv" or "mov" or "avi" => "mp4",
            "mp3" or "wav" or "flac" or "m4a" => "mp3",
            "png" or "bmp" or "webp" or "svg" or "ico" => "png",
            "jpg" or "jpeg" or "gif" => "jpg",
            _ => "txt"
        };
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

    private static Bitmap DrawImageSymbolIcon(Color frameAccent)
    {
        var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bg = new SolidBrush(Color.FromArgb(245, 243, 255));
        using var border = new Pen(frameAccent, 1.2f);
        using var mountain = new SolidBrush(frameAccent);
        using var sun = new SolidBrush(Color.FromArgb(245, 158, 11));

        g.FillRectangle(bg, 1, 2, 14, 12);
        g.DrawRectangle(border, 1, 2, 13, 11);
        g.FillEllipse(sun, 4, 4, 3, 3);
        g.FillPolygon(mountain, new Point[]
        {
            new(2, 12),
            new(6, 7),
            new(9, 10),
            new(11, 8),
            new(14, 12)
        });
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

internal static class WallpaperStudio
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, int> AssignedTheme = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Queue<int>> ShuffledPools = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> AssignedOnlineUrl = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> ShuffledOnlineUrls = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private static readonly string[] FallbackScenicUrls =
    [
        "https://picsum.photos/id/10/1600/900.jpg",
        "https://picsum.photos/id/11/1600/900.jpg",
        "https://picsum.photos/id/13/1600/900.jpg",
        "https://picsum.photos/id/14/1600/900.jpg",
        "https://picsum.photos/id/15/1600/900.jpg",
        "https://picsum.photos/id/16/1600/900.jpg",
        "https://picsum.photos/id/17/1600/900.jpg",
        "https://picsum.photos/id/28/1600/900.jpg",
        "https://picsum.photos/id/29/1600/900.jpg",
        "https://picsum.photos/id/54/1600/900.jpg"
    ];

    private static List<string>? cachedBingUrls;

    static WallpaperStudio()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    private static int ThemeCountFor(string version) => version switch
    {
        "Windows 7" => 3,
        "Windows 11" => 4,
        _ => 4
    };

    private static int NextShuffledTheme(string version)
    {
        int count = ThemeCountFor(version);
        if (!ShuffledPools.TryGetValue(version, out var queue) || queue.Count == 0)
        {
            var list = Enumerable.Range(0, count).ToList();
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Shared.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            queue = new Queue<int>(list);
            ShuffledPools[version] = queue;
        }
        return queue.Dequeue();
    }

    private static string OnlineCacheDir =>
        Path.Combine(Store.WallpapersDirectory, "online");

    private static string CachePathForUrl(string url)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant()[..16];
        return Path.Combine(OnlineCacheDir, hash + ".jpg");
    }

    private static async Task<List<string>> DiscoverOnlineWallpaperUrlsAsync()
    {
        if (cachedBingUrls is { Count: > 0 })
            return cachedBingUrls;

        var urls = new List<string>();
        try
        {
            string json = await Http.GetStringAsync(
                "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=8&mkt=en-US");
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("images", out var images))
            {
                foreach (var img in images.EnumerateArray())
                {
                    if (img.TryGetProperty("urlbase", out var ub))
                    {
                        string? basePart = ub.GetString();
                        if (!string.IsNullOrWhiteSpace(basePart))
                            urls.Add("https://www.bing.com" + basePart + "_1920x1080.jpg");
                    }
                }
            }
        }
        catch
        {
            // Fall through to scenic fallback URLs
        }

        urls.AddRange(FallbackScenicUrls);
        cachedBingUrls = urls;
        return urls;
    }

    private static string AssignShuffledUrlForDevice(string deviceKey, List<string> pool)
    {
        lock (Sync)
        {
            if (AssignedOnlineUrl.TryGetValue(deviceKey, out string? existing))
                return existing;

            if (ShuffledOnlineUrls.Count == 0)
            {
                var shuffled = new List<string>(pool);
                for (int i = shuffled.Count - 1; i > 0; i--)
                {
                    int j = Random.Shared.Next(i + 1);
                    (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
                }
                foreach (var u in shuffled)
                    ShuffledOnlineUrls.Enqueue(u);
            }

            string picked = ShuffledOnlineUrls.Dequeue();
            AssignedOnlineUrl[deviceKey] = picked;
            return picked;
        }
    }

    public static async Task<string?> EnsureOnlineWallpaperFileAsync(Device device)
    {
        if (!string.IsNullOrWhiteSpace(device.LoginWallpaperPath) &&
            File.Exists(device.LoginWallpaperPath))
            return device.LoginWallpaperPath;

        try
        {
            string version = NormalizeVersion(device.LoginWindowsVersion);
            string deviceKey = $"{device.IP}|{device.UserPC}|{device.Tag}|{version}";
            var pool = await DiscoverOnlineWallpaperUrlsAsync();
            string primaryUrl = AssignShuffledUrlForDevice(deviceKey, pool);

            Directory.CreateDirectory(OnlineCacheDir);
            string cachePath = CachePathForUrl(primaryUrl);
            if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 4096)
                return cachePath;

            byte[] data = await Http.GetByteArrayAsync(primaryUrl);
            if (data.Length > 4096)
            {
                await File.WriteAllBytesAsync(cachePath, data);
                return cachePath;
            }
        }
        catch
        {
            try
            {
                string fallback = FallbackScenicUrls[Random.Shared.Next(FallbackScenicUrls.Length)];
                Directory.CreateDirectory(OnlineCacheDir);
                string cachePath = CachePathForUrl(fallback);
                if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 4096)
                    return cachePath;

                byte[] data = await Http.GetByteArrayAsync(fallback);
                if (data.Length > 4096)
                {
                    await File.WriteAllBytesAsync(cachePath, data);
                    return cachePath;
                }
            }
            catch
            {
                // Offline: fall back cleanly to procedural wallpaper
            }
        }

        return null;
    }

    public static Bitmap CreateForDevice(Device device, int width, int height, string? resolvedImagePath = null)
    {
        width = Math.Max(640, width);
        height = Math.Max(400, height);

        string? imgPath = !string.IsNullOrWhiteSpace(device.LoginWallpaperPath) && File.Exists(device.LoginWallpaperPath)
            ? device.LoginWallpaperPath
            : resolvedImagePath;

        if (!string.IsNullOrWhiteSpace(imgPath) && File.Exists(imgPath))
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(imgPath);
                using var ms = new MemoryStream(bytes);
                using var src = Image.FromStream(ms);
                var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using var g = Graphics.FromImage(bmp);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawCover(g, src, width, height);
                return bmp;
            }
            catch
            {
                // Fall back to built-in shuffled wallpaper
            }
        }

        string version = NormalizeVersion(device.LoginWindowsVersion);
        string deviceKey = $"{device.IP}|{device.UserPC}|{device.Tag}|{version}";
        int theme;
        lock (Sync)
        {
            if (!AssignedTheme.TryGetValue(deviceKey, out theme))
            {
                theme = NextShuffledTheme(version);
                AssignedTheme[deviceKey] = theme;
            }
        }

        var canvas = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var gr = Graphics.FromImage(canvas);
        gr.SmoothingMode = SmoothingMode.AntiAlias;
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
        gr.PixelOffsetMode = PixelOffsetMode.HighQuality;

        switch (version)
        {
            case "Windows 7":
                RenderWin7(gr, width, height, theme);
                break;
            case "Windows 11":
                RenderWin11(gr, width, height, theme);
                break;
            default:
                RenderWin10(gr, width, height, theme);
                break;
        }

        return canvas;
    }

    public static string NormalizeVersion(string? version) => (version ?? "").Trim() switch
    {
        "7" or "Windows 7" => "Windows 7",
        "11" or "Windows 11" => "Windows 11",
        _ => "Windows 10"
    };

    private static void DrawCover(Graphics g, Image img, int w, int h)
    {
        float scale = Math.Max((float)w / img.Width, (float)h / img.Height);
        float drawW = img.Width * scale;
        float drawH = img.Height * scale;
        float x = (w - drawW) / 2f;
        float y = (h - drawH) / 2f;
        g.DrawImage(img, x, y, drawW, drawH);
    }

    private static void RenderWin10(Graphics g, int w, int h, int theme)
    {
        switch (theme % 4)
        {
            case 0:
                DrawWin10CoastalCave(g, w, h);
                break;
            case 1:
                DrawWin10HeroBeam(g, w, h);
                break;
            case 2:
                DrawWin10AlpineSunset(g, w, h);
                break;
            default:
                DrawWin10DesertDunes(g, w, h);
                break;
        }
    }

    private static void DrawWin10CoastalCave(Graphics g, int w, int h)
    {
        using (var sky = new LinearGradientBrush(
            new Rectangle(0, 0, w, (int)(h * 0.65f)),
            Color.FromArgb(24, 96, 176),
            Color.FromArgb(148, 206, 238),
            LinearGradientMode.Vertical))
            g.FillRectangle(sky, 0, 0, w, h * 0.65f);

        using (var cloudBrush = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
        {
            g.FillEllipse(cloudBrush, w * 0.30f, h * 0.22f, w * 0.26f, h * 0.09f);
            g.FillEllipse(cloudBrush, w * 0.44f, h * 0.18f, w * 0.22f, h * 0.08f);
            g.FillEllipse(cloudBrush, w * 0.56f, h * 0.28f, w * 0.20f, h * 0.07f);
        }

        using (var sea = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.54f), w, (int)(h * 0.18f)),
            Color.FromArgb(16, 86, 118),
            Color.FromArgb(46, 134, 152),
            LinearGradientMode.Vertical))
            g.FillRectangle(sea, 0, h * 0.54f, w, h * 0.18f);

        using (var foam = new Pen(Color.FromArgb(170, 235, 248, 252), 3f))
            g.DrawBezier(foam,
                w * 0.20f, h * 0.66f,
                w * 0.42f, h * 0.64f,
                w * 0.62f, h * 0.68f,
                w * 0.85f, h * 0.66f);

        using (var rockBrush = new SolidBrush(Color.FromArgb(72, 62, 50)))
        {
            g.FillPolygon(rockBrush, [
                new PointF(w * 0.50f, h * 0.58f),
                new PointF(w * 0.54f, h * 0.44f),
                new PointF(w * 0.57f, h * 0.41f),
                new PointF(w * 0.60f, h * 0.46f),
                new PointF(w * 0.62f, h * 0.58f)
            ]);
            g.FillPolygon(rockBrush, [
                new PointF(w * 0.36f, h * 0.58f),
                new PointF(w * 0.39f, h * 0.50f),
                new PointF(w * 0.43f, h * 0.51f),
                new PointF(w * 0.45f, h * 0.58f)
            ]);
        }

        using (var sand = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.65f), w, (int)(h * 0.36f)),
            Color.FromArgb(168, 132, 92),
            Color.FromArgb(62, 44, 28),
            LinearGradientMode.Vertical))
            g.FillRectangle(sand, 0, h * 0.65f, w, h * 0.36f);

        using var cavePath = new GraphicsPath();
        cavePath.AddRectangle(new RectangleF(0, 0, w, h));
        var opening = new GraphicsPath();
        opening.AddClosedCurve([
            new PointF(w * 0.14f, h * 0.78f),
            new PointF(w * 0.12f, h * 0.44f),
            new PointF(w * 0.28f, h * 0.18f),
            new PointF(w * 0.52f, h * 0.12f),
            new PointF(w * 0.76f, h * 0.24f),
            new PointF(w * 0.88f, h * 0.58f),
            new PointF(w * 0.84f, h * 0.88f),
            new PointF(w * 0.50f, h * 0.94f)
        ], 0.45f);
        cavePath.AddPath(opening, false);
        cavePath.FillMode = FillMode.Alternate;

        using (var caveBrush = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(24, 18, 12),
            Color.FromArgb(42, 30, 18),
            LinearGradientMode.ForwardDiagonal))
            g.FillPath(caveBrush, cavePath);
    }

    private static void DrawWin10HeroBeam(Graphics g, int w, int h)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(4, 16, 36),
            Color.FromArgb(10, 44, 86),
            LinearGradientMode.ForwardDiagonal))
            g.FillRectangle(bg, 0, 0, w, h);

        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(w * 0.25f, h * 0.05f, w * 0.68f, h * 0.88f);
            using var pgb = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(190, 56, 189, 248),
                SurroundColors = [Color.FromArgb(0, 6, 24, 52)]
            };
            g.FillPath(pgb, glowPath);
        }

        using (var beam1 = new LinearGradientBrush(
            new PointF(w * 0.58f, h * 0.45f),
            new PointF(w * 0.08f, h * 0.95f),
            Color.FromArgb(120, 96, 215, 255),
            Color.FromArgb(0, 10, 40, 80)))
        {
            g.FillPolygon(beam1, [
                new PointF(w * 0.52f, h * 0.24f),
                new PointF(w * 0.78f, h * 0.16f),
                new PointF(w * 0.40f, h * 1.00f),
                new PointF(w * 0.02f, h * 0.86f)
            ]);
        }

        using (var paneBrush = new LinearGradientBrush(
            new Rectangle((int)(w * 0.50f), (int)(h * 0.20f), (int)(w * 0.34f), (int)(h * 0.58f)),
            Color.FromArgb(220, 160, 232, 255),
            Color.FromArgb(160, 28, 134, 224),
            LinearGradientMode.ForwardDiagonal))
        {
            g.FillPolygon(paneBrush, [
                new PointF(w * 0.52f, h * 0.30f),
                new PointF(w * 0.65f, h * 0.26f),
                new PointF(w * 0.65f, h * 0.47f),
                new PointF(w * 0.52f, h * 0.47f)
            ]);
            g.FillPolygon(paneBrush, [
                new PointF(w * 0.67f, h * 0.25f),
                new PointF(w * 0.83f, h * 0.20f),
                new PointF(w * 0.83f, h * 0.47f),
                new PointF(w * 0.67f, h * 0.47f)
            ]);
            g.FillPolygon(paneBrush, [
                new PointF(w * 0.52f, h * 0.50f),
                new PointF(w * 0.65f, h * 0.50f),
                new PointF(w * 0.65f, h * 0.70f),
                new PointF(w * 0.52f, h * 0.66f)
            ]);
            g.FillPolygon(paneBrush, [
                new PointF(w * 0.67f, h * 0.50f),
                new PointF(w * 0.83f, h * 0.50f),
                new PointF(w * 0.83f, h * 0.76f),
                new PointF(w * 0.67f, h * 0.71f)
            ]);
        }
    }

    private static void DrawWin10AlpineSunset(Graphics g, int w, int h)
    {
        using (var sky = new LinearGradientBrush(
            new Rectangle(0, 0, w, (int)(h * 0.72f)),
            Color.FromArgb(26, 32, 74),
            Color.FromArgb(236, 138, 86),
            LinearGradientMode.Vertical))
        {
            var cb = new ColorBlend
            {
                Colors = [Color.FromArgb(20, 26, 62), Color.FromArgb(88, 62, 114), Color.FromArgb(228, 124, 82), Color.FromArgb(250, 198, 120)],
                Positions = [0f, 0.42f, 0.78f, 1f]
            };
            sky.InterpolationColors = cb;
            g.FillRectangle(sky, 0, 0, w, h * 0.72f);
        }

        using (var sunPath = new GraphicsPath())
        {
            sunPath.AddEllipse(w * 0.52f, h * 0.28f, w * 0.34f, h * 0.48f);
            using var pgb = new PathGradientBrush(sunPath)
            {
                CenterColor = Color.FromArgb(180, 255, 232, 178),
                SurroundColors = [Color.FromArgb(0, 255, 160, 90)]
            };
            g.FillPath(pgb, sunPath);
        }

        DrawMountainRidge(g, w, h, 0.56f, 0.16f, Color.FromArgb(72, 62, 98), 11);
        DrawMountainRidge(g, w, h, 0.63f, 0.15f, Color.FromArgb(48, 44, 76), 27);
        DrawMountainRidge(g, w, h, 0.70f, 0.12f, Color.FromArgb(28, 30, 54), 43);

        using (var lake = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.72f), w, (int)(h * 0.29f)),
            Color.FromArgb(92, 66, 94),
            Color.FromArgb(16, 20, 38),
            LinearGradientMode.Vertical))
            g.FillRectangle(lake, 0, h * 0.72f, w, h * 0.29f);
    }

    private static void DrawWin10DesertDunes(Graphics g, int w, int h)
    {
        using (var sky = new LinearGradientBrush(
            new Rectangle(0, 0, w, (int)(h * 0.55f)),
            Color.FromArgb(24, 94, 178),
            Color.FromArgb(168, 212, 240),
            LinearGradientMode.Vertical))
            g.FillRectangle(sky, 0, 0, w, h * 0.55f);

        using (var backDune = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.44f), w, (int)(h * 0.34f)),
            Color.FromArgb(228, 174, 110),
            Color.FromArgb(174, 114, 58),
            LinearGradientMode.Vertical))
        {
            using var p = new GraphicsPath();
            p.AddBezier(0, h * 0.56f, w * 0.28f, h * 0.42f, w * 0.66f, h * 0.46f, w, h * 0.58f);
            p.AddLine(w, h, 0, h);
            p.CloseFigure();
            g.FillPath(backDune, p);
        }

        using (var midDune = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.54f), w, (int)(h * 0.46f)),
            Color.FromArgb(214, 146, 78),
            Color.FromArgb(124, 72, 34),
            LinearGradientMode.ForwardDiagonal))
        {
            using var p = new GraphicsPath();
            p.AddBezier(0, h * 0.70f, w * 0.34f, h * 0.52f, w * 0.62f, h * 0.64f, w, h * 0.54f);
            p.AddLine(w, h, 0, h);
            p.CloseFigure();
            g.FillPath(midDune, p);
        }

        using (var fgDune = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.68f), w, (int)(h * 0.33f)),
            Color.FromArgb(168, 102, 48),
            Color.FromArgb(78, 42, 18),
            LinearGradientMode.Vertical))
        {
            using var p = new GraphicsPath();
            p.AddBezier(0, h * 0.78f, w * 0.30f, h * 0.70f, w * 0.72f, h * 0.84f, w, h * 0.72f);
            p.AddLine(w, h, 0, h);
            p.CloseFigure();
            g.FillPath(fgDune, p);
        }
    }

    private static void RenderWin11(Graphics g, int w, int h, int theme)
    {
        switch (theme % 4)
        {
            case 0:
                DrawWin11Bloom(g, w, h, dark: false);
                break;
            case 1:
                DrawWin11Bloom(g, w, h, dark: true);
                break;
            case 2:
                DrawWin11Aurora(g, w, h);
                break;
            default:
                DrawWin11CapturedMotion(g, w, h);
                break;
        }
    }

    private static void DrawWin11Bloom(Graphics g, int w, int h, bool dark)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            dark ? Color.FromArgb(10, 16, 36) : Color.FromArgb(182, 218, 250),
            dark ? Color.FromArgb(20, 34, 72) : Color.FromArgb(118, 178, 240),
            LinearGradientMode.ForwardDiagonal))
            g.FillRectangle(bg, 0, 0, w, h);

        float cx = w * 0.52f;
        float cy = h * 0.52f;

        Color[] petalColors = dark
            ? [
                Color.FromArgb(215, 29, 78, 216),
                Color.FromArgb(210, 59, 130, 246),
                Color.FromArgb(200, 99, 102, 241),
                Color.FromArgb(190, 56, 189, 248),
                Color.FromArgb(185, 139, 92, 246)
              ]
            : [
                Color.FromArgb(225, 14, 78, 178),
                Color.FromArgb(215, 37, 118, 232),
                Color.FromArgb(205, 56, 166, 248),
                Color.FromArgb(195, 96, 198, 255),
                Color.FromArgb(185, 152, 224, 255)
              ];

        float[] angles = [-38f, -12f, 16f, 42f, 68f];
        float[] scales = [1.05f, 0.96f, 0.88f, 0.78f, 0.66f];

        for (int i = 0; i < petalColors.Length; i++)
        {
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(angles[i]);

            float rw = w * 0.34f * scales[i];
            float rh = h * 0.22f * scales[i];

            using var petal = new GraphicsPath();
            petal.AddBezier(-rw * 0.8f, 0, -rw * 0.3f, -rh * 1.4f, rw * 0.5f, -rh * 1.1f, rw * 0.9f, -rh * 0.1f);
            petal.AddBezier(rw * 0.9f, -rh * 0.1f, rw * 0.4f, rh * 1.2f, -rw * 0.4f, rh * 1.1f, -rw * 0.8f, 0);
            petal.CloseFigure();

            using var brush = new LinearGradientBrush(
                new RectangleF(-rw, -rh, rw * 2f, rh * 2f),
                petalColors[i],
                Color.FromArgb(150, Math.Max(0, petalColors[i].R - 35), Math.Max(0, petalColors[i].G - 35), Math.Min(255, petalColors[i].B + 15)),
                LinearGradientMode.ForwardDiagonal);
            g.FillPath(brush, petal);

            using var rim = new Pen(Color.FromArgb(75, 255, 255, 255), 1.6f);
            g.DrawPath(rim, petal);

            g.Restore(state);
        }
    }

    private static void DrawWin11Aurora(Graphics g, int w, int h)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(8, 12, 28),
            Color.FromArgb(14, 34, 58),
            LinearGradientMode.Vertical))
            g.FillRectangle(bg, 0, 0, w, h);

        var starRng = new Random(1107);
        using (var starBrush = new SolidBrush(Color.FromArgb(160, 255, 255, 255)))
        {
            for (int i = 0; i < 65; i++)
                g.FillEllipse(starBrush, starRng.Next(w), starRng.Next((int)(h * 0.55f)), 2, 2);
        }

        Color[] colors =
        [
            Color.FromArgb(120, 16, 185, 129),
            Color.FromArgb(110, 56, 189, 248),
            Color.FromArgb(95, 139, 92, 246)
        ];

        for (int c = 0; c < colors.Length; c++)
        {
            using var ribbon = new GraphicsPath();
            float yOff = h * (0.20f + c * 0.08f);
            ribbon.AddBezier(0, yOff + h * 0.14f, w * 0.28f, yOff - h * 0.12f, w * 0.65f, yOff + h * 0.20f, w, yOff - h * 0.06f);
            ribbon.AddLine(w, yOff + h * 0.24f, w, yOff + h * 0.28f);
            ribbon.AddBezier(w, yOff + h * 0.28f, w * 0.62f, yOff + h * 0.42f, w * 0.30f, yOff + h * 0.16f, 0, yOff + h * 0.34f);
            ribbon.CloseFigure();

            using var brush = new LinearGradientBrush(
                new Rectangle(0, (int)yOff - 40, w, (int)(h * 0.48f)),
                colors[c],
                Color.FromArgb(0, colors[c]),
                LinearGradientMode.Vertical);
            g.FillPath(brush, ribbon);
        }

        DrawMountainRidge(g, w, h, 0.72f, 0.14f, Color.FromArgb(10, 16, 30), 77);
    }

    private static void DrawWin11CapturedMotion(Graphics g, int w, int h)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(24, 32, 48),
            Color.FromArgb(46, 58, 78),
            LinearGradientMode.ForwardDiagonal))
            g.FillRectangle(bg, 0, 0, w, h);

        Color[] waves =
        [
            Color.FromArgb(195, 244, 114, 182),
            Color.FromArgb(185, 251, 146, 60),
            Color.FromArgb(185, 45, 212, 191),
            Color.FromArgb(175, 56, 189, 248)
        ];

        for (int i = 0; i < waves.Length; i++)
        {
            using var p = new GraphicsPath();
            float offset = i * h * 0.12f;
            p.AddBezier(-40, h * 0.28f + offset, w * 0.32f, h * 0.04f + offset, w * 0.68f, h * 0.64f + offset, w + 40, h * 0.22f + offset);
            p.AddLine(w + 40, h * 0.44f + offset, w + 40, h * 0.46f + offset);
            p.AddBezier(w + 40, h * 0.46f + offset, w * 0.66f, h * 0.84f + offset, w * 0.30f, h * 0.24f + offset, -40, h * 0.50f + offset);
            p.CloseFigure();

            using var br = new LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                waves[i],
                Color.FromArgb(90, waves[(i + 1) % waves.Length]),
                LinearGradientMode.Horizontal);
            g.FillPath(br, p);
        }
    }

    private static void RenderWin7(Graphics g, int w, int h, int theme)
    {
        switch (theme % 3)
        {
            case 0:
                DrawWin7Harmony(g, w, h);
                break;
            case 1:
                DrawWin7Meadow(g, w, h);
                break;
            default:
                DrawWin7AeroAurora(g, w, h);
                break;
        }
    }

    private static void DrawWin7Harmony(Graphics g, int w, int h)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(8, 72, 152),
            Color.FromArgb(46, 168, 232),
            LinearGradientMode.ForwardDiagonal))
            g.FillRectangle(bg, 0, 0, w, h);

        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(w * 0.12f, -h * 0.10f, w * 0.78f, h * 1.10f);
            using var pgb = new PathGradientBrush(glow)
            {
                CenterColor = Color.FromArgb(165, 165, 238, 255),
                SurroundColors = [Color.FromArgb(0, 12, 82, 164)]
            };
            g.FillPath(pgb, glow);
        }

        for (int i = 0; i < 3; i++)
        {
            using var ribbon = new GraphicsPath();
            float y = h * (0.34f + i * 0.13f);
            ribbon.AddBezier(-20, y + 60, w * 0.32f, y - 90, w * 0.66f, y + 110, w + 20, y - 40);
            ribbon.AddLine(w + 20, y + 28, w + 20, y + 32);
            ribbon.AddBezier(w + 20, y + 32, w * 0.66f, y + 165, w * 0.32f, y - 25, -20, y + 120);
            ribbon.CloseFigure();

            using var br = new LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                Color.FromArgb(95 - i * 18, 255, 255, 255),
                Color.FromArgb(20, 140, 224, 255),
                LinearGradientMode.Horizontal);
            g.FillPath(br, ribbon);
        }

        using var bokeh = new SolidBrush(Color.FromArgb(42, 255, 255, 255));
        g.FillEllipse(bokeh, w * 0.14f, h * 0.16f, 96, 96);
        g.FillEllipse(bokeh, w * 0.76f, h * 0.22f, 120, 120);
        g.FillEllipse(bokeh, w * 0.64f, h * 0.66f, 74, 74);
    }

    private static void DrawWin7Meadow(Graphics g, int w, int h)
    {
        using (var sky = new LinearGradientBrush(
            new Rectangle(0, 0, w, (int)(h * 0.62f)),
            Color.FromArgb(24, 118, 206),
            Color.FromArgb(164, 222, 250),
            LinearGradientMode.Vertical))
            g.FillRectangle(sky, 0, 0, w, h * 0.62f);

        using (var cloud = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
        {
            g.FillEllipse(cloud, w * 0.12f, h * 0.14f, w * 0.24f, h * 0.09f);
            g.FillEllipse(cloud, w * 0.56f, h * 0.18f, w * 0.28f, h * 0.10f);
        }

        using (var hill1 = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.48f), w, (int)(h * 0.52f)),
            Color.FromArgb(106, 186, 62),
            Color.FromArgb(42, 112, 34),
            LinearGradientMode.Vertical))
        {
            using var p = new GraphicsPath();
            p.AddBezier(0, h * 0.62f, w * 0.30f, h * 0.46f, w * 0.66f, h * 0.66f, w, h * 0.54f);
            p.AddLine(w, h, 0, h);
            p.CloseFigure();
            g.FillPath(hill1, p);
        }

        using (var hill2 = new LinearGradientBrush(
            new Rectangle(0, (int)(h * 0.64f), w, (int)(h * 0.36f)),
            Color.FromArgb(74, 152, 42),
            Color.FromArgb(26, 78, 22),
            LinearGradientMode.Vertical))
        {
            using var p = new GraphicsPath();
            p.AddBezier(0, h * 0.72f, w * 0.36f, h * 0.64f, w * 0.74f, h * 0.78f, w, h * 0.66f);
            p.AddLine(w, h, 0, h);
            p.CloseFigure();
            g.FillPath(hill2, p);
        }
    }

    private static void DrawWin7AeroAurora(Graphics g, int w, int h)
    {
        using (var bg = new LinearGradientBrush(
            new Rectangle(0, 0, w, h),
            Color.FromArgb(6, 36, 74),
            Color.FromArgb(14, 118, 148),
            LinearGradientMode.ForwardDiagonal))
            g.FillRectangle(bg, 0, 0, w, h);

        using (var streak = new LinearGradientBrush(
            new PointF(0, h * 0.8f),
            new PointF(w, h * 0.1f),
            Color.FromArgb(115, 72, 232, 212),
            Color.FromArgb(0, 14, 118, 148)))
        {
            g.FillPolygon(streak, [
                new PointF(0, h * 0.58f),
                new PointF(w, h * 0.08f),
                new PointF(w, h * 0.42f),
                new PointF(0, h * 0.94f)
            ]);
        }

        using var glow = new SolidBrush(Color.FromArgb(38, 210, 252, 255));
        g.FillEllipse(glow, w * 0.22f, h * 0.22f, w * 0.56f, h * 0.56f);
    }

    private static void DrawMountainRidge(Graphics g, int w, int h, float baseY, float amp, Color color, int seed)
    {
        var r = new Random(seed);
        int steps = 14;
        var pts = new PointF[steps + 3];
        for (int i = 0; i <= steps; i++)
        {
            float x = w * i / (float)steps;
            float offset = (float)(r.NextDouble() * amp * h);
            pts[i] = new PointF(x, h * baseY - offset);
        }
        pts[steps + 1] = new PointF(w, h);
        pts[steps + 2] = new PointF(0, h);

        using var br = new SolidBrush(color);
        g.FillPolygon(br, pts);
    }
}

internal static class CountryTime
{
    private static readonly Dictionary<string, (string TzId, int FallbackOffsetMinutes)> Map =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["IN"] = ("India Standard Time", 330),
            ["INDIA"] = ("India Standard Time", 330),
            ["US"] = ("Eastern Standard Time", -300),
            ["USA"] = ("Eastern Standard Time", -300),
            ["UNITED STATES"] = ("Eastern Standard Time", -300),
            ["UNITED STATES OF AMERICA"] = ("Eastern Standard Time", -300),
            ["GB"] = ("GMT Standard Time", 0),
            ["UK"] = ("GMT Standard Time", 0),
            ["UNITED KINGDOM"] = ("GMT Standard Time", 0),
            ["GREAT BRITAIN"] = ("GMT Standard Time", 0),
            ["ENGLAND"] = ("GMT Standard Time", 0),
            ["CA"] = ("Eastern Standard Time", -300),
            ["CANADA"] = ("Eastern Standard Time", -300),
            ["DE"] = ("W. Europe Standard Time", 60),
            ["GERMANY"] = ("W. Europe Standard Time", 60),
            ["FR"] = ("Romance Standard Time", 60),
            ["FRANCE"] = ("Romance Standard Time", 60),
            ["IT"] = ("W. Europe Standard Time", 60),
            ["ITALY"] = ("W. Europe Standard Time", 60),
            ["ES"] = ("Romance Standard Time", 60),
            ["SPAIN"] = ("Romance Standard Time", 60),
            ["NL"] = ("W. Europe Standard Time", 60),
            ["NETHERLANDS"] = ("W. Europe Standard Time", 60),
            ["BE"] = ("Romance Standard Time", 60),
            ["BELGIUM"] = ("Romance Standard Time", 60),
            ["CH"] = ("W. Europe Standard Time", 60),
            ["SWITZERLAND"] = ("W. Europe Standard Time", 60),
            ["AT"] = ("W. Europe Standard Time", 60),
            ["AUSTRIA"] = ("W. Europe Standard Time", 60),
            ["SE"] = ("W. Europe Standard Time", 60),
            ["SWEDEN"] = ("W. Europe Standard Time", 60),
            ["NO"] = ("W. Europe Standard Time", 60),
            ["NORWAY"] = ("W. Europe Standard Time", 60),
            ["DK"] = ("Romance Standard Time", 60),
            ["DENMARK"] = ("Romance Standard Time", 60),
            ["PL"] = ("Central European Standard Time", 60),
            ["POLAND"] = ("Central European Standard Time", 60),
            ["CZ"] = ("Central European Standard Time", 60),
            ["CZECHIA"] = ("Central European Standard Time", 60),
            ["CZECH REPUBLIC"] = ("Central European Standard Time", 60),
            ["HU"] = ("Central European Standard Time", 60),
            ["HUNGARY"] = ("Central European Standard Time", 60),
            ["PT"] = ("GMT Standard Time", 0),
            ["PORTUGAL"] = ("GMT Standard Time", 0),
            ["IE"] = ("GMT Standard Time", 0),
            ["IRELAND"] = ("GMT Standard Time", 0),
            ["FI"] = ("FLE Standard Time", 120),
            ["FINLAND"] = ("FLE Standard Time", 120),
            ["GR"] = ("GTB Standard Time", 120),
            ["GREECE"] = ("GTB Standard Time", 120),
            ["RO"] = ("GTB Standard Time", 120),
            ["ROMANIA"] = ("GTB Standard Time", 120),
            ["UA"] = ("FLE Standard Time", 120),
            ["UKRAINE"] = ("FLE Standard Time", 120),
            ["RU"] = ("Russian Standard Time", 180),
            ["RUSSIA"] = ("Russian Standard Time", 180),
            ["TR"] = ("Turkey Standard Time", 180),
            ["TURKEY"] = ("Turkey Standard Time", 180),
            ["IL"] = ("Israel Standard Time", 120),
            ["ISRAEL"] = ("Israel Standard Time", 120),
            ["SA"] = ("Arab Standard Time", 180),
            ["SAUDI ARABIA"] = ("Arab Standard Time", 180),
            ["AE"] = ("Arabian Standard Time", 240),
            ["UAE"] = ("Arabian Standard Time", 240),
            ["UNITED ARAB EMIRATES"] = ("Arabian Standard Time", 240),
            ["QA"] = ("Arab Standard Time", 180),
            ["QATAR"] = ("Arab Standard Time", 180),
            ["PK"] = ("Pakistan Standard Time", 300),
            ["PAKISTAN"] = ("Pakistan Standard Time", 300),
            ["BD"] = ("Bangladesh Standard Time", 360),
            ["BANGLADESH"] = ("Bangladesh Standard Time", 360),
            ["LK"] = ("Sri Lanka Standard Time", 330),
            ["SRI LANKA"] = ("Sri Lanka Standard Time", 330),
            ["NP"] = ("Nepal Standard Time", 345),
            ["NEPAL"] = ("Nepal Standard Time", 345),
            ["TH"] = ("SE Asia Standard Time", 420),
            ["THAILAND"] = ("SE Asia Standard Time", 420),
            ["VN"] = ("SE Asia Standard Time", 420),
            ["VIETNAM"] = ("SE Asia Standard Time", 420),
            ["ID"] = ("SE Asia Standard Time", 420),
            ["INDONESIA"] = ("SE Asia Standard Time", 420),
            ["SG"] = ("Singapore Standard Time", 480),
            ["SINGAPORE"] = ("Singapore Standard Time", 480),
            ["MY"] = ("Singapore Standard Time", 480),
            ["MALAYSIA"] = ("Singapore Standard Time", 480),
            ["PH"] = ("Singapore Standard Time", 480),
            ["PHILIPPINES"] = ("Singapore Standard Time", 480),
            ["CN"] = ("China Standard Time", 480),
            ["CHINA"] = ("China Standard Time", 480),
            ["HK"] = ("China Standard Time", 480),
            ["HONG KONG"] = ("China Standard Time", 480),
            ["TW"] = ("Taipei Standard Time", 480),
            ["TAIWAN"] = ("Taipei Standard Time", 480),
            ["JP"] = ("Tokyo Standard Time", 540),
            ["JAPAN"] = ("Tokyo Standard Time", 540),
            ["KR"] = ("Korea Standard Time", 540),
            ["SOUTH KOREA"] = ("Korea Standard Time", 540),
            ["KOREA"] = ("Korea Standard Time", 540),
            ["AU"] = ("AUS Eastern Standard Time", 600),
            ["AUSTRALIA"] = ("AUS Eastern Standard Time", 600),
            ["NZ"] = ("New Zealand Standard Time", 720),
            ["NEW ZEALAND"] = ("New Zealand Standard Time", 720),
            ["BR"] = ("E. South America Standard Time", -180),
            ["BRAZIL"] = ("E. South America Standard Time", -180),
            ["AR"] = ("Argentina Standard Time", -180),
            ["ARGENTINA"] = ("Argentina Standard Time", -180),
            ["CL"] = ("Pacific SA Standard Time", -240),
            ["CHILE"] = ("Pacific SA Standard Time", -240),
            ["CO"] = ("SA Pacific Standard Time", -300),
            ["COLOMBIA"] = ("SA Pacific Standard Time", -300),
            ["MX"] = ("Central Standard Time (Mexico)", -360),
            ["MEXICO"] = ("Central Standard Time (Mexico)", -360),
            ["ZA"] = ("South Africa Standard Time", 120),
            ["SOUTH AFRICA"] = ("South Africa Standard Time", 120),
            ["EG"] = ("Egypt Standard Time", 120),
            ["EGYPT"] = ("Egypt Standard Time", 120),
            ["NG"] = ("W. Central Africa Standard Time", 60),
            ["NIGERIA"] = ("W. Central Africa Standard Time", 60),
            ["KE"] = ("E. Africa Standard Time", 180),
            ["KENYA"] = ("E. Africa Standard Time", 180),
        };

    public static DateTime GetLocalTime(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
            return DateTime.Now;

        string key = country.Trim();
        if (!Map.TryGetValue(key, out var tzInfo))
        {
            var m = Regex.Match(key, @"\(([A-Za-z]{2,3})\)");
            if (!m.Success || !Map.TryGetValue(m.Groups[1].Value, out tzInfo))
                return DateTime.Now;
        }

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(tzInfo.TzId);
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        }
        catch
        {
            return DateTime.UtcNow.AddMinutes(tzInfo.FallbackOffsetMinutes);
        }
    }
}

internal static class RealWindowsIcons
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        out SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        IntPtr[]? phiconLarge,
        IntPtr[]? phiconSmall,
        uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Dictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();

    public static Bitmap? GetForEntry(DummyFileEngine.DummyEntry entry)
    {
        if (entry.IsFolder)
            return GetOrLoad("__folder__", () => ExtractShellTypeIcon("folder", FILE_ATTRIBUTE_DIRECTORY));

        string ext = Path.GetExtension(entry.Name);
        if (string.IsNullOrWhiteSpace(ext))
            ext = ".txt";

        return GetOrLoad("ext:" + ext.ToLowerInvariant(), () => ExtractShellTypeIcon("file" + ext, FILE_ATTRIBUTE_NORMAL));
    }

    public static Bitmap? GetRecycleBin() =>
        GetOrLoad("__recycle__", () =>
            ExtractFromModule("imageres.dll", 50)
            ?? ExtractFromModule("imageres.dll", 54)
            ?? ExtractFromModule("shell32.dll", 31));

    public static Bitmap? GetThisPC() =>
        GetOrLoad("__thispc__", () =>
            ExtractFromModule("imageres.dll", 109)
            ?? ExtractFromModule("shell32.dll", 15));

    public static Bitmap? GetExplorer() =>
        GetOrLoad("__explorer__", () =>
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return ExtractFromFile(Path.Combine(winDir, "explorer.exe"), 0)
                   ?? ExtractFromModule("imageres.dll", 162)
                   ?? ExtractShellTypeIcon("folder", FILE_ATTRIBUTE_DIRECTORY);
        });

    public static Bitmap? GetBrowser() =>
        GetOrLoad("__browser__", () =>
        {
            string[] candidates =
            [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe")
            ];
            foreach (string c in candidates)
            {
                if (File.Exists(c))
                {
                    var bmp = ExtractFromFile(c, 0);
                    if (bmp is not null)
                        return bmp;
                }
            }
            return ExtractFromModule("shell32.dll", 13) ?? ExtractFromModule("imageres.dll", 14);
        });

    public static Bitmap? GetPowerShell() =>
        GetOrLoad("__powershell__", () =>
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            return ExtractFromFile(Path.Combine(sys, @"WindowsPowerShell\v1.0\powershell.exe"), 0)
                   ?? ExtractFromFile(Path.Combine(sys, "cmd.exe"), 0);
        });

    public static Bitmap? GetNotepad() =>
        GetOrLoad("__notepad__", () =>
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            return ExtractFromFile(Path.Combine(sys, "notepad.exe"), 0)
                   ?? ExtractShellTypeIcon("file.txt", FILE_ATTRIBUTE_NORMAL);
        });

    public static Bitmap? GetSystemErrorIcon() =>
        GetOrLoad("__syserror__", () =>
        {
            try
            {
                return SystemIcons.Error.ToBitmap();
            }
            catch
            {
                return null;
            }
        });

    private static Bitmap? GetOrLoad(string key, Func<Bitmap?> loader)
    {
        lock (Sync)
        {
            if (Cache.TryGetValue(key, out var existing))
                return existing;

            Bitmap? bmp = null;
            try
            {
                bmp = loader();
            }
            catch
            {
                bmp = null;
            }

            Cache[key] = bmp;
            return bmp;
        }
    }

    private static Bitmap? ExtractShellTypeIcon(string pseudoName, uint fileAttrs)
    {
        try
        {
            IntPtr res = SHGetFileInfo(
                pseudoName,
                fileAttrs,
                out SHFILEINFO shfi,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);

            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
                return null;

            try
            {
                using var ico = Icon.FromHandle(shfi.hIcon);
                return ico.ToBitmap();
            }
            finally
            {
                DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap? ExtractFromModule(string dllName, int index)
    {
        string sysPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), dllName);
        return ExtractFromFile(File.Exists(sysPath) ? sysPath : dllName, index);
    }

    private static Bitmap? ExtractFromFile(string filePath, int index)
    {
        try
        {
            var large = new IntPtr[1];
            uint extracted = ExtractIconEx(filePath, index, large, null, 1);
            if (extracted == 0 || large[0] == IntPtr.Zero)
                return null;

            try
            {
                using var ico = Icon.FromHandle(large[0]);
                return ico.ToBitmap();
            }
            finally
            {
                DestroyIcon(large[0]);
            }
        }
        catch
        {
            return null;
        }
    }
}


internal sealed class ConnectedClientWindow : Form
{
    private static readonly Color WindowsBlue = Color.FromArgb(0, 120, 215);

    private enum ScreenPhase
    {
        Buffering,
        Login,
        Sleeping,
        PowerAction,
        SelfDesktop,
        SimulatedDesktop
    }

    private enum ActiveFlyout
    {
        None,
        Network,
        EaseOfAccess,
        Power
    }

    private readonly Device device;
    private readonly string windowsVersion;
    private readonly string displayName;
    private readonly string expectedPassword;

    private ScreenPhase phase = ScreenPhase.Buffering;
    private ActiveFlyout flyout = ActiveFlyout.None;

    private Bitmap? wallpaperBitmap;
    private Bitmap? blurredWallpaperBitmap;
    private Bitmap? selfScreenBitmap;
    private string? resolvedWallpaperPath;

    private readonly List<DummyFileEngine.DummyEntry> desktopEntries;
    private readonly Dictionary<string, Rectangle> desktopIconRects = new(StringComparer.OrdinalIgnoreCase);
    private string? selectedDesktopItem;

    private readonly System.Windows.Forms.Timer animTimer = new() { Interval = 33 };
    private readonly System.Windows.Forms.Timer phaseTimer = new();
    private readonly System.Windows.Forms.Timer autoCloseTimer = new();
    private readonly System.Windows.Forms.Timer clockTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer selfCaptureTimer = new() { Interval = 180 };

    private float spinnerAngle;
    private int bufferTicks;
    private bool showingError;
    private string errorMessage = "";
    private bool signingIn;
    private int signInTicks;
    private string powerActionText = "";
    private bool highContrastMode;
    private bool magnifierOn;

    private readonly TextBox passwordBox = new();
    private readonly Button submitBtn = new();
    private readonly Button eyeBtn = new();
    private bool revealPassword;

    private Rectangle networkBtnRect;
    private Rectangle easeBtnRect;
    private Rectangle powerBtnRect;
    private Rectangle flyoutRect;
    private readonly List<(Rectangle Rect, string Label, Action Click)> flyoutItems = [];
    private Rectangle startBtnRect;
    private bool startMenuOpen;
    private Rectangle startMenuRect;
    private bool showDesktopErrorDialog;
    private Rectangle desktopErrorOkRect;
    private Rectangle desktopErrorCloseRect;

    public ConnectedClientWindow(Device device)
    {
        this.device = device;
        windowsVersion = WallpaperStudio.NormalizeVersion(device.LoginWindowsVersion);
        displayName = string.IsNullOrWhiteSpace(device.LoginDisplayName)
            ? DeviceSeed.ExtractUser(device)
            : device.LoginDisplayName.Trim();
        expectedPassword = string.IsNullOrWhiteSpace(device.LoginPassword)
            ? "Bradon123"
            : device.LoginPassword;
        desktopEntries = DummyFileEngine.BuildEntries(device);

        Text = $"Remote Desktop - {device.UserPC} ({device.IP})";
        ClientSize = new Size(1120, 680);
        MinimumSize = new Size(860, 540);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.Black;
        DoubleBuffered = true;
        KeyPreview = true;
        Icon = VisualAssets.AppIcon;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw,
            true);

        ConfigureLoginControls();

        animTimer.Tick += (_, _) =>
        {
            spinnerAngle = (spinnerAngle + 9f) % 360f;
            if (phase == ScreenPhase.Buffering)
            {
                bufferTicks++;
                if (bufferTicks >= 38)
                {
                    EnterPostBufferPhase();
                }
            }
            else if (signingIn)
            {
                signInTicks++;
                if (signInTicks >= 28)
                {
                    CompleteSignIn();
                }
            }

            Invalidate();
        };

        clockTimer.Tick += (_, _) =>
        {
            if (phase is ScreenPhase.Login or ScreenPhase.SimulatedDesktop)
                Invalidate();
        };

        selfCaptureTimer.Tick += (_, _) =>
        {
            if (phase == ScreenPhase.SelfDesktop && !IsDisposed)
                CaptureSelfDesktopFrame();
        };

        Load += async (_, _) =>
        {
            animTimer.Start();
            clockTimer.Start();
            await LoadWallpaperAsync();
        };

        Resize += (_, _) =>
        {
            RebuildWallpaperBitmaps();
            PositionLoginControls();
            Invalidate();
        };

        MouseDown += OnCanvasMouseDown;
        MouseDoubleClick += OnCanvasDoubleClick;
        KeyDown += OnCanvasKeyDown;

        FormClosed += (_, _) =>
        {
            animTimer.Stop();
            phaseTimer.Stop();
            autoCloseTimer.Stop();
            clockTimer.Stop();
            selfCaptureTimer.Stop();
            animTimer.Dispose();
            phaseTimer.Dispose();
            autoCloseTimer.Dispose();
            clockTimer.Dispose();
            selfCaptureTimer.Dispose();
            wallpaperBitmap?.Dispose();
            blurredWallpaperBitmap?.Dispose();
            selfScreenBitmap?.Dispose();
        };
    }

    private void ConfigureLoginControls()
    {
        passwordBox.BorderStyle = BorderStyle.FixedSingle;
        passwordBox.Font = new Font("Segoe UI", 10.5f);
        passwordBox.UseSystemPasswordChar = true;
        passwordBox.BackColor = Color.FromArgb(245, 245, 245);
        passwordBox.ForeColor = Color.FromArgb(20, 20, 20);
        passwordBox.Visible = false;
        passwordBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AttemptLogin();
            }
        };

        eyeBtn.FlatStyle = FlatStyle.Flat;
        eyeBtn.FlatAppearance.BorderSize = 0;
        eyeBtn.BackColor = Color.FromArgb(232, 232, 232);
        eyeBtn.ForeColor = Color.FromArgb(40, 40, 40);
        eyeBtn.Font = new Font("Segoe UI", 9f);
        eyeBtn.Text = "o";
        eyeBtn.TabStop = false;
        eyeBtn.Visible = false;
        eyeBtn.Click += (_, _) =>
        {
            revealPassword = !revealPassword;
            passwordBox.UseSystemPasswordChar = !revealPassword;
            passwordBox.Focus();
        };

        submitBtn.FlatStyle = FlatStyle.Flat;
        submitBtn.FlatAppearance.BorderSize = 0;
        submitBtn.BackColor = WindowsBlue;
        submitBtn.ForeColor = Color.White;
        submitBtn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        submitBtn.Text = "->";
        submitBtn.Visible = false;
        submitBtn.Click += (_, _) => AttemptLogin();

        Controls.Add(passwordBox);
        Controls.Add(eyeBtn);
        Controls.Add(submitBtn);
    }

    private async Task LoadWallpaperAsync()
    {
        try
        {
            resolvedWallpaperPath = await WallpaperStudio.EnsureOnlineWallpaperFileAsync(device);
        }
        catch
        {
            resolvedWallpaperPath = null;
        }

        if (!IsDisposed)
        {
            RebuildWallpaperBitmaps();
            Invalidate();
        }
    }

    private void RebuildWallpaperBitmaps()
    {
        int w = Math.Max(320, ClientSize.Width);
        int h = Math.Max(200, ClientSize.Height);

        wallpaperBitmap?.Dispose();
        blurredWallpaperBitmap?.Dispose();

        wallpaperBitmap = WallpaperStudio.CreateForDevice(device, w, h, resolvedWallpaperPath);
        blurredWallpaperBitmap = CreateBlurredOverlay(wallpaperBitmap);
    }

    private static Bitmap CreateBlurredOverlay(Bitmap source)
    {
        int smallW = Math.Max(64, source.Width / 12);
        int smallH = Math.Max(36, source.Height / 12);

        using var small = new Bitmap(smallW, smallH);
        using (var gSmall = Graphics.FromImage(small))
        {
            gSmall.InterpolationMode = InterpolationMode.HighQualityBilinear;
            gSmall.DrawImage(source, 0, 0, smallW, smallH);
        }

        var result = new Bitmap(source.Width, source.Height);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(small, 0, 0, source.Width, source.Height);
        using var dim = new SolidBrush(Color.FromArgb(72, 8, 12, 20));
        g.FillRectangle(dim, 0, 0, source.Width, source.Height);
        return result;
    }

    private void EnterPostBufferPhase()
    {
        if (device.SelfDesktop)
        {
            phase = ScreenPhase.SelfDesktop;
            SetLoginControlsVisible(false);
            CaptureSelfDesktopFrame();
            selfCaptureTimer.Start();
            ScheduleDesktopAutoCloseIfNeeded();
            return;
        }

        if (device.ShowLoginScreen)
        {
            phase = ScreenPhase.Login;
            PositionLoginControls();
            SetLoginControlsVisible(true);
            passwordBox.Focus();

            if (device.AutoCloseLogin)
            {
                autoCloseTimer.Stop();
                autoCloseTimer.Interval = 18000;
                autoCloseTimer.Tick += (_, _) =>
                {
                    autoCloseTimer.Stop();
                    if (!IsDisposed)
                        Close();
                };
                autoCloseTimer.Start();
            }
            return;
        }

        if (device.ShowDesktop)
        {
            EnterSimulatedDesktop();
            return;
        }

        EnterSimulatedDesktop();
    }

    private void EnterSimulatedDesktop()
    {
        phase = ScreenPhase.SimulatedDesktop;
        flyout = ActiveFlyout.None;
        startMenuOpen = false;
        SetLoginControlsVisible(false);
        ScheduleDesktopAutoCloseIfNeeded();
        Invalidate();
    }

    private void ScheduleDesktopAutoCloseIfNeeded()
    {
        if (!device.CloseDesktopAfter20s)
            return;

        autoCloseTimer.Stop();
        autoCloseTimer.Interval = 20000;
        autoCloseTimer.Tick += (_, _) =>
        {
            autoCloseTimer.Stop();
            if (!IsDisposed)
                Close();
        };
        autoCloseTimer.Start();
    }

    private void SetLoginControlsVisible(bool visible)
    {
        passwordBox.Visible = visible;
        eyeBtn.Visible = visible;
        submitBtn.Visible = visible;
    }

    private void PositionLoginControls()
    {
        int cx = ClientSize.Width / 2;
        int cy = ClientSize.Height / 2;

        int boxW = 240;
        int boxH = 30;
        int top = windowsVersion == "Windows 7" ? cy + 36 : cy + 44;

        passwordBox.SetBounds(cx - boxW / 2 - 18, top, boxW - 28, boxH);
        eyeBtn.SetBounds(passwordBox.Right, top, 28, boxH);
        submitBtn.SetBounds(eyeBtn.Right + 4, top, 34, boxH);
    }

    private void AttemptLogin()
    {
        if (signingIn || phase != ScreenPhase.Login)
            return;

        string entered = passwordBox.Text ?? "";
        if (!string.Equals(entered, expectedPassword, StringComparison.Ordinal))
        {
            showingError = true;
            errorMessage = "The password is incorrect. Try again.";
            passwordBox.Clear();
            passwordBox.Focus();
            Invalidate();
            return;
        }

        showingError = false;
        errorMessage = "";
        signingIn = true;
        signInTicks = 0;
        SetLoginControlsVisible(false);
        Invalidate();
    }

    private void CompleteSignIn()
    {
        signingIn = false;
        if (device.ShowDesktop)
        {
            EnterSimulatedDesktop();
            return;
        }

        EnterSimulatedDesktop();
    }

    private void CaptureSelfDesktopFrame()
    {
        try
        {
            Rectangle bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1280, 720);
            var bmp = new Bitmap(bounds.Width, bounds.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            selfScreenBitmap?.Dispose();
            selfScreenBitmap = bmp;
            Invalidate();
        }
        catch
        {
        }
    }

    private void OnCanvasKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            if (showDesktopErrorDialog)
            {
                showDesktopErrorDialog = false;
                Invalidate();
                return;
            }

            if (flyout != ActiveFlyout.None || startMenuOpen)
            {
                flyout = ActiveFlyout.None;
                startMenuOpen = false;
                Invalidate();
                return;
            }
        }

        if (phase == ScreenPhase.Sleeping)
        {
            phase = ScreenPhase.Login;
            SetLoginControlsVisible(true);
            PositionLoginControls();
            passwordBox.Focus();
            Invalidate();
        }
    }

    private void OnCanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (phase == ScreenPhase.Sleeping)
        {
            phase = ScreenPhase.Login;
            SetLoginControlsVisible(true);
            PositionLoginControls();
            passwordBox.Focus();
            Invalidate();
            return;
        }

        if (phase == ScreenPhase.Login)
        {
            if (flyout != ActiveFlyout.None && flyoutRect.Contains(e.Location))
            {
                foreach (var item in flyoutItems)
                {
                    if (item.Rect.Contains(e.Location))
                    {
                        item.Click();
                        Invalidate();
                        return;
                    }
                }
                return;
            }

            if (networkBtnRect.Contains(e.Location))
            {
                flyout = flyout == ActiveFlyout.Network ? ActiveFlyout.None : ActiveFlyout.Network;
                Invalidate();
                return;
            }

            if (easeBtnRect.Contains(e.Location))
            {
                flyout = flyout == ActiveFlyout.EaseOfAccess ? ActiveFlyout.None : ActiveFlyout.EaseOfAccess;
                Invalidate();
                return;
            }

            if (powerBtnRect.Contains(e.Location))
            {
                flyout = flyout == ActiveFlyout.Power ? ActiveFlyout.None : ActiveFlyout.Power;
                Invalidate();
                return;
            }

            flyout = ActiveFlyout.None;
            Invalidate();
            return;
        }

        if (phase == ScreenPhase.SimulatedDesktop)
        {
            if (showDesktopErrorDialog)
            {
                if (desktopErrorOkRect.Contains(e.Location) || desktopErrorCloseRect.Contains(e.Location))
                {
                    showDesktopErrorDialog = false;
                    Invalidate();
                }
                return;
            }

            if (startBtnRect.Contains(e.Location))
            {
                startMenuOpen = !startMenuOpen;
                Invalidate();
                return;
            }

            if (startMenuOpen && !startMenuRect.Contains(e.Location))
            {
                startMenuOpen = false;
            }

            selectedDesktopItem = null;
            foreach (var kv in desktopIconRects)
            {
                if (kv.Value.Contains(e.Location))
                {
                    selectedDesktopItem = kv.Key;
                    break;
                }
            }

            Invalidate();
        }
    }

    private void OnCanvasDoubleClick(object? sender, MouseEventArgs e)
    {
        if (phase != ScreenPhase.SimulatedDesktop || showDesktopErrorDialog)
            return;

        foreach (var kv in desktopIconRects)
        {
            if (kv.Value.Contains(e.Location))
            {
                showDesktopErrorDialog = true;
                Invalidate();
                return;
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        switch (phase)
        {
            case ScreenPhase.Buffering:
                DrawBufferingScreen(g);
                break;

            case ScreenPhase.Login:
                DrawLoginScreen(g);
                break;

            case ScreenPhase.Sleeping:
                g.Clear(Color.Black);
                using (var f = new Font("Segoe UI", 10f))
                using (var b = new SolidBrush(Color.FromArgb(120, 220, 220, 220)))
                    g.DrawString("Click or press any key to wake display", f, b, 24, ClientSize.Height - 38);
                break;

            case ScreenPhase.PowerAction:
                DrawPowerActionScreen(g);
                break;

            case ScreenPhase.SelfDesktop:
                DrawSelfDesktop(g);
                break;

            case ScreenPhase.SimulatedDesktop:
                DrawSimulatedDesktop(g);
                break;
        }
    }

    private void DrawBufferingScreen(Graphics g)
    {
        g.Clear(Color.FromArgb(12, 14, 18));
        int cx = ClientSize.Width / 2;
        int cy = ClientSize.Height / 2;

        DrawSpinner(g, cx, cy - 18, 22, Color.FromArgb(220, 232, 248));

        using var titleFont = new Font("Segoe UI", 11.5f);
        using var subFont = new Font("Segoe UI", 9f);
        using var titleBrush = new SolidBrush(Color.FromArgb(230, 236, 245));
        using var subBrush = new SolidBrush(Color.FromArgb(150, 165, 182));

        DrawCenteredText(g, $"Connecting to {device.UserPC}...", titleFont, titleBrush, cx, cy + 28);
        DrawCenteredText(g, $"{device.IP}  •  {windowsVersion}", subFont, subBrush, cx, cy + 52);
    }

    private void DrawPowerActionScreen(Graphics g)
    {
        g.Clear(windowsVersion == "Windows 7" ? Color.FromArgb(14, 62, 128) : Color.FromArgb(0, 90, 158));
        int cx = ClientSize.Width / 2;
        int cy = ClientSize.Height / 2;
        DrawSpinner(g, cx, cy - 16, 20, Color.White);
        using var f = new Font("Segoe UI", 14f);
        DrawCenteredText(g, powerActionText, f, Brushes.White, cx, cy + 28);
    }

    private void DrawSelfDesktop(Graphics g)
    {
        g.Clear(Color.Black);
        if (selfScreenBitmap is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(selfScreenBitmap, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
        }
    }

    private void DrawLoginScreen(Graphics g)
    {
        if (highContrastMode)
        {
            g.Clear(Color.Black);
        }
        else if (blurredWallpaperBitmap is not null)
        {
            g.DrawImage(blurredWallpaperBitmap, 0, 0, ClientSize.Width, ClientSize.Height);
        }
        else
        {
            g.Clear(Color.FromArgb(16, 36, 68));
        }

        int cx = ClientSize.Width / 2;
        int cy = ClientSize.Height / 2;

        // Avatar circle
        int avatarSize = windowsVersion == "Windows 7" ? 96 : 112;
        var avatarRect = new Rectangle(cx - avatarSize / 2, cy - avatarSize - 26, avatarSize, avatarSize);

        if (windowsVersion == "Windows 7")
        {
            using var frameBrush = new SolidBrush(Color.FromArgb(140, 210, 232, 255));
            using var framePen = new Pen(Color.FromArgb(200, 255, 255, 255), 2f);
            g.FillRectangle(frameBrush, avatarRect.X - 6, avatarRect.Y - 6, avatarRect.Width + 12, avatarRect.Height + 12);
            g.DrawRectangle(framePen, avatarRect.X - 6, avatarRect.Y - 6, avatarRect.Width + 12, avatarRect.Height + 12);
            using var innerBrush = new LinearGradientBrush(avatarRect, Color.FromArgb(72, 132, 198), Color.FromArgb(30, 74, 128), 90f);
            g.FillRectangle(innerBrush, avatarRect);
            DrawAvatarSilhouette(g, avatarRect);
        }
        else
        {
            using var circleBrush = new SolidBrush(Color.FromArgb(165, 255, 255, 255));
            g.FillEllipse(circleBrush, avatarRect);
            using var inner = new SolidBrush(Color.FromArgb(190, 96, 114, 136));
            var innerRect = Rectangle.Inflate(avatarRect, -3, -3);
            g.FillEllipse(inner, innerRect);
            DrawAvatarSilhouette(g, innerRect);
        }

        // User display name
        using var nameFont = new Font("Segoe UI", windowsVersion == "Windows 11" ? 20f : 18.5f, FontStyle.Regular);
        DrawCenteredText(g, displayName, nameFont, Brushes.White, cx, cy - 10);

        if (signingIn)
        {
            DrawSpinner(g, cx, cy + 56, 15, Color.White);
            using var welcomeFont = new Font("Segoe UI", 12f);
            DrawCenteredText(g, "Welcome", welcomeFont, Brushes.White, cx, cy + 86);
        }
        else if (showingError)
        {
            using var errFont = new Font("Segoe UI", 9.5f);
            using var errBrush = new SolidBrush(Color.FromArgb(255, 224, 224));
            DrawCenteredText(g, errorMessage, errFont, errBrush, cx, cy + 88);
        }
        else
        {
            using var hintFont = new Font("Segoe UI", 9f);
            using var hintBrush = new SolidBrush(Color.FromArgb(205, 235, 242, 250));
            DrawCenteredText(g, "Sign-in options", hintFont, hintBrush, cx, cy + 90);
        }

        // Local time top-left
        DateTime localNow = CountryTime.GetLocalTime(device.Country);
        using var timeFont = new Font("Segoe UI Light", 26f);
        using var dateFont = new Font("Segoe UI", 10.5f);
        g.DrawString(localNow.ToString("HH:mm"), timeFont, Brushes.White, 28, 22);
        g.DrawString(localNow.ToString("dddd, MMMM d"), dateFont, Brushes.White, 30, 68);

        // Bottom-right system buttons (Network, Ease of Access, Power)
        int btnSize = 36;
        int bottomY = ClientSize.Height - 54;
        powerBtnRect = new Rectangle(ClientSize.Width - 56, bottomY, btnSize, btnSize);
        easeBtnRect = new Rectangle(powerBtnRect.X - 44, bottomY, btnSize, btnSize);
        networkBtnRect = new Rectangle(easeBtnRect.X - 44, bottomY, btnSize, btnSize);

        DrawLoginUtilityButton(g, networkBtnRect, "\uE701", "NET", flyout == ActiveFlyout.Network);
        DrawLoginUtilityButton(g, easeBtnRect, "\uE776", "ACC", flyout == ActiveFlyout.EaseOfAccess);
        DrawLoginUtilityButton(g, powerBtnRect, "\uE7E8", "PWR", flyout == ActiveFlyout.Power);

        if (flyout != ActiveFlyout.None)
            DrawLoginFlyout(g);
    }

    private void DrawLoginUtilityButton(Graphics g, Rectangle rect, string mdlGlyph, string fallback, bool active)
    {
        if (active)
        {
            using var bg = new SolidBrush(Color.FromArgb(120, 255, 255, 255));
            g.FillRectangle(bg, rect);
        }

        if (!TryDrawNativeIcon(g, mdlGlyph, rect, Color.White, 14f))
        {
            using var f = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            DrawCenteredText(g, fallback, f, Brushes.White, rect.X + rect.Width / 2, rect.Y + rect.Height / 2 - 6);
        }
    }

    private void DrawLoginFlyout(Graphics g)
    {
        flyoutItems.Clear();
        int w = 220;
        int itemH = 34;

        var entries = new List<(string Label, Action Click)>();
        if (flyout == ActiveFlyout.Network)
        {
            entries.Add(($"Ethernet ({device.IP}) - Connected", () => { flyout = ActiveFlyout.None; }));
            entries.Add(("Airplane mode: Off", () => { flyout = ActiveFlyout.None; }));
        }
        else if (flyout == ActiveFlyout.EaseOfAccess)
        {
            entries.Add(($"High Contrast: {(highContrastMode ? "On" : "Off")}", () => { highContrastMode = !highContrastMode; }));
            entries.Add(($"Magnifier: {(magnifierOn ? "On" : "Off")}", () => { magnifierOn = !magnifierOn; }));
        }
        else if (flyout == ActiveFlyout.Power)
        {
            entries.Add(("Sleep", () =>
            {
                flyout = ActiveFlyout.None;
                phase = ScreenPhase.Sleeping;
                SetLoginControlsVisible(false);
            }));
            entries.Add(("Shut down", () => StartPowerAction("Shutting down", closeAfter: true)));
            entries.Add(("Restart", () => StartPowerAction("Restarting", closeAfter: false)));
        }

        int h = entries.Count * itemH + 12;
        flyoutRect = new Rectangle(ClientSize.Width - w - 20, powerBtnRect.Top - h - 8, w, h);

        using var bg = new SolidBrush(Color.FromArgb(238, 28, 32, 38));
        using var border = new Pen(Color.FromArgb(90, 255, 255, 255));
        g.FillRectangle(bg, flyoutRect);
        g.DrawRectangle(border, flyoutRect);

        using var f = new Font("Segoe UI", 9.5f);
        int y = flyoutRect.Top + 6;
        foreach (var entry in entries)
        {
            var r = new Rectangle(flyoutRect.Left + 6, y, w - 12, itemH);
            flyoutItems.Add((r, entry.Label, entry.Click));
            g.DrawString(entry.Label, f, Brushes.White, r.Left + 10, r.Top + 8);
            y += itemH;
        }
    }

    private void StartPowerAction(string text, bool closeAfter)
    {
        flyout = ActiveFlyout.None;
        powerActionText = text;
        phase = ScreenPhase.PowerAction;
        SetLoginControlsVisible(false);

        phaseTimer.Stop();
        phaseTimer.Interval = 2200;
        phaseTimer.Tick += (_, _) =>
        {
            phaseTimer.Stop();
            if (IsDisposed)
                return;

            if (closeAfter)
            {
                Close();
            }
            else
            {
                phase = ScreenPhase.Login;
                SetLoginControlsVisible(true);
                PositionLoginControls();
                passwordBox.Focus();
                Invalidate();
            }
        };
        phaseTimer.Start();
    }

    private void DrawSimulatedDesktop(Graphics g)
    {
        if (wallpaperBitmap is not null)
        {
            g.DrawImage(wallpaperBitmap, 0, 0, ClientSize.Width, ClientSize.Height);
        }
        else
        {
            g.Clear(Color.FromArgb(14, 52, 102));
        }

        desktopIconRects.Clear();

        var items = new List<(string Key, string Label, Bitmap? Icon)>
        {
            ("__thispc__", "This PC", RealWindowsIcons.GetThisPC()),
            ("__recycle__", "Recycle Bin", RealWindowsIcons.GetRecycleBin())
        };

        foreach (var entry in desktopEntries.Take(8))
        {
            items.Add((entry.Name, entry.Name, RealWindowsIcons.GetForEntry(entry)));
        }

        int colX = 18;
        int rowY = 18;
        int tileW = 86;
        int tileH = 82;
        int taskbarH = windowsVersion == "Windows 11" ? 46 : 40;
        int maxY = ClientSize.Height - taskbarH - tileH - 8;

        using var labelFont = new Font("Segoe UI", 8.5f);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter
        };

        foreach (var item in items)
        {
            var tileRect = new Rectangle(colX, rowY, tileW, tileH);
            desktopIconRects[item.Key] = tileRect;

            if (string.Equals(selectedDesktopItem, item.Key, StringComparison.OrdinalIgnoreCase))
            {
                using var selBg = new SolidBrush(Color.FromArgb(95, 80, 168, 255));
                using var selBorder = new Pen(Color.FromArgb(190, 140, 205, 255));
                g.FillRectangle(selBg, tileRect);
                g.DrawRectangle(selBorder, tileRect);
            }

            int iconSize = 36;
            var iconRect = new Rectangle(tileRect.X + (tileW - iconSize) / 2, tileRect.Y + 6, iconSize, iconSize);
            if (item.Icon is not null)
            {
                g.DrawImage(item.Icon, iconRect);
            }
            else
            {
                using var fallbackBrush = new SolidBrush(Color.FromArgb(225, 232, 198, 92));
                g.FillRectangle(fallbackBrush, iconRect);
            }

            var textRect = new RectangleF(tileRect.X + 2, tileRect.Y + 46, tileW - 4, 32);
            var shadowRect = new RectangleF(textRect.X + 1, textRect.Y + 1, textRect.Width, textRect.Height);
            using var shadowBrush = new SolidBrush(Color.FromArgb(185, 0, 0, 0));
            g.DrawString(item.Label, labelFont, shadowBrush, shadowRect, sf);
            g.DrawString(item.Label, labelFont, Brushes.White, textRect, sf);

            rowY += tileH + 10;
            if (rowY > maxY)
            {
                rowY = 18;
                colX += tileW + 12;
            }
        }

        DrawTaskbar(g, taskbarH);

        if (startMenuOpen)
            DrawStartMenu(g, taskbarH);

        if (showDesktopErrorDialog)
            DrawDesktopErrorDialog(g);
    }

    private void DrawTaskbar(Graphics g, int taskbarH)
    {
        var barRect = new Rectangle(0, ClientSize.Height - taskbarH, ClientSize.Width, taskbarH);

        if (windowsVersion == "Windows 7")
        {
            using var barBrush = new LinearGradientBrush(
                barRect,
                Color.FromArgb(215, 26, 54, 88),
                Color.FromArgb(235, 14, 28, 48),
                90f);
            g.FillRectangle(barBrush, barRect);
            using var topLine = new Pen(Color.FromArgb(140, 175, 212, 245));
            g.DrawLine(topLine, 0, barRect.Top, ClientSize.Width, barRect.Top);
        }
        else if (windowsVersion == "Windows 11")
        {
            using var barBrush = new SolidBrush(Color.FromArgb(232, 26, 30, 38));
            g.FillRectangle(barBrush, barRect);
            using var topLine = new Pen(Color.FromArgb(70, 255, 255, 255));
            g.DrawLine(topLine, 0, barRect.Top, ClientSize.Width, barRect.Top);
        }
        else
        {
            using var barBrush = new SolidBrush(Color.FromArgb(238, 16, 18, 22));
            g.FillRectangle(barBrush, barRect);
        }

        // Start button + pinned icons
        int iconCount = 5;
        int spacing = 44;
        int startX = windowsVersion == "Windows 11"
            ? (ClientSize.Width - iconCount * spacing) / 2
            : 10;

        startBtnRect = new Rectangle(startX, barRect.Top + (taskbarH - 32) / 2, 34, 32);
        DrawWindowsLogoButton(g, startBtnRect);

        var pinned = new Bitmap?[]
        {
            RealWindowsIcons.GetExplorer(),
            RealWindowsIcons.GetBrowser(),
            RealWindowsIcons.GetPowerShell(),
            RealWindowsIcons.GetNotepad()
        };

        int px = startBtnRect.Right + 10;
        foreach (var ico in pinned)
        {
            var r = new Rectangle(px, barRect.Top + (taskbarH - 24) / 2, 24, 24);
            if (ico is not null)
                g.DrawImage(ico, r);
            px += spacing;
        }

        // System tray clock (country local time)
        DateTime localNow = CountryTime.GetLocalTime(device.Country);
        using var clockFont = new Font("Segoe UI", 8.5f);
        var trayRect = new Rectangle(ClientSize.Width - 92, barRect.Top + 4, 82, taskbarH - 8);
        using var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        g.DrawString(
            $"{localNow:HH:mm}\n{localNow:dd/MM/yyyy}",
            clockFont,
            Brushes.White,
            trayRect,
            sf);
    }

    private void DrawWindowsLogoButton(Graphics g, Rectangle rect)
    {
        if (windowsVersion == "Windows 7")
        {
            var orb = new Rectangle(rect.X + 2, rect.Y + 1, 30, 30);
            using var orbBrush = new LinearGradientBrush(orb, Color.FromArgb(95, 195, 255), Color.FromArgb(14, 72, 138), 90f);
            g.FillEllipse(orbBrush, orb);
            using var pen = new Pen(Color.FromArgb(200, 235, 250, 255));
            g.DrawEllipse(pen, orb);
        }

        int cx = rect.X + rect.Width / 2;
        int cy = rect.Y + rect.Height / 2;
        int s = 6;
        using var b = new SolidBrush(windowsVersion == "Windows 11" ? Color.FromArgb(72, 186, 255) : Color.White);
        g.FillRectangle(b, cx - s - 1, cy - s - 1, s, s);
        g.FillRectangle(b, cx + 1, cy - s - 1, s, s);
        g.FillRectangle(b, cx - s - 1, cy + 1, s, s);
        g.FillRectangle(b, cx + 1, cy + 1, s, s);
    }

    private void DrawStartMenu(Graphics g, int taskbarH)
    {
        int w = 320;
        int h = 340;
        int x = windowsVersion == "Windows 11" ? (ClientSize.Width - w) / 2 : 8;
        int y = ClientSize.Height - taskbarH - h - 8;
        startMenuRect = new Rectangle(x, y, w, h);

        using var bg = new SolidBrush(Color.FromArgb(242, 30, 34, 42));
        using var border = new Pen(Color.FromArgb(90, 255, 255, 255));
        g.FillRectangle(bg, startMenuRect);
        g.DrawRectangle(border, startMenuRect);

        using var headerFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        using var itemFont = new Font("Segoe UI", 9.5f);
        g.DrawString("Pinned", headerFont, Brushes.White, x + 16, y + 14);

        string[] apps = ["File Explorer", "Microsoft Edge", "Windows PowerShell", "Notepad", "Settings", "Task Manager"];
        int ay = y + 48;
        foreach (string app in apps)
        {
            g.DrawString(app, itemFont, Brushes.WhiteSmoke, x + 22, ay);
            ay += 34;
        }

        using var footerBrush = new SolidBrush(Color.FromArgb(220, 22, 26, 32));
        g.FillRectangle(footerBrush, x + 1, y + h - 44, w - 2, 43);
        g.DrawString(displayName, itemFont, Brushes.White, x + 16, y + h - 30);
    }

    private void DrawDesktopErrorDialog(Graphics g)
    {
        int w = 420;
        int h = 160;
        int x = (ClientSize.Width - w) / 2;
        int y = (ClientSize.Height - h) / 2;
        var dlg = new Rectangle(x, y, w, h);

        using var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
        g.FillRectangle(shadow, x + 6, y + 6, w, h);

        using var bg = new SolidBrush(Color.White);
        using var border = new Pen(Color.FromArgb(140, 148, 160));
        g.FillRectangle(bg, dlg);
        g.DrawRectangle(border, dlg);

        using var titleBar = new SolidBrush(Color.FromArgb(245, 246, 248));
        g.FillRectangle(titleBar, x + 1, y + 1, w - 2, 30);

        using var titleFont = new Font("Segoe UI", 9.5f);
        g.DrawString("Windows Security", titleFont, Brushes.Black, x + 12, y + 7);

        desktopErrorCloseRect = new Rectangle(x + w - 34, y + 4, 26, 22);
        g.DrawString("X", titleFont, Brushes.DimGray, desktopErrorCloseRect.X + 8, desktopErrorCloseRect.Y + 3);

        var errIcon = RealWindowsIcons.GetSystemErrorIcon();
        if (errIcon is not null)
            g.DrawImage(errIcon, new Rectangle(x + 20, y + 48, 34, 34));

        using var msgFont = new Font("Segoe UI", 9.5f);
        g.DrawString(
            "Unexpected external activity detected",
            msgFont,
            Brushes.Black,
            new RectangleF(x + 68, y + 54, w - 84, 44));

        using var footer = new SolidBrush(Color.FromArgb(242, 243, 245));
        g.FillRectangle(footer, x + 1, y + h - 42, w - 2, 41);

        desktopErrorOkRect = new Rectangle(x + w - 92, y + h - 33, 76, 25);
        using var okBg = new SolidBrush(Color.FromArgb(228, 228, 228));
        using var okBorder = new Pen(Color.FromArgb(130, 130, 130));
        g.FillRectangle(okBg, desktopErrorOkRect);
        g.DrawRectangle(okBorder, desktopErrorOkRect);
        DrawCenteredText(g, "OK", titleFont, Brushes.Black, desktopErrorOkRect.X + 38, desktopErrorOkRect.Y + 4);
    }

    private static void DrawAvatarSilhouette(Graphics g, Rectangle bounds)
    {
        int cx = bounds.X + bounds.Width / 2;
        int headR = bounds.Width / 5;
        var head = new Rectangle(cx - headR, bounds.Y + bounds.Height / 4 - headR / 2, headR * 2, headR * 2);
        var shoulders = new Rectangle(
            bounds.X + bounds.Width / 5,
            head.Bottom + 6,
            bounds.Width * 3 / 5,
            bounds.Height / 2);

        using var white = new SolidBrush(Color.FromArgb(235, 255, 255, 255));
        g.FillEllipse(white, head);
        g.FillPie(white, shoulders, 180, 180);
    }

    private void DrawSpinner(Graphics g, int cx, int cy, int radius, Color color)
    {
        for (int i = 0; i < 6; i++)
        {
            double angle = (spinnerAngle - i * 34) * Math.PI / 180.0;
            float dx = cx + (float)(Math.Cos(angle) * radius);
            float dy = cy + (float)(Math.Sin(angle) * radius);
            int alpha = Math.Max(45, 255 - i * 36);
            using var b = new SolidBrush(Color.FromArgb(alpha, color));
            g.FillEllipse(b, dx - 3f, dy - 3f, 6f, 6f);
        }
    }

    private static bool TryDrawNativeIcon(Graphics g, string glyph, Rectangle rect, Color color, float size)
    {
        string[] fontNames = ["Segoe Fluent Icons", "Segoe MDL2 Assets"];
        foreach (string fontName in fontNames)
        {
            try
            {
                using var f = new Font(fontName, size, GraphicsUnit.Point);
                if (!string.Equals(f.Name, fontName, StringComparison.OrdinalIgnoreCase))
                    continue;

                using var b = new SolidBrush(color);
                using var sf = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                };
                g.DrawString(glyph, f, b, rect, sf);
                return true;
            }
            catch
            {
            }
        }

        return false;
    }

    private static void DrawCenteredText(Graphics g, string text, Font font, Brush brush, int cx, int y)
    {
        SizeF sz = g.MeasureString(text, font);
        g.DrawString(text, font, brush, cx - sz.Width / 2f, y);
    }
}

internal static class DummyFileEngine
{
    public sealed class DummyEntry
    {
        public string Name { get; init; } = "";
        public bool IsFolder { get; init; }
        public long SizeBytes { get; init; }
        public DateTime Modified { get; init; }
        public string Category { get; init; } = "";
        public string PreviewText { get; init; } = "";
    }

    private static readonly string[] FolderPool =
    [
        "Invoices",
        "Bookings",
        "Reports",
        "Clients",
        "Archive",
        "Exports",
        "Statements",
        "Contracts",
        "Templates",
        "Projects"
    ];

    private static readonly string[] TopicPool =
    [
        "Quarterly_Summary",
        "Client_Ledger",
        "Booking_Schedule",
        "Invoice_Batch",
        "Payroll_Notes",
        "Operations_Brief",
        "Vendor_List",
        "Tax_Working",
        "Account_Audit",
        "Service_Plan",
        "Monthly_Reconcile",
        "Team_Handover"
    ];

    private static readonly string[] Extensions = [".pdf", ".xlsx", ".docx", ".txt", ".csv", ".png", ".zip"];

    public static List<DummyEntry> BuildEntries(Device device)
    {
        DateTime localNow = CountryTime.GetLocalTime(device.Country);
        int dayKey = (localNow.Year * 1000) + localNow.DayOfYear;
        bool isWeekday = localNow.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday;

        var baseRng = DeviceSeed.CreateRandom(device, "dummy-files-base");
        var dayRng = DeviceSeed.CreateRandom(device, $"dummy-files-day-{dayKey}");

        var list = new List<DummyEntry>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int folderCount = 2 + baseRng.Next(3);
        for (int i = 0; i < folderCount; i++)
        {
            string name = FolderPool[baseRng.Next(FolderPool.Length)];
            if (!used.Add(name))
                continue;

            list.Add(new DummyEntry
            {
                Name = name,
                IsFolder = true,
                SizeBytes = 0,
                Modified = localNow.AddDays(-baseRng.Next(1, 35)).AddMinutes(-baseRng.Next(10, 600)),
                Category = "File folder",
                PreviewText = $"Folder containing {3 + baseRng.Next(14)} items."
            });
        }

        int fileCount = 7 + (isWeekday ? dayRng.Next(3) : 1);
        for (int i = 0; i < fileCount; i++)
        {
            string topic = TopicPool[(baseRng.Next(TopicPool.Length) + i) % TopicPool.Length];
            string ext = Extensions[baseRng.Next(Extensions.Length)];
            string stamp = localNow.AddDays(-dayRng.Next(0, 18)).ToString("yyyyMM");
            string fileName = $"{topic}_{stamp}{ext}";
            if (!used.Add(fileName))
                fileName = $"{topic}_{stamp}_{i + 1}{ext}";

            long size = ext switch
            {
                ".zip" => 420_000 + baseRng.Next(2_800_000),
                ".pdf" => 95_000 + baseRng.Next(920_000),
                ".png" => 140_000 + baseRng.Next(1_100_000),
                ".xlsx" => 32_000 + baseRng.Next(290_000),
                ".docx" => 24_000 + baseRng.Next(185_000),
                _ => 2_400 + baseRng.Next(48_000)
            };

            DateTime mod = i < 2 && isWeekday
                ? localNow.AddMinutes(-dayRng.Next(12, 260))
                : localNow.AddDays(-baseRng.Next(1, 45)).AddMinutes(-baseRng.Next(5, 720));

            list.Add(new DummyEntry
            {
                Name = fileName,
                IsFolder = false,
                SizeBytes = size,
                Modified = mod,
                Category = ext.TrimStart('.').ToUpperInvariant() + " File",
                PreviewText = $"Document: {fileName}\r\nOwner: {device.UserPC}\r\nHost: {device.IP}\r\nUpdated: {mod:yyyy-MM-dd HH:mm}"
            });
        }

        return list
            .OrderByDescending(x => x.IsFolder)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}


internal sealed class FileManagerWindow : Form
{
    private readonly Device device;
    private readonly bool fullSelfMode;
    private readonly TextBox pathBox = new();
    private readonly ListView list = new();
    private readonly Label statusLabel = new();

    public FileManagerWindow(Device device, string action)
    {
        this.device = device;
        fullSelfMode = device.SelfDesktop && device.FullSelf;

        Text = $"{action} - {device.UserPC} ({device.IP})";
        ClientSize = new Size(860, 520);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var top = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(8, 6, 8, 6) };
        var upBtn = new Button { Text = "Up", Width = 54, Dock = DockStyle.Left };
        var refreshBtn = new Button { Text = "Refresh", Width = 76, Dock = DockStyle.Right };
        pathBox.Dock = DockStyle.Fill;

        top.Controls.Add(pathBox);
        top.Controls.Add(upBtn);
        top.Controls.Add(refreshBtn);

        list.Dock = DockStyle.Fill;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.GridLines = true;
        list.Columns.Add("Name", 300);
        list.Columns.Add("Type", 140);
        list.Columns.Add("Size", 120);
        list.Columns.Add("Modified", 180);

        statusLabel.Dock = DockStyle.Bottom;
        statusLabel.Height = 26;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        statusLabel.Padding = new Padding(8, 0, 8, 0);

        Controls.Add(list);
        Controls.Add(top);
        Controls.Add(statusLabel);

        string initialPath = fullSelfMode
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : $@"C:\Users\{DeviceSeed.ExtractUser(device)}\Desktop";

        pathBox.Text = initialPath;

        upBtn.Click += (_, _) => NavigateUp();
        refreshBtn.Click += (_, _) => LoadDirectory(pathBox.Text);
        pathBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                LoadDirectory(pathBox.Text);
            }
        };

        list.DoubleClick += (_, _) => OpenSelected();

        LoadDirectory(initialPath);
    }

    private void NavigateUp()
    {
        if (fullSelfMode)
        {
            try
            {
                var parent = Directory.GetParent(pathBox.Text.Trim());
                if (parent is not null)
                    LoadDirectory(parent.FullName);
            }
            catch
            {
            }
            return;
        }

        string p = pathBox.Text.TrimEnd('\\');
        int idx = p.LastIndexOf('\\');
        if (idx > 2)
            LoadDirectory(p[..idx]);
    }

    private void OpenSelected()
    {
        if (list.SelectedItems.Count == 0)
            return;

        var item = list.SelectedItems[0];
        if (fullSelfMode)
        {
            string fullPath = Path.Combine(pathBox.Text, item.Text);
            if (Directory.Exists(fullPath))
                LoadDirectory(fullPath);
            return;
        }

        if (item.Tag is DummyFileEngine.DummyEntry entry)
        {
            if (entry.IsFolder)
            {
                LoadDirectory(Path.Combine(pathBox.Text, entry.Name));
            }
            else
            {
                MessageBox.Show(this, entry.PreviewText, entry.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    private void LoadDirectory(string path)
    {
        list.BeginUpdate();
        list.Items.Clear();

        try
        {
            pathBox.Text = path;
            if (fullSelfMode && Directory.Exists(path))
            {
                var dirInfo = new DirectoryInfo(path);
                foreach (var d in dirInfo.GetDirectories().OrderBy(x => x.Name))
                {
                    var li = new ListViewItem([d.Name, "File folder", "", d.LastWriteTime.ToString("yyyy-MM-dd HH:mm")]);
                    list.Items.Add(li);
                }

                foreach (var f in dirInfo.GetFiles().OrderBy(x => x.Name))
                {
                    var li = new ListViewItem([
                        f.Name,
                        string.IsNullOrEmpty(f.Extension) ? "File" : f.Extension.TrimStart('.').ToUpperInvariant() + " File",
                        FormatSize(f.Length),
                        f.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
                    ]);
                    list.Items.Add(li);
                }

                statusLabel.Text = $"{list.Items.Count} items";
                return;
            }

            var entries = DummyFileEngine.BuildEntries(device);
            foreach (var entry in entries)
            {
                var li = new ListViewItem([
                    entry.Name,
                    entry.Category,
                    entry.IsFolder ? "" : FormatSize(entry.SizeBytes),
                    entry.Modified.ToString("yyyy-MM-dd HH:mm")
                ])
                {
                    Tag = entry
                };
                list.Items.Add(li);
            }

            statusLabel.Text = $"{entries.Count} items • {device.IP}";
        }
        catch (Exception ex)
        {
            statusLabel.Text = $"Unable to read directory: {ex.Message}";
        }
        finally
        {
            list.EndUpdate();
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1_048_576) return $"{bytes / 1_048_576.0:0.0} MB";
        if (bytes >= 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes} B";
    }
}

internal sealed class TerminalWindow : Form
{
    private readonly Device device;
    private readonly bool fullSelfMode;
    private readonly TextBox output = new();
    private readonly TextBox input = new();

    public TerminalWindow(Device device, string action)
    {
        this.device = device;
        fullSelfMode = device.SelfDesktop && device.FullSelf;

        Text = $"{action} - {device.UserPC} ({device.IP})";
        ClientSize = new Size(820, 480);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        output.Dock = DockStyle.Fill;
        output.Multiline = true;
        output.ReadOnly = true;
        output.ScrollBars = ScrollBars.Vertical;
        output.BackColor = Color.FromArgb(14, 16, 20);
        output.ForeColor = Color.FromArgb(228, 234, 240);
        output.Font = new Font("Consolas", 10f);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(6) };
        var runBtn = new Button { Text = "Run", Width = 72, Dock = DockStyle.Right };
        input.Dock = DockStyle.Fill;
        input.Font = new Font("Consolas", 10f);
        bottom.Controls.Add(input);
        bottom.Controls.Add(runBtn);

        Controls.Add(output);
        Controls.Add(bottom);

        output.AppendText($"Microsoft Windows [{device.OS}]\r\n");
        output.AppendText($"Connected host: {device.UserPC} ({device.IP})\r\n\r\n");

        runBtn.Click += async (_, _) => await RunCommandAsync();
        input.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RunCommandAsync();
            }
        };
    }

    private async Task RunCommandAsync()
    {
        string cmd = input.Text.Trim();
        if (string.IsNullOrEmpty(cmd))
            return;

        input.Clear();
        string user = DeviceSeed.ExtractUser(device);
        output.AppendText($@"C:\Users\{user}> {cmd}" + "\r\n");

        if (cmd.Equals("cls", StringComparison.OrdinalIgnoreCase) || cmd.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            output.Clear();
            return;
        }

        if (fullSelfMode)
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    string stdout = await proc.StandardOutput.ReadToEndAsync();
                    string stderr = await proc.StandardError.ReadToEndAsync();
                    await proc.WaitForExitAsync();
                    if (!string.IsNullOrEmpty(stdout)) output.AppendText(stdout + "\r\n");
                    if (!string.IsNullOrEmpty(stderr)) output.AppendText(stderr + "\r\n");
                }
            }
            catch (Exception ex)
            {
                output.AppendText(ex.Message + "\r\n");
            }
            return;
        }

        string lower = cmd.ToLowerInvariant();
        if (lower == "whoami")
        {
            output.AppendText($"{device.UserPC}\r\n\r\n");
        }
        else if (lower == "hostname")
        {
            output.AppendText($"{(device.UserPC.Contains('@') ? device.UserPC[(device.UserPC.IndexOf('@') + 1)..] : device.Tag)}\r\n\r\n");
        }
        else if (lower == "ipconfig")
        {
            output.AppendText($"Ethernet adapter Ethernet:\r\n   IPv4 Address. . . . . . . . . . . : {device.IP}\r\n   Subnet Mask . . . . . . . . . . . : 255.255.255.0\r\n   Default Gateway . . . . . . . . . : 192.168.1.1\r\n\r\n");
        }
        else if (lower == "dir")
        {
            foreach (var entry in DummyFileEngine.BuildEntries(device))
            {
                string type = entry.IsFolder ? "<DIR>     " : $"{entry.SizeBytes,10}";
                output.AppendText($"{entry.Modified:yyyy-MM-dd  HH:mm}    {type} {entry.Name}\r\n");
            }
            output.AppendText("\r\n");
        }
        else
        {
            output.AppendText($"'{cmd}' executed on {device.IP} (exit code 0).\r\n\r\n");
        }
    }
}

internal sealed class TcpConnectionsWindow : Form
{
    public TcpConnectionsWindow(Device device)
    {
        bool fullSelfMode = device.SelfDesktop && device.FullSelf;
        Text = $"TCP Connections - {device.UserPC} ({device.IP})";
        ClientSize = new Size(840, 480);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        list.Columns.Add("Local Address", 210);
        list.Columns.Add("Remote Address", 220);
        list.Columns.Add("State", 140);
        list.Columns.Add("Process", 200);
        Controls.Add(list);

        if (fullSelfMode)
        {
            try
            {
                var conns = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();
                foreach (var c in conns.Take(120))
                {
                    list.Items.Add(new ListViewItem([
                        c.LocalEndPoint.ToString(),
                        c.RemoteEndPoint.ToString(),
                        c.State.ToString(),
                        "System"
                    ]));
                }
                return;
            }
            catch
            {
            }
        }

        var rng = DeviceSeed.CreateRandom(device, "tcp");
        string[] procs = ["svchost.exe", "msedge.exe", "chrome.exe", "explorer.exe", "Teams.exe", "OneDrive.exe", "SearchHost.exe"];
        int[] ports = [443, 80, 5228, 8443, 3389, 5353];
        for (int i = 0; i < 18; i++)
        {
            string remoteIp = $"{rng.Next(20, 210)}.{rng.Next(1, 250)}.{rng.Next(1, 250)}.{rng.Next(1, 250)}";
            list.Items.Add(new ListViewItem([
                $"{device.IP}:{rng.Next(49200, 64500)}",
                $"{remoteIp}:{ports[rng.Next(ports.Length)]}",
                i % 5 == 0 ? "TimeWait" : "Established",
                procs[rng.Next(procs.Length)]
            ]));
        }
    }
}

internal sealed class TaskManagerWindow : Form
{
    public TaskManagerWindow(Device device)
    {
        bool fullSelfMode = device.SelfDesktop && device.FullSelf;
        Text = $"Task Manager - {device.UserPC} ({device.IP})";
        ClientSize = new Size(780, 500);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        list.Columns.Add("Process Name", 240);
        list.Columns.Add("PID", 90);
        list.Columns.Add("Memory", 130);
        list.Columns.Add("Status", 140);
        Controls.Add(list);

        if (fullSelfMode)
        {
            try
            {
                foreach (var p in Process.GetProcesses().OrderBy(x => x.ProcessName).Take(140))
                {
                    string mem = "";
                    try { mem = $"{p.WorkingSet64 / 1_048_576.0:0.0} MB"; } catch { }
                    list.Items.Add(new ListViewItem([p.ProcessName + ".exe", p.Id.ToString(), mem, "Running"]));
                }
                return;
            }
            catch
            {
            }
        }

        var rng = DeviceSeed.CreateRandom(device, "tasks");
        string[] names =
        [
            "explorer.exe", "svchost.exe", "dwm.exe", "RuntimeBroker.exe", "msedge.exe",
            "chrome.exe", "SearchHost.exe", "StartMenuExperienceHost.exe", "SecurityHealthService.exe",
            "OneDrive.exe", "ShellExperienceHost.exe", "ctfmon.exe", "sihost.exe", "spoolsv.exe"
        ];
        foreach (string n in names)
        {
            list.Items.Add(new ListViewItem([
                n,
                rng.Next(400, 18400).ToString(),
                $"{rng.Next(12, 340)}.{rng.Next(0, 9)} MB",
                "Running"
            ]));
        }
    }
}

internal sealed class StartupManagerWindow : Form
{
    public StartupManagerWindow(Device device)
    {
        bool fullSelfMode = device.SelfDesktop && device.FullSelf;
        Text = $"Startup Manager - {device.UserPC} ({device.IP})";
        ClientSize = new Size(820, 440);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        list.Columns.Add("Name", 220);
        list.Columns.Add("Command / Path", 420);
        list.Columns.Add("Hive", 130);
        Controls.Add(list);

        if (fullSelfMode)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (key is not null)
                {
                    foreach (string name in key.GetValueNames())
                    {
                        list.Items.Add(new ListViewItem([name, key.GetValue(name)?.ToString() ?? "", "HKCU\\Run"]));
                    }
                    return;
                }
            }
            catch
            {
            }
        }

        string user = DeviceSeed.ExtractUser(device);
        list.Items.Add(new ListViewItem(["OneDrive", $@"C:\Users\{user}\AppData\Local\Microsoft\OneDrive\OneDrive.exe /background", "HKCU\\Run"]));
        list.Items.Add(new ListViewItem(["MicrosoftEdgeAutoLaunch", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe --no-startup-window", "HKCU\\Run"]));
        list.Items.Add(new ListViewItem(["SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", "HKLM\\Run"]));
    }
}

internal sealed class RegistryEditorWindow : Form
{
    public RegistryEditorWindow(Device device)
    {
        Text = $"Registry Editor - {device.UserPC} ({device.IP})";
        ClientSize = new Size(860, 500);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 260 };
        var tree = new TreeView { Dock = DockStyle.Fill };
        var values = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        values.Columns.Add("Name", 220);
        values.Columns.Add("Type", 120);
        values.Columns.Add("Data", 230);

        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(values);
        Controls.Add(split);

        var root = tree.Nodes.Add("Computer");
        var hkcu = root.Nodes.Add("HKEY_CURRENT_USER");
        var sw = hkcu.Nodes.Add("Software");
        var ms = sw.Nodes.Add("Microsoft");
        var win = ms.Nodes.Add("Windows");
        var cv = win.Nodes.Add("CurrentVersion");
        cv.Nodes.Add("Run");
        cv.Nodes.Add("Explorer");
        var hklm = root.Nodes.Add("HKEY_LOCAL_MACHINE");
        hklm.Nodes.Add("SOFTWARE").Nodes.Add("Microsoft").Nodes.Add("Windows NT").Nodes.Add("CurrentVersion");
        root.ExpandAll();

        tree.AfterSelect += (_, e) =>
        {
            values.Items.Clear();
            string path = e.Node?.FullPath ?? "";
            if (path.EndsWith("Run", StringComparison.OrdinalIgnoreCase))
            {
                values.Items.Add(new ListViewItem(["OneDrive", "REG_SZ", "OneDrive.exe /background"]));
            }
            else if (path.EndsWith("CurrentVersion", StringComparison.OrdinalIgnoreCase))
            {
                values.Items.Add(new ListViewItem(["ProductName", "REG_SZ", device.OS]));
                values.Items.Add(new ListViewItem(["RegisteredOwner", "REG_SZ", DeviceSeed.ExtractUser(device)]));
            }
            else
            {
                values.Items.Add(new ListViewItem(["(Default)", "REG_SZ", "(value not set)"]));
            }
        };
    }
}

internal sealed class ActivityMonitorWindow : Form
{
    public ActivityMonitorWindow(Device device)
    {
        Text = $"Activity Monitor - {device.UserPC} ({device.IP})";
        ClientSize = new Size(760, 440);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var box = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5f)
        };
        Controls.Add(box);

        DateTime now = CountryTime.GetLocalTime(device.Country);
        box.Text =
            $"[{now.AddMinutes(-24):yyyy-MM-dd HH:mm:ss}] Session connected ({device.IP})\r\n" +
            $"[{now.AddMinutes(-19):yyyy-MM-dd HH:mm:ss}] Active window: File Explorer\r\n" +
            $"[{now.AddMinutes(-12):yyyy-MM-dd HH:mm:ss}] Active window: Microsoft Edge\r\n" +
            $"[{now.AddMinutes(-5):yyyy-MM-dd HH:mm:ss}] Heartbeat acknowledged ({device.Status})\r\n" +
            $"[{now:yyyy-MM-dd HH:mm:ss}] Monitoring active for {device.UserPC}\r\n";
    }
}

internal sealed class SupportPreviewWindow : Form
{
    public SupportPreviewWindow(Device device)
    {
        Text = $"User Support - {device.UserPC} ({device.IP})";
        ClientSize = new Size(520, 320);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = VisualAssets.AppIcon;

        var label = new Label
        {
            Text = $"Send a support notice to {device.UserPC} ({device.IP}):",
            Left = 18,
            Top = 18,
            Width = 480
        };

        var titleBox = new TextBox { Left = 18, Top = 48, Width = 476, PlaceholderText = "Title" };
        var bodyBox = new TextBox
        {
            Left = 18,
            Top = 82,
            Width = 476,
            Height = 160,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Message text"
        };

        var sendBtn = new Button { Text = "Send", Left = 326, Top = 262, Width = 80, Height = 28 };
        var closeBtn = new Button { Text = "Close", Left = 414, Top = 262, Width = 80, Height = 28 };

        sendBtn.Click += (_, _) =>
        {
            MessageBox.Show(this, $"Support message queued for {device.UserPC}.", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        };
        closeBtn.Click += (_, _) => Close();

        Controls.AddRange([label, titleBox, bodyBox, sendBtn, closeBtn]);
    }
}

internal sealed class LoginWindow : Form
{
    private const string ExpectedHash = "3718897173E725AB90902C29810C1A855D6037267A672D36407752AC5691DBD3";

    private readonly TextBox userBox = new();
    private readonly TextBox passBox = new();
    private readonly Label errorLabel = new();

    public LoginWindow()
    {
        Text = "Manage Sign In";
        ClientSize = new Size(380, 210);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = VisualAssets.AppIcon;

        var userLbl = new Label { Text = "Username:", Left = 22, Top = 24, Width = 90 };
        userBox.SetBounds(118, 21, 236, 24);
        userBox.Text = "admin";

        var passLbl = new Label { Text = "Password:", Left = 22, Top = 64, Width = 90 };
        passBox.SetBounds(118, 61, 236, 24);
        passBox.UseSystemPasswordChar = true;

        errorLabel.SetBounds(22, 102, 332, 32);
        errorLabel.ForeColor = Color.Firebrick;

        var okBtn = new Button { Text = "Sign In", Left = 186, Top = 154, Width = 80, Height = 28 };
        var cancelBtn = new Button { Text = "Cancel", Left = 274, Top = 154, Width = 80, Height = 28, DialogResult = DialogResult.Cancel };

        okBtn.Click += (_, _) => ValidateLogin();
        AcceptButton = okBtn;
        CancelButton = cancelBtn;

        Controls.AddRange([userLbl, userBox, passLbl, passBox, errorLabel, okBtn, cancelBtn]);
        Shown += (_, _) => passBox.Focus();
    }

    private void ValidateLogin()
    {
        string user = userBox.Text.Trim();
        string pass = passBox.Text;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pass)));

        if (!string.Equals(user, "admin", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(hash, ExpectedHash, StringComparison.OrdinalIgnoreCase))
        {
            errorLabel.Text = "Invalid username or password.";
            passBox.Clear();
            passBox.Focus();
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}

internal sealed class ManageWindow : Form
{
    private readonly List<Device> devices;
    private readonly Action<string> log;
    private readonly ListView list;

    public ManageWindow(List<Device> devices, Action<string> log)
    {
        this.devices = devices;
        this.log = log;

        Text = $"Manage Entries - {Program.AppName}";
        ClientSize = new Size(1020, 560);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            Padding = new Padding(8, 8, 8, 6),
            WrapContents = false
        };

        var addBtn = new Button { Text = "Add", Width = 82, Height = 28 };
        var editBtn = new Button { Text = "Edit", Width = 82, Height = 28 };
        var delBtn = new Button { Text = "Delete", Width = 82, Height = 28 };
        var gliBtn = new Button { Text = "Edit GLI", Width = 92, Height = 28 };
        var closeBtn = new Button { Text = "Close", Width = 82, Height = 28 };

        bar.Controls.AddRange([addBtn, editBtn, delBtn, gliBtn, closeBtn]);

        list = UI.Grid();
        Controls.Add(list);
        Controls.Add(bar);

        addBtn.Click += (_, _) => AddDevice();
        editBtn.Click += (_, _) => EditDevice();
        delBtn.Click += (_, _) => DeleteDevice();
        gliBtn.Click += (_, _) =>
        {
            using var editor = new GliEditor();
            editor.ShowDialog(this);
        };
        closeBtn.Click += (_, _) => Close();
        list.DoubleClick += (_, _) => EditDevice();

        RefreshList();
    }

    private void RefreshList() => UI.RefreshGrid(list, devices);

    private void AddDevice()
    {
        using var editor = new DeviceEditor(null);
        if (editor.ShowDialog(this) != DialogResult.OK)
            return;

        devices.Add(editor.Result);
        Store.Save(devices);
        RefreshList();
        log($"Added {editor.Result.UserPC}");
    }

    private void EditDevice()
    {
        var selected = UI.Selected(list);
        if (selected is null)
            return;

        int index = devices.IndexOf(selected);
        if (index < 0)
            return;

        using var editor = new DeviceEditor(selected);
        if (editor.ShowDialog(this) != DialogResult.OK)
            return;

        devices[index] = editor.Result;
        Store.Save(devices);
        RefreshList();
        log($"Updated {editor.Result.UserPC}");
    }

    private void DeleteDevice()
    {
        var selected = UI.Selected(list);
        if (selected is null)
            return;

        if (MessageBox.Show(this, $"Delete {selected.UserPC}?", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        devices.Remove(selected);
        Store.Save(devices);
        RefreshList();
        log($"Deleted {selected.UserPC}");
    }
}

internal sealed class GliEditor : Form
{
    private readonly TextBox box = new();

    public GliEditor()
    {
        Text = "Edit GLI Text";
        ClientSize = new Size(560, 360);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        box.Dock = DockStyle.Fill;
        box.Multiline = true;
        box.ScrollBars = ScrollBars.Vertical;
        box.Font = new Font("Consolas", 10f);
        box.Text = Store.LoadGli();

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 44 };
        var saveBtn = new Button { Text = "Save", Width = 84, Height = 28, Left = 374, Top = 8 };
        var cancelBtn = new Button { Text = "Cancel", Width = 84, Height = 28, Left = 464, Top = 8, DialogResult = DialogResult.Cancel };
        saveBtn.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        cancelBtn.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

        saveBtn.Click += (_, _) =>
        {
            Store.SaveGli(box.Text);
            DialogResult = DialogResult.OK;
            Close();
        };

        footer.Controls.AddRange([saveBtn, cancelBtn]);
        Controls.Add(box);
        Controls.Add(footer);
    }
}

internal sealed class DeviceEditor : Form
{
    private readonly TextBox ipBox = new();
    private readonly TextBox tagBox = new();
    private readonly TextBox userPcBox = new();
    private readonly TextBox verBox = new();
    private readonly TextBox statusBox = new();
    private readonly TextBox userStatusBox = new();
    private readonly TextBox countryBox = new();
    private readonly TextBox osBox = new();
    private readonly TextBox accountBox = new();

    private readonly ToggleSwitch glitchToggle = new();
    private readonly ToggleSwitch selfToggle = new();
    private readonly ToggleSwitch fullSelfToggle = new();
    private readonly ToggleSwitch showLoginToggle = new();
    private readonly ToggleSwitch autoCloseLoginToggle = new();
    private readonly ComboBox winVerCombo = new();
    private readonly TextBox loginNameBox = new();
    private readonly TextBox loginPassBox = new();
    private readonly TextBox wallpaperBox = new();
    private readonly ToggleSwitch showDesktopToggle = new();
    private readonly ToggleSwitch close20sToggle = new();

    public Device Result { get; private set; } = new();

    public DeviceEditor(Device? existing)
    {
        Text = existing is null ? "Add Entry" : "Edit Entry";
        ClientSize = new Size(560, 640);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = VisualAssets.AppIcon;

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16) };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        winVerCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        winVerCombo.Items.AddRange(["Windows 11", "Windows 10", "Windows 7"]);

        var wallPanel = new Panel { Height = 26, Dock = DockStyle.Fill };
        var browseBtn = new Button { Text = "Browse...", Width = 78, Dock = DockStyle.Right };
        wallpaperBox.Dock = DockStyle.Fill;
        wallPanel.Controls.Add(wallpaperBox);
        wallPanel.Controls.Add(browseBtn);

        browseBtn.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All Files|*.*"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    wallpaperBox.Text = Store.SaveWallpaperCopy(dlg.FileName);
                }
                catch
                {
                    wallpaperBox.Text = dlg.FileName;
                }
            }
        };

        void AddRow(string label, Control ctrl)
        {
            int r = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 6)
            };
            ctrl.Margin = new Padding(0, 4, 0, 4);
            if (ctrl is TextBox or ComboBox or Panel)
                ctrl.Dock = DockStyle.Fill;
            grid.Controls.Add(lbl, 0, r);
            grid.Controls.Add(ctrl, 1, r);
        }

        AddRow("IP Address", ipBox);
        AddRow("Tag", tagBox);
        AddRow("User@PC", userPcBox);
        AddRow("Version", verBox);
        AddRow("Status", statusBox);
        AddRow("User Status", userStatusBox);
        AddRow("Country", countryBox);
        AddRow("Operating System", osBox);
        AddRow("Account Type", accountBox);
        AddRow("Glitch", glitchToggle);
        AddRow("Self", selfToggle);
        AddRow("Full Self", fullSelfToggle);
        AddRow("Show login screen", showLoginToggle);
        AddRow("Close automatically", autoCloseLoginToggle);
        AddRow("Windows version", winVerCombo);
        AddRow("Login name", loginNameBox);
        AddRow("Login password", loginPassBox);
        AddRow("Wallpaper (optional)", wallPanel);
        AddRow("Show desktop", showDesktopToggle);
        AddRow("Close after 20 seconds", close20sToggle);

        scroll.Controls.Add(grid);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 46 };
        var saveBtn = new Button { Text = "Save", Width = 86, Height = 28, Left = 368, Top = 9 };
        var cancelBtn = new Button { Text = "Cancel", Width = 86, Height = 28, Left = 460, Top = 9, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange([saveBtn, cancelBtn]);

        Controls.Add(scroll);
        Controls.Add(footer);

        Device d = existing ?? new Device
        {
            Status = "Connected",
            UserStatus = "Active",
            AccountType = "User",
            LoginWindowsVersion = "Windows 10",
            LoginPassword = "Bradon123"
        };

        ipBox.Text = d.IP;
        tagBox.Text = d.Tag;
        userPcBox.Text = d.UserPC;
        verBox.Text = d.Version;
        statusBox.Text = d.Status;
        userStatusBox.Text = d.UserStatus;
        countryBox.Text = d.Country;
        osBox.Text = d.OS;
        accountBox.Text = d.AccountType;
        glitchToggle.Checked = d.Glitch;
        selfToggle.Checked = d.SelfDesktop;
        fullSelfToggle.Checked = d.FullSelf;
        showLoginToggle.Checked = d.ShowLoginScreen;
        autoCloseLoginToggle.Checked = d.AutoCloseLogin;
        winVerCombo.SelectedItem = WallpaperStudio.NormalizeVersion(d.LoginWindowsVersion);
        loginNameBox.Text = d.LoginDisplayName;
        loginPassBox.Text = string.IsNullOrWhiteSpace(d.LoginPassword) ? "Bradon123" : d.LoginPassword;
        wallpaperBox.Text = d.LoginWallpaperPath;
        showDesktopToggle.Checked = d.ShowDesktop;
        close20sToggle.Checked = d.CloseDesktopAfter20s;

        saveBtn.Click += (_, _) =>
        {
            Result = new Device
            {
                IP = ipBox.Text.Trim(),
                Tag = tagBox.Text.Trim(),
                UserPC = userPcBox.Text.Trim(),
                Version = verBox.Text.Trim(),
                Status = statusBox.Text.Trim(),
                UserStatus = userStatusBox.Text.Trim(),
                Country = countryBox.Text.Trim(),
                OS = osBox.Text.Trim(),
                AccountType = accountBox.Text.Trim(),
                Glitch = glitchToggle.Checked,
                SelfDesktop = selfToggle.Checked,
                FullSelf = fullSelfToggle.Checked,
                ShowLoginScreen = showLoginToggle.Checked,
                AutoCloseLogin = autoCloseLoginToggle.Checked,
                LoginWindowsVersion = winVerCombo.SelectedItem?.ToString() ?? "Windows 10",
                LoginDisplayName = loginNameBox.Text.Trim(),
                LoginPassword = string.IsNullOrWhiteSpace(loginPassBox.Text) ? "Bradon123" : loginPassBox.Text,
                LoginWallpaperPath = wallpaperBox.Text.Trim(),
                ShowDesktop = showDesktopToggle.Checked,
                CloseDesktopAfter20s = close20sToggle.Checked
            };

            DialogResult = DialogResult.OK;
            Close();
        };

        AcceptButton = saveBtn;
        CancelButton = cancelBtn;
    }
}

internal sealed class InsightsWindow : Form
{
    private readonly Func<int> countProvider;
    private readonly Func<string[]> eventsProvider;
    private readonly Label summaryLabel = new();
    private readonly TextBox logBox = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1500 };

    public InsightsWindow(Func<int> countProvider, Func<string[]> eventsProvider)
    {
        this.countProvider = countProvider;
        this.eventsProvider = eventsProvider;

        Text = $"Insights - {Program.AppName}";
        ClientSize = new Size(680, 440);
        StartPosition = FormStartPosition.CenterParent;
        Icon = VisualAssets.AppIcon;

        summaryLabel.Dock = DockStyle.Top;
        summaryLabel.Height = 36;
        summaryLabel.Padding = new Padding(12, 8, 12, 6);
        summaryLabel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);

        logBox.Dock = DockStyle.Fill;
        logBox.Multiline = true;
        logBox.ReadOnly = true;
        logBox.ScrollBars = ScrollBars.Vertical;
        logBox.Font = new Font("Consolas", 9.5f);

        Controls.Add(logBox);
        Controls.Add(summaryLabel);

        timer.Tick += (_, _) => RefreshView();
        timer.Start();

        FormClosed += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
        };

        RefreshView();
    }

    private void RefreshView()
    {
        summaryLabel.Text = $"Connected entries: {countProvider()}";
        logBox.Text = string.Join(Environment.NewLine, eventsProvider());
    }
}
