using Avila.Platform.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ApprovalRuleMigrationTests
{
    private readonly ProductionFixture _fixture;

    public ApprovalRuleMigrationTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Legacy_rules_without_currency_are_deactivated_and_never_activated_silently()
    {
        var databaseName = $"approval_migration_{Guid.NewGuid():N}";
        var admin = new NpgsqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            Database = "postgres"
        };

        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand(
                $"CREATE DATABASE \"{databaseName}\"",
                connection);
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var target = new NpgsqlConnectionStringBuilder(_fixture.AdminConnectionString)
            {
                Database = databaseName,
                MaxPoolSize = 2
            };
            var options = new DbContextOptionsBuilder<PlatformDbContext>()
                .UseNpgsql(
                    target.ConnectionString,
                    npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "platform"))
                .Options;
            await using var context = new PlatformDbContext(options);

            var migrations = context.Database.GetMigrations().ToList();
            Assert.True(migrations.Count > 1);
            var previous = migrations[^2];
            var latest = migrations[^1];

            await context.Database.GetService<IMigrator>().MigrateAsync(previous);

            var tenant = Guid.NewGuid();
            var ruleId = Guid.NewGuid();
            var requestId = Guid.NewGuid();
            var entityId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO platform.approval_rules
                     (id, tenant_id, type, threshold_amount, required_role, is_active, created_at)
                 VALUES
                     ({ruleId}, {tenant}, 'sales.quote.discount', 10, 'owner', TRUE, now());

                 INSERT INTO platform.approval_requests
                     (id, tenant_id, type, entity_id, amount, status, requested_by, created_at)
                 VALUES
                     ({requestId}, {tenant}, 'sales.quote.discount', {entityId}, 20, 'pending', {Guid.NewGuid()}, now());
                 """);

            await context.Database.GetService<IMigrator>().MigrateAsync(latest);

            var rule = await context.ApprovalRules
                .AsNoTracking()
                .SingleAsync(x => x.Id == ruleId);
            Assert.Null(rule.Currency);
            Assert.False(rule.IsActive);

            var request = await context.ApprovalRequests
                .AsNoTracking()
                .SingleAsync(x => x.Id == requestId);
            Assert.Null(request.Currency);

            await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE platform.approval_rules
                 SET is_active = TRUE
                 WHERE id = {ruleId}
                 """));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(admin.ConnectionString);
            await connection.OpenAsync();
            await using var drop = new NpgsqlCommand(
                $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)",
                connection);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
