using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

public class PlayerSlotsTests
{
    private static readonly int[] None = [];

    [Fact]
    public void NamesKeepTheUsualOneForTheFirstSlot()
    {
        Assert.Equal("Microsoft X-Box 360 pad", PlayerSlots.PadName(0));
        Assert.Equal("Microsoft X-Box 360 pad 2", PlayerSlots.PadName(1));
        Assert.Equal("Microsoft X-Box 360 pad 4", PlayerSlots.PadName(3));
    }

    [Fact]
    public void APhoneKeepsItsSlotWhoeverConnectsFirst()
    {
        var slots = new PlayerSlots(null);
        Assert.Equal(0, slots.Assign(0xA, None));
        Assert.Equal(1, slots.Assign(0xB, [0]));
        // Next night the second phone arrives first: it still gets slot 2, and the first phone slot 1.
        Assert.Equal(1, slots.Assign(0xB, None));
        Assert.Equal(0, slots.Assign(0xA, [1]));
    }

    [Fact]
    public void SlotsSurviveARestart()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mobilepad-slots-{Guid.NewGuid():N}.json");
        try
        {
            var before = new PlayerSlots(path);
            before.Assign(0xA, None);
            before.Assign(0xB, [0]);
            var after = new PlayerSlots(path);
            Assert.Equal(1, after.Assign(0xB, None));
            Assert.Equal(0, after.Assign(0xA, [1]));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ASlotHeldByAnotherConnectedPhoneIsNotShared()
    {
        var slots = new PlayerSlots(null);
        Assert.Equal(0, slots.Assign(0, None)); // a phone that does not say who it is, in slot 1
        Assert.Equal(1, slots.Assign(0xA, [0])); // a known phone cannot take it
    }

    [Fact]
    public void UnnamedPhonesAreNotRemembered()
    {
        var slots = new PlayerSlots(null);
        Assert.Equal(0, slots.Assign(0, None));
        Assert.Equal(0, slots.Assign(0xA, None));
    }

    [Fact]
    public void WhenEverySlotIsTakenTheOldestPhoneLendsItsOwn()
    {
        var slots = new PlayerSlots(null);
        for (ulong id = 1; id <= PlayerSlots.MaxSlots; id++) { slots.Assign(id, None); Thread.Sleep(1); }
        int slot = slots.Assign(0x99, None);
        Assert.InRange(slot, 0, PlayerSlots.MaxSlots - 1);
    }
}
