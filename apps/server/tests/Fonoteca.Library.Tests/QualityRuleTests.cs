using Fonoteca.Library.Browsing;
using Fonoteca.Library.Catalogue;
using Fonoteca.Library.Quality;
using Fonoteca.Sdk.Audio;
using Fonoteca.Sdk.Downloads;

namespace Fonoteca.Library.Tests;

public sealed class QualityRuleTests
{
    [Theory]
    [InlineData("flac", 24, 96000, null, "FLAC 24/96")]
    [InlineData("flac", 16, 44100, null, "FLAC 16/44.1")]
    [InlineData("flac", 24, 192000, null, "FLAC 24/192")]
    [InlineData("alac", 24, 88200, null, "ALAC 24/88.2")]
    [InlineData("flac", null, 44100, null, "FLAC 44.1 kHz")]
    [InlineData("flac", 24, null, null, "FLAC 24-bit")]
    [InlineData("flac", null, null, null, "FLAC")]
    [InlineData("mp3", 16, 44100, 320, "MP3 320")]
    [InlineData("aac", null, 44100, 323, "AAC 323")]
    [InlineData("mp3", null, null, null, "MP3")]
    [InlineData("pcm_s24le", 24, 96000, null, "WAV 24/96")]
    [InlineData(null, null, null, 320, "Lossy 320")]
    public void AFileIsToldByItsCodecDepthAndRateOrBitRate(string? codec, int? depth, int? rate, int? bitrate, string expected) =>
        Assert.Equal(expected, FileFormat.Text(codec, depth, rate, bitrate));

    [Fact]
    public void WhatALibraryHoldsAndWhatAProviderOffersAreToldInTheSameWords()
    {
        var held = FileFormat.Text("flac", 24, 96000, null);
        var offered = AudioFormatText.Of(new OfferedQuality(true, 24, 96000, "flac"));

        Assert.Equal(held, offered);
        Assert.Equal("MP3 320", AudioFormatText.Of(new OfferedQuality(false, Codec: "mp3", BitrateKbps: 320)));
        Assert.Equal("Lossless 16/44.1", AudioFormatText.Of(new OfferedQuality(true, 16, 44100)));
    }

    [Theory]
    [InlineData("flac", 16, 44100, QualityClass.CdQuality)]
    [InlineData("flac", 24, 44100, QualityClass.HiRes)]
    [InlineData("flac", 16, 48000, QualityClass.HiRes)]
    [InlineData("flac", 24, 192000, QualityClass.HiRes)]
    [InlineData("flac", null, 44100, QualityClass.CdQuality)]
    [InlineData("flac", null, 96000, QualityClass.HiRes)]
    [InlineData("alac", 16, 44100, QualityClass.CdQuality)]
    [InlineData("pcm_s16le", 16, 44100, QualityClass.CdQuality)]
    [InlineData("dsd_lsbf", 1, 2822400, QualityClass.HiRes)]
    [InlineData("mp3", 16, 44100, QualityClass.Lossy)]
    [InlineData("aac", 24, 96000, QualityClass.Lossy)]
    [InlineData(null, 24, 96000, QualityClass.Lossy)]
    public void LosslessAudioBeyondCdIsHiResAndLossyAudioIsLossyWhateverItsDepthAndRate(string? codec, int? depth, int? rate, QualityClass expected) =>
        Assert.Equal(expected, AudioQuality.Classify(AudioQuality.IsLossless(codec), depth, rate));

    [Fact]
    public void OneFormatIsItsOwnTextAndAVariableRateAlbumIsOneFormat()
    {
        var variable = AlbumFormat.Of([new("mp3", 16, 44100, 190, 3), new("mp3", 16, 48000, 250, 1)])!;
        var single = AlbumFormat.Of([new("flac", 24, 96000, 1000, 9)])!;

        Assert.Equal("MP3 205", variable.Text);
        Assert.Equal(QualityClass.Lossy, variable.Quality);
        Assert.Equal(4, variable.Files);
        Assert.Equal("FLAC 24/96", single.Text);
        Assert.Equal(QualityClass.HiRes, single.Quality);
    }

    [Fact]
    public void MixedFilesAreNamedByHowManyHoldEachWithTheCodecSaidOnce()
    {
        var sameCodec = AlbumFormat.Of([new("flac", 16, 44100, null, 3), new("flac", 24, 96000, null, 12)])!;
        var otherCodec = AlbumFormat.Of([new("flac", 16, 44100, null, 12), new("mp3", 16, 44100, 320, 1)])!;

        Assert.Equal("FLAC 24/96 + 16/44.1", sameCodec.Text);
        Assert.Equal(QualityClass.CdQuality, sameCodec.Quality);
        Assert.Equal("FLAC 16/44.1 + MP3 320", otherCodec.Text);
        Assert.Equal(QualityClass.Lossy, otherCodec.Quality);
    }

    [Fact]
    public void MoreThanThreeFormatsAreJustMixedAndNoFilesAreNoFormat()
    {
        var many = AlbumFormat.Of([new("flac", 16, 44100, null, 1), new("flac", 24, 96000, null, 1), new("mp3", null, null, 128, 1), new("aac", null, null, 256, 1)])!;

        Assert.Equal(AlbumFormat.Mixed, many.Text);
        Assert.Null(AlbumFormat.Of([]));
    }

    [Theory]
    [InlineData("cover.jpg", FileEntryKind.Cover)]
    [InlineData("Folder.PNG", FileEntryKind.Cover)]
    [InlineData("booklet-01.jpg", FileEntryKind.Booklet)]
    [InlineData("Booklet.pdf", FileEntryKind.Booklet)]
    [InlineData("scan.jpg", FileEntryKind.Image)]
    [InlineData("album.cue", FileEntryKind.Other)]
    [InlineData("cover.pdf", FileEntryKind.Other)]
    public void AFileBesideTheMusicIsKnownByItsName(string name, FileEntryKind expected) =>
        Assert.Equal(expected, FileKinds.OfFileBeside(name));

    private static CreditedSong Credited(int track, params (string Role, string Person)[] credits) =>
        new($"so-{track}", $"Track {track}", 1, track, [.. credits.Select(credit => new Credit(credit.Role, new ArtistReference("ar-" + credit.Person, credit.Person)))]);

    [Fact]
    public void SongsInARunThatStateTheSameCreditsAreOneGroupAndALaterRunOfOtherPlayersIsAnother()
    {
        var groups = CreditGroups.Of([
            Credited(1, ("trumpet", "Miles"), ("drums", "Cobb")),
            Credited(2, ("drums", "Cobb"), ("trumpet", "Miles")),
            Credited(3, ("trumpet", "Miles"), ("drums", "Cobb")),
            Credited(4, ("piano", "Evans")),
            Credited(5, ("trumpet", "Miles"), ("drums", "Cobb"))]);

        Assert.Equal([[1, 2, 3], [4], [5]], groups.Select(group => group.Songs.Select(song => song.Track!.Value).ToArray()));
        Assert.Equal(["Cobb", "Miles"], groups[0].Credits.Select(credit => credit.Artist.Name));
        Assert.Empty(CreditGroups.Of([]));
    }

    [Fact]
    public void SongsWithNoCreditsAtAllAreAGroupWithNone()
    {
        var group = Assert.Single(CreditGroups.Of([Credited(1), Credited(2)]));

        Assert.Equal(2, group.Songs.Count);
        Assert.Empty(group.Credits);
    }
}
