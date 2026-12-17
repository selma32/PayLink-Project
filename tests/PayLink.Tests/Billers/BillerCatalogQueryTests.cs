    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Options;
    using PayLink.Api.Accounts;
    using PayLink.Api.Billers;
    using PayLink.Api.Data;
    using Testcontainers.PostgreSql;
    using Xunit;

    namespace PayLink.Tests.Billers;

    public class BillerCatalogQueryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
        private AppDbContext _db = null!;
        private BillerCatalogService _service = null!;
        private BillerCatalogQueryService _query = null!;
        private Guid _admin;

        public async Task InitializeAsync()
        {
            await _pg.StartAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_pg.GetConnectionString()).Options;
            _db = new AppDbContext(options);
            await _db.Database.EnsureCreatedAsync();

            var admin = new User
            {
                Id = Guid.NewGuid(),
                Name = "Test Admin",
                Phone = "01000000000",
                PasswordHash = "x",
                Role = UserRole.Admin,
                VerificationLevel = VerificationLevel.Verified,
                Status = AccountStatus.Active,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(admin);
            await _db.SaveChangesAsync();
            _admin = admin.Id;

            _service = new BillerCatalogService(_db, Options.Create(new BillerCatalogOptions()));
            _query = new BillerCatalogQueryService(_db);
        }

        public async Task DisposeAsync()
        {
            await _db.DisposeAsync();
            await _pg.DisposeAsync();
        }

        private static string First<T>() where T : struct, Enum => Enum.GetNames<T>()[0];

        private static CreateBillerRequest Electro() =>
            new("ELECTROCO", "ElectroCo", First<BillerCategory>(), First<IntegrationType>(),
                "http://electroco", 10, "Onboarding");

        private static CreateServiceRequest ServiceReq(decimal min = 5, decimal max = 10000) =>
            new("Electricity bill", min, max,
                [new InputFieldDto("meter_number", First<InputFieldType>(), true, 1)], "Add service");

        [Fact]
        public async Task Catalog_ShowsActiveBillerWithServiceAndFields()
        {
            var b = await _service.CreateBillerAsync(Electro(), _admin);
            await _service.AddServiceAsync(b.Id, ServiceReq(), _admin);

            var catalog = await _query.GetActiveCatalogAsync();

            var biller = Assert.Single(catalog);
            var svc = Assert.Single(biller.Services);
            Assert.Equal("meter_number", Assert.Single(svc.Fields).Name);
            Assert.Equal(5m, svc.MinAmount);
        }

        [Fact]
        public async Task Catalog_HidesDisabledBiller_AndShowsItAgainWhenReEnabled()
        {
            var b = await _service.CreateBillerAsync(Electro(), _admin);
            await _service.AddServiceAsync(b.Id, ServiceReq(), _admin);

            await _service.SetBillerActiveAsync(b.Id, new SetActiveRequest(false, "Outage"), _admin);
            Assert.Empty(await _query.GetActiveCatalogAsync());

            await _service.SetBillerActiveAsync(b.Id, new SetActiveRequest(true, "Back"), _admin);
            Assert.Single(await _query.GetActiveCatalogAsync());
        }

        [Fact]
        public async Task Catalog_HidesDisabledService()
        {
            var b = await _service.CreateBillerAsync(Electro(), _admin);
            var s = await _service.AddServiceAsync(b.Id, ServiceReq(), _admin);
            await _service.SetServiceActiveAsync(s.Id, new SetActiveRequest(false, "Retired"), _admin);

            Assert.Empty(await _query.GetActiveCatalogAsync());
        }

        [Fact]
        public async Task Catalog_ReturnsFieldsInDisplayOrder()
        {
            var b = await _service.CreateBillerAsync(Electro(), _admin);
            var type = First<InputFieldType>();
            await _service.AddServiceAsync(b.Id, new CreateServiceRequest("Bill", 5, 1000,
                [new InputFieldDto("second", type, true, 2), new InputFieldDto("first", type, true, 1)],
                "Add"), _admin);

            var fields = (await _query.GetActiveCatalogAsync())[0].Services[0].Fields;

            Assert.Equal(["first", "second"], fields.Select(f => f.Name));
        }

        [Fact]
        public async Task GetService_Disabled_ThrowsNotFound()
        {
            var b = await _service.CreateBillerAsync(Electro(), _admin);
            var s = await _service.AddServiceAsync(b.Id, ServiceReq(), _admin);
            await _service.SetServiceActiveAsync(s.Id, new SetActiveRequest(false, "Retired"), _admin);

            await Assert.ThrowsAsync<CatalogNotFoundException>(() => _query.GetServiceAsync(s.Id));
        }

    }