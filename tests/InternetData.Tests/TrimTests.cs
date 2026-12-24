using System.Xml.Linq;

using Xunit;

namespace InternetData.Tests;

/// <summary>
/// The library reads JSON by reflection, which a trimmed app's linker cannot see, so the package
/// tells it to keep the whole assembly. scripts/check-trim.sh publishes an app both ways.
/// </summary>
public class TrimTests
{
    [Fact]
    public void TheAssemblyTellsTheTrimmerToKeepAllOfIt()
    {
        var assembly = typeof(InternetDataClient).Assembly;

        using var stream = assembly.GetManifestResourceStream("ILLink.Descriptors.xml");

        Assert.NotNull(stream);
        var kept = Assert.Single(XDocument.Load(stream).Root!.Elements("assembly"));
        Assert.Equal(assembly.GetName().Name, kept.Attribute("fullname")!.Value);
        Assert.Equal("all", kept.Attribute("preserve")!.Value);
    }
}
