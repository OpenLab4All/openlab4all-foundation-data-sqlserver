using System.Data;
using OpenLab4All.Foundation.Data.Abstractions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests;

public class SqlTransactionTests
{
  [Theory]
  [InlineData(IsolationLevel.Unspecified)]
  [InlineData(IsolationLevel.ReadCommitted)]
  [InlineData(IsolationLevel.Serializable)]
  public async Task BeginTransactionAsync_CanceledBeforeOpeningNeverReturnsATransaction(IsolationLevel isolation)
  {
    ITransactionalDataAccess access = new SqlDataAccess(new SqlServerConnectionString().WithServer("example.invalid"));
    using var source = new CancellationTokenSource();
    source.Cancel();
    var task = isolation == IsolationLevel.Unspecified
      ? access.BeginTransactionAsync(source.Token)
      : access.BeginTransactionAsync(isolation, source.Token);
    var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    Assert.Equal(source.Token, error.CancellationToken);
    Assert.True(task.IsCanceled);
  }
}
