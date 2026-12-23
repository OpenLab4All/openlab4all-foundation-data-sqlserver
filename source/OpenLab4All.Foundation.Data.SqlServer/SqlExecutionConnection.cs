using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace OpenLab4All.Foundation.Data.SqlServer
{
  // Data 2 creates commands through DbConnection for both standalone and transactional operations.
  internal sealed class SqlExecutionConnection : DbConnection
  {
    internal SqlConnection Native { get; }

    internal SqlExecutionConnection(string connectionString) => Native = new SqlConnection(connectionString);

    public override string ConnectionString { get => Native.ConnectionString; set => Native.ConnectionString = value; }
    public override string Database => Native.Database;
    public override string DataSource => Native.DataSource;
    public override string ServerVersion => Native.ServerVersion;
    public override ConnectionState State => Native.State;
    public override int ConnectionTimeout => Native.ConnectionTimeout;
    public override void ChangeDatabase(string databaseName) => Native.ChangeDatabase(databaseName);
    public override void Open() => Native.Open();
    public override Task OpenAsync(CancellationToken cancellationToken) => Native.OpenAsync(cancellationToken);
    public override void Close() => Native.Close();
    public override Task CloseAsync() => Native.CloseAsync();
    protected override DbCommand CreateDbCommand() => new SqlExecutionCommand(Native.CreateCommand());

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
      => Native.BeginTransaction(isolationLevel);

    protected override ValueTask<DbTransaction> BeginDbTransactionAsync(IsolationLevel isolationLevel,
      CancellationToken cancellationToken) => Native.BeginTransactionAsync(isolationLevel, cancellationToken);

    protected override void Dispose(bool disposing)
    {
      if (disposing)
        Native.Dispose();
      base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => Native.DisposeAsync();
  }
}
