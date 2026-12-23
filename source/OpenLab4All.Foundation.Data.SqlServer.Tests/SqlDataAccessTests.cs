using System.Data;
using System.Data.Common;
using System.Reflection;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Execution;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests;

public class SqlDataAccessTests
{
  internal static SqlExecutionConnection CreateClosedConnection(SqlDataAccess access)
  {
    var factory = typeof(SqlDataAccess).GetMethod("CreateConnection", BindingFlags.NonPublic | BindingFlags.Instance);
    Assert.NotNull(factory);
    var create = factory.CreateDelegate<Func<DbConnection>>(access);
    var adapter = Assert.IsType<SqlExecutionConnection>(create());
    var connection = Assert.IsType<SqlConnection>(adapter.Native);
    Assert.Equal(ConnectionState.Closed, connection.State);
    return adapter;
  }

  [Fact]
  public void Provider_UsesData2AndSqlClient8()
  {
    var access = new SqlDataAccess(new SqlServerConnectionString());
    Assert.IsAssignableFrom<TransactionalDbDataAccess>(access);
    Assert.IsAssignableFrom<IDataAccess>(access);
    Assert.IsAssignableFrom<IDataReaderAccess>(access);
    Assert.IsAssignableFrom<ITransactionalDataAccess>(access);
    Assert.Equal(2, typeof(IDataAccess).Assembly.GetName().Version!.Major);
    Assert.Equal(8, typeof(SqlConnection).Assembly.GetName().Version!.Major);
  }

  [Fact]
  public void Settings_AreCapturedOnceAndEachOperationGetsANewConnection()
  {
    var settings = new SqlServerConnectionString()
      .WithServer("example.invalid")
      .WithDatabase("Inventory")
      .WithIntegratedSecurity();
    var access = new SqlDataAccess(settings);
    settings.WithDatabase("Other");

    using var first = CreateClosedConnection(access);
    using var second = CreateClosedConnection(access);
    Assert.NotSame(first, second);
    Assert.NotSame(first.Native, second.Native);
    Assert.Equal("example.invalid", first.DataSource);
    Assert.Equal("Inventory", first.Database);
    Assert.Equal(first.ConnectionString, second.ConnectionString);
    Assert.True(new SqlConnectionStringBuilder(first.ConnectionString).IntegratedSecurity);

    first.ConnectionString = settings.Build();
    Assert.Equal("Other", first.Native.Database);
    Assert.Equal("Inventory", second.Database);
  }

  [Fact]
  public void RawSettings_PreserveProviderOptionsAndCommandTimeout()
  {
    var settings = new SqlConnectionStringBuilder
    {
      DataSource = "example.invalid",
      InitialCatalog = "Inventory",
      ApplicationName = "UnitTests",
      MultipleActiveResultSets = true,
      ConnectTimeout = 7,
      CommandTimeout = 43
    };
    using var connection = CreateClosedConnection(new SqlDataAccess(settings.ConnectionString));
    using var command = connection.CreateCommand();
    Assert.Equal(7, connection.ConnectionTimeout);
    Assert.Equal(43, command.CommandTimeout);
    Assert.Same(connection.Native, command.Connection);
    Assert.Null(command.Transaction);
    command.Connection = null;
    Assert.Null(command.Connection);
    command.Connection = connection;
    Assert.Same(connection.Native, command.Connection);
    command.DesignTimeVisible = false;
    command.UpdatedRowSource = UpdateRowSource.None;
    Assert.False(command.DesignTimeVisible);
    Assert.Equal(UpdateRowSource.None, command.UpdatedRowSource);
    Assert.True(new SqlConnectionStringBuilder(connection.ConnectionString).MultipleActiveResultSets);
  }

  [Fact]
  public void ProviderDefaultTimeout_IsNotReplacedByALibraryConstant()
  {
    using var connection = CreateClosedConnection(new SqlDataAccess(new SqlServerConnectionString()));
    using var command = connection.CreateCommand();
    Assert.Equal(new SqlConnectionStringBuilder().CommandTimeout, command.CommandTimeout);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("  ")]
  [InlineData("; ;")]
  public void EmptySettings_AreRejected(string? raw)
    => Assert.Throws<ArgumentException>("connectionString", () => new SqlDataAccess(raw!));

  [Fact]
  public void MalformedSettings_AreRejectedBeforeExecution()
  {
    Assert.Throws<ArgumentException>(() => new SqlDataAccess("unsupported-key=invalid"));
    Assert.Throws<ArgumentNullException>("connectionString", () => new SqlDataAccess((IConnectionString)null!));
  }

  [Fact]
  public void ForeignProvider_IsRejectedBeforeReadingItsConnectionString()
  {
    var settings = new TestSettings("Other.Provider");
    Assert.Throws<NotSupportedException>(() => new SqlDataAccess(settings));
    Assert.Equal(0, settings.BuildCalls);
  }

  [Fact]
  public void ProviderName_IsCaseInsensitiveAndSettingsAreBuiltOnce()
  {
    var settings = new TestSettings("microsoft.data.sqlclient");
    var access = new SqlDataAccess(settings);
    using var connection = CreateClosedConnection(access);
    Assert.Equal("example.invalid", connection.DataSource);
    Assert.Equal(1, settings.BuildCalls);
  }

  [Fact]
  public async Task InvalidArguments_AreRejectedByDataBeforeOpeningAConnection()
  {
    IDataReaderAccess access = new SqlDataAccess(new SqlServerConnectionString());
    var query = DataCommand.Text("SELECT 1");
    Assert.Throws<ArgumentNullException>("command", () => access.ExecuteDataSet(null!));
    Assert.Throws<ArgumentNullException>("transform", () => access.ExecuteReader<int>(query, null!));
    Assert.Throws<ArgumentNullException>("transform", () => access.ExecuteDataSet<int>(query, null!));
    await Assert.ThrowsAsync<ArgumentNullException>("command", () => access.ExecuteScalarAsync<int>(null!));
    await Assert.ThrowsAsync<ArgumentNullException>("transform", () => access.ExecuteReaderAsync<int>(query, null!));
  }

  [Fact]
  public async Task PreCanceledOperations_PropagateTheCallerTokenWithoutInvokingCallbacks()
  {
    using var source = new CancellationTokenSource();
    source.Cancel();
    var token = source.Token;
    IDataReaderAccess access = new SqlDataAccess(new SqlServerConnectionString().WithServer("example.invalid"));
    var query = DataCommand.Text("SELECT 1");
    bool called = false;
    Task[] operations =
    {
      access.TestConnectionAsync(token),
      access.ExecuteDataSetAsync(query, token),
      access.ExecuteDataSetAsync(query, _ => { called = true; return 0; }, token),
      access.ExecuteNonQueryAsync(query, token),
      access.ExecuteScalarAsync<int>(query, token),
      access.ExecuteScalarOptionalAsync<int>(query, token),
      access.ExecuteReaderAsync(query, (_, _) => { called = true; return Task.FromResult(0); }, token)
    };

    foreach (var task in operations)
    {
      var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
      Assert.Equal(token, error.CancellationToken);
      Assert.True(task.IsCanceled);
    }
    Assert.False(called);
  }

  private sealed class TestSettings(string provider) : IConnectionString
  {
    public int BuildCalls { get; private set; }
    public string ProviderName => provider;
    public string Build()
    {
      BuildCalls++;
      return new SqlConnectionStringBuilder { DataSource = "example.invalid" }.ConnectionString;
    }

    public string BuildRedacted() => throw new NotSupportedException();
    public IReadOnlyDictionary<string, object?> GetKeyValues() => throw new NotSupportedException();
  }
}
