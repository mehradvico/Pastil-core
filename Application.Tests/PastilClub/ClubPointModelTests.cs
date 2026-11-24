using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Persistence.Context;
using Xunit;

namespace Application.Tests.PastilClub
{
    public class ClubPointModelTests
    {
        [Fact]
        public void PointTransaction_IdempotencyKey_HasUniqueIndex()
        {
            using var context = CreateContext();
            var entity = context.Model.FindEntityType(typeof(ClubPointTransaction));
            var index = entity!.GetIndexes().Single(item =>
                item.Properties.Count == 1 &&
                item.Properties[0].Name == nameof(ClubPointTransaction.IdempotencyKey));

            Assert.True(index.IsUnique);
        }

        [Fact]
        public void PointAccount_UserId_HasUniqueIndex()
        {
            using var context = CreateContext();
            var entity = context.Model.FindEntityType(typeof(ClubPointAccount));
            var index = entity!.GetIndexes().Single(item =>
                item.Properties.Count == 1 &&
                item.Properties[0].Name == nameof(ClubPointAccount.UserId));

            Assert.True(index.IsUnique);
        }

        [Fact]
        public void PointTransaction_RuleLimitLookup_HasCompositeIndex()
        {
            using var context = CreateContext();
            var entity = context.Model.FindEntityType(typeof(ClubPointTransaction));
            var index = entity!.GetIndexes().Single(item =>
                item.Properties.Select(property => property.Name).SequenceEqual(new[]
                {
                    nameof(ClubPointTransaction.UserId),
                    nameof(ClubPointTransaction.PointRuleId),
                    nameof(ClubPointTransaction.CreateDate)
                }));

            Assert.False(index.IsUnique);
        }

        [Fact]
        public void RewardOffer_UserAndTemplate_HasUniqueIndex()
        {
            using var context = CreateContext();
            var entity = context.Model.FindEntityType(typeof(ClubRewardOffer));
            var index = entity!.GetIndexes().Single(item =>
                item.Properties.Select(property => property.Name).SequenceEqual(new[]
                {
                    nameof(ClubRewardOffer.UserId),
                    nameof(ClubRewardOffer.RewardTemplateId)
                }));

            Assert.True(index.IsUnique);
        }

        [Fact]
        public void RewardRedemption_OfferAndIdempotency_AreUnique()
        {
            using var context = CreateContext();
            var entity = context.Model.FindEntityType(typeof(ClubRewardRedemption));

            Assert.True(entity!.GetIndexes().Single(item =>
                item.Properties.Count == 1 &&
                item.Properties[0].Name == nameof(ClubRewardRedemption.RewardOfferId)).IsUnique);
            Assert.True(entity.GetIndexes().Single(item =>
                item.Properties.Count == 1 &&
                item.Properties[0].Name == nameof(ClubRewardRedemption.IdempotencyKey)).IsUnique);
        }

        private static DataBaseContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<DataBaseContext>()
                .UseSqlServer(
                    "Server=(localdb)\\mssqllocaldb;Database=PastilClubModelTest;Trusted_Connection=True;",
                    sql => sql.UseNetTopologySuite())
                .Options;
            return new DataBaseContext(options);
        }

        [Theory]
        [InlineData(typeof(ClubLoyaltySettings))]
        [InlineData(typeof(ClubOrderPointSnapshot))]
        public void LoyaltyMigrationSnapshot_ContainsAllRuntimeProperties(Type type)
        {
            using var context = CreateContext();
            var current = context.Model.FindEntityType(type)!;
            var snapshot = context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrationsAssembly>()
                .ModelSnapshot!.Model.FindEntityType(type.FullName!)!;
            Assert.Equal(current.GetProperties().Select(p => p.Name).OrderBy(p => p), snapshot.GetProperties().Select(p => p.Name).OrderBy(p => p));
            foreach (var property in current.GetProperties())
            {
                var old = snapshot.FindProperty(property.Name)!;
                Assert.Equal(property.IsNullable, old.IsNullable);
                Assert.Equal(property.GetColumnType(), old.GetColumnType());
                Assert.Equal(property.GetMaxLength(), old.GetMaxLength());
                Assert.Equal(property.IsConcurrencyToken, old.IsConcurrencyToken);
            }
        }
    }
}
