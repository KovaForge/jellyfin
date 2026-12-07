using System;
using System.Collections.Generic;
using Emby.Server.Implementations.Drawing;
using Xunit;
using static Emby.Server.Implementations.Drawing.DuplicateMovieBadgeService;

namespace Jellyfin.Server.Implementations.Tests.Drawing;

public class DuplicateMovieBadgeServiceTests
{
    [Fact]
    public void ComputeBadges_SingleMovieInGroup_ReturnsEmpty()
    {
        var badges = ComputeBadges([
            Snapshot("tmdb:19995", "/movies/Avatar.2009.1080p.mkv", "mkv", 20_000_000_000, 1920, 1080, "h264")
        ]);

        Assert.Empty(badges);
    }

    [Fact]
    public void ComputeBadges_DifferentResolutions_ReturnsResolutionOnly()
    {
        var dvd = Snapshot("tmdb:19995", "/movies/Avatar.2009.DVDRip.x264.mkv", "mkv", 3_081_497_481, 720, 480, "h264", audioCodec: "ac3", audioChannels: 6);
        var hd = Snapshot("tmdb:19995", "/movies/Avatar.2009.1080p.BluRay.x264.mkv", "mkv", 20_213_880_253, 1920, 1078, "h264", audioCodec: "ac3", audioChannels: 6);

        var badges = ComputeBadges([dvd, hd]);

        Assert.Equal("480p", badges[dvd.Id]);
        Assert.Equal("1080p", badges[hd.Id]);
    }

    [Fact]
    public void ComputeBadges_ThreeWayResolutionDiff_DistinguishesAllThree()
    {
        var dvd = Snapshot("tmdb:68734", "/movies/Argo.2012.DVDSCR.XviD.avi", "avi", 700_000_000, 720, 400, "mpeg4");
        var pal = Snapshot("tmdb:68734", "/movies/Argo.2012.576p.BDRip.mkv", "mkv", 1_500_000_000, 1024, 432, "h264");
        var hd = Snapshot("tmdb:68734", "/movies/Argo.2012.1080p.BluRay.mp4", "mp4", 4_000_000_000, 1920, 800, "h264");

        var badges = ComputeBadges([dvd, pal, hd]);

        Assert.Equal("480p", badges[dvd.Id]);
        Assert.Equal("576p", badges[pal.Id]);
        Assert.Equal("1080p", badges[hd.Id]);
    }

    [Fact]
    public void ComputeBadges_LowResVsHd_ReturnsSdAndHd()
    {
        var low = Snapshot("tmdb:68735", "/movies/Copy.XviD.avi", "avi", 700_000_000, 624, 256, "mpeg4");
        var hd = Snapshot("tmdb:68735", "/movies/Copy.720p.mkv", "mkv", 1_500_000_000, 1280, 536, "h264");

        var badges = ComputeBadges([low, hd]);

        Assert.Equal("SD", badges[low.Id]);
        Assert.Equal("720p", badges[hd.Id]);
    }

    [Fact]
    public void ComputeBadges_SameResolutionDifferentVideoCodec_ReturnsCodecDiff()
    {
        var x264 = Snapshot("tmdb:100", "/movies/Movie.1080p.x264.mkv", "mkv", 8_000_000_000, 1920, 1080, "h264");
        var hevc = Snapshot("tmdb:100", "/movies/Movie.1080p.HEVC.mkv", "mkv", 5_000_000_000, 1920, 1080, "hevc");

        var badges = ComputeBadges([x264, hevc]);

        Assert.Equal("H264", badges[x264.Id]);
        Assert.Equal("HEVC", badges[hevc.Id]);
    }

