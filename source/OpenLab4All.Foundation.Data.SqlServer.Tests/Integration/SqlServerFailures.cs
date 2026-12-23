using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Core;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  private static async Task CheckLateCancellationAsync(SqlException error)
  {
    // A token canceled just after an SQL error must not replace that error.
    var fault = Task.FromException<int>(error);
    var observed = await Assert.ThrowsAsync<SqlException>(() =>
      SqlExecutionCommand.ObserveAsync(fault, new CancellationToken(canceled: true)));
    Assert.Same(error, observed);
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Errors_EveryCommandReturnsTheSqlExceptionWithoutCallingTransforms(bool asyncCall)
  {
    var command = DataCommand.Text("THROW 51001, N'Synthetic SQL failure', 1;");
    bool called = false;
    int Transform()
    {
      called = true;
      return 1;
    }

    static void Check(IResult result)
    {
      var error = Failure<SqlException>(result);
      Assert.Equal(51001, error.Number);
      Assert.DoesNotContain("Synthetic SQL failure", result.Message);
    }

    if (asyncCall)
    {
      Check(await Db.ExecuteScalarAsync<int>(command));
      Check(await Db.ExecuteScalarOptionalAsync<int>(command));
      Check(await Db.ExecuteNonQueryAsync(command));
      Check(await Db.ExecuteDataSetAsync(command));
      Check(await Db.ExecuteDataSetAsync(command, _ => Transform()));
      Check(await Db.ExecuteReaderAsync(command, (_, _) => Task.FromResult(Transform())));
    }
    else
    {
      Check(Db.ExecuteScalar<int>(command));
      Check(Db.ExecuteScalarOptional<int>(command));
      Check(Db.ExecuteNonQuery(command));
      Check(Db.ExecuteDataSet(command));
      Check(Db.ExecuteDataSet(command, _ => Transform()));
      Check(Db.ExecuteReader(command, _ => Transform()));
    }
    Assert.False(called);
    CheckSuccess(await Db.TestConnectionAsync());
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task DataSet_ErrorAfterFirstResultRejectsPartialData(bool asyncCall)
  {
    var command = DataCommand.Text("SELECT 1 AS Id; THROW 51002, N'Failure in second result', 1;");
    var result = asyncCall ? await Db.ExecuteDataSetAsync(command) : Db.ExecuteDataSet(command);
    var error = Failure<SqlException>(result);
    Assert.Equal(51002, error.Number);
    await CheckLateCancellationAsync(error);
    Assert.Null(result.Data);
    CheckSuccess(await Db.TestConnectionAsync());
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Timeout_ReturnsSqlTimeoutAndLeavesConnectionUsable(bool asyncCall)
  {
    var command = DataCommand.Text("WAITFOR DELAY '00:00:05'; SELECT 42;", commandTimeoutSeconds: 1);
    var result = asyncCall ? await Db.ExecuteScalarAsync<int>(command) : Db.ExecuteScalar<int>(command);
    var error = Failure<SqlException>(result);
    Assert.Equal(-2, error.Number);
    await CheckLateCancellationAsync(error);
    Assert.Equal(42, Success(await Db.ExecuteScalarAsync<int>(DataCommand.Text("SELECT 42"))));
  }

  private static DataCommand InterruptedBatch(IDataAccess access, int id)
    => DataCommand.Text("""
      INSERT ol4a_tests.Writes (Id, Note) VALUES (@id, N'Started');
      WAITFOR DELAY '00:00:08';
      UPDATE ol4a_tests.Writes SET Note = N'Finished' WHERE Id = @id;
      SELECT 1;
      """, new[] { access.CreateParameter("@id", DbType.Int32, id) });

  private async Task<object?> CancelAfterFirstWriteAsync(Task pending, CancellationTokenSource source, int id,
    bool uncommitted = false)
  {
    // Observe the first statement on a separate connection before asking SqlClient to cancel.
    var query = uncommitted
      ? "SELECT Note FROM ol4a_tests.Writes WITH (READUNCOMMITTED) WHERE Id = @id"
      : "SELECT Note FROM ol4a_tests.Writes WHERE Id = @id";
    try
    {
      while (!pending.IsCompleted)
      {
        var marker = await _database.ObserveAsync(query, id);
        if (marker != null)
          return marker;
        await Task.Delay(50);
      }
      return null;
    }
    finally
    {
      source.Cancel();
    }
  }

  [SqlServerTheory]
  [InlineData(nameof(Db.ExecuteScalarAsync), 301)]
  [InlineData(nameof(Db.ExecuteScalarOptionalAsync), 302)]
  [InlineData(nameof(Db.ExecuteNonQueryAsync), 303)]
  [InlineData(nameof(Db.ExecuteDataSetAsync), 304)]
  [InlineData(nameof(Db.ExecuteReaderAsync), 305)]
  [InlineData("ExecuteDataSetAsync<T>", 306)]
  public async Task Cancellation_StopsAnActiveBatchBeforeItsLastWrite(string operation, int id)
  {
    var command = InterruptedBatch(Db, id);
    using var source = new CancellationTokenSource();
    var token = source.Token;
    var mapped = false;
    static async Task<IResult> Capture<T>(Task<Result<T>> operation) => await operation;
    Task<IResult> pending = operation switch
    {
      nameof(Db.ExecuteScalarAsync) => Capture(Db.ExecuteScalarAsync<int>(command, token)),
      nameof(Db.ExecuteScalarOptionalAsync) => Capture(Db.ExecuteScalarOptionalAsync<int>(command, token)),
      nameof(Db.ExecuteNonQueryAsync) => Capture(Db.ExecuteNonQueryAsync(command, token)),
      nameof(Db.ExecuteDataSetAsync) => Capture(Db.ExecuteDataSetAsync(command, token)),
      nameof(Db.ExecuteReaderAsync) => Capture(Db.ExecuteReaderAsync(command, (r, t) => r.ReadAsync(t), token)),
      "ExecuteDataSetAsync<T>" => Capture(Db.ExecuteDataSetAsync(command, _ => { mapped = true; return 1; }, token)),
      _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    var marker = await CancelAfterFirstWriteAsync(pending, source, id);
    var exception = await Record.ExceptionAsync(async () => { await pending; });
    Assert.Equal("Started", marker);
    Assert.False(mapped);
    Assert.Equal("Started", await ReadNoteAsync(id));
    Assert.Equal(1, Success(await Db.ExecuteScalarAsync<int>(DataCommand.Text("SELECT 1"))));
    if (exception == null)
    {
      var result = await pending;
      Assert.Fail($"Expected cancellation. Returned {result.Severity}. {SqlServerDatabase.Describe(result.Error)}");
    }
    var canceled = Assert.IsAssignableFrom<OperationCanceledException>(exception);
    Assert.Equal(token, canceled.CancellationToken);
    Assert.True(pending.IsCanceled);
  }

  [SqlServerFact]
  public async Task Transaction_RollbackUndoesTheFirstWriteOfAnInterruptedBatch()
  {
    const int id = 311;
    await using var tx = Success(await Db.BeginTransactionAsync());
    using var source = new CancellationTokenSource();
    var pending = tx.ExecuteNonQueryAsync(InterruptedBatch(tx, id), source.Token);
    var marker = await CancelAfterFirstWriteAsync(pending, source, id, uncommitted: true);
    var canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    Assert.Equal(source.Token, canceled.CancellationToken);
    Assert.True(pending.IsCanceled);
    Assert.Equal("Started", marker);
    var query = DataCommand.Text("SELECT Note FROM ol4a_tests.Writes WHERE Id = @id",
      new[] { tx.CreateParameter("@id", DbType.Int32, id) });
    Assert.Equal("Started", Success(await tx.ExecuteScalarAsync<string>(query)));
    CheckSuccess(await tx.RollbackAsync());
    Assert.Null(await ReadNoteAsync(id));
  }

  [SqlServerFact]
  public async Task Cancellation_InReaderClosesItAndDetachesParameters()
  {
    using var source = new CancellationTokenSource();
    DbDataReader? captured = null;
    var command = DataCommand.Text("SELECT @id; SELECT @id + 1;", new[] { Db.CreateParameter("@id", DbType.Int32, 10) });
    var pending = Db.ExecuteReaderAsync(command, async (reader, token) =>
    {
      captured = reader;
      Assert.True(await reader.ReadAsync(token));
      source.Cancel();
      token.ThrowIfCancellationRequested();
      return reader.GetInt32(0);
    }, source.Token);
    var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    Assert.Equal(source.Token, error.CancellationToken);
    Assert.True(captured!.IsClosed);
    Assert.Equal(10, Success(await Db.ExecuteScalarAsync<int>(command)));
  }
}
