using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Fees;

namespace PayLink.Api.Data;

public static class DbSeeder
{
    // Fixed ids, so the .http file, the demo and the tests always use the same values.
    public static readonly Guid ElectroCoId = new("b1000000-0000-0000-0000-000000000001");
    public static readonly Guid AquaCoId = new("b1000000-0000-0000-0000-000000000002");
    public static readonly Guid TopUpNetId = new("b1000000-0000-0000-0000-000000000003");
    public static readonly Guid NetCoId = new("b1000000-0000-0000-0000-000000000004");

    public static readonly Guid ElectricityServiceId = new("5e000000-0000-0000-0000-000000000001");
    public static readonly Guid WaterServiceId = new("5e000000-0000-0000-0000-000000000002");
    public static readonly Guid MobileServiceId = new("5e000000-0000-0000-0000-000000000003");
    public static readonly Guid InternetServiceId = new("5e000000-0000-0000-0000-000000000004");

    public static readonly Guid DemoCustomerId = new("c0000000-0000-0000-0000-000000000001");
    public static readonly Guid DemoAgentId = new("c0000000-0000-0000-0000-000000000002");
    public static readonly Guid DemoAdminId = new("c0000000-0000-0000-0000-000000000003");
    public static readonly Guid DemoSupportId = new("c0000000-0000-0000-0000-000000000004");

    // Reference data is always seeded. Demo users only when asked (Seed:DemoData = true).
    public static async Task SeedAsync(AppDbContext db, bool demoData)
    {
        await SeedBillersAsync(db);
        await SeedSettingsAsync(db);
        if (demoData) await SeedDemoUsersAsync(db);
        await db.SaveChangesAsync();
    }

    private static async Task SeedBillersAsync(AppDbContext db)
    {
        await AddBillerAsync(db, ElectroCoId, "ELECTROCO", "ElectroCo",
            BillerCategory.Electricity, IntegrationType.RestJson, "http://electroco:8080", true,
            ElectricityServiceId, "Electricity bill", ("meter_number", InputFieldType.Number),
            new FeeRule { FeeType = FeeType.Fixed, FixedAmount = 2.50m }, null);

        await AddBillerAsync(db, AquaCoId, "AQUACO", "AquaCo",
            BillerCategory.Water, IntegrationType.SoapXml, "http://aquaco:8080", true,
            WaterServiceId, "Water bill", ("account_number", InputFieldType.String),
            new FeeRule { FeeType = FeeType.Fixed, FixedAmount = 2.50m }, null);

        await AddBillerAsync(db, TopUpNetId, "TOPUPNET", "TopUpNet",
            BillerCategory.Mobile, IntegrationType.AsyncRest, "http://topupnet:8080", true,
            MobileServiceId, "Mobile top-up", ("phone_number", InputFieldType.Phone),
            new FeeRule { FeeType = FeeType.Percentage, Percentage = 0.015m, MinFee = 1.00m }, null);

        // NetCo is optional and has no adapter yet, so it is inactive: customers do not see it.
        // Switch IsActive on when the adapter exists.
        await AddBillerAsync(db, NetCoId, "NETCO", "NetCo",
            BillerCategory.Internet, IntegrationType.BatchCsv, null, false,
            InternetServiceId, "Internet bill", ("account_number", InputFieldType.String),
            new FeeRule { FeeType = FeeType.Tiered },
            new (decimal? UpTo, decimal Fee)[] { (200m, 2.00m), (null, 4.00m) });
    }

