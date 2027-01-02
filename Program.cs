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
    private readonly string expectedPassword;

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
    private readonly System.Windows.Forms.Timer animTimer = new();
    private readonly System.Windows.Forms.Timer delayTimer = new() { Interval = 300_000 };
    private readonly System.Windows.Forms.Timer? glitchExitTimer;
    private readonly System.Windows.Forms.Timer? loginRevealTimer;
    private readonly System.Windows.Forms.Timer? loginCloseTimer;
    private readonly System.Windows.Forms.Timer? loginLagTimer;
    private readonly System.Windows.Forms.Timer? submitLagTimer;
    private readonly System.Windows.Forms.Timer? selfRevealTimer;
    private readonly System.Windows.Forms.Timer? selfCaptureTimer;
    private readonly System.Windows.Forms.Timer? welcomeDoneTimer;
    private readonly System.Windows.Forms.Timer? desktopRevealTimer;
    private readonly System.Windows.Forms.Timer? desktopCloseTimer;
    private readonly System.Windows.Forms.Timer desktopClockTimer = new() { Interval = 15_000 };
    private readonly System.Windows.Forms.Timer powerActionTimer = new() { Interval = 1800 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Random lagRng = new();
    private readonly bool glitchMode;
    private readonly bool selfDesktopMode;
    private readonly bool showLoginMode;
    private readonly bool autoCloseLogin;
    private readonly bool showDesktopMode;
    private readonly bool closeDesktopAfter20s;
    private readonly string winVersion;
    private readonly string displayName;

    private ScreenPhase phase = ScreenPhase.Buffering;
    private ActiveFlyout flyout = ActiveFlyout.None;
    private string powerActionText = "";
    private bool powerActionRestart;

    private bool showDelayedText;
    private bool checkingPassword;
    private bool signedIn;
    private bool highContrast;
    private bool largeText;
    private bool airplaneMode;
    private string loginFeedback = "";
    private double renderedElapsed;
    private Bitmap? wallpaperCache;
    private Size wallpaperSize;
    private string? resolvedOnlineWallpaperPath;
    private Bitmap? selfFrame;
    private Rectangle selfDisconnectRect;
    private bool hoverSelfDisconnect;
    private List<DummyFileEngine.DummyEntry> desktopEntries = [];
    private readonly List<(Rectangle CellRect, Rectangle IconRect, Rectangle TextRect, string Label, Bitmap? RealIcon, string FallbackKey)> desktopLayout = [];
    private Size desktopLayoutSize;
    private int hoveredDesktopIcon = -1;
    private bool showDesktopErrorDialog;
    private Rectangle desktopDialogRect;
    private Rectangle desktopDialogOkRect;
    private Rectangle desktopDialogCloseRect;
    private bool hoverDialogOk;
    private bool hoverDialogClose;

    private readonly TextBox passwordBox = new();

    // Hit-test rectangles for reactive login buttons
    private Rectangle submitRect;
    private Rectangle netBtnRect;
    private Rectangle easeBtnRect;
    private Rectangle powerBtnRect;
    private Rectangle flyoutRect;
    private readonly List<(Rectangle Bounds, string IconKind, string Label, bool? ToggleState, Action OnClick)> flyoutItems = new();
    private int hoveredButton = -1; // 0=submit, 1=net, 2=ease, 3=power
    private int hoveredFlyoutIndex = -1;

    private const int DotCount = 5;
    private const double CycleSeconds = 5.4;
    private const double DotDelaySeconds = 0.27;
    private const double ActiveSpanSeconds = 4.1;

    public ConnectedClientWindow(Device target)
    {
        device = target;
        glitchMode = device.Glitch;
        selfDesktopMode = device.SelfDesktop;
        showLoginMode = device.ShowLoginScreen;
        autoCloseLogin = device.AutoCloseLogin;
        showDesktopMode = device.ShowDesktop;
        closeDesktopAfter20s = device.ShowDesktop && device.CloseDesktopAfter20s;
        winVersion = WallpaperStudio.NormalizeVersion(device.LoginWindowsVersion);
        displayName = string.IsNullOrWhiteSpace(device.LoginDisplayName)
            ? DeviceSeed.ExtractUser(device)
            : device.LoginDisplayName.Trim();
        expectedPassword = string.IsNullOrEmpty(device.LoginPassword)
            ? "Bradon123"
            : device.LoginPassword;

        UI.Style(
            this,
            $"{device.IP} - Connected",
            820,
            520);

        Icon = VisualAssets.ClientMonitorIcon;
        BackColor = WindowsBlue;
        ForeColor = Color.White;
        KeyPreview = true;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);
        UpdateStyles();

        ConfigurePasswordBox();

        bool laggyBuffering = glitchMode || showLoginMode;
        animTimer.Interval = laggyBuffering ? 450 : 16;
        animTimer.Tick += (_, _) =>
        {
            if (laggyBuffering)
            {
                if (lagRng.Next(5) >= 2)
                    renderedElapsed = clock.Elapsed.TotalSeconds;

                animTimer.Interval = lagRng.Next(380, 1150);
            }
            else
            {
                renderedElapsed = clock.Elapsed.TotalSeconds;
            }

            Invalidate();
        };

        delayTimer.Tick += (_, _) =>
        {
            delayTimer.Stop();
            showDelayedText = true;
            Invalidate();
        };

        powerActionTimer.Tick += (_, _) =>
        {
            powerActionTimer.Stop();
            if (IsDisposed)
                return;

            if (powerActionRestart)
                RestartWindowSession();
            else
                Close();
        };

        if (selfDesktopMode)
        {
            selfCaptureTimer = new System.Windows.Forms.Timer { Interval = glitchMode ? 450 : 120 };
            selfCaptureTimer.Tick += (_, _) =>
            {
                if (phase != ScreenPhase.SelfDesktop || IsDisposed)
                    return;

                CaptureLocalScreenFrame();
                if (glitchMode)
                    selfCaptureTimer.Interval = lagRng.Next(360, 920);
                Invalidate();
            };
        }

        if (showLoginMode)
        {
            loginRevealTimer = new System.Windows.Forms.Timer { Interval = 20_000 };
            loginRevealTimer.Tick += (_, _) =>
            {
                loginRevealTimer.Stop();
                EnterLoginScreen();
            };

            if (autoCloseLogin)
            {
                loginCloseTimer = new System.Windows.Forms.Timer { Interval = 100_000 };
                loginCloseTimer.Tick += (_, _) =>
                {
                    loginCloseTimer.Stop();
                    Application.Exit();
                };
            }

            if (selfDesktopMode || showDesktopMode)
            {
                welcomeDoneTimer = new System.Windows.Forms.Timer { Interval = 1800 };
                welcomeDoneTimer.Tick += (_, _) =>
                {
                    welcomeDoneTimer.Stop();
                    if (selfDesktopMode)
                        EnterSelfDesktop();
                    else
                        EnterSimulatedDesktop();
                };
            }

            loginLagTimer = new System.Windows.Forms.Timer { Interval = 550 };
            loginLagTimer.Tick += (_, _) =>
            {
                if (phase == ScreenPhase.PowerAction || checkingPassword || signedIn)
                {
                    if (lagRng.Next(5) >= 2)
                        renderedElapsed = clock.Elapsed.TotalSeconds;
                    loginLagTimer.Interval = lagRng.Next(340, 960);
                    Invalidate();
                }
                else
                {
                    loginLagTimer.Interval = lagRng.Next(700, 1600);
                }
            };

            submitLagTimer = new System.Windows.Forms.Timer { Interval = 700 };
            submitLagTimer.Tick += (_, _) =>
            {
                submitLagTimer.Stop();
                FinishPasswordCheck();
            };
        }
        else if (selfDesktopMode)
        {
            selfRevealTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            selfRevealTimer.Tick += (_, _) =>
            {
                selfRevealTimer.Stop();
                EnterSelfDesktop();
            };
        }
        else if (showDesktopMode)
        {
            desktopRevealTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            desktopRevealTimer.Tick += (_, _) =>
            {
                desktopRevealTimer.Stop();
                EnterSimulatedDesktop();
            };
        }
        else if (glitchMode)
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

        desktopClockTimer.Tick += (_, _) =>
        {
            if (phase == ScreenPhase.SimulatedDesktop && !IsDisposed)
                Invalidate();
        };

        if (showDesktopMode && closeDesktopAfter20s)
        {
            desktopCloseTimer = new System.Windows.Forms.Timer { Interval = 20_000 };
            desktopCloseTimer.Tick += (_, _) =>
            {
                desktopCloseTimer.Stop();
                if (!IsDisposed)
                    Close();
            };
        }

        Shown += (_, _) =>
        {
            animTimer.Start();
            delayTimer.Start();
            loginRevealTimer?.Start();
            selfRevealTimer?.Start();
            desktopRevealTimer?.Start();
            glitchExitTimer?.Start();

            if (showLoginMode || showDesktopMode)
            {
                _ = Task.Run(async () =>
                {
                    string? path = await WallpaperStudio.EnsureOnlineWallpaperFileAsync(device);
                    if (string.IsNullOrWhiteSpace(path) || IsDisposed)
                        return;

                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed)
                                return;
                            resolvedOnlineWallpaperPath = path;
                            wallpaperCache?.Dispose();
                            wallpaperCache = null;
                            if (phase == ScreenPhase.Login || phase == ScreenPhase.SimulatedDesktop)
                                Invalidate();
                        });
                    }
                    catch
                    {
                        // Ignore if window already closed
                    }
                });
            }
        };

        Resize += (_, _) =>
        {
            LayoutLoginControls();
            Invalidate();
        };

        SizeChanged += (_, _) =>
        {
            LayoutLoginControls();
            Invalidate();
        };

        KeyDown += (_, e) =>
        {
            if (phase == ScreenPhase.Sleeping)
            {
                WakeFromSleep();
                e.Handled = true;
            }
            else if (phase == ScreenPhase.Login && e.KeyCode == Keys.Escape && flyout != ActiveFlyout.None)
            {
                flyout = ActiveFlyout.None;
                RebuildFlyoutItems();
                Invalidate();
                e.Handled = true;
            }
            else if (phase == ScreenPhase.SimulatedDesktop && showDesktopErrorDialog &&
                     (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape))
            {
                Close();
                e.Handled = true;
            }
        };

        MouseClick += (_, e) => HandleLoginClick(e.Location);
        MouseMove += (_, e) => HandleLoginHover(e.Location);

        FormClosed += (_, _) =>
        {
            animTimer.Stop();
            animTimer.Dispose();
            delayTimer.Stop();
            delayTimer.Dispose();
            powerActionTimer.Stop();
            powerActionTimer.Dispose();
            glitchExitTimer?.Stop();
            glitchExitTimer?.Dispose();
            loginRevealTimer?.Stop();
            loginRevealTimer?.Dispose();
            loginCloseTimer?.Stop();
            loginCloseTimer?.Dispose();
            loginLagTimer?.Stop();
            loginLagTimer?.Dispose();
            submitLagTimer?.Stop();
            submitLagTimer?.Dispose();
            selfRevealTimer?.Stop();
            selfRevealTimer?.Dispose();
            selfCaptureTimer?.Stop();
            selfCaptureTimer?.Dispose();
            welcomeDoneTimer?.Stop();
            welcomeDoneTimer?.Dispose();
            desktopRevealTimer?.Stop();
            desktopRevealTimer?.Dispose();
            desktopCloseTimer?.Stop();
            desktopCloseTimer?.Dispose();
            desktopClockTimer.Stop();
            desktopClockTimer.Dispose();
            wallpaperCache?.Dispose();
            selfFrame?.Dispose();
        };
    }

    private void ConfigurePasswordBox()
    {
        passwordBox.Visible = false;
        passwordBox.BorderStyle = BorderStyle.None;
        passwordBox.UseSystemPasswordChar = true;
        passwordBox.PlaceholderText = "Password";
        passwordBox.MaxLength = 128;

        if (winVersion == "Windows 11")
        {
            passwordBox.BackColor = Color.FromArgb(32, 37, 46);
            passwordBox.ForeColor = Color.White;
            passwordBox.Font = new Font("Segoe UI", 10.5F);
        }
        else if (winVersion == "Windows 7")
        {
            passwordBox.BackColor = Color.White;
            passwordBox.ForeColor = Color.Black;
            passwordBox.Font = new Font("Segoe UI", 9.5F);
        }
        else
        {
            passwordBox.BackColor = Color.White;
            passwordBox.ForeColor = Color.FromArgb(30, 30, 30);
            passwordBox.Font = new Font("Segoe UI", 11F);
        }

        passwordBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BeginPasswordCheck();
            }
        };

        passwordBox.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrEmpty(loginFeedback))
            {
                loginFeedback = "";
                Invalidate();
            }
        };

        Controls.Add(passwordBox);
    }

    private void EnterLoginScreen()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        animTimer.Stop();
        delayTimer.Stop();
        phase = ScreenPhase.Login;
        flyout = ActiveFlyout.None;
        EnsureWallpaper();
        LayoutLoginControls();
        passwordBox.Text = "";
        passwordBox.Visible = true;
        passwordBox.Enabled = true;
        passwordBox.Focus();
        loginLagTimer?.Start();
        loginCloseTimer?.Stop();
        loginCloseTimer?.Start();
        Invalidate();
    }

    private void RestartWindowSession()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        phase = ScreenPhase.Buffering;
        flyout = ActiveFlyout.None;
        checkingPassword = false;
        signedIn = false;
        showDelayedText = false;
        loginFeedback = "";
        passwordBox.Visible = false;
        passwordBox.Clear();
        hoveredButton = -1;
        hoveredFlyoutIndex = -1;
        RebuildFlyoutItems();

        loginCloseTimer?.Stop();
        loginLagTimer?.Stop();
        submitLagTimer?.Stop();
        delayTimer.Stop();
        delayTimer.Start();
        animTimer.Start();
        loginRevealTimer?.Stop();
        loginRevealTimer?.Start();
        Invalidate();
    }

    private void StartPowerTransition(string text, bool isRestart)
    {
        flyout = ActiveFlyout.None;
        RebuildFlyoutItems();
        powerActionText = text;
        powerActionRestart = isRestart;
        phase = ScreenPhase.PowerAction;
        passwordBox.Visible = false;
        Cursor = Cursors.Default;
        loginLagTimer?.Start();
        powerActionTimer.Stop();
        powerActionTimer.Start();
        Invalidate();
    }

    private void EnterSleepMode()
    {
        flyout = ActiveFlyout.None;
        RebuildFlyoutItems();
        phase = ScreenPhase.Sleeping;
        passwordBox.Visible = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    private void WakeFromSleep()
    {
        if (phase != ScreenPhase.Sleeping)
            return;

        phase = ScreenPhase.Login;
        LayoutLoginControls();
        if (!signedIn)
        {
            passwordBox.Visible = true;
            passwordBox.Enabled = true;
            passwordBox.Focus();
        }
        Invalidate();
    }

    private void BeginPasswordCheck()
    {
        if (phase != ScreenPhase.Login || checkingPassword || signedIn)
            return;

        flyout = ActiveFlyout.None;
        RebuildFlyoutItems();
        checkingPassword = true;
        loginFeedback = "";
        passwordBox.Enabled = false;
        Invalidate();

        if (submitLagTimer is not null)
        {
            submitLagTimer.Interval = lagRng.Next(650, 1350);
            submitLagTimer.Start();
        }
    }

    private void FinishPasswordCheck()
    {
        if (IsDisposed)
            return;

        checkingPassword = false;

        if (passwordBox.Text == expectedPassword)
        {
            signedIn = true;
            passwordBox.Visible = false;
            loginFeedback = "Welcome";
            welcomeDoneTimer?.Start();
            Invalidate();
        }
        else
        {
            loginFeedback = "Incorrect password";
            passwordBox.Enabled = true;
            passwordBox.Clear();
            passwordBox.Focus();
            Invalidate();
        }
    }

    private void EnterSelfDesktop()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        animTimer.Stop();
        delayTimer.Stop();
        loginLagTimer?.Stop();
        phase = ScreenPhase.SelfDesktop;
        passwordBox.Visible = false;
        flyout = ActiveFlyout.None;
        CaptureLocalScreenFrame();
        selfCaptureTimer?.Start();
        Invalidate();
    }

    private void EnterSimulatedDesktop()
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        animTimer.Stop();
        delayTimer.Stop();
        loginLagTimer?.Stop();
        loginCloseTimer?.Stop();
        desktopRevealTimer?.Stop();
        phase = ScreenPhase.SimulatedDesktop;
        passwordBox.Visible = false;
        flyout = ActiveFlyout.None;
        showDesktopErrorDialog = false;
        hoverDialogOk = false;
        hoverDialogClose = false;
        desktopEntries = DummyFileEngine.BuildEntries(device);
        desktopLayoutSize = Size.Empty;
        hoveredDesktopIcon = -1;
        EnsureWallpaper();
        desktopClockTimer.Start();
        desktopCloseTimer?.Stop();
        desktopCloseTimer?.Start();
        Invalidate();
    }

    private void CaptureLocalScreenFrame()
    {
        try
        {
            var screen = Screen.PrimaryScreen;
            if (screen is null)
                return;

            Rectangle bounds = screen.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            var old = selfFrame;
            selfFrame = bmp;
            old?.Dispose();
        }
        catch
        {
            // Ignore transient capture errors
        }
    }

    private void HandleLoginClick(Point pt)
    {
        if (phase == ScreenPhase.SimulatedDesktop)
        {
            if (!showDesktopErrorDialog)
            {
                showDesktopErrorDialog = true;
                hoverDialogOk = false;
                hoverDialogClose = false;
                Invalidate();
                return;
            }

            if (desktopDialogOkRect.Contains(pt) || desktopDialogCloseRect.Contains(pt))
                Close();
            return;
        }

        if (phase == ScreenPhase.SelfDesktop)
        {
            if (selfDisconnectRect.Contains(pt))
                Close();
            return;
        }

        if (phase == ScreenPhase.Sleeping)
        {
            WakeFromSleep();
            return;
        }

        if (phase != ScreenPhase.Login)
            return;

        // Check active flyout item click first
        if (flyout != ActiveFlyout.None)
        {
            for (int i = 0; i < flyoutItems.Count; i++)
            {
                if (flyoutItems[i].Bounds.Contains(pt))
                {
                    flyoutItems[i].OnClick();
                    return;
                }
            }
        }

        if (!checkingPassword && !signedIn && submitRect.Contains(pt))
        {
            BeginPasswordCheck();
            return;
        }

        if (!netBtnRect.IsEmpty && netBtnRect.Contains(pt))
        {
            flyout = flyout == ActiveFlyout.Network ? ActiveFlyout.None : ActiveFlyout.Network;
            RebuildFlyoutItems();
            Invalidate();
            return;
        }

        if (!easeBtnRect.IsEmpty && easeBtnRect.Contains(pt))
        {
            flyout = flyout == ActiveFlyout.EaseOfAccess ? ActiveFlyout.None : ActiveFlyout.EaseOfAccess;
            RebuildFlyoutItems();
            Invalidate();
            return;
        }

        if (!powerBtnRect.IsEmpty && powerBtnRect.Contains(pt))
        {
            flyout = flyout == ActiveFlyout.Power ? ActiveFlyout.None : ActiveFlyout.Power;
            RebuildFlyoutItems();
            Invalidate();
            return;
        }

        if (flyout != ActiveFlyout.None && !flyoutRect.Contains(pt))
        {
            flyout = ActiveFlyout.None;
            RebuildFlyoutItems();
            Invalidate();
        }
    }

    private void HandleLoginHover(Point pt)
    {
        if (phase == ScreenPhase.SimulatedDesktop)
        {
            if (showDesktopErrorDialog)
            {
                bool hovOk = desktopDialogOkRect.Contains(pt);
                bool hovX = desktopDialogCloseRect.Contains(pt);
                Cursor = (hovOk || hovX) ? Cursors.Hand : Cursors.Default;
                if (hovOk != hoverDialogOk || hovX != hoverDialogClose)
                {
                    hoverDialogOk = hovOk;
                    hoverDialogClose = hovX;
                    Invalidate();
                }
            }
            else
            {
                int prev = hoveredDesktopIcon;
                hoveredDesktopIcon = -1;
                for (int i = 0; i < desktopLayout.Count; i++)
                {
                    if (desktopLayout[i].CellRect.Contains(pt))
                    {
                        hoveredDesktopIcon = i;
                        break;
                    }
                }
                Cursor = Cursors.Default;
                if (prev != hoveredDesktopIcon)
                    Invalidate();
            }
            return;
        }

        if (phase == ScreenPhase.SelfDesktop)
        {
            bool hov = selfDisconnectRect.Contains(pt);
            Cursor = hov ? Cursors.Hand : Cursors.Default;
            if (hov != hoverSelfDisconnect)
            {
                hoverSelfDisconnect = hov;
                Invalidate();
            }
            return;
        }

        if (phase != ScreenPhase.Login)
        {
            Cursor = phase == ScreenPhase.Sleeping ? Cursors.Hand : Cursors.Default;
            return;
        }

        int prevBtn = hoveredButton;
        int prevFly = hoveredFlyoutIndex;

        hoveredButton = -1;
        hoveredFlyoutIndex = -1;

        if (flyout != ActiveFlyout.None)
        {
            for (int i = 0; i < flyoutItems.Count; i++)
            {
                if (flyoutItems[i].Bounds.Contains(pt))
                {
                    hoveredFlyoutIndex = i;
                    break;
                }
            }
        }

        if (hoveredFlyoutIndex == -1)
        {
            if (!checkingPassword && !signedIn && submitRect.Contains(pt))
                hoveredButton = 0;
            else if (!netBtnRect.IsEmpty && netBtnRect.Contains(pt))
                hoveredButton = 1;
            else if (!easeBtnRect.IsEmpty && easeBtnRect.Contains(pt))
                hoveredButton = 2;
            else if (!powerBtnRect.IsEmpty && powerBtnRect.Contains(pt))
                hoveredButton = 3;
        }

        Cursor = (hoveredButton != -1 || hoveredFlyoutIndex != -1) ? Cursors.Hand : Cursors.Default;

        if (prevBtn != hoveredButton || prevFly != hoveredFlyoutIndex)
            Invalidate();
    }

    private void EnsureWallpaper()
    {
        int w = Math.Max(640, ClientSize.Width);
        int h = Math.Max(400, ClientSize.Height);
        if (wallpaperCache is not null && wallpaperSize.Width == w && wallpaperSize.Height == h)
            return;

        wallpaperCache?.Dispose();
        wallpaperCache = WallpaperStudio.CreateForDevice(device, w, h, resolvedOnlineWallpaperPath);
        wallpaperSize = new Size(w, h);
    }

    private void LayoutLoginControls()
    {
        if (phase != ScreenPhase.Login)
            return;

        int w = ClientSize.Width;
        int h = ClientSize.Height;

        if (winVersion == "Windows 7")
        {
            int boxW = 216;
            int boxH = 26;
            int totalW = boxW + 6 + 26;
            int x = (w - totalW) / 2;
            int y = (int)(h * 0.56f);

            passwordBox.SetBounds(x + 6, y + 4, boxW - 12, boxH - 8);
            submitRect = new Rectangle(x + boxW + 6, y, 26, boxH);
            netBtnRect = Rectangle.Empty;
            easeBtnRect = new Rectangle(22, h - 46, 30, 26);
            powerBtnRect = new Rectangle(w - 72, h - 46, 50, 26);
        }
        else if (winVersion == "Windows 11")
        {
            int boxW = 286;
            int boxH = 36;
            int x = (w - boxW) / 2;
            int y = (int)(h * 0.58f);

            passwordBox.SetBounds(x + 12, y + 7, boxW - 48, boxH - 14);
            submitRect = new Rectangle(x + boxW - 34, y + 2, 32, boxH - 4);
            netBtnRect = new Rectangle(w - 122, h - 50, 32, 32);
            easeBtnRect = new Rectangle(w - 86, h - 50, 32, 32);
            powerBtnRect = new Rectangle(w - 50, h - 50, 32, 32);
        }
        else
        {
            int boxW = 248;
            int boxH = 34;
            int totalW = boxW + 34;
            int x = (w - totalW) / 2;
            int y = (int)(h * 0.59f);

            passwordBox.SetBounds(x + 8, y + 6, boxW - 16, boxH - 12);
            submitRect = new Rectangle(x + boxW, y, 34, boxH);
            netBtnRect = new Rectangle(w - 122, h - 50, 32, 32);
            easeBtnRect = new Rectangle(w - 86, h - 50, 32, 32);
            powerBtnRect = new Rectangle(w - 50, h - 50, 32, 32);
        }

        RebuildFlyoutItems();
    }

    private void RebuildFlyoutItems()
    {
        flyoutItems.Clear();
        flyoutRect = Rectangle.Empty;
        hoveredFlyoutIndex = -1;

        if (flyout == ActiveFlyout.None || phase != ScreenPhase.Login)
            return;

        int w = ClientSize.Width;

        if (flyout == ActiveFlyout.Power)
        {
            int fw = 164;
            int itemH = 36;
            int fh = itemH * 3 + 12;
            int fx = Math.Clamp(powerBtnRect.Right - fw, 12, w - fw - 12);
            int fy = powerBtnRect.Top - fh - 8;
            flyoutRect = new Rectangle(fx, fy, fw, fh);

            flyoutItems.Add((new Rectangle(fx + 6, fy + 6, fw - 12, itemH), "sleep", "Sleep", null, EnterSleepMode));
            flyoutItems.Add((new Rectangle(fx + 6, fy + 6 + itemH, fw - 12, itemH), "shutdown", "Shut down", null, () => StartPowerTransition("Shutting down", false)));
            flyoutItems.Add((new Rectangle(fx + 6, fy + 6 + itemH * 2, fw - 12, itemH), "restart", "Restart", null, () => StartPowerTransition("Restarting", true)));
        }
        else if (flyout == ActiveFlyout.EaseOfAccess)
        {
            int fw = 232;
            int itemH = 38;
            int fh = itemH * 2 + 12;
            int fx = winVersion == "Windows 7"
                ? easeBtnRect.Left
                : Math.Clamp(easeBtnRect.Right - fw, 12, w - fw - 12);
            int fy = easeBtnRect.Top - fh - 8;
            flyoutRect = new Rectangle(fx, fy, fw, fh);

            flyoutItems.Add((
                new Rectangle(fx + 6, fy + 6, fw - 12, itemH),
                "contrast",
                "High contrast",
                highContrast,
                () => { highContrast = !highContrast; RebuildFlyoutItems(); Invalidate(); }));

            flyoutItems.Add((
                new Rectangle(fx + 6, fy + 6 + itemH, fw - 12, itemH),
                "largetext",
                "Large text",
                largeText,
                () => { largeText = !largeText; RebuildFlyoutItems(); Invalidate(); }));
        }
        else if (flyout == ActiveFlyout.Network)
        {
            int fw = 252;
            int fh = 110;
            int fx = Math.Clamp(netBtnRect.Right - fw, 12, w - fw - 12);
            int fy = netBtnRect.Top - fh - 8;
            flyoutRect = new Rectangle(fx, fy, fw, fh);

            flyoutItems.Add((
                new Rectangle(fx + 6, fy + fh - 42, fw - 12, 36),
                "airplane",
                "Airplane mode",
                airplaneMode,
                () => { airplaneMode = !airplaneMode; RebuildFlyoutItems(); Invalidate(); }));
        }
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

        switch (phase)
        {
            case ScreenPhase.Buffering:
                PaintBufferingScreen(g, "Connecting.. Please wait", showDelayedText);
                break;

            case ScreenPhase.PowerAction:
                PaintBufferingScreen(g, powerActionText, false);
                break;

            case ScreenPhase.Sleeping:
                g.Clear(Color.Black);
                using (var f = new Font("Segoe UI", 10F))
                using (var br = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                {
                    const string hint = "Display asleep — click or press any key to wake";
                    SizeF s = g.MeasureString(hint, f);
                    g.DrawString(hint, f, br, (ClientSize.Width - s.Width) / 2f, ClientSize.Height - 42);
                }
                break;

            case ScreenPhase.SelfDesktop:
                PaintSelfDesktop(g);
                break;

            case ScreenPhase.SimulatedDesktop:
                PaintSimulatedDesktop(g);
                break;

            default:
                PaintLoginScreen(g);
                break;
        }
    }

    private void RebuildDesktopLayout(int w, int h, int taskbarH)
    {
        if (desktopLayoutSize.Width == w && desktopLayoutSize.Height == h && desktopLayout.Count > 0)
            return;

        desktopLayout.Clear();
        desktopLayoutSize = new Size(w, h);

        int usableH = Math.Max(90, h - taskbarH);
        const int cellW = 78;
        const int cellH = 88;
        const int padX = 10;
        const int padY = 10;

        int cols = Math.Max(1, (w - padX * 2) / cellW);
        int rows = Math.Max(1, (usableH - padY * 2) / cellH);

        // Always keep icons cleanly aligned on the LEFT side (column 0, then column 1, etc.)
        // with crisp native 32x32 icon rendering (zero blurry upscaling)
        int index = 0;
        void AddNextLeft(string label, Bitmap? realIcon, string fallbackKey)
        {
            int col = index / rows;
            int row = index % rows;
            if (col >= cols)
                return;

            int cx = padX + col * cellW;
            int cy = padY + row * cellH;
            var cell = new Rectangle(cx, cy, cellW - 4, cellH - 6);
            var icon = new Rectangle(cx + (cell.Width - 32) / 2, cy + 7, 32, 32);
            var text = new Rectangle(cx + 2, cy + 43, cell.Width - 4, 36);
            desktopLayout.Add((cell, icon, text, label, realIcon, fallbackKey));
            index++;
        }

        AddNextLeft("Recycle Bin", RealWindowsIcons.GetRecycleBin(), "folder");
        AddNextLeft("This PC", RealWindowsIcons.GetThisPC(), "folder");

        foreach (var entry in desktopEntries)
            AddNextLeft(entry.Name, RealWindowsIcons.GetForEntry(entry), entry.IconKey);
    }

    private void PaintSimulatedDesktop(Graphics g)
    {
        EnsureWallpaper();

        int w = ClientSize.Width;
        int h = ClientSize.Height;

        if (wallpaperCache is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(wallpaperCache, 0, 0, w, h);
        }
        else
        {
            g.Clear(WindowsBlue);
        }

        int taskbarH = winVersion == "Windows 11" ? 48 : 40;
        RebuildDesktopLayout(w, h, taskbarH);

        using var labelFont = new Font("Segoe UI", 8.25F, FontStyle.Regular);
        using var labelSf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter
        };
        using var shadowBr = new SolidBrush(Color.FromArgb(215, 0, 0, 0));

        for (int i = 0; i < desktopLayout.Count; i++)
        {
            var item = desktopLayout[i];

            // Real OS-matched Windows hover selection tile
            if (i == hoveredDesktopIcon && !showDesktopErrorDialog)
            {
                if (winVersion == "Windows 11")
                {
                    using var hp = RoundedRect(item.CellRect, 4);
                    using var hb = new SolidBrush(Color.FromArgb(62, 255, 255, 255));
                    using var hpen = new Pen(Color.FromArgb(145, 255, 255, 255), 1f);
                    g.FillPath(hb, hp);
                    g.DrawPath(hpen, hp);
                }
                else if (winVersion == "Windows 7")
                {
                    using var hp = RoundedRect(item.CellRect, 3);
                    using var hb = new LinearGradientBrush(
                        item.CellRect,
                        Color.FromArgb(88, 220, 240, 255),
                        Color.FromArgb(52, 160, 208, 250),
                        LinearGradientMode.Vertical);
                    using var hpen = new Pen(Color.FromArgb(175, 195, 228, 255), 1f);
                    g.FillPath(hb, hp);
                    g.DrawPath(hpen, hp);
                }
                else
                {
                    using var hb = new SolidBrush(Color.FromArgb(58, 255, 255, 255));
                    using var hpen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f);
                    g.FillRectangle(hb, item.CellRect);
                    g.DrawRectangle(hpen, item.CellRect);
                }
            }

            // Draw pixel-perfect 32x32 native Windows Shell icon
            Image? iconImg = item.RealIcon;
            if (iconImg is null)
            {
                iconImg = VisualAssets.FileIcons.Images.ContainsKey(item.FallbackKey)
                    ? VisualAssets.FileIcons.Images[item.FallbackKey]
                    : VisualAssets.FileIcons.Images["txt"];
            }

            if (iconImg is not null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(iconImg, item.IconRect);
            }

            // Authentic soft multi-point Windows desktop drop-shadow text
            using (var softShadow = new SolidBrush(Color.FromArgb(135, 0, 0, 0)))
            {
                g.DrawString(item.Label, labelFont, softShadow, new Rectangle(item.TextRect.X - 1, item.TextRect.Y + 1, item.TextRect.Width, item.TextRect.Height), labelSf);
                g.DrawString(item.Label, labelFont, softShadow, new Rectangle(item.TextRect.X + 1, item.TextRect.Y, item.TextRect.Width, item.TextRect.Height), labelSf);
            }
            g.DrawString(item.Label, labelFont, shadowBr, new Rectangle(item.TextRect.X + 1, item.TextRect.Y + 1, item.TextRect.Width, item.TextRect.Height), labelSf);
            g.DrawString(item.Label, labelFont, shadowBr, new Rectangle(item.TextRect.X, item.TextRect.Y + 1, item.TextRect.Width, item.TextRect.Height), labelSf);
            g.DrawString(item.Label, labelFont, Brushes.White, item.TextRect, labelSf);
        }

        PaintSimulatedTaskbar(g, w, h, taskbarH);

        if (showDesktopErrorDialog)
            PaintDesktopErrorDialog(g, w, h);
    }

    private void PaintSimulatedTaskbar(Graphics g, int w, int h, int taskbarH)
    {
        int ty = h - taskbarH;
        DateTime localNow = CountryTime.GetLocalTime(device.Country);
        string timeText = localNow.ToString("h:mm tt");
        string dateText = localNow.ToString("M/d/yyyy");
        var explorerIcon = RealWindowsIcons.GetExplorer();
        var browserIcon = RealWindowsIcons.GetBrowser();
        var psIcon = RealWindowsIcons.GetPowerShell();
        var notepadIcon = RealWindowsIcons.GetNotepad();
        var wRng = DeviceSeed.CreateRandom(device, "weather-display");
        int tempC = wRng.Next(14, 33);
        string[] conditions = ["Mostly sunny", "Partly cloudy", "Clear", "Fair"];
        string condText = conditions[wRng.Next(conditions.Length)];

        if (winVersion == "Windows 11")
        {
            // Dark Mica / Acrylic frosted taskbar
            using (var bg = new SolidBrush(Color.FromArgb(236, 28, 30, 34)))
                g.FillRectangle(bg, 0, ty, w, taskbarH);
            using (var topLine = new Pen(Color.FromArgb(52, 255, 255, 255)))
                g.DrawLine(topLine, 0, ty, w, ty);

            // Left Widgets Weather indicator
            if (w >= 640)
            {
                using var sunBr = new SolidBrush(Color.FromArgb(250, 204, 21));
                g.FillEllipse(sunBr, 16, ty + 14, 14, 14);
                using var cloudBr = new SolidBrush(Color.FromArgb(230, 240, 250));
                g.FillEllipse(cloudBr, 14, ty + 20, 14, 9);
                g.FillEllipse(cloudBr, 21, ty + 18, 12, 11);

                using var wFont = new Font("Segoe UI", 8.2F, FontStyle.Regular);
                using var wSub = new Font("Segoe UI", 7.3F, FontStyle.Regular);
                g.DrawString($"{tempC}°C", wFont, Brushes.White, 38, ty + 10);
                using var dimBr = new SolidBrush(Color.FromArgb(190, 200, 215));
                g.DrawString(condText, wSub, dimBr, 38, ty + 24);
            }

            // Centered Win11 Start + Search pill + Task View + real OS pinned icons
            int searchW = w >= 720 ? 156 : 0;
            int totalCenterW = 38 + (searchW > 0 ? searchW + 10 : 36) + 36 + 40 * 4;
            int gx = (w - totalCenterW) / 2;
            int iy = ty + (taskbarH - 22) / 2;

            // Pixel-perfect Windows 11 4-pane gradient blue Start logo
            Rectangle startBox = new Rectangle(gx + 8, iy + 1, 20, 20);
            using (var startGrad = new LinearGradientBrush(
                startBox,
                Color.FromArgb(96, 205, 255),
                Color.FromArgb(0, 120, 212),
                LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(startGrad, startBox.X, startBox.Y, 9, 9);
                g.FillRectangle(startGrad, startBox.X + 11, startBox.Y, 9, 9);
                g.FillRectangle(startGrad, startBox.X, startBox.Y + 11, 9, 9);
                g.FillRectangle(startGrad, startBox.X + 11, startBox.Y + 11, 9, 9);
            }
            gx += 38;

            // Rounded Search pill
            if (searchW > 0)
            {
                Rectangle pill = new Rectangle(gx, ty + 9, searchW, 30);
                using (var pp = RoundedRect(pill, 15))
                using (var pb = new SolidBrush(Color.FromArgb(56, 60, 68)))
                using (var ppen = new Pen(Color.FromArgb(72, 255, 255, 255), 1f))
                {
                    g.FillPath(pb, pp);
                    g.DrawPath(ppen, pp);
                }
                TryDrawNativeIcon(g, "\uE721", pill.X + 17f, pill.Y + 15f, 13f, Color.FromArgb(220, 226, 234), true);
                using var sf = new Font("Segoe UI", 8.8F);
                using var sb = new SolidBrush(Color.FromArgb(205, 212, 222));
                g.DrawString("Search", sf, sb, pill.X + 30, pill.Y + 7);
                gx += searchW + 10;
            }
            else
            {
                TryDrawNativeIcon(g, "\uE721", gx + 16f, ty + taskbarH / 2f, 16f, Color.White, true);
                gx += 36;
            }

            // Task View icon
            using (var tvPen = new Pen(Color.FromArgb(220, 226, 234), 1.4f))
            {
                g.DrawRectangle(tvPen, gx + 8, iy + 5, 11, 10);
                using var tvFill = new SolidBrush(Color.FromArgb(28, 30, 34));
                g.FillRectangle(tvFill, gx + 13, iy + 9, 11, 10);
                g.DrawRectangle(tvPen, gx + 13, iy + 9, 11, 10);
            }
            gx += 36;

            // Real pinned Windows icons (Explorer with active Win11 tile, Edge, PowerShell)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (explorerIcon is not null)
            {
                Rectangle actTile = new Rectangle(gx + 1, ty + 4, 36, taskbarH - 8);
                using (var ap = RoundedRect(actTile, 4))
                using (var ab = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                    g.FillPath(ab, ap);
                g.DrawImage(explorerIcon, gx + 7, ty + 11, 24, 24);
                using var actBr = new SolidBrush(Color.FromArgb(96, 205, 255));
                g.FillRectangle(actBr, gx + 12, h - 6, 14, 3);
            }
            gx += 40;
            if (browserIcon is not null)
                g.DrawImage(browserIcon, gx + 7, ty + 11, 24, 24);
            gx += 40;
            if (psIcon is not null)
                g.DrawImage(psIcon, gx + 7, ty + 11, 24, 24);
            gx += 40;
            if (notepadIcon is not null)
                g.DrawImage(notepadIcon, gx + 7, ty + 11, 24, 24);

            // Right system tray (chevron, quick-settings cluster, right-aligned country clock)
            float midY = ty + taskbarH / 2f;
            TryDrawNativeIcon(g, "\uE70E", w - 186f, midY, 11f, Color.FromArgb(220, 226, 234), true);

            Rectangle qsPill = new Rectangle(w - 170, ty + 7, 72, taskbarH - 14);
            using (var qp = RoundedRect(qsPill, 4))
            using (var qb = new SolidBrush(Color.FromArgb(18, 255, 255, 255)))
                g.FillPath(qb, qp);
            TryDrawNativeIcon(g, "\uE701", w - 156f, midY, 14f, Color.White, true);
            TryDrawNativeIcon(g, "\uE767", w - 134f, midY, 14f, Color.White, true);
            TryDrawNativeIcon(g, "\uE83F", w - 112f, midY, 14f, Color.White, true);

            Rectangle clockRect = new Rectangle(w - 94, ty + 6, 72, taskbarH - 12);
            using (var trayFont = new Font("Segoe UI", 8.0F))
            using (var traySf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString($"{timeText}\n{dateText}", trayFont, Brushes.White, clockRect, traySf);

            TryDrawNativeIcon(g, "\uE91C", w - 14f, midY, 13f, Color.FromArgb(215, 222, 232), true);
        }
        else if (winVersion == "Windows 7")
        {
            // Glossy Windows 7 Aero Glass taskbar
            using (var bg = new LinearGradientBrush(
                new Rectangle(0, ty, w, taskbarH),
                Color.FromArgb(214, 46, 86, 132),
                Color.FromArgb(238, 14, 30, 54),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, 0, ty, w, taskbarH);
            }
            using (var sheen = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                g.FillRectangle(sheen, 0, ty + 1, w, taskbarH / 2 - 2);
            using (var topOuter = new Pen(Color.FromArgb(195, 20, 40, 68)))
                g.DrawLine(topOuter, 0, ty, w, ty);
            using (var topInner = new Pen(Color.FromArgb(160, 205, 232, 255)))
                g.DrawLine(topInner, 0, ty + 1, w, ty + 1);

            // Windows 7 Glossy Start Orb
            Rectangle orb = new Rectangle(7, ty + 2, 36, 36);
            using (var orbBg = new LinearGradientBrush(orb, Color.FromArgb(88, 184, 248), Color.FromArgb(12, 54, 114), LinearGradientMode.Vertical))
                g.FillEllipse(orbBg, orb);
            using (var orbGlow = new SolidBrush(Color.FromArgb(80, 255, 255, 255)))
                g.FillEllipse(orbGlow, orb.X + 4, orb.Y + 2, orb.Width - 8, 14);
            using (var orbRim = new Pen(Color.FromArgb(215, 215, 238, 255), 1.3f))
                g.DrawEllipse(orbRim, orb);

            // Classic 4-color Windows 7 flag inside orb
            using (var rBr = new SolidBrush(Color.FromArgb(242, 80, 34)))
                g.FillRectangle(rBr, orb.X + 10, orb.Y + 10, 7, 7);
            using (var gBr = new SolidBrush(Color.FromArgb(127, 186, 0)))
                g.FillRectangle(gBr, orb.X + 19, orb.Y + 10, 7, 7);
            using (var bBr = new SolidBrush(Color.FromArgb(0, 164, 239)))
                g.FillRectangle(bBr, orb.X + 10, orb.Y + 19, 7, 7);
            using (var yBr = new SolidBrush(Color.FromArgb(255, 185, 0)))
                g.FillRectangle(yBr, orb.X + 19, orb.Y + 19, 7, 7);

            // Pinned Aero glass buttons with real OS icons
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            int px = 56;
            foreach (var appIco in new[] { browserIcon, explorerIcon, notepadIcon, psIcon })
            {
                if (appIco is null)
                    continue;
                Rectangle slot = new Rectangle(px, ty + 3, 44, taskbarH - 6);
                using (var sp = RoundedRect(slot, 3))
                using (var sb = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                using (var spen = new Pen(Color.FromArgb(85, 255, 255, 255)))
                {
                    g.FillPath(sb, sp);
                    g.DrawPath(spen, sp);
                }
                g.DrawImage(appIco, px + 10, ty + 8, 24, 24);
                px += 50;
            }

            // Tray + Show Desktop Aero glass button
            float midY = ty + taskbarH / 2f;
            TryDrawNativeIcon(g, "\uE70E", w - 144f, midY, 10f, Color.White, false);
            TryDrawNativeIcon(g, "\uE701", w - 122f, midY, 13f, Color.White, false);
            TryDrawNativeIcon(g, "\uE767", w - 102f, midY, 13f, Color.White, false);

            Rectangle clockRect = new Rectangle(w - 88, ty + 4, 70, taskbarH - 8);
            using (var trayFont = new Font("Segoe UI", 8.0F))
            using (var traySf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString($"{timeText}\n{dateText}", trayFont, Brushes.White, clockRect, traySf);

            Rectangle peek = new Rectangle(w - 14, ty + 1, 14, taskbarH - 1);
            using (var pb = new SolidBrush(Color.FromArgb(48, 255, 255, 255)))
                g.FillRectangle(pb, peek);
            using (var pp = new Pen(Color.FromArgb(135, 220, 240, 255)))
                g.DrawRectangle(pp, peek);
        }
        else
        {
            // Pixel-perfect Windows 10 taskbar
            using (var bg = new SolidBrush(Color.FromArgb(245, 16, 16, 16)))
                g.FillRectangle(bg, 0, ty, w, taskbarH);
            using (var topLine = new Pen(Color.FromArgb(35, 255, 255, 255)))
                g.DrawLine(topLine, 0, ty, w, ty);

            // Real perspective-angled Windows 10 Start logo
            using (var wBr = new SolidBrush(Color.White))
            {
                PointF[] tl = [new(13, ty + 13.5f), new(20.5f, ty + 12.4f), new(20.5f, ty + 19.3f), new(13, ty + 19.3f)];
                PointF[] tr = [new(21.8f, ty + 12.2f), new(30.5f, ty + 11f), new(30.5f, ty + 19.3f), new(21.8f, ty + 19.3f)];
                PointF[] bl = [new(13, ty + 20.6f), new(20.5f, ty + 20.6f), new(20.5f, ty + 27.5f), new(13, ty + 26.4f)];
                PointF[] br = [new(21.8f, ty + 20.6f), new(30.5f, ty + 20.6f), new(30.5f, ty + 28.9f), new(21.8f, ty + 27.7f)];
                g.FillPolygon(wBr, tl);
                g.FillPolygon(wBr, tr);
                g.FillPolygon(wBr, bl);
                g.FillPolygon(wBr, br);
            }

            // Crisp white Windows 10 search box
            int sw = Math.Min(235, Math.Max(120, w / 4));
            Rectangle searchBox = new Rectangle(46, ty + 1, sw, taskbarH - 2);
            g.FillRectangle(Brushes.White, searchBox);
            using (var sbPen = new Pen(Color.FromArgb(210, 210, 210)))
                g.DrawRectangle(sbPen, searchBox);
            TryDrawNativeIcon(g, "\uE721", searchBox.X + 18f, ty + taskbarH / 2f, 14f, Color.FromArgb(40, 40, 40), false);
            using (var sf = new Font("Segoe UI", 9.0F))
            using (var sb = new SolidBrush(Color.FromArgb(72, 72, 72)))
                g.DrawString("Type here to search", sf, sb, searchBox.X + 34, ty + 11);

            // Real pinned Windows 10 icons (Edge, File Explorer with active highlight, PowerShell)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            int px = searchBox.Right + 14;
            if (browserIcon is not null)
                g.DrawImage(browserIcon, px, ty + 8, 24, 24);
            px += 42;
            if (explorerIcon is not null)
            {
                using var actBg = new SolidBrush(Color.FromArgb(30, 255, 255, 255));
                g.FillRectangle(actBg, px - 8, ty + 1, 40, taskbarH - 1);
                g.DrawImage(explorerIcon, px, ty + 8, 24, 24);
                using var activeLine = new SolidBrush(Color.FromArgb(118, 185, 237));
                g.FillRectangle(activeLine, px - 8, h - 2, 40, 2);
            }
            px += 42;
            if (psIcon is not null)
                g.DrawImage(psIcon, px, ty + 8, 24, 24);
            px += 42;
            if (notepadIcon is not null)
                g.DrawImage(notepadIcon, px, ty + 8, 24, 24);

            // Right system tray: optional Weather pill + chevron, wifi, volume, ENG, country clock, Action Center, Show Desktop
            float midY = ty + taskbarH / 2f;
            if (w >= 760)
            {
                using var sunBr = new SolidBrush(Color.FromArgb(250, 204, 21));
                g.FillEllipse(sunBr, w - 314, ty + 12, 12, 12);
                using var cloudBr = new SolidBrush(Color.FromArgb(230, 240, 250));
                g.FillEllipse(cloudBr, w - 316, ty + 18, 12, 8);
                using var wf = new Font("Segoe UI", 8.2F);
                g.DrawString($"{tempC}°C {condText}", wf, Brushes.White, w - 298, ty + 12);
            }

            TryDrawNativeIcon(g, "\uE70E", w - 208f, midY, 10f, Color.White, false);
            TryDrawNativeIcon(g, "\uE701", w - 186f, midY, 14f, Color.White, false);
            TryDrawNativeIcon(g, "\uE767", w - 164f, midY, 14f, Color.White, false);

            using (var langFont = new Font("Segoe UI", 8.0F))
            using (var langSf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("ENG", langFont, Brushes.White, new Rectangle(w - 148, ty, 32, taskbarH), langSf);

            Rectangle clockRect = new Rectangle(w - 116, ty + 4, 72, taskbarH - 8);
            using (var trayFont = new Font("Segoe UI", 8.0F))
            using (var traySf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString($"{timeText}\n{dateText}", trayFont, Brushes.White, clockRect, traySf);

            TryDrawNativeIcon(g, "\uE91C", w - 28f, midY, 14f, Color.White, false);

            // Classic Windows 10 Show Desktop vertical divider line
            using var peekLine = new Pen(Color.FromArgb(95, 255, 255, 255));
            g.DrawLine(peekLine, w - 6, ty + 1, w - 6, h - 1);
        }
    }

    private void PaintDesktopErrorDialog(Graphics g, int w, int h)
    {
        using (var dim = new SolidBrush(Color.FromArgb(65, 0, 0, 0)))
            g.FillRectangle(dim, 0, 0, w, h);

        int dw = Math.Min(402, w - 40);
        int dh = 156;
        int dx = (w - dw) / 2;
        int dy = (h - dh) / 2;
        desktopDialogRect = new Rectangle(dx, dy, dw, dh);
        bool isWin11 = winVersion == "Windows 11";
        bool isWin7 = winVersion == "Windows 7";

        // Authentic soft window shadow
        for (int s = 6; s >= 1; s--)
        {
            using var sh = new SolidBrush(Color.FromArgb(14, 0, 0, 0));
            if (isWin11)
            {
                using var sp = RoundedRect(new Rectangle(dx - s / 2, dy + s, dw + s, dh + s / 2), 8);
                g.FillPath(sh, sp);
            }
            else
            {
                g.FillRectangle(sh, dx - s / 2, dy + s, dw + s, dh + s / 2);
            }
        }

        // Main white dialog body
        if (isWin11)
        {
            using var bodyPath = RoundedRect(desktopDialogRect, 8);
            g.FillPath(Brushes.White, bodyPath);
        }
        else
        {
            g.FillRectangle(Brushes.White, desktopDialogRect);
        }

        // Windows 7 Aero blue glass title bar
        if (isWin7)
        {
            Rectangle tb = new Rectangle(dx, dy, dw, 30);
            using var aero = new LinearGradientBrush(tb, Color.FromArgb(205, 228, 248), Color.FromArgb(168, 206, 238), LinearGradientMode.Vertical);
            g.FillRectangle(aero, tb);
        }

        // Footer bar
        Rectangle footerRect = new Rectangle(dx + 1, dy + dh - 48, dw - 2, 47);
        using (var footerBr = new SolidBrush(Color.FromArgb(240, 240, 240)))
            g.FillRectangle(footerBr, footerRect);
        using (var divPen = new Pen(Color.FromArgb(223, 223, 223)))
            g.DrawLine(divPen, dx + 1, footerRect.Top, dx + dw - 1, footerRect.Top);

        // Title bar text
        using (var titleFont = new Font("Segoe UI", 9.2F, FontStyle.Regular))
            g.DrawString("Windows", titleFont, Brushes.Black, dx + 12, dy + 8);

        // Close 'X' button
        desktopDialogCloseRect = new Rectangle(dx + dw - 38, dy + 1, 37, 29);
        if (hoverDialogClose)
        {
            using var redBr = new SolidBrush(Color.FromArgb(232, 17, 35));
            g.FillRectangle(redBr, desktopDialogCloseRect);
        }
        using (var xPen = new Pen(hoverDialogClose ? Color.White : Color.FromArgb(75, 75, 75), 1.25f))
        {
            int cx = desktopDialogCloseRect.X + desktopDialogCloseRect.Width / 2;
            int cy = desktopDialogCloseRect.Y + desktopDialogCloseRect.Height / 2;
            g.DrawLine(xPen, cx - 4, cy - 4, cx + 4, cy + 4);
            g.DrawLine(xPen, cx + 4, cy - 4, cx - 4, cy + 4);
        }

        // Real native Windows SystemIcons.Error icon
        Rectangle errIcon = new Rectangle(dx + 22, dy + 50, 32, 32);
        var realErr = RealWindowsIcons.GetSystemErrorIcon();
        if (realErr is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(realErr, errIcon);
        }
        else
        {
            using var errBr = new SolidBrush(Color.FromArgb(216, 40, 40));
            g.FillEllipse(errBr, errIcon);
        }

        // Exact requested message text
        Rectangle msgRect = new Rectangle(errIcon.Right + 16, dy + 46, dw - (errIcon.Right - dx) - 28, 46);
        using (var msgFont = new Font("Segoe UI", 9.6F, FontStyle.Regular))
        using (var msgSf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            g.DrawString("Unexpected external activity detected", msgFont, Brushes.Black, msgRect, msgSf);

        // Authentic Windows OK button
        desktopDialogOkRect = new Rectangle(dx + dw - 96, dy + dh - 36, 82, 26);
        if (isWin11)
        {
            using var okPath = RoundedRect(desktopDialogOkRect, 4);
            using var okBg = new SolidBrush(hoverDialogOk ? Color.FromArgb(236, 244, 252) : Color.White);
            using var okBorder = new Pen(Color.FromArgb(0, 103, 192), 1.4f);
            g.FillPath(okBg, okPath);
            g.DrawPath(okBorder, okPath);
        }
        else
        {
            using var okBg = new SolidBrush(hoverDialogOk ? Color.FromArgb(229, 241, 251) : Color.FromArgb(225, 225, 225));
            using var okBorder = new Pen(Color.FromArgb(0, 120, 215), hoverDialogOk ? 1.8f : 1.4f);
            g.FillRectangle(okBg, desktopDialogOkRect);
            g.DrawRectangle(okBorder, desktopDialogOkRect);
        }

        using (var okFont = new Font("Segoe UI", 9.0F, FontStyle.Regular))
        using (var okSf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("OK", okFont, Brushes.Black, desktopDialogOkRect, okSf);

        // Crisp outer dialog border
        if (isWin11)
        {
            using var borderPath = RoundedRect(desktopDialogRect, 8);
            using var borderPen = new Pen(Color.FromArgb(120, 120, 120), 1f);
            g.DrawPath(borderPen, borderPath);
        }
        else
        {
            using var borderPen = new Pen(Color.FromArgb(0, 120, 215), 1.2f);
            g.DrawRectangle(borderPen, desktopDialogRect);
        }
    }

    private void PaintSelfDesktop(Graphics g)
    {
        int w = ClientSize.Width;
        int h = ClientSize.Height;
        const int barH = 28;

        g.Clear(Color.FromArgb(16, 18, 22));

        // Top RDP-style local preview bar
        using (var barBg = new SolidBrush(Color.FromArgb(26, 30, 38)))
            g.FillRectangle(barBg, 0, 0, w, barH);
        using (var barLine = new Pen(Color.FromArgb(55, 65, 81)))
            g.DrawLine(barLine, 0, barH - 1, w, barH - 1);

        string res = selfFrame is not null ? $"{selfFrame.Width}×{selfFrame.Height}" : "Capturing...";
        using (var barFont = new Font("Segoe UI", 8.5F, FontStyle.Regular))
        using (var dotBrush = new SolidBrush(Color.FromArgb(74, 222, 128)))
        {
            g.FillEllipse(dotBrush, 10, 10, 8, 8);
            g.DrawString(
                $"{device.IP}  —  Local PC Preview (Self)  |  {res}",
                barFont,
                Brushes.White,
                24,
                6);
        }

        selfDisconnectRect = new Rectangle(w - 86, 3, 78, barH - 6);
        using (var dp = RoundedRect(selfDisconnectRect, 4))
        using (var db = new SolidBrush(hoverSelfDisconnect ? Color.FromArgb(220, 38, 38) : Color.FromArgb(185, 28, 28)))
            g.FillPath(db, dp);

        using (var btnFont = new Font("Segoe UI", 8.5F, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("Disconnect", btnFont, Brushes.White, selfDisconnectRect, sf);

        if (selfFrame is null)
            return;

        int viewW = w;
        int viewH = Math.Max(1, h - barH);
        float scale = Math.Min((float)viewW / selfFrame.Width, (float)viewH / selfFrame.Height);
        float drawW = selfFrame.Width * scale;
        float drawH = selfFrame.Height * scale;
        float dx = (viewW - drawW) / 2f;
        float dy = barH + (viewH - drawH) / 2f;

        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(selfFrame, dx, dy, drawW, drawH);
    }

    private void PaintBufferingScreen(Graphics g, string primaryText, bool showSecondary)
    {
        g.Clear(WindowsBlue);

        int w = ClientSize.Width;
        int h = ClientSize.Height;

        const float spinnerSize = 64f;
        const float gap1 = 18f;
        const float gap2 = 10f;
        const string secondaryText = "It's taking longer than usual";

        using var primaryFont = new Font("Segoe UI", 15F, FontStyle.Regular);
        using var secondaryFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        using var primaryBrush = new SolidBrush(Color.White);
        using var secondaryBrush = new SolidBrush(Color.FromArgb(228, 240, 255));

        SizeF primarySize = g.MeasureString(primaryText, primaryFont);
        SizeF secondarySize = showSecondary ? g.MeasureString(secondaryText, secondaryFont) : SizeF.Empty;

        float totalHeight = spinnerSize + gap1 + primarySize.Height +
                            (showSecondary ? gap2 + secondarySize.Height : 0f);

        float startY = Math.Max(20f, (h - totalHeight) / 2f);
        float cx = w / 2f;
        float cy = startY + (spinnerSize / 2f);

        DrawSpinnerDots(g, cx, cy, spinnerSize * 0.36f, 3.5f);

        float primaryY = startY + spinnerSize + gap1;
        g.DrawString(
            primaryText,
            primaryFont,
            primaryBrush,
            (w - primarySize.Width) / 2f,
            primaryY);

        if (showSecondary)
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

    private void DrawSpinnerDots(Graphics g, float cx, float cy, float radius, float dotRadius)
    {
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
    }

    private void PaintLoginScreen(Graphics g)
    {
        EnsureWallpaper();
        int w = ClientSize.Width;
        int h = ClientSize.Height;

        if (highContrast)
        {
            g.Clear(Color.Black);
        }
        else if (wallpaperCache is not null)
        {
            g.DrawImage(wallpaperCache, 0, 0, w, h);
            int veilAlpha = winVersion == "Windows 7" ? 28 : (winVersion == "Windows 11" ? 58 : 42);
            using var veil = new SolidBrush(Color.FromArgb(veilAlpha, 0, 0, 0));
            g.FillRectangle(veil, 0, 0, w, h);
        }
        else
        {
            g.Clear(WindowsBlue);
        }

        if (winVersion == "Windows 7")
            PaintWin7Login(g, w, h);
        else if (winVersion == "Windows 11")
            PaintWin11Login(g, w, h);
        else
            PaintWin10Login(g, w, h);

        if (flyout != ActiveFlyout.None)
            PaintFlyout(g);
    }

    private void PaintWin10Login(Graphics g, int w, int h)
    {
        int avatarSize = 132;
        int ax = (w - avatarSize) / 2;
        int ay = (int)(h * 0.59f) - avatarSize - 68;
        DrawUserAvatarCircle(g, ax, ay, avatarSize, Color.FromArgb(168, 168, 172, 178));

        using var nameFont = new Font("Segoe UI", largeText ? 30F : 26F, FontStyle.Regular);
        SizeF nameSize = g.MeasureString(displayName, nameFont);
        DrawShadowText(g, displayName, nameFont, Color.White, (w - nameSize.Width) / 2f, ay + avatarSize + 14);

        int boxY = (int)(h * 0.59f);

        if (signedIn)
        {
            DrawSpinnerDots(g, w / 2f, boxY + 14, 14f, 2.5f);
            using var welcomeFont = new Font("Segoe UI", 13F, FontStyle.Regular);
            SizeF ws = g.MeasureString("Welcome", welcomeFont);
            DrawShadowText(g, "Welcome", welcomeFont, Color.White, (w - ws.Width) / 2f, boxY + 38);
        }
        else
        {
            int boxW = 248;
            int boxH = 34;
            int totalW = boxW + 34;
            int x = (w - totalW) / 2;

            using (var bg = new SolidBrush(Color.White))
                g.FillRectangle(bg, x, boxY, boxW, boxH);
            using (var border = new Pen(highContrast ? Color.Yellow : Color.FromArgb(200, 255, 255, 255), 1.5f))
                g.DrawRectangle(border, x, boxY, boxW, boxH);

            Color btnFill = hoveredButton == 0
                ? Color.FromArgb(210, 120, 120, 126)
                : Color.FromArgb(165, 92, 92, 96);
            using (var btnBg = new SolidBrush(btnFill))
                g.FillRectangle(btnBg, submitRect);
            using (var btnBorder = new Pen(Color.FromArgb(190, 255, 255, 255), 1.2f))
                g.DrawRectangle(btnBorder, submitRect);

            DrawRightArrow(g, submitRect, Color.White);

            if (checkingPassword)
            {
                DrawSpinnerDots(g, w / 2f, boxY + boxH + 28, 11f, 2.2f);
            }
            else if (!string.IsNullOrEmpty(loginFeedback))
            {
                using var errFont = new Font("Segoe UI", largeText ? 12F : 10.5F, FontStyle.Regular);
                SizeF es = g.MeasureString(loginFeedback, errFont);
                DrawShadowText(g, loginFeedback, errFont, Color.White, (w - es.Width) / 2f, boxY + boxH + 14);
            }
        }

        DrawModernBottomRightIcons(g, isWin11: false);
    }

    private void PaintWin11Login(Graphics g, int w, int h)
    {
        int avatarSize = 138;
        int ax = (w - avatarSize) / 2;
        int ay = (int)(h * 0.58f) - avatarSize - 68;

        using (var shadow = new SolidBrush(Color.FromArgb(65, 0, 0, 0)))
            g.FillEllipse(shadow, ax + 2, ay + 4, avatarSize, avatarSize);

        DrawUserAvatarCircle(g, ax, ay, avatarSize, Color.FromArgb(185, 130, 140, 156));

        using var nameFont = new Font("Segoe UI Semibold", largeText ? 28F : 24F, FontStyle.Regular);
        SizeF nameSize = g.MeasureString(displayName, nameFont);
        DrawShadowText(g, displayName, nameFont, Color.White, (w - nameSize.Width) / 2f, ay + avatarSize + 14);

        int boxY = (int)(h * 0.58f);

        if (signedIn)
        {
            DrawSpinnerDots(g, w / 2f, boxY + 14, 14f, 2.5f);
            using var welcomeFont = new Font("Segoe UI", 12.5F, FontStyle.Regular);
            SizeF ws = g.MeasureString("Welcome", welcomeFont);
            DrawShadowText(g, "Welcome", welcomeFont, Color.White, (w - ws.Width) / 2f, boxY + 38);
        }
        else
        {
            int boxW = 286;
            int boxH = 36;
            int x = (w - boxW) / 2;
            var rect = new Rectangle(x, boxY, boxW, boxH);

            using var pill = RoundedRect(rect, 6);
            using (var bg = new SolidBrush(Color.FromArgb(228, 32, 37, 46)))
                g.FillPath(bg, pill);
            using (var border = new Pen(highContrast ? Color.Yellow : Color.FromArgb(95, 255, 255, 255), 1f))
                g.DrawPath(border, pill);

            using (var accent = new Pen(Color.FromArgb(230, 96, 205, 255), 2f))
                g.DrawLine(accent, x + 4, boxY + boxH - 1, x + boxW - 4, boxY + boxH - 1);

            if (hoveredButton == 0)
            {
                using var hov = new SolidBrush(Color.FromArgb(55, 255, 255, 255));
                using var hp = RoundedRect(submitRect, 4);
                g.FillPath(hov, hp);
            }

            DrawRightArrow(g, submitRect, Color.FromArgb(235, 255, 255, 255));

            if (checkingPassword)
            {
                DrawSpinnerDots(g, w / 2f, boxY + boxH + 28, 11f, 2.2f);
            }
            else if (!string.IsNullOrEmpty(loginFeedback))
            {
                using var errFont = new Font("Segoe UI", largeText ? 11.5F : 10F, FontStyle.Regular);
                SizeF es = g.MeasureString(loginFeedback, errFont);
                DrawShadowText(g, loginFeedback, errFont, Color.FromArgb(255, 232, 232), (w - es.Width) / 2f, boxY + boxH + 14);
            }
        }

        DrawModernBottomRightIcons(g, isWin11: true);
    }

    private void PaintWin7Login(Graphics g, int w, int h)
    {
        int frameSize = 108;
        int fx = (w - frameSize) / 2;
        int fy = (int)(h * 0.56f) - frameSize - 56;

        var outer = new Rectangle(fx, fy, frameSize, frameSize);
        using (var outerPath = RoundedRect(outer, 10))
        {
            using var glass = new LinearGradientBrush(
                outer,
                Color.FromArgb(140, 235, 248, 255),
                Color.FromArgb(90, 80, 145, 205),
                LinearGradientMode.Vertical);
            g.FillPath(glass, outerPath);
            using var border = new Pen(Color.FromArgb(200, 255, 255, 255), 1.5f);
            g.DrawPath(border, outerPath);
        }

        var inner = new Rectangle(fx + 10, fy + 10, frameSize - 20, frameSize - 20);
        using (var innerBg = new LinearGradientBrush(
            inner,
            Color.FromArgb(240, 248, 255),
            Color.FromArgb(182, 212, 242),
            LinearGradientMode.Vertical))
            g.FillRectangle(innerBg, inner);

        using (var sil = new SolidBrush(Color.FromArgb(72, 112, 158)))
        {
            int head = 28;
            g.FillEllipse(sil, inner.X + (inner.Width - head) / 2, inner.Y + 14, head, head);
            g.FillPie(sil, inner.X + 12, inner.Y + 46, inner.Width - 24, 54, 180, 180);
        }

        using var nameFont = new Font("Segoe UI", largeText ? 19F : 16F, FontStyle.Regular);
        SizeF nameSize = g.MeasureString(displayName, nameFont);
        DrawShadowText(g, displayName, nameFont, Color.White, (w - nameSize.Width) / 2f, fy + frameSize + 10);

        int boxY = (int)(h * 0.56f);

        if (signedIn)
        {
            DrawSpinnerDots(g, w / 2f, boxY + 14, 12f, 2.2f);
            using var welcomeFont = new Font("Segoe UI", 12F, FontStyle.Regular);
            SizeF ws = g.MeasureString("Welcome", welcomeFont);
            DrawShadowText(g, "Welcome", welcomeFont, Color.White, (w - ws.Width) / 2f, boxY + 34);
        }
        else
        {
            int boxW = 216;
            int boxH = 26;
            int totalW = boxW + 6 + 26;
            int x = (w - totalW) / 2;

            var inputRect = new Rectangle(x, boxY, boxW, boxH);
            using (var inputPath = RoundedRect(inputRect, 3))
            {
                using var bg = new SolidBrush(Color.White);
                g.FillPath(bg, inputPath);
                using var border = new Pen(highContrast ? Color.Yellow : Color.FromArgb(180, 90, 130, 170), 1.2f);
                g.DrawPath(border, inputPath);
            }

            using (var btnPath = RoundedRect(submitRect, 4))
            {
                using var btnGrad = new LinearGradientBrush(
                    submitRect,
                    hoveredButton == 0 ? Color.FromArgb(165, 222, 255) : Color.FromArgb(120, 198, 255),
                    hoveredButton == 0 ? Color.FromArgb(46, 132, 220) : Color.FromArgb(24, 102, 186),
                    LinearGradientMode.Vertical);
                g.FillPath(btnGrad, btnPath);
                using var btnPen = new Pen(Color.FromArgb(215, 255, 255, 255), 1f);
                g.DrawPath(btnPen, btnPath);
            }
            DrawRightArrow(g, submitRect, Color.White);

            if (checkingPassword)
            {
                DrawSpinnerDots(g, w / 2f, boxY + boxH + 26, 10f, 2.0f);
            }
            else if (!string.IsNullOrEmpty(loginFeedback))
            {
                using var errFont = new Font("Segoe UI", largeText ? 11F : 9.5F, FontStyle.Regular);
                SizeF es = g.MeasureString(loginFeedback, errFont);
                DrawShadowText(g, loginFeedback, errFont, Color.White, (w - es.Width) / 2f, boxY + boxH + 12);
            }
        }

        // Bottom-center Windows 7 logo text
        using (var brandFont = new Font("Segoe UI", 16F, FontStyle.Regular))
        {
            const string brand = "Windows 7";
            SizeF bs = g.MeasureString(brand, brandFont);
            float bx = (w - bs.Width) / 2f + 12;
            float by = h - 54;

            int fx0 = (int)(bx - 28);
            int fy0 = (int)(by + 5);
            g.FillRectangle(Brushes.OrangeRed, fx0, fy0, 9, 9);
            g.FillRectangle(Brushes.YellowGreen, fx0 + 11, fy0, 9, 9);
            g.FillRectangle(Brushes.DeepSkyBlue, fx0, fy0 + 11, 9, 9);
            g.FillRectangle(Brushes.Gold, fx0 + 11, fy0 + 11, 9, 9);

            DrawShadowText(g, brand, brandFont, Color.White, bx, by);
        }

        // Bottom-left Aero Ease of Access button (reactive)
        using (var ep = RoundedRect(easeBtnRect, 4))
        using (var eb = new LinearGradientBrush(
            easeBtnRect,
            hoveredButton == 2 || flyout == ActiveFlyout.EaseOfAccess
                ? Color.FromArgb(225, 130, 198, 255)
                : Color.FromArgb(205, 86, 162, 232),
            Color.FromArgb(215, 22, 82, 152),
            LinearGradientMode.Vertical))
        {
            g.FillPath(eb, ep);
            var sheenRect = new Rectangle(easeBtnRect.X + 1, easeBtnRect.Y + 1, easeBtnRect.Width - 2, easeBtnRect.Height / 2);
            using (var sp2 = RoundedRect(sheenRect, 3))
            using (var sb2 = new LinearGradientBrush(sheenRect, Color.FromArgb(135, 255, 255, 255), Color.FromArgb(25, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillPath(sb2, sp2);

            using var p = new Pen(Color.FromArgb(215, 255, 255, 255), 1f);
            g.DrawPath(p, ep);
            float ecx = easeBtnRect.X + easeBtnRect.Width / 2f;
            float ecy = easeBtnRect.Y + easeBtnRect.Height / 2f;
            if (!TryDrawNativeIcon(g, "\uE776", ecx + 0.6f, ecy + 0.8f, 16f, Color.FromArgb(115, 0, 0, 0), preferFluent: false) ||
                !TryDrawNativeIcon(g, "\uE776", ecx, ecy, 16f, Color.White, preferFluent: false))
            {
                DrawWin7EaseIcon(g, ecx, ecy);
            }
        }

        // Bottom-right Aero red Shut down split button (reactive)
        using (var sp = RoundedRect(powerBtnRect, 4))
        using (var sb = new LinearGradientBrush(
            powerBtnRect,
            hoveredButton == 3 || flyout == ActiveFlyout.Power
                ? Color.FromArgb(248, 246, 118, 98)
                : Color.FromArgb(242, 226, 84, 70),
            Color.FromArgb(245, 146, 20, 14),
            LinearGradientMode.Vertical))
        {
            g.FillPath(sb, sp);
            var sheenRect = new Rectangle(powerBtnRect.X + 1, powerBtnRect.Y + 1, powerBtnRect.Width - 2, powerBtnRect.Height / 2);
            using (var sp2 = RoundedRect(sheenRect, 3))
            using (var sb2 = new LinearGradientBrush(sheenRect, Color.FromArgb(130, 255, 255, 255), Color.FromArgb(20, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillPath(sb2, sp2);

            using var p = new Pen(Color.FromArgb(220, 255, 255, 255), 1f);
            g.DrawPath(p, sp);

            float pcx = powerBtnRect.X + 16f;
            float pcy = powerBtnRect.Y + powerBtnRect.Height / 2f;
            if (!TryDrawNativeIcon(g, "\uE7E8", pcx + 0.6f, pcy + 0.8f, 14f, Color.FromArgb(115, 0, 0, 0), preferFluent: false) ||
                !TryDrawNativeIcon(g, "\uE7E8", pcx, pcy, 14f, Color.White, preferFluent: false))
            {
                DrawPowerGlyph(g, pcx + 0.5f, pcy + 0.7f, 5.8f, Color.FromArgb(115, 0, 0, 0), 1.6f, roundedCap: true);
                DrawPowerGlyph(g, pcx, pcy, 5.8f, Color.White, 1.6f, roundedCap: true);
            }

            using var divDark = new Pen(Color.FromArgb(120, 80, 10, 8), 1f);
            using var divLight = new Pen(Color.FromArgb(145, 255, 255, 255), 1f);
            g.DrawLine(divDark, powerBtnRect.X + 31, powerBtnRect.Y + 2, powerBtnRect.X + 31, powerBtnRect.Bottom - 2);
            g.DrawLine(divLight, powerBtnRect.X + 32, powerBtnRect.Y + 2, powerBtnRect.X + 32, powerBtnRect.Bottom - 2);

            g.FillPolygon(Brushes.White, new PointF[]
            {
                new(powerBtnRect.X + 37.5f, powerBtnRect.Y + 11.5f),
                new(powerBtnRect.X + 44.5f, powerBtnRect.Y + 11.5f),
                new(powerBtnRect.X + 41.0f, powerBtnRect.Y + 16.0f)
            });
        }
    }

    private static readonly string? FluentIconFontName = DetectInstalledFont("Segoe Fluent Icons");
    private static readonly string? Mdl2IconFontName = DetectInstalledFont("Segoe MDL2 Assets");

    private static string? DetectInstalledFont(string familyName)
    {
        try
        {
            using var fonts = new InstalledFontCollection();
            foreach (var fam in fonts.Families)
            {
                if (string.Equals(fam.Name, familyName, StringComparison.OrdinalIgnoreCase))
                    return fam.Name;
            }
        }
        catch { }
        return null;
    }

    private static bool TryDrawNativeIcon(Graphics g, string glyph, float cx, float cy, float pixelSize, Color color, bool preferFluent)
    {
        string? family = preferFluent
            ? (FluentIconFontName ?? Mdl2IconFontName)
            : (Mdl2IconFontName ?? FluentIconFontName);

        if (family is null)
            return false;

        var prevHint = g.TextRenderingHint;
        try
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var font = new Font(family, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            var box = new RectangleF(cx - pixelSize, cy - pixelSize, pixelSize * 2f, pixelSize * 2f);
            g.DrawString(glyph, font, brush, box, sf);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            g.TextRenderingHint = prevHint;
        }
    }

    private static void DrawWin7EaseIcon(Graphics g, float cx, float cy)
    {
        using var shadow = new Pen(Color.FromArgb(105, 0, 0, 0), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var pen = new Pen(Color.White, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float r = 6.2f;
        g.DrawArc(shadow, cx - r + 0.5f, cy - r + 0.8f, r * 2f, r * 2f, 200, 130);
        g.DrawArc(shadow, cx - r + 0.5f, cy - r + 0.8f, r * 2f, r * 2f, 20, 130);
        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 200, 130);
        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 20, 130);
        using var dot = new SolidBrush(Color.White);
        g.FillEllipse(dot, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
    }

    private void DrawModernBottomRightIcons(Graphics g, bool isWin11)
    {
        DrawIconHoverBg(g, netBtnRect, hoveredButton == 1 || flyout == ActiveFlyout.Network, isWin11);
        DrawIconHoverBg(g, easeBtnRect, hoveredButton == 2 || flyout == ActiveFlyout.EaseOfAccess, isWin11);
        DrawIconHoverBg(g, powerBtnRect, hoveredButton == 3 || flyout == ActiveFlyout.Power, isWin11);

        Color iconColor = Color.FromArgb(245, 255, 255, 255);
        Color shadowColor = Color.FromArgb(95, 0, 0, 0);
        float pxSize = 20f;

        // 1. Network icon (real Windows 11 Wi-Fi \uE701 / Windows 10 Ethernet \uE839 / Airplane \uE709)
        float nx = netBtnRect.X + netBtnRect.Width / 2f;
        float ny = netBtnRect.Y + netBtnRect.Height / 2f;
        string netGlyph = airplaneMode ? "\uE709" : (isWin11 ? "\uE701" : "\uE839");
        if (!TryDrawNativeIcon(g, netGlyph, nx + 0.8f, ny + 1.0f, pxSize, shadowColor, isWin11) ||
            !TryDrawNativeIcon(g, netGlyph, nx, ny, pxSize, iconColor, isWin11))
        {
            using var pen = new Pen(iconColor, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (airplaneMode)
                DrawAirplaneIcon(g, pen, nx, ny);
            else
            {
                g.DrawEllipse(pen, nx - 8f, ny - 8f, 16f, 16f);
                g.DrawEllipse(pen, nx - 4f, ny - 8f, 8f, 16f);
                g.DrawLine(pen, nx - 8f, ny, nx + 8f, ny);
            }
        }

        // 2. Ease of Access / Accessibility icon (real Windows \uE776)
        float ex = easeBtnRect.X + easeBtnRect.Width / 2f;
        float ey = easeBtnRect.Y + easeBtnRect.Height / 2f;
        if (!TryDrawNativeIcon(g, "\uE776", ex + 0.8f, ey + 1.0f, pxSize, shadowColor, isWin11) ||
            !TryDrawNativeIcon(g, "\uE776", ex, ey, pxSize, iconColor, isWin11))
        {
            using var pen = new Pen(iconColor, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawEllipse(pen, ex - 8.5f, ey - 8.5f, 17f, 17f);
            using var headBrush = new SolidBrush(iconColor);
            g.FillEllipse(headBrush, ex - 1.5f, ey - 5.8f, 3.0f, 3.0f);
            g.DrawLine(pen, ex - 4.4f, ey - 1.4f, ex + 4.4f, ey - 1.4f);
            g.DrawLine(pen, ex, ey - 1.4f, ex, ey + 2.2f);
            g.DrawLine(pen, ex, ey + 2.2f, ex - 2.6f, ey + 5.6f);
            g.DrawLine(pen, ex, ey + 2.2f, ex + 2.6f, ey + 5.6f);
        }

        // 3. Power icon (real Windows \uE7E8)
        float px = powerBtnRect.X + powerBtnRect.Width / 2f;
        float py = powerBtnRect.Y + powerBtnRect.Height / 2f;
        if (!TryDrawNativeIcon(g, "\uE7E8", px + 0.8f, py + 1.0f, pxSize, shadowColor, isWin11) ||
            !TryDrawNativeIcon(g, "\uE7E8", px, py, pxSize, iconColor, isWin11))
        {
            DrawPowerGlyph(g, px, py, 7.8f, iconColor, 1.55f, roundedCap: isWin11);
        }
    }

    private static void DrawIconHoverBg(Graphics g, Rectangle rect, bool active, bool rounded)
    {
        if (!active || rect.IsEmpty)
            return;

        using var br = new SolidBrush(Color.FromArgb(65, 255, 255, 255));
        if (rounded)
        {
            using var p = RoundedRect(rect, 5);
            g.FillPath(br, p);
        }
        else
        {
            g.FillRectangle(br, rect);
        }
    }

    private void PaintFlyout(Graphics g)
    {
        if (flyoutRect.IsEmpty)
            return;

        bool isWin7 = winVersion == "Windows 7";
        bool isWin11 = winVersion == "Windows 11";
        int radius = isWin11 ? 8 : (isWin7 ? 3 : 0);

        var shadowRect = new Rectangle(flyoutRect.X + 2, flyoutRect.Y + 4, flyoutRect.Width, flyoutRect.Height);
        using (var sp = RoundedRect(shadowRect, radius))
        using (var sb = new SolidBrush(Color.FromArgb(isWin7 ? 75 : 100, 0, 0, 0)))
            g.FillPath(sb, sp);

        using var path = RoundedRect(flyoutRect, radius);
        using (var bg = new SolidBrush(isWin7
            ? Color.FromArgb(250, 245, 246, 248)
            : (isWin11 ? Color.FromArgb(244, 34, 37, 42) : Color.FromArgb(244, 28, 30, 34))))
            g.FillPath(bg, path);

        using (var border = new Pen(isWin7
            ? Color.FromArgb(255, 148, 152, 158)
            : Color.FromArgb(isWin11 ? 72 : 55, 255, 255, 255), 1f))
            g.DrawPath(border, path);

        if (isWin7)
        {
            using var gutter = new Pen(Color.FromArgb(255, 224, 226, 230), 1f);
            g.DrawLine(gutter, flyoutRect.X + 34, flyoutRect.Y + 4, flyoutRect.X + 34, flyoutRect.Bottom - 4);
        }

        Color textColor = isWin7 ? Color.FromArgb(24, 28, 34) : Color.White;
        Color subTextColor = isWin7 ? Color.FromArgb(88, 96, 108) : Color.FromArgb(180, 206, 224);

        if (flyout == ActiveFlyout.Network)
        {
            using var titleFont = new Font("Segoe UI Semibold", 9.5F);
            using var subFont = new Font("Segoe UI", 8.5F);
            using var fg = new SolidBrush(textColor);
            using var muted = new SolidBrush(subTextColor);

            DrawFlyoutIcon(g, airplaneMode ? "airplane" : "network", flyoutRect.X + 21, flyoutRect.Y + 26, winVersion);

            g.DrawString(
                airplaneMode ? "No internet connection" : "Ethernet0  •  Connected",
                titleFont, fg, flyoutRect.X + 40, flyoutRect.Y + 12);
            g.DrawString(
                $"IPv4: {device.IP}  •  Secured",
                subFont, muted, flyoutRect.X + 40, flyoutRect.Y + 32);

            using var sep = new Pen(isWin7 ? Color.FromArgb(215, 218, 222) : Color.FromArgb(45, 255, 255, 255), 1f);
            g.DrawLine(sep, flyoutRect.X + 10, flyoutRect.Y + 58, flyoutRect.Right - 10, flyoutRect.Y + 58);
        }

        using var itemFont = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        using var itemBrush = new SolidBrush(textColor);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center };

        for (int i = 0; i < flyoutItems.Count; i++)
        {
            var item = flyoutItems[i];
            if (hoveredFlyoutIndex == i)
            {
                int hovRadius = isWin11 ? 5 : (isWin7 ? 2 : 0);
                using var ip = RoundedRect(item.Bounds, hovRadius);
                using var hov = new SolidBrush(isWin7
                    ? Color.FromArgb(255, 214, 235, 255)
                    : Color.FromArgb(52, 255, 255, 255));
                g.FillPath(hov, ip);
                if (isWin7)
                {
                    using var hb = new Pen(Color.FromArgb(255, 125, 162, 206), 1f);
                    g.DrawPath(hb, ip);
                }
            }

            float iconCx = item.Bounds.X + 16;
            float iconCy = item.Bounds.Y + item.Bounds.Height / 2f;
            DrawFlyoutIcon(g, item.IconKind, iconCx, iconCy, winVersion);

            int rightReserve = item.ToggleState.HasValue ? 46 : 8;
            var textRect = new Rectangle(
                item.Bounds.X + 36,
                item.Bounds.Y,
                item.Bounds.Width - 36 - rightReserve,
                item.Bounds.Height);
            g.DrawString(item.Label, itemFont, itemBrush, textRect, sf);

            if (item.ToggleState.HasValue)
            {
                DrawMiniToggle(g, item.Bounds.Right - 40, item.Bounds.Y + (item.Bounds.Height - 16) / 2, 32, 16, item.ToggleState.Value, isWin7);
            }
        }
    }

    private static void DrawMiniToggle(Graphics g, int x, int y, int w, int h, bool on, bool lightTheme = false)
    {
        var rect = new Rectangle(x, y, w, h);
        using var pill = RoundedRect(rect, h / 2);
        using (var bg = new SolidBrush(on
            ? Color.FromArgb(0, 120, 215)
            : (lightTheme ? Color.FromArgb(182, 188, 196) : Color.FromArgb(88, 94, 104))))
            g.FillPath(bg, pill);
        using (var border = new Pen(lightTheme ? Color.FromArgb(140, 90, 98, 108) : Color.FromArgb(140, 255, 255, 255), 1f))
            g.DrawPath(border, pill);

        int knob = h - 4;
        int kx = on ? x + w - knob - 2 : x + 2;
        using var kb = new SolidBrush(Color.White);
        g.FillEllipse(kb, kx, y + 2, knob, knob);
    }

    private static void DrawAirplaneIcon(Graphics g, Pen pen, float cx, float cy)
    {
        g.DrawLine(pen, cx - 7f, cy, cx + 7f, cy);
        g.DrawLine(pen, cx - 1f, cy - 6.2f, cx + 2.2f, cy);
        g.DrawLine(pen, cx - 1f, cy + 6.2f, cx + 2.2f, cy);
        g.DrawLine(pen, cx - 6.2f, cy - 3.0f, cx - 4.0f, cy);
        g.DrawLine(pen, cx - 6.2f, cy + 3.0f, cx - 4.0f, cy);
    }

    private static void DrawFlyoutIcon(Graphics g, string kind, float cx, float cy, string osVersion)
    {
        bool isWin7 = osVersion == "Windows 7";
        bool isWin11 = osVersion == "Windows 11";
        Color baseColor = isWin7 ? Color.FromArgb(44, 58, 76) : Color.FromArgb(245, 255, 255, 255);

        Color iconColor = kind switch
        {
            "sleep" when isWin7 => Color.FromArgb(206, 134, 16),
            "shutdown" when isWin7 => Color.FromArgb(200, 38, 30),
            "restart" when isWin7 => Color.FromArgb(36, 134, 58),
            _ => baseColor
        };

        // High contrast icon: U+E7A1 does not exist in Windows 10's Segoe MDL2 Assets,
        // so always draw the crisp half-filled Windows Contrast circle directly (zero boxes on any OS).
        if (kind == "contrast")
        {
            float r = 6.4f;
            using var cPen = new Pen(iconColor, 1.5f);
            using var cBrush = new SolidBrush(iconColor);
            g.DrawEllipse(cPen, cx - r, cy - r, r * 2f, r * 2f);
            g.FillPie(cBrush, cx - r, cy - r, r * 2f, r * 2f, -90, 180);
            return;
        }

        string glyph = kind switch
        {
            "sleep" => "\uE708",      // QuietHours (verified in Segoe MDL2 Assets & Segoe Fluent Icons)
            "shutdown" => "\uE7E8",   // PowerButton (verified in Segoe MDL2 Assets & Segoe Fluent Icons)
            "restart" => "\uE777",    // UpdateRestore (verified in Segoe MDL2 Assets & Segoe Fluent Icons)
            "largetext" => "\uE8E8",  // FontIncrease (verified in Segoe MDL2 Assets & Segoe Fluent Icons)
            "airplane" => "\uE709",   // Airplane (verified in Segoe MDL2 Assets & Segoe Fluent Icons)
            _ => isWin11 ? "\uE701" : "\uE839" // Wifi / Ethernet (verified in both fonts)
        };

        // 16px is Microsoft's recommended crisp pixel size for Segoe Fluent Icons & Segoe MDL2 Assets
        if (TryDrawNativeIcon(g, glyph, cx, cy, 16f, iconColor, preferFluent: isWin11))
            return;

        // Clean vector fallback only if neither Segoe Fluent Icons nor Segoe MDL2 Assets is installed
        float stroke = isWin11 ? 1.55f : (isWin7 ? 1.65f : 1.45f);
        using var pen = new Pen(iconColor, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        switch (kind)
        {
            case "sleep":
            {
                using var moon = new GraphicsPath();
                moon.AddArc(cx - 6.4f, cy - 6.4f, 12.8f, 12.8f, 20, 250);
                moon.AddBezier(cx, cy - 6.4f, cx - 2.2f, cy - 1.0f, cx + 0.6f, cy + 2.8f, cx + 6.0f, cy + 2.2f);
                moon.CloseFigure();
                g.DrawPath(pen, moon);
                break;
            }
            case "shutdown":
                DrawPowerGlyph(g, cx, cy, 6.3f, iconColor, stroke, roundedCap: true);
                break;
            case "restart":
            {
                float r = 6.2f;
                g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, -30, 300);
                float tipX = cx + 0.8f;
                float tipY = cy - r;
                g.DrawLines(pen, new PointF[] { new(tipX - 3.0f, tipY - 2.6f), new(tipX, tipY), new(tipX - 3.0f, tipY + 2.6f) });
                break;
            }
            case "contrast":
                g.DrawEllipse(pen, cx - 6.4f, cy - 6.4f, 12.8f, 12.8f);
                using (var br = new SolidBrush(iconColor))
                    g.FillPie(br, cx - 6.4f, cy - 6.4f, 12.8f, 12.8f, -90, 180);
                break;
            case "largetext":
                using (var f = new Font("Segoe UI Semibold", 8.8F))
                using (var br = new SolidBrush(iconColor))
                    g.DrawString("A+", f, br, cx - 8.2f, cy - 7.2f);
                break;
            case "airplane":
                DrawAirplaneIcon(g, pen, cx, cy);
                break;
            default:
                g.DrawEllipse(pen, cx - 6.5f, cy - 6.5f, 13f, 13f);
                g.DrawEllipse(pen, cx - 3.2f, cy - 6.5f, 6.4f, 13f);
                g.DrawLine(pen, cx - 6.5f, cy, cx + 6.5f, cy);
                break;
        }
    }

    private static void DrawUserAvatarCircle(Graphics g, int x, int y, int size, Color fill)
    {
        using (var bg = new SolidBrush(fill))
            g.FillEllipse(bg, x, y, size, size);

        using var pen = new Pen(Color.White, 3.2f);
        float head = size * 0.30f;
        float hx = x + (size - head) / 2f;
        float hy = y + size * 0.21f;
        g.DrawEllipse(pen, hx, hy, head, head);

        float bodyW = size * 0.56f;
        float bodyH = size * 0.44f;
        float bx = x + (size - bodyW) / 2f;
        float by = y + size * 0.56f;
        g.DrawArc(pen, bx, by, bodyW, bodyH, 188, 164);
    }

    private static void DrawShadowText(Graphics g, string text, Font font, Color color, float x, float y)
    {
        using var shadow = new SolidBrush(Color.FromArgb(135, 0, 0, 0));
        using var fg = new SolidBrush(color);
        g.DrawString(text, font, shadow, x + 1.2f, y + 1.5f);
        g.DrawString(text, font, fg, x, y);
    }

    private static void DrawRightArrow(Graphics g, Rectangle rect, Color color)
    {
        float cx = rect.X + rect.Width / 2f;
        float cy = rect.Y + rect.Height / 2f;
        if (TryDrawNativeIcon(g, "\uE72A", cx, cy, 16f, color, preferFluent: true))
            return;

        using var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLine(pen, cx - 6f, cy, cx + 5f, cy);
        g.DrawLines(pen, new PointF[] { new(cx + 1f, cy - 4f), new(cx + 6f, cy), new(cx + 1f, cy + 4f) });
    }

    private static void DrawPowerGlyph(Graphics g, float cx, float cy, float r, Color color, float strokeWidth = 1.6f, bool roundedCap = true)
    {
        using var pen = new Pen(color, strokeWidth)
        {
            StartCap = roundedCap ? LineCap.Round : LineCap.Flat,
            EndCap = roundedCap ? LineCap.Round : LineCap.Flat
        };
        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, -55, 290);
        g.DrawLine(pen, cx, cy - r - 1.2f, cx, cy - 0.6f);
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0 || rect.Height <= 0)
            return path;

        int maxR = Math.Min(rect.Width, rect.Height) / 2;
        int r = Math.Min(radius, maxR);
        if (r <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        int d = r * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
internal static class DummyFileEngine
{
    public sealed record DummyEntry(string Name, DateTime Modified, string TypeLabel, string SizeLabel, string IconKey, bool IsFolder);

    private static readonly string[] AllFolderTopics =
    [
        "Invoices", "Contracts", "Blueprints", "Payroll", "Telemetry",
        "Inventory", "Proposals", "Schematics", "Syllabus", "Compliance",
        "Onboarding", "Wireframes", "Logistics", "Forecasts", "Catalogs",
        "Warranties", "Rosters", "Dispatches", "Ledgers", "Brochures",
        "Firmware", "Policies", "Timesheets", "Shipments", "Archives",
        "Receipts", "Statements", "Templates", "Scans", "Backups"
    ];

    // Disjoint file topics so e.g. "Budget" never repeats on two different PCs
    private static readonly string[] UniqueTopics =
    [
        "Budget", "Invoice", "Contract", "Payroll", "Blueprint", "Itinerary",
        "Telemetry", "LabNotes", "Inventory", "Proposal", "Schematic", "Syllabus",
        "TaxReturn", "Compliance", "Onboarding", "Wireframe", "Logistics", "Forecast",
        "Minutes", "Catalog", "Receipt", "Warranty", "Audit", "Roster",
        "Dispatch", "Ledger", "Brochure", "Firmware", "Policy", "Timesheet",
        "Manifest", "Shipment", "Quotation", "Checklist", "Handover", "Briefing",
        "Voucher", "Calibration", "Schedule", "Benchmark", "Roadmap", "Release"
    ];

    // Distinct non-repeating extension profiles so each PC has a noticeably different mix of file types
    private static readonly (string Ext, string TypeLabel, int MinKb, int MaxKb)[][] ExtensionProfiles =
    [
        [("png", "PNG File", 120, 2800), ("xlsx", "Microsoft Excel Worksheet", 24, 620), ("pdf", "PDF Document", 90, 3200), ("csv", "Comma Separated Values", 8, 340)],
        [("png", "PNG File", 140, 3100), ("pptx", "Microsoft PowerPoint Presentation", 420, 6400), ("docx", "Microsoft Word Document", 35, 950), ("md", "Markdown Document", 4, 85)],
        [("png", "PNG File", 95, 2200), ("json", "JSON File", 6, 480), ("log", "Text Log File", 12, 1400), ("zip", "Compressed (zipped) Folder", 650, 18500)],
        [("png", "PNG File", 180, 3600), ("mp4", "MP4 Video File", 2400, 48000), ("jpg", "JPEG Image", 190, 2900), ("txt", "Text Document", 3, 180)],
        [("png", "PNG File", 110, 2400), ("xml", "XML Document", 10, 520), ("mp3", "MP3 Audio File", 1200, 9800), ("pdf", "PDF Document", 80, 2900)],
        [("png", "PNG File", 160, 2700), ("csv", "Comma Separated Values", 14, 760), ("zip", "Compressed (zipped) Folder", 900, 24000), ("docx", "Microsoft Word Document", 28, 740)],
        [("png", "PNG File", 130, 3300), ("md", "Markdown Document", 5, 110), ("json", "JSON File", 9, 390), ("pptx", "Microsoft PowerPoint Presentation", 510, 7200)],
        [("png", "PNG File", 150, 2600), ("log", "Text Log File", 18, 2100), ("xml", "XML Document", 15, 680), ("xlsx", "Microsoft Excel Worksheet", 32, 880)]
    ];

    private static readonly string[] PngPrefixes =
    [
        "IMG", "Screenshot", "capture", "scan", "diagram", "mockup", "frame",
        "preview", "export", "snapshot", "board", "layout", "chart", "render",
        "clip", "badge", "slide", "proof", "draft_img", "wire"
    ];

    public static List<DummyEntry> BuildEntries(Device device)
    {
        var allDevices = Store.Load();
        string targetKey = DeviceKey(device);

        // Compute deterministic slot index across all saved PCs so topics and types don't repeat across PCs
        int slot = 0;
        var sortedKeys = allDevices
            .Select(DeviceKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int idx = sortedKeys.FindIndex(k => k.Equals(targetKey, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            slot = idx;
        }
        else
        {
            byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes(targetKey));
            slot = Math.Abs(BitConverter.ToInt32(h, 0)) % UniqueTopics.Length;
        }

        // Partition topics into disjoint slices of 3 unique topics per PC
        var myTopics = new List<string>();
        int sliceSize = 3;
        for (int i = 0; i < sliceSize; i++)
        {
            int tIdx = (slot * sliceSize + i) % UniqueTopics.Length;
            myTopics.Add(UniqueTopics[tIdx]);
        }

        // Partition folder names disjointly (3 folders per PC)
        var myFolders = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            int fIdx = (slot * 3 + i) % AllFolderTopics.Length;
            myFolders.Add(AllFolderTopics[fIdx]);
        }

        var profile = ExtensionProfiles[slot % ExtensionProfiles.Length];

        // Seed initial files from 28 days ago
        DateTime today = DateTime.Today;
        DateTime startDay = today.AddDays(-28);

        var initRng = DeviceSeed.CreateRandom(device, $"dummy_fs_v2_{slot}");
        var folders = new List<DummyEntry>();
        for (int i = 0; i < myFolders.Count; i++)
        {
            DateTime dt = startDay.AddDays(initRng.Next(0, 12)).AddHours(initRng.Next(9, 18)).AddMinutes(initRng.Next(0, 60));
            folders.Add(new DummyEntry(myFolders[i], dt, "File folder", "", "folder", true));
        }

        var files = new List<DummyEntry>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        int initialCount = initRng.Next(8, 12);
        for (int i = 0; i < initialCount; i++)
        {
            DateTime dt = startDay.AddDays(initRng.Next(0, 5)).AddHours(initRng.Next(8, 19)).AddMinutes(initRng.Next(0, 60));
            files.Add(CreateFile(initRng, myTopics, profile, dt, usedNames, slot));
        }

        // Daily weekday simulation: every Mon-Fri (strictly skipping Saturday & Sunday),
        // delete 1-2 files and add 2-3 fresh files dated on that weekday.
        for (DateTime day = startDay.AddDays(1); day <= today; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;

            var dayRng = DeviceSeed.CreateRandom(device, $"day_{day:yyyy-MM-dd}_s{slot}");

            int toDelete = dayRng.Next(1, 3); // 1 or 2 files removed
            for (int d = 0; d < toDelete && files.Count > 7; d++)
            {
                int removeIdx = dayRng.Next(files.Count);
                usedNames.Remove(files[removeIdx].Name);
                files.RemoveAt(removeIdx);
            }

            int toAdd = dayRng.Next(2, 4); // 2 or 3 files added
            for (int a = 0; a < toAdd; a++)
            {
                DateTime stamp = day.AddHours(dayRng.Next(8, 19)).AddMinutes(dayRng.Next(0, 60));
                files.Add(CreateFile(dayRng, myTopics, profile, stamp, usedNames, slot));
            }

            // Keep folder cleanly bounded while preserving newest daily additions
            while (files.Count > 22)
            {
                int oldestIdx = 0;
                for (int k = 1; k < files.Count; k++)
                {
                    if (files[k].Modified < files[oldestIdx].Modified)
                        oldestIdx = k;
                }
                usedNames.Remove(files[oldestIdx].Name);
                files.RemoveAt(oldestIdx);
            }
        }

        files.Sort((a, b) => b.Modified.CompareTo(a.Modified));

        var result = new List<DummyEntry>(folders.Count + files.Count);
        result.AddRange(folders);
        result.AddRange(files);
        return result;
    }

    private static DummyEntry CreateFile(
        Random rng,
        List<string> topics,
        (string Ext, string TypeLabel, int MinKb, int MaxKb)[] profile,
        DateTime stamp,
        HashSet<string> usedNames,
        int slot)
    {
        var spec = profile[rng.Next(profile.Length)];
        string name;

        if (spec.Ext == "png")
        {
            // Random PNG names (icon symbol only, never real image thumbnails)
            string prefix = PngPrefixes[(slot * 3 + rng.Next(PngPrefixes.Length)) % PngPrefixes.Length];
            int style = rng.Next(3);
            name = style switch
            {
                0 => $"{prefix}_{stamp:yyyyMMdd}_{rng.Next(100, 999)}.png",
                1 => $"{prefix}_{rng.Next(1000, 9999)}.png",
                _ => $"{topics[rng.Next(topics.Count)].ToLowerInvariant()}_{rng.Next(10, 999)}.png"
            };
            while (!usedNames.Add(name))
                name = $"{prefix}_{rng.Next(10000, 99999)}.png";
        }
        else
        {
            string topic = topics[rng.Next(topics.Count)];
            int num = rng.Next(100, 9999);
            name = rng.Next(3) == 0
                ? $"{topic}_{stamp:MMMdd}_{num}.{spec.Ext}"
                : $"{topic}_{num}.{spec.Ext}";
            while (!usedNames.Add(name))
                name = $"{topic}_{rng.Next(10000, 99999)}.{spec.Ext}";
        }

        int sizeKb = rng.Next(spec.MinKb, spec.MaxKb + 1);
        string sizeText = sizeKb >= 1024
            ? $"{sizeKb / 1024.0:0.0} MB"
            : $"{sizeKb:N0} KB";

        return new DummyEntry(name, stamp, spec.TypeLabel, sizeText, spec.Ext, false);
    }

    private static string DeviceKey(Device d) =>
        $"{d.IP}|{d.UserPC}|{d.Tag}|{d.OS}";
}

internal sealed class FileManagerWindow : Form
{
    private readonly System.Windows.Forms.Timer? errorTimer;
    private readonly ListView fileList = new();
    private readonly TextBox pathBox = new();
    private readonly ToolStripStatusLabel statusLabel = new();
    private readonly Stack<string> history = new();
    private readonly bool fullSelfMode;
    private string currentDir = "";

    public FileManagerWindow(Device device, string titlePrefix)
    {
        fullSelfMode = device.SelfDesktop && device.FullSelf;

        string user = fullSelfMode ? Environment.UserName : DeviceSeed.ExtractUser(device);
        string initialPath = fullSelfMode
            ? (titlePrefix == "Web File..."
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop))
            : (titlePrefix == "Web File..."
                ? $@"C:\Users\{user}\Downloads"
                : $@"C:\Users\{user}\Desktop");

        UI.Style(
            this,
            fullSelfMode
                ? $"{titlePrefix} — {Environment.MachineName} (Local Full Self)"
                : $"{titlePrefix} — {device.IP} ({device.UserPC})",
            920,
            570);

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
        pathBox.ReadOnly = !fullSelfMode;
        pathBox.BackColor = Color.White;

        topBar.Controls.Add(pathBox);
        topBar.Controls.Add(refreshBtn);
        topBar.Controls.Add(upBtn);
        topBar.Controls.Add(backBtn);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 195,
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
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        quickAccess.Nodes.Add(new TreeNode("Desktop", 0, 0) { Tag = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) });
        quickAccess.Nodes.Add(new TreeNode("Documents", 0, 0) { Tag = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) });
        quickAccess.Nodes.Add(new TreeNode("Downloads", 0, 0) { Tag = Path.Combine(userProfile, "Downloads") });
        quickAccess.Nodes.Add(new TreeNode("Pictures", 0, 0) { Tag = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) });

        var thisPc = new TreeNode("This PC", 0, 0);
        if (fullSelfMode)
        {
            foreach (var drv in DriveInfo.GetDrives())
            {
                if (!drv.IsReady)
                    continue;
                string label = string.IsNullOrWhiteSpace(drv.VolumeLabel) ? "Local Disk" : drv.VolumeLabel;
                thisPc.Nodes.Add(new TreeNode($"{label} ({drv.Name.TrimEnd('\\')})", 0, 0) { Tag = drv.RootDirectory.FullName });
            }
        }
        else
        {
            thisPc.Nodes.Add(new TreeNode("Local Disk (C:)", 0, 0));
            thisPc.Nodes.Add(new TreeNode("Shared Volume (D:)", 0, 0));
        }

        navTree.Nodes.Add(quickAccess);
        navTree.Nodes.Add(thisPc);
        navTree.ExpandAll();

        fileList.Dock = DockStyle.Fill;
        fileList.View = View.Details;
        fileList.FullRowSelect = true;
        fileList.BorderStyle = BorderStyle.FixedSingle;
        fileList.SmallImageList = VisualAssets.FileIcons;

        fileList.Columns.Add("Name", 300);
        fileList.Columns.Add("Date modified", 150);
        fileList.Columns.Add("Type", 175);
        fileList.Columns.Add("Size", 95, HorizontalAlignment.Right);

        split.Panel1.Controls.Add(navTree);
        split.Panel2.Controls.Add(fileList);

        var statusStrip = new StatusStrip { BackColor = SystemColors.Control };
        statusStrip.Items.Add(statusLabel);

        Controls.Add(split);
        Controls.Add(statusStrip);
        Controls.Add(topBar);

        if (fullSelfMode)
        {
            LoadLocalDirectory(initialPath, pushHistory: false);

            navTree.AfterSelect += (_, e) =>
            {
                if (e.Node?.Tag is string dir && Directory.Exists(dir))
                    LoadLocalDirectory(dir, pushHistory: true);
            };

            backBtn.Click += (_, _) =>
            {
                if (history.Count > 0)
                    LoadLocalDirectory(history.Pop(), pushHistory: false);
            };

            upBtn.Click += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(currentDir))
                {
                    var parent = Directory.GetParent(currentDir);
                    if (parent is not null)
                        LoadLocalDirectory(parent.FullName, pushHistory: true);
                }
            };

            refreshBtn.Click += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(currentDir))
                    LoadLocalDirectory(currentDir, pushHistory: false);
            };

            pathBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string target = pathBox.Text.Trim();
                    if (Directory.Exists(target))
                        LoadLocalDirectory(target, pushHistory: true);
                }
            };

            fileList.DoubleClick += (_, _) =>
            {
                if (fileList.SelectedItems.Count != 1)
                    return;

                if (fileList.SelectedItems[0].Tag is not string fullPath)
                    return;

                if (Directory.Exists(fullPath))
                {
                    LoadLocalDirectory(fullPath, pushHistory: true);
                }
                else if (File.Exists(fullPath))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        UI.Error(this, ex);
                    }
                }
            };
        }
        else
        {
            PopulateDummyFiles(device);

            errorTimer = new System.Windows.Forms.Timer { Interval = 2000 };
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
    }

    private void LoadLocalDirectory(string dirPath, bool pushHistory)
    {
        if (!Directory.Exists(dirPath))
            return;

        if (pushHistory && !string.IsNullOrWhiteSpace(currentDir) &&
            !string.Equals(currentDir, dirPath, StringComparison.OrdinalIgnoreCase))
        {
            history.Push(currentDir);
        }

        currentDir = dirPath;
        pathBox.Text = dirPath;

        fileList.BeginUpdate();
        try
        {
            fileList.Items.Clear();
            var di = new DirectoryInfo(dirPath);

            try
            {
                foreach (var sub in di.EnumerateDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
                {
                    fileList.Items.Add(new ListViewItem(
                        [sub.Name, sub.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), "File folder", ""])
                    {
                        ImageKey = "folder",
                        Tag = sub.FullName
                    });
                }
            }
            catch { }

            try
            {
                foreach (var fi in di.EnumerateFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                {
                    string ext = fi.Extension.TrimStart('.').ToUpperInvariant();
                    string typeLabel = string.IsNullOrWhiteSpace(ext) ? "File" : $"{ext} File";
                    string sizeText = fi.Length >= 1024 * 1024
                        ? $"{fi.Length / (1024.0 * 1024.0):0.0} MB"
                        : $"{Math.Max(1, fi.Length / 1024):N0} KB";

                    fileList.Items.Add(new ListViewItem(
                        [fi.Name, fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), typeLabel, sizeText])
                    {
                        ImageKey = VisualAssets.FileIconKeyForExtension(fi.Extension),
                        Tag = fi.FullName
                    });
                }
            }
            catch { }
        }
        finally
        {
            fileList.EndUpdate();
        }

        statusLabel.Text = $"{fileList.Items.Count} items  |  Local PC ({Environment.MachineName})";
    }

    private void PopulateDummyFiles(Device device)
    {
        fileList.BeginUpdate();
        try
        {
            fileList.Items.Clear();
            var entries = DummyFileEngine.BuildEntries(device);
            foreach (var entry in entries)
            {
                fileList.Items.Add(new ListViewItem(
                    [entry.Name, entry.Modified.ToString("yyyy-MM-dd HH:mm"), entry.TypeLabel, entry.SizeLabel])
                {
                    ImageKey = entry.IconKey
                });
            }
        }
        finally
        {
            fileList.EndUpdate();
        }

        statusLabel.Text = $"{fileList.Items.Count} items  |  Connected: {device.IP}";
    }
}

internal sealed class TerminalWindow : Form
{
    private readonly RichTextBox output = new();
    private readonly TextBox input = new();
    private readonly Label promptLabel = new();
    private readonly Device device;
    private readonly bool fullSelfMode;
    private string currentDir;
    private string promptPrefix;

    public TerminalWindow(Device target, string mode)
    {
        device = target;
        fullSelfMode = device.SelfDesktop && device.FullSelf;
        string user = fullSelfMode ? Environment.UserName : DeviceSeed.ExtractUser(device);
        currentDir = fullSelfMode
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : $@"C:\Users\{user}";
        promptPrefix = currentDir + "> ";

        UI.Style(
            this,
            fullSelfMode ? $"{mode} — {Environment.MachineName} (Local Full Self)" : $"{mode} — {device.IP}",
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

        promptLabel.Text = promptPrefix;
        promptLabel.AutoSize = true;
        promptLabel.Dock = DockStyle.Left;
        promptLabel.ForeColor = Color.FromArgb(74, 222, 128);
        promptLabel.Font = new Font("Consolas", 10F);
        promptLabel.TextAlign = ContentAlignment.MiddleLeft;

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

        sb.AppendLine($"Microsoft Windows [{Environment.OSVersion.Version}]");
        sb.AppendLine("(c) Microsoft Corporation. All rights reserved.");
        sb.AppendLine();

        if (fullSelfMode)
        {
            sb.AppendLine($"[*] Local Full Self console attached to {Environment.MachineName} ({Environment.UserName})");
            sb.AppendLine($"[*] Working directory: {currentDir}");
            sb.AppendLine("[*] Type 'help' for available local commands (dir, cd, whoami, hostname, ipconfig, ver, cld, cev, gli, cls, exit).");
            if (mode is "Shutdown" or "Restart" or "Standby")
                sb.AppendLine($"[*] Power action '{mode}' is simulated safely in teaching mode (host OS is not powered off).");
            sb.AppendLine();
            output.Text = sb.ToString();
            output.SelectionStart = output.TextLength;
            output.ScrollToCaret();
            return;
        }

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

        if (fullSelfMode)
        {
            if (cmd.Equals("whoami", StringComparison.OrdinalIgnoreCase))
            {
                output.AppendText($@"{Environment.UserDomainName}\{Environment.UserName}{Environment.NewLine}{Environment.NewLine}");
            }
            else if (cmd.Equals("hostname", StringComparison.OrdinalIgnoreCase))
            {
                output.AppendText($"{Environment.MachineName}{Environment.NewLine}{Environment.NewLine}");
            }
            else if (cmd.Equals("ver", StringComparison.OrdinalIgnoreCase))
            {
                output.AppendText($"{Environment.OSVersion}{Environment.NewLine}{Environment.NewLine}");
            }
            else if (cmd.Equals("pwd", StringComparison.OrdinalIgnoreCase))
            {
                output.AppendText($"{currentDir}{Environment.NewLine}{Environment.NewLine}");
            }
            else if (cmd.Equals("dir", StringComparison.OrdinalIgnoreCase) || cmd.Equals("ls", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var di = new DirectoryInfo(currentDir);
                    output.AppendText($" Directory of {currentDir}{Environment.NewLine}{Environment.NewLine}");
                    foreach (var d in di.EnumerateDirectories().Take(40))
                        output.AppendText($"{d.LastWriteTime:yyyy-MM-dd HH:mm}    <DIR>          {d.Name}{Environment.NewLine}");
                    foreach (var f in di.EnumerateFiles().Take(60))
                        output.AppendText($"{f.LastWriteTime:yyyy-MM-dd HH:mm}    {f.Length,12:N0}   {f.Name}{Environment.NewLine}");
                    output.AppendText(Environment.NewLine);
                }
                catch (Exception ex)
                {
                    output.AppendText($"Access error: {ex.Message}{Environment.NewLine}{Environment.NewLine}");
                }
            }
            else if (cmd.StartsWith("cd ", StringComparison.OrdinalIgnoreCase))
            {
                string target = cmd[3..].Trim().Trim('"');
                string next = target == ".."
                    ? (Directory.GetParent(currentDir)?.FullName ?? currentDir)
                    : (Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(currentDir, target)));

                if (Directory.Exists(next))
                {
                    currentDir = next;
                    promptPrefix = currentDir + "> ";
                    promptLabel.Text = promptPrefix;
                    output.AppendText(Environment.NewLine);
                }
                else
                {
                    output.AppendText($"The system cannot find the path specified: {target}{Environment.NewLine}{Environment.NewLine}");
                }
            }
            else if (cmd.Equals("ipconfig", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
                {
                    var ips = ni.GetIPProperties().UnicastAddresses
                        .Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        .Select(a => a.Address.ToString())
                        .ToList();
                    if (ips.Count == 0)
                        continue;
                    output.AppendText($"Adapter {ni.Name}:{Environment.NewLine}");
                    foreach (var ip in ips)
                        output.AppendText($"   IPv4 Address . . . . . . . . . : {ip}{Environment.NewLine}");
                }
                output.AppendText(Environment.NewLine);
            }
            else if (cmd.Equals("cld", StringComparison.OrdinalIgnoreCase))
            {
                PrintCld();
            }
            else if (cmd.Equals("cev", StringComparison.OrdinalIgnoreCase))
            {
                PrintCev();
            }
            else if (cmd.Equals("gli", StringComparison.OrdinalIgnoreCase))
            {
                string content = Store.LoadGli();
                output.AppendText((string.IsNullOrEmpty(content) ? "(empty)" : content) + Environment.NewLine + Environment.NewLine);
            }
            else if (cmd.Equals("help", StringComparison.OrdinalIgnoreCase) || cmd.Equals("ceh", StringComparison.OrdinalIgnoreCase))
            {
                output.AppendText($"Local Full Self commands: dir, cd <folder>, pwd, whoami, hostname, ipconfig, ver, cld, cev, gli, cls, exit{Environment.NewLine}{Environment.NewLine}");
            }
            else
            {
                output.AppendText($"Unknown local command '{cmd}'. Type 'help' to list supported commands.{Environment.NewLine}{Environment.NewLine}");
            }

            output.SelectionStart = output.TextLength;
            output.ScrollToCaret();
            return;
        }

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
            PrintCev();
        }
        else if (cmd.Equals("cld", StringComparison.OrdinalIgnoreCase))
        {
            PrintCld();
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

    private void PrintCev()
    {
        foreach (var (h, v) in UI.Headers.Zip(device.Values()))
            output.AppendText($"  {h + ":",-18} {v}{Environment.NewLine}");
        output.AppendText(Environment.NewLine);
    }

    private void PrintCld()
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
}

internal sealed class TcpConnectionsWindow : Form
{
    public TcpConnectionsWindow(Device device)
    {
        bool fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf
                ? $"TCP Connections — {Environment.MachineName} (Local Full Self)"
                : $"TCP Connections — {device.IP} ({device.UserPC})",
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

        var statusLabel = new ToolStripStatusLabel();

        void Populate()
        {
            list.BeginUpdate();
            list.Items.Clear();

            if (fullSelf)
            {
                try
                {
                    var props = IPGlobalProperties.GetIPGlobalProperties();
                    foreach (var conn in props.GetActiveTcpConnections().Take(120))
                    {
                        list.Items.Add(new ListViewItem(
                        [
                            "Local TCP",
                            conn.LocalEndPoint.Address.ToString(),
                            conn.LocalEndPoint.Port.ToString(),
                            conn.RemoteEndPoint.Address.ToString(),
                            conn.RemoteEndPoint.Port.ToString(),
                            conn.State.ToString().ToUpperInvariant()
                        ]));
                    }
                    foreach (var ep in props.GetActiveTcpListeners().Take(60))
                    {
                        list.Items.Add(new ListViewItem(
                        [
                            "Local Listener",
                            ep.Address.ToString(),
                            ep.Port.ToString(),
                            "0.0.0.0",
                            "0",
                            "LISTENING"
                        ]));
                    }
                }
                catch { }
            }
            else
            {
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
            }

            list.EndUpdate();
            statusLabel.Text = fullSelf
                ? $"Live local TCP endpoints: {list.Items.Count}  |  Host: {Environment.MachineName}"
                : $"Active TCP endpoints: {list.Items.Count}  |  Host: {device.IP}";
        }

        Populate();

        refresh.Click += (_, _) => Populate();
        close.Click += (_, _) => Close();

        var statusBar = new StatusStrip { BackColor = SystemColors.Control };
        statusBar.Items.Add(statusLabel);

        Controls.Add(list);
        Controls.Add(statusBar);
        Controls.Add(toolbar);
    }
}

internal sealed class TaskManagerWindow : Form
{
    private readonly System.Windows.Forms.Timer tickTimer = new() { Interval = 2500 };
    private readonly ListView list = new();
    private readonly ToolStripStatusLabel summary = new();
    private readonly Random liveRng = new();
    private readonly bool fullSelf;

    public TaskManagerWindow(Device device)
    {
        fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf
                ? $"Task Manager — {Environment.MachineName} (Local Full Self)"
                : $"Task Manager — {device.IP} ({device.UserPC})",
            860,
            530);

        Icon = VisualAssets.TaskManagerIcon;

        list.Dock = DockStyle.Fill;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.GridLines = true;
        list.BorderStyle = BorderStyle.FixedSingle;

        list.Columns.Add("Name", 220);
        list.Columns.Add("PID", 75);
        list.Columns.Add("Status", 95);
        list.Columns.Add(fullSelf ? "Threads" : "CPU", 80);
        list.Columns.Add("Memory", 105);
        list.Columns.Add("User", 160);

        var statusBar = new StatusStrip { BackColor = SystemColors.Control };
        statusBar.Items.Add(summary);

        if (fullSelf)
        {
            void RefreshLocalProcesses()
            {
                list.BeginUpdate();
                try
                {
                    list.Items.Clear();
                    var procs = Process.GetProcesses();
                    long totalMb = 0;
                    foreach (var p in procs.OrderByDescending(x => SafeWorkingSet(x)).Take(90))
                    {
                        long mb = SafeWorkingSet(p) / (1024 * 1024);
                        totalMb += mb;
                        int threads = SafeThreadCount(p);
                        string state = SafeResponding(p) ? "Running" : "Not responding";
                        list.Items.Add(new ListViewItem(
                            [p.ProcessName + ".exe", p.Id.ToString(), state, threads.ToString(), $"{mb:N0} MB", Environment.UserName]));
                        p.Dispose();
                    }
                    summary.Text = $"Local Processes: {procs.Length} (showing top {list.Items.Count})  |  Memory (shown): {totalMb:N0} MB";
                }
                finally
                {
                    list.EndUpdate();
                }
            }

            RefreshLocalProcesses();
            tickTimer.Tick += (_, _) => RefreshLocalProcesses();
            tickTimer.Start();
        }
        else
        {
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
        }

        FormClosed += (_, _) =>
        {
            tickTimer.Stop();
            tickTimer.Dispose();
        };

        Controls.Add(list);
        Controls.Add(statusBar);
    }

    private static long SafeWorkingSet(Process p) { try { return p.WorkingSet64; } catch { return 0; } }
    private static int SafeThreadCount(Process p) { try { return p.Threads.Count; } catch { return 0; } }
    private static bool SafeResponding(Process p) { try { return p.Responding; } catch { return true; } }
}

internal sealed class StartupManagerWindow : Form
{
    public StartupManagerWindow(Device device)
    {
        bool fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf
                ? $"Startup Manager — {Environment.MachineName} (Local Full Self)"
                : $"Startup Manager — {device.IP} ({device.UserPC})",
            880,
            470);

        Icon = VisualAssets.StartupIcon;

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BorderStyle = BorderStyle.FixedSingle
        };

        list.Columns.Add("Name", 185);
        list.Columns.Add(fullSelf ? "Command / Target" : "Publisher", 260);
        list.Columns.Add("Status", 90);
        list.Columns.Add("Startup Impact", 105);
        list.Columns.Add("Location", 230);

        if (fullSelf)
        {
            LoadRunKey(list, Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU");
            LoadRunKey(list, Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKLM");
        }
        else
        {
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

    private static void LoadRunKey(ListView list, RegistryKey root, string subPath, string hiveLabel)
    {
        try
        {
            using var key = root.OpenSubKey(subPath, writable: false);
            if (key is null)
                return;

            foreach (string name in key.GetValueNames())
            {
                string val = key.GetValue(name)?.ToString() ?? "";
                list.Items.Add(new ListViewItem([name, val, "Enabled", "Local", $@"{hiveLabel}\{subPath}"]));
            }
        }
        catch { }
    }
}

internal sealed class RegistryEditorWindow : Form
{
    public RegistryEditorWindow(Device device)
    {
        bool fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf
                ? $"Registry Editor — {Environment.MachineName} (Local Read-Only)"
                : $"Registry Editor — {device.IP} ({device.UserPC})",
            920,
            550);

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
            SplitterDistance = 270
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

        values.Columns.Add("Name", 200);
        values.Columns.Add("Type", 120);
        values.Columns.Add("Data", 310);

        if (fullSelf)
        {
            var root = new TreeNode("Computer");
            var hkcu = new TreeNode("HKEY_CURRENT_USER") { Tag = (Registry.CurrentUser, "") };
            hkcu.Nodes.Add(new TreeNode("..."));
            var hklm = new TreeNode("HKEY_LOCAL_MACHINE") { Tag = (Registry.LocalMachine, "") };
            hklm.Nodes.Add(new TreeNode("..."));
            root.Nodes.Add(hkcu);
            root.Nodes.Add(hklm);
            tree.Nodes.Add(root);
            root.Expand();

            tree.BeforeExpand += (_, e) =>
            {
                if (e.Node?.Tag is not ValueTuple<RegistryKey, string> info)
                    return;

                if (e.Node.Nodes.Count == 1 && e.Node.Nodes[0].Text == "...")
                {
                    e.Node.Nodes.Clear();
                    try
                    {
                        using var key = string.IsNullOrEmpty(info.Item2)
                            ? info.Item1
                            : info.Item1.OpenSubKey(info.Item2, writable: false);
                        if (key is null)
                            return;

                        foreach (string sub in key.GetSubKeyNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Take(80))
                        {
                            string subPath = string.IsNullOrEmpty(info.Item2) ? sub : info.Item2 + "\\" + sub;
                            var child = new TreeNode(sub) { Tag = (info.Item1, subPath) };
                            child.Nodes.Add(new TreeNode("..."));
                            e.Node.Nodes.Add(child);
                        }
                    }
                    catch { }
                }
            };

            tree.AfterSelect += (_, e) =>
            {
                if (e.Node is null)
                    return;

                pathBar.Text = e.Node.FullPath;
                values.Items.Clear();

                if (e.Node.Tag is not ValueTuple<RegistryKey, string> info)
                    return;

                try
                {
                    using var key = string.IsNullOrEmpty(info.Item2)
                        ? info.Item1
                        : info.Item1.OpenSubKey(info.Item2, writable: false);
                    if (key is null)
                        return;

                    foreach (string name in key.GetValueNames())
                    {
                        string display = string.IsNullOrEmpty(name) ? "(Default)" : name;
                        string kind = key.GetValueKind(name).ToString().ToUpperInvariant();
                        object? raw = key.GetValue(name);
                        string data = raw is byte[] bytes
                            ? string.Join(" ", bytes.Take(16).Select(b => b.ToString("X2")))
                            : (raw?.ToString() ?? "(value not set)");
                        values.Items.Add(new ListViewItem([display, kind, data]));
                    }
                }
                catch (Exception ex)
                {
                    values.Items.Add(new ListViewItem(["(Access restricted)", "INFO", ex.Message]));
                }
            };

            hkcu.Expand();
        }
        else
        {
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
        }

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
    private long lastNetBytes;

    public ActivityMonitorWindow(Device device)
    {
        bool fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf
                ? $"Activity Monitor — {Environment.MachineName} (Local Full Self)"
                : $"Activity Monitor — {device.IP} ({device.UserPC})",
            820,
            520);

        Icon = VisualAssets.ActivityIcon;

        for (int i = 0; i < 40; i++)
        {
            cpuHistory.Enqueue(fullSelf ? 0 : rng.Next(8, 35));
            netHistory.Enqueue(fullSelf ? 0 : rng.Next(5, 40));
        }

        if (fullSelf)
            lastNetBytes = GetLocalNetworkBytes();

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
            int metric1;
            int netKb;

            if (fullSelf)
            {
                int procCount = Process.GetProcesses().Length;
                metric1 = Math.Clamp(procCount / 3, 5, 100);
                long nowBytes = GetLocalNetworkBytes();
                netKb = (int)Math.Clamp((nowBytes - lastNetBytes) / 1024, 0, 100);
                lastNetBytes = nowBytes;

                statsLabel.Text = $"Local PC: {Environment.MachineName}  |  Processes: {procCount}  |  Network: {netKb} KB/s  |  Cores: {Environment.ProcessorCount}";
                feed.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}  Local telemetry sampled ({procCount} processes, {netKb} KB/s)");
            }
            else
            {
                metric1 = rng.Next(6, 48);
                netKb = rng.Next(4, 65);
                statsLabel.Text = $"Host: {device.IP}  |  CPU: {metric1}%  |  Network: {netKb} KB/s  |  Status: {device.UserStatus}";
                feed.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}  {activities[rng.Next(activities.Length)]}");
            }

            cpuHistory.Dequeue();
            cpuHistory.Enqueue(metric1);

            netHistory.Dequeue();
            netHistory.Enqueue(netKb);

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

    private static long GetLocalNetworkBytes()
    {
        long total = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                var stats = ni.GetIPv4Statistics();
                total += stats.BytesReceived + stats.BytesSent;
            }
        }
        catch { }
        return total;
    }

    private void DrawCharts(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);

        int halfW = (bounds.Width - 30) / 2;
        var leftRect = new Rectangle(10, 12, halfW, bounds.Height - 24);
        var rightRect = new Rectangle(leftRect.Right + 10, 12, halfW, bounds.Height - 24);

        DrawSingleChart(g, leftRect, "System Load (%)", cpuHistory.ToArray(), Color.FromArgb(0, 120, 215));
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
        bool fullSelf = device.SelfDesktop && device.FullSelf;

        UI.Style(
            this,
            fullSelf ? $"Support Preview — {Environment.MachineName} (Local Full Self)" : $"Support Preview — {device.IP}",
            540,
            360);

        Icon = VisualAssets.SupportIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        string text;
        if (fullSelf)
        {
            var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
            string drives = string.Join(", ", DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name.TrimEnd('\\')));
            text =
                $"Local PC Support Overview (Full Self){Environment.NewLine}" +
                $"----------------------------------------{Environment.NewLine}" +
                $"Computer Name:     {Environment.MachineName}{Environment.NewLine}" +
                $"Signed-In User:    {Environment.UserDomainName}\\{Environment.UserName}{Environment.NewLine}" +
                $"Operating System:  {Environment.OSVersion}{Environment.NewLine}" +
                $"CPU Cores:         {Environment.ProcessorCount}{Environment.NewLine}" +
                $"System Uptime:     {(int)uptime.TotalHours}h {uptime.Minutes}m{Environment.NewLine}" +
                $"Ready Drives:      {drives}{Environment.NewLine}{Environment.NewLine}" +
                $"Support Channel:   Local Teaching Mode Active";
        }
        else
        {
            text =
                $"Remote Support Session Overview{Environment.NewLine}" +
                $"----------------------------------------{Environment.NewLine}" +
                $"IP Address:        {device.IP}{Environment.NewLine}" +
                $"User@PC:           {device.UserPC}{Environment.NewLine}" +
                $"Operating System:  {device.OS}{Environment.NewLine}" +
                $"Country:           {device.Country}{Environment.NewLine}" +
                $"Account Type:      {device.AccountType}{Environment.NewLine}" +
                $"Client Status:     {device.Status} ({device.UserStatus}){Environment.NewLine}{Environment.NewLine}" +
                $"Support Channel:   Ready";
        }

        var box = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.White,
            Font = new Font("Segoe UI", 9.5F),
            BorderStyle = BorderStyle.None,
            Text = text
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
            540,
            600);

        StartPosition =
            FormStartPosition.CenterParent;

        FormBorderStyle =
            FormBorderStyle.FixedDialog;

        MaximizeBox = MinimizeBox = false;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 22,
            Padding = new Padding(16)
        };

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 145));

        table.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < 9; i++)
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var fields = new TextBox[9];
        var values = current?.Values() ?? new string[9];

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

        // Row 9: Glitch toggle
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        var glitchToggle = new ToggleSwitch
        {
            Checked = current?.Glitch ?? false,
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(
            new Label { Text = "Glitch:", Anchor = AnchorStyles.Left, AutoSize = true },
            0, 9);
        table.Controls.Add(glitchToggle, 1, 9);

        // Row 10: Self (local PC desktop preview) toggle
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        var selfToggle = new ToggleSwitch
        {
            Checked = current?.SelfDesktop ?? false,
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(
            new Label { Text = "Self:", Anchor = AnchorStyles.Left, AutoSize = true },
            0, 10);
        table.Controls.Add(selfToggle, 1, 10);

        // Row 11: Full Self toggle (only visible when Self is enabled)
        var fullSelfRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(fullSelfRowStyle);
        var fullSelfLabel = new Label
        {
            Text = "Full Self:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var fullSelfToggle = new ToggleSwitch
        {
            Checked = (current?.SelfDesktop ?? false) && (current?.FullSelf ?? false),
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(fullSelfLabel, 0, 11);
        table.Controls.Add(fullSelfToggle, 1, 11);

        // Row 12: Show login screen toggle
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        var loginToggle = new ToggleSwitch
        {
            Checked = current?.ShowLoginScreen ?? false,
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(
            new Label { Text = "Show login screen:", Anchor = AnchorStyles.Left, AutoSize = true },
            0, 12);
        table.Controls.Add(loginToggle, 1, 12);

        // Row 13: Close automatically toggle (only when login screen is enabled)
        var autoCloseRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(autoCloseRowStyle);
        var autoCloseLabel = new Label
        {
            Text = "Close automatically:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var autoCloseToggle = new ToggleSwitch
        {
            Checked = current?.AutoCloseLogin ?? false,
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(autoCloseLabel, 0, 13);
        table.Controls.Add(autoCloseToggle, 1, 13);

        // Row 14: Windows version (conditional)
        var versionRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(versionRowStyle);
        var versionLabel = new Label
        {
            Text = "Windows version:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var versionCombo = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        versionCombo.Items.AddRange(["Windows 7", "Windows 10", "Windows 11"]);
        string initialVer = WallpaperStudio.NormalizeVersion(current?.LoginWindowsVersion);
        versionCombo.SelectedItem = initialVer;
        table.Controls.Add(versionLabel, 0, 14);
        table.Controls.Add(versionCombo, 1, 14);

        // Row 15: Login screen name (conditional)
        var loginNameRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(loginNameRowStyle);
        var loginNameLabel = new Label
        {
            Text = "Login name:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var loginNameBox = new TextBox
        {
            Text = current?.LoginDisplayName ?? "",
            Dock = DockStyle.Fill,
            MaxLength = 120,
            PlaceholderText = "Name shown on login screen"
        };
        table.Controls.Add(loginNameLabel, 0, 15);
        table.Controls.Add(loginNameBox, 1, 15);

        // Row 16: Login password (conditional)
        var loginPwdRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(loginPwdRowStyle);
        var loginPwdLabel = new Label
        {
            Text = "Login password:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var loginPwdBox = new TextBox
        {
            Text = string.IsNullOrEmpty(current?.LoginPassword) ? "Bradon123" : current.LoginPassword,
            Dock = DockStyle.Fill,
            MaxLength = 128,
            PlaceholderText = "Password for dummy login screen"
        };
        table.Controls.Add(loginPwdLabel, 0, 16);
        table.Controls.Add(loginPwdBox, 1, 16);

        // Row 17: Upload wallpaper (optional, conditional)
        var wallpaperRowStyle = new RowStyle(SizeType.Absolute, 36);
        table.RowStyles.Add(wallpaperRowStyle);
        var wallpaperLabel = new Label
        {
            Text = "Wallpaper (optional):",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };

        string selectedWallpaperPath = current?.LoginWallpaperPath ?? "";

        var wallpaperPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoSize = false,
            Margin = new Padding(0)
        };

        var uploadBtn = new Button
        {
            Text = "Upload wallpaper",
            AutoSize = true
        };

        var clearWallBtn = new Button
        {
            Text = "Clear",
            AutoSize = true,
            Visible = !string.IsNullOrWhiteSpace(selectedWallpaperPath)
        };

        var wallStatus = new Label
        {
            AutoSize = true,
            ForeColor = Color.DimGray,
            Padding = new Padding(4, 6, 0, 0),
            Text = string.IsNullOrWhiteSpace(selectedWallpaperPath)
                ? "Online HD (shuffled)"
                : Path.GetFileName(selectedWallpaperPath)
        };

        uploadBtn.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Select login screen wallpaper",
                Filter = "Image files (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|All files (*.*)|*.*"
            };

            if (ofd.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                selectedWallpaperPath = Store.SaveWallpaperCopy(ofd.FileName);
                wallStatus.Text = Path.GetFileName(ofd.FileName);
                clearWallBtn.Visible = true;
            }
            catch (Exception ex)
            {
                UI.Error(this, ex);
            }
        };

        clearWallBtn.Click += (_, _) =>
        {
            selectedWallpaperPath = "";
            wallStatus.Text = "Online HD (shuffled)";
            clearWallBtn.Visible = false;
        };

        wallpaperPanel.Controls.AddRange([uploadBtn, clearWallBtn, wallStatus]);
        table.Controls.Add(wallpaperLabel, 0, 17);
        table.Controls.Add(wallpaperPanel, 1, 17);

        // Row 18: Show desktop toggle
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        var showDesktopToggle = new ToggleSwitch
        {
            Checked = current?.ShowDesktop ?? false,
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(
            new Label { Text = "Show desktop:", Anchor = AnchorStyles.Left, AutoSize = true },
            0, 18);
        table.Controls.Add(showDesktopToggle, 1, 18);

        // Row 19: Close after 20 seconds toggle (only visible when Show desktop is enabled)
        var closeDesktop20sRowStyle = new RowStyle(SizeType.Absolute, 32);
        table.RowStyles.Add(closeDesktop20sRowStyle);
        var closeDesktop20sLabel = new Label
        {
            Text = "Close after 20 seconds:",
            Anchor = AnchorStyles.Left,
            AutoSize = true
        };
        var closeDesktop20sToggle = new ToggleSwitch
        {
            Checked = (current?.ShowDesktop ?? false) && (current?.CloseDesktopAfter20s ?? false),
            Anchor = AnchorStyles.Left
        };
        table.Controls.Add(closeDesktop20sLabel, 0, 19);
        table.Controls.Add(closeDesktop20sToggle, 1, 19);

        // Row 20: Note
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        var note = new Label
        {
            Text = "Country accepts a name or ISO code.",
            ForeColor = Color.DimGray,
            AutoSize = true
        };
        table.Controls.Add(note, 0, 20);
        table.SetColumnSpan(note, 2);

        // Row 21: Buttons
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var save = new Button { Text = "Save", AutoSize = true };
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
        table.Controls.Add(buttons, 1, 21);

        void UpdateConditionalRows()
        {
            bool showFullSelf = selfToggle.Checked;
            if (!showFullSelf)
                fullSelfToggle.Checked = false;
            fullSelfLabel.Visible = fullSelfToggle.Visible = showFullSelf;
            fullSelfRowStyle.Height = showFullSelf ? 32 : 0;

            bool showLogin = loginToggle.Checked;
            bool showDesktop = showDesktopToggle.Checked;
            if (!showDesktop)
                closeDesktop20sToggle.Checked = false;
            bool showOsAndWall = showLogin || showDesktop;

            autoCloseLabel.Visible = autoCloseToggle.Visible = showLogin;
            versionLabel.Visible = versionCombo.Visible = showOsAndWall;
            loginNameLabel.Visible = loginNameBox.Visible = showLogin;
            loginPwdLabel.Visible = loginPwdBox.Visible = showLogin;
            wallpaperLabel.Visible = wallpaperPanel.Visible = showOsAndWall;
            closeDesktop20sLabel.Visible = closeDesktop20sToggle.Visible = showDesktop;

            autoCloseRowStyle.Height = showLogin ? 32 : 0;
            versionRowStyle.Height = showOsAndWall ? 32 : 0;
            loginNameRowStyle.Height = showLogin ? 32 : 0;
            loginPwdRowStyle.Height = showLogin ? 32 : 0;
            wallpaperRowStyle.Height = showOsAndWall ? 36 : 0;
            closeDesktop20sRowStyle.Height = showDesktop ? 32 : 0;

            int height = 520
                + (showFullSelf ? 32 : 0)
                + (showLogin ? 96 : 0)
                + (showOsAndWall ? 68 : 0)
                + (showDesktop ? 32 : 0);
            ClientSize = new Size(524, height);
        }

        selfToggle.CheckedChanged += (_, _) => UpdateConditionalRows();
        loginToggle.CheckedChanged += (_, _) => UpdateConditionalRows();
        showDesktopToggle.CheckedChanged += (_, _) => UpdateConditionalRows();

        Controls.Add(table);
        UpdateConditionalRows();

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
                Glitch = glitchToggle.Checked,
                SelfDesktop = selfToggle.Checked,
                FullSelf = selfToggle.Checked && fullSelfToggle.Checked,
                ShowLoginScreen = loginToggle.Checked,
                AutoCloseLogin = loginToggle.Checked && autoCloseToggle.Checked,
                LoginWindowsVersion = versionCombo.SelectedItem?.ToString() ?? "Windows 10",
                LoginDisplayName = loginNameBox.Text.Trim(),
                LoginPassword = string.IsNullOrEmpty(loginPwdBox.Text) ? "Bradon123" : loginPwdBox.Text,
                LoginWallpaperPath = selectedWallpaperPath,
                ShowDesktop = showDesktopToggle.Checked,
                CloseDesktopAfter20s = showDesktopToggle.Checked && closeDesktop20sToggle.Checked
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
