using System.Text.Json;
using Hangfire.SqlServer;
using Hangfire;
using Hangfire.States;
using LocalLeadAi.Domain.Entities;
using Microsoft.Data.SqlClient;

var apply = args.Contains("--apply");
var targetString = Environment.GetEnvironmentVariable("REPAIR_CONNECTION_STRING") ??
    "Server=(localdb)\\MSSQLLocalDB;Database=localleadai_db;Integrated Security=True;TrustServerCertificate=True";
var targetBuilder = new SqlConnectionStringBuilder(targetString);
if (!targetBuilder.DataSource.StartsWith("(localdb)\\", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("This repair tool is restricted to SQL Server LocalDB.");
if (args.Contains("--retry-demo-jobs"))
{
    var storage = new SqlServerStorage(targetString, new SqlServerStorageOptions { PrepareSchemaIfNecessary = false });
    var monitoring = storage.GetMonitoringApi();
    var jobs = monitoring.ScheduledJobs(0, 100).Select(j => (Id: j.Key, Job: j.Value.Job, State: "Scheduled"))
        .Concat(monitoring.FailedJobs(0, 100).Select(j => (Id: j.Key, Job: j.Value.Job, State: "Failed")));
    var client = new BackgroundJobClient(storage);
    await using var connection = new SqlConnection(targetString);
    await connection.OpenAsync();
    var retried = 0;
    foreach (var entry in jobs)
    {
        if (entry.Job?.Method.Name != "AnalyzeWebsiteAsync" || entry.Job.Args.Count != 1 ||
            !Guid.TryParse(entry.Job.Args[0]?.ToString(), out var id)) continue;
        using var command = new SqlCommand("SELECT GooglePlaceId, Website FROM Businesses WHERE Id=@id", connection);
        command.Parameters.AddWithValue("@id", id);
        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) continue;
        var business = new Business { Id = id, GooglePlaceId = reader.IsDBNull(0) ? null : reader.GetString(0), Website = reader.IsDBNull(1) ? null : reader.GetString(1) };
        if (business.IsDemo && client.ChangeState(entry.Id, new EnqueuedState(), entry.State))
        {
            retried++;
            Console.WriteLine($"Requeued demo audit {entry.Id} so the updated worker can skip it successfully.");
        }
    }
    Console.WriteLine($"Requeued {retried} demo audits. No jobs were deleted.");
    return;
}
var referenceName = "AIOFinder_HangfireReference_" + Guid.NewGuid().ToString("N");
var masterBuilder = new SqlConnectionStringBuilder(targetString) { InitialCatalog = "master" };
var referenceBuilder = new SqlConnectionStringBuilder(targetString) { InitialCatalog = referenceName };
await using var master = new SqlConnection(masterBuilder.ConnectionString);
await master.OpenAsync();
await Execute(master, $"CREATE DATABASE [{referenceName}]");
try
{
    // Generate the reference with the exact Hangfire package used by the application.
    var referenceStorage = new SqlServerStorage(referenceBuilder.ConnectionString, new SqlServerStorageOptions
    { SchemaName = "HangFire", EnableHeavyMigrations = true });
    await using var reference = new SqlConnection(referenceBuilder.ConnectionString);
    await reference.OpenAsync();
    var version = Convert.ToInt32(await Scalar(reference, "SELECT [Version] FROM [HangFire].[Schema]"));
    var expected = await Catalog(reference);
    await using var target = new SqlConnection(targetString);
    await target.OpenAsync();
    using var transaction = target.BeginTransaction(System.Data.IsolationLevel.Serializable);
    var versions = Convert.ToInt32(await Scalar(target, "SELECT COUNT(*) FROM [HangFire].[Schema] WITH (UPDLOCK, HOLDLOCK)", transaction));
    if (versions != 0)
    {
        Console.WriteLine("Hangfire already has version metadata; no changes made.");
        transaction.Rollback();
        return;
    }
    var actual = await Catalog(target, transaction);
    if (!actual.SequenceEqual(expected))
    {
        var differences = actual.Except(expected).Select(x => "Existing only: " + x)
            .Concat(expected.Except(actual).Select(x => "Reference only: " + x));
        foreach (var difference in differences) Console.WriteLine(difference);
        throw new InvalidOperationException("Schema does not exactly match the trusted reference. No metadata was changed.");
    }
    var jobs = Convert.ToInt64(await Scalar(target, "SELECT COUNT_BIG(*) FROM [HangFire].[Job]", transaction));
    Console.WriteLine($"Existing schema exactly matches Hangfire version {version}. Existing jobs: {jobs}.");
    if (!apply)
    {
        Console.WriteLine("Check only. Use --apply to restore the missing version row.");
        transaction.Rollback();
        return;
    }
    var backupDirectory = Path.GetFullPath(Path.Combine(".local-agent", "repairs"));
    Directory.CreateDirectory(backupDirectory);
    var backup = Path.Combine(backupDirectory, $"hangfire-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
    await File.WriteAllTextAsync(backup, JsonSerializer.Serialize(new
    { database = targetBuilder.InitialCatalog, previousVersions = Array.Empty<int>(), restoredVersion = version, existingJobs = jobs, catalog = actual }, new JsonSerializerOptions { WriteIndented = true }));
    using var insert = new SqlCommand("INSERT INTO [HangFire].[Schema] ([Version]) VALUES (@version)", target, transaction);
    insert.Parameters.AddWithValue("@version", version);
    await insert.ExecuteNonQueryAsync();
    transaction.Commit();
    Console.WriteLine($"Restored one version row. No jobs or application data were changed. Repair record: {backup}");
}
finally
{
    SqlConnection.ClearAllPools();
    // The identifier is generated above; only the tool's reference database is removed.
    await Execute(master, $"ALTER DATABASE [{referenceName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{referenceName}]");
}

static async Task<object?> Scalar(SqlConnection connection, string sql, SqlTransaction? transaction = null)
{
    using var command = new SqlCommand(sql, connection, transaction);
    return await command.ExecuteScalarAsync();
}
static async Task Execute(SqlConnection connection, string sql)
{
    using var command = new SqlCommand(sql, connection) { CommandTimeout = 60 };
    await command.ExecuteNonQueryAsync();
}
static async Task<string[]> Catalog(SqlConnection connection, SqlTransaction? transaction = null)
{
    const string query = """
        SELECT CONCAT('TABLE|',t.name) AS Item FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id WHERE s.name='HangFire'
        UNION ALL
        SELECT CONCAT('COLUMN|',t.name,'|',c.name,'|',ty.name,'|',c.max_length,'|',c.precision,'|',c.scale,'|',c.is_nullable,'|',c.is_identity,'|',c.is_computed)
        FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.columns c ON c.object_id=t.object_id JOIN sys.types ty ON ty.user_type_id=c.user_type_id WHERE s.name='HangFire'
        UNION ALL
        SELECT CONCAT('INDEX|',t.name,'|',i.name,'|',i.type,'|',i.is_unique,'|',i.is_primary_key,'|',i.is_unique_constraint,'|',COALESCE(i.filter_definition,''),'|',c.name,'|',ic.key_ordinal,'|',ic.is_included_column,'|',ic.is_descending_key)
        FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.indexes i ON i.object_id=t.object_id JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE s.name='HangFire'
        UNION ALL
        SELECT CONCAT('DEFAULT|',t.name,'|',c.name,'|',d.definition)
        FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.columns c ON c.object_id=t.object_id JOIN sys.default_constraints d ON d.object_id=c.default_object_id WHERE s.name='HangFire'
        UNION ALL
        SELECT CONCAT('FK|',t.name,'|',c.name,'|',rt.name,'|',rc.name,'|',f.delete_referential_action,'|',f.update_referential_action,'|',f.is_disabled,'|',f.is_not_trusted)
        FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.foreign_keys f ON f.parent_object_id=t.object_id JOIN sys.foreign_key_columns fc ON fc.constraint_object_id=f.object_id JOIN sys.columns c ON c.object_id=t.object_id AND c.column_id=fc.parent_column_id JOIN sys.tables rt ON rt.object_id=fc.referenced_object_id JOIN sys.columns rc ON rc.object_id=rt.object_id AND rc.column_id=fc.referenced_column_id WHERE s.name='HangFire'
        UNION ALL
        SELECT CONCAT('CHECK|',t.name,'|',c.definition,'|',c.is_disabled,'|',c.is_not_trusted)
        FROM sys.tables t JOIN sys.schemas s ON t.schema_id=s.schema_id JOIN sys.check_constraints c ON c.parent_object_id=t.object_id WHERE s.name='HangFire'
        """;
    using var command = new SqlCommand(query, connection, transaction);
    using var reader = await command.ExecuteReaderAsync();
    var items = new List<string>();
    while (await reader.ReadAsync()) items.Add(reader.GetString(0));
    return items.Order(StringComparer.Ordinal).ToArray();
}
