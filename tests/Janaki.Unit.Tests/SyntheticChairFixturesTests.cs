using Janaki.Fixtures;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class SyntheticChairFixturesTests
{
    [Fact]
    public void BaseSlotUtcAnchorsToKathmanduMorningInUtc()
    {
        Assert.Equal(TimeSpan.Zero, SyntheticChairFixtures.BaseSlotUtc.Offset);
        Assert.Equal(new DateTimeOffset(2027, 1, 10, 4, 15, 0, TimeSpan.Zero), SyntheticChairFixtures.BaseSlotUtc);
    }

    [Fact]
    public void ActiveAndInactiveSlotsProduceDistinctIdsAndExpectedIntervals()
    {
        var first = SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 0, durationMinutes: 30);
        var adjacent = SyntheticChairFixtures.ActiveSlot(chairNumber: 1, offsetMinutes: 30, durationMinutes: 45);
        var cancelled = SyntheticChairFixtures.InactiveSlot(chairNumber: 2, offsetMinutes: 15, durationMinutes: 20);
        Assert.NotEqual(first.ReservationId, adjacent.ReservationId);
        Assert.True(first.IsActive);
        Assert.False(cancelled.IsActive);
        Assert.Equal(first.EndUtc, adjacent.StartUtc);
        Assert.Equal(TimeSpan.FromMinutes(20), cancelled.EndUtc - cancelled.StartUtc);
    }
}
