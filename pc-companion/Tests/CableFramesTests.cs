using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

public class CableFramesTests
{
    [Fact]
    public void FramesOfOneTransferComeBackWhole()
    {
        byte[] sent = [.. CableFrames.Frame(CableFrames.Open, 7), .. CableFrames.Frame(CableFrames.Data, 7, [1, 2, 3]), .. CableFrames.Frame(CableFrames.Close, 7)];
        var read = CableFrames.Read(sent, sent.Length).ToList();
        Assert.Equal([CableFrames.Open, CableFrames.Data, CableFrames.Close], read.Select(f => f.Type));
        Assert.All(read, f => Assert.Equal(7, f.Connection));
        Assert.Equal([1, 2, 3], read[1].Data.ToArray());
    }

    [Fact]
    public void LargestFrameIsAShortUsbPacket() =>
        Assert.True(CableFrames.Frame(CableFrames.Data, 0, new byte[CableFrames.MaxData]).Length < 512);

    [Fact]
    public void CutOrAbsurdFramesAreIgnored()
    {
        var whole = CableFrames.Frame(CableFrames.Data, 1, [9, 9, 9, 9]);
        Assert.Empty(CableFrames.Read(whole, whole.Length - 1));
        Assert.Empty(CableFrames.Read([2, 1, 0xFF, 0xFF, 0, 0], 6));
        Assert.Empty(CableFrames.Read([], 0));
    }
}
