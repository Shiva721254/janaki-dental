using Janaki.Infrastructure.Persistence;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class StratoDeploymentSqlParityTests
{
    [Fact]
    public void ClinicalAndBillingSqlMatchesCSharpMigrationVerbatim()
    {
        var fileSql = ReadSqlBody("deploy/postgres/04-clinical-and-billing.sql");
        var codeSql = NormalizeLineEndings(ClinicalBillingSchemaMigration.Sql);

        Assert.Equal(codeSql, fileSql);
    }

    [Fact]
    public void PublicRequestInboxSqlMatchesCSharpMigrationVerbatim()
    {
        var fileSql = ReadSqlBody("deploy/postgres/05-public-request-inbox.sql");
        var codeSql = NormalizeLineEndings(PublicRequestInboxSchemaMigration.Sql);

        Assert.Equal(codeSql, fileSql);
    }

    [Fact]
    public void RecallRemindersSqlMatchesCSharpMigrationVerbatim()
    {
        var fileSql = ReadSqlBody("deploy/postgres/06-recall-reminders.sql");
        var codeSql = NormalizeLineEndings(RecallReminderSchemaMigration.Sql);

        Assert.Equal(codeSql, fileSql);
    }

    [Fact]
    public void StratoComposeMountsClinicalBillingAndPublicRequestInboxSql()
    {
        var composePath = Path.Combine(FindRepoRoot(), "deploy/strato-vps/docker-compose.strato.yml");
        var content = File.ReadAllText(composePath);

        Assert.Contains("../postgres/04-clinical-and-billing.sql:/docker-entrypoint-initdb.d/06-p04-p05-clinical-and-billing.sql:ro", content, StringComparison.Ordinal);
        Assert.Contains("../postgres/05-public-request-inbox.sql:/docker-entrypoint-initdb.d/07-public-request-inbox.sql:ro", content, StringComparison.Ordinal);
        Assert.Contains("../postgres/06-recall-reminders.sql:/docker-entrypoint-initdb.d/08-recall-reminders.sql:ro", content, StringComparison.Ordinal);
    }

    private static string ReadSqlBody(string relativePath)
    {
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        var normalized = NormalizeLineEndings(File.ReadAllText(fullPath));
        var lines = normalized.Split('\n')
            .SkipWhile(line => line.StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(line));

        return string.Join('\n', lines).Trim();
    }

    private static string NormalizeLineEndings(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "deploy/strato-vps/docker-compose.strato.yml")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Repository root not found from test base directory.");
    }
}
