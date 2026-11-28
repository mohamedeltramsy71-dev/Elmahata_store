using Elmahata.Domain.Shifts;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class ShiftTests
{
    private static readonly DateTime OpenedAt = new(2026, 1, 15, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ClosedAt = new(2026, 1, 15, 20, 0, 0, DateTimeKind.Utc);

    public static TheoryData<decimal> InvalidCash => new() { -1m, 10.005m };

    public static TheoryData<decimal, decimal, decimal> ClosingCases => new()
    {
        { 1000m, 950m, -50m },
        { 1000m, 1020.50m, 20.50m },
        { 1000m, 1000m, 0m },
    };

    [Fact]
    public void New_shift_is_open_with_its_opening_cash()
    {
        var shift = OpenShift();

        shift.Status.ShouldBe(ShiftStatus.Open);
        shift.OpeningCash.ShouldBe(500m);
        shift.ClosedAtUtc.ShouldBeNull();
        shift.Difference.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(InvalidCash))]
    public void Invalid_opening_cash_is_rejected(decimal openingCash)
    {
        Should.Throw<ArgumentException>(() => Shift.Open(1, 1, 1, OpenedAt, openingCash));
    }

    [Theory]
    [MemberData(nameof(ClosingCases))]
    public void Closing_calculates_the_difference(decimal expected, decimal actual, decimal difference)
    {
        var shift = OpenShift();

        shift.Close(1, ClosedAt, expected, actual);

        shift.Difference.ShouldBe(difference);
    }

    [Fact]
    public void Closing_records_who_closed_and_when()
    {
        var shift = OpenShift();

        shift.Close(7, ClosedAt, 500m, 500m, "counted twice");

        shift.Status.ShouldBe(ShiftStatus.Closed);
        shift.ClosedById.ShouldBe(7);
        shift.ClosedAtUtc.ShouldBe(ClosedAt);
        shift.Notes.ShouldBe("counted twice");
    }

    [Fact]
    public void Closed_shift_cannot_be_closed_again()
    {
        var shift = OpenShift();
        shift.Close(1, ClosedAt, 500m, 500m);

        Should.Throw<InvalidOperationException>(() => shift.Close(2, ClosedAt, 500m, 400m));

        shift.ActualCash.ShouldBe(500m);
        shift.ClosedById.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(InvalidCash))]
    public void Invalid_counted_cash_leaves_the_shift_open(decimal actualCash)
    {
        var shift = OpenShift();

        Should.Throw<ArgumentException>(() => shift.Close(1, ClosedAt, 500m, actualCash));

        shift.Status.ShouldBe(ShiftStatus.Open);
        shift.ActualCash.ShouldBeNull();
    }

    private static Shift OpenShift() => Shift.Open(1, 1, 1, OpenedAt, 500m);
}
