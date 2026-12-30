using System.IO;
using System.Net;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Launchpad.Services;

namespace Launchpad;

/// <summary>
/// Launchpad.exe --selftest: the logic that decides what is installed, what is newer, what gets run and which notice is
/// due, checked without the network and without touching the real apps, their cards or their trial clocks (a scratch
/// registry key and temp folders, removed afterwards). Report in %TEMP%\launchpad-selftest.txt; exit code = failures.
/// </summary>
public static class SelfTest
{
    private static int _failed;
    private static StreamWriter? _log;

    public static int Run()
    {
        _log = new StreamWriter(Path.Combine(Path.GetTempPath(), "launchpad-selftest.txt")) { AutoFlush = true };
        var temp = Directory.CreateTempSubdirectory("launchpad-selftest-").FullName;
        try
        {
            Versions();
            Assets();
            FeedsParse();
            Cards(temp);
            Trials(temp);
            Notices(temp);
            Staging(temp);
            SelfUpdate(temp);
            Registration(temp);
            Counting();
            Wording();
            Layout();
            Offline(temp);
            RateLimit(temp);
        }
        catch (Exception ex) { Check(false, $"crashed: {ex}"); }
        finally
        {
            try { Directory.Delete(temp, true); } catch (IOException) { }
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\ProtagonistLabs\TrialTest\launchpad-selftest", throwOnMissingSubKey: false);
        }
        _log.WriteLine(_failed == 0 ? "ALL OK" : $"{_failed} FAILED");
        _log.Dispose();
        return _failed;
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) _failed++;
        _log!.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    }

    private static void Versions()
    {
        Check(Detect.Parse("1.0.53") == new Version(1, 0, 53), "plain version");
        Check(Detect.Parse("v4.5.5") == new Version(4, 5, 5), "tag with v");
        Check(Detect.Parse("1.14.1-beta") == new Version(1, 14, 1), "suffix ignored");
        Check(Detect.Parse("2.3") == new Version(2, 3, 0), "two parts");
        Check(Detect.Parse("trial") is null && Detect.Parse("") is null && Detect.Parse(null) is null, "not a version");
        Check(Detect.Parse("1.0.53") > Detect.Parse("1.0.9"), "1.0.53 is newer than 1.0.9 (numbers, not text)");
    }

    /// <summary>Each app picks its installer among its latest release's real file names (26.10.2026).</summary>
    private static void Assets()
    {
        var releases = new Dictionary<string, string[]>
        {
            ["filelabs"] = ["FileLabs-1.0.53-setup.exe"],
            ["sysoptimizer"] = ["Sysoptimizer-1.21.2-setup.exe", "Sysoptimizer.exe"],
            ["lume"] = ["latest.yml", "Lume-0.5.2-portable.exe", "Lume-0.5.2-x64.exe", "Lume-0.5.2-x64.exe.blockmap"],
            ["steamradar"] = ["SteamRadar-0.9.1-portabil.exe", "SteamRadar-0.9.1-setup.exe"],
            ["glaze"] = ["Glaze-2.2.1-portable.exe", "Glaze-Setup-2.2.1.exe", "latest.yml"],
            ["uproot"] = ["Uproot-1.0.5-setup.exe", "Uproot.exe"],
            ["hotkeyscan"] = ["HotkeyScan.exe", "README.md"],
            ["autoclicker"] = ["Auto.Clicker.exe"],
            ["cursorselector"] = ["Cursor-Selector-1.4.1-with-cursors.zip", "CursorSelector.exe"],
            ["shelf"] = ["Shelf-Setup.exe", "Shelf-Trial-Setup.exe", "Shelf.Setup.4.5.5.exe"],
            ["nexus"] = ["Nexus-Setup-0.6.0.exe"],
            ["displaylabs"] = ["DisplayLabs-v1.0.0-setup.exe"],
            ["maillabs"] = ["latest.json", "MailLabs-v0.16.3-setup.exe"],
            ["disklabs"] = ["DiskLabs-1.0.0-setup.exe", "DiskLabs.exe"],
            ["consolelabs"] = ["ConsoleLabs-1.0.1-setup.exe"],
            ["desklabs"] = ["DeskLabs-v0.6.0-setup.exe"],
            ["archivelabs"] = ["ArchiveLabs-v1.1.2-setup.exe"],
            ["netlabs-home"] = ["netlabs-home-1.9.4-linux-x64.tar.gz", "netlabs-home-1.9.4-osx-arm64.tar.gz", "netlabs-home-1.9.4-windows-x64-setup.exe", "netlabs-home_1.9.4_amd64.deb"],
        };
        var want = new Dictionary<string, string>
        {
            ["filelabs"] = "FileLabs-1.0.53-setup.exe", ["sysoptimizer"] = "Sysoptimizer-1.21.2-setup.exe", ["lume"] = "Lume-0.5.2-x64.exe",
            ["steamradar"] = "SteamRadar-0.9.1-setup.exe", ["glaze"] = "Glaze-Setup-2.2.1.exe", ["uproot"] = "Uproot-1.0.5-setup.exe",
            ["hotkeyscan"] = "HotkeyScan.exe", ["displaylabs"] = "DisplayLabs-v1.0.0-setup.exe", ["autoclicker"] = "Auto.Clicker.exe", ["cursorselector"] = "CursorSelector.exe", ["shelf"] = "Shelf-Trial-Setup.exe", ["nexus"] = "Nexus-Setup-0.6.0.exe",
            ["maillabs"] = "MailLabs-v0.16.3-setup.exe", ["disklabs"] = "DiskLabs-1.0.0-setup.exe", ["netlabs-home"] = "netlabs-home-1.9.4-windows-x64-setup.exe", ["consolelabs"] = "ConsoleLabs-1.0.1-setup.exe", ["archivelabs"] = "ArchiveLabs-v1.1.2-setup.exe", ["desklabs"] = "DeskLabs-v0.6.0-setup.exe",
        };
        foreach (var (id, names) in releases)
        {
            var picked = names.Where(Catalog.Find(id)!.Asset).ToList();
            Check(picked.Count == 1 && picked[0] == want[id], $"{id} picks {want[id]} (got {string.Join(", ", picked)})");
        }
        Check(Catalog.Find("stash")!.TrayArgument == "-Tray" && Catalog.Find("nexus")!.TrayArgument == "/tray" && Catalog.Find("shelf")!.TrayArgument == "--hidden" && Catalog.Find("maillabs")!.TrayArgument == "--tray",
            "an app that sat in the notification area is started there again");
        var probe = new Window { Title = "Probe", Width = 200, Height = 100, Left = -5000, Top = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
        var self = new HashSet<int> { Environment.ProcessId };
        new System.Windows.Interop.WindowInteropHelper(probe).EnsureHandle();
        bool hidden = Services.Installer.HasWindow(self);
        probe.Show(); bool shown = Services.Installer.HasWindow(self);
        probe.WindowState = WindowState.Minimized; bool minimized = Services.Installer.HasWindow(self);
        probe.Hide(); bool again = Services.Installer.HasWindow(self);
        probe.Close();
        Check(!hidden && shown && minimized && !again, $"a hidden window doesn't count as open, a minimized one does ({hidden}, {shown}, {minimized}, {again})");
        Check(Catalog.Find("netlabs-home") is { Paid: false, Web: "http://localhost:3000/" } && Catalog.All.Count(a => a.Web is not null) == 1, "Net Labs Home opens its page, every other app its window");
        Check(Catalog.All.Count == 33 && Catalog.Find("cronlabs") is { Paid: true, TrialFile: "CronLabs-Trial-setup.exe" } && Catalog.Find("hikcheck") is { Paid: true, TrialFile: "HikCheck-Trial.exe" }
            && Catalog.Find("netlabs") is { Paid: true, TrialFile: "NetLabs-Trial.exe" } && Catalog.Find("eventlabs") is { Paid: true, TrialFile: null }
            && Catalog.Find("docklabs") is { Paid: true, TrialFile: "DockLabs-Trial.exe", TrialOffer.Offer: "$6.39" }
            && Catalog.Find("gamesqueeze") is { Paid: true, TrialFile: "GameSqueeze-Trial.exe", TrialOffer.Offer: "$5.59" }
            && Catalog.Find("wplabs") is { Paid: true, TrialFile: "WpLabs-Trial.exe", TrialOffer.Offer: "$7.99" } && Catalog.Find("sociallabs") is { Paid: true, TrialFile: "SocialLabs-Trial.exe", TrialOffer.Offer: "$7.99" }
            && Catalog.Find("consolelabs") is { Paid: false } && Catalog.Find("archivelabs") is { Paid: false } && Catalog.Find("desklabs") is { Paid: false }, "33 apps, Net Labs, Cron Labs, HikCheck, Event Labs, Dock Labs, GameSqueeze, WP Labs and Social Labs among the paid ones");
        Check(Catalog.All.Where(a => a.Paid).All(a => (a.TrialOffer is not null || a.Id is "hikcheck" or "cronlabs") && (a.Id is "shelf" or "eventlabs" || a.TrialFile is not null)), "every paid app has its trial file and offer, except HikCheck and Cron Labs (no offer) and Event Labs (no trial file)");
        var missing = Catalog.All.Where(a => { try { return Application.GetResourceStream(new Uri($"pack://application:,,,/Icons/{a.Id}.png")) is null; } catch (IOException) { return true; } }).Select(a => a.Id).ToList();
        Check(missing.Count == 0, $"every app has its icon (missing: {string.Join(", ", missing)})");
        Check(!Catalog.Find("hikcheck")!.BuyPage.Contains("code=") && Catalog.Find("stash")!.BuyPage.Contains("code=TRIALEND"), "a buy link carries a code only when the app has one");
        Check(Catalog.Find("shelf")!.BuyPage.Contains("code=SHELFTRIAL") && Catalog.Find("reel")!.BuyPage.Contains("code=TRIALEND&buy=1"), "buy links carry the trial codes");
    }

    private const string Hex = "5b8ab856f4639d368bc110f38bcd1fc4810291e45b8b025ca0aa81850c8daeca";

    private static void RateLimit(string temp)
    {
        const string Page = """
            <a href="/limburatorul/x/releases/download/v1.6.4/Other-1.6.4.zip" rel="nofollow"><span>Other</span></a>
            <span class="Truncate-text">sha256:1111111111111111111111111111111111111111111111111111111111111111</span>
            <a href="/limburatorul/x/releases/download/v1.6.4/BackupLabs-1.6.4-setup.exe" rel="nofollow"><span>Setup</span></a>
            <span class="Truncate-text">sha256:23578496b324e4b6cec1d1b05e447e88f92d262cf9a5ec65b0d58fe2c3b15899</span>
            <a href="/limburatorul/x/archive/refs/tags/v1.6.4.zip" rel="nofollow">Source code</a>
            """;
        var paged = Feeds.FromAssetsPage("v1.6.4", Page, "limburatorul/x", n => n.EndsWith("-setup.exe"));
        Check(paged is { Version.Minor: 6, File: { FileName: "BackupLabs-1.6.4-setup.exe", Sha256: "23578496b324e4b6cec1d1b05e447e88f92d262cf9a5ec65b0d58fe2c3b15899" } }, "with the API refused, the release page gives the right file's checksum");
        Check(Feeds.FromAssetsPage("v1.6.4", "<html>changed</html>", "limburatorul/x", _ => true) is null, "a release page that reads differently gives nothing, so nothing is installed");

        var now = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        long In(int seconds) => new DateTimeOffset(now).ToUnixTimeSeconds() + seconds;
        Check(Feeds.RefusedUntil(HttpStatusCode.Forbidden, "0", In(600).ToString(), null, now) == now.AddMinutes(10), "403 with none left: ends at the reset");
        Check(Feeds.RefusedUntil(HttpStatusCode.TooManyRequests, null, null, "60", now) == now.AddMinutes(1), "429: Retry-After");
        Check(Feeds.RefusedUntil(HttpStatusCode.Forbidden, "12", In(600).ToString(), null, now) is null, "403 with requests left isn't the limit");
        Check(Feeds.RefusedUntil(HttpStatusCode.NotFound, "0", In(600).ToString(), null, now) is null, "404 isn't the limit");
        Check(Feeds.RefusedUntil(HttpStatusCode.Forbidden, "0", "soon", null, now) is null && Feeds.RefusedUntil(HttpStatusCode.Forbidden, "0", In(-5).ToString(), null, now) is null, "a broken or past reset: no wait");
        Check(Feeds.RefusedUntil(HttpStatusCode.Forbidden, "0", In(999999).ToString(), null, now) == now.AddHours(1), "a far-off reset counts as an hour");

        // the real path: GitHub refuses, the wait is remembered, and the next request isn't sent
        // a free port the OS picks: Windows reserves ranges of fixed ones after a restart (49726-49825 on 07.11)
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start(); int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port, asked = 0; probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var context = await server.GetContextAsync();
                asked++;
                context.Response.StatusCode = 403;
                context.Response.Headers["X-RateLimit-Remaining"] = "0";
                context.Response.Headers["X-RateLimit-Reset"] = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString();
                context.Response.Close();
            }
        });
        var app = Catalog.Find("sysoptimizer")!;
        var api = Feeds.GitHubApi;
        var savedState = State.File;
        State.File = Path.Combine(temp, "state-limit.json");
        Feeds.GitHubApi = $"http://localhost:{port}";
        try
        {
            State.SetFeed($"{Feeds.GitHubApi}/repos/{app.Repo}/releases/latest", "\"tag\"", """{"tag_name":"v1.2.3","assets":[]}""");
            var first = Task.Run(() => Feeds.Latest(app)).GetAwaiter().GetResult();
            Check(first?.Version == new Version(1, 2, 3) && asked == 1, "refused: the last good answer");
            Check(Feeds.LimitedUntil is { } until && until > DateTime.UtcNow.AddMinutes(9) && until <= DateTime.UtcNow.AddMinutes(10), "refused: the wait is known");
            var second = Task.Run(() => Feeds.Latest(app)).GetAwaiter().GetResult();
            Check(second?.Version == new Version(1, 2, 3) && asked == 1, "while refused, GitHub isn't asked again");
        }
        finally { Feeds.GitHubApi = api; State.File = savedState; server.Stop(); }
    }

    private static void FeedsParse()
    {
        string release = """
            {"tag_name":"v1.0.53","body":"#### Smooth zoom\n- **Zoom** glides now.\n- more","assets":[
              {"name":"FileLabs-1.0.53-setup.exe","size":123,"browser_download_url":"https://github.com/limburatorul/file-labs/releases/download/v1.0.53/FileLabs-1.0.53-setup.exe","digest":"sha256:ABC"}]}
            """;
        var a = Feeds.FromGitHub(release, Catalog.Find("filelabs")!.Asset);
        Check(a?.Version == new Version(1, 0, 53) && a.File?.Sha256 == "abc" && a.File.Size == 123, "GitHub release: version, file, checksum");
        Check(a?.Notes == "Zoom glides now.", $"first line of notes, no heading or markers (got '{a?.Notes}')");
        var noDigest = Feeds.FromGitHub(release.Replace(",\"digest\":\"sha256:ABC\"", ""), Catalog.Find("filelabs")!.Asset);
        Check(noDigest is { File: null }, "an asset without a published checksum is never offered for install");
        Check(Feeds.FromGitHub("{\"tag_name\":\"latest\",\"assets\":[]}", _ => true) is null, "a tag that isn't a version");
        Check(Feeds.FromGitHub("not json", _ => true) is null && Feeds.FromGitHub("{}", _ => true) is null, "broken answers are 'no answer'");

        var reel = Catalog.Find("reel")!;
        var site = Feeds.FromSite($"{{\"version\":\"1.14.1\",\"notes\":\"A small release.\",\"trialSha256\":\"{Hex}\"}}", reel);
        Check(site?.Version == new Version(1, 14, 1) && site.File?.Url == "https://github.com/limburatorul/protagonist-downloads/releases/download/reel-trial/Reel-Trial-Setup.exe" && site.File.Sha256 == Hex,
            "site feed: version and the trial from protagonist-downloads");
        Check(Feeds.FromSite("{\"version\":\"1.14.1\",\"trialSha256\":\"nothex\"}", reel) is { File: null }, "a trial checksum that isn't SHA-256 hex: no trial offered");
        Check(Feeds.FromSite("{\"version\":\"x\"}", reel) is null, "site feed without a version");
    }

    private static void Cards(string temp)
    {
        var saved = Ecosystem.Folder;
        Ecosystem.Folder = Path.Combine(temp, "eco");
        try
        {
            Directory.CreateDirectory(Path.Combine(Ecosystem.Folder, "apps"));
            var exe = Path.Combine(temp, "Fake.exe");
            File.WriteAllText(exe, "");
            void Card(string id, string body) => File.WriteAllText(Path.Combine(Ecosystem.Folder, "apps", id + ".json"), body);
            Card("good", $"{{\"schema\":1,\"exe\":{System.Text.Json.JsonSerializer.Serialize(exe)},\"version\":\"1.2.3\",\"edition\":\"trial\"}}");
            Card("unc", "{\"schema\":1,\"exe\":\"\\\\\\\\host\\\\share\\\\x.exe\",\"version\":\"1.0.0\"}");
            Card("gone", "{\"schema\":1,\"exe\":\"C:\\\\Nope\\\\x.exe\",\"version\":\"1.0.0\"}");
            Card("schema2", $"{{\"schema\":2,\"exe\":{System.Text.Json.JsonSerializer.Serialize(exe)}}}");
            Card("broken", "{\"schema\":1,");
            Check(Ecosystem.Card("good") is { Version: "1.2.3", Edition: "trial" }, "a valid card");
            Check(Ecosystem.Card("unc") is null, "a UNC exe is refused (never touched)");
            Check(Ecosystem.Card("gone") is null && Ecosystem.Card("schema2") is null && Ecosystem.Card("broken") is null && Ecosystem.Card("none") is null,
                "missing exe, other schema, broken JSON, no card: all 'not there'");
            var savedState = State.File;
            State.File = Path.Combine(temp, "state-card.json");
            Card("autoclicker", $"{{\"schema\":1,\"exe\":{System.Text.Json.JsonSerializer.Serialize(exe)},\"version\":\"1.1.1\"}}");
            State.SetInstalledVersion("autoclicker", new Version(1, 1, 2));
            Check(Detect.Find(Catalog.Find("autoclicker")!)?.Version == new Version(1, 1, 2), "a card the app hasn't rewritten since Launchpad updated it shows the installed version");
            State.File = savedState;
            Check(!Paths.IsLocal(@"\\?\C:\x") && !Paths.IsLocal(@"\\.\pipe\x") && !Paths.IsLocal("x.exe") && Paths.IsLocal(@"C:\x"), "only X:\\ paths are local");
        }
        finally { Ecosystem.Folder = saved; }
    }

    private static void Trials(string temp)
    {
        const string app = "launchpad-selftest";
        TrialClock.RegistryRoot = @"Software\ProtagonistLabs\TrialTest";
        TrialClock.FileRoot = Path.Combine(temp, "trial");
        TrialClock.Machine = () => "machine-guid";
        long start = 1_760_000_000;
        void Write(string? registry, string? file)
        {
            using (var key = Registry.CurrentUser.CreateSubKey($@"{TrialClock.RegistryRoot}\{app}"))
                if (registry is null) key.DeleteValue("T", false); else key.SetValue("T", registry);
            Directory.CreateDirectory(TrialClock.FileRoot);
            var path = Path.Combine(TrialClock.FileRoot, app + ".dat");
            if (file is null) File.Delete(path); else File.WriteAllText(path, file);
        }
        string Good(long s, long seen) => $"{s}|{seen}|{TrialClock.Sign(app, s, seen, "machine-guid")}";

        TrialClock.Now = () => start + 11 * 86400 + 3600;          // 11 days and an hour in
        Write(Good(start, start + 100), Good(start, start + 100));
        Check(TrialClock.Read(app) == (start, 3), "11 days in: 3 days left");
        TrialClock.Now = () => start + 86400;
        Write(Good(start, start + 13 * 86400), null);
        Check(TrialClock.Read(app)?.Left == 1, "the clock turned back: 'seen' still counts (1 left), registry copy alone is enough");
        TrialClock.Now = () => start + 20 * 86400;
        Check(TrialClock.Read(app)?.Left == 0, "after 20 days: ended");
        TrialClock.Now = () => start - 3650L * 86400;
        Write(Good(start, start), null);
        Check(TrialClock.Read(app)?.Left == 0, "a start far ahead: ended");
        TrialClock.Now = () => start + 20 * 86400;
        Write(Good(start, start + 100).Replace($"{start}|", $"{start + 5 * 86400}|"), null);
        Check(TrialClock.Read(app) is null, "a start moved without a new signature: not believed");
        Write(Good(start, start + 100), "garbage");
        Check(TrialClock.Read(app) is null, "one copy tampered with: don't know");
        Write(null, null);
        Check(TrialClock.Read(app) is null, "no record: don't know");
        Check(TrialClock.Label(null) == "Trial" && TrialClock.Label(3) == "Trial · 3 days" && TrialClock.Label(1) == "Trial · last day" && TrialClock.Label(0) == "Trial ended", "labels");
    }

    /// <summary>The trial notices over a trial's last days, with the state a real run would keep.</summary>
    private static void Notices(string temp)
    {
        var saved = State.File;
        try
        {
            int Run(long start, bool trial, params int[] days)
            {
                int shown = 0;
                foreach (int left in days)
                {
                    var e = new Entry(Catalog.Find("reel")!) { Installed = new Installed(@"C:\x\Reel.exe", new Version(1, 0, 0), trial), Trial = (start, left) };
                    if (Hub.TrialKey(e) is { } key && State.MarkOnce(key)) shown++;
                }
                return shown;
            }
            State.File = Path.Combine(temp, "state-a.json");
            Check(Run(1, true, 5, 4, 3, 3, 2, 1, 1, 0) == 2, "a trial run day by day, restarted on some days: exactly 2 notices (3 days, last day)");
            Check(Hub.TrialStage(4) is null && Hub.TrialStage(3) == "3days" && Hub.TrialStage(2) == "3days" && Hub.TrialStage(1) == "lastday" && Hub.TrialStage(0) is null, "stages");
            State.File = Path.Combine(temp, "state-b.json");
            Check(Run(1, true, 4, 2, 1) == 2, "PC off on the day with 3 left: the first notice comes with 2 left");
            Check(Run(1, true, 1) == 0, "the same trial again: nothing more");
            Check(Run(2, true, 3, 1) == 2, "a new trial (another start): its own two notices");
            State.File = Path.Combine(temp, "state-c.json");
            Check(Run(1, false, 3, 1) == 0, "a bought copy: none");
            Check(Run(1, true, 0, 9, 14) == 0, "expired or early: none");
            var shelf = new Entry(Catalog.Find("filelabs")!) { Installed = new Installed(@"C:\x\FileLabs.exe", null, true), Trial = (1, 3) };
            Check(Hub.TrialKey(shelf) is null, "a free app never gets a trial notice");
        }
        finally { State.File = saved; }
    }

    private static void Staging(string temp)
    {
        var source = Path.Combine(temp, "Setup.exe");
        File.WriteAllBytes(source, [1, 2, 3, 4, 5]);
        string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))).ToLowerInvariant();
        var staged = Installer.Stage(source, new Download("https://github.com/x", "Setup.exe", sha, 5), Path.Combine(temp, "stage1"));
        Check(staged is not null && File.ReadAllBytes(staged).SequenceEqual(new byte[] { 1, 2, 3, 4, 5 }), "a matching file is copied into staging");
        Check(Installer.Stage(source, new Download("https://github.com/x", "Setup.exe", new string('0', 64), 5), Path.Combine(temp, "stage2")) is null
              && !File.Exists(Path.Combine(temp, "stage2", "Setup.exe")), "a file that doesn't match its checksum is refused and its copy deleted");
        Check(Installer.Stage(source, new Download("https://github.com/x", "Setup.exe", sha, 6), Path.Combine(temp, "stage3")) is null, "a wrong size is refused");

        var zip = Path.Combine(temp, "Planner.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(archive.CreateEntry("Planner/Planner.exe").Open())) w.Write("new");
            using (var w = new StreamWriter(archive.CreateEntry("Planner/whats-new/1.4.webp").Open())) w.Write("pic");
        }
        var folder = Path.Combine(temp, "Planner");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plan.json"), "mine");
        File.WriteAllText(Path.Combine(folder, "Planner.exe"), "old");
        Installer.Unzip(zip, folder);
        Check(File.ReadAllText(Path.Combine(folder, "Planner.exe")) == "new" && File.Exists(Path.Combine(folder, "whats-new", "1.4.webp")), "zip extracted without its top folder, over the old files");
        Check(File.ReadAllText(Path.Combine(folder, "plan.json")) == "mine", "the user's plan.json is left alone");

        var evil = Path.Combine(temp, "evil.zip");
        using (var archive = ZipFile.Open(evil, ZipArchiveMode.Create))
            using (var w = new StreamWriter(archive.CreateEntry("Planner/../../escaped.txt").Open())) w.Write("x");
        bool refused = false;
        try { Installer.Unzip(evil, Path.Combine(temp, "Evil")); } catch (IOException) { refused = true; }
        Check(refused && !File.Exists(Path.Combine(temp, "escaped.txt")), "a zip entry leading outside the folder is refused");

        var target = Path.Combine(temp, "App.exe");
        File.WriteAllText(target, "old");
        Installer.ReplaceExe(source, target);
        Check(File.ReadAllBytes(target).Length == 5, "a portable exe is replaced");
    }

    /// <summary>Contract v4: the shared purchase, the bought installer from latest.json, and which route each copy takes.</summary>
    private static void Registration(string temp)
    {
        var saved = Ecosystem.Folder;
        Ecosystem.Folder = Path.Combine(temp, "eco4");
        try
        {
            var data = Path.Combine(Ecosystem.Folder, "data");
            Directory.CreateDirectory(data);
            const string txn = "txn_01abcdefghijklmnopqrstuvwx";
            Purchase.Write("reel", txn, "buyer@example.com");
            Check(Purchase.Read("reel") is { Txn: txn, Email: "buyer@example.com" }, "a purchase written is read back");
            File.WriteAllText(Path.Combine(data, "stash.purchase.json"), """{"schema":1,"txn":"txn_short","email":"a@b"}""");
            File.WriteAllText(Path.Combine(data, "frostpane.purchase.json"), $$"""{"schema":1,"txn":"{{txn}}","email":"no at sign"}""");
            File.WriteAllText(Path.Combine(data, "planner.purchase.json"), new string(' ', 5000));
            Check(Purchase.Read("stash") is null && Purchase.Read("frostpane") is null && Purchase.Read("planner") is null && Purchase.Read("reminder") is null,
                "a bad txn, a bad address, an oversized file, no file: all 'no purchase'");
            Purchase.Forget("reel");
            Check(Purchase.Read("reel") is null, "a purchase order.php didn't know is forgotten");
            Check(Purchase.TxnFrom($"https://protagonistlabs.app/reel/thanks/?txn={txn}&x=1") == txn && Purchase.TxnFrom("nothing here") is null, "the order id is found inside the emailed link");

            static string Key(string until) =>
                "SHELF1." + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($$"""{"name":"A","until":"{{until}}"}""")).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".sig";
            Check(Purchase.ShelfUntil(Key("2027-03-01")) == new DateTime(2027, 3, 1) && Purchase.ShelfUntil("SHELF1.garbage.sig") is null && Purchase.ShelfUntil("nope") is null,
                "Shelf's Update Pass date read from the key");

            var reel = Catalog.Find("reel")!;
            string hex = new('a', 64);
            var feed = Feeds.FromSite($$"""{"version":"1.15.0","trialSha256":"{{hex}}","setupSha256":"{{hex.ToUpperInvariant()}}","setupName":"Reel.Setup.1.15.0.exe"}""", reel);
            Check(feed?.Bought is { FileName: "Reel.Setup.1.15.0.exe", Url: "https://protagonistlabs.app/reel/order.php" } b && b.Sha256 == hex, "latest.json's bought installer: name, checksum, order.php");
            Check(Feeds.FromSite($$"""{"version":"1.15.0","setupSha256":"{{hex}}","setupName":"..\\evil.exe"}""", reel)?.Bought is null, "a setupName that isn't a plain file name is refused");
            var savedState = State.File;
            try
            {
                State.File = Path.Combine(temp, "state-cache.json");
                Check(Feeds.Cached(reel) is null, "nothing saved yet: nothing known before the first check");
                State.SetFeed("https://protagonistlabs.app/reel/latest.json", "\"e1\"", $$"""{"version":"1.15.0","trialSha256":"{{hex}}"}""");
                Check(Feeds.Cached(reel) is { Version.Minor: 15, File: not null }, "the last saved answer is known from the first second (Try free works before any check)");
            }
            finally { State.File = savedState; }

            Entry E(string id, bool trial, (long, int)? clock, Available a) =>
                new(Catalog.Find(id)!) { Installed = new Installed(@"C:\x\a.exe", new Version(1, 0, 0), trial), Trial = clock, Available = a };
            var both = new Available(new Version(2, 0, 0), "", new Download("https://github.com/t", "T.exe", hex, null), new Download("https://protagonistlabs.app/reel/order.php", "Reel.Setup.2.0.0.exe", new('b', 64), null));
            void Card(string id, string edition) => Ecosystem.WriteJson(Path.Combine(Ecosystem.Folder, "apps", id + ".json"), new System.Text.Json.Nodes.JsonObject { ["exe"] = Environment.ProcessPath, ["edition"] = edition });
            Check(E("reel", false, null, both) is { Route: null, HasUpdate: true }, "no card yet (never started) and no purchase: nobody is asked for one");
            Card("reel", "full");
            Check(E("reel", false, null, both).Route?.Kind == JobKind.Bought, "a bought copy updates with the bought installer");
            Check(E("reel", true, (1, 5), both).Route?.Kind == JobKind.Trial, "a running trial updates with the trial");
            Check(E("reel", true, (1, 0), both) is { Route: null, TrialEnded: true, UpdatesHere: false, HasUpdate: false }, "an ended trial doesn't update, and isn't counted as an update");
            Check(E("planner", true, (1, 5), both) is { Route: null, HasUpdate: true }, "Planner from its own Setup updates itself: no second copy in Program Files");
            var own = E("planner", true, (1, 5), both);
            own.Installed = own.Installed! with { Exe = Path.Combine(own.App.Folder, "Planner.exe") };
            Check(own.Route?.Kind == JobKind.Trial, "Planner installed from here updates from here");
            Check(E("reel", true, (1, 5), both).HasUpdate && E("reel", false, null, both).HasUpdate, "a running trial and a bought copy still are");
            Check(E("reel", false, null, both with { Bought = null }).Route is null, "no published bought checksum yet: the app updates itself");
            Check(E("filelabs", false, null, both).Route?.Kind == JobKind.Free, "a free app installs its release");

            // an app that leaves no card, with a trial on the clock (file only; the registry root is the test's own)
            (TrialClock.RegistryRoot, TrialClock.FileRoot, TrialClock.Machine) = (@"Software\ProtagonistLabs\TrialTest", Path.Combine(temp, "trial-nocard"), () => "machine-guid");
            Check(E("wplabs", false, null, both) is { Route: null, HasUpdate: true }, "no card, nothing on the clock, no purchase: the app updates itself");
            Card("cronlabs", "free");
            Check(E("cronlabs", false, null, both).Route is null, "a card that doesn't say full: nobody is asked for a purchase");
            var one = both with { Bought = both.Bought! with { Sha256 = hex } };
            Check(E("cronlabs", false, null, one).Route?.Kind == JobKind.Trial && E("docklabs", false, null, one).Route?.Kind == JobKind.Trial, "one public installer for every copy: installed without a purchase");
            Directory.CreateDirectory(TrialClock.FileRoot);
            File.WriteAllText(Path.Combine(TrialClock.FileRoot, "wplabs.dat"), $"1760000000|1760000000|{TrialClock.Sign("wplabs", 1_760_000_000, 1_760_000_000, "machine-guid")}");
            Check(E("wplabs", false, null, both) is { Route: null, HasUpdate: true }, "no card, a trial on the clock, no purchase: the app updates itself, nobody is asked for a purchase");
            File.WriteAllText(Path.Combine(TrialClock.FileRoot, "docklabs.dat"), $"1760000000|1760000000|{TrialClock.Sign("docklabs", 1_760_000_000, 1_760_000_000, "machine-guid")}");
            Check(E("docklabs", false, null, one).Route is null, "an ended trial isn't updated from here, one installer or not");
            Card("docklabs", "full");
            Check(E("docklabs", false, null, one).Route?.Kind == JobKind.Trial, "bought after its trial ended: updated, and not asked for the purchase");
            Purchase.Write("wplabs", txn, "buyer@example.com");
            Check(E("wplabs", false, null, both).Route?.Kind == JobKind.Bought, "the same once its purchase is shared: the bought installer");

            var console = E("consolelabs", false, null, both);
            new Hub { AskClose = () => false }.Install([console]).Wait();
            Check(console is { Busy: null, Last: null }, "Console Labs stays as it is when its windows may not close");

            var hub = new Hub();
            typeof(Hub).GetField("_installing", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(hub, true);
            var waiting = E("filelabs", false, null, both);
            hub.Install([waiting]).Wait();
            Check(waiting.Busy == "Waiting", "an update asked for while another runs waits its turn instead of being ignored");

            var shelf = new Available(new Version(4, 6, 0), "", new Download("https://github.com/s", "Shelf-Trial-Setup.exe", hex, 1), null, new DateTime(2026, 10, 26));
            Check(E("shelf", false, null, shelf).Route is null, "Shelf without a shared key: Shelf decides");
            File.WriteAllText(Path.Combine(data, "shelf.purchase.json"), $$"""{"schema":1,"licence":"{{Key("2027-01-01")}}"}""");
            Check(E("shelf", false, null, shelf).Route?.Kind == JobKind.Bought, "Shelf with an Update Pass that covers the release: installed from here");
            File.WriteAllText(Path.Combine(data, "shelf.purchase.json"), $$"""{"schema":1,"licence":"{{Key("2026-09-01")}}"}""");
            Check(E("shelf", false, null, shelf).Route is null, "Shelf past its Update Pass: opened, so it can say how to renew");
        }
        finally { Ecosystem.Folder = saved; }

        var zip = Path.Combine(temp, "flat.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (var w = new StreamWriter(archive.CreateEntry("Planner.exe").Open())) w.Write("flat");
        Installer.Unzip(zip, Path.Combine(temp, "Flat"));
        Check(File.ReadAllText(Path.Combine(temp, "Flat", "Planner.exe")) == "flat", "a zip without a top folder is extracted as it is");
    }

    /// <summary>The words put together from data: the notes beside an app's name, and the button that installs the updates.</summary>
    private static void Wording()
    {
        static Entry With(string id, string notes, string version) => new(Catalog.Find(id)!) { Available = new Available(Detect.Parse(version)!, notes, null) };
        Check(With("cronlabs", "Cron Labs 1.7.1", "1.7.1").Note == "" && With("hikcheck", "HikCheck v2.8.2", "2.8.2").Note == ""
              && With("stash", "Stash 2.5", "2.5.0").Note == "" && With("reel", "", "1.0.0").Note == "",
            "notes that only repeat the app's name and version aren't shown beside them");
        Check(With("reminder", "Small fixes.", "1.7.1").Note == "Small fixes." && With("stash", "Stash 2.5.1: faster backups", "2.5.1").Note == "Stash 2.5.1: faster backups",
            "notes that say something are kept as they are");
        Check(Hub.UpdateLabel(1, 1) == "Update" && Hub.UpdateLabel(3, 3) == "Update all" && Hub.UpdateLabel(1, 3) == "Update 1 app" && Hub.UpdateLabel(2, 3) == "Update 2 apps",
            "the button that installs updates: Update for one, Update all, or Update N apps when some update themselves");
        int shown = 0;
        new Hub { ShowWindow = () => shown++ }.UpdateAll().Wait();
        Check(shown == 1, "updates started from the tray or a notice bring the window up");

        // the two colours changed for contrast, measured where they are used: 4.5:1 is the least for text this small
        static double Luminance(Color c)
        {
            static double Linear(byte v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }
        static double Ratio(Color a, Color b) => (Math.Max(Luminance(a), Luminance(b)) + 0.05) / (Math.Min(Luminance(a), Luminance(b)) + 0.05);
        static Color Brush(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;
        Check(new[] { "Ground", "Side", "Card", "Hover" }.All(surface => Ratio(Brush("TextMute"), Brush(surface)) >= 4.5), "muted text has 4.5:1 on the ground, the sidebar, a card and the chosen filter");
        Check(((LinearGradientBrush)Application.Current.Resources["Accent"]).GradientStops.All(stop => Ratio(Colors.White, stop.Color) >= 4.5), "white labels have 4.5:1 on both ends of the button gradient");
    }

    /// <summary>Every card's description fits the two lines a card gives it. A third line pushes that card's button below
    /// the others in its row (Cron Labs in 1.2.11), so a description that is too long fails here, not on someone's screen.</summary>
    private static void Layout()
    {
        static bool Fits(string blurb)
        {
            var text = MainWindow.Blurb(blurb);
            text.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");       // the window's, which a card inherits
            TextOptions.SetTextFormattingMode(text, TextFormattingMode.Display);
            // a pixel narrower than the card's column: another display scale or font spaces the letters a little
            // differently, and a description that only just fits here would wrap there
            text.Measure(new Size(MainWindow.Column - 1, double.PositiveInfinity));
            // a line is drawn a little taller than LineHeight (the font's own height wins), so two lines are about 29 and three about 44
            return text.DesiredSize.Height - text.Margin.Top - text.Margin.Bottom <= text.LineHeight * 2.5;
        }
        var tooLong = Catalog.All.Append(Updater.Self).Where(a => !Fits(a.Blurb)).Select(a => a.Name).ToList();
        Check(tooLong.Count == 0, $"every description fits two lines on its card{(tooLong.Count == 0 ? "" : ": not " + string.Join(", ", tooLong))}");
        Check(!Fits("Scheduled jobs for Windows, on time or on events"), "a description of three lines is caught");
    }

    /// <summary>A check no server answers isn't recorded as a check, and the hub says so; an answered one is, and it
    /// retires a failure left on a card. A local server stands in for GitHub and the site.</summary>
    private static void Offline(string temp)
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start(); int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        int status = 500;
        var gate = new TaskCompletionSource();      // holds the first answers back, so the second Check below finds the first still running
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                try
                {
                    var context = await server.GetContextAsync();
                    await gate.Task;
                    context.Response.StatusCode = status;
                    if (status == 200) context.Response.OutputStream.Write("{}"u8);
                    context.Response.Close();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }     // one lost connection mustn't end the server, or every later request waits out its 30 s
            }
        });
        var (api, site, gap, savedState, muted, log) = (Feeds.GitHubApi, Feeds.Site, Feeds.SiteGap, State.File, Notice.Muted, AppLog.File);
        State.File = Path.Combine(temp, "state-offline.json");
        AppLog.File = Path.Combine(temp, "launchpad.log");      // the checks below write "Checked: ..." lines, which aren't the user's
        // Scan reads this PC's real apps (read only). Their trial clocks aren't read: Trials, earlier in Run, leaves
        // TrialClock on its scratch roots, so no trial notice is built here.
        Feeds.GitHubApi = Feeds.Site = $"http://localhost:{port}";
        Feeds.SiteGap = TimeSpan.Zero;
        Notice.Muted = true;        // a test never puts a notice on the user's screen
        try
        {
            var hub = new Hub();
            // off the UI thread, as the other network checks here: its awaits must not wait for the thread this test blocks
            bool same = Task.Run(() =>
            {
                var first = hub.Check();
                var second = hub.Check();
                gate.SetResult();
                first.Wait();
                return ReferenceEquals(first, second);
            }).GetAwaiter().GetResult();
            Check(same, "a check asked for while one runs is that same check, so whoever asked waits for its answer");
            Check(hub.Offline && State.LastCheck is null, "a check no server answered says so, and isn't recorded as a check");
            hub.Entries[0].Last = new Outcome(false, "Couldn't download. Try again later.");
            Task.Run(() => hub.Check()).GetAwaiter().GetResult();
            Check(hub.Offline && hub.Entries[0].Last is not null, "still offline: a failure stays on its card");
            status = 200;
            Task.Run(() => hub.Check()).GetAwaiter().GetResult();
            Check(!hub.Offline && State.LastCheck is not null && hub.Entries[0].Last is null, "an answered check is recorded, and retires the failure left on a card");
        }
        finally { Feeds.GitHubApi = api; Feeds.Site = site; Feeds.SiteGap = gap; State.File = savedState; Notice.Muted = muted; AppLog.File = log; server.Stop(); }
    }

    /// <summary>Launchpad's own update: downloaded once, used again after a restart, never run when it isn't what was published.</summary>
    private static void SelfUpdate(string temp)
    {
        var (folder, fetch) = (Updater.Folder, Updater.Fetch);
        Updater.Folder = Path.Combine(temp, "self-update");
        var good = "the setup as published"u8.ToArray();
        var sent = good;
        int downloads = 0;
        Updater.Fetch = async (file, to, _, token) =>
        {
            downloads++;
            Directory.CreateDirectory(to);
            var path = Path.Combine(to, file.FileName);
            await File.WriteAllBytesAsync(path, sent, token);
            return path;
        };
        var setup = new Download("https://github.com/x/Launchpad-9.0.0-setup.exe", "Launchpad-9.0.0-setup.exe", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(good)).ToLowerInvariant(), good.Length);
        // off the UI thread, whose awaits this test would block
        void Get(Action<FileStream>? open = null) => Task.Run(async () => { using var s = await Updater.Ready(setup, null, CancellationToken.None); open?.Invoke(s); }).GetAwaiter().GetResult();
        try
        {
            Directory.CreateDirectory(Updater.Folder);
            var older = Path.Combine(Updater.Folder, "Launchpad-8.0.0-setup.exe");
            File.WriteAllText(older, "old");
            bool locked = false;
            Get(s => { try { File.WriteAllText(s.Name, "swapped"); } catch (IOException) { locked = true; } });
            Check(downloads == 1 && !File.Exists(older), "own update: downloaded, and the older setup is gone");
            Check(locked, "own update: nothing can write to the setup between its check and its start");
            Get();
            Check(downloads == 1, "own update: the setup already here is used again, not downloaded again");
            var path = Path.Combine(Updater.Folder, setup.FileName);
            File.WriteAllText(path, "swapped while it waited");
            Get(s => { using var r = new StreamReader(s); s.Position = 0; Check(r.ReadToEnd() == "the setup as published", "own update: a setup changed while it waited is thrown away and downloaded again"); });
            Check(downloads == 2, "own update: ... with one more download");
            File.Delete(path);
            sent = "not what was published"u8.ToArray();
            bool refused = false;
            try { Get(); } catch (IOException) { refused = true; }
            Check(refused && !File.Exists(path), "own update: a download with another checksum is refused and deleted");

            var hub = new Hub();
            Check(!hub.Updates.Contains(hub.Self) && hub.Entries.All(e => e.App.Id != "launchpad"), "Launchpad isn't one of the catalogue's apps, and has no update by default");
            hub.FoundSelf(new Available(new Version(99, 0, 0), "", setup));
            Check(hub.Updates.Last() == hub.Self && hub.Self.UpdatesHere, "a newer Launchpad is among the updates, the last of them");
            hub.FoundSelf(new Available(Updater.Current, "", setup));
            Check(!hub.Updates.Contains(hub.Self), "the version already running isn't an update");

            // the other apps' updates: downloaded by themselves, one waiting file each, nothing installed
            sent = good; downloads = 0;
            foreach (var e in hub.Entries) { e.Installed = null; e.Available = null; }
            var app = hub.Entries.First(e => e.App.Id == "filelabs");
            app.Installed = new Installed(@"C:\x\a.exe", new Version(1, 0, 0), false);
            app.Available = new Available(new Version(9, 0, 0), "", setup);
            void Sweep() => Task.Run(hub.DownloadUpdates).GetAwaiter().GetResult();
            Check(app.UpdatesHere && !app.Ready && !hub.AllReady, "an update just found is available, not ready");
            Sweep();
            var waits = Path.Combine(Installer.Waiting("filelabs"), setup.FileName);
            Check(downloads == 1 && File.Exists(waits) && app is { Ready: true, Busy: null, Last: null, Getting: false } && hub.AllReady, "an app's update downloads by itself and waits; nothing is installed");
            Sweep();
            var got = Task.Run(() => Installer.Get(new Job(app.App, setup, new Version(9, 0, 0), JobKind.Free), null, CancellationToken.None)).GetAwaiter().GetResult();
            Check(downloads == 1 && got == waits, "the next check and the install use the file that waits, not another download");
            Get();
            Check(File.Exists(waits), "Launchpad's own update leaves the other apps' files alone");
            app.Available = app.Available with { File = setup with { Sha256 = new string('0', 64) } };
            Check(!app.Ready, "a newer release under the same file name isn't ready until it's downloaded");
            Sweep();
            Check(!app.Ready && !File.Exists(waits) && app.Last is null, "a download with another checksum is dropped without a word on the card");
            app.Available = app.Available with { File = setup };
            Sweep();
            app.Installed = app.Installed with { Version = new Version(9, 0, 0) };      // it updated itself meanwhile
            Sweep();
            Check(!File.Exists(waits) && !app.Ready, "an app that updated itself leaves no file behind");
        }
        finally { Updater.Folder = folder; Updater.Fetch = fetch; }
    }

    /// <summary>The download count Launchpad sends fits hit.php's checks (copied from it), or hit.php drops it silently.</summary>
    private static void Counting()
    {
        var target = new System.Text.RegularExpressions.Regex(@"^[a-z0-9.-]{1,100}(:\d{1,5})?(/[A-Za-z0-9._~%/+-]{0,200})?$");
        var utm = new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_.+-]{0,60}(/[A-Za-z0-9_.+-]{0,60}){2}$");
        var page = new System.Text.RegularExpressions.Regex(@"^/[A-Za-z0-9/_.-]{0,100}$");
        foreach (var (app, how, url) in new[]
        {
            ("filelabs", "install", "https://github.com/limburatorul/file-labs/releases/download/v1.0.53/FileLabs-1.0.53-setup.exe"),
            ("reel", "trial", "https://github.com/limburatorul/protagonist-downloads/releases/download/reel-trial/Reel-Trial-Setup.exe"),
            ("reminder", "bought", "https://protagonistlabs.app/reminder/order.php"),
            ("autoclicker", "update", "https://github.com/limburatorul/auto-clicker/releases/download/v1.1.1/Auto.Clicker.exe"),
        })
        {
            using var doc = System.Text.Json.JsonDocument.Parse(Downloads.Body(app, how, url));
            var r = doc.RootElement;
            Check(r.GetProperty("t").GetString() == "c" && r.GetProperty("k").GetString() == "download"
                  && page.IsMatch(r.GetProperty("p").GetString()!) && target.IsMatch(r.GetProperty("x").GetString()!) && utm.IsMatch(r.GetProperty("u").GetString()!),
                $"the {how} count for {app} passes hit.php's checks");
        }
    }

    /// <summary>
    /// Launchpad.exe --shots &lt;folder&gt;: the window with this PC's real apps and feeds, and the two kinds of notice, drawn
    /// off-screen into PNGs, so the look can be checked without a window over the user's desktop. Reads only.
    /// </summary>
    public static async Task Shots(string folder)
    {
        Directory.CreateDirectory(folder);
        Notice.Muted = true;
        var hub = new Hub();
        hub.Scan();      // the saved answers: a picture isn't worth the connection's 60 GitHub requests an hour
        var window = new MainWindow(hub, (App)Application.Current) { Left = -20000, Top = -20000, Height = 1300, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        Save(window.Content as FrameworkElement, Path.Combine(folder, "window.png"));
        var reel = Catalog.Find("reel")!;
        Save(Notice.Preview(new NoticeContent([Theme.Icon("reel")], "Your Reel trial ends in 3 days", "Buy Reel now and keep everything as you've set it up.",
            reel.TrialOffer!.Value.Price, reel.TrialOffer.Value.Offer, "Buy now — 20% off", () => { }, null, "x", () => true)), Path.Combine(folder, "notice-trial.png"));
        var ask = Dialog.Build(Theme.Icon("consolelabs"), "Update Console Labs now?", "Every Console Labs window closes, with the programs running in it, and a new one opens.", "Update");
        ask.Left = ask.Top = -20000; ask.WindowStartupLocation = WindowStartupLocation.Manual; ask.ShowActivated = false;
        ask.Show();
        Save(ask.Content as FrameworkElement, Path.Combine(folder, "question.png"));
        ask.Close();
        hub.FoundSelf(new Available(new Version(99, 0, 0), "", new Download("https://github.com/x", "x-setup.exe", "", 1)));
        hub.SelfIsReady(new Version(99, 0, 0));
        Save(window.Content as FrameworkElement, Path.Combine(folder, "window-own-update.png"));
        window.SelfLater.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Save(window.Content as FrameworkElement, Path.Combine(folder, "window-own-update-later.png"));
        hub.Self.Available = null;
        hub.Scan();
        Save(PurchaseWindow.Preview(Catalog.Find("reminder")!), Path.Combine(folder, "purchase.png"));
        Save(Notice.Preview(new NoticeContent([Theme.Icon("launchpad")], "Launchpad is still running", "It stays in the notification area to keep your apps up to date. Quit is in its icon's menu.",
            null, null, "Got it", () => { }, null, "z", () => true, Later: false)), Path.Combine(folder, "notice-tray.png"));

        // the states a healthy PC doesn't show, set in memory only: a failure on a card, no connection, a filter with nothing in it
        if (hub.Entries.FirstOrDefault(e => e.Installed is not null && !e.HasUpdate) is { } failed)
        {
            failed.Last = new Outcome(false, "Couldn't check the download. Try again later.");
            hub.Scan();
            Save(window.Content as FrameworkElement, Path.Combine(folder, "window-failure.png"));
            failed.Last = null;
        }
        typeof(Hub).GetProperty(nameof(Hub.Offline))!.SetValue(hub, true);
        foreach (var e in hub.Entries) e.Available = null;      // no update known, so the Updates filter shows its "couldn't check" text
        window.ShowUpdates.IsChecked = true;
        Save(window.Content as FrameworkElement, Path.Combine(folder, "window-offline.png"));
        typeof(Hub).GetProperty(nameof(Hub.Offline))!.SetValue(hub, false);
        window.ShowMissing.IsChecked = true;
        Save(window.Content as FrameworkElement, Path.Combine(folder, "window-not-installed.png"));
    }

    private static void Save(FrameworkElement? element, string path)
    {
        if (element is null) return;
        element.UpdateLayout();
        int w = (int)Math.Ceiling(element.ActualWidth), h = (int)Math.Ceiling(element.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0b, 0x0c, 0x10)), null, new Rect(0, 0, w, h));
        bitmap.Render(ground);
        bitmap.Render(element);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        png.Save(file);
    }
}
