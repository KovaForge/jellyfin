using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Claims;
using Jellyfin.Api.Constants;
using Jellyfin.Api.Helpers;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Net;
using Xunit;

namespace Jellyfin.Api.Tests.Helpers
{
    public static class RequestHelpersTests
    {
        [Theory]
        [MemberData(nameof(GetOrderBy_Success_TestData))]
        public static void GetOrderBy_Success(IReadOnlyList<ItemSortBy> sortBy, IReadOnlyList<SortOrder> requestedSortOrder, (ItemSortBy, SortOrder)[] expected)
        {
            Assert.Equal(expected, RequestHelpers.GetOrderBy(sortBy, requestedSortOrder));
        }

        [Theory]
        [MemberData(nameof(ResolveBoxSetOrderBy_TestData))]
        public static void ResolveBoxSetOrderBy_ReturnsExpectedOrder(
            string? displayOrder,
            IReadOnlyList<(ItemSortBy OrderBy, SortOrder SortOrder)> requestedOrderBy,
            (ItemSortBy OrderBy, SortOrder SortOrder)[] expected)
        {
            Assert.Equal(expected, RequestHelpers.ResolveBoxSetOrderBy(displayOrder, requestedOrderBy));
        }

        [Fact]
        public static void GetUserId_IsAdmin()
        {
            Guid? requestUserId = Guid.NewGuid();
            Guid? authUserId = Guid.NewGuid();

            var claims = new[]
            {
                new Claim(InternalClaimTypes.UserId, authUserId.Value.ToString("N", CultureInfo.InvariantCulture)),
                new Claim(InternalClaimTypes.IsApiKey, bool.FalseString),
                new Claim(ClaimTypes.Role, UserRoles.Administrator)
            };

            var identity = new ClaimsIdentity(claims, string.Empty);
            var principal = new ClaimsPrincipal(identity);

            var userId = RequestHelpers.GetUserId(principal, requestUserId);

            Assert.Equal(requestUserId, userId);
        }

        [Fact]
        public static void GetUserId_IsApiKey_EmptyGuid()
        {
            Guid? requestUserId = Guid.Empty;

            var claims = new[]
            {
                new Claim(InternalClaimTypes.IsApiKey, bool.TrueString)
            };

            var identity = new ClaimsIdentity(claims, string.Empty);
            var principal = new ClaimsPrincipal(identity);

            var userId = RequestHelpers.GetUserId(principal, requestUserId);

            Assert.Equal(Guid.Empty, userId);
        }

        [Fact]
        public static void GetUserId_IsApiKey_Null()
        {
            Guid? requestUserId = null;

            var claims = new[]
            {
                new Claim(InternalClaimTypes.IsApiKey, bool.TrueString)
            };

            var identity = new ClaimsIdentity(claims, string.Empty);
            var principal = new ClaimsPrincipal(identity);

            var userId = RequestHelpers.GetUserId(principal, requestUserId);

            Assert.Equal(Guid.Empty, userId);
        }

        [Fact]
        public static void GetUserId_IsUser()
        {
            Guid? requestUserId = Guid.NewGuid();
            Guid? authUserId = Guid.NewGuid();

            var claims = new[]
            {
                new Claim(InternalClaimTypes.UserId, authUserId.Value.ToString("N", CultureInfo.InvariantCulture)),
                new Claim(InternalClaimTypes.IsApiKey, bool.FalseString),
                new Claim(ClaimTypes.Role, UserRoles.User)
            };

            var identity = new ClaimsIdentity(claims, string.Empty);
            var principal = new ClaimsPrincipal(identity);

            Assert.Throws<SecurityException>(() => RequestHelpers.GetUserId(principal, requestUserId));
        }

