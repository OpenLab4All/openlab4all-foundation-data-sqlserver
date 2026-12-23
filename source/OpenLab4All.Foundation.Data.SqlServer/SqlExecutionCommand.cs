using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace OpenLab4All.Foundation.Data.SqlServer
{
  internal sealed class SqlExecutionCommand : DbCommand
  {
    private readonly SqlCommand _command;

    internal SqlExecutionCommand(SqlCommand command) => _command = command;

    public override string CommandText { get => _command.CommandText; set => _command.CommandText = value; }
    public override int CommandTimeout { get => _command.CommandTimeout; set => _command.CommandTimeout = value; }
    public override CommandType CommandType { get => _command.CommandType; set => _command.CommandType = value; }
    public override bool DesignTimeVisible { get => _command.DesignTimeVisible; set => _command.DesignTimeVisible = value; }
    public override UpdateRowSource UpdatedRowSource { get => _command.UpdatedRowSource; set => _command.UpdatedRowSource = value; }
    protected override DbParameterCollection DbParameterCollection => _command.Parameters;
    protected override DbConnection? DbConnection
    {
      get => _command.Connection;
      set => _command.Connection = value is SqlExecutionConnection wrapper ? wrapper.Native : (SqlConnection?)value;
    }

    protected override DbTransaction? DbTransaction
    {
      get => _command.Transaction;
      set => _command.Transaction = (SqlTransaction?)value;
    }

    protected override DbParameter CreateDbParameter() => _command.CreateParameter();
    public override void Cancel() => _command.Cancel();
    public override void Prepare() => _command.Prepare();
    public override int ExecuteNonQuery() => _command.ExecuteNonQuery();
    public override object? ExecuteScalar() => _command.ExecuteScalar();
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => _command.ExecuteReader(behavior);

    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
      => ObserveAsync(_command.ExecuteNonQueryAsync(cancellationToken), cancellationToken);

    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
      => ObserveAsync(_command.ExecuteScalarAsync(cancellationToken), cancellationToken);

    protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
      => ObserveAsync(((DbCommand)_command).ExecuteReaderAsync(behavior, cancellationToken), cancellationToken);

    internal static async Task<T> ObserveAsync<T>(Task<T> operation, CancellationToken token)
    {
      try
      {
        return await operation.ConfigureAwait(false);
      }
      catch (SqlException error) when (token.IsCancellationRequested && IsClientCancellation(error))
      {
        throw new OperationCanceledException("The SQL command was canceled.", error, token);
      }
    }

    // SqlClient 8 can report a canceled batch as client errors instead of a canceled task.
    // Preserve timeouts, transport failures and any mixed collection containing a server error.
    private static bool IsClientCancellation(SqlException error)
    {
      if (error.InnerException != null || error.Errors.Count == 0)
        return false;

      foreach (SqlError item in error.Errors)
      {
        if (item.Number != 0 || item.Class != 11 || item.State != 0 || item.LineNumber != 0 ||
            !string.IsNullOrEmpty(item.Procedure))
          return false;
      }
      return true;
    }

    protected override void Dispose(bool disposing)
    {
      if (disposing)
        _command.Dispose();
      base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => _command.DisposeAsync();
  }
}
