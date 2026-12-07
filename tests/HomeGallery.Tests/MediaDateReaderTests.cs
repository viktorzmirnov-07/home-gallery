using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using HomeGallery.Infrastructure.Catalog;
using ImageMagick;

namespace HomeGallery.Tests;

public sealed class MediaDateReaderTests : IDisposable
{
    private readonly DirectoryInfo temporary = Directory.CreateTempSubdirectory("gallery-dates-");
    public void Dispose() => temporary.Delete(recursive: true);

    [Theory]
    [InlineData(".jpg", null)]
    [InlineData(".jpg", "-07:00")]
    [InlineData(".heic", "+05:30")]
    public void OriginalExifDateBeatsFilenameAndPreservesCameraClock(string extension, string? offset)
    {
        var path = Path.Combine(temporary.FullName, "IMG_20261130_123456" + extension);
        if (extension == ".heic")
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "capture-date.heic"), path);
        else
        {
            using var image = new MagickImage(MagickColors.Blue, 16, 12);
            var profile = new ExifProfile();
            profile.SetValue(ExifTag.DateTimeOriginal, "2019:07:04 23:11:12");
            profile.SetValue(ExifTag.SubsecTimeOriginal, "98");
            if (offset is not null) profile.SetValue(ExifTag.OffsetTimeOriginal, offset);
            image.SetProfile(profile);
            image.Write(path);
        }
        var actual = MediaDateReader.Read(path, "image", 0);
        Assert.Equal("2019-07-04T23:11:12.98" + offset, actual.Value);
        Assert.Equal("photo-metadata", actual.Source);
    }

    [Theory]
    [InlineData("IMG_20211031_104528_055(1).jpg", "2021-10-31T10:45:28.055")]
    [InlineData("VID_20220806_225501.mp4", "2022-08-06T22:55:01")]
    [InlineData("PXL_20220424_153611009.MP.jpg", "2022-04-24T15:36:11.009")]
    [InlineData("PANO_20220914_111200.jpg", "2022-09-14T11:12:00")]
    [InlineData("IMG-20200301-WA0021.jpg", "2020-03-01")]
    [InlineData("Screenshot_2024-02-29-10-15-32.jpg", "2024-02-29T10:15:32")]
    [InlineData("GX010250.mp4", null)]
    [InlineData("IMG_1234.jpg", null)]
    [InlineData("IMG_20230229_001122.jpg", null)]
    public void MissingMetadataUsesARecognizableNameOrModifiedTime(string name, string? date)
    {
        var path = Path.Combine(temporary.FullName, name);
        File.WriteAllBytes(path, []);
        var actual = MediaDateReader.Read(path, name.EndsWith(".mp4") ? "video" : "image", 1_700_000_000_000_000_000);
        if (date is not null) Assert.Equal(date, actual.Value);
        else Assert.StartsWith("2023-11-14T22:13:20", actual.Value);
        Assert.Equal(date is null ? "modified" : "filename", actual.Source);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void QuickTimeMovieAndTrackHeadersReadTheUtcClockAfterMediaData(int version, bool trackOnly)
    {
        static byte[] Box(string type, byte[] data)
        {
            byte[] result = new byte[8 + data.Length];
            BinaryPrimitives.WriteInt32BigEndian(result, result.Length);
            Encoding.ASCII.GetBytes(type).CopyTo(result, 4);
            data.CopyTo(result, 8);
            return result;
        }
        byte[] header = new byte[12];
        header[0] = (byte)version;
        var seconds = (ulong)(new DateTime(2021, 1, 18, 23, 4, 53) - new DateTime(1904, 1, 1)).TotalSeconds;
        if (version == 0) BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)seconds);
        else BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(4), seconds);
        byte[] atom = trackOnly ? Box("trak", Box("tkhd", header)) : Box("mvhd", header);
        var path = Path.Combine(temporary.FullName, "IMG_1000.mov");
        File.WriteAllBytes(path, [.. Box("mdat", new byte[5]), .. Box("moov", atom)]);
        var actual = MediaDateReader.Read(path, "video", 0, "never-run-ffprobe");
        Assert.Equal("2021-01-18T23:04:53Z", actual.Value);
        Assert.Equal("video-metadata", actual.Source);
    }

    [Fact]
    public void TruncatedExifFallsBackButAnUnavailableOriginalCanBeRetried()
    {
        var path = Path.Combine(temporary.FullName, "IMG_20241105_112233.jpg");
        Assert.Throws<FileNotFoundException>(() => MediaDateReader.Read(path, "image", 0));
        File.WriteAllBytes(path, Convert.FromHexString("FFD8FFE10055457869660000"));
        var actual = MediaDateReader.Read(path, "image", 0);
        Assert.Equal("filename", actual.Source);
        Assert.Equal("2024-11-05T11:22:33", actual.Value);
    }

    [Fact]
    public async Task AppleRecordingDatePreservesTheRecordedOffsetAheadOfTheMovieHeader()
    {
        var path = Path.Combine(temporary.FullName, "IMG_1001.mov");
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "-nostdin", "-loglevel", "error", "-f", "lavfi", "-i", "color=blue:s=32x32",
            "-frames:v", "1", "-c:v", "mpeg4", "-metadata", "creation_time=2024-01-01T00:15:00Z",
            "-metadata", "com.apple.quicktime.creationdate=2018-07-12T23:20:00-0700", "-movflags", "use_metadata_tags", path })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        Assert.Equal("2018-07-12T23:20:00-07:00", MediaDateReader.Read(path, "video", 0).Value);
        Assert.Equal("2024-01-01T00:15:00Z", MediaDateReader.Read(path, "video", 0, "unavailable-ffprobe").Value);
    }
}
