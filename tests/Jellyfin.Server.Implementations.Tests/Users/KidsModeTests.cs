using System;
using System.Globalization;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Users;

public class KidsModeTests
{
    [Theory]
    [InlineData(2020, 0, 0)]
    [InlineData(2015, 10, 1)]
    [InlineData(2012, 14, 1)]
    [InlineData(2010, 15, 3)]
    public void GetEffectiveMaxParentalRating_UsesMinimumAgeFromBirthYear(int birthYear, int score, int subScore)
    {
        var user = new User("kid", "auth", "reset");
        user.SetPreference(PreferenceKind.KidsBirthYear, [birthYear.ToString(CultureInfo.InvariantCulture)]);

        Assert.Equal((score, subScore), user.GetEffectiveMaxParentalRating(new DateTime(2026, 12, 8)));
    }

    [Fact]
    public void GetEffectiveMaxParentalRating_AdultKidsProfileIsUnrestricted()
    {
        var user = new User("kid", "auth", "reset");
        user.SetPreference(PreferenceKind.KidsBirthYear, ["2007"]);

        Assert.Equal(((int?)null, (int?)null), user.GetEffectiveMaxParentalRating(new DateTime(2026, 12, 8)));
    }
}