        public static TheoryData<IReadOnlyList<ItemSortBy>, IReadOnlyList<SortOrder>, (ItemSortBy, SortOrder)[]> GetOrderBy_Success_TestData()
        {
            var data = new TheoryData<IReadOnlyList<ItemSortBy>, IReadOnlyList<SortOrder>, (ItemSortBy, SortOrder)[]>();

            data.Add(
                Array.Empty<ItemSortBy>(),
                Array.Empty<SortOrder>(),
                Array.Empty<(ItemSortBy, SortOrder)>());

            data.Add(
                new[]
                {
                    ItemSortBy.IsFavoriteOrLiked,
                    ItemSortBy.Random
                },
                Array.Empty<SortOrder>(),
                new (ItemSortBy, SortOrder)[]
                {
                    (ItemSortBy.IsFavoriteOrLiked, SortOrder.Ascending),
                    (ItemSortBy.Random, SortOrder.Ascending),
                });

            data.Add(
                new[]
                {
                    ItemSortBy.SortName,
                    ItemSortBy.ProductionYear
                },
                new[]
                {
                    SortOrder.Descending
                },
                new (ItemSortBy, SortOrder)[]
                {
                    (ItemSortBy.SortName, SortOrder.Descending),
                    (ItemSortBy.ProductionYear, SortOrder.Descending),
                });

            return data;
        }

        public static TheoryData<string?, IReadOnlyList<(ItemSortBy OrderBy, SortOrder SortOrder)>, (ItemSortBy OrderBy, SortOrder SortOrder)[]> ResolveBoxSetOrderBy_TestData()
        {
            var data = new TheoryData<string?, IReadOnlyList<(ItemSortBy OrderBy, SortOrder SortOrder)>, (ItemSortBy OrderBy, SortOrder SortOrder)[]>();
            var expectedPremiereOrder = new (ItemSortBy OrderBy, SortOrder SortOrder)[]
            {
                (ItemSortBy.PremiereDate, SortOrder.Ascending),
                (ItemSortBy.SortName, SortOrder.Ascending)
            };

            data.Add("PremiereDate", Array.Empty<(ItemSortBy, SortOrder)>(), expectedPremiereOrder);
            data.Add(null, Array.Empty<(ItemSortBy, SortOrder)>(), expectedPremiereOrder);
            data.Add(string.Empty, Array.Empty<(ItemSortBy, SortOrder)>(), expectedPremiereOrder);

            data.Add("PremiereDate", [(ItemSortBy.SortName, SortOrder.Ascending)], expectedPremiereOrder);
            data.Add("PremiereDate", [(ItemSortBy.Name, SortOrder.Ascending)], expectedPremiereOrder);
            data.Add("PremiereDate", [(ItemSortBy.IsFolder, SortOrder.Ascending), (ItemSortBy.SortName, SortOrder.Ascending)], expectedPremiereOrder);
            data.Add("PremiereDate", [(ItemSortBy.IsFolder, SortOrder.Ascending), (ItemSortBy.Name, SortOrder.Ascending)], expectedPremiereOrder);
            data.Add("PremiereDate", [(ItemSortBy.Default, SortOrder.Ascending)], expectedPremiereOrder);

            data.Add(
                "PremiereDate",
                [(ItemSortBy.SortName, SortOrder.Descending)],
                [(ItemSortBy.SortName, SortOrder.Descending)]);
            data.Add(
                "PremiereDate",
                [(ItemSortBy.PremiereDate, SortOrder.Descending)],
                [(ItemSortBy.PremiereDate, SortOrder.Descending)]);
            data.Add(
                "PremiereDate",
                [(ItemSortBy.CommunityRating, SortOrder.Descending)],
                [(ItemSortBy.CommunityRating, SortOrder.Descending)]);
            data.Add(
                "PremiereDate",
                [(ItemSortBy.Random, SortOrder.Ascending)],
                [(ItemSortBy.Random, SortOrder.Ascending)]);

            data.Add("SortName", Array.Empty<(ItemSortBy, SortOrder)>(), [(ItemSortBy.SortName, SortOrder.Ascending)]);
            data.Add("SortName", [(ItemSortBy.SortName, SortOrder.Ascending)], [(ItemSortBy.SortName, SortOrder.Ascending)]);
            data.Add("Default", [(ItemSortBy.SortName, SortOrder.Ascending)], [(ItemSortBy.SortName, SortOrder.Ascending)]);

            return data;
        }
    }
}
