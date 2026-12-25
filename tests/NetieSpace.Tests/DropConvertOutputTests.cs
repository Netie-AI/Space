using NetieSpace.Apps.Md;
using NetieSpace.Helpers;

namespace NetieSpace.Tests;

/// <summary>
/// SP-PEEK: peek of DropConvert output (folder X holding X.md, or an .md beside X.assets).
/// Fixture: tests/fixtures/dropconvert/Quarterly (Quarterly.md + Quarterly.assets/fig1.png).
/// </summary>
public class DropConvertOutputTests : IDisposable
{
    private static readonly string Fixture =
        IoPath.Combine(ProjectRoot.Find(), "tests", "fixtures", "dropconvert", "Quarterly");

    private static readonly string FixtureMd = IoPath.Combine(Fixture, "Quarterly.md");

    private readonly string _tmp = IoPath.Combine(IoPath.GetTempPath(), "netie-dc-" + Guid.NewGuid().ToString("N"));

    public DropConvertOutputTests() => IoDirectory.CreateDirectory(_tmp);

    public void Dispose() => IoDirectory.Delete(_tmp, true);

    private static string? Find(string path) => DropConvertOutput.FindMarkdown(path, IoFile.Exists, IoDirectory.Exists);

    // ---- detection ----

    [Fact]
    public void A_folder_holding_its_own_md_opens_that_md()
    {
        Assert.Equal(FixtureMd, Find(Fixture));
        Assert.Equal(FixtureMd, Find(Fixture + IoPath.DirectorySeparatorChar));
    }

    [Fact]
    public void An_md_with_a_sibling_assets_folder_opens_itself()
    {
        Assert.Equal(FixtureMd, Find(FixtureMd));
    }

    [Fact]
    public void An_md_without_assets_and_a_folder_without_its_md_are_not_dropconvert()
    {
        var plainMd = IoPath.Combine(_tmp, "notes.md");
        IoFile.WriteAllText(plainMd, "# notes");
        var folder = IoPath.Combine(_tmp, "Other");
        IoDirectory.CreateDirectory(folder);
        IoFile.WriteAllText(IoPath.Combine(folder, "readme.md"), "# readme");
        var assetsOnly = IoPath.Combine(_tmp, "Pic.assets");
        IoDirectory.CreateDirectory(assetsOnly);

        Assert.Null(Find(plainMd));
        Assert.Null(Find(folder));
        Assert.Null(Find(assetsOnly));
        Assert.Null(Find(IoPath.Combine(_tmp, "Pic.md"))); // assets folder, but no .md
        Assert.Null(Find(""));
        Assert.Null(Find(null));
    }

    [Fact]
    public void A_txt_beside_an_assets_folder_is_not_dropconvert()
    {
        IoDirectory.CreateDirectory(IoPath.Combine(_tmp, "a.assets"));
        var txt = IoPath.Combine(_tmp, "a.txt");
        IoFile.WriteAllText(txt, "x");
        Assert.Null(Find(txt));
    }

    [Fact]
    public void Assets_folder_is_the_md_stem_plus_assets()
    {
        Assert.Equal(IoPath.Combine(Fixture, "Quarterly.assets"), DropConvertOutput.AssetsFolderOf(FixtureMd));
    }

    [Fact]
    public void Fixture_md_has_a_table_and_a_picture_in_its_assets()
    {
        var md = IoFile.ReadAllText(FixtureMd);
        Assert.Contains("| Quarter | Revenue (RM) | Growth |", md);
        Assert.Contains("](Quarterly.assets/fig1.png)", md);
    }

    // ---- page policy ----

    [Fact]
    public void Local_only_policy_goes_first_in_head()
    {
        var page = DropConvertOutput.WithLocalOnlyPolicy("<!DOCTYPE html><html><head><meta charset=\"utf-8\"/></head><body></body></html>");
        Assert.StartsWith("<!DOCTYPE html><html><head>" + DropConvertOutput.ContentSecurityPolicy, page);
        Assert.Contains("default-src 'none'", DropConvertOutput.ContentSecurityPolicy);
        Assert.Contains("img-src data:", DropConvertOutput.ContentSecurityPolicy);
        Assert.DoesNotContain("http", DropConvertOutput.ContentSecurityPolicy.Replace("http-equiv", ""));
    }

    [Fact]
    public void Local_only_policy_without_head_is_prepended()
    {
        Assert.StartsWith(DropConvertOutput.ContentSecurityPolicy, DropConvertOutput.WithLocalOnlyPolicy("<p>x</p>"));
    }
}
