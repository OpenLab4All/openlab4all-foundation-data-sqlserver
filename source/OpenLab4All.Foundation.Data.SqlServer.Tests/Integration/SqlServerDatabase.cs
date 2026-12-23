using System.Data;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed class SqlServerFactAttribute : FactAttribute
{
  public SqlServerFactAttribute() => Skip = SqlServerDatabase.SkipReason;
}

public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
  public SqlServerTheoryAttribute() => Skip = SqlServerDatabase.SkipReason;
}

public sealed class SqlServerDatabase : IAsyncLifetime
{
  private const string FileVariable = "OL4A_SQLSERVER_TEST_FILE";
  private string _connection = string.Empty;
  private int[]? _ownedObjects;

  // Read the local file from the test project without copying secrets into build output.
  private static string LocalFile([CallerFilePath] string source = "")
    => Path.Combine(Path.GetDirectoryName(source)!, "..", "SqlServer.local.config");

  internal static string? SkipReason => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(FileVariable))
    && !File.Exists(LocalFile())
      ? $"Create SqlServer.local.config or set {FileVariable} to run SQL Server integration tests."
      : null;

  internal string Name { get; private set; } = string.Empty;
  internal bool HasSnapshot { get; private set; }
  internal SqlDataAccess Access { get; private set; } = null!;

  public async Task InitializeAsync()
  {
    if (SkipReason != null)
      return;

    try
    {
      var path = Environment.GetEnvironmentVariable(FileVariable);
      var external = !string.IsNullOrWhiteSpace(path);
      var text = (await File.ReadAllTextAsync(external ? path! : LocalFile())).Trim();
      var raw = text.StartsWith('<') ? (string?)XElement.Parse(text).Attribute("connectionString") : text;
      var options = new SqlConnectionStringBuilder(raw);
      if (external)
      {
        var database = Environment.GetEnvironmentVariable("OL4A_SQLSERVER_TEST_DATABASE");
        if (!string.IsNullOrWhiteSpace(database))
          options.InitialCatalog = database;
      }

      Name = options.InitialCatalog;
      if (string.IsNullOrWhiteSpace(options.DataSource) || string.IsNullOrWhiteSpace(Name) ||
          options.AttachDBFilename.Length != 0)
        throw new InvalidOperationException("Specify a server and an existing, empty test database.");

      options.ApplicationName = $"OpenLab4All_DataTests_{Guid.NewGuid():N}";
      options.Pooling = true;
      options.MinPoolSize = 0;
      options.MaxPoolSize = 4;
      options.ConnectRetryCount = 0;
      options.ConnectTimeout = 20;
      options.CommandTimeout = 30;
      options.MultipleActiveResultSets = false;
      if (options.Encrypt == SqlConnectionEncryptOption.Optional)
        options.Encrypt = SqlConnectionEncryptOption.Mandatory;
      if (bool.TryParse(Environment.GetEnvironmentVariable("OL4A_SQLSERVER_TEST_TRUST_CERTIFICATE"), out var trust))
        options.TrustServerCertificate = trust;

      _connection = options.ConnectionString;
      Access = new SqlDataAccess(CreateSettings());
      await RunScriptAsync(setup: true);
    }
    catch (Exception ex)
    {
      await DisposeAsync();
      throw new InvalidOperationException($"SQL fixture setup failed. Check the test configuration and use an empty user database. {Describe(ex)}");
    }
  }

  internal static string Describe(Exception? error) => error is SqlException sql
    ? $"SQL error {sql.Number}, state {sql.State}, class {sql.Class}, line {sql.LineNumber}."
    : error?.GetType().Name ?? "No exception supplied.";

  internal SqlDataAccess CreateAccess() => new(_connection);
  internal SqlServerConnectionString CreateSettings() => SqlServerConnectionString.Parse(_connection);

  internal async Task<object?> ObserveAsync(string sql, int id)
  {
    var options = new SqlConnectionStringBuilder(_connection) { Pooling = false };
    await using var connection = new SqlConnection(options.ConnectionString);
    await connection.OpenAsync();
    await using var command = new SqlCommand(sql, connection);
    command.Parameters.Add("@id", SqlDbType.Int).Value = id;
    return await command.ExecuteScalarAsync();
  }

  private async Task RunScriptAsync(bool setup)
  {
    var options = new SqlConnectionStringBuilder(_connection) { Pooling = false };
    await using var connection = new SqlConnection(options.ConnectionString);
    await connection.OpenAsync();
    if (!string.Equals(connection.Database, Name, StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("Unexpected database.");

    await using var transaction = connection.BeginTransaction();
    if (setup)
    {
      await using var check = new SqlCommand("""
        SELECT snapshot_isolation_state FROM sys.databases
        WHERE database_id = DB_ID() AND database_id > 4
          AND SCHEMA_ID('ol4a_tests') IS NULL
          AND NOT EXISTS (SELECT 1 FROM sys.objects WHERE is_ms_shipped = 0)
        """, connection, transaction);
      if (await check.ExecuteScalarAsync() is not byte snapshot)
        throw new InvalidOperationException("The database must be empty and reserved for testing.");
      HasSnapshot = snapshot == 1;
    }
    else
    {
      var current = await GetObjectIdsAsync(connection, transaction);
      if (_ownedObjects == null || !_ownedObjects.SequenceEqual(current))
        throw new InvalidOperationException("The test objects have changed.");
    }

    var script = setup ? "Setup.sql" : "Cleanup.sql";
    using var stream = typeof(SqlServerDatabase).Assembly.GetManifestResourceStream(script)
      ?? throw new InvalidOperationException($"Missing {script}.");
    using var reader = new StreamReader(stream);
    var sql = (await reader.ReadToEndAsync()).ReplaceLineEndings("\n");
    foreach (var batch in sql.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries))
    {
      await using var command = new SqlCommand(batch, connection, transaction);
      await command.ExecuteNonQueryAsync();
    }

    var owned = setup ? await GetObjectIdsAsync(connection, transaction) : null;
    await transaction.CommitAsync();
    _ownedObjects = owned;
  }

  private static async Task<int[]> GetObjectIdsAsync(SqlConnection connection, SqlTransaction transaction)
  {
    await using var query = new SqlCommand("""
      SELECT CONVERT(int, DB_ID()), SCHEMA_ID('ol4a_tests'),
             OBJECT_ID('ol4a_tests.Stock', 'U'), OBJECT_ID('ol4a_tests.Writes', 'U'),
             OBJECT_ID('ol4a_tests.ReadStock', 'P'), OBJECT_ID('ol4a_tests.RecordWrite', 'P'),
             OBJECT_ID('ol4a_tests.ReadQuantity', 'P')
      """, connection, transaction);
    await using var row = await query.ExecuteReaderAsync();
    await row.ReadAsync();
    return Enumerable.Range(0, row.FieldCount).Select(row.GetInt32).ToArray();
  }

  public async Task DisposeAsync()
  {
    if (_ownedObjects == null)
      return;

    try
    {
      using var pool = new SqlConnection(_connection);
      SqlConnection.ClearPool(pool);
      await RunScriptAsync(setup: false);
    }
    catch (Exception ex)
    {
      throw new InvalidOperationException($"SQL fixture cleanup failed. Check the ol4a_tests schema. {Describe(ex)}");
    }
  }
}
