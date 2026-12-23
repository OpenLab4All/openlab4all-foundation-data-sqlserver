using System.Data;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Commands;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  [SqlServerFact]
  public async Task Connection_BusyPoolSurfacesOpenFailuresAndRecoversAfterRelease()
  {
    var settings = _database.CreateSettings();
    settings.MaxPoolSize = 1;
    settings.ConnectTimeoutSeconds = 2;
    var access = new SqlDataAccess(settings);
    await using var reserved = SqlDataAccessTests.CreateClosedConnection(access);
    try
    {
      await reserved.OpenAsync();
      var connecting = access.TestConnectionAsync();
      var starting = access.BeginTransactionAsync();
      var executing = access.ExecuteScalarAsync<int>(DataCommand.Text("SELECT 1"));
      var direct = access.TestConnection();
      var begin = await starting;
      await using var unexpected = begin.Data;
      var connect = await connecting;
      var execute = await executing;
      Failure<InvalidOperationException>(direct);
      Failure<InvalidOperationException>(connect);
      Failure<InvalidOperationException>(begin);
      Failure<InvalidOperationException>(execute);
      var sync = access.BeginTransaction();
      using var unexpectedSync = sync.Data;
      Failure<InvalidOperationException>(sync);

      await reserved.CloseAsync();
      CheckSuccess(await access.TestConnectionAsync());
      await using var tx = Success(await access.BeginTransactionAsync());
      CheckSuccess(await tx.RollbackAsync());
    }
    finally
    {
      SqlConnection.ClearPool(reserved.Native);
    }
  }

  [SqlServerFact]
  public async Task Connection_CancelWhileWaitingForTheOnlyConnection()
  {
    var settings = _database.CreateSettings();
    settings.MaxPoolSize = 1;
    var access = new SqlDataAccess(settings);
    await using var reserved = SqlDataAccessTests.CreateClosedConnection(access);
    try
    {
      await reserved.OpenAsync();
      using var source = new CancellationTokenSource();
      var pending = new Task[]
      {
        access.TestConnectionAsync(source.Token),
        access.BeginTransactionAsync(source.Token),
        access.BeginTransactionAsync(IsolationLevel.Serializable, source.Token),
        access.ExecuteScalarAsync<int>(DataCommand.Text("SELECT 1"), source.Token)
      };
      source.Cancel();
      foreach (var task in pending)
      {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
      }

      await reserved.CloseAsync();
      CheckSuccess(access.TestConnection());
    }
    finally
    {
      SqlConnection.ClearPool(reserved.Native);
    }
  }

  [SqlServerFact]
  public async Task Timeout_CommandOverridesConnectionDefaultWithoutChangingIt()
  {
    var settings = _database.CreateSettings();
    settings.Pooling = false;
    settings.CommandTimeoutSeconds = 1;
    var access = new SqlDataAccess(settings);
    const string sql = "WAITFOR DELAY '00:00:02'; SELECT 42;";
    Assert.Equal(42, Success(await access.ExecuteScalarAsync<int>(DataCommand.Text(sql, commandTimeoutSeconds: 5))));
    var timeout = await access.ExecuteScalarAsync<int>(DataCommand.Text(sql));
    Assert.Equal(-2, Failure<SqlException>(timeout).Number);
    CheckSuccess(await access.TestConnectionAsync());
  }
}
