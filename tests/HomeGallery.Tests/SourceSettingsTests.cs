using System.Text.Json;
using HomeGallery.Api.Hosting;
using HomeGallery.Application;
using HomeGallery.Infrastructure.Catalog;
using Microsoft.Extensions.Configuration;

namespace HomeGallery.Tests;

public sealed class SourceSettingsTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("gallery-sources-").FullName;
    private GalleryPaths Paths => new(Path.Combine(temp, "library"), Path.Combine(temp, "state"));
    private string Folder(string rel) => Directory.CreateDirectory(Path.Combine(temp, rel)).FullName;
    private string Photo(string rel)
    {
        string path = Path.GetFullPath(Path.Combine(temp, rel));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public void SectionsKeepStableIdsAndFavoritesWhenRenamedOrHidden()
    {
        string folder = Folder("external/sky");
        Photo("external/sky/night/moon.jpg");
        Photo("library/sfw/day.jpg");
        string sectionId, favoriteId;
        using (var db = new SqliteGalleryCatalog(Paths))
        {
            Assert.Equal(new[] { "sfw", "nsfw", "comics" }, db.GetSections().Select(s => s.Id));
            sectionId = db.SaveSection(null, new("Astrophotography")).Id;
            Assert.Throws<ArgumentException>(() => db.SaveSection(null, new(" astrophotography ")));
            Assert.Throws<KeyNotFoundException>(() => db.SaveSection("missing", new("New name")));
            db.AddSource(new(folder, sectionId, "root"));
            db.Scan(default);
            var moon = db.All().Single(item => item.Scope == sectionId);
            Assert.Equal("night", moon.Album);
            favoriteId = moon.Id;
            foreach (var item in db.All()) db.UpdateMetadata(item.Id, true, []);
            db.SaveSection(sectionId, new("Observations", false));
        }
        using var reopened = new SqliteGalleryCatalog(Paths);
        Assert.Equal(new GallerySection(sectionId, "Observations", false), reopened.GetSections().Single(s => s.Id == sectionId));
        Assert.Equal(folder, reopened.GetSources().Single(s => s.Scope == sectionId).Path);
        var favorites = Browse() with { Scope = sectionId, Favorites = true };
        var only = Assert.Single(Json(favorites.Page(reopened.Snapshot())).GetProperty("items").EnumerateArray());
        Assert.Equal(favoriteId, only.GetProperty("id").GetString());
        Assert.Equal(1, Json(favorites.Summary(reopened.Snapshot(), false)).GetProperty("favorites").GetInt32());
        Assert.True(reopened.SaveSection(sectionId, new("Observations")).Visible);
    }

    private static CatalogQuery Browse(string? albumId = null, bool exact = false) =>
        new("all", "all", null, "", false, [], "name-asc", 0, 100, albumId, exact);
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private static int Count(SqliteGalleryCatalog db, string albumId, bool exact = false) =>
        Json(Browse(albumId, exact).Page(db.Snapshot())).GetProperty("total").GetInt32();

    [Fact]
    public void ExistingSectionsMigrateOnceAndNewSectionsStayPrivate()
    {
        Directory.CreateDirectory(Paths.State);
        using (var old = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(Paths.State, "library.sqlite")};Pooling=False"))
        {
            old.Open();
            using var create = old.CreateCommand();
            create.CommandText = """
                CREATE TABLE gallery_sections(id TEXT PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE, visible INTEGER NOT NULL);
                INSERT INTO gallery_sections VALUES('sfw','My photos',0),('other','Travel',1);
                """;
            create.ExecuteNonQuery();
        }
        Photo("library/sfw/public.jpg");
        Photo("library/nsfw/private.jpg");
        using (var db = new SqliteGalleryCatalog(Paths))
        {
            var publicSection = Assert.Single(db.GetSections(publicOnly: true));
            Assert.Equal(new GallerySection("sfw", "My photos", false, false), publicSection);
            Assert.True(db.GetSections().Single(s => s.Id == "other").IsPrivate);
            Assert.True(db.SaveSection(null, new("New")).IsPrivate);
            db.Scan(default);
            Assert.Equal("public.jpg", Assert.Single(db.Snapshot(publicOnly: true).Items).Name);
            Assert.True(db.SaveSection("sfw", new("Photos", true, true)).IsPrivate);
            Assert.Empty(db.Snapshot(publicOnly: true).Items);
        }
        using var reopened = new SqliteGalleryCatalog(Paths);
        Assert.Empty(reopened.GetSections(publicOnly: true));
        Assert.True(reopened.SaveSection("sfw", new("Renamed")).IsPrivate);
    }

    [Fact]
    public void PrivateAlbumFiltersRawMediaAndAggregatesAfterFlattenRenameAndDisconnect()
    {
        string year = Folder("library/sfw/2025");
        Photo("library/sfw/2025/Trip/private.jpg");
        Photo("library/sfw/2025/Trip/Day2/secret.jpg");
        Photo("library/sfw/2025/Trip notes/public.jpg");
        Photo("library/nsfw/never.jpg");
        string trip, secret;
        using (var db = new SqliteGalleryCatalog(Paths))
        {
            var mount = db.AddSource(new(year, "sfw", "album", "Year", 2));
            db.Scan(default);
            var item = db.All().Single(i => i.Name == "secret.jpg");
            secret = item.Id;
            trip = item.AlbumTrail[1].AlbumId;
            db.UpdateMetadata(secret, true, ["private-tag"]);
            db.SetAlbumPrivacy(new(trip, true));
            Assert.Equal(new AlbumPrivacy(trip, true), Assert.Single(db.GetAlbumPrivacy()));
            var full = db.Snapshot();
            Assert.Contains(item.AlbumId, full.PrivateAlbumIds!);
            var locked = db.Snapshot(publicOnly: true);
            Assert.Equal("public.jpg", Assert.Single(locked.Items).Name);
            Assert.Throws<KeyNotFoundException>(() => db.Get(secret, publicOnly: true));
            var summary = Json((Browse() with { Scope = "sfw" }).Summary(locked, false));
            Assert.Equal(0, summary.GetProperty("favorites").GetInt32());
            Assert.DoesNotContain("private-tag", summary.GetRawText());
            Assert.DoesNotContain("Day2", summary.GetRawText());
            Assert.DoesNotContain(trip + "\"", summary.GetRawText());
            Assert.DoesNotContain(secret, summary.GetRawText());
            db.UpdateAlbum(mount.Id, new("Flat", 0));
            db.Scan(default);
            Assert.Equal("public.jpg", Assert.Single(db.Snapshot(publicOnly: true).Items).Name);
            db.RemoveSource(mount.Id);
            db.Scan(default);
            Assert.Empty(db.Get(secret).AlbumTrail);
            Assert.Throws<KeyNotFoundException>(() => db.Get(secret, publicOnly: true));
        }
        using var reopened = new SqliteGalleryCatalog(Paths);
        Assert.Throws<KeyNotFoundException>(() => reopened.Get(secret, publicOnly: true));
        reopened.SetAlbumPrivacy(new(trip, false));
        Assert.Equal(secret, reopened.Get(secret, publicOnly: true).Id);
        Assert.Equal(3, reopened.Snapshot(publicOnly: true).Items.Count);
    }

    [Fact]
    public void NamedAlbumDepthPreservesRootAndSubtreeMembership()
    {
        string year = Folder("library/sfw/photos");
        Photo("library/sfw/photos/cover.jpg");
        Photo("library/sfw/photos/Travel/weekend.jpg");
        Photo("library/sfw/photos/Travel/Rome/tower.jpg");
        Photo("library/sfw/other.jpg");
        using var db = new SqliteGalleryCatalog(Paths);
        db.Scan(default);
        var tower = db.All().Single(x => x.Name == "tower.jpg");
        db.UpdateMetadata(tower.Id, true, ["architecture"]);
        var source = db.AddSource(new(year, "sfw", "album", "2022", 2));
        db.Scan(default);
        Assert.Equal(4, db.All().Count);
        var row = db.Get(tower.Id);
        Assert.Equal(1, row.Favorite);
        Assert.Contains("architecture", row.CustomTags);
        Assert.Equal(new[] { "2022", "Travel", "Rome" }, row.AlbumTrail.Select(n => n.Name));
        var root = row.AlbumTrail[0]; var travel = row.AlbumTrail[1]; var rome = row.AlbumTrail[2];
        Assert.Null(root.ParentId);
        Assert.Equal(root.AlbumId, travel.ParentId);
        Assert.Equal(travel.AlbumId, rome.ParentId);
        Assert.Equal(3, Count(db, root.AlbumId));
        Assert.Equal(1, Count(db, root.AlbumId, true));
        Assert.Equal(2, Count(db, travel.AlbumId));
        Assert.Equal(1, Count(db, rome.AlbumId));
        var tree = Json(Browse().Summary(db.Snapshot(), false)).GetProperty("albums").EnumerateArray().ToArray();
        Assert.Equal(3, tree.Length);
        Assert.Equal(2, tree.Single(x => x.GetProperty("name").GetString() == "Travel").GetProperty("count").GetInt32());
        db.UpdateAlbum(source.Id, new("Favourites", 1));
        db.Scan(default);
        Assert.Equal(new[] { "Favourites", "Travel" }, db.Get(tower.Id).AlbumTrail.Select(n => n.Name));
        Assert.Equal(2, Count(db, travel.AlbumId, true));
        db.UpdateAlbum(source.Id, new(null, 0));
        db.Scan(default);
        Assert.Equal(3, Count(db, root.AlbumId, true));
        Assert.Equal("Favourites", db.Get(tower.Id).Album);
        db.RemoveSource(source.Id);
        db.Scan(default);
        Assert.Empty(db.Get(tower.Id).AlbumTrail);
        Assert.Equal(4, db.All().Count);
    }

    [Fact]
    public void PrivateLinkedAlbumIsAbsentEvenWhenEmptyAndProtectsNewFiles()
    {
        using var db = new SqliteGalleryCatalog(Paths);
        var album = db.AddSource(new(Folder("external/travel"), "sfw", "album", "My album"));
        string id = album.Id + ":";
        db.SetAlbumPrivacy(new(id, true));
        Assert.Empty(db.Snapshot(publicOnly: true).LinkedAlbums!);
        Assert.Contains(id, db.Snapshot().PrivateAlbumIds!);
        Photo("external/travel/new.jpg");
        db.Scan(default);
        Assert.Empty(db.Snapshot(publicOnly: true).Items);
        db.SetAlbumPrivacy(new(id, false));
        Assert.Single(db.Snapshot(publicOnly: true).LinkedAlbums!);
        Assert.Single(db.Snapshot(publicOnly: true).Items);
    }

    [Fact]
    public void ExternalSourcesCanDisconnectAndRestoreAcrossRestartsWithoutLosingFilesOrMetadata()
    {
        string folder = Folder("drive/albums");
        string mine = Photo("drive/albums/sub/one.jpg");
        string extra = Folder("another");
        Photo("another/other.jpg");
        string id, token, sourceId;
        using (var db = new SqliteGalleryCatalog(Paths))
        {
            sourceId = db.AddSource(new(folder, "sfw", "album", "Shared")).Id;
            db.AddSource(new(extra, "sfw", "album", "Shared"));
            db.Scan(default);
            var rows = db.All();
            Assert.Equal(2, rows.Count);
            Assert.NotEqual(rows[0].AlbumId, rows[1].AlbumId);
            var item = rows.Single(x => x.Name == "one.jpg"); id = item.Id;
            db.UpdateMetadata(id, true, ["before"]);
            Directory.Move(folder, folder + "-offline");
            db.Scan(default);
            Assert.Equal(1, db.Get(id).Favorite);
            Assert.False(db.GetSources().Single(s => s.Id == sourceId).Available);
            Directory.Move(folder + "-offline", folder);
            db.Scan(default);
            Assert.Equal(mine, db.GetPath(db.Get(id)));
            token = db.Trash(id).Token;
            Assert.False(File.Exists(mine));
            Assert.True(File.Exists(Path.Combine(folder, ".gallery-trash", token, "one.jpg")));
            db.RemoveSource(sourceId);
        }

        using var reopened = new SqliteGalleryCatalog(Paths);
        var recovered = reopened.Undo(token);
        Assert.Equal(id, recovered.Id);
        Assert.True(File.Exists(mine));
        Assert.DoesNotContain(reopened.All(), x => x.Id == id);
        Assert.Equal(sourceId, reopened.AddSource(new(folder, "sfw", "album", "Reconnected")).Id);
        reopened.Scan(default);
        Assert.Equal(1, reopened.Get(id).Favorite);
        Assert.Contains("before", reopened.Get(id).CustomTags);
    }

    [Theory]
    [InlineData("Demo")]
    [InlineData("Managed")]
    public async Task ExternalOriginalProtectionKeepsLibraryTrashAndLocalMetadataAvailable(string mode)
    {
        string external = Folder("photos");
        string first = Photo("photos/first.jpg");
        Photo("photos/second.jpg");
        string local = Photo("library/sfw/local.jpg");
        File.WriteAllText(Path.Combine(Paths.Root, ".home-gallery-demo"), "HomeGallery synthetic demo v1");
        string key = Path.Combine(temp, "test-key");
        File.WriteAllText(key, "fixture");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gallery:Mode"] = mode, ["Gallery:Root"] = Paths.Root, ["Gallery:State"] = Paths.State,
            ["Gallery:HubKeyPath"] = key, ["Gallery:ProtectExternalOriginals"] = (mode == "Managed").ToString()
        }).Build();
        var paths = new GalleryHost(config).Paths;
        using var db = new SqliteGalleryCatalog(paths);
        var source = db.AddSource(new(external, "sfw", "root"));
        db.Scan(default);
        var item = db.All().Single(x => x.Name == "first.jpg");
        Assert.True(item.OriginalReadOnly);
        Assert.Contains("demo", db.UpdateMetadata(item.Id, true, ["demo"]).CustomTags);
        Assert.Throws<InvalidOperationException>(() => db.Trash(item.Id));
        var libraryItem = db.All().Single(x => x.Name == "local.jpg");
        Assert.False(libraryItem.OriginalReadOnly);
        var receipt = db.Trash(libraryItem.Id);
        Assert.False(File.Exists(local));
        Assert.Equal(libraryItem.Id, db.Undo(receipt.Token).Id);
        Assert.True(File.Exists(local));
        var result = await new ExactCleanup(db, paths).RunAsync(true, default);
        Assert.Empty(result.Plan);
        Assert.False(Directory.Exists(Path.Combine(external, ".gallery-trash")));
        db.RemoveSource(source.Id);
        Assert.Equal(libraryItem.Id, Assert.Single(db.All()).Id);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(first));
    }

    [Fact]
    public void InvalidOrDuplicateFoldersCannotOverrideScopeOrIndexTheStateDirectory()
    {
        string normal = Folder("library/sfw");
        string empty = Folder("empty/photos");
        using var db = new SqliteGalleryCatalog(Paths);
        Assert.Throws<ArgumentException>(() => db.AddSource(new(normal, "nsfw", "album", "Wrong scope")));
        Assert.Throws<InvalidOperationException>(() => db.AddSource(new(normal, "sfw", "root")));
        Assert.Throws<ArgumentException>(() => db.AddSource(new(Paths.State, "sfw", "album")));
        Assert.Throws<ArgumentException>(() => db.AddSource(new(temp, "sfw", "album")));
        Assert.Throws<ArgumentException>(() => db.AddSource(new(empty, "sfw", "album", "Empty", -1)));
        var source = db.AddSource(new(empty, "sfw", "album", "Empty"));
        var summary = Json(Browse().Summary(db.Snapshot(), false));
        var album = summary.GetProperty("albums")[0];
        Assert.Equal("Empty", album.GetProperty("name").GetString());
        Assert.Equal(0, album.GetProperty("count").GetInt32());
        Assert.Equal(JsonValueKind.Null, album.GetProperty("cover").ValueKind);
        db.RemoveSource(source.Id);
    }

    public void Dispose() => Directory.Delete(temp, recursive: true);
}
