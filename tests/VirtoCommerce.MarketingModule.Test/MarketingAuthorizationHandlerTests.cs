using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json;
using VirtoCommerce.MarketingModule.Core.Model.Promotions;
using VirtoCommerce.MarketingModule.Core.Model.Promotions.Search;
using VirtoCommerce.MarketingModule.Core.Services;
using VirtoCommerce.MarketingModule.Data.Authorization;
using VirtoCommerce.MarketingModule.Web.Authorization;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Security;
using Xunit;
using Permissions = VirtoCommerce.MarketingModule.Core.ModuleConstants.Security.Permissions;

namespace VirtoCommerce.MarketingModule.Test;

public class MarketingAuthorizationHandlerTests
{
    private const string PromotionId = "promotion";

    private readonly MvcNewtonsoftJsonOptions _jsonOptions = new();
    private readonly Mock<IPromotionService> _promotionService = new();

    public MarketingAuthorizationHandlerTests()
    {
        _jsonOptions.SerializerSettings.TypeNameHandling = TypeNameHandling.Auto;
    }

    [Fact]
    public async Task CouponSearch_WithoutPermission_Denied()
    {
        var criteria = new CouponSearchCriteria();

        var succeeded = await AuthorizeAsync(criteria);

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task CouponSearch_WithGlobalPermission_NotRestrictedByStore()
    {
        var criteria = new CouponSearchCriteria();

        var succeeded = await AuthorizeAsync(criteria, GetPermissionClaim());

        succeeded.Should().BeTrue();
        criteria.StoreIds.Should().BeNull();
    }

    [Fact]
    public async Task CouponSearch_WithStoreScope_RestrictedToAllowedStores()
    {
        // The requested store must not widen the user's scope
        var criteria = new CouponSearchCriteria { StoreIds = ["other-store"] };

        var succeeded = await AuthorizeAsync(criteria, GetPermissionClaim("store-1", "store-2"));

        succeeded.Should().BeTrue();
        criteria.StoreIds.Should().BeEquivalentTo("store-1", "store-2");
    }

    [Fact]
    public async Task CouponSearch_WithLimitedPermissionsWithoutRead_Denied()
    {
        // An empty store list means "no restriction" for the search, so it must not be passed there
        var criteria = new CouponSearchCriteria();

        var limitedPermissionsClaim = new Claim(PlatformConstants.Security.Claims.LimitedPermissionsClaimType, Permissions.Access);

        var succeeded = await AuthorizeAsync(criteria, GetPermissionClaim(), limitedPermissionsClaim);

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task UnknownCoupon_WithoutPermission_Denied()
    {
        var succeeded = await AuthorizeAsync(Array.Empty<Coupon>());

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task UnknownCoupon_WithStoreScope_Allowed()
    {
        _promotionService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync([]);

        var succeeded = await AuthorizeAsync(Array.Empty<Coupon>(), GetPermissionClaim("store-1"));

        succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("store-1", true)]
    [InlineData("other-store", false)]
    [InlineData(null, true)]
    public async Task Coupon_WithStoreScope_AllowedOnlyForPromotionInScope(string promotionStoreId, bool expected)
    {
        var promotion = new MockPromotion
        {
            Id = PromotionId,
            StoreIds = promotionStoreId == null ? [] : [promotionStoreId],
        };
        _promotionService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync([promotion]);
        Coupon[] coupons = [new() { Id = "coupon", PromotionId = PromotionId }];

        var succeeded = await AuthorizeAsync(coupons, GetPermissionClaim("store-1"));

        succeeded.Should().Be(expected);
    }

    private async Task<bool> AuthorizeAsync(object resource, params Claim[] claims)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var requirement = new MarketingAuthorizationRequirement(Permissions.Read, checkAllScopes: false);
        var context = new AuthorizationHandlerContext([requirement], user, resource);
        var handler = new MarketingAuthorizationHandler(Options.Create(_jsonOptions), _promotionService.Object, Mock.Of<ICouponService>());

        await handler.HandleAsync(context);

        return context.HasSucceeded;
    }

    private Claim GetPermissionClaim(params string[] storeIds)
    {
        var permission = new Permission
        {
            Name = Permissions.Read,
            AssignedScopes = storeIds.Select(PermissionScope (x) => new MarketingStoreSelectedScope { Scope = x }).ToList(),
        };

        return permission.ToClaim(_jsonOptions.SerializerSettings);
    }
}
