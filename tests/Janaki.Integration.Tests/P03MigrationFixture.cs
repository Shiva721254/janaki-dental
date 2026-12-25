using Janaki.Infrastructure.Persistence;

namespace Janaki.Integration.Tests;

internal static class P03MigrationFixture
{
    internal static async Task ApplyAsync(ClinicDatabaseMigrator migrator)
    {
        var root = LocateRepoRoot();
        await ApplyModuleAsync(migrator, root, "Patients", "0003_patients.sql");
        await ApplyModuleAsync(migrator, root, "Catalogue", "0003_catalogue.sql");
        await ApplyModuleAsync(migrator, root, "Appointments", "0003_appointments.sql");
        await ApplyModuleAsync(migrator, root, "Access", "0003_sync_operation_log.sql");
        await ApplyModuleAsync(migrator, root, "Access", "0004_offline_recovery_challenge.sql");
        await ApplyModuleAsync(migrator, root, "Access", "0005_offline_recovery_enrollment_intent.sql");
        await ApplyModuleAsync(migrator, root, "Access", "0006_offline_recovery_step_up.sql");
        await ApplyModuleAsync(migrator, root, "Access", "0007_offline_recovery_candidate_reservation.sql");
    }

    private static async Task ApplyModuleAsync(ClinicDatabaseMigrator migrator, string root, string module, string file)
    {
        var path = Path.Combine(root, "src", $"Janaki.Modules.{module}", "Migrations", file);
        var sql = await File.ReadAllTextAsync(path);
        await migrator.ApplySqlAsync(sql, CancellationToken.None);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "JanakiDental.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
