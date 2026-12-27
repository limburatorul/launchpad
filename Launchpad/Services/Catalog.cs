using System.IO;

namespace Launchpad.Services;

public enum Kind { Inno, Nsis, Portable, Zip }

/// <summary>
/// One Protagonist Labs app as Launchpad knows it. Everything here is fixed by how the app is published (vault
/// Launchpad.md §3): where its version is announced, which release file installs it and how that file runs silently.
/// </summary>
/// <param name="Repo">GitHub repo whose latest release announces the version (free apps and Shelf); null = the site's latest.json.</param>
/// <param name="Asset">Picks the installer (free apps) or the trial (Shelf) among the release's files.</param>
/// <param name="UninstallKey">The app's own key under ...\Uninstall (AppId); null when it isn't known, then the name is matched.</param>
public sealed record Product(string Id, string Name, string Blurb, bool Paid, string Exe, Kind Kind, string? Repo, Func<string, bool> Asset, string? UninstallKey)
{
    public string Page(string campaign = "launchpad") =>
        $"https://protagonistlabs.app/{Id}/?utm_source=launchpad&utm_medium=app&utm_campaign={campaign}";

    /// <summary>The trial's file for a paid app; Shelf's comes from shelf-releases, the others from protagonist-downloads.</summary>
    public string? TrialFile => Id switch
    {
        "reel" => "Reel-Trial-Setup.exe", "reminder" => "Reminder-Trial-Setup.exe", "stash" => "Stash-Trial-Setup.exe",
        "frostpane" => "Frostpane-Trial.exe", "planner" => "Planner-Trial.zip", "hikcheck" => "HikCheck-Trial.exe", "cronlabs" => "CronLabs-Trial-setup.exe",
        "netlabs" => "NetLabs-Trial.exe", "docklabs" => "DockLabs-Trial.exe", "gamesqueeze" => "GameSqueeze-Trial.exe",
        "wplabs" => "WpLabs-Trial.exe", "sociallabs" => "SocialLabs-Trial.exe", _ => null,
    };

    /// <summary>The paid apps' trial offer, as each app shows it (TRIAL_PRICE / Trial.Price): list price, price with the code, code.</summary>
    public (string Price, string Offer, string Code)? TrialOffer => Id switch
    {
        "shelf" => ("$9.99", "$8.00", "SHELFTRIAL"),
        "stash" => ("$4.99", "$3.99", "TRIALEND"),
        "reel" => ("$4.99", "$3.99", "TRIALEND"),
        "frostpane" => ("$7.99", "$6.39", "TRIALEND"),
        "planner" => ("$14.99", "$11.99", "TRIALEND"),
        "reminder" => ("$24.99", "$19.99", "TRIALEND"),
        "netlabs" => ("$9.99", "$7.99", "TRIALEND"),
        "eventlabs" => ("$6.99", "$5.59", "TRIALEND"),
        "docklabs" => ("$7.99", "$6.39", "TRIALEND"),
        "gamesqueeze" => ("$6.99", "$5.59", "TRIALEND"),
        "wplabs" or "sociallabs" => ("$9.99", "$7.99", "TRIALEND"),
        _ => null,
    };

    /// <summary>An app that is a server with a page instead of a window: Open shows the page, and its exe is never
    /// started from here (its installer's scheduled task runs it, elevated, at every start of Windows).</summary>
    // ponytail: Net Labs Home's default port; a copy moved to another port opens a page that isn't there
    public string? Web => Id == "netlabs-home" ? "http://localhost:3000/" : null;

    /// <summary>Starts the app in the notification area, without its window. An app that has no such start ignores it.</summary>
    public string TrayArgument => Id switch { "stash" => "-Tray", "nexus" => "/tray", _ => Kind == Kind.Nsis ? "--hidden" : "--tray" };

    public string BuyPage => $"https://protagonistlabs.app/{Id}/?utm_source=launchpad&utm_medium=app&utm_campaign=trial{(TrialOffer is { } o ? $"&code={o.Code}" : "")}&buy=1";

    /// <summary>Where Launchpad puts the app: the studio's one folder for programs (Ecosistem v3), portable ones included.</summary>
    public string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ProtagonistLabs", Name);
}

public static class Catalog
{
    private static Func<string, bool> Ends(string tail) => n => n.EndsWith(tail, StringComparison.OrdinalIgnoreCase);
    private static Func<string, bool> Is(string name) => n => n.Equals(name, StringComparison.OrdinalIgnoreCase);
    private static readonly Func<string, bool> None = _ => false;

