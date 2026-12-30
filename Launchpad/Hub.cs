using Launchpad.Services;

namespace Launchpad;

/// <summary>One app as the window shows it: what's on this PC, what's published, and what Launchpad is doing with it.</summary>
public sealed class Entry(Product app)
{
    public Product App { get; } = app;
    public Installed? Installed { get; set; }
    public Available? Available { get; set; }
    /// <summary>The trial's start and days left, when this is a trial copy and its clock reads true.</summary>
    public (long Start, int Left)? Trial { get; set; }
    public string? Busy { get; set; }
    public double? Progress { get; set; }
    public Outcome? Last { get; set; }
    /// <summary>Its update is being downloaded by itself; nobody has asked to install it yet.</summary>
    public bool Getting { get; set; }
    /// <summary>The checksum of the update that waits on the disk, or null.</summary>
    public string? Downloaded { get; set; }

    /// <summary>A newer version is out for this copy. An ended trial never updates (Route), so it has none to show: its card offers Buy.</summary>
    public bool HasUpdate => !TrialEnded && Installed?.Version is { } v && Available?.Version is { } a && a > v;
    public bool TrialEnded => Installed?.Trial == true && Trial is { Left: 0 };
    public bool CanInstall => Installed is null && Available?.File is not null;
    public bool OfferDays => Installed?.Trial == true && Trial is { Left: >= 1 and <= 3 };

    /// <summary>The release's first line of notes, or "" when there is none worth showing: several feeds write only the
    /// app's name and version ("Cron Labs 1.7.1"), which beside the name and version would say the same thing twice.</summary>
    public string Note => Available is { } a && !OnlyNames(a.Notes, App.Name, a.Version) ? a.Notes : "";

