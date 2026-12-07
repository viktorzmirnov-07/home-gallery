using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using HomeGallery.Infrastructure.Catalog;
using ImageMagick;
using Microsoft.Data.Sqlite;

namespace HomeGallery.Tests;

public sealed class CatalogTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("home-gallery-catalog-").FullName;
    private GalleryPaths Paths => new(Path.Combine(temp, "root"), Path.Combine(temp, "state"));
    private string Add(string rel, params byte[] bytes)
    {
        string path = Path.Combine(Paths.Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }
    public void Dispose() => Directory.Delete(temp, true);

    [Fact]
    public void ScanPreservesMetadataAndNaturalPageOrder()
    {
        Add("nsfw/Album/sub/page10.JPG", 1); Add("nsfw/Album/sub/page2.jpg", 2); Add("nsfw/Album/sub/page1.jpg", 3);
        Add("comics/Book/chapter10/3.png", 4); Add("comics/Book/chapter2/10.png", 5); Add("comics/Book/chapter2/2.png", 6);
        Add("comics/loose.jpg", 7); Add("comics/Book/clip.mp4", 8); Add("sfw/.cache/a.jpg", 9); Add("other/video.mp4", 10);
        using var db = new SqliteGalleryCatalog(Paths);
        db.Scan(default);
        Assert.Equal(6, db.All().Count);
        var item = db.All().Single(x => x.Name == "page1.jpg");
        Assert.Equal(new[] { "Album", "sub" }, item.FolderTags);
        Assert.Equal("Album", item.Album);
        db.UpdateMetadata(item.Id, true, ["favorite", "nsfw", "sub", "favorite"], false);
        Assert.Equal(new[] { "favorite" }, db.Get(item.Id).CustomTags);
        Assert.True(db.SetClassification(item, ["scene"]));
        Assert.True(db.SetDuration(item, 54));
        var before = db.Revision;
        db.Scan(default);
        Assert.Equal(before, db.Revision);
        CatalogQuery q = new("nsfw", "all", "Album", "page", false, [], "name-desc", 1, 1);
        static string[] Names(object page) => JsonSerializer.SerializeToElement(page, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .GetProperty("items").EnumerateArray().Select(x => x.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(new[] { "page2.jpg" }, Names(q.Page(db.Snapshot())));
        Assert.Equal(new[] { "2.png", "10.png", "3.png" }, Names((q with { Scope = "comics", Album = null, Text = "", Offset = 0, Limit = 8 }).Page(db.Snapshot())));
        var summary = JsonSerializer.SerializeToElement(q.Summary(db.Snapshot(), false));
        Assert.Equal(1, summary.GetProperty("favorites").GetInt32());
        Assert.Equal(2, summary.GetProperty("comicsAlbums").GetArrayLength());
        File.AppendAllText(db.GetPath(item), "changed");
        db.Scan(default);
        var changed = db.Get(item.Id);
        Assert.Equal(0, changed.Tagged);
        Assert.Equal(1, changed.Favorite);
        Assert.Contains("scene", changed.CustomTags);
        Assert.Null(changed.Duration);
        Assert.False(db.SetClassification(item, ["stale"]));
        Assert.False(db.SetDuration(item, 900));
    }

    [Fact]
    public void LegacyIdsAndMetadataSurviveUpgradeAndReopen()
    {
        var file = new FileInfo(Add("sfw/Straße.jpg", 123));
        Directory.CreateDirectory(Paths.State);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Paths.State, "library.sqlite"), Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE media(id TEXT PRIMARY KEY,rel TEXT UNIQUE,kind TEXT,scope TEXT,album TEXT,folder_tags TEXT,
                    size INTEGER,mtime INTEGER,present INTEGER DEFAULT 1,favorite INTEGER DEFAULT 0,tags TEXT DEFAULT '[]',
                    tagged INTEGER DEFAULT 0,hash TEXT,dhash TEXT,color TEXT,aspect REAL);
                INSERT INTO media VALUES('original-id','sfw/Straße.jpg','image','sfw','','[]',1,$stamp,1,1,'["custom"]',1,NULL,NULL,NULL,NULL);
                """;
            command.Parameters.AddWithValue("$stamp", (file.LastWriteTimeUtc.Ticks - DateTime.UnixEpoch.Ticks) * 100L);
            command.ExecuteNonQuery();
        }
        using (var db = new SqliteGalleryCatalog(Paths))
        {
            db.Scan(default);
            Assert.Equal("original-id", Assert.Single(db.All()).Id);
            var beforeIndex = db.Revision;
            db.IndexMediaDates(default);
            Assert.Equal("modified", db.Get("original-id").MediaDate.Source);
            var indexedRevision = db.Revision;
            Assert.True(indexedRevision > beforeIndex);
            db.IndexMediaDates(default);
            Assert.Equal(indexedRevision, db.Revision);
            Assert.Throws<ArgumentException>(() => db.GetPath(db.Get("original-id") with { Rel = "../bad.jpg" }));
            var receipt = db.Trash("original-id");
            Assert.False(File.Exists(file.FullName));
            Assert.Empty(db.All());
            Add("sfw/Straße.jpg", 2);
            Assert.Throws<ArgumentException>(() => db.Undo(receipt.Token));
            Assert.Equal(2, File.ReadAllBytes(file.FullName)[0]);
            File.Delete(file.FullName);
            Assert.Equal("original-id", db.Undo(receipt.Token).Id);
            Assert.Throws<ArgumentException>(() => db.Undo(receipt.Token));
        }
        using var reopened = new SqliteGalleryCatalog(Paths);
        var item = reopened.Get("original-id");
        Assert.Equal(HomeGallery.Domain.MediaDate.FromModified(item.Mtime), item.MediaDate);
        Assert.Equal(1, item.Favorite); Assert.Equal(1, item.Tagged); Assert.Contains("custom", item.CustomTags);
        Assert.Equal(123, File.ReadAllBytes(file.FullName)[0]);
    }

    [Fact]
    public void DotPrefixedMediaCanBeOpenedAndRestoredWhileHiddenDirectoriesStayExcluded()
    {
        string photo = Add("sfw/.photo.HEIC", 1);
        Add("sfw/.cache/hidden.jpg", 2);
        Add("sfw/.settings", 3);
        Add("sfw/.jpg", 4);
        using var db = new SqliteGalleryCatalog(Paths);
        db.Scan(default);
        var item = Assert.Single(db.All());
        Assert.Equal(Path.GetFullPath(photo), db.GetPath(item));
        Assert.Throws<ArgumentException>(() => db.GetPath(item with { Rel = "sfw/.cache/hidden.jpg" }));
        Assert.Throws<ArgumentException>(() => db.GetPath(item with { Rel = "sfw/.settings" }));
        Assert.Throws<ArgumentException>(() => db.GetPath(item with { Rel = "sfw/../outside.jpg" }));
        var receipt = db.Trash(item.Id);
        Assert.False(File.Exists(photo));
        Assert.Equal(item.Id, db.Undo(receipt.Token).Id);
        Assert.True(File.Exists(photo));
    }

    [Fact]
    public void RestartRollsBackAnInterruptedTrashMove()
    {
        string source = Add("sfw/original.jpg", 1, 2, 3);
        using (var db = new SqliteGalleryCatalog(Paths)) db.Scan(default);
        string token = Guid.NewGuid().ToString("N");
        string target = Path.Combine(Paths.Root, ".gallery-trash", token, "original.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Paths.State, "library.sqlite"), Pooling = false }.ToString()))
        {
            connection.Open();
            using var mark = connection.CreateCommand();
            mark.CommandText = "INSERT INTO gallery_pending_move VALUES($token,'sfw/original.jpg',0)";
            mark.Parameters.AddWithValue("$token", token);
            mark.ExecuteNonQuery();
        }
        File.Move(source, target);
        using var restarted = new SqliteGalleryCatalog(Paths);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(source));
        Assert.False(File.Exists(target));
        Assert.Single(restarted.All());
    }

    [Fact]
    public async Task ExactCleanupPlansVerifiesAndRestoresOnlyByteIdenticalFiles()
    {
        Add("nsfw/album/original.mp4", 1, 2, 3); Add("nsfw/Locked_Folder/dup.mp4", 1, 2, 3); Add("sfw/other.mp4", 1, 2, 4);
        using var db = new SqliteGalleryCatalog(Paths);
        db.Scan(default);
        var loser = db.All().Single(x => x.Name == "dup.mp4");
        db.UpdateMetadata(loser.Id, true, ["keep-this"]);
        var cleanup = new ExactCleanup(db, Paths);
        var plan = await cleanup.RunAsync(false, default);
        Assert.Equal(3, db.All().Count); Assert.Equal("nsfw/album/original.mp4", Assert.Single(plan.Plan).Keep);
        var execution = await cleanup.RunAsync(true, default);
        Assert.Equal(1, execution.Removed); Assert.Equal(3, execution.Bytes);
        Assert.Equal(2, db.All().Count);
        var keep = db.All().Single(x => x.Name == "original.mp4");
        Assert.Contains("keep-this", keep.CustomTags); Assert.Equal(1, keep.Favorite);
        Assert.Equal(1, cleanup.Restore(execution.JournalPath!, default));
        Assert.Equal(0, cleanup.Restore(execution.JournalPath!, default));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(db.GetPath(loser)));
    }

    [Fact]
    public async Task DuplicateReviewGroupsSimilarImagesAndPersistsWithoutChangingOriginals()
    {
        using var solid = new MagickImage(MagickColors.Blue, 60, 80);
        var original = solid.ToByteArray(MagickFormat.Jpeg); var compressed = solid.ToByteArray(MagickFormat.Png);
        Add("sfw/orig.jpg", original); Add("sfw/copy.jpg", original); Add("sfw/picture.png", compressed);
        using var different = new MagickImage(MagickColors.Red, 60, 80); Add("sfw/other.jpg", different.ToByteArray(MagickFormat.Jpeg));
        using var db = new SqliteGalleryCatalog(Paths);
        db.Scan(default);
        var media = new ThumbnailFixture(db);
        await using (var scanner = new DuplicateScanner(db, media, Paths))
        {
            scanner.Start("all", 95);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (scanner.Status.Active) await Task.Delay(10, limit.Token);
            var group = Assert.Single(scanner.Results().Groups!);
            Assert.Equal("visual", group.Type); Assert.Equal(3, group.Ids.Length);
        }
        await using var reopened = new DuplicateScanner(db, media, Paths);
        var id = db.All().Single(x => x.Name == "picture.png").Id;
        db.Trash(id);
        Assert.Equal(2, Assert.Single(reopened.Results().Groups!).Ids.Length);
        Assert.Equal(original, File.ReadAllBytes(db.GetPath(db.All().Single(x => x.Name == "orig.jpg"))));
    }

    private sealed class ThumbnailFixture(IGalleryCatalog catalog) : IMediaService
    {
        public Task<string> GetThumbnailAsync(MediaItem item, CancellationToken ct) => Task.FromResult(catalog.GetPath(item));
        public Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken ct, bool publicOnly = false) => throw new NotSupportedException();
        public Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken ct) => throw new NotSupportedException();
        public Task<MediaStatus> GetStatusAsync(CancellationToken ct) => throw new NotSupportedException();
        public VideoPreparation StartVideoPreparation(string scope) => throw new NotSupportedException();
        public void StopVideoPreparation() => throw new NotSupportedException();
    }
}
