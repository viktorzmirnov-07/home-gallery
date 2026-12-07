using HomeGallery.Application;
using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Tests;

public class DirectoryBrowserTests
{
    [Fact]
    public void Browser_lists_immediate_folders_and_excludes_its_own_state()
    {
        var fixture = Directory.CreateTempSubdirectory("gallery-directories-");
        try
        {
            var root = fixture.CreateSubdirectory("library");
            root.CreateSubdirectory("photos").CreateSubdirectory("nested");
            root.CreateSubdirectory("albums");
            root.CreateSubdirectory(".trash");
            File.WriteAllText(Path.Combine(root.FullName, "sample.txt"), "test file");
            var state = root.CreateSubdirectory("state");
            var browser = new DirectoryBrowser(new(root.FullName, state.FullName));
            var list = browser.List(root.FullName, default);
            Assert.Equal(root.FullName, list.Path);
            Assert.Equal(fixture.FullName, list.Parent);
            Assert.Equal(["albums", "photos"], list.Directories.Select(d => d.Name));
            Assert.Equal(root.FullName, browser.List(list.Directories[1].Path, default).Parent);
            Assert.Throws<ArgumentException>(() => browser.List(state.FullName, default));
        }
        finally { fixture.Delete(true); }
    }
}
