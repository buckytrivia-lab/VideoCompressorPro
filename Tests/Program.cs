using System.Xml.Linq;
using Video_Compressor_Pro.Services;

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "Video Compressor Pro.slnx")))
    root = root.Parent;
if (root == null) throw new DirectoryNotFoundException("Run from a build inside the solution.");

var app = Path.Combine(root.FullName, "Video Compressor Pro");
var manifest = XDocument.Load(Path.Combine(app, "Package.appxmanifest"));
var project = XDocument.Load(Path.Combine(app, "Video Compressor Pro.csproj"));
var tests = new (string Name, Action Run)[]
{
    ("Skip only known estimates with no reduction", () =>
    {
        Require(Savings.NoReduction(100, 101) && Savings.NoReduction(100, 100), "growth or equal");
        Require(!Savings.NoReduction(100, 99) && !Savings.NoReduction(0, 100) &&
            !Savings.NoReduction(100, null), "smaller or unknown");
        Require(!Savings.NoReduction(long.MaxValue, long.MaxValue - 1), "large file precision");
    }),
    ("History stores output names only and respects recording preference", () =>
    {
        var dir = Directory.CreateTempSubdirectory("vcp-history-");
        try
        {
            var path = Path.Combine(dir.FullName, "history.json");
            File.WriteAllText(path, """{"History":[{"When":"2026-12-17T00:00:00Z","Original":100,"Output":80,"Hevc":false}]}""");
            var state = Preferences.Load(path);
            Require(state.RememberHistory && state.History.Single().FileName == null, "legacy history");
            const string name = "Trip compressed (2).mp4";
            state.Record(new(DateTimeOffset.UtcNow, 80, 45, false, Path.Combine(dir.FullName, name)));
            state.RememberHistory = false;
            state.Save(path);
            var saved = Preferences.Load(path);
            saved.Record(new(DateTimeOffset.UtcNow, 90, 60, true, "ignored.mp4"));
            Require(!saved.RememberHistory && saved.History.Count == 2 && saved.History[0].FileName == name,
                "filename and opt-out");
        }
        finally { dir.Delete(true); }
    }),
    ("Preferences, custom presets, history and corruption handling", () =>
    {
        var dir = Directory.CreateTempSubdirectory("vcp-state-");
        try
        {
            var path = Path.Combine(dir.FullName, "state.json");
            var state = Preferences.Load(path);
            Require(state.Defaults.Method == 5, "Balanced on first launch");
            state.Theme = 2;
            state.DefaultFolder = dir.FullName;
            state.Defaults = new Choices(2, 0.125, 3, 2, 1, false, true, true);
            state.Presets.Add(new("Travel", state.Defaults));
            for (int i = 1; i <= 55; i++) state.Record(new(DateTimeOffset.UnixEpoch, 100, i, false));
            state.Save(path);
            var copy = Preferences.Load(path);
            Require(copy.DefaultFolder == dir.FullName && copy.Theme == 2 && copy.Defaults == state.Defaults && copy.Presets.Single() == state.Presets.Single(), "restore");
            Require(copy.History.Count == 50 && copy.History[0].Output == 55, "bounded history");
            copy.History.Clear();
            copy.Save(path);
            Require(Preferences.Load(path).History.Count == 0, "clear");
            File.WriteAllText(path, "{\"Version\":42}");
            try { Preferences.Load(path); throw new Exception("accepted unknown schema"); }
            catch (InvalidDataException) { }
            Require(!new Choices(3, 105).Valid(), "invalid preset");
        }
        finally { dir.Delete(true); }
    }),
    ("Advanced options, portrait fit, no upscale and AAC allocation", () =>
    {
        var opt = new EncodingOptions(720, 30, 96000);
        Require(opt.Fit(1080, 1920) == (720u, 1280u) && opt.Fit(640, 360) == (640u, 360u), "fit");
        Require(opt.Limit(60) == 30 && opt.Limit(23.976) == 23.976, "frame cap");
        var t = TimeSpan.FromSeconds(10);
        Require(Plan.Create(Mode.MB, 1, 5000000, t, true, false, 0)!.Rate ==
            Plan.Create(Mode.MB, 1, 5000000, t, true, false, 96000)!.Rate + 96, "audio budget");
        Require(Estimate.Calculate(t, 1, 400, true, audioBits: 96000)?.Bytes == 620000, "estimate");
        Console.WriteLine($"HEVC discovery: {EncodingOptions.SupportsHevc().GetAwaiter().GetResult()}");
    }),
    ("Sequential jobs, isolated failure and pause boundary", () =>
    {
        var batch = new Batch();
        var order = new List<int>();
        var task = batch.RunAsync(3, i =>
        {
            order.Add(i);
            if (i == 0) batch.Toggle();
            if (i == 1) throw new IOException();
            return Task.CompletedTask;
        }, (_, _) => { }, () => { }, default);
        Require(!task.IsCompleted && order.SequenceEqual(new[] { 0 }), "pause");
        batch.Toggle();
        Require(task.GetAwaiter().GetResult() == 1 && order.SequenceEqual(new[] { 0, 1, 2 }), "resume");
    }),
    ("Cancellation interrupts a paused queue", () =>
    {
        using var token = new CancellationTokenSource();
        var batch = new Batch();
        batch.Toggle();
        var task = batch.RunAsync(1, _ => throw new Exception("ran"), (_, _) => { }, () => { }, token.Token);
        token.Cancel();
        try { task.GetAwaiter().GetResult(); throw new Exception("ignored"); }
        catch (OperationCanceledException) { }
    }),
    ("Presets respond to dimensions, fps and source limits", () =>
    {
        double Rate(Mode m, uint input = 0) => Plan.Preset(m, 1920, 1080, 30, input)!.Rate;
        Require(Rate(Mode.Small) < Rate(Mode.Balanced) && Rate(Mode.Balanced) < Rate(Mode.Quality), "ordering");
        Require(Rate(Mode.Balanced, 1000000) == 750 && Plan.Preset(Mode.Quality, 10, 20, 0, 0) == null, "limits");
    }),
    ("Decimal targets, reserve and audio", () =>
    {
        var t = TimeSpan.FromSeconds(60);
        Plan? Make(Mode m, double v, bool audio = true) => Plan.Create(m, v, 20000000, t, audio, true);
        var plan = Make(Mode.MB, 10)!;
        Require(plan == Make(Mode.GB, 0.01) && plan == Make(Mode.Reduction, 50), "units");
        Require(plan.Target == 10000000 && plan.Reserve == 190096 &&
            Make(Mode.MB, 10, false)!.Rate == plan.Rate + 128, "allocation");
        Require(Make(Mode.MB, 1) == null && Make(Mode.Reduction, 100) == null &&
            Make(Mode.GB, double.NaN) == null, "infeasible");
    }),
    ("Correction excludes fixed audio and mux budget", () =>
    {
        var plan = new Plan(1000, 1000000, Retry: true, FixedBytes: 500000);
        Require(plan.Adjust(1500000)?.Rate == 485 && plan.Adjust(20000000)?.Rate == 64, "video-only adjustment");
        Require((plan with { Rate = 64 }).Adjust(1500000) == null, "floor");
    }),
    ("One optional correction above tolerance", () =>
    {
        var plan = new Plan(2000, 1000000, 0, true);
        Require(plan.Adjust(1020000) == null && plan.Adjust(1100000) is { Rate: 1763, Retry: false }
            && plan.Adjust(1100000)!.Adjust(1200000) == null && plan.Deviation(1100000) == 10, "retry");
    }),
    ("Video and AAC payload estimates", () =>
    {
        var minute = TimeSpan.FromMinutes(1);
        Require(Estimate.Calculate(minute, 30000000, 2000, false)?.Bytes == 15000000, "silent");
        Require(Estimate.Calculate(minute, 30000000, 2000, true)?.Bytes == 15960000, "AAC");
        Require(Estimate.Calculate(TimeSpan.FromTicks(1), 100, 1, false)?.Bytes == 1, "rounding");
    }),
    ("Unavailable metadata and invalid duration", () =>
    {
        foreach (var time in new TimeSpan?[] { null, TimeSpan.Zero, TimeSpan.FromSeconds(-1) })
            Require(Estimate.Calculate(time, 100, 500, false) == null, "duration");
        Require(Estimate.Calculate(TimeSpan.FromSeconds(1), 0, 500, false) is
            { Savings: null, Excessive: false, LowSourceRate: false, MayGrow: false }, "missing size and rates");
    }),
    ("Invalid estimate rates", () =>
    {
        foreach (var rate in new[] { 0, -10, double.NaN, double.PositiveInfinity, 0.5, 100001 })
            Require(Estimate.Calculate(TimeSpan.FromMinutes(1), 100, rate, true) == null, "rate");
    }),
    ("Large sizes and overflow", () =>
    {
        var large = Estimate.Calculate(TimeSpan.FromHours(10), 900000000000, 100000, false);
        Require(large is { Bytes: 450000000000, Savings.Percent: 50 }, "large");
        Require(Estimate.Calculate(TimeSpan.MaxValue, long.MaxValue, 100000, true) == null, "overflow");
    }),
    ("Measured savings and increases", () =>
    {
        Require(Savings.Compare(800, 600) is { Bytes: 200, Percent: 25 }, "saving");
        Require(Savings.Compare(800, 1200) is { Bytes: -400, Percent: -50 }, "growth");
        Require(Savings.Compare(0, 20) == null && Savings.Compare(10, -1) == null, "invalid");
    }),
    ("Feasibility warnings", () =>
    {
        var time = TimeSpan.FromSeconds(1);
        Require(Estimate.Calculate(time, 1000, 500, false, 800000, 1920, 1080, 30)
            is { MayGrow: true, Excessive: true, LowSourceRate: true }, "low density");
        Require(Estimate.Calculate(time, 2000000, 5000, false, 8000000, 1920, 1080, 30)
            is { MayGrow: false, Excessive: false, LowSourceRate: false }, "ordinary");
        Require(Estimate.Calculate(time, 2000000, 500, false, 8000000)?.Excessive == true, "large drop");
    }),
    ("H264 plan, fractional fps and bitrate bounds", NativeTests.Configuration),
    ("Bounded fallback policy", NativeTests.Fallback),
    ("Native silent software request, decode, collisions and cancel", () => NativeTests.Exercise(false).GetAwaiter().GetResult()),
    ("Native AAC hardware preference, decode, collisions and cancel", () => NativeTests.Exercise(true).GetAwaiter().GetResult()),
    ("Offline package capability allowlist", () =>
    {
        var capabilities = manifest.Descendants().Single(e => e.Name.LocalName == "Capabilities");
        var capability = capabilities.Elements().Single();
        Require(capability.Name == XName.Get("Capability",
            "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities")
            && (string?)capability.Attribute("Name") == "runFullTrust", capability.ToString());
    }),
    ("Manifest images resolve to included files", () =>
    {
        var files = project.Descendants("Content").Select(e => (string?)e.Attribute("Include")).ToHashSet();
        var images = manifest.Descendants().SelectMany(e => e.Attributes().Select(a => a.Value))
            .Append(manifest.Descendants().Single(e => e.Name.LocalName == "Logo").Value)
            .Where(s => s.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        foreach (var image in images)
            Require(new[] { image, image[..^4] + ".scale-200.png" }
                .Any(path => files.Contains(path) && File.Exists(Path.Combine(app, path))), image);
    }),
    ("Direct package versions are concrete", () =>
    {
        foreach (var package in project.Descendants("PackageReference"))
            Require(Version.TryParse((string?)package.Attribute("Version"), out _), package.ToString());
    }),
    ("Solution and project references stay inside the repository", () =>
    {
        var solution = XDocument.Load(Path.Combine(root.FullName, "Video Compressor Pro.slnx"));
        foreach (var entry in solution.Descendants("Project"))
        {
            var path = LocalFile(root.FullName, entry.Attribute("Path")!.Value);
            foreach (var reference in XDocument.Load(path).Descendants("ProjectReference"))
                LocalFile(Path.GetDirectoryName(path)!, reference.Attribute("Include")!.Value);
        }
    })
};

int failed = 0;
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine($"PASS {test.Name}"); }
    catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL {test.Name} - {error}"); }
}
Console.WriteLine($"Total {tests.Length}, passed {tests.Length - failed}, failed {failed}, skipped 0");
return failed == 0 ? 0 : 1;

string LocalFile(string directory, string relative)
{
    var path = Path.GetFullPath(relative, directory);
    Require(!Path.IsPathRooted(relative) && path.StartsWith(root.FullName + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase) && File.Exists(path), relative);
    return path;
}

static void Require(bool condition, string detail)
{
    if (!condition) throw new InvalidOperationException(detail);
}