    internal static bool OnlyNames(string notes, string name, Version version)
    {
        var rest = notes.Replace(name, "", StringComparison.OrdinalIgnoreCase).Replace(version.ToString(3), "").Replace(version.ToString(2), "");
        return !rest.Any(char.IsLetterOrDigit) || rest.Trim().Equals("v", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// How Launchpad would install this app's newest version, or null when it can't (vault Ecosistem.md, contract v4):
    /// a free app from its release; a running trial from the public trial (an ended one never updates); a bought copy with
    /// the installer order.php serves for its purchase, checked against latest.json's setupSha256; Shelf, whose installer is
    /// public, only when the key's Update Pass covers the release, otherwise Shelf itself says how to renew.
    /// </summary>
    public (JobKind Kind, Download File)? Route
    {
        get
        {
            if (Available is not { } a) return null;
            if (!App.Paid) return a.File is { } f ? (JobKind.Free, f) : null;
            // Planner's own Setup puts it in the user's folder; a zip unpacked from here would be a second copy next to it
            if (App.Kind == Kind.Zip && Installed is { } copy && !Paths.Within(copy.Exe, App.Folder)) return null;
            // not known to be a trial, and no purchase shared: nobody is asked for one unless the card says "full". WP Labs,
            // Social Labs, Dock Labs and Event Labs leave no card, Cron Labs' trial says "free", and a copy never started has none
            if (Installed is { Trial: false } && App.Id != "shelf" && Purchase.Read(App.Id) is null)
            {
                bool full = Ecosystem.Card(App.Id)?.Edition == "full", ended = !full && TrialClock.Read(App.Id) is { Left: 0 };
                // one public installer for every copy (Cron Labs, Dock Labs, GameSqueeze): it needs no purchase
                if (!ended && a.File is { } same && same.Sha256 == a.Bought?.Sha256) return (JobKind.Trial, same);
                if (!full) return null;      // the app's own updater takes it from here
            }
            if (Installed is null || Installed.Trial) return TrialEnded || a.File is null ? null : (JobKind.Trial, a.File);
            if (App.Id == "shelf")
                return a.File is { } setup && a.Published is { } published && Purchase.ShelfUntil(Purchase.Read("shelf")?.Licence) is { } until
                       && published.Date <= until ? (JobKind.Bought, setup) : null;
            return a.Bought is { } bought ? (JobKind.Bought, bought) : null;
        }
    }

    public bool UpdatesHere => HasUpdate && Route is not null;
    /// <summary>The update is on the disk, checked: installing it downloads nothing.</summary>
    public bool Ready => Downloaded is { } sha && HasUpdate && Route?.File.Sha256 == sha;
}

/// <summary>Everything the window and the tray show, and what they can ask for. Lives on the UI thread.</summary>
public sealed class Hub
{
    public List<Entry> Entries { get; } = Catalog.All.Select(a => new Entry(a)).ToList();
    /// <summary>Launchpad itself: a card of its own among the installed apps, not one of the catalogue's.</summary>
    public Entry Self { get; } = new(Updater.Self) { Installed = new Installed(Environment.ProcessPath ?? "", Updater.Current, false) };
    public event Action? Changed;
    /// <summary>Only this entry's progress moved: the window updates its bar in place instead of building every card again
    /// (a rebuild per downloaded chunk swallowed clicks on the other cards).</summary>
    public event Action<Entry>? Progressed;
    public bool Checking { get; private set; }
    public Action? ShowWindow { get; set; }
    /// <summary>Asks for a paid app's purchase when none is shared yet (the purchase window); null = cancelled.</summary>
    public Func<Entry, Bought?>? AskPurchase { get; set; }
    /// <summary>Asked before Console Labs is updated: its open windows close, with whatever runs in them. False = leave it as it is.</summary>
    public Func<bool>? AskClose { get; set; }
    /// <summary>True: Launchpad's own setup is running and will stop this copy. False: it didn't, Launchpad stays.</summary>
    public Action<bool>? Leaving { get; set; }
    private bool _installing;
    /// <summary>Apps asked for while a batch runs: they go next, as their own batch, instead of being ignored.</summary>
    private readonly List<Entry> _queued = [];

    private bool _retrying;
    private Task? _check;

    /// <summary>The last check reached no server (offline, or all of them down): what the window shows is older answers,
    /// and it says so instead of "Checked just now".</summary>
    public bool Offline { get; private set; }

    /// <summary>Launchpad last: its own update closes it, so it goes after the others.</summary>
    public IEnumerable<Entry> Updates => Entries.Append(Self).Where(e => e.HasUpdate);
    public IEnumerable<Entry> InstalledApps => Entries.Where(e => e.Installed is not null);
    public IEnumerable<Entry> Missing => Entries.Where(e => e.Installed is null);

    /// <summary>What's installed, read again (cards, Uninstall entries, trial clocks). Cheap: run it whenever the window opens.</summary>
    public void Scan()
    {
        foreach (var e in Entries)
        {
            e.Installed = Detect.Find(e.App);
            e.Trial = e.Installed?.Trial == true ? TrialClock.Read(e.App.Id) : null;
            e.Available ??= Feeds.Cached(e.App);
        }
        Changed?.Invoke();
    }

    /// <summary>The newest Launchpad, from its own check.</summary>
    public void FoundSelf(Available latest)
    {
        Self.Available = latest;
        if (Self.Busy is null) Self.Last = null;     // a new check retires the failure left on the card
        Changed?.Invoke();
    }

    /// <summary>The newer Launchpad whose setup waits on the disk, checked: offered at the bottom of the sidebar.</summary>
    public Version? SelfReady { get; private set; }
    public void SelfIsReady(Version version) { SelfReady = version; Changed?.Invoke(); }

    /// <summary>Everything Launchpad would install now is downloaded: "ready" in the window and the tray, "available" until then.</summary>
    public bool AllReady => Updates.Where(e => e.UpdatesHere).ToList() is { Count: > 0 } here
        && here.All(e => e == Self ? SelfReady == e.Available!.Version : e.Ready);

    private bool _downloading;

    /// <summary>After a check: downloads the updates found, one after another, and leaves them waiting. Nothing is installed
    /// and nothing is asked: a bought copy whose purchase isn't shared yet is downloaded when the user updates it.</summary>
    public async Task DownloadUpdates()
    {
        if (_downloading) return;
        _downloading = true;
        try
        {
            foreach (var e in Entries)
            {
                if (e.Busy is not null) continue;
                if (!e.UpdatesHere || e.Route is not { } route) { e.Downloaded = null; Installer.Discard(e.App.Id); continue; }
                var purchase = route.Kind == JobKind.Bought && e.App.Id != "shelf" ? Purchase.Read(e.App.Id) : null;
                if (route.Kind == JobKind.Bought && e.App.Id != "shelf" && purchase is null) continue;
                bool done = false;      // a last report can come after the download has ended
                var progress = new Progress<double>(p =>
                {
                    if (done) return;
                    if (e.Busy is not null)     // Update was pressed meanwhile: the install waits for this same download
                    {
                        var status = $"Downloading {p * 100:0}%";
                        if (e.Busy == status) return;
                        e.Busy = status; e.Progress = p;
                        Progressed?.Invoke(e);
                    }
                    else if (!e.Getting) { e.Getting = true; Changed?.Invoke(); }
                });
                try
                {
                    await Installer.Get(new Job(e.App, route.File, e.Available!.Version, route.Kind, purchase), progress, CancellationToken.None);
                    e.Downloaded = route.File.Sha256;
                }
                catch (Exception ex) when (Updater.Failed(ex)) { AppLog.Write($"{e.App.Name}: update not downloaded, tried again at the next check: {ex.Message}"); }
                finally { done = true; e.Getting = false; Changed?.Invoke(); }
            }
        }
        finally { _downloading = false; }
    }

    /// <summary>Asks every feed for the newest versions, then shows the notices that are due. While a check runs, asking
    /// again gives that same check: whoever asked waits for its answer instead of going on without one.</summary>
    public Task Check() => _check is { IsCompleted: false } ? _check : _check = RunCheck();

    private async Task RunCheck()
    {
        Checking = true;
        Changed?.Invoke();
        try
        {
            Scan();
            int answered = Feeds.Answered;
            var before = Entries.ToDictionary(e => e, e => e.Last);
            // GitHub answers in parallel; the site's feeds queue themselves a second apart inside Feeds
            await Task.WhenAll(Entries.Select(async e => e.Available = await Feeds.Latest(e.App) ?? e.Available));
            Offline = Feeds.Answered == answered;
            if (!Offline)
            {
                State.LastCheck = DateTime.UtcNow;
                State.Save();
                // a failure that was on a card before this check goes: the card is back to its version and its button.
                // One from an install that ended while the check ran is new, and stays.
                foreach (var e in Entries.Where(e => e.Busy is null && e.Last is not null && ReferenceEquals(e.Last, before[e]))) e.Last = null;
            }
            AppLog.Write(Offline ? "Checked: no server answered" : $"Checked: {Updates.Count()} updates, {Entries.Count(e => e.Available is null)} feeds without an answer"
                + (Feeds.LimitedUntil is { } until ? $"; GitHub is refusing requests until {until.ToLocalTime():HH:mm}, so its apps show the last answer" : ""));
        }
        finally
        {
            Checking = false;
            Changed?.Invoke();
        }
        PostNotices();
        RetryAfterLimit();
        RetryWhenOffline();
    }

    /// <summary>For an app nothing is known about yet (a first run): checks, or waits for the check already running, with
    /// the app's card showing it instead of sitting still.</summary>
    public async Task CheckFor(Entry e)
    {
        e.Busy = "Checking…"; e.Progress = null; e.Last = null;
        Changed?.Invoke();
        try { await Check(); }
        finally
        {
            e.Busy = null;
            Changed?.Invoke();
        }
    }

    /// <summary>A check GitHub refused runs again when its limit ends, not at the next one six hours later.</summary>
    private async void RetryAfterLimit()
    {
        if (_retrying || Feeds.LimitedUntil is not { } until) return;
        _retrying = true;
        await Task.Delay(until - DateTime.UtcNow + TimeSpan.FromSeconds(30));
        _retrying = false;
        await ((App)System.Windows.Application.Current).CheckNow();
    }

    /// <summary>A check that reached nobody (the PC wasn't online yet at logon) runs again in five minutes, not at the
    /// next one six hours later. GitHub's limit has its own wait, above.</summary>
    private async void RetryWhenOffline()
    {
        if (_retrying || !Offline || Feeds.LimitedUntil is not null) return;
        _retrying = true;
        await Task.Delay(TimeSpan.FromMinutes(5));
        _retrying = false;
        // not when a check has been answered meanwhile (Check now, once the connection came up)
        if (Offline && System.Windows.Application.Current is App app) await app.CheckNow();
    }

    /// <summary>What the button that installs the updates says, the same in the window, the tray and the notice: "Update"
    /// for a single one, "Update all" when every update installs here, "Update N apps" when some only update themselves.</summary>
    public static string UpdateLabel(int here, int total) =>
        here != total ? $"Update {here} {(here == 1 ? "app" : "apps")}" : total == 1 ? "Update" : "Update all";

    /// <summary>Started from the window, the tray or a notice: the window comes up, so the downloads and how they end can
    /// be seen (from a notice or the tray nothing showed, and a failure stayed on a card nobody was looking at).</summary>
    public Task UpdateAll()
    {
        ShowWindow?.Invoke();
        return Install(Updates.Where(e => e.UpdatesHere).ToList());
    }

    /// <summary>Installs or updates the apps, free and paid (trials and bought copies), one UAC prompt for the lot.</summary>
    public async Task Install(IReadOnlyList<Entry> entries)
    {
        if (entries.Count == 0) return;
        if (_installing)
        {
            foreach (var e in entries.Where(e => e.Busy is null && e.Route is not null))
            {
                _queued.Add(e);
                e.Busy = "Waiting"; e.Progress = null; e.Last = null;
            }
            Changed?.Invoke();
            return;
        }
        _installing = true;
        var jobs = new List<Job>();
        bool self = entries.Contains(Self);
        foreach (var e in entries)
        {
            if (e == Self || e.Route is not { } route) continue;
            if (e.App.Id == "consolelabs" && e.Installed is not null && AskClose?.Invoke() == false) continue;
            Bought? purchase = null;
            if (route.Kind == JobKind.Bought && e.App.Id != "shelf")
            {
                purchase = Purchase.Read(e.App.Id) ?? AskPurchase?.Invoke(e);
                if (purchase is null) continue;      // cancelled: this one waits, the rest go ahead
            }
            jobs.Add(new Job(e.App, route.File, e.Available!.Version, route.Kind, purchase));
            e.Busy = "Waiting"; e.Progress = null; e.Last = null;
        }
        if (jobs.Count == 0)
        {
            _installing = false;
            if (self) await InstallSelf();
            return;
        }
        Changed?.Invoke();
        try
        {
            var outcomes = await Installer.Run(jobs, (id, status, progress) =>
            {
                var e = Entries.First(x => x.App.Id == id);
                if (e.Busy == status) return;       // the same whole percent: nothing to draw
                e.Busy = status; e.Progress = progress;
                Progressed?.Invoke(e);
            }, CancellationToken.None);
            foreach (var e in entries)
            {
                e.Busy = null; e.Progress = null;
                if (outcomes.TryGetValue(e.App.Id, out var o)) e.Last = o;
            }
            // not after a failure: Launchpad would close over the card that says what went wrong
            self &= outcomes.Values.All(o => o.Ok);
        }
        finally
        {
            _installing = false;
            Scan();
            if (_queued.Count > 0)
            {
                var next = _queued.ToList();
                _queued.Clear();
                foreach (var e in next) e.Busy = null;
                if (self && !next.Contains(Self)) next.Add(Self);      // last of all, after the ones that waited
                self = false;
                _ = Install(next);
            }
        }
        if (self) await InstallSelf();
    }

    private async Task InstallSelf()
    {
        if (Self.Available is not { } latest || !Self.HasUpdate) return;
        _installing = true;
        Self.Busy = "Preparing"; Self.Progress = null; Self.Last = null;
        Changed?.Invoke();
        var progress = new Progress<double>(p => { Self.Busy = $"Downloading {(int)(p * 100)}%"; Self.Progress = p; Progressed?.Invoke(Self); });
        var why = await Updater.Install(latest, progress, () => Leaving?.Invoke(true));
        Leaving?.Invoke(false);
        _installing = false;
        Self.Busy = null; Self.Progress = null; Self.Last = new Outcome(false, why);
        Changed?.Invoke();
    }

    public void Open(Entry e)
    {
        if (e.Installed is { } i) Installer.Open(e.App.Web ?? i.Exe);
        else Installer.Open(e.App.Page());
    }

    // ───────────── notices (vault Launchpad.md §5) ─────────────

    /// <summary>Which trial notice is due with this many days left: "3days" with 3 or 2 left (the PC may have been off on the
    /// day), "lastday" on the last day, none otherwise.</summary>
    public static string? TrialStage(int left) => left switch { 3 or 2 => "3days", 1 => "lastday", _ => null };

    /// <summary>The key of the trial notice due for this app now, or null. The trial's start is in it: a new trial gets its
    /// own notices, a restart doesn't repeat one, and a bought copy (no longer "trial" on its card) gets none.</summary>
    public static string? TrialKey(Entry e) =>
        e.Installed?.Trial == true && e.Trial is { } t && e.App.TrialOffer is not null && TrialStage(t.Left) is { } stage
            ? $"trial:{e.App.Id}:{t.Start}:{stage}" : null;

    public void PostNotices()
    {
        foreach (var e in Entries)
        {
            if (TrialKey(e) is not { } key || State.Seen(key) || e.Trial is not { } t || e.App.TrialOffer is not { } offer) continue;
            var stage = TrialStage(t.Left);
            Notice.Post(new NoticeContent(
                [Theme.Icon(e.App.Id)],
                stage == "lastday" ? $"Your {e.App.Name} trial ends today" : $"Your {e.App.Name} trial ends in {t.Left} days",
                $"Buy {e.App.Name} now and keep everything as you've set it up.",
                offer.Price, offer.Offer,
                "Buy now — 20% off", () => Installer.Open(e.App.BuyPage),
                null, key, () => State.MarkOnce(key)));
        }
    }
}
