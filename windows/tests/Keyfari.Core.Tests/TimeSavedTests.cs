// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.Core.Tests;

public class TimeSavedTests
{
    [Fact]
    public void OneActionSavesFiveSeconds()
    {
        Assert.Equal(5, TimeSaved.SecondsFor(1));
        Assert.Equal(0, TimeSaved.SecondsFor(0));
        Assert.Equal(0, TimeSaved.SecondsFor(-3));
    }

    [Fact]
    public void SplitsIntoHoursMinutesAndSeconds()
    {
        Assert.Equal(new TimeSaved.Parts(0, 0, 35), TimeSaved.PartsFor(7));
        Assert.Equal(new TimeSaved.Parts(0, 1, 0), TimeSaved.PartsFor(12));
        // 1000 actions are 5000 seconds.
        Assert.Equal(new TimeSaved.Parts(1, 23, 20), TimeSaved.PartsFor(1000));
    }
}