    private static async Task AddBillerAsync(AppDbContext db, Guid billerId, string code, string name,
        BillerCategory category, IntegrationType integration, string? baseUrl, bool active,
        Guid serviceId, string serviceName, (string Name, InputFieldType Type) field,
        FeeRule rule, (decimal? UpTo, decimal Fee)[]? tiers)
    {
        if (!await db.Billers.AnyAsync(b => b.Id == billerId))
            db.Billers.Add(new Biller
            {
                Id = billerId,
                Code = code,
                Name = name,
                Category = category,
                IntegrationType = integration,
                BaseUrl = baseUrl,
                TimeoutSeconds = 10,
                IsActive = active
            });

        if (!await db.BillerServices.AnyAsync(s => s.Id == serviceId))
            db.BillerServices.Add(new BillerService
            {
                Id = serviceId,
                BillerId = billerId,
                Name = serviceName,
                MinAmount = 5m,
                MaxAmount = 10000m
            });

        if (!await db.ServiceInputFields.AnyAsync(f => f.ServiceId == serviceId && f.Name == field.Name))
            db.ServiceInputFields.Add(new ServiceInputField
            {
                Id = Guid.NewGuid(),
                ServiceId = serviceId,
                Name = field.Name,
                FieldType = field.Type,
                IsRequired = true,
                DisplayOrder = 1
            });

        if (!await db.FeeRules.AnyAsync(r => r.BillerId == billerId))
        {
            rule.Id = Guid.NewGuid();
            rule.BillerId = billerId;
            db.FeeRules.Add(rule);
            foreach (var tier in tiers ?? Array.Empty<(decimal? UpTo, decimal Fee)>())
                db.FeeTiers.Add(new FeeTier
                {
                    Id = Guid.NewGuid(),
                    FeeRuleId = rule.Id,
                    UpToAmount = tier.UpTo,
                    FeeAmount = tier.Fee
                });
        }
    }

    private static async Task SeedSettingsAsync(AppDbContext db)
    {
        var settings = new (string Key, string Value, SettingValueType Type, string Description)[]
        {
            ("daily_limit_BASIC", "5000.00", SettingValueType.Decimal, "Daily payment limit, BASIC accounts (EGP)"),
            ("daily_limit_VERIFIED", "30000.00", SettingValueType.Decimal, "Daily payment limit, VERIFIED accounts (EGP)"),
            ("daily_topup_limit", "30000.00", SettingValueType.Decimal, "Daily top-up limit (EGP)"),
            ("min_payment", "5.00", SettingValueType.Decimal, "Minimum single payment (EGP)"),
            ("max_payment", "10000.00", SettingValueType.Decimal, "Maximum single payment (EGP)"),
            ("min_topup", "10.00", SettingValueType.Decimal, "Minimum top-up (EGP)"),
            ("velocity_max", "5", SettingValueType.Int, "More than this many payments in the window blocks the account"),
            ("velocity_window_sec", "60", SettingValueType.Int, "Velocity window in seconds"),
            ("block_minutes", "10", SettingValueType.Int, "How long the velocity block lasts, in minutes"),
            ("notification_retries", "3", SettingValueType.Int, "Retries after the first send of a notification")
        };

        foreach (var s in settings)
            if (!await db.SystemSettings.AnyAsync(x => x.SettingKey == s.Key))   // never overwrite an admin's value
                db.SystemSettings.Add(new SystemSetting
                {
                    SettingKey = s.Key,
                    SettingValue = s.Value,
                    ValueType = s.Type,
                    Description = s.Description
                });
    }

    private static async Task SeedDemoUsersAsync(AppDbContext db)
    {
        await AddUserAsync(db, DemoCustomerId, "Demo Customer", "01000000001", UserRole.Customer, WalletType.Customer);
        await AddUserAsync(db, DemoAgentId, "Demo Agent", "01000000002", UserRole.Agent, WalletType.Agent);
        await AddUserAsync(db, DemoAdminId, "Demo Admin", "01000000003", UserRole.Admin, null);
        await AddUserAsync(db, DemoSupportId, "Demo Support", "01000000004", UserRole.Support, null);
    }

    private static async Task AddUserAsync(AppDbContext db, Guid id, string name, string phone,
        UserRole role, WalletType? walletType)
    {
        if (!await db.Users.AnyAsync(u => u.Id == id))
            db.Users.Add(new User
            {
                Id = id,
                Name = name,
                Phone = phone,
                PasswordHash = "demo-only-not-a-real-hash",   // there is no login in this project
                Role = role,
                VerificationLevel = VerificationLevel.Basic,
                Status = AccountStatus.Active
            });

        if (walletType is not null && !await db.Wallets.AnyAsync(w => w.UserId == id && w.WalletType == walletType))
            db.Wallets.Add(new Wallet { Id = Guid.NewGuid(), UserId = id, WalletType = walletType.Value, Currency = "EGP" });
    }
}