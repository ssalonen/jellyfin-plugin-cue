using System;
using Jellyfin.Plugin.Cue.Playback;
using Xunit;

namespace Jellyfin.Plugin.Cue.Tests;

public sealed class SliceTokenSignerTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static SliceToken Sample() => new(
        Guid.Parse("11111111-2222-3333-4444-555555555555"),
        "/media/Music/Album/płyta.flac",
        44100,
        88200,
        _now.AddHours(1).ToUnixTimeSeconds());

    [Fact]
    public void ASignedTokenReadsBack()
    {
        var signer = new SliceTokenSigner();
        var token = Sample();

        Assert.True(signer.TryValidate(signer.Sign(token), _now, out var parsed));
        Assert.Equal(token, parsed);
    }

    [Fact]
    public void TheTokenIsUrlSafe()
    {
        var value = new SliceTokenSigner().Sign(Sample());

        Assert.DoesNotContain("+", value, StringComparison.Ordinal);
        Assert.DoesNotContain("/", value, StringComparison.Ordinal);
        Assert.DoesNotContain("=", value, StringComparison.Ordinal);
    }

    [Fact]
    public void ATamperedTokenIsRejected()
    {
        var signer = new SliceTokenSigner();
        var value = signer.Sign(Sample());
        var tampered = value[..^2] + (value[^2] == 'A' ? "BB" : "AA");

        Assert.False(signer.TryValidate(tampered, _now, out _));
    }

    [Fact]
    public void AnotherKeyIsRejected()
    {
        var value = new SliceTokenSigner().Sign(Sample());

        Assert.False(new SliceTokenSigner().TryValidate(value, _now, out _));
    }

    [Fact]
    public void AnExpiredTokenIsRejected()
    {
        var signer = new SliceTokenSigner();

        Assert.False(signer.TryValidate(signer.Sign(Sample()), _now.AddHours(2), out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("nodot")]
    [InlineData(".")]
    [InlineData("a.b")]
    [InlineData("!!!.!!!")]
    public void MalformedTokensAreRejectedWithoutThrowing(string? value)
    {
        Assert.False(new SliceTokenSigner().TryValidate(value, _now, out _));
    }
}
