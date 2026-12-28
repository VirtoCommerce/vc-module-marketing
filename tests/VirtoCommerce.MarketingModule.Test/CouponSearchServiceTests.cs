using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MockQueryable.Moq;
using Moq;
using VirtoCommerce.MarketingModule.Core.Model.Promotions.Search;
using VirtoCommerce.MarketingModule.Core.Promotions;
using VirtoCommerce.MarketingModule.Core.Services;
using VirtoCommerce.MarketingModule.Data.Model;
using VirtoCommerce.MarketingModule.Data.Repositories;
using VirtoCommerce.MarketingModule.Data.Search;
using VirtoCommerce.MarketingModule.Data.Services;
using VirtoCommerce.Platform.Caching;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Domain;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.Platform.Core.GenericCrud;
using Xunit;

namespace VirtoCommerce.MarketingModule.Test;

public class CouponSearchServiceTests
{
    [Fact]
    public void BuildQuery_WithoutStoreIds_ReturnsAllCoupons()
    {
        var codes = Search(new CouponSearchCriteria());

        codes.Should().BeEquivalentTo("STORE-1", "STORE-2", "ANY-STORE");
    }

    [Fact]
    public void BuildQuery_WithStoreIds_ReturnsCouponsOfTheseStoresAndOfPromotionsWithoutStores()
    {
        var codes = Search(new CouponSearchCriteria { StoreIds = ["store-1"] });

        codes.Should().BeEquivalentTo("STORE-1", "ANY-STORE");
    }

    [Fact]
    public async Task SearchAsync_PromotionMovedToAnotherStore_ReturnsActualCoupons()
    {
        // Arrange
        const string promotionId = "promotion";
        var coupon = GetCoupon("STORE-1", "store-1");
        coupon.Promotion.Id = promotionId;

        var repository = new Mock<IMarketingRepository>();
        repository.Setup(x => x.UnitOfWork).Returns(Mock.Of<IUnitOfWork>());
        repository.Setup(x => x.Coupons).Returns(() => new List<CouponEntity> { coupon }.BuildMockDbSet().Object);
        repository.Setup(x => x.GetPromotionsByIdsAsync(It.IsAny<IList<string>>())).ReturnsAsync([coupon.Promotion]);

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var platformMemoryCache = new PlatformMemoryCache(memoryCache, Options.Create(new CachingOptions()), NullLogger<PlatformMemoryCache>.Instance);
        var promotionService = new PromotionService(() => repository.Object, platformMemoryCache, Mock.Of<IEventPublisher>());
        var searchService = new CouponSearchService(() => repository.Object, platformMemoryCache, Mock.Of<ICouponService>(), Options.Create(new CrudOptions()));

        // Fill the cache
        (await CountAsync("store-1")).Should().Be(1);
        (await CountAsync("store-2")).Should().Be(0);

        // Act
        await promotionService.SaveChangesAsync([new DynamicPromotion { Id = promotionId, StoreIds = ["store-2"] }]);

        // Assert
        (await CountAsync("store-1")).Should().Be(0);
        (await CountAsync("store-2")).Should().Be(1);

        async Task<int> CountAsync(string storeId)
        {
            var result = await searchService.SearchAsync(new CouponSearchCriteria { StoreIds = [storeId], Take = 0 });
            return result.TotalCount;
        }
    }

    private static string[] Search(CouponSearchCriteria criteria)
    {
        CouponEntity[] coupons =
        [
            GetCoupon("STORE-1", "store-1"),
            GetCoupon("STORE-2", "store-2"),
            GetCoupon("ANY-STORE"),
        ];

        var repository = new Mock<IMarketingRepository>();
        repository.Setup(x => x.Coupons).Returns(coupons.AsQueryable());

        return new TestCouponSearchService().GetQuery(repository.Object, criteria).Select(x => x.Code).ToArray();
    }

    private static CouponEntity GetCoupon(string code, params string[] storeIds)
    {
        var stores = storeIds.Select(x => new PromotionStoreEntity { StoreId = x });

        return new CouponEntity
        {
            Code = code,
            Promotion = new PromotionEntity { Stores = new ObservableCollection<PromotionStoreEntity>(stores) },
        };
    }

    private sealed class TestCouponSearchService()
        : CouponSearchService(() => null, Mock.Of<IPlatformMemoryCache>(), Mock.Of<ICouponService>(), Options.Create(new CrudOptions()))
    {
        public IQueryable<CouponEntity> GetQuery(IMarketingRepository repository, CouponSearchCriteria criteria)
        {
            return BuildQuery(repository, criteria);
        }
    }
}
