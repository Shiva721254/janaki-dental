namespace Janaki.Fixtures;

public sealed record SyntheticReservationFixture(
    Guid ReservationId,
    int ChairNumber,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    bool IsActive);

public static class SyntheticChairFixtures
{
    public static readonly DateTimeOffset BaseSlotUtc =
        new(2027, 1, 10, 4, 15, 0, TimeSpan.Zero); // 10:00 Asia/Kathmandu

    public static SyntheticReservationFixture ActiveSlot(
        int chairNumber, int offsetMinutes, int durationMinutes = 30) =>
        new(
            Guid.NewGuid(),
            chairNumber,
            BaseSlotUtc.AddMinutes(offsetMinutes),
            BaseSlotUtc.AddMinutes(offsetMinutes + durationMinutes),
            IsActive: true);

    public static SyntheticReservationFixture InactiveSlot(
        int chairNumber, int offsetMinutes, int durationMinutes = 30) =>
        new(
            Guid.NewGuid(),
            chairNumber,
            BaseSlotUtc.AddMinutes(offsetMinutes),
            BaseSlotUtc.AddMinutes(offsetMinutes + durationMinutes),
            IsActive: false);
}
