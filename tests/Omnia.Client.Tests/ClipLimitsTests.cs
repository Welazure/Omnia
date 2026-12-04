using Omnia.Shared.Contracts;

namespace Omnia.Client.Tests;

// P6 contract case 1 and 2: the shared clip model accepts exactly the documented byte budget.
public sealed class ClipLimitsTests
{
    [Fact]
    public void IsWithinLimit_AtByteBoundary_IsValid()
    {
        var content = new string('a', ClipLimits.MaxContentBytes);

        Assert.Equal(ClipLimits.MaxContentBytes, ClipLimits.ByteCount(content));
        Assert.True(ClipLimits.IsWithinLimit(content));
    }

    [Fact]
    public void IsWithinLimit_OneByteOverLimit_IsInvalid()
    {
        var content = new string('a', ClipLimits.MaxContentBytes + 1);

        Assert.Equal(ClipLimits.MaxContentBytes + 1, ClipLimits.ByteCount(content));
        Assert.False(ClipLimits.IsWithinLimit(content));
    }

    [Fact]
    public void IsWithinLimit_MultiByteAtByteBoundary_IsValid()
    {
        // U+00E9 is two UTF-8 bytes, so this is exactly MaxContentBytes bytes with half the characters.
        var content = new string('\u00e9', ClipLimits.MaxContentBytes / 2);

        Assert.Equal(ClipLimits.MaxContentBytes, ClipLimits.ByteCount(content));
        Assert.True(ClipLimits.IsWithinLimit(content));
    }

    [Fact]
    public void IsWithinLimit_MultiByteOverByteBoundary_IsInvalid()
    {
        var content = new string('\u00e9', ClipLimits.MaxContentBytes / 2 + 1);

        Assert.Equal(ClipLimits.MaxContentBytes + 2, ClipLimits.ByteCount(content));
        Assert.False(ClipLimits.IsWithinLimit(content));
    }
}
