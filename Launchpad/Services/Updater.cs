using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace Launchpad.Services;

/// <summary>
/// Launchpad updates itself the way the studio's apps do (vault Autoupdate-2-si-teme-brief): GitHub's latest release, the
/// setup downloaded by itself and checked against its published SHA-256, then offered at the bottom of the sidebar and on
/// Launchpad's own card until it's installed; no notice over the user's work (theirs, 26.12). The setup asks for admin itself, stops this
/// copy and starts the new one; declining the prompt leaves this copy running, with "Update not installed".
/// </summary>
public static class Updater
{
    public const string Repo = "limburatorul/launchpad";
    internal static readonly Product Self = new("launchpad", "Launchpad", "Installs and updates all these apps", false, "Launchpad.exe", Kind.Inno, Repo,
        n => n.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase), null);
    /// <summary>One download at a time into each folder: whoever asks for a file already on its way waits for it.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

    /// <summary>Where the setup waits: temp, not the data folder, which Backup Labs backs up. The self-test uses its own.</summary>
    internal static string Folder = Path.Combine(Path.GetTempPath(), "ProtagonistLabs", "Launchpad");
    /// <summary>The download itself; the self-test puts its own here.</summary>
    internal static Func<Download, string, IProgress<double>?, CancellationToken, Task<string>> Fetch = Feeds.Fetch;

    public static Version Current => typeof(Updater).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    /// <summary>A copy installed by its setup (Program Files, with its uninstaller), not a build run from bin\.</summary>
    public static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>Looks for a newer Launchpad, puts it on Launchpad's card, downloads it, then offers it as ready.</summary>
    public static async Task CheckAndOffer(Hub hub)
    {
        if (!Installed || await Feeds.Latest(Self) is not { File: not null } latest) return;
        hub.FoundSelf(latest);
        if (latest.Version <= Current) return;
        try { (await Ready(latest.File, null, CancellationToken.None)).Dispose(); }
        catch (Exception ex) when (Failed(ex)) { AppLog.Write($"Self-update not downloaded, tried again at the next check: {ex.Message}"); return; }
        hub.SelfIsReady(latest.Version);
    }

    /// <summary>The setup, on the disk and just checked: the one downloaded earlier when it's still right, downloaded again
    /// otherwise. It comes back open for reading, so nothing can write to it between the check and the moment it runs.</summary>
    internal static Task<FileStream> Ready(Download file, IProgress<double>? progress, CancellationToken token) => Ready(file, Folder, Fetch, progress, token);

    /// <summary>The same for the other apps' files, each app in a folder of its own.</summary>
    internal static async Task<FileStream> Ready(Download file, string folder, Func<Download, string, IProgress<double>?, CancellationToken, Task<string>> fetch, IProgress<double>? progress, CancellationToken token)
    {
        var gate = Gates.GetOrAdd(folder, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(token);
        try
        {
            var path = Path.Combine(folder, Path.GetFileName(file.FileName));
            if (Directory.Exists(folder))
                foreach (var old in Directory.GetFiles(folder).Where(f => !f.Equals(path, StringComparison.OrdinalIgnoreCase)))
                    try { File.Delete(old); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }     // in use: next time
            if (await Open(path, file) is { } waiting) return waiting;
            await fetch(file, folder, progress, token);
            return await Open(path, file) ?? throw new IOException("The download changed on the disk");
        }
        finally { gate.Release(); }
    }

    private static async Task<FileStream?> Open(string path, Download file)
    {
        if (!File.Exists(path)) return null;
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(await SHA256.HashDataAsync(stream)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)) return stream;
        stream.Dispose();
        File.Delete(path);
        return null;
    }

    internal static bool Failed(Exception ex) => ex is IOException or System.Net.Http.HttpRequestException or TaskCanceledException or Win32Exception or UnauthorizedAccessException;

    /// <summary>Runs the setup and waits for it. When all goes well it stops this copy and starts the new one, so this
    /// comes back only when nothing was installed, with what to say on the card. <paramref name="started"/>: the setup is running.</summary>
    public static async Task<string> Install(Available latest, IProgress<double>? progress, Action started)
    {
        try
        {
            using var setup = await Ready(latest.File!, progress, CancellationToken.None);
            // Not Verb = "runas": started elevated, Setup has no un-elevated half to start Launchpad from, and it came back
            // as administrator (02.11.2026). It asks for admin itself, so a "No" to that shows only in how it ends.
            using var process = Process.Start(new ProcessStartInfo(setup.Name, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true })!;
            started();
            await process.WaitForExitAsync();
            AppLog.Write($"Self-update not installed: setup ended with {process.ExitCode}");
            return "Update not installed.";
        }
        catch (Exception ex) when (Failed(ex))
        {
            AppLog.Write($"Self-update failed: {ex.Message}");
            return "Couldn't download the update.";
        }
    }
}
