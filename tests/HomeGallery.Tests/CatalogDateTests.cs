using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Domain;
using HomeGallery.Infrastructure.Catalog;
using ImageMagick;

namespace HomeGallery.Tests;

public sealed class CatalogDateTests
{
    [Fact]
    public void AChangedOriginalCannotPublishADateForThePreviousInventory()
    {
        string temp = Directory.CreateTempSubdirectory("home-gallery-date-").FullName;
        try
        {
            var paths = new GalleryPaths(Path.Combine(temp, "library"), Path.Combine(temp, "state"));
            string folder = Directory.CreateDirectory(Path.Combine(paths.Root, "sfw")).FullName;
            string path = Path.Combine(folder, "IMG_20210504_235900.jpg");
            using (var image = new MagickImage(MagickColors.Blue, 8, 8)) image.Write(path);
            File.SetLastWriteTimeUtc(path, new DateTime(2025, 10, 4, 12, 0, 0, DateTimeKind.Utc));
            using var catalog = new SqliteGalleryCatalog(paths);
            catalog.Scan(default);
            var initial = Assert.Single(catalog.All());
            Assert.Equal("modified", initial.MediaDate.Source);
            var revision = catalog.Revision;
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 5, 15, 12, 0, 0, DateTimeKind.Utc));
            catalog.IndexMediaDates(default);
            Assert.Equal(revision, catalog.Revision);

            catalog.Scan(default);
            catalog.IndexMediaDates(default);
            var corrected = catalog.Get(initial.Id);
            Assert.Equal("filename", corrected.MediaDate.Source);
            Assert.StartsWith("2021-05-04T23:59:00", corrected.MediaDate.Value);
            Assert.NotEqual(initial.Mtime, corrected.Mtime);
            Assert.Equal(2026, File.GetLastWriteTimeUtc(path).Year);
            var complete = catalog.Revision;
            catalog.Scan(default);
            catalog.IndexMediaDates(default);
            Assert.Equal(complete, catalog.Revision);

            File.SetLastWriteTimeUtc(path, new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Utc));
            catalog.Scan(default);
            Assert.Equal("modified", catalog.Get(initial.Id).MediaDate.Source);
            catalog.IndexMediaDates(default);
            Assert.Equal(corrected.MediaDate, catalog.Get(initial.Id).MediaDate);
        }
        finally { Directory.Delete(temp, true); }
    }

    [Fact]
    public void CaptureSortUsesInstantsAndStablePathTiesRegardlessOfModifiedOrder()
    {
        static MediaItem Item(string name, string captureDate, long mtime) =>
            new(name, "sfw/" + name, "image", "sfw", "", 10, mtime, 0, 0, null, [], [],
                new MediaDate(captureDate, "photo-metadata"));
        var snapshot = new CatalogSnapshot(1, [
            Item("b.jpg", "2023-03-01T09:15:00Z", 30),
            Item("early.jpg", "2023-03-01T10:00:00+02:00", 40),
            Item("a.jpg", "2023-03-01T10:15:00+01:00", 20),
            Item("latest.jpg", "2023-03-01T05:30:00-04:00", 10)
        ]);
        string[] Sorted(string sort, int offset = 0, int limit = 10)
        {
            var query = new CatalogQuery("sfw", "all", null, "", false, [], sort, offset, limit);
            var json = JsonSerializer.SerializeToElement(query.Page(snapshot), JsonSerializerOptions.Web);
            return json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToArray();
        }
        Assert.Equal(["latest.jpg", "a.jpg", "b.jpg", "early.jpg"], Sorted("newest"));
        Assert.Equal(["early.jpg", "a.jpg", "b.jpg", "latest.jpg"], Sorted("oldest"));
        Assert.Equal(["b.jpg"], Sorted("newest", 2, 1));
    }
}