    /// <summary>The studio's apps in the order the site lists them, the paid ones first.</summary>
    public static readonly IReadOnlyList<Product> All =
    [
        new("shelf", "Shelf", "Every game from every launcher", true, "Shelf.exe", Kind.Nsis, "limburatorul/shelf-releases", Is("Shelf-Trial-Setup.exe"), "93869666-a03d-5775-ba3a-19dde48e73bc"),
        new("stash", "Stash", "Thunderbird backups on a schedule", true, "Stash.exe", Kind.Inno, null, None, "{9C1E7A3B-5F2D-4C8B-9E61-3A7D2B1F0C44}_is1"),
        new("frostpane", "Frostpane", "Glass panes for your desktop icons", true, "Frostpane.exe", Kind.Inno, null, None, "{82C24B45-5C50-4728-BB6B-5B2134B44C5C}_is1"),
        new("reel", "Reel", "Your films, and where you stopped", true, "Reel.exe", Kind.Nsis, null, None, "95693626-e8c4-5132-9e4f-6f4a12169be6"),
        new("planner", "Planner", "Plans and tasks on one board", true, "Planner.exe", Kind.Zip, null, None, null),
        new("reminder", "Reminder", "Reminders and a daily digest", true, "Reminder.exe", Kind.Nsis, null, None, null),
        new("netlabs", "Net Labs", "A firewall that asks before apps connect", true, "NetLabs.exe", Kind.Inno, null, None, "{C3968475-45B9-4251-B904-E3E32650E029}_is1"),
        new("cronlabs", "Cron Labs", "Scheduled jobs, on time or on events", true, "App\\CronLabs.Desktop.exe", Kind.Inno, null, None, "{B6716006-BA35-4A46-9E74-1B90A60C07AC}_is1"),
        new("hikcheck", "HikCheck", "Diagnoses and fixes Hikvision DVRs", true, "HikCheck.exe", Kind.Inno, null, None, "{BC45085C-651E-481D-A86B-BE02A96FE3E6}_is1"),
        // Event Labs publishes no separate trial: its one installer, from its page, is the trial, so Try free opens the page
        new("eventlabs", "Event Labs", "Who tries to get in over Remote Desktop", true, "EventLabs.exe", Kind.Inno, null, None, "{7E002315-3FD2-4848-9AD3-91A09D9D8FCF}_is1"),
        new("docklabs", "Dock Labs", "A dock and menu bar for Windows 11", true, "DockLabs.exe", Kind.Inno, null, None, "{43A4F8D0-5412-47B2-8BF9-7C57F8A7F10F}_is1"),
        new("gamesqueeze", "GameSqueeze", "Installed games in less disk space", true, "GameSqueeze.exe", Kind.Inno, null, None, "{7D3B6C1E-4F2A-4B8E-9C5D-2A1F0E6B9D47}_is1"),
        new("wplabs", "WP Labs", "All your WordPress blogs in one window", true, "WpLabs.exe", Kind.Inno, null, None, "{4B1F7C2E-8D3A-4E6B-9A51-2C7D0E8F3B64}_is1"),
        new("sociallabs", "Social Labs", "Plans and sends your social media posts", true, "SocialLabs.exe", Kind.Inno, null, None, "{D2BEC89C-DEED-4DC4-8354-6BBC06535C50}_is1"),
        new("filelabs", "File Labs", "A file manager with tabs and previews", false, "FileLabs.exe", Kind.Inno, "limburatorul/file-labs", Ends("-setup.exe"), "{7E4C2B9A-3F1D-4C8E-9A6B-51D0C2E8F4A7}_is1"),
        new("backuplabs", "Backup Labs", "Backups on a schedule, to any drive", false, "BackupLabs.exe", Kind.Inno, "limburatorul/backup-labs", Ends("-setup.exe"), "{3B9E6A12-8C4D-4F7B-A1E5-6D2F0B8C9E34}_is1"),
        new("spacescan", "SpaceScan", "See what fills your drives", false, "SpaceScan.exe", Kind.Inno, "limburatorul/spacescan", Ends("-setup.exe"), "{5B7F3C21-9D4A-4E86-B0C7-2A9E6F1D8B53}_is1"),
        new("sysoptimizer", "Sysoptimizer", "What used your PC, and when", false, "Sysoptimizer.exe", Kind.Inno, "limburatorul/sysoptimizer", Ends("-setup.exe"), "{8716521D-484A-4927-87F1-5246AD1F815A}_is1"),
        new("uproot", "Uproot", "Uninstall apps with what they leave", false, "Uproot.exe", Kind.Inno, "limburatorul/uproot", Ends("-setup.exe"), "{5B7C1E92-4D3A-4F86-9C21-8E0A7D6B3F14}_is1"),
        new("glaze", "Glaze", "YouTube without the clutter", false, "Glaze.exe", Kind.Inno, "limburatorul/glaze", n => n.StartsWith("Glaze-Setup-", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "{93E393FD-2A35-4E0F-9CEE-B98EC1665065}_is1"),
        new("lume", "Lume", "Find and open anything with Alt+Space", false, "Lume.exe", Kind.Nsis, "limburatorul/lume", Ends("-x64.exe"), "c99ac480-c993-55fb-b9e0-27333504c63e"),
        new("steamradar", "SteamRadar", "Steam deals on the games you watch", false, "SteamRadar.exe", Kind.Nsis, "limburatorul/steamradar", Ends("-setup.exe"), "4bff0240-0503-5ee6-87c6-ca6b87339717"),
        new("hotkeyscan", "HotkeyScan", "Finds which app holds a shortcut", false, "HotkeyScan.exe", Kind.Portable, "limburatorul/hotkeyscan", Is("HotkeyScan.exe"), null),
        new("autoclicker", "Auto Clicker", "Clicks and keys on repeat", false, "Auto Clicker.exe", Kind.Portable, "limburatorul/auto-clicker", Is("Auto.Clicker.exe"), null),
        new("cursorselector", "Cursor Selector", "Change your mouse cursors in one click", false, "CursorSelector.exe", Kind.Portable, "limburatorul/cursor-selector", Is("CursorSelector.exe"), null),
        new("nexus", "Nexus", "One keyboard and mouse across your PCs", false, "nexus.exe", Kind.Nsis, "limburatorul/nexus", n => n.StartsWith("Nexus-Setup-", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Nexus"),
        // Spanwyse comes inside Display Labs since 1.3.0, so it has no card of its own here any more.
        new("displaylabs", "Display Labs", "Windows back in place after a game", false, "DisplayLabs.exe", Kind.Inno, "limburatorul/display-labs", n => n.StartsWith("DisplayLabs-v", StringComparison.OrdinalIgnoreCase) && n.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase), "{914D696E-F745-463C-BBEF-9C0E0BFEAEEB}_is1"),
        new("maillabs", "Mail Labs", "Mail, contacts and a calendar", false, "MailLabs.exe", Kind.Inno, "limburatorul/mail-labs", Ends("-setup.exe"), "{9AFE8BC5-12DF-4746-9E2A-7D1A41DC1CE1}_is1"),
        new("disklabs", "Disk Labs", "Resize, move and clone partitions", false, "DiskLabs.exe", Kind.Inno, "limburatorul/disk-labs", Ends("-setup.exe"), "{3C9E5B41-7A2D-4E68-B1F0-6D2A8C47E915}_is1"),
        new("consolelabs", "Console Labs", "cmd and PowerShell at one prompt", false, "ConsoleLabs.exe", Kind.Inno, "limburatorul/console-labs", Ends("-setup.exe"), "{8E1F6D27-4B39-4C5A-9E02-7A6D13C8B5F1}_is1"),
        new("desklabs", "Desk Labs", "BumpTop's 3D desktop, back on Windows", false, "DeskLabs.exe", Kind.Inno, "limburatorul/desk-labs", Ends("-setup.exe"), "{1DBFACA2-2486-4FF0-B10A-72E590461D5E}_is1"),
        new("archivelabs", "Archive Labs", "Open, extract and make archives", false, "ArchiveLabs.exe", Kind.Inno, "limburatorul/archive-labs", Ends("-setup.exe"), "{5C0E2D41-8B7A-4F63-9E1D-3A2B7C9F4E85}_is1"),
        // a DNS filter for the whole home, run as a server (see Web): its release also holds Linux and macOS builds
        new("netlabs-home", "Net Labs Home", "Blocks ads and trackers for every device", false, "netlabs-home.exe", Kind.Inno, "limburatorul/netlabs-home", Ends("-windows-x64-setup.exe"), "{6F1B3C1E-8B5D-4A55-9E0C-2C7D9B4C61A7}_is1"),
    ];

    public static Product? Find(string id) => All.FirstOrDefault(a => a.Id == id);
}
