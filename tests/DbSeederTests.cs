using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class DbSeederTests : IAsyncLifetime
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")
        ?? "Host=localhost;Port=5432;Database=paylink_test;Username=paylink;Password=paylink_dev";

    private static AppDbContext NewContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task SeedAsync(bool demo)
    {
        await using var db = NewContext();
        await DbSeeder.SeedAsync(db, demo);
    }

    [Fact]
    public async Task Seeding_twice_gives_the_same_data()
    {
        await SeedAsync(true);
        await SeedAsync(true);

        await using var db = NewContext();
        Assert.Equal(4, await db.Billers.CountAsync());
        Assert.Equal(4, await db.BillerServices.CountAsync());
        Assert.Equal(4, await db.ServiceInputFields.CountAsync());
        Assert.Equal(4, await db.FeeRules.CountAsync());
        Assert.Equal(2, await db.FeeTiers.CountAsync());
        Assert.Equal(10, await db.SystemSettings.CountAsync());
        Assert.Equal(4, await db.Users.CountAsync());
        Assert.Equal(2, await db.Wallets.CountAsync());          // customer and agent only
    }

    [Fact]
    public async Task Seeding_never_overwrites_a_value_an_admin_changed()
    {
        await SeedAsync(false);
        await using (var db = NewContext())
            await db.SystemSettings.Where(s => s.SettingKey == "min_payment")
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.SettingValue, "7.00"));

        await SeedAsync(false);

        await using var check = NewContext();
        Assert.Equal("7.00", await check.SystemSettings.Where(s => s.SettingKey == "min_payment")
            .Select(s => s.SettingValue).SingleAsync());
    }

    [Fact]
    public async Task Demo_users_are_only_created_when_asked()
    {
        await SeedAsync(false);

        await using var db = NewContext();
        Assert.Equal(4, await db.Billers.CountAsync());          // the reference data is there
        Assert.Equal(0, await db.Users.CountAsync());            // but no demo people
    }
}