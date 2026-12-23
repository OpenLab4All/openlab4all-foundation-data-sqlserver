using System.Data;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  [SqlServerTheory]
  [InlineData(false, 201)]
  [InlineData(true, 211)]
  public async Task Transaction_UsesOneSessionAndCommitsBothWrites(bool asyncCall, int id)
  {
    ITransactionalDataAccess provider = Db;
    await using var tx = Success(asyncCall ? await provider.BeginTransactionAsync() : provider.BeginTransaction());
    CheckSuccess(tx.TestConnection());
    CheckSuccess(await tx.TestConnectionAsync());
    var session = DataCommand.Text("SELECT CONVERT(int, @@SPID)");
    var sessionId = Success(tx.ExecuteScalar<int>(session));
    Assert.Equal(1, Success(await tx.ExecuteScalarAsync<int>(DataCommand.Text("SELECT @@TRANCOUNT"))));

    Assert.Equal(1, Success(tx.ExecuteNonQuery(Insert(tx, id, "First"))));
    Assert.Equal(1, Success(await tx.ExecuteNonQueryAsync(Insert(tx, id + 1, "Second"))));
    var command = DataCommand.Text("SELECT Note FROM ol4a_tests.Writes WHERE Id IN (@id, @next) ORDER BY Id",
      new[] { tx.CreateParameter("@id", DbType.Int32, id), tx.CreateParameter("@next", DbType.Int32, id + 1) });
    Assert.Equal("First", Success(tx.ExecuteScalarOptional<string>(command)).Value);
    Assert.Equal("First", Success(await tx.ExecuteScalarOptionalAsync<string>(command)).Value);
    using var data = Success(asyncCall ? await tx.ExecuteDataSetAsync(command) : tx.ExecuteDataSet(command));
    Assert.Equal(new[] { "First", "Second" }, data.Tables[0].AsEnumerable().Select(row => row.Field<string>("Note")));

    var readers = Assert.IsAssignableFrom<IDataReaderAccess>(tx);
    var read = asyncCall
      ? await readers.ExecuteReaderAsync(command, async (reader, token) =>
        {
          await reader.ReadAsync(token);
          return reader.GetString(0);
        })
      : readers.ExecuteReader(command, reader => { reader.Read(); return reader.GetString(0); });
    Assert.Equal("First", Success(read));
    Assert.Equal(sessionId, Success(await tx.ExecuteScalarAsync<int>(session)));
    CheckSuccess(asyncCall ? await tx.CommitAsync() : tx.Commit());

    Assert.Equal("First", await ReadNoteAsync(id));
    Assert.Equal("Second", await ReadNoteAsync(id + 1));
    Failure<InvalidOperationException>(tx.Commit());
    Failure<InvalidOperationException>(await tx.RollbackAsync());
    Failure<InvalidOperationException>(tx.ExecuteScalar<int>(session));
    Failure<InvalidOperationException>(await tx.ExecuteNonQueryAsync(Insert(tx, id + 2, "Rejected")));
    Assert.Null(await ReadNoteAsync(id + 2));
  }

  [SqlServerTheory]
  [InlineData(false, IsolationLevel.ReadCommitted, 2)]
  [InlineData(true, IsolationLevel.ReadUncommitted, 1)]
  [InlineData(false, IsolationLevel.RepeatableRead, 3)]
  [InlineData(true, IsolationLevel.Serializable, 4)]
  [InlineData(false, IsolationLevel.Snapshot, 5)]
  public async Task Transaction_AppliesIsolationAndRollsBackAfterSqlError(
    bool asyncCall, IsolationLevel isolation, int serverLevel)
  {
    var id = 220 + serverLevel;
    await using var tx = Success(asyncCall ? await Db.BeginTransactionAsync(isolation) : Db.BeginTransaction(isolation));
    if (isolation == IsolationLevel.Snapshot && !_database.HasSnapshot)
    {
      // SQL Server rejects access to a user table when snapshot isolation is disabled.
      var rejected = tx.ExecuteNonQuery(Insert(tx, id, "Unavailable"));
      Assert.Equal(3952, Failure<SqlException>(rejected).Number);
      return;
    }

    var level = DataCommand.Text("""
      SELECT CONVERT(int, transaction_isolation_level)
      FROM sys.dm_exec_sessions WHERE session_id = @@SPID
      """);
    Assert.Equal(serverLevel, Success(await tx.ExecuteScalarAsync<int>(level)));
    var write = Insert(tx, id, "Pending");
    Assert.Equal(1, Success(tx.ExecuteNonQuery(write)));
    var duplicate = asyncCall ? await tx.ExecuteNonQueryAsync(write) : tx.ExecuteNonQuery(write);
    Assert.Equal(2627, Failure<SqlException>(duplicate).Number);
    CheckSuccess(asyncCall ? await tx.RollbackAsync() : tx.Rollback());
    Assert.Null(await ReadNoteAsync(id));
    Failure<InvalidOperationException>(tx.Rollback());
    Failure<InvalidOperationException>(await tx.CommitAsync());
    Failure<InvalidOperationException>(await tx.TestConnectionAsync());
  }

  [SqlServerFact]
  public async Task Transaction_RejectsUnsupportedIsolationAndReleasesTheConnection()
  {
    Failure<ArgumentOutOfRangeException>(Db.BeginTransaction(IsolationLevel.Chaos));
    Failure<ArgumentOutOfRangeException>(await Db.BeginTransactionAsync(IsolationLevel.Chaos));
    CheckSuccess(await Db.TestConnectionAsync());
  }

  [SqlServerTheory]
  [InlineData(false, 231)]
  [InlineData(true, 232)]
  public async Task Transaction_DisposeTwiceRollsBackPendingWrites(bool asyncCall, int id)
  {
    var tx = Success(asyncCall ? await Db.BeginTransactionAsync() : Db.BeginTransaction());
    try
    {
      Assert.Equal(1, Success(await tx.ExecuteNonQueryAsync(Insert(tx, id, "Pending"))));
    }
    finally
    {
      if (asyncCall)
        await tx.DisposeAsync();
      else
        tx.Dispose();
    }

    await tx.DisposeAsync();
    Assert.Null(await ReadNoteAsync(id));
    Failure<InvalidOperationException>(tx.TestConnection());
    Failure<InvalidOperationException>(tx.Commit());
  }

  [SqlServerFact]
  public async Task Transaction_PreCanceledCompletionLeavesAnExplicitRollbackPossible()
  {
    await using var tx = Success(await Db.BeginTransactionAsync());
    Assert.Equal(1, Success(await tx.ExecuteNonQueryAsync(Insert(tx, 241, "Pending"))));
    var token = new CancellationToken(canceled: true);
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tx.CommitAsync(token));
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tx.RollbackAsync(token));
    Assert.Equal(1, Success(tx.ExecuteScalar<int>(DataCommand.Text("SELECT @@TRANCOUNT"))));
    CheckSuccess(await tx.RollbackAsync());
    Assert.Null(await ReadNoteAsync(241));
  }

  [SqlServerFact]
  public async Task Transaction_ServerRollbackCannotBeReportedAsCommitted()
  {
    await using var tx = Success(await Db.BeginTransactionAsync());
    Assert.Equal(1, Success(tx.ExecuteNonQuery(Insert(tx, 251, "Pending"))));
    CheckSuccess(await tx.ExecuteNonQueryAsync(DataCommand.Text("ROLLBACK TRANSACTION")));
    Failure<InvalidOperationException>(await tx.CommitAsync());
    Assert.Null(await ReadNoteAsync(251));
    CheckSuccess(await Db.TestConnectionAsync());
  }
}