    [Fact]
    public void ComputeBadges_SameVideoDifferentAudioCodec_ReturnsAudioCodecDiff()
    {
        var ac3 = Snapshot("tmdb:200", "/movies/Abduction.2011.HDRip.AC3.avi", "avi", 1_400_000_000, 720, 304, "mpeg4", audioCodec: "ac3", audioChannels: 2);
        var mp3 = Snapshot("tmdb:200", "/movies/Abduction.2011.BRRip.XviD.avi", "avi", 1_400_000_000, 720, 304, "mpeg4", audioCodec: "mp3", audioChannels: 2);

        var badges = ComputeBadges([ac3, mp3]);

        Assert.Equal("AC3", badges[ac3.Id]);
        Assert.Equal("MP3", badges[mp3.Id]);
    }

    [Fact]
    public void ComputeBadges_DifferentDynamicRange_ReturnsDynamicRangeDiff()
    {
        var sdr = Snapshot("tmdb:300", "/movies/Dune.2021.2160p.SDR.mkv", "mkv", 25_000_000_000, 3840, 2160, "hevc", videoRangeType: "SDR", videoRange: "SDR");
        var dv = Snapshot("tmdb:300", "/movies/Dune.2021.2160p.DV.mkv", "mkv", 30_000_000_000, 3840, 2160, "hevc", videoRangeType: "DOVIWithHDR10", videoRange: "HDR");

        var badges = ComputeBadges([sdr, dv]);

        Assert.Equal("SDR", badges[sdr.Id]);
        Assert.Equal("DV", badges[dv.Id]);
    }

    [Fact]
    public void ComputeBadges_ExtendedEditionVsTheatrical_ReturnsEditionAndResolution()
    {
        var theatrical = Snapshot("tmdb:400", "/movies/3.Days.to.Kill.2014.720p.mp4", "mp4", 1_000_000_000, 1280, 536, "h264");
        var extended = Snapshot("tmdb:400", "/movies/3.Days.to.Kill.2014.EXTENDED.576p.mkv", "mkv", 2_000_000_000, 1024, 430, "h264");

        var badges = ComputeBadges([theatrical, extended]);

        Assert.Equal("720p", badges[theatrical.Id]);
        Assert.Equal("Extended", badges[extended.Id]);
    }

    [Fact]
    public void ComputeBadges_SplitPartsAndFileSizeFallback_DistinguishesIdenticalStreams()
    {
        var part1 = Snapshot("tmdb:500", "/movies/Domino.2005.DVDRip-cd1.avi", "avi", 734_000_000, 640, 272, "mpeg4", audioCodec: "ac3", audioChannels: 6);
        var part2 = Snapshot("tmdb:500", "/movies/Domino.2005.DVDRip-cd2.avi", "avi", 734_000_000, 640, 272, "mpeg4", audioCodec: "ac3", audioChannels: 6);

        var partBadges = ComputeBadges([part1, part2]);
        Assert.Equal("Part 1", partBadges[part1.Id]);
        Assert.Equal("Part 2", partBadges[part2.Id]);

        var small = Snapshot("tmdb:600", "/movies/CopyA.mkv", "mkv", 3_100_000_000, 1920, 1080, "h264", audioCodec: "ac3", audioChannels: 6);
        var large = Snapshot("tmdb:600", "/movies/CopyB.mkv", "mkv", 20_200_000_000, 1920, 1080, "h264", audioCodec: "ac3", audioChannels: 6);

        var sizeBadges = ComputeBadges([small, large]);
        Assert.Equal("3.1 GB", sizeBadges[small.Id]);
        Assert.Equal("20.2 GB", sizeBadges[large.Id]);
    }

    private static DuplicateMovieSnapshot Snapshot(
        string groupKey,
        string path,
        string container,
        long size,
        int width,
        int height,
        string videoCodec,
        string? videoRangeType = "SDR",
        string? videoRange = "SDR",
        string? audioCodec = "aac",
        int? audioChannels = 2)
    {
        return new DuplicateMovieSnapshot(
            Guid.NewGuid(),
            groupKey,
            path,
            container,
            size,
            width,
            height,
            videoCodec,
            videoRangeType,
            videoRange,
            audioCodec,
            null,
            null,
            audioChannels);
    }
}
