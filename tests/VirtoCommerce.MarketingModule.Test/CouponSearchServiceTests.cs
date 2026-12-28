using System.Collections.ObjectModel;
using System.Linq;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.MarketingModule.Core.Model.Promotions.Search;
using VirtoCommerce.MarketingModule.Core.Services;
using VirtoCommerce.MarketingModule.Data.Model;
using VirtoCommerce.MarketingModule.Data.Repositories;
using VirtoCommerce.MarketingModule.Data.Search;
using VirtoCommerce.Platform.Core.Caching;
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
