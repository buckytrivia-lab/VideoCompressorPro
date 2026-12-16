using System.Xml.Linq;

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "Video Compressor Pro.slnx")))
    root = root.Parent;
if (root == null) throw new DirectoryNotFoundException("Run from a build inside the solution.");

var app = Path.Combine(root.FullName, "Video Compressor Pro");
var manifest = XDocument.Load(Path.Combine(app, "Package.appxmanifest"));
var project = XDocument.Load(Path.Combine(app, "Video Compressor Pro.csproj"));
var tests = new (string Name, Action Run)[]
{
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
